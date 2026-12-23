using System;

namespace WhiteKnuckleTogether {
    public sealed class WKTSendClock {
        private long m_lastTick = long.MinValue;

        public bool TryAdvance(double realtime, out ushort sequence) {
            var tick = (long)Math.Floor(realtime * WKTNetworkConsts.SEND_RATE);
            sequence = unchecked((ushort)tick);
            if (tick <= m_lastTick) return false;
            m_lastTick = tick;
            return true;
        }

        public void Reset() => m_lastTick = long.MinValue;
    }
}
