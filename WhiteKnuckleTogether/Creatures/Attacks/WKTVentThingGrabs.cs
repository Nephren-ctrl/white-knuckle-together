using System;
using HarmonyLib;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTVentThingGrabs {
        public const float WATCH_HAND_DISTANCE = 15f;
        public const float WATCH_BODY_DISTANCE = 8f;
        public const float WATCH_ANGLE = 45f;
        private const float c_retreat_time = 2.5f;
        private const float c_fear_distance = 10f;
        private static readonly AccessTools.FieldRef<DEN_VentThing, bool> s_hasGrabbedTarget = AccessTools.FieldRefAccess<DEN_VentThing, bool>("hasGrabbedTarget");
        private static readonly Action<float> s_noShake = _ => { };
        private static readonly AccessTools.FieldRef<DEN_VentThing, GameEntity?> s_targetEntity = AccessTools.FieldRefAccess<DEN_VentThing, GameEntity?>("targetEntity");
        private static readonly AccessTools.FieldRef<DEN_VentThing, bool> s_retreating = AccessTools.FieldRefAccess<DEN_VentThing, bool>("retreating");
        private static readonly AccessTools.FieldRef<DEN_VentThing, float> s_retreatTime = AccessTools.FieldRefAccess<DEN_VentThing, float>("retreatTime");
        private static readonly AccessTools.FieldRef<DEN_VentThing, int> s_targetWaypointIndex = AccessTools.FieldRefAccess<DEN_VentThing, int>("targetWaypointIndex");
        private static readonly AccessTools.FieldRef<DEN_VentThing, float> s_targetDistance = AccessTools.FieldRefAccess<DEN_VentThing, float>("targetDistance");
        private static readonly AccessTools.FieldRef<DEN_VentThing?> s_grabberVentThing = AccessTools.StaticFieldRefAccess<DEN_VentThing?>(AccessTools.Field(typeof(DEN_VentThing), "grabberVentThing"));
        private static readonly AccessTools.FieldRef<bool> s_playerIsGrabbed = AccessTools.StaticFieldRefAccess<bool>(AccessTools.Field(typeof(DEN_VentThing), "playerIsGrabbed"));

        public static void Retarget(DEN_VentThing thing) {
            if (!WKTPlayerPositions.IsCoveringAllPlayers) return;
            var holding = s_hasGrabbedTarget(thing);
            var held = s_targetEntity(thing);
            if (holding && (held == null || held.dead)) {
                LetGo(thing, held);
                holding = false;
            }
            WKTTargets.Pin(thing, holding);
            if (holding) return;
            var target = WKTTargets.TransformFor(thing);
            if (target != null && target != thing.target)
                thing.SetTarget(target);
        }

        private static void LetGo(DEN_VentThing thing, GameEntity? held) {
            if (held != null)
                WKTTargets.Assign(thing, held is WKTPlayerProxy proxy ? proxy.PlayerId : WKTTargets.LOCAL);
            thing.DropTarget(false);
            s_playerIsGrabbed() = false;
        }

        public static bool IsHolding(DEN_VentThing thing, byte playerId) =>
            s_hasGrabbedTarget(thing) && s_targetEntity(thing) is WKTPlayerProxy proxy && proxy.PlayerId == playerId;

        public static bool IsEngagedPlayer(GameEntity? entity, DEN_VentThing self) {
            if (entity == null) return false;
            if (entity == ENT_Player.playerObject) return true;
            return entity is WKTPlayerProxy && WKTTargets.TransformFor(self) == entity.transform;
        }

        public static void SetVignetteTarget(CL_UIManager ui, string name, float value, DEN_VentThing self) {
            if (WKTTargets.TargetOf(self) == WKTTargets.LOCAL)
                ui.SetVignetteTarget(name, value);
        }

        public static Action<float> ShakeOf(DEN_VentThing self) => WKTTargets.TargetOf(self) == WKTTargets.LOCAL ? CL_CameraControl.Shake : s_noShake;

        public static void ShowHandForOthers(DEN_VentThing thing) {
            if (!WKTPlayerPositions.IsCoveringAllPlayers) return;
            var heldHere = WKTTargets.TargetOf(thing) == WKTTargets.LOCAL;
            if (thing.handSpriteRenderer != null && thing.handSpriteRenderer.enabled != heldHere)
                thing.handSpriteRenderer.enabled = heldHere;
            if (heldHere) return;
            if (s_targetEntity(thing) is WKTPlayerProxy proxy && proxy != null)
                proxy.transform.localRotation = Quaternion.identity;
            if (s_hasGrabbedTarget(thing) && thing.handRenderer != null && !thing.handRenderer.activeSelf)
                thing.handRenderer.SetActive(true);
        }

        public static void MuteTensionForOthers(DEN_VentThing thing) {
            if (!WKTPlayerPositions.IsCoveringAllPlayers || !s_playerIsGrabbed() || WKTTargets.TargetOf(s_grabberVentThing()) == WKTTargets.LOCAL) return;
            thing.clipHandler.GetGroup("hand")?.GetSet("tension")?.SetVolume(0f);
        }

        public static void BackOffWhenWatched(DEN_VentThing thing, bool wasRetreating) {
            if (!WKTPlayerPositions.IsCoveringAllPlayers || thing.dead || s_hasGrabbedTarget(thing) || thing.hand == null) return;
            var hand = thing.hand.position;
            if (s_retreating(thing)) {
                if (!wasRetreating && !s_playerIsGrabbed() && IsSilentBackOff(s_targetDistance(thing)))
                    PlayFear(thing, hand);
                return;
            }
            var body = thing.transform.position;
            var target = WKTTargets.TargetOf(thing);
            var watched = false;
            var local = ENT_Player.playerObject;
            if (target != WKTTargets.LOCAL && local != null && !local.dead && local.cam != null) {
                var head = local.cam.transform;
                watched = IsWatching(local.transform.position, head.position, head.forward, hand, body) && thing.sight.CanSeeTarget(local.transform);
            }
            for (var i = 0; i < WKTPlayerPositions.RemoteCount && !watched; i++) {
                var id = WKTPlayerPositions.GetRemoteId(i);
                if (id == target || WKTPlayerPositions.IsRemoteDead(i) || !WKTPlayerProxy.TryGet(id, out var proxy)) continue;
                var head = proxy!.Head.transform;
                var forward = proxy.Remote != null ? proxy.Remote.Head.forward : head.forward;
                watched = IsWatching(WKTPlayerPositions.GetRemotePosition(i), head.position, forward, hand, body) && thing.sight.CanSeeTarget(proxy.transform);
            }
            if (!watched) return;
            s_retreatTime(thing) = c_retreat_time;
            s_retreating(thing) = true;
            s_targetWaypointIndex(thing) = 0;
            PlayFear(thing, hand);
        }

        public static bool IsSilentBackOff(float targetDistance) => targetDistance is >= c_fear_distance and < WATCH_HAND_DISTANCE;

        private static void PlayFear(DEN_VentThing thing, Vector3 hand) {
            if (WKTPlayerPositions.DistanceToNearest(ENT_Player.GetPlayer().transform.position, hand) < c_fear_distance)
                thing.clipHandler.PlaySound("hand:fear", hand);
        }

        public static bool IsWatching(Vector3 player, Vector3 head, Vector3 forward, Vector3 hand, Vector3 body) =>
            (hand - player).sqrMagnitude < WATCH_HAND_DISTANCE * WATCH_HAND_DISTANCE && (body - player).sqrMagnitude > WATCH_BODY_DISTANCE * WATCH_BODY_DISTANCE &&
            Vector3.Angle(forward, (hand - head).normalized) < WATCH_ANGLE;
    }
}
