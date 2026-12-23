namespace WhiteKnuckleTogether {
    public sealed class WKTMigration {
        private float m_deadline;
        private float m_retryTime;

        public WKTPlayer? Successor { get; private set; }
        public bool IsActive => Successor != null;

        public bool TryBegin(WKTPlayer successor, float time) {
            if (Successor != null) return false;
            Successor = successor;
            m_deadline = time + WKTNetworkConsts.MIGRATION_TIMEOUT;
            m_retryTime = time;
            return true;
        }

        public void OnAttemptStarted() => m_retryTime = float.PositiveInfinity;

        public void OnAttemptFailed(float time) {
            if (Successor != null)
                m_retryTime = time + WKTNetworkConsts.MIGRATION_RETRY_DELAY;
        }

        public void Clear() => Successor = null;

        public WKTMigrationStep Update(float time, WKTPlayer? localPlayer) {
            if (Successor == null) return WKTMigrationStep.None;
            if (ReferenceEquals(Successor, localPlayer)) return WKTMigrationStep.Promote;
            if (time >= m_deadline) return WKTMigrationStep.GiveUp;
            return time >= m_retryTime ? WKTMigrationStep.Connect : WKTMigrationStep.None;
        }
    }
}
