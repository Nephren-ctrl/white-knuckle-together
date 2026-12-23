using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTPlayerCollisionRules {
        public const float SOFT_RATE = 6f;
        public const float SOFT_MAX_SPEED = 2.5f;

        public static bool TryGetOverlap(Vector3 localCenter, float localBottom, float localTop, float localRadius, Vector3 otherCenter,
            float otherBottom, float otherTop, float otherRadius, byte localId, byte otherId, out Vector3 normal, out float depth) {
            normal = Vector3.zero;
            depth = 0f;
            if (localTop <= otherBottom || otherTop <= localBottom) return false;
            var offset = new Vector3(localCenter.x - otherCenter.x, 0f, localCenter.z - otherCenter.z);
            var distance = offset.magnitude;
            var reach = localRadius + otherRadius;
            if (distance >= reach) return false;
            depth = reach - distance;
            normal = distance > 1e-4f ? offset / distance : localId < otherId ? Vector3.right : Vector3.left;
            return true;
        }

        public static Vector3 GetStep(PlayerCollisionId mode, Vector3 normal, float depth, float deltaTime) {
            switch (mode) {
                case PlayerCollisionId.Soft:
                    var eased = depth * (1f - Mathf.Exp(-SOFT_RATE * deltaTime));
                    return normal * Mathf.Min(eased, SOFT_MAX_SPEED * deltaTime);
                case PlayerCollisionId.Hard:
                    return normal * depth;
                default:
                    return Vector3.zero;
            }
        }

        public static Vector3 RemoveInward(Vector3 velocity, Vector3 normal) {
            var into = Vector3.Dot(velocity, normal);
            return into < 0f ? velocity - normal * into : velocity;
        }
    }
}
