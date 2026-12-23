using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    internal sealed class WKTRiderTimers {
        private readonly Dictionary<int, Entry> m_entries = new();
        private readonly List<int> m_scratch = new();

        public int Count => m_entries.Count;

        public void OnDismount(ushort handle, byte playerId, double now) {
            var key = Key(handle, playerId);
            if (!m_entries.TryGetValue(key, out var entry) || !entry.Riding) return;
            entry.Riding = false;
            entry.Since = now;
            m_entries[key] = entry;
        }

        public void Set(ushort handle, byte playerId, in WKTBuckTimer timer, bool riding, double now) =>
            m_entries[Key(handle, playerId)] = new Entry { Timer = timer, HasTimer = true, Riding = riding, Since = now };

        public void Await(ushort handle, byte playerId, double until) {
            var key = Key(handle, playerId);
            m_entries.TryGetValue(key, out var entry);
            entry.AwaitUntil = until;
            m_entries[key] = entry;
        }

        public bool Tick(ushort handle, byte playerId, float deltaTime, double now, in WKTBuckSettings settings, out bool throwOff) {
            throwOff = false;
            var key = Key(handle, playerId);
            if (!m_entries.TryGetValue(key, out var entry) || !entry.HasTimer) {
                if (entry.AwaitUntil > now) return false;
                entry = new Entry { Timer = WKTBuckTimer.Rested(settings.Wait), Riding = true, HasTimer = true };
            }
            else if (entry.AwaitUntil > now) return false;
            if (!entry.Riding) {
                entry.Timer.Recharge((float)(now - entry.Since), settings);
                entry.Riding = true;
            }
            var bucked = entry.Timer.Tick(deltaTime, settings, out throwOff);
            entry.AwaitUntil = 0;
            m_entries[key] = entry;
            return bucked;
        }

        public bool TryGet(ushort handle, byte playerId, double now, in WKTBuckSettings settings, out WKTBuckTimer timer) {
            timer = default;
            if (!m_entries.TryGetValue(Key(handle, playerId), out var entry) || !entry.HasTimer) return false;
            timer = entry.Timer;
            if (!entry.Riding)
                timer.Recharge((float)(now - entry.Since), settings);
            return true;
        }

        public void Forget(ushort handle) {
            m_scratch.Clear();
            foreach (var key in m_entries.Keys) {
                if (key >> 8 == handle)
                    m_scratch.Add(key);
            }
            foreach (var key in m_scratch)
                m_entries.Remove(key);
        }

        public void ForgetPlayer(byte playerId) {
            m_scratch.Clear();
            foreach (var key in m_entries.Keys) {
                if ((key & 0xFF) == playerId)
                    m_scratch.Add(key);
            }
            foreach (var key in m_scratch)
                m_entries.Remove(key);
        }

        public void Clear() => m_entries.Clear();

        private static int Key(ushort handle, byte playerId) => (handle << 8) | playerId;

        private struct Entry {
            public WKTBuckTimer Timer;
            public bool HasTimer;
            public bool Riding;
            public double Since;
            public double AwaitUntil;
        }
    }
}
