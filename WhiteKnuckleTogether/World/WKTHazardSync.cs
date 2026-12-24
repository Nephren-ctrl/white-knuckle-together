using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;
using Object = UnityEngine.Object;
using SendType = Steamworks.Data.SendType;

namespace WhiteKnuckleTogether {
    public enum WKTHazardCall : byte {
        DeathwallStart,
        LightningStrike,
        FlowerFlash,
        OrchidKill,
        RecyclerRecycle,
        RecyclerCash,
        AltarPlace,
        AltarDeny,
        AltarReceive,
        AltarTrade,
        PrinterPrint,
        HandholdTaken,
        PrinterClaim,
        PrinterAnswer,
        HandholdGranted,
        EggSackBreak
    }

    internal sealed class WKTHazardSync {
        public const float PASS_MARGIN = 4f;
        public const float PASS_TIMEOUT = 90f;
        public const string ORCHID_PREFIX = "ENV_SignalOrchid";
        public const float PRINT_LEASE_SECONDS = 10f;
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
        private readonly Dictionary<ulong, int> m_printsLeft = new();
        private readonly List<PrintLease> m_printLeases = new();
        private readonly Dictionary<ulong, byte> m_grantTakers = new();
        private readonly Dictionary<ulong, PendingGrant> m_pendingGrants = new();
        private bool m_replaying;
        private App_ItemPrinter_Card? m_claimCard;
        private ulong m_claimKey;
        private float m_claimSince;
        private ulong m_grantedPrint;
        private float m_grantedSince;

        public WKTHazardSync(WKTWorldSync sync, WKTNetwork network) {
            m_sync = sync;
            m_network = network;
        }

        public static bool AllPassed(ReadOnlySpan<float> livingHeights, float threshold, float direction = 1f) {
            foreach (var height in livingHeights) {
                if (height * direction < threshold) return false;
            }
            return true;
        }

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

        public bool BeforeDeathwallStart(DEN_DeathwallManager manager) {
            if (m_replaying) return true;
            if (!m_sync.IsHost) return false;
            if (!WKTContentSeeding.TryGetKey(manager, out _)) return true;
            foreach (var pending in m_pendingWalls) {
                if (pending.Manager == manager) return false;
            }
            var direction = 1f;
            if (manager.GetComponentInParent<M_Level>(true) is { } level && level.GetLevelEntrance() is { } entrance && level.GetLevelExit() is { } exit)
                direction = RouteDirection(entrance.position.y, exit.position.y);
            m_pendingWalls.Add(new PendingWall(manager, FurthestLivingHeight(direction) - PASS_MARGIN, direction, Time.time));
            return false;
        }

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

        public bool BeforeLightningTimer() => m_sync.IsHost;

        public void OnLightningStrike(ENV_LightningDischarge lightning) => Broadcast(lightning, WKTHazardCall.LightningStrike, null);

        public void OnFlowerFlash(ENV_Flashflower flower) {
            if (!m_replaying)
                Broadcast(flower, WKTHazardCall.FlowerFlash, null);
        }

        public void OnEggSackBroken(ENV_TickEggSack sack) {
            if (!m_replaying)
                Broadcast(sack, WKTHazardCall.EggSackBreak, null);
        }

        public void OnRecycler(ENV_Recycler recycler, WKTHazardCall call, byte tags = 0) => Broadcast(recycler, call, null, tags);

        public void OnAltar(ENV_RhoAltar altar, WKTHazardCall call, byte reward = 0) => Broadcast(altar, call, null, reward);

        #endregion

        #region Printers and grants

        public bool BeforePrint(App_ItemPrinter_Card card, ENV_ItemPrinter printer) {
            if (m_replaying || !WKTContentSeeding.TryGetKey(printer, out var key)) return true;
            if (m_sync.IsHost) {
                if (AvailablePrints(key, printer) > 0) return true;
                WKTToast.Show("That printer is out of material: another player is printing.");
                return false;
            }
            var now = Time.unscaledTime;
            if (m_grantedPrint == key && now - m_grantedSince < PRINT_LEASE_SECONDS / 2f) return true;
            if (m_claimCard != null && now - m_claimSince < c_answer_seconds) return false;
            m_claimCard = card;
            m_claimKey = key;
            m_claimSince = now;
            Broadcast(printer, WKTHazardCall.PrinterClaim, null);
            return false;
        }

        public void OnPrinterPrint(ENV_ItemPrinter printer) {
            if (!WKTContentSeeding.TryGetKey(printer, out var key)) return;
            if (m_grantedPrint == key)
                m_grantedPrint = 0;
            var left = Math.Max(PrintsLeft(key, printer) - 1, 0);
            m_printsLeft[key] = left;
            Broadcast(printer, WKTHazardCall.PrinterPrint, null, ClampByte(left));
        }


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

        private void EndLease(ulong key, byte player) {
            for (var i = 0; i < m_printLeases.Count; i++) {
                if (m_printLeases[i].Key != key || m_printLeases[i].Player != player) continue;
                m_printLeases.RemoveAt(i);
                return;
            }
        }

        private static byte ClampByte(int value) => (byte)Mathf.Clamp(value, 0, byte.MaxValue);

        public static bool GivesOnce(HandholdModule_GrantItemOnRelease grant) => grant.onlyOneHand || grant.destroyOnRelease;

        public bool TryTakeGrant(CL_Handhold handhold, byte player) {
            if (!WKTContentSeeding.TryGetKey(handhold, out var key)) return true;
            if (m_grantTakers.TryGetValue(key, out var taker)) return taker == player;
            m_grantTakers[key] = player;
            return true;
        }

        public bool AllowsHandholdEvent(MonoBehaviour? owner, byte player) {
            if (owner is not CL_Handhold { modules: { } modules } handhold) return true;
            foreach (var module in modules) {
                if (module is not HandholdModule_GrantItemOnRelease { destroyOnRelease: true, releaseCondition: HandholdModule_GrantItemOnRelease.ReleaseCondition.OnGrab } grant)
                    continue;
                return !s_grantReleased(grant) && !s_grantDestroyed(grant) && TryTakeGrant(handhold, player);
            }
            return true;
        }

        public bool BeforeGiveItem(HandholdModule_GrantItemOnRelease grant, CL_Handhold handhold, ENT_Player player, ENT_Player.Hand hand) {
            if (m_replaying) return true;
            if (m_sync.IsHost) return m_network.LocalPlayer is not { } local || TryTakeGrant(handhold, local.Id);
            if (!WKTContentSeeding.TryGetKey(handhold, out var key)) return true;
            if (m_pendingGrants.TryGetValue(key, out var pending) && Time.unscaledTime - pending.Since < c_answer_seconds) return false;
            m_pendingGrants[key] = new PendingGrant(grant, player, hand, Time.unscaledTime);
            Broadcast(handhold, WKTHazardCall.HandholdTaken, null);
            return false;
        }

        public void OnHandholdTaken(CL_Handhold handhold) => Broadcast(handhold, WKTHazardCall.HandholdTaken, null);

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

        public static bool IsOrchidName(string name) => name.StartsWith(ORCHID_PREFIX, StringComparison.Ordinal);

        public void OnDamageKill(UT_Damage damage) {
            if (m_replaying || !IsOrchid(damage) || !WKTContentSeeding.TryGetKey(damage, out var key)) return;
            m_killedOrchids.Add(key);
            Broadcast(damage, WKTHazardCall.OrchidKill, null);
        }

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

        private static void KillOrchid(UT_Damage damage) {
            if (s_damageDead(damage)) return;
            s_damageDead(damage) = true;
            damage.DamageEvent.Invoke();
            damage.health = 0f;
            damage.Kill();
        }

        #endregion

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
            if (!reader.TryGetULong(out var key) || !reader.TryGetByte(out var callByte) || callByte > (byte)WKTHazardCall.EggSackBreak) return;
            var call = (WKTHazardCall)callByte;
            byte tags = 0;
            if (CarriesByte(call) && !reader.TryGetByte(out tags)) return;
            if (m_sync.IsHost) {
                if (sender.IsHost || call is not (WKTHazardCall.FlowerFlash or WKTHazardCall.OrchidKill or WKTHazardCall.PrinterPrint or
                        WKTHazardCall.HandholdTaken or WKTHazardCall.PrinterClaim or WKTHazardCall.EggSackBreak)) return;
            }
            else if (!sender.IsHost) return;
            if (call == WKTHazardCall.OrchidKill)
                m_killedOrchids.Add(key);
            var hazard = Find(key, call);
            if (hazard == null) {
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
                    case WKTHazardCall.EggSackBreak when hazard is ENV_TickEggSack sack:
                        sack.Damage(null);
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

        private MonoBehaviour? Find(ulong key, WKTHazardCall call) {
            if (m_byKey.TryGetValue(key, out var known) && known != null) return known;
            MonoBehaviour[] candidates = call switch {
                WKTHazardCall.DeathwallStart => Object.FindObjectsByType<DEN_DeathwallManager>(FindObjectsInactive.Include, FindObjectsSortMode.None),
                WKTHazardCall.LightningStrike => Object.FindObjectsByType<ENV_LightningDischarge>(FindObjectsInactive.Include, FindObjectsSortMode.None),
                WKTHazardCall.OrchidKill => Object.FindObjectsByType<UT_Damage>(FindObjectsInactive.Include, FindObjectsSortMode.None),
                WKTHazardCall.EggSackBreak => Object.FindObjectsByType<ENV_TickEggSack>(FindObjectsInactive.Include, FindObjectsSortMode.None),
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
