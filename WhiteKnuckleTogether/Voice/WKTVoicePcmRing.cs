using System;
using System.Threading;

namespace WhiteKnuckleTogether {
    internal sealed class WKTVoicePcmRing {
        private readonly float[] m_samples;
        private readonly int m_mask;
        private int m_write;
        private int m_read;

        public int Count => Volatile.Read(ref m_write) - Volatile.Read(ref m_read);

        public WKTVoicePcmRing(int capacity) {
            var size = 1;
            while (size < capacity)
                size <<= 1;
            m_samples = new float[size];
            m_mask = size - 1;
        }

        public int Write(float[] source, int offset, int count) {
            var write = m_write;
            var free = m_samples.Length - (write - Volatile.Read(ref m_read));
            if (count > free)
                count = free;
            for (var i = 0; i < count; i++)
                m_samples[(write + i) & m_mask] = source[offset + i];
            Volatile.Write(ref m_write, write + count);
            return count;
        }

        public int Read(float[] destination, int offset, int count) {
            var read = m_read;
            var available = Volatile.Read(ref m_write) - read;
            var real = Math.Min(count, available);
            for (var i = 0; i < real; i++)
                destination[offset + i] = m_samples[(read + i) & m_mask];
            if (real < count)
                Array.Clear(destination, offset + real, count - real);
            Volatile.Write(ref m_read, read + real);
            return real;
        }
    }
}
