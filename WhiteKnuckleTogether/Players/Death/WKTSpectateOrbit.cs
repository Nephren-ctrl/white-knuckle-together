using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTSpectateOrbit {
        public static void ApplyLook(ref float yaw, ref float pitch, Vector2 look, bool invertY) {
            yaw = Mathf.Repeat(yaw + look.x, 360f);
            pitch = ClampPitch(pitch + (invertY ? look.y : -look.y));
        }

        public static float ClampPitch(float pitch) => Mathf.Clamp(pitch, WKTDeathConsts.MIN_PITCH, WKTDeathConsts.MAX_PITCH);

        public static Vector3 Forward(float yaw, float pitch) {
            var yawRadians = yaw * Mathf.Deg2Rad;
            var pitchRadians = pitch * Mathf.Deg2Rad;
            var horizontal = Mathf.Cos(pitchRadians);
            return new Vector3(Mathf.Sin(yawRadians) * horizontal, -Mathf.Sin(pitchRadians), Mathf.Cos(yawRadians) * horizontal);
        }

        public static float GetAllowedDistance(float hitDistance) {
            if (hitDistance < 0f) return WKTDeathConsts.ORBIT_DISTANCE;
            return Mathf.Clamp(hitDistance - WKTDeathConsts.CAMERA_SKIN, WKTDeathConsts.MIN_ORBIT_DISTANCE,
                WKTDeathConsts.ORBIT_DISTANCE);
        }

        public static float StepDistance(float current, float allowed, float deltaTime) {
            if (allowed <= current) return allowed;
            return Mathf.MoveTowards(current, allowed, WKTDeathConsts.ORBIT_RETURN_SPEED * deltaTime);
        }
    }
}
