using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTAvatarShape {
        public const float HEAD_SIZE = 0.8f;
        public const float NECK_LENGTH = 0.75f;
        public const float SPENT_CURVE = 1.6f;
        private const float c_max_pitch = 90f;

        public static float GetSpentBlend(float fraction) => Mathf.Pow(Mathf.Clamp01(fraction), SPENT_CURVE);

        public static float GetHeadSize(float radius) => radius * 2f * HEAD_SIZE;

        public static Vector2 GetHeadOffset(float pitch, float radius) {
            var neck = GetHeadSize(radius) * NECK_LENGTH;
            var radians = Mathf.Clamp(pitch, -c_max_pitch, c_max_pitch) * Mathf.Deg2Rad;
            return new Vector2(neck * (Mathf.Cos(radians) - 1f), neck * Mathf.Sin(radians));
        }

        public static void GetTorso(float feet, float eyes, float radius, out float center, out float height) {
            var top = eyes - GetHeadSize(radius) * 0.5f;
            height = Mathf.Max(top - feet, radius * 2f);
            center = feet + height * 0.5f;
        }
    }
}
