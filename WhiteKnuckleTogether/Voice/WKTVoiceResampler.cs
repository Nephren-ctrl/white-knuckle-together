namespace WhiteKnuckleTogether {
    internal sealed class WKTVoiceResampler {
        private double m_step;
        private double m_position;
        private float m_previous;

        public int InputRate { get; private set; }
        public int OutputRate { get; private set; }

        public WKTVoiceResampler(int inputRate, int outputRate) => SetRates(inputRate, outputRate);

        public int MaxOutput(int inputCount) => (int)(inputCount / m_step) + 2;

        public void SetRates(int inputRate, int outputRate) {
            InputRate = inputRate;
            OutputRate = outputRate;
            m_step = (double)inputRate / outputRate;
            Reset();
        }

        public void Reset() {
            m_position = 0d;
            m_previous = 0f;
        }

        public int Process(float[] input, int count, float[] output, int outputOffset) {
            if (count <= 0) return 0;
            var written = 0;
            if (InputRate == OutputRate) {
                System.Array.Copy(input, 0, output, outputOffset, count);
                m_previous = input[count - 1];
                return count;
            }
            while (m_position < count - 1) {
                var index = (int)System.Math.Floor(m_position);
                var fraction = (float)(m_position - index);
                var left = index < 0 ? m_previous : input[index];
                var right = input[index + 1];
                output[outputOffset + written++] = left + (right - left) * fraction;
                m_position += m_step;
            }
            m_position -= count;
            m_previous = input[count - 1];
            return written;
        }
    }
}
