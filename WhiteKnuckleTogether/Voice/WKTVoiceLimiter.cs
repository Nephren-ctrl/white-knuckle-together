using System;

namespace WhiteKnuckleTogether {
    internal sealed class WKTVoiceLimiter {
        public const float CEILING = 0.8f;
        public const int LOOKAHEAD = 144;
        public const float RELEASE_SECONDS = 0.08f;
        private const int c_window = LOOKAHEAD + 1;
        private static readonly float s_release = 1f - (float)Math.Exp(-1.0 / (RELEASE_SECONDS * WKTVoiceConsts.SAMPLE_RATE));
        private readonly float[] m_delay = new float[LOOKAHEAD];
        private readonly float[] m_held = new float[c_window];
        private readonly long[] m_queuePositions = new long[c_window];
        private readonly float[] m_queueValues = new float[c_window];
        private int m_queueHead;
        private int m_queueCount;
        private long m_position;
        private double m_heldSum;
        private float m_gain;
        private float m_userGain;

        public WKTVoiceLimiter() => Reset();

        public void Reset() {
            Array.Clear(m_delay, 0, m_delay.Length);
            for (var i = 0; i < m_held.Length; i++)
                m_held[i] = 1f;
            m_heldSum = c_window;
            m_queueHead = 0;
            m_queueCount = 0;
            m_position = 0;
            m_gain = 1f;
            m_userGain = 1f;
        }

        public void Process(Span<float> samples, float gain) {
            if (samples.Length == 0) return;
            if (gain < 0f)
                gain = 0f;
            var step = (gain - m_userGain) / samples.Length;
            for (var i = 0; i < samples.Length; i++) {
                var value = samples[i] * (m_userGain + step * (i + 1));
                var magnitude = Math.Abs(value);
                var needed = magnitude > CEILING ? CEILING / magnitude : 1f;
                var slot = (int)(m_position % c_window);
                var minimum = PushMinimum(m_position, needed);
                m_heldSum += minimum - m_held[slot];
                m_held[slot] = minimum;
                var target = (float)(m_heldSum / c_window);
                m_gain = target < m_gain ? target : m_gain + (target - m_gain) * s_release;
                var delaySlot = (int)(m_position % LOOKAHEAD);
                var delayed = m_delay[delaySlot];
                m_delay[delaySlot] = value;
                var output = delayed * m_gain;
                samples[i] = output > CEILING ? CEILING : output < -CEILING ? -CEILING : output;
                m_position++;
            }
            if (m_position % (c_window * 64) < samples.Length)
                Resum();
            m_userGain = gain;
        }

        private float PushMinimum(long position, float needed) {
            if (m_queueCount > 0 && m_queuePositions[m_queueHead] <= position - c_window) {
                m_queueHead = (m_queueHead + 1) % c_window;
                m_queueCount--;
            }
            while (m_queueCount > 0) {
                var tail = (m_queueHead + m_queueCount - 1) % c_window;
                if (m_queueValues[tail] < needed) break;
                m_queueCount--;
            }
            var slot = (m_queueHead + m_queueCount) % c_window;
            m_queuePositions[slot] = position;
            m_queueValues[slot] = needed;
            m_queueCount++;
            return m_queueValues[m_queueHead];
        }

        private void Resum() {
            var sum = 0.0;
            foreach (var held in m_held)
                sum += held;
            m_heldSum = sum;
        }
    }
}
