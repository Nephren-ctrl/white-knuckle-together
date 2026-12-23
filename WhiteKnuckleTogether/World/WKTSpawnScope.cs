using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    internal sealed class WKTSpawnScope<T> where T : class {
        private readonly List<T> m_spawned = new();

        public int Depth { get; private set; }
        public int PendingCount => m_spawned.Count;

        public void Enter() => Depth++;

        public bool Exit() {
            if (Depth == 0) return false;
            Depth--;
            return Depth == 0;
        }

        public void Record(T? spawned) {
            if (Depth > 0 && spawned != null)
                m_spawned.Add(spawned);
        }

        public void Drain(List<T> into) {
            into.AddRange(m_spawned);
            m_spawned.Clear();
        }

        public void Clear() {
            Depth = 0;
            m_spawned.Clear();
        }
    }
}
