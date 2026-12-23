using System;

namespace WhiteKnuckleTogether {
    internal sealed class WKTClockOffset {
        public const int WINDOW = 8;
        public const double MAX_ROUND_TRIP = 5.0;
        public const double SNAP_ERROR = 0.5;
        public const double SLEW_RATE = 0.05;
        private readonly double[] m_roundTrips = new double[WINDOW];
        private readonly double[] m_offsets = new double[WINDOW];
        private int m_count;
        private int m_next;
        private double m_target;

        public bool HasOffset { get; private set; }
        public double Offset { get; private set; }

        public bool AddSample(double sent, double received, double hostTime, double localTime) {
            var roundTrip = received - sent;
            if (!(roundTrip >= 0.0 && roundTrip <= MAX_ROUND_TRIP) || double.IsNaN(hostTime) || double.IsInfinity(hostTime)) return false;
            m_roundTrips[m_next] = roundTrip;
            m_offsets[m_next] = hostTime + roundTrip * 0.5 - localTime;
            m_next = (m_next + 1) % WINDOW;
            m_count = Math.Min(m_count + 1, WINDOW);
            var best = -1;
            for (var age = 0; age < m_count; age++) {
                var i = (m_next - 1 - age + WINDOW) % WINDOW;
                if (best < 0 || m_roundTrips[i] < m_roundTrips[best])
                    best = i;
            }
            m_target = m_offsets[best];
            if (!HasOffset || Math.Abs(m_target - Offset) > SNAP_ERROR) {
                Offset = m_target;
                HasOffset = true;
            }
            return true;
        }

        public void Update(double deltaTime) {
            if (!HasOffset || deltaTime <= 0.0) return;
            var step = SLEW_RATE * deltaTime;
            var error = m_target - Offset;
            Offset += Math.Abs(error) <= step ? error : Math.Sign(error) * step;
        }

        public void Reset() {
            m_count = 0;
            m_next = 0;
            m_target = 0.0;
            Offset = 0.0;
            HasOffset = false;
        }
    }
}
