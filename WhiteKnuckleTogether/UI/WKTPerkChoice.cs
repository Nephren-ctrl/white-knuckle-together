namespace WhiteKnuckleTogether {
    internal sealed class WKTPerkChoice {
        public const float WINDOW_SECONDS = 10f;
        private string? m_perkId;
        private float m_time;

        public void Record(string? perkId, float time) {
            m_perkId = string.IsNullOrEmpty(perkId) ? null : perkId;
            m_time = time;
        }

        public bool TryTake(string? perkId, float time) {
            if (m_perkId == null || perkId != m_perkId || time < m_time || time - m_time > WINDOW_SECONDS) return false;
            m_perkId = null;
            return true;
        }
    }
}
