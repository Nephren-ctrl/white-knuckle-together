namespace WhiteKnuckleTogether {
    internal static class WKTTimeRules {
        public static float Resolve(float baseTimeScale, bool held) => held || baseTimeScale <= 0f ? 0f : 1f;
    }
}
