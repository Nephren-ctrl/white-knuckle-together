using System.Collections;
using HarmonyLib;
using Steamworks.Data;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    internal sealed class WKTGantryFights {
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

        public static bool BeforeUpdate(Sequence_GantryFight sequence, out bool reached) {
            reached = true;
            if (WKTWorldSync.Instance == null || sequence.gantryTurret == null) return true;
            if (WKTWorldSync.IsPuppet(sequence.gantryTurret)) return false;
            reached = s_hasReached(sequence);
            return true;
        }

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

        private static IEnumerator LaunchDrone(DEN_GantryTurret gantry, Transform location) {
            yield return s_droneDelay;
            if (gantry == null || location == null) yield break;
            var drone = Object.Instantiate(gantry.drones, location.position, location.rotation);
            yield return null;
            if (drone != null)
                drone.AddForce(Vector3.up * c_drone_launch_force);
        }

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

        public static void OnStopSimulating(GameEntity entity) {
            if (entity is DEN_GantryTurret gantry)
                CL_GameManager.GetPerRunData<DEN_GantryTurret.Shared>()?.huntingTurrets.Remove(gantry);
        }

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
