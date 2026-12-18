using System.Collections;
using HarmonyLib;
using Steamworks.Data;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    /// <summary>
    /// The Core's gantry boss fight (<c>Sequence_GantryFight</c>) in a synced co-op run, one fight for everyone:
    /// <list type="bullet">
    /// <item>Pulling a fuel cell out counts through the host (see <see cref="WKTDoorSync"/>), so every machine moves on to the
    /// same battery stage and seals the batteries alike.</item>
    /// <item>The sequence steers the gantry, so it only runs where the gantry is simulated. Once the gantry reaches a stage's
    /// spot there, every machine is told: the battery lever unlocks, the stage's reach event plays, and each player within
    /// the game's 8 m of the gantry is thrown off as in singleplayer.</item>
    /// </list>
    /// Whoever takes the gantry over carries on from the same stage. Owned by <see cref="WKTWorldSync"/>.
    /// </summary>
    internal sealed class WKTGantryFights {
        /// <summary>How close to the gantry the game throws its player off when it reaches a stage's spot.</summary>
        public const float LAUNCH_RADIUS = 8f;
        private static readonly WaitForSeconds s_leverDelay = new(2f);
        private static readonly AccessTools.FieldRef<Sequence_GantryFight, int> s_currentEvent =
            AccessTools.FieldRefAccess<Sequence_GantryFight, int>("currentBatteryEventID");
        private static readonly AccessTools.FieldRef<Sequence_GantryFight, bool> s_hasReached =
            AccessTools.FieldRefAccess<Sequence_GantryFight, bool>("hasReachedTargetPosition");
        private static readonly AccessTools.FieldRef<DEN_GantryTurret, Sequence_GantryFight> s_sequence =
            AccessTools.FieldRefAccess<DEN_GantryTurret, Sequence_GantryFight>("gantrySequenceController");
        private readonly WKTWorldSync m_sync;
        private readonly WKTNetwork m_network;

        public WKTGantryFights(WKTWorldSync sync, WKTNetwork network) {
            m_sync = sync;
            m_network = network;
        }

        /// <summary>
        /// Before the sequence's <c>Update</c>. False skips it on machines that only show the gantry. <paramref name="reached"/>
        /// is whether its current stage was already reached, so <see cref="AfterUpdate"/> only reports a new one.
        /// </summary>
        public static bool BeforeUpdate(Sequence_GantryFight sequence, out bool reached) {
            reached = true;
            if (WKTWorldSync.Instance == null || sequence.gantryTurret == null) return true;
            if (WKTWorldSync.IsPuppet(sequence.gantryTurret)) return false;
            reached = s_hasReached(sequence);
            return true;
        }

        /// <summary>After the sequence's <c>Update</c> where the gantry is simulated: tells everyone it just reached its stage's spot.</summary>
        public static void AfterUpdate(Sequence_GantryFight sequence, bool wasReached) {
            var fights = WKTWorldSync.Instance?.GantryFights;
            if (fights == null || wasReached || !s_hasReached(sequence) || !sequence.gantryTurret.TryGetComponent<WKTNetIdentity>(out var identity) ||
                identity.Handle == 0) return;
            var writer = fights.m_network.BeginMessage(WKTMessageId.GantryReach);
            writer.Put(identity.Handle);
            writer.Put((byte)s_currentEvent(sequence));
            if (fights.m_sync.IsHost)
                fights.m_network.Broadcast(writer, SendType.Reliable);
            else
                fights.m_network.SendToHost(writer, SendType.Reliable);
        }

        /// <summary>The gantry reached a stage's spot where it is simulated. The host passes a client's on to the others.</summary>
        public void OnReach(WKTPlayer sender, NetDataReader reader) {
            if (!reader.TryGetUShort(out var handle) || !reader.TryGetByte(out var stage)) return;
            if (m_sync.IsHost) {
                if (sender.IsHost) return;
                var writer = m_network.BeginMessage(WKTMessageId.GantryReach);
                writer.Put(handle);
                writer.Put(stage);
                m_network.Broadcast(writer, SendType.Reliable, sender);
            }
            else if (!sender.IsHost) return;
            if (!m_sync.TryGetIdentity(handle, out var identity) || identity!.Entity is not DEN_GantryTurret gantry || s_sequence(gantry) is not { } sequence) return;
            Reach(sequence, gantry, stage);
        }

        /// <summary>What reaching a stage's spot does on a machine that only shows the gantry, as the sequence's own Update does.</summary>
        private static void Reach(Sequence_GantryFight sequence, DEN_GantryTurret gantry, int stage) {
            var stages = sequence.batteryRemovalEvents;
            if (s_currentEvent(sequence) != stage || s_hasReached(sequence) || stages == null || stage < 0 || stage >= stages.Count) return;
            s_hasReached(sequence) = true;
            sequence.StartCoroutine(UnlockLeverOnceThrownOff(sequence, gantry));
            var battery = stages[stage];
            if (battery.launchPlayer && ENT_Player.playerObject is { dead: false } player && battery.playerLaunchPosition != null &&
                Vector3.Distance(player.transform.position, gantry.transform.position) < LAUNCH_RADIUS) {
                player.DropHang(0.5f);
                player.GetSoftParent().Unparent();
                player.SetForce((battery.playerLaunchPosition.position - gantry.transform.position).normalized * 2f + Vector3.up * 0.5f);
                player.Damage(battery.launchDamageInfo.CopyDamageInfo());
            }
            if (sequence.batteryLever != null)
                sequence.batteryLever.ForceAngle(sequence.batteryLever.initialAngle);
            battery.reachEvent?.Invoke();
        }

        /// <summary>As the sequence does: the gantry stops carrying players for a moment, then the lever unlocks.</summary>
        private static IEnumerator UnlockLeverOnceThrownOff(Sequence_GantryFight sequence, DEN_GantryTurret gantry) {
            var zone = gantry.GetComponentInChildren<UT_SoftParentZone>();
            if (zone == null) yield break;
            zone.enabled = false;
            yield return s_leverDelay;
            var lever = sequence.batteryLever;
            if (lever != null) {
                lever.SetLocked(false);
                lever.SetInteractable(true);
            }
            zone.enabled = true;
        }
    }
}
