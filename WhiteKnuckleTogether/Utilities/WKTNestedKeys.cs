namespace WhiteKnuckleTogether {
    internal static class WKTNestedKeys {
        public const ulong RUNTIME_BIT = 1UL << 63;
        private static readonly ulong s_salt = WKTStableHash.Of("WKT.Nested");

        public static ulong EmptyPath => WKTStableHash.Of(null);

        public static ulong Step(ulong path, string? name, int siblingIndex) => WKTStableHash.Mix(WKTStableHash.Mix(path, WKTStableHash.Of(name)), (uint)siblingIndex);

        public static ulong Derive(ulong parentKey, ulong path) => WKTStableHash.Mix(WKTStableHash.Mix(s_salt, parentKey), path) & ~RUNTIME_BIT;
    }
}
