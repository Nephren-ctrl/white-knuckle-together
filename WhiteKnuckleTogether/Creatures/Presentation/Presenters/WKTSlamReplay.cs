using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    internal struct WKTSlamReplay {
        public byte Count;
        public float Strength;
        public bool Flag;
        private byte m_shown;
        private bool m_started;

        public void Record(float strength, bool flag) {
            Count++;
            Strength = strength;
            Flag = flag;
        }

        public readonly void Write(NetDataWriter writer) {
            writer.Put(Count);
            writer.Put(Strength);
            writer.Put(Flag);
        }

        public bool Read(NetDataReader reader) {
            if (!reader.TryGetByte(out var count) || !reader.TryGetFloat(out var strength) || !reader.TryGetBool(out var flag) || !float.IsFinite(strength)) return false;
            Count = count;
            Strength = strength;
            Flag = flag;
            if (m_started) return true;
            m_started = true;
            m_shown = count;
            return true;
        }

        public bool TakeDue() {
            if (!m_started || m_shown == Count) return false;
            m_shown = Count;
            return true;
        }
    }
}
