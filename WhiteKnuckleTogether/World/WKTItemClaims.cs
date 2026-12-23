using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    internal sealed class WKTItemClaims<TItem> where TItem : class {
        public const double BIND_TIMEOUT = 5d;
        private readonly Dictionary<ushort, TItem> m_pending = new();
        private readonly Dictionary<ulong, (TItem Item, double Time)> m_beforeBind = new();
        private readonly List<ulong> m_expired = new();

        public int PendingCount => m_pending.Count;
        public int BeforeBindCount => m_beforeBind.Count;

        public void AddPending(ushort handle, TItem item) => m_pending[handle] = item;

        public bool TryResolve(ushort handle, out TItem item) => m_pending.Remove(handle, out item!);

        public void AddBeforeBind(ulong key, TItem item, double now) => m_beforeBind[key] = (item, now);

        public bool TryTakeBeforeBind(ulong key, out TItem item) {
            if (m_beforeBind.Remove(key, out var entry)) {
                item = entry.Item;
                return true;
            }
            item = null!;
            return false;
        }

        public bool IsUnresolved(TItem item) {
            foreach (var pending in m_pending.Values) {
                if (ReferenceEquals(pending, item)) return true;
            }
            foreach (var entry in m_beforeBind.Values) {
                if (ReferenceEquals(entry.Item, item)) return true;
            }
            return false;
        }

        public void ExpireBeforeBind(double now) {
            foreach (var pair in m_beforeBind) {
                if (now - pair.Value.Time >= BIND_TIMEOUT)
                    m_expired.Add(pair.Key);
            }
            foreach (var key in m_expired)
                m_beforeBind.Remove(key);
            m_expired.Clear();
        }

        public void ClearBeforeBind() => m_beforeBind.Clear();

        public void Clear() {
            m_pending.Clear();
            m_beforeBind.Clear();
        }
    }
}
