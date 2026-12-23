using System;

namespace WhiteKnuckleTogether {
    internal struct WKTGrabberSet {
        public const int CAPACITY = WKTLobbyConsts.MAX_PLAYERS;
        private uint m_ids;

        public int Count { get; private set; }

        public byte this[int index] {
            get {
                if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
                return (byte)(m_ids >> (index * 8));
            }
        }

        public bool Contains(byte playerId) => IndexOf(playerId) >= 0;

        public bool Add(byte playerId) {
            if (Count >= CAPACITY || Contains(playerId)) return false;
            m_ids |= (uint)playerId << (Count * 8);
            Count++;
            return true;
        }

        public bool Remove(byte playerId) {
            var index = IndexOf(playerId);
            if (index < 0) return false;
            var low = index == 0 ? 0u : m_ids & (uint)((1UL << (index * 8)) - 1);
            var high = index + 1 >= CAPACITY ? 0u : m_ids >> ((index + 1) * 8);
            m_ids = low | (high << (index * 8));
            Count--;
            return true;
        }

        public void Clear() {
            m_ids = 0;
            Count = 0;
        }

        private int IndexOf(byte playerId) {
            for (var i = 0; i < Count; i++) {
                if ((byte)(m_ids >> (i * 8)) == playerId) return i;
            }
            return -1;
        }
    }
}
