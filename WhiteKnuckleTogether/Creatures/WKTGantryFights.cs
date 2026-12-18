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
    /// Whoever takes the gantry over carries on from the same stage. Any gantry, in a fight or roaming:
    /// <list type="bullet">
    /// <item>Its shock goes off where it is simulated, against the one player it fights. Every machine is told, and each player
    /// within its shock radius is shocked on their own machine.</item>
    /// <item>The drones it launches are world objects, which only the host makes: a client fighting the gantry asks the host.</item>
    /// </list>
    /// Owned by <see cref="WKTWorldSync"/>.
    /// </summary>
    internal sealed class WKTGantryFights {
        /// <summary>How close to the gantry the game throws its player off when it reaches a stage's spot.</summary>
        public const float LAUNCH_RADIUS = 8f;
        private const float c_drone_launch_force = 90f;
        private static readonly WaitForSeconds s_leverDelay = new(2f);
        private static readonly WaitForSeconds s_droneDelay = new(1f);
        private static readonly AccessTools.FieldRef<DEN_GantryTurret, bool> s_hasRemovedBattery =
            AccessTools.FieldRefAccess<DEN_GantryTurret, bool>("hasRemovedBattery");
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

        /// <summary>
        /// Before a gantry's <c>DroneCheck</c>. False skips it: on a puppet, which a stale entry in the game's hunting list can
        /// still reach, and on a client, which asks the host for the drones instead.
        /// </summary>
        public static bool BeforeDroneCheck(DEN_GantryTurret gantry) {
            var fights = WKTWorldSync.Instance?.GantryFights;
            if (fights == null) return true;
            if (WKTWorldSync.IsPuppet(gantry)) return false;
            if (fights.m_sync.IsHost) return true;
            if (!CanLaunch(gantry) || !gantry.targetComponent.HasTarget() || !gantry.TryGetComponent<WKTNetIdentity>(out var identity) || identity.Handle == 0) return false;
            OpenPods(gantry);
            var writer = fights.m_network.BeginMessage(WKTMessageId.GantryDrones);
            writer.Put(identity.Handle);
            fights.m_network.SendToHost(writer, SendType.Reliable);
            return false;
        }

        /// <summary>Host only: a client fighting a gantry had it launch its drones.</summary>
        public void OnDrones(WKTPlayer sender, NetDataReader reader) {
            if (!m_sync.IsHost || sender.IsHost || !reader.TryGetUShort(out var handle) || !m_sync.TryGetIdentity(handle, out var identity) ||
                identity!.Entity is not DEN_GantryTurret gantry || !CanLaunch(gantry) || gantry.drones == null) return;
            OpenPods(gantry);
            foreach (var location in gantry.spawnLocations) {
                if (location != null)
                    m_sync.StartCoroutine(LaunchDrone(gantry, location));
            }
        }

        private static bool CanLaunch(DEN_GantryTurret gantry) => gantry.allowDrones && !s_hasRemovedBattery(gantry);

        private static void OpenPods(DEN_GantryTurret gantry) {
            foreach (var pod in gantry.dronePods) {
                if (pod != null)
                    pod.SetTrigger("Spawn");
            }
        }

        /// <summary>As the game's <c>SpawnDrone</c> does, run by the world sync so a gantry in a level switched off here still launches.</summary>
        private static IEnumerator LaunchDrone(DEN_GantryTurret gantry, Transform location) {
            yield return s_droneDelay;
            if (gantry == null || location == null) yield break;
            var drone = Object.Instantiate(gantry.drones, location.position, location.rotation);
            yield return null;
            if (drone != null)
                drone.AddForce(Vector3.up * c_drone_launch_force);
        }

        /// <summary>After a gantry's <c>ShockPlayer</c> where it is simulated: tells everyone, and shocks this machine's player when the gantry fights someone else.</summary>
        public static void AfterShock(DEN_GantryTurret gantry) {
            var fights = WKTWorldSync.Instance?.GantryFights;
            if (fights == null || WKTWorldSync.IsPuppet(gantry) || !gantry.TryGetComponent<WKTNetIdentity>(out var identity) || identity.Handle == 0) return;
            var writer = fights.m_network.BeginMessage(WKTMessageId.GantryShock);
            writer.Put(identity.Handle);
            if (fights.m_sync.IsHost)
                fights.m_network.Broadcast(writer, SendType.Reliable);
            else
                fights.m_network.SendToHost(writer, SendType.Reliable);
            if (WKTTargets.EngagesRemote(gantry))
                Shock(gantry);
        }

        /// <summary>A gantry's shock went off where it is simulated. The host passes a client's on to the others.</summary>
        public void OnShock(WKTPlayer sender, NetDataReader reader) {
            if (!reader.TryGetUShort(out var handle)) return;
            if (m_sync.IsHost) {
                if (sender.IsHost) return;
                var writer = m_network.BeginMessage(WKTMessageId.GantryShock);
                writer.Put(handle);
                m_network.Broadcast(writer, SendType.Reliable, sender);
            }
            else if (!sender.IsHost) return;
            if (m_sync.TryGetIdentity(handle, out var identity) && identity!.Entity is DEN_GantryTurret gantry)
                Shock(gantry);
        }

        /// <summary>What the game's <c>ShockPlayer</c> does to its player, for this machine's player when within the shock's radius.</summary>
        private static void Shock(DEN_GantryTurret gantry) {
            if (!gantry.canShockPlayer || ENT_Player.playerObject is not { dead: false } player) return;
            var origin = gantry.transform.position;
            if (Vector3.Distance(player.transform.position, origin) >= gantry.shockRadius) return;
            var info = gantry.shockDamageInfo.CopyDamageInfo();
            info.sourceEntity = gantry;
            info.sourceObject = gantry.gameObject;
            info.position = origin;
            player.Damage(info);
            player.DropHang(1.5f);
            player.GetSoftParent().Unparent();
            player.SetDirectionalForce(Vector3.Scale(player.transform.position - origin, Vector3.right).normalized * gantry.shockForce + Vector3.up * 1.5f);
        }

        /// <summary>
        /// A gantry another machine takes over leaves the game's list of hunting gantries here, which only its own Update
        /// keeps: the Core's controllers (fire, deploy drones, weapon modules) act on that list.
        /// </summary>
        public static void OnStopSimulating(GameEntity entity) {
            if (entity is DEN_GantryTurret gantry)
                CL_GameManager.GetPerRunData<DEN_GantryTurret.Shared>()?.huntingTurrets.Remove(gantry);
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
