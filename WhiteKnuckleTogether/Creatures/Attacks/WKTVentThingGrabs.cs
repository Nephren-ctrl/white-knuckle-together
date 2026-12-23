using System;
using HarmonyLib;
using UnityEngine;

namespace WhiteKnuckleTogether {
    /// <summary>
    /// The Vent Thing grabbing any player in a synced co-op run, not only the host's. It is simulated by the host, and the
    /// game picks its target once, in <c>Awake</c>, then only acts on a grab when the target is the local player:
    /// <list type="bullet">
    /// <item>While its hand holds nobody, the host points it at the nearest player again (see <see cref="WKTTargets"/>).</item>
    /// <item>Its "is the target the player" checks also accept the engaged player's stand-in (<see cref="WKTPlayerProxy"/>), so
    /// the grab's effects reach them, as for other enemies.</item>
    /// <item>The grab's screen effects (the vignettes and the hand over the camera) are the held player's: the host shows them
    /// only when it is held itself, and the held player's machine shows them from the state the host sends (see
    /// <see cref="WKTVentThingPresenter"/>).</item>
    /// </list>
    /// </summary>
    internal static class WKTVentThingGrabs {
        /// <summary>From <c>DEN_VentThing.LateUpdate</c>: a player looking at the hand scares it off within these distances and angle.</summary>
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

        /// <summary>Host: points a Vent Thing whose hand holds nobody at the nearest player, and keeps one that holds someone on them.</summary>
        public static void Retarget(DEN_VentThing thing) {
            if (!WKTPlayerPositions.IsCoveringAllPlayers) return;
            // Whoever it holds stays its target until it lets go.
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

        /// <summary>
        /// Lets go of a held player who died or left. The game never does: the hand would stay on their body, and every other
        /// Vent Thing would keep retreating while <c>playerIsGrabbed</c> is set.
        /// </summary>
        private static void LetGo(DEN_VentThing thing, GameEntity? held) {
            if (held != null)
                WKTTargets.Assign(thing, held is WKTPlayerProxy proxy ? proxy.PlayerId : WKTTargets.LOCAL);
            thing.DropTarget(false);
            s_playerIsGrabbed() = false;
        }

        /// <summary>Host: whether the Vent Thing holds remote player <paramref name="playerId"/>.</summary>
        public static bool IsHolding(DEN_VentThing thing, byte playerId) =>
            s_hasGrabbedTarget(thing) && s_targetEntity(thing) is WKTPlayerProxy proxy && proxy.PlayerId == playerId;

        /// <summary>Replaces <c>targetEntity == ENT_Player.playerObject</c>: the target is the player the Vent Thing engages.</summary>
        public static bool IsEngagedPlayer(GameEntity? entity, DEN_VentThing self) {
            if (entity == null) return false;
            if (entity == ENT_Player.playerObject) return true;
            return entity is WKTPlayerProxy && WKTTargets.TransformFor(self) == entity.transform;
        }

        /// <summary>Replaces the grab's <c>CL_UIManager.SetVignetteTarget</c>: only on the held player's own screen.</summary>
        public static void SetVignetteTarget(CL_UIManager ui, string name, float value, DEN_VentThing self) {
            if (WKTTargets.TargetOf(self) == WKTTargets.LOCAL)
                ui.SetVignetteTarget(name, value);
        }

        /// <summary>Replaces reading <c>CL_CameraControl.Shake</c> in the grab: only the held player's own camera shakes.</summary>
        public static Action<float> ShakeOf(DEN_VentThing self) => WKTTargets.TargetOf(self) == WKTTargets.LOCAL ? CL_CameraControl.Shake : s_noShake;

        /// <summary>
        /// Host, after the Vent Thing's own update: while it goes for another player, its hand shows as the hand in the world,
        /// never as the hand over the host's camera.
        /// </summary>
        public static void ShowHandForOthers(DEN_VentThing thing) {
            if (!WKTPlayerPositions.IsCoveringAllPlayers) return;
            var heldHere = WKTTargets.TargetOf(thing) == WKTTargets.LOCAL;
            if (thing.handSpriteRenderer != null && thing.handSpriteRenderer.enabled != heldHere)
                thing.handSpriteRenderer.enabled = heldHere;
            if (heldHere) return;
            // PullTarget turned the held player's stand-in, which must keep facing as their body does; their own machine turns them.
            if (s_targetEntity(thing) is WKTPlayerProxy proxy && proxy != null)
                proxy.transform.localRotation = Quaternion.identity;
            if (s_hasGrabbedTarget(thing) && thing.handRenderer != null && !thing.handRenderer.activeSelf)
                thing.handRenderer.SetActive(true);
        }

        /// <summary>
        /// Host, after the Vent Thing's own update: the tension loop, which is not positional, is the held player's alone. The
        /// game raises every Vent Thing's while anyone is held.
        /// </summary>
        public static void MuteTensionForOthers(DEN_VentThing thing) {
            if (!WKTPlayerPositions.IsCoveringAllPlayers || !s_playerIsGrabbed() || WKTTargets.TargetOf(s_grabberVentThing()) == WKTTargets.LOCAL) return;
            thing.clipHandler.GetGroup("hand")?.GetSet("tension")?.SetVolume(0f);
        }

        /// <summary>
        /// Host, after the Vent Thing's own update: its hand backs off when any living player looks at it, as the game's
        /// <c>LateUpdate</c> only does for its target (see <see cref="WKTTargets.CanSeeTargetOf"/>), if the hand can see them.
        /// Its retreat sound plays when any player is near the hand, whoever scared it off.
        /// </summary>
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
                // The stand-in's head only turns with the body; the remote player's own head also has their pitch.
                var forward = proxy.Remote != null ? proxy.Remote.Head.forward : head.forward;
                watched = IsWatching(WKTPlayerPositions.GetRemotePosition(i), head.position, forward, hand, body) && thing.sight.CanSeeTarget(proxy.transform);
            }
            if (!watched) return;
            // The game's own back-off, as for its target.
            s_retreatTime(thing) = c_retreat_time;
            s_retreating(thing) = true;
            s_targetWaypointIndex(thing) = 0;
            PlayFear(thing, hand);
        }

        /// <summary>Whether the game's own back-off, set off by its target this far from the hand, made no sound.</summary>
        public static bool IsSilentBackOff(float targetDistance) => targetDistance is >= c_fear_distance and < WATCH_HAND_DISTANCE;

        private static void PlayFear(DEN_VentThing thing, Vector3 hand) {
            if (WKTPlayerPositions.DistanceToNearest(ENT_Player.GetPlayer().transform.position, hand) < c_fear_distance)
                thing.clipHandler.PlaySound("hand:fear", hand);
        }

        /// <summary>Whether a player at <paramref name="player"/>, looking along <paramref name="forward"/> from <paramref name="head"/>, scares the hand off.</summary>
        public static bool IsWatching(Vector3 player, Vector3 head, Vector3 forward, Vector3 hand, Vector3 body) =>
            (hand - player).sqrMagnitude < WATCH_HAND_DISTANCE * WATCH_HAND_DISTANCE && (body - player).sqrMagnitude > WATCH_BODY_DISTANCE * WATCH_BODY_DISTANCE &&
            Vector3.Angle(forward, (hand - head).normalized) < WATCH_ANGLE;
    }
}
