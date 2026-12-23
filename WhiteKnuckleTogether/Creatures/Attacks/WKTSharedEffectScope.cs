namespace WhiteKnuckleTogether {
    internal static class WKTSharedEffectScope {
        public static int Depth { get; private set; }
        public static bool IsOpen => Depth > 0;

        public static bool SkipsEntities(bool isHost) => IsOpen && !isHost;

        public static void Enter() => Depth++;

        public static void Exit() {
            if (Depth > 0)
                Depth--;
        }

        public static void Reset() => Depth = 0;
    }
}
