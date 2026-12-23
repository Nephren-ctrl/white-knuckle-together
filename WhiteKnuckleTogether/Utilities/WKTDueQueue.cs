using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    internal sealed class WKTDueQueue<T> {
        private readonly List<(T Item, double Due)> m_items = new();

        public int Count => m_items.Count;

        public void Add(T item, double due) => m_items.Add((item, due));

        public void TakeDue(double now, List<T> due) {
            var kept = 0;
            for (var i = 0; i < m_items.Count; i++) {
                var entry = m_items[i];
                if (entry.Due <= now)
                    due.Add(entry.Item);
                else
                    m_items[kept++] = entry;
            }
            m_items.RemoveRange(kept, m_items.Count - kept);
        }

        public void Clear() => m_items.Clear();
    }
}
