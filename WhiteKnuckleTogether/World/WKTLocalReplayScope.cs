namespace WhiteKnuckleTogether {
    internal static class WKTLocalReplayScope {
        public static int Depth { get; private set; }
        public static bool IsOpen => Depth > 0;

        public static void Enter() => Depth++;

        public static void Exit() {
            if (Depth > 0)
                Depth--;
        }

        public static void Reset() => Depth = 0;
    }
}
