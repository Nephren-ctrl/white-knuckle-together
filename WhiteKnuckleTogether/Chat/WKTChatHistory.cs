namespace WhiteKnuckleTogether {
    internal sealed class WKTChatHistory {
        public const int CAPACITY = 20;
        private readonly string[] m_entries = new string[CAPACITY];
        private int m_start;
        private int m_cursor;
        private string m_draft = string.Empty;

        public int Count { get; private set; }

        public void Add(string text) {
            ResetCursor();
            if (string.IsNullOrEmpty(text)) return;
            if (Count > 0 && GetFromNewest(0) == text) return;
            if (Count < CAPACITY) {
                m_entries[(m_start + Count) % CAPACITY] = text;
                Count++;
                return;
            }
            m_entries[m_start] = text;
            m_start = (m_start + 1) % CAPACITY;
        }

        public string? Older(string current) {
            if (Count == 0) return null;
            if (m_cursor == 0)
                m_draft = current;
            if (m_cursor < Count)
                m_cursor++;
            return GetFromNewest(m_cursor - 1);
        }

        public string? Newer() {
            if (m_cursor == 0) return null;
            m_cursor--;
            return m_cursor == 0 ? m_draft : GetFromNewest(m_cursor - 1);
        }

        public void ResetCursor() {
            m_cursor = 0;
            m_draft = string.Empty;
        }

        public string GetFromNewest(int age) => m_entries[(m_start + Count - 1 - age) % CAPACITY];
    }
}
