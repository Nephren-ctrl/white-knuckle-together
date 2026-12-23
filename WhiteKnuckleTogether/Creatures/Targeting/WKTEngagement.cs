using DarkMachine.AI;
using HarmonyLib;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTEngagement {
        private const float c_memory = 4f;
        private static readonly AccessTools.FieldRef<DEN_Bloodbug, DEN_Bloodbug.Target> s_bloodbugTarget =
            AccessTools.FieldRefAccess<DEN_Bloodbug, DEN_Bloodbug.Target>("bloodbugTarget");
        private static readonly AccessTools.FieldRef<DEN_Drone, DEN_Drone.Target> s_droneTarget = AccessTools.FieldRefAccess<DEN_Drone, DEN_Drone.Target>("droneTarget");

        public static bool Supports(GameEntity? entity) => entity != null && WKTEngagementKinds.Of(entity.GetType()) != WKTEngagementKind.None;

        public static Transform? ReadTarget(GameEntity entity) {
            switch (WKTEngagementKinds.Of(entity.GetType())) {
                case WKTEngagementKind.TargetComponent:
                    var component = GetTargetComponent(entity);
                    return component != null && component.HasTarget() ? component.target.targetTransform : null;
                case WKTEngagementKind.Bloodbug:
                    return s_bloodbugTarget((DEN_Bloodbug)entity)?.transform;
                case WKTEngagementKind.Drone:
                    return s_droneTarget((DEN_Drone)entity)?.transform;
                default:
                    return null;
            }
        }

        public static void SetTarget(GameEntity entity, Transform? target) {
            switch (WKTEngagementKinds.Of(entity.GetType())) {
                case WKTEngagementKind.TargetComponent:
                    var component = GetTargetComponent(entity);
                    if (component == null) return;
                    if (target != null)
                        component.SetTarget(target);
                    else
                        component.target.Clear();
                    break;
                case WKTEngagementKind.Bloodbug:
                    var bloodbug = (DEN_Bloodbug)entity;
                    SetRecord(s_bloodbugTarget(bloodbug), target, bloodbug.loseTargetTimer);
                    break;
                case WKTEngagementKind.Drone:
                    var drone = (DEN_Drone)entity;
                    SetRecord(s_droneTarget(drone), target, drone.loseTargetTimer);
                    break;
                default:
                    return;
            }
            var ai = (AIGameEntity)entity;
            ai.target = target;
            if (target != null && ai.sight != null)
                ai.sight.SetTargetAsVisible(target, c_memory);
        }

        public static byte PlayerOf(Transform? target, byte localId) {
            if (target == null) return WKTEntityAuthority.NOBODY;
            var proxy = target.GetComponentInParent<WKTPlayerProxy>();
            if (proxy != null) return proxy.PlayerId;
            var player = target.GetComponentInParent<ENT_Player>();
            return player != null && player == ENT_Player.playerObject ? localId : WKTEntityAuthority.NOBODY;
        }

        private static void SetRecord(DEN_Bloodbug.Target? record, Transform? target, float memory) {
            if (record == null) return;
            if (target == null) {
                record.Clear();
                return;
            }
            record.transform = target;
            record.tagger = target.GetComponentInParent<ObjectTagger>();
            record.entity = target.GetComponentInParent<GameEntity>();
            record.isVisible = true;
            record.lastSighted = target.position;
            record.lastSightedTimer = memory;
        }

        private static void SetRecord(DEN_Drone.Target? record, Transform? target, float memory) {
            if (record == null) return;
            if (target == null) {
                record.Clear();
                return;
            }
            record.transform = target;
            record.tagger = target.GetComponentInParent<ObjectTagger>();
            record.entity = target.GetComponentInParent<GameEntity>();
            record.isVisible = true;
            record.lastSighted = target.position;
            record.lastSightedTimer = memory;
        }

        public static bool IsLatched(GameEntity? entity) => entity is DEN_Hopper_Tick { attachModel: { activeSelf: true } };

        public static AITargetComponent? GetTargetComponent(GameEntity entity) =>
            entity switch {
                DEN_BasicDenizen basic => basic.targetComponent,
                DEN_BasicNavigator navigator => navigator.targetComponent,
                DEN_BasicFlier flier => flier.targetComponent,
                _ => null
            };
    }
}
