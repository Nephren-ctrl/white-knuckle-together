using System;

namespace WhiteKnuckleTogether {
    internal static class WKTRemoteFalls {
        private static readonly float[] s_fallStart = new float[byte.MaxValue + 1];
        private static readonly float[] s_distance = new float[byte.MaxValue + 1];
        private static readonly bool[] s_falling = new bool[byte.MaxValue + 1];

        public static void Update(byte playerId, float height, bool supported) {
            s_distance[playerId] = Step(ref s_fallStart[playerId], ref s_falling[playerId], height, supported);
        }

        public static float Get(byte playerId) => s_distance[playerId];

        public static void Reset() {
            Array.Clear(s_fallStart, 0, s_fallStart.Length);
            Array.Clear(s_distance, 0, s_distance.Length);
            Array.Clear(s_falling, 0, s_falling.Length);
        }

        public static float Step(ref float fallStart, ref bool falling, float height, bool supported) {
            if (supported) {
                falling = false;
                return 0f;
            }
            if (!falling || height > fallStart) {
                falling = true;
                fallStart = height;
            }
            return fallStart - height;
        }
    }
}
