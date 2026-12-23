using UnityEngine;

namespace WhiteKnuckleTogether {
    public static class WKTFraction {
        public const byte MAX = byte.MaxValue;

        public static byte Quantize(float fraction) {
            if (float.IsNaN(fraction)) return 0;
            return (byte)Mathf.RoundToInt(Mathf.Clamp01(fraction) * MAX);
        }

        public static float ToFloat(byte value) => value / (float)MAX;

        public static byte Lerp(byte from, byte to, float t) =>
            (byte)Mathf.Clamp(Mathf.RoundToInt(from + (to - from) * t), 0, MAX);
    }
}
