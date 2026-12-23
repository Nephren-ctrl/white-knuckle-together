using System.Collections.Generic;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTBranchIds {
        private static readonly Dictionary<ulong, uint> s_counts = new();

        public static int GetSuffix(UT_BranchGenerator generator) {
            if (!WKTContentSeeding.IsActive || !WKTContentSeeding.TryGetKey(generator, out var key)) return Time.frameCount;
            s_counts.TryGetValue(key, out var count);
            s_counts[key] = count + 1;
            return GetSuffix(key, count);
        }

        public static int GetSuffix(ulong generatorKey, uint count) => (int)(WKTStableHash.Mix(generatorKey, count) & int.MaxValue);

        public static void Clear() => s_counts.Clear();
    }
}
