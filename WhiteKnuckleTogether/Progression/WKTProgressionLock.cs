using System;
using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    internal static class WKTProgressionLock {
        private static readonly HashSet<string> s_reportedSinks = new();

        public static bool IsLocked { get; private set; }
        public static Action<string>? Log { get; set; }

        public static void Engage() {
            if (IsLocked) return;
            IsLocked = true;
            s_reportedSinks.Clear();
            Log?.Invoke("Progression lock engaged. Nothing can be unlocked, saved, or submitted until it is released.");
        }

        public static void Release() {
            if (!IsLocked) return;
            IsLocked = false;
            Log?.Invoke($"Progression lock released after blocking {s_reportedSinks.Count} distinct sink(s).");
        }

        public static bool ShouldRunOriginal(string sinkName) {
            if (!IsLocked) return true;
            if (s_reportedSinks.Add(sinkName))
                Log?.Invoke($"Blocked progression sink {sinkName}.");
            return false;
        }
    }
}
