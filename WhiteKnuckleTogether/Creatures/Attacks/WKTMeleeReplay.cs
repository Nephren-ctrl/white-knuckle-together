namespace WhiteKnuckleTogether {
    internal static class WKTMeleeReplay {
        private static object? s_endEvent;
        private static string? s_missSound;

        public static bool IsOpen { get; private set; }

        public static void Enter(object? endEvent, string? missSound) {
            IsOpen = true;
            s_endEvent = endEvent;
            s_missSound = missSound;
        }

        public static void Exit() {
            IsOpen = false;
            s_endEvent = null;
            s_missSound = null;
        }

        public static bool SuppressesEvent(object unityEvent) => IsOpen && s_endEvent != null && ReferenceEquals(unityEvent, s_endEvent);

        public static bool SuppressesSound(string? sound) => IsOpen && !string.IsNullOrEmpty(sound) && sound == s_missSound;
    }
}
