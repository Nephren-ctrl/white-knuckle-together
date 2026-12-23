using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    internal sealed class WKTPitonRegistry {
        private const int c_counter_bits = 24;
        private const uint c_counter_mask = (1u << c_counter_bits) - 1;
        private readonly Dictionary<uint, WKTPitonPlaced> m_pitons = new();
        private readonly HashSet<uint> m_removed = new();
        private readonly List<uint> m_idScratch = new();

        public int Count => m_pitons.Count;
        public IEnumerable<WKTPitonPlaced> Pitons => m_pitons.Values;

        public static uint MakeId(byte playerId, uint counter) => ((uint)playerId << c_counter_bits) | ((counter & c_counter_mask) == 0 ? 1 : counter & c_counter_mask);

        public static byte GetPlayer(uint id) => (byte)(id >> c_counter_bits);

        public bool Add(in WKTPitonPlaced piton) {
            if (piton.Id == 0 || m_removed.Contains(piton.Id) || m_pitons.ContainsKey(piton.Id)) return false;
            m_pitons.Add(piton.Id, piton);
            return true;
        }

        public bool Hammer(uint id, float amount) {
            if (!m_pitons.TryGetValue(id, out var piton)) return false;
            m_pitons[id] = piton.WithHammered(amount);
            return true;
        }

        public bool Remove(uint id) {
            if (id == 0 || !m_removed.Add(id)) return false;
            m_pitons.Remove(id);
            return true;
        }

        public bool IsRemoved(uint id) => m_removed.Contains(id);

        public void ForgetLevel(ulong levelKey) {
            m_idScratch.Clear();
            foreach (var pair in m_pitons) {
                if (pair.Value.LevelKey == levelKey)
                    m_idScratch.Add(pair.Key);
            }
            foreach (var id in m_idScratch)
                m_pitons.Remove(id);
            m_idScratch.Clear();
        }

        public void Clear() {
            m_pitons.Clear();
            m_removed.Clear();
        }
    }
}
