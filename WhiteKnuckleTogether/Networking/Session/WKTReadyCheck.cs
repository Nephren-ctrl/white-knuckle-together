namespace WhiteKnuckleTogether {
    public static class WKTReadyCheck {
        public static WKTReadyStep Step(int ready, int total, bool counting, float now, float end) {
            var allReady = total > 0 && ready >= total;
            if (!counting) return allReady ? WKTReadyStep.Start : WKTReadyStep.None;
            if (!allReady) return WKTReadyStep.Cancel;
            return now >= end ? WKTReadyStep.Launch : WKTReadyStep.None;
        }

        public static int ShownSeconds(float left) => left <= 0f ? 0 : (int)System.Math.Ceiling(left);
    }
}
