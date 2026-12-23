namespace WhiteKnuckleTogether {
    internal static class WKTStableHash {
        private const ulong c_fnv_offset = 14695981039346656037UL;
        private const ulong c_fnv_prime = 1099511628211UL;

        public static ulong Of(string? value) {
            var hash = c_fnv_offset;
            if (value == null) return hash;
            foreach (var c in value) {
                hash ^= c;
                hash *= c_fnv_prime;
            }
            return hash;
        }

        public static ulong Mix(ulong a, ulong b) => Finalize(a * 0x9E3779B97F4A7C15UL + Finalize(b + 0x632BE59BD9B4E019UL));

        public static int ToSeed(ulong key) => (int)(key ^ (key >> 32));

        private static ulong Finalize(ulong x) {
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            return x ^ (x >> 31);
        }
    }
}
