using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    internal sealed class WKTPlacedRopeRegistry {
        private static readonly ulong s_ropeSalt = WKTStableHash.Of("WKT.PlacedRope");
        private readonly Dictionary<uint, WKTRopePlaced> m_ropes = new();
        private readonly List<uint> m_idScratch = new();

        public int Count => m_ropes.Count;
        public Dictionary<uint, WKTRopePlaced>.ValueCollection Ropes => m_ropes.Values;

        public static ulong GetRopeKey(uint placedId, int index) => WKTStableHash.Mix(WKTStableHash.Mix(s_ropeSalt, placedId), (ulong)index);

        public bool Add(in WKTRopePlaced placed) {
            if (placed.Id == 0 || m_ropes.ContainsKey(placed.Id)) return false;
            m_ropes.Add(placed.Id, placed);
            return true;
        }

        public bool Contains(uint id) => m_ropes.ContainsKey(id);

        public void ForgetLevel(ulong levelKey) {
            m_idScratch.Clear();
            foreach (var pair in m_ropes) {
                if (pair.Value.LevelKey == levelKey)
                    m_idScratch.Add(pair.Key);
            }
            foreach (var id in m_idScratch)
                m_ropes.Remove(id);
            m_idScratch.Clear();
        }
    }
}
