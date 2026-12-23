namespace WhiteKnuckleTogether {
    internal static class WKTDamageCause {
        public const byte NOBODY = WKTEntityAuthority.NOBODY;

        public static byte Current { get; private set; } = NOBODY;

        public static byte Enter(byte cause) {
            var previous = Current;
            Current = cause;
            return previous;
        }

        public static void Exit(byte previous) => Current = previous;

        public static void Reset() => Current = NOBODY;
    }
}
