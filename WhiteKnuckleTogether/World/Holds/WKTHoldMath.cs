using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTHoldMath {
        public const float ANCHOR_FORCE = 200f;
        public const float CENTRE_LEAN = 0.01f;
        public const float PULL_SCALE = 8f;
        public const float MAX_SHARED_SPEED = 30f;

        public static Vector3 PropVelocity(Vector3 eye, Vector3 forward, float holdDistance, Vector3 holdOffset, Vector3 anchorWorld, Vector3 propPosition, float mass,
                                           float deltaTime, out Vector3 anchorForce, out Vector3 pull) {
            var goal = eye + forward * holdDistance;
            var leaned = Vector3.Lerp(anchorWorld, propPosition, CENTRE_LEAN);
            pull = goal - leaned + holdOffset;
            anchorForce = ANCHOR_FORCE * deltaTime * (goal - anchorWorld);
            return pull / mass * PULL_SCALE + Vector3.down * mass;
        }

        public static Vector3 PullVelocity(Vector3 pull, float mass) => pull / mass * PULL_SCALE;

        public static Vector3 SharedVelocity(Vector3 pullVelocities, float mass) =>
            Vector3.ClampMagnitude(pullVelocities + Vector3.down * mass, MAX_SHARED_SPEED);

        public static Vector3 HangForce(Vector3 force, bool anchored) {
            if (!anchored && force.y > 0f)
                force.y = 0f;
            return force;
        }

        public static Vector3 SteerTarget(in SteerSettings settings, Vector3 cameraPosition, Vector3 cameraForward, Vector3 cameraRight, Vector2 move) {
            var steer = Vector3.ClampMagnitude(cameraForward * move.y + cameraRight * move.x, 1f);
            steer.x *= settings.HorizontalForce;
            steer.z *= settings.HorizontalForce;
            steer.y *= steer.y > 0f ? settings.UpwardsForce : settings.DownwardsForce;
            steer += -Vector3.up * settings.Gravity;
            var ahead = Vector3.Scale(cameraForward * settings.PlacementDistance, new Vector3(1f, 0.5f, 1f)).normalized;
            var placement = cameraPosition + (ahead + Vector3.up * settings.PlacementHeight);
            return placement + steer * settings.ForceMult;
        }

        public static Vector3 RightOf(Vector3 forward) {
            var right = Vector3.Cross(Vector3.up, forward);
            return right.sqrMagnitude > 1e-8f ? right.normalized : Vector3.right;
        }

        public readonly struct SteerSettings {
            public readonly float HorizontalForce;
            public readonly float DownwardsForce;
            public readonly float UpwardsForce;
            public readonly float Gravity;
            public readonly float PlacementDistance;
            public readonly float PlacementHeight;
            public readonly float ForceMult;

            public SteerSettings(float horizontalForce, float downwardsForce, float upwardsForce, float gravity, float placementDistance, float placementHeight,
                                 float forceMult) {
                HorizontalForce = horizontalForce;
                DownwardsForce = downwardsForce;
                UpwardsForce = upwardsForce;
                Gravity = gravity;
                PlacementDistance = placementDistance;
                PlacementHeight = placementHeight;
                ForceMult = forceMult;
            }
        }
    }
}
