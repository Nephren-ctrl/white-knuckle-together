using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;
using Object = UnityEngine.Object;
using SendType = Steamworks.Data.SendType;

namespace WhiteKnuckleTogether {
    /// <summary>What a hazard call does on the machines it is replayed on.</summary>
    public enum WKTHazardCall : byte {
        /// <summary>A rising death wall starts (<c>DEN_DeathwallManager.StartIfNoneActive</c>).</summary>
        DeathwallStart,
        /// <summary>A lightning discharge strikes (<c>ENV_LightningDischarge.Discharge</c>).</summary>
        LightningStrike,
        /// <summary>A flashflower flashes (<c>ENV_Flashflower.StartFlash</c>).</summary>
        FlowerFlash,
        /// <summary>A signal orchid is killed (its <c>UT_Damage.Kill</c>), which grows its vine or drops its rope.</summary>
        OrchidKill,
        /// <summary>A recycler destroys what it took (its <c>recycleEvent</c>: sparks, a shake and its sound).</summary>
        RecyclerRecycle,
        /// <summary>A recycler pays out (its <c>cashEvent</c>: its sound).</summary>
        RecyclerCash,
        /// <summary>A Rho altar takes an item (its <c>placeEvent</c>: its wait effect).</summary>
        AltarPlace,
        /// <summary>A Rho altar refuses an item (its deny sound).</summary>
        AltarDeny,
        /// <summary>A Rho altar's take counted (its receive sound and <c>recieveEvent</c>).</summary>
        AltarReceive,
        /// <summary>A Rho altar trades, with the reward it picked (that reward's and its own <c>tradeEvent</c>, an accept sound).</summary>
        AltarTrade,
        /// <summary>An item printer printed (<c>App_ItemPrinter.OnPurchaseUpgrade</c>), with the prints left in it.</summary>
        PrinterPrint,
        /// <summary>
        /// A world handhold that gives an item (<c>HandholdModule_GrantItemOnRelease</c>, such as the gantry's fuel cells) gave
        /// it: used up, and gone if it goes once it gives. From a client, it asks the host for the item.
        /// </summary>
        HandholdTaken,
        /// <summary>A client asks the host for one of an item printer's prints, to print it.</summary>
        PrinterClaim,
        /// <summary>The host's answer to a <see cref="PrinterClaim"/>: 1 when the print is the client's, 0 when none is left.</summary>
        PrinterAnswer,
        /// <summary>The host's answer to a client's <see cref="HandholdTaken"/>: the handhold's item is theirs.</summary>
        HandholdGranted
    }

    /// <summary>
    /// Level hazards that act on their own, kept in step in a synced co-op run. Each is named by its content key (the same on
    /// every machine) and a call:
    /// <list type="bullet">
    /// <item>Rising death walls (Delta Labs' lasers) start only once every living player has climbed past where they were
    /// set off, then on every machine at once. A client never starts one by itself.</item>
    /// <item>Lightning discharges strike when the host's timer says; clients' own timers never fire.</item>
    /// <item>A flashflower flashes for everyone when it flashes for anyone looking at it.</item>
    /// <item>A signal orchid killed by anyone dies for everyone, so its grabbable vine grows (or rope drops) everywhere. Kills
    /// are remembered for players who join later and for levels built later.</item>
    /// <item>Only the host's recyclers run (see <see cref="WKTRecyclers"/>), so each recycle and payout plays its effects on
    /// every client's copy too, and the per-tag events that went off: what they show (a grub's gore and alarm, an explosion,
    /// which hurts each player by their own copy) and the recycler stopping. Their drones and score stay the host's.</item>
    /// <item>Only the host's Rho altars run (see <see cref="WKTRhoAltars"/>), so what each one shows and sounds plays on every
    /// client's copy too. What it gives, its achievement and its flags stay the host's.</item>
    /// <item>An item printer's prints are counted by the host: a client asks for one before printing and the host lends it
    /// for <see cref="PRINT_LEASE_SECONDS"/>, so the last print is only ever printed once. Every machine keeps each printer's
    /// count, for players who join later and printers built later.</item>
    /// <item>A world handhold that gives an item once gives it to whoever reaches the host first: a client gets the item when
    /// the host says it was theirs, and every copy is used up as the taker's was. The events of a handhold that is gone once
    /// it gives (a fuel cell's grab counting toward the gantry fight) only count for its taker.</item>
    /// </list>
    /// Every machine runs a strike or flash itself, and each player is only hurt by their own copy (it runs in
    /// <see cref="WKTSharedEffectScope"/>). Owned by <see cref="WKTWorldSync"/>.
    /// </summary>
    internal sealed class WKTHazardSync {
        /// <summary>How far below the highest living player the others must climb before a death wall they set off starts.</summary>
        public const float PASS_MARGIN = 4f;
        /// <summary>A death wall waits at most this long for players who never come up.</summary>
        public const float PASS_TIMEOUT = 90f;
        /// <summary>Signal orchid prefabs (<c>ENV_SignalOrchid_Blossom</c>, <c>ENV_SignalOrchid_RopeFlower</c>) start with this.</summary>
        public const string ORCHID_PREFIX = "ENV_SignalOrchid";
        /// <summary>A print the host lent a client is given back if it is not printed in this time (the roaches ran out).</summary>
        public const float PRINT_LEASE_SECONDS = 10f;
        /// <summary>A client asks the host again about a print or a grab whose answer has not come in this time.</summary>
        private const float c_answer_seconds = 3f;
        private static readonly MethodInfo? s_discharge = AccessTools.Method(typeof(ENV_LightningDischarge), "Discharge");
        private static readonly AccessTools.FieldRef<UT_Damage, bool> s_damageDead = AccessTools.FieldRefAccess<UT_Damage, bool>("dead");
        private static readonly AccessTools.FieldRef<ENV_ItemPrinter, int> s_printsLeft = AccessTools.FieldRefAccess<ENV_ItemPrinter, int>("curCrafts");
        private static readonly AccessTools.FieldRef<HandholdModule_GrantItemOnRelease, bool> s_grantReleased =
            AccessTools.FieldRefAccess<HandholdModule_GrantItemOnRelease, bool>("hasReleased");
        private static readonly AccessTools.FieldRef<HandholdModule_GrantItemOnRelease, bool> s_grantDestroyed =
            AccessTools.FieldRefAccess<HandholdModule_GrantItemOnRelease, bool>("hasDestroyed");
        private static readonly AccessTools.FieldRef<CL_Handhold, bool> s_destroyNextFrame = AccessTools.FieldRefAccess<CL_Handhold, bool>("destroyNextFrame");
        private static readonly List<UT_Damage> s_damageScratch = new();
        private static readonly List<ENV_ItemPrinter> s_printerScratch = new();
        private readonly WKTWorldSync m_sync;
        private readonly WKTNetwork m_network;
        private readonly Dictionary<ulong, MonoBehaviour> m_byKey = new();
        private readonly List<PendingWall> m_pendingWalls = new();
        private readonly HashSet<ulong> m_killedOrchids = new();
        private readonly Dictionary<UT_Damage, bool> m_isOrchid = new();
        /// <summary>The prints left in each keyed printer, as last decided (the game's own count only drops as a print finishes).</summary>
        private readonly Dictionary<ulong, int> m_printsLeft = new();
        /// <summary>Host: the prints lent to clients, not yet printed.</summary>
        private readonly List<PrintLease> m_printLeases = new();
        /// <summary>Host: who took each handhold that gives its item once.</summary>
        private readonly Dictionary<ulong, byte> m_grantTakers = new();
        /// <summary>Client: grabs of handholds that give their item once, waiting for the host's word.</summary>
        private readonly Dictionary<ulong, PendingGrant> m_pendingGrants = new();
        private bool m_replaying;
        /// <summary>Client: the print card waiting for the host's answer, and when it asked.</summary>
        private App_ItemPrinter_Card? m_claimCard;
        private ulong m_claimKey;
        private float m_claimSince;
        /// <summary>Client: the printer whose print the host lent, and when.</summary>
        private ulong m_grantedPrint;
        private float m_grantedSince;

        public WKTHazardSync(WKTWorldSync sync, WKTNetwork network) {
            m_sync = sync;
            m_network = network;
        }

        /// <summary>
        /// Whether every living player passed a death wall's start: is beyond <paramref name="threshold"/> along the route, which
        /// climbs for a <paramref name="direction"/> of 1 and goes down for -1 (the threshold then counts downward too). Pure.
        /// </summary>
        public static bool AllPassed(ReadOnlySpan<float> livingHeights, float threshold, float direction = 1f) {
            foreach (var height in livingHeights) {
                if (height * direction < threshold) return false;
            }
            return true;
        }

        /// <summary>Which way a level's route goes: -1 when its exit is more than 1 m below its entrance, else 1. Pure.</summary>
        public static float RouteDirection(float entranceHeight, float exitHeight) => exitHeight < entranceHeight - 1f ? -1f : 1f;

        public void Clear() {
            m_byKey.Clear();
            m_pendingWalls.Clear();
            m_killedOrchids.Clear();
            m_isOrchid.Clear();
            m_printsLeft.Clear();
            m_printLeases.Clear();
            m_grantTakers.Clear();
            m_pendingGrants.Clear();
            m_replaying = false;
            m_claimCard = null;
            m_grantedPrint = 0;
        }

        #region Death walls

        /// <summary>A death wall is about to start. False holds it: the host starts it once everyone passed, clients only when told.</summary>
        public bool BeforeDeathwallStart(DEN_DeathwallManager manager) {
            if (m_replaying) return true;
            if (!m_sync.IsHost) return false;
            if (!WKTContentSeeding.TryGetKey(manager, out _)) return true;
            foreach (var pending in m_pendingWalls) {
                if (pending.Manager == manager) return false;
            }
            // Players pass a wall's start by going up the route, or down it in a level that goes down (the Core's shafts).
            var direction = 1f;
            if (manager.GetComponentInParent<M_Level>(true) is { } level && level.GetLevelEntrance() is { } entrance && level.GetLevelExit() is { } exit)
                direction = RouteDirection(entrance.position.y, exit.position.y);
            m_pendingWalls.Add(new PendingWall(manager, FurthestLivingHeight(direction) - PASS_MARGIN, direction, Time.time));
            return false;
        }

        /// <summary>Host only: starts the death walls everyone has now passed.</summary>
        public void Update() {
            if (!m_sync.IsHost || m_pendingWalls.Count == 0) return;
            Span<float> heights = stackalloc float[WKTLobbyConsts.MAX_PLAYERS + 1];
            var count = LivingHeights(heights);
            for (var i = m_pendingWalls.Count - 1; i >= 0; i--) {
                var pending = m_pendingWalls[i];
                if (pending.Manager == null) {
                    m_pendingWalls.RemoveAt(i);
                    continue;
                }
                if (!AllPassed(heights.Slice(0, count), pending.Threshold, pending.Direction) && Time.time - pending.Since < PASS_TIMEOUT) continue;
                m_pendingWalls.RemoveAt(i);
                Run(pending.Manager, WKTHazardCall.DeathwallStart);
                Broadcast(pending.Manager, WKTHazardCall.DeathwallStart, null);
            }
        }

        /// <summary>How far along the route the furthest living player is, as a height times <paramref name="direction"/>.</summary>
        private static float FurthestLivingHeight(float direction) {
            Span<float> heights = stackalloc float[WKTLobbyConsts.MAX_PLAYERS + 1];
            var count = LivingHeights(heights);
            var furthest = float.NegativeInfinity;
            for (var i = 0; i < count; i++)
                furthest = Mathf.Max(furthest, heights[i] * direction);
            return float.IsNegativeInfinity(furthest) ? 0f : furthest;
        }

        private static int LivingHeights(Span<float> heights) {
            var count = 0;
            if (ENT_Player.playerObject is { dead: false } local)
                heights[count++] = local.transform.position.y;
            for (var i = 0; i < WKTPlayerPositions.RemoteCount && count < heights.Length; i++) {
                if (!WKTPlayerPositions.IsRemoteDead(i))
                    heights[count++] = WKTPlayerPositions.GetRemotePosition(i).y;
            }
            return count;
        }

        #endregion

        #region Strikes and flashes

        /// <summary>A lightning discharge's own timer. False on clients: only the host's timer strikes, for everyone.</summary>
        public bool BeforeLightningTimer() => m_sync.IsHost;

        /// <summary>Host only: the host's lightning is about to strike, so every client's does too.</summary>
        public void OnLightningStrike(ENV_LightningDischarge lightning) => Broadcast(lightning, WKTHazardCall.LightningStrike, null);

        /// <summary>A flashflower is about to flash here. Flashes this machine started reach everyone else.</summary>
        public void OnFlowerFlash(ENV_Flashflower flower) {
            if (!m_replaying)
                Broadcast(flower, WKTHazardCall.FlowerFlash, null);
        }

        /// <summary>
        /// Host only: a recycler destroyed what it took or paid out, so every client's copy shows it too. <paramref name="tags"/>
        /// has a bit for each of its per-tag events that went off (see <see cref="RecycleTags"/>).
        /// </summary>
        public void OnRecycler(ENV_Recycler recycler, WKTHazardCall call, byte tags = 0) => Broadcast(recycler, call, null, tags);

        /// <summary>Host only: a Rho altar did something every client's copy shows too; a trade carries the reward it picked.</summary>
        public void OnAltar(ENV_RhoAltar altar, WKTHazardCall call, byte reward = 0) => Broadcast(altar, call, null, reward);

        #endregion

        #region Printers and grants

        /// <summary>
        /// The local player is about to print at <paramref name="printer"/>. False holds it back: the host prints only while a
        /// print is left that it has not lent out, and a client asks the host first and prints <paramref name="card"/> again
        /// once the host lends it one.
        /// </summary>
        public bool BeforePrint(App_ItemPrinter_Card card, ENV_ItemPrinter printer) {
            if (m_replaying || !WKTContentSeeding.TryGetKey(printer, out var key)) return true;
            if (m_sync.IsHost) {
                if (AvailablePrints(key, printer) > 0) return true;
                WKTToast.Show("That printer is out of material: another player is printing.");
                return false;
            }
            var now = Time.unscaledTime;
            // Half the lease: the host's started before its answer got here.
            if (m_grantedPrint == key && now - m_grantedSince < PRINT_LEASE_SECONDS / 2f) return true;
            if (m_claimCard != null && now - m_claimSince < c_answer_seconds) return false;
            m_claimCard = card;
            m_claimKey = key;
            m_claimSince = now;
            Broadcast(printer, WKTHazardCall.PrinterClaim, null);
            return false;
        }

        /// <summary>The local player printed at <paramref name="printer"/>: one print less, for everyone.</summary>
        public void OnPrinterPrint(ENV_ItemPrinter printer) {
            if (!WKTContentSeeding.TryGetKey(printer, out var key)) return;
            if (m_grantedPrint == key)
                m_grantedPrint = 0;
            var left = Math.Max(PrintsLeft(key, printer) - 1, 0);
            m_printsLeft[key] = left;
            Broadcast(printer, WKTHazardCall.PrinterPrint, null, ClampByte(left));
        }


        /// <summary>
        /// Host only: the prints left that are not lent out. A lease, as <paramref name="lease"/> is, lasts
        /// <see cref="PRINT_LEASE_SECONDS"/> from <see cref="PrintLease.Since"/>. Pure.
        /// </summary>
        public static int AvailablePrints(int left, List<PrintLease> leases, ulong key, float now) {
            for (var i = leases.Count - 1; i >= 0; i--) {
                if (now - leases[i].Since >= PRINT_LEASE_SECONDS)
                    leases.RemoveAt(i);
                else if (leases[i].Key == key)
                    left--;
            }
            return left;
        }

        private int AvailablePrints(ulong key, ENV_ItemPrinter printer) => AvailablePrints(PrintsLeft(key, printer), m_printLeases, key, Time.unscaledTime);

        private int PrintsLeft(ulong key, ENV_ItemPrinter printer) => m_printsLeft.TryGetValue(key, out var left) ? left : s_printsLeft(printer);

        /// <summary>Host only: a client printed one of the prints it was lent, if it was lent one.</summary>
        private void EndLease(ulong key, byte player) {
            for (var i = 0; i < m_printLeases.Count; i++) {
                if (m_printLeases[i].Key != key || m_printLeases[i].Player != player) continue;
                m_printLeases.RemoveAt(i);
                return;
            }
        }

        private static byte ClampByte(int value) => (byte)Mathf.Clamp(value, 0, byte.MaxValue);

        /// <summary>Whether a handhold gives its item once, after which nobody else can take it.</summary>
        public static bool GivesOnce(HandholdModule_GrantItemOnRelease grant) => grant.onlyOneHand || grant.destroyOnRelease;

        /// <summary>Host only: whether <paramref name="player"/> may take what a handhold gives once. The first to ask takes it, for good.</summary>
        public bool TryTakeGrant(CL_Handhold handhold, byte player) {
            if (!WKTContentSeeding.TryGetKey(handhold, out var key)) return true;
            if (m_grantTakers.TryGetValue(key, out var taker)) return taker == player;
            m_grantTakers[key] = player;
            return true;
        }

        /// <summary>
        /// Host only: whether an event of <paramref name="owner"/> may run for <paramref name="player"/>. Not when it is a handhold
        /// that is gone once grabbed and given (a fuel cell) that someone else took, or that already gave its item here (a
        /// second hand grabbing it as it goes): the event counts once, for its taker.
        /// </summary>
        public bool AllowsHandholdEvent(MonoBehaviour? owner, byte player) {
            if (owner is not CL_Handhold { modules: { } modules } handhold) return true;
            foreach (var module in modules) {
                if (module is not HandholdModule_GrantItemOnRelease { destroyOnRelease: true, releaseCondition: HandholdModule_GrantItemOnRelease.ReleaseCondition.OnGrab } grant)
                    continue;
                return !s_grantReleased(grant) && !s_grantDestroyed(grant) && TryTakeGrant(handhold, player);
            }
            return true;
        }

        /// <summary>
        /// A handhold that gives its item once is about to give it to the local player. False holds it back: the host gives it
        /// to whoever takes it first, so a client asks and gets it once the host says it is theirs.
        /// </summary>
        public bool BeforeGiveItem(HandholdModule_GrantItemOnRelease grant, CL_Handhold handhold, ENT_Player player, ENT_Player.Hand hand) {
            if (m_replaying) return true;
            if (m_sync.IsHost) return m_network.LocalPlayer is not { } local || TryTakeGrant(handhold, local.Id);
            if (!WKTContentSeeding.TryGetKey(handhold, out var key)) return true;
            // A grab already asked about waits for its answer; one never answered, such as across a change of host, asks again.
            if (m_pendingGrants.TryGetValue(key, out var pending) && Time.unscaledTime - pending.Since < c_answer_seconds) return false;
            m_pendingGrants[key] = new PendingGrant(grant, player, hand, Time.unscaledTime);
            Broadcast(handhold, WKTHazardCall.HandholdTaken, null);
            return false;
        }

        /// <summary>Host only: a world handhold gave the host's player its item.</summary>
        public void OnHandholdTaken(CL_Handhold handhold) => Broadcast(handhold, WKTHazardCall.HandholdTaken, null);

        /// <summary>A bit for each of a recycler's per-tag events (up to 8) that <paramref name="tagger"/> sets off, as the game picks them.</summary>
        public static byte RecycleTags(ENV_Recycler recycler, ObjectTagger? tagger) {
            byte tags = 0;
            if (tagger == null) return tags;
            for (var i = 0; i < recycler.recycleEvents.Count && i < 8; i++) {
                foreach (var tag in recycler.recycleEvents[i].eventTags) {
                    if (!tagger.HasTag(tag)) continue;
                    tags |= (byte)(1 << i);
                    break;
                }
            }
            return tags;
        }

        #endregion

        #region Orchids

        /// <summary>Whether an object with this name is a signal orchid (or part of one): only their kills are shared.</summary>
        public static bool IsOrchidName(string name) => name.StartsWith(ORCHID_PREFIX, StringComparison.Ordinal);

        /// <summary>Something here is about to be killed. A signal orchid this machine killed dies for everyone.</summary>
        public void OnDamageKill(UT_Damage damage) {
            if (m_replaying || !IsOrchid(damage) || !WKTContentSeeding.TryGetKey(damage, out var key)) return;
            m_killedOrchids.Add(key);
            Broadcast(damage, WKTHazardCall.OrchidKill, null);
        }

        /// <summary>A level was keyed: orchids killed before it was built here die now, and its printers keep the prints left they were told of.</summary>
        public void OnLevelKeyed(M_Level level) {
            if (m_killedOrchids.Count > 0) {
                level.GetComponentsInChildren(true, s_damageScratch);
                foreach (var damage in s_damageScratch) {
                    if (damage != null && WKTContentSeeding.TryGetKey(damage, out var key) && m_killedOrchids.Contains(key))
                        Run(damage, WKTHazardCall.OrchidKill);
                }
                s_damageScratch.Clear();
            }
            if (m_printsLeft.Count == 0) return;
            level.GetComponentsInChildren(true, s_printerScratch);
            foreach (var printer in s_printerScratch) {
                if (printer != null && WKTContentSeeding.TryGetKey(printer, out var key) && m_printsLeft.TryGetValue(key, out var left))
                    s_printsLeft(printer) = left;
            }
            s_printerScratch.Clear();
        }

        /// <summary>Host only: tells a player who just joined which orchids are already dead, and what each printer has left.</summary>
        public void SendAll(WKTPlayer player) {
            foreach (var key in m_killedOrchids)
                SendTo(player, key, WKTHazardCall.OrchidKill);
            foreach (var pair in m_printsLeft)
                SendTo(player, pair.Key, WKTHazardCall.PrinterPrint, ClampByte(pair.Value));
        }

        private bool IsOrchid(UT_Damage damage) {
            if (m_isOrchid.TryGetValue(damage, out var known)) return known;
            var isOrchid = false;
            for (var current = damage.transform; current != null; current = current.parent) {
                if (!IsOrchidName(current.name)) continue;
                isOrchid = true;
                break;
            }
            m_isOrchid[damage] = isOrchid;
            return isOrchid;
        }

        /// <summary>
        /// Kills an orchid as its own damage would, once: a dead one stays as it is, so its vine never grows twice. Its
        /// <c>DamageEvent</c> fires first, as in <c>UT_Damage.Damage</c>: the rope flower in the safe room before the Nest drops
        /// its rope from that event, not from its kill.
        /// </summary>
        private static void KillOrchid(UT_Damage damage) {
            if (s_damageDead(damage)) return;
            s_damageDead(damage) = true;
            damage.DamageEvent.Invoke();
            damage.health = 0f;
            damage.Kill();
        }

        #endregion

        /// <summary>Whether a call carries a byte: a recycle's tags, a trade's reward, a printer's prints left or a claim's answer.</summary>
        private static bool CarriesByte(WKTHazardCall call) =>
            call is WKTHazardCall.RecyclerRecycle or WKTHazardCall.AltarTrade or WKTHazardCall.PrinterPrint or WKTHazardCall.PrinterAnswer;

        private void SendTo(WKTPlayer player, ulong key, WKTHazardCall call, byte tags = 0) {
            var writer = m_network.BeginMessage(WKTMessageId.HazardCall);
            writer.Put(key);
            writer.Put((byte)call);
            if (CarriesByte(call))
                writer.Put(tags);
            m_network.SendToPlayer(player, writer, SendType.Reliable);
        }

        private void Broadcast(MonoBehaviour hazard, WKTHazardCall call, WKTPlayer? except, byte tags = 0) {
            if (!WKTContentSeeding.TryGetKey(hazard, out var key)) return;
            var writer = m_network.BeginMessage(WKTMessageId.HazardCall);
            writer.Put(key);
            writer.Put((byte)call);
            if (CarriesByte(call))
                writer.Put(tags);
            if (m_sync.IsHost)
                m_network.Broadcast(writer, SendType.Reliable, except);
            else
                m_network.SendToHost(writer, SendType.Reliable);
        }

        public void OnHazardCall(WKTPlayer sender, NetDataReader reader) {
            if (!reader.TryGetULong(out var key) || !reader.TryGetByte(out var callByte) || callByte > (byte)WKTHazardCall.HandholdGranted) return;
            var call = (WKTHazardCall)callByte;
            byte tags = 0;
            if (CarriesByte(call) && !reader.TryGetByte(out tags)) return;
            if (m_sync.IsHost) {
                // Only flashes, orchid kills, prints and grabs come from clients: the host decides walls and lightning.
                if (sender.IsHost || call is not (WKTHazardCall.FlowerFlash or WKTHazardCall.OrchidKill or WKTHazardCall.PrinterPrint or
                        WKTHazardCall.HandholdTaken or WKTHazardCall.PrinterClaim)) return;
            }
            else if (!sender.IsHost) return;
            if (call == WKTHazardCall.OrchidKill)
                m_killedOrchids.Add(key);
            var hazard = Find(key, call);
            if (hazard == null) {
                // A printer not built here yet starts with what it has left.
                if (call == WKTHazardCall.PrinterPrint && !m_sync.IsHost)
                    m_printsLeft[key] = tags;
                return;
            }
            if (m_sync.IsHost) {
                switch (call) {
                    case WKTHazardCall.PrinterClaim when hazard is ENV_ItemPrinter printer:
                        var lent = AvailablePrints(key, printer) > 0;
                        if (lent)
                            m_printLeases.Add(new PrintLease(key, sender.Id, Time.unscaledTime));
                        SendTo(sender, key, WKTHazardCall.PrinterAnswer, lent ? (byte)1 : (byte)0);
                        return;
                    case WKTHazardCall.PrinterPrint when hazard is ENV_ItemPrinter printer:
                        EndLease(key, sender.Id);
                        var left = Math.Max(PrintsLeft(key, printer) - 1, 0);
                        m_printsLeft[key] = left;
                        tags = ClampByte(left);
                        break;
                    case WKTHazardCall.HandholdTaken when hazard is CL_Handhold handhold:
                        // Someone else took it first: their take already reached everyone, this one's copy goes with it.
                        if (!TryTakeGrant(handhold, sender.Id)) return;
                        SendTo(sender, key, WKTHazardCall.HandholdGranted);
                        break;
                }
                Broadcast(hazard, call, sender, tags);
            }
            Run(hazard, call, tags);
        }

        private void Run(MonoBehaviour hazard, WKTHazardCall call, byte tags = 0) {
            m_replaying = true;
            try {
                switch (call) {
                    case WKTHazardCall.DeathwallStart when hazard is DEN_DeathwallManager manager:
                        manager.StartIfNoneActive();
                        break;
                    case WKTHazardCall.LightningStrike when hazard is ENV_LightningDischarge lightning && !m_sync.IsHost:
                        if (s_discharge?.Invoke(lightning, null) is IEnumerator strike)
                            lightning.StartCoroutine(strike);
                        break;
                    case WKTHazardCall.FlowerFlash when hazard is ENV_Flashflower flower:
                        flower.StartFlash();
                        break;
                    case WKTHazardCall.OrchidKill when hazard is UT_Damage damage:
                        KillOrchid(damage);
                        break;
                    case WKTHazardCall.RecyclerRecycle when hazard is ENV_Recycler recycler && !m_sync.IsHost:
                        recycler.recycleEvent.Invoke();
                        RunRecycleEvents(recycler, tags);
                        break;
                    case WKTHazardCall.RecyclerCash when hazard is ENV_Recycler recycler && !m_sync.IsHost:
                        recycler.cashEvent.Invoke();
                        break;
                    case WKTHazardCall.AltarPlace or WKTHazardCall.AltarDeny or WKTHazardCall.AltarReceive or WKTHazardCall.AltarTrade
                        when hazard is ENV_RhoAltar altar && !m_sync.IsHost:
                        WKTRhoAltars.Replay(altar, call, tags);
                        break;
                    case WKTHazardCall.PrinterPrint when hazard is ENV_ItemPrinter printer:
                        if (WKTContentSeeding.TryGetKey(printer, out var printerKey))
                            m_printsLeft[printerKey] = tags;
                        s_printsLeft(printer) = tags;
                        break;
                    case WKTHazardCall.PrinterAnswer when hazard is ENV_ItemPrinter printer:
                        AnswerClaim(printer, tags != 0);
                        break;
                    case WKTHazardCall.HandholdTaken when hazard is CL_Handhold handhold:
                        UseUpGrants(handhold);
                        if (WKTContentSeeding.TryGetKey(handhold, out var takenKey))
                            m_pendingGrants.Remove(takenKey);
                        break;
                    case WKTHazardCall.HandholdGranted when hazard is CL_Handhold handhold:
                        if (WKTContentSeeding.TryGetKey(handhold, out var grantedKey) && m_pendingGrants.TryGetValue(grantedKey, out var grab)) {
                            m_pendingGrants.Remove(grantedKey);
                            grab.Grant.GiveItem(grab.Player, grab.Hand);
                        }
                        break;
                }
            }
            finally {
                m_replaying = false;
            }
        }

        /// <summary>Client only: the host answered the local player's ask for a print, which prints now if it lent one.</summary>
        private void AnswerClaim(ENV_ItemPrinter printer, bool lent) {
            if (m_claimCard == null || !WKTContentSeeding.TryGetKey(printer, out var key) || key != m_claimKey) return;
            var card = m_claimCard;
            m_claimCard = null;
            if (!lent) {
                WKTToast.Show("That printer is out of material: another player printed first.");
                return;
            }
            m_grantedPrint = key;
            m_grantedSince = Time.unscaledTime;
            card.PurchaseUpgrade();
        }

        /// <summary>What giving its item does to a handhold, as <c>HandholdModule_GrantItemOnRelease.GiveItem</c> does it, without the item.</summary>
        private static void UseUpGrants(CL_Handhold handhold) {
            if (handhold.modules == null) return;
            foreach (var module in handhold.modules) {
                if (module is not HandholdModule_GrantItemOnRelease grant) continue;
                if (grant.onlyOneHand)
                    s_grantReleased(grant) = true;
                if (!grant.destroyOnRelease) continue;
                s_grantDestroyed(grant) = true;
                s_destroyNextFrame(handhold) = true;
            }
        }

        /// <summary>
        /// Runs here the part of a recycler's per-tag events that went off on the host which only belongs to the recycler (see
        /// <see cref="WKTEntityEvents.Sort"/>): what they show, and its own stopping. Its drone spawner and score stay the host's.
        /// </summary>
        private static void RunRecycleEvents(ENV_Recycler recycler, byte tags) {
            for (var i = 0; i < recycler.recycleEvents.Count && i < 8; i++) {
                if ((tags & (1 << i)) == 0) continue;
                var unityEvent = recycler.recycleEvents[i].recycleUnityEvent;
                var masks = WKTEntityEvents.Sort(unityEvent, recycler.transform);
                for (var j = 0; j < unityEvent.GetPersistentEventCount(); j++) {
                    if (unityEvent.GetPersistentTarget(j) is UT_ScoreSetter)
                        masks = masks.WithSkipped(j);
                }
                WKTUnityEventFields.InvokeFiltered(unityEvent, null, masks, false);
            }
        }

        /// <summary>The hazard with this content key, found once by searching that hazard's type.</summary>
        private MonoBehaviour? Find(ulong key, WKTHazardCall call) {
            if (m_byKey.TryGetValue(key, out var known) && known != null) return known;
            MonoBehaviour[] candidates = call switch {
                WKTHazardCall.DeathwallStart => Object.FindObjectsByType<DEN_DeathwallManager>(FindObjectsInactive.Include, FindObjectsSortMode.None),
                WKTHazardCall.LightningStrike => Object.FindObjectsByType<ENV_LightningDischarge>(FindObjectsInactive.Include, FindObjectsSortMode.None),
                WKTHazardCall.OrchidKill => Object.FindObjectsByType<UT_Damage>(FindObjectsInactive.Include, FindObjectsSortMode.None),
                WKTHazardCall.RecyclerRecycle or WKTHazardCall.RecyclerCash =>
                    Object.FindObjectsByType<ENV_Recycler>(FindObjectsInactive.Include, FindObjectsSortMode.None),
                WKTHazardCall.AltarPlace or WKTHazardCall.AltarDeny or WKTHazardCall.AltarReceive or WKTHazardCall.AltarTrade =>
                    Object.FindObjectsByType<ENV_RhoAltar>(FindObjectsInactive.Include, FindObjectsSortMode.None),
                WKTHazardCall.PrinterPrint or WKTHazardCall.PrinterClaim or WKTHazardCall.PrinterAnswer =>
                    Object.FindObjectsByType<ENV_ItemPrinter>(FindObjectsInactive.Include, FindObjectsSortMode.None),
                WKTHazardCall.HandholdTaken or WKTHazardCall.HandholdGranted =>
                    Object.FindObjectsByType<CL_Handhold>(FindObjectsInactive.Include, FindObjectsSortMode.None),
                _ => Object.FindObjectsByType<ENV_Flashflower>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            };
            foreach (var candidate in candidates) {
                if (candidate == null || !WKTContentSeeding.TryGetKey(candidate, out var candidateKey)) continue;
                m_byKey[candidateKey] = candidate;
            }
            return m_byKey.TryGetValue(key, out known) ? known : null;
        }

        /// <summary>A print the host lent a client, not yet printed.</summary>
        public readonly struct PrintLease {
            public readonly ulong Key;
            public readonly byte Player;
            public readonly float Since;

            public PrintLease(ulong key, byte player, float since) {
                Key = key;
                Player = player;
                Since = since;
            }
        }

        private readonly struct PendingGrant {
            public readonly HandholdModule_GrantItemOnRelease Grant;
            public readonly ENT_Player Player;
            public readonly ENT_Player.Hand Hand;
            public readonly float Since;

            public PendingGrant(HandholdModule_GrantItemOnRelease grant, ENT_Player player, ENT_Player.Hand hand, float since) {
                Grant = grant;
                Player = player;
                Hand = hand;
                Since = since;
            }
        }

        private readonly struct PendingWall {
            public readonly DEN_DeathwallManager Manager;
            public readonly float Threshold;
            /// <summary>1 when the route climbs, -1 when it goes down (see <see cref="AllPassed"/>).</summary>
            public readonly float Direction;
            public readonly float Since;

            public PendingWall(DEN_DeathwallManager manager, float threshold, float direction, float since) {
                Manager = manager;
                Threshold = threshold;
                Direction = direction;
                Since = since;
            }
        }
    }
}
