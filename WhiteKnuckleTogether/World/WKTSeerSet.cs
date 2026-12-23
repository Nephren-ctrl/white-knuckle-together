using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    internal sealed class WKTSeerSet {
        private readonly Dictionary<ushort, List<byte>> m_seers = new();

        public bool Set(ushort handle, byte player, bool seen) {
            if (!m_seers.TryGetValue(handle, out var seers)) {
                if (!seen) return false;
                seers = new List<byte>(2);
                m_seers[handle] = seers;
            }
            var index = seers.IndexOf(player);
            if (seen == index >= 0) return false;
            if (seen)
                seers.Add(player);
            else
                seers.RemoveAt(index);
            return true;
        }

        public bool IsSeen(ushort handle) => m_seers.TryGetValue(handle, out var seers) && seers.Count > 0;

        public void RemovePlayer(byte player) {
            foreach (var seers in m_seers.Values)
                seers.Remove(player);
        }

        public void Forget(ushort handle) => m_seers.Remove(handle);

        public void Clear() => m_seers.Clear();
    }
}
