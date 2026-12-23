using System;

namespace WhiteKnuckleTogether {
    internal readonly struct WKTPathPhase {
        public readonly int From;
        public readonly float Progress;
        public readonly float WaitLeft;

        public WKTPathPhase(int from, float progress, float waitLeft) {
            From = from;
            Progress = progress;
            WaitLeft = waitLeft;
        }

        public bool IsWaiting => WaitLeft >= 0f;

        public static bool TryFind(ReadOnlySpan<float> waits, ReadOnlySpan<float> travelTimes, double time, out WKTPathPhase phase) {
            phase = default;
            var count = waits.Length;
            if (count == 0 || travelTimes.Length != count || !double.IsFinite(time)) return false;
            var period = 0d;
            for (var i = 0; i < count; i++) {
                if (!float.IsFinite(waits[i]) || !float.IsFinite(travelTimes[i]) || travelTimes[i] < 0f) return false;
                period += Math.Max(waits[i], 0f) + travelTimes[i];
            }
            if (period <= 1e-6) return false;
            var left = time % period;
            if (left < 0d)
                left += period;
            for (var i = 0; i < count; i++) {
                var wait = Math.Max(waits[i], 0f);
                if (left < wait) {
                    phase = new WKTPathPhase(i, 0f, (float)(wait - left));
                    return true;
                }
                left -= wait;
                var travel = travelTimes[i];
                if (left < travel) {
                    phase = new WKTPathPhase(i, (float)(left / travel), -1f);
                    return true;
                }
                left -= travel;
            }
            phase = new WKTPathPhase(0, 0f, Math.Max(waits[0], 0f));
            return true;
        }
    }
}
