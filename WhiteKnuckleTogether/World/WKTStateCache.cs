using System;

namespace WhiteKnuckleTogether {
    internal sealed class WKTStateCache {
        private readonly byte[] m_last;
        private double m_lastSent = double.NegativeInfinity;

        public int Length { get; private set; } = -1;
        public byte[] Last => m_last;

        public WKTStateCache(int capacity) => m_last = new byte[capacity];

        public bool Record(byte[] data, int offset, int length, double now, double keyframeInterval) {
            if (length < 0 || length > m_last.Length) return false;
            var same = length == Length && data.AsSpan(offset, length).SequenceEqual(m_last.AsSpan(0, length));
            if (same && now - m_lastSent < keyframeInterval) return false;
            if (!same) {
                Buffer.BlockCopy(data, offset, m_last, 0, length);
                Length = length;
            }
            m_lastSent = now;
            return true;
        }
    }
}
