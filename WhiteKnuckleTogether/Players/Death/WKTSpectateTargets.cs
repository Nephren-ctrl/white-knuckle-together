using System;

namespace WhiteKnuckleTogether {
    internal static class WKTSpectateTargets {
        public const int NONE = -1;

        public static int Next(int current, int direction, ReadOnlySpan<byte> aliveIds) {
            if (aliveIds.IsEmpty) return NONE;
            if (direction >= 0) {
                if (current == NONE) return aliveIds[0];
                foreach (var id in aliveIds) {
                    if (id > current) return id;
                }
                return aliveIds[0];
            }
            if (current == NONE) return aliveIds[aliveIds.Length - 1];
            for (var i = aliveIds.Length - 1; i >= 0; i--) {
                if (aliveIds[i] < current) return aliveIds[i];
            }
            return aliveIds[aliveIds.Length - 1];
        }

        public static int Resolve(int current, ReadOnlySpan<byte> aliveIds) {
            if (current != NONE && aliveIds.IndexOf((byte)current) >= 0) return current;
            return Next(current, 1, aliveIds);
        }
    }
}
