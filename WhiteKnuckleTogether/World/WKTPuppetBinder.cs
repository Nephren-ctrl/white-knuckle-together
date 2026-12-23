using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    internal interface IWKTPuppetActions<TObject> where TObject : class {
        void Bind(TObject obj, WKTEntityBind bind);
        TObject? Spawn(WKTEntityBind bind);
        void Hide(TObject obj);
        void Destroy(TObject obj);
        bool IsLevelActive(ulong levelKey);
        bool IsRuntimeOnly(WKTEntityBind bind);
    }

    internal sealed class WKTPuppetBinder<TObject> where TObject : class {
        private readonly IWKTPuppetActions<TObject> m_actions;
        private readonly Dictionary<ushort, Entry> m_entries = new();
        private readonly Dictionary<ulong, ushort> m_handleByKey = new();
        private readonly Dictionary<ulong, TObject> m_unbound = new();
        private readonly List<ushort> m_pendingScratch = new();
        private readonly List<(TObject Object, double DestroyAt)> m_dying = new();

        public double SpawnGrace { get; }
        public double DeadDespawnGrace { get; set; }
        public int DyingCount => m_dying.Count;
        public int BoundCount { get; private set; }
        public int EntryCount => m_entries.Count;
        public int UnboundCount => m_unbound.Count;

        public WKTPuppetBinder(IWKTPuppetActions<TObject> actions, double spawnGrace) {
            m_actions = actions;
            SpawnGrace = spawnGrace;
        }

        public bool TryGetObject(ushort handle, out TObject? obj) {
            obj = m_entries.TryGetValue(handle, out var entry) ? entry.Object : null;
            return obj != null;
        }

        public bool TryGetBind(ushort handle, out WKTEntityBind? bind) {
            bind = m_entries.TryGetValue(handle, out var entry) ? entry.Bind : null;
            return bind != null;
        }

        public void OnHostBind(WKTEntityBind bind, double now) {
            if (m_entries.TryGetValue(bind.Handle, out var existing)) {
                if (existing.Bind.Key != bind.Key)
                    OnHostDespawn(bind.Handle);
                else {
                    existing.Bind.CopyFrom(bind);
                    if (existing.Object != null)
                        m_actions.Bind(existing.Object, existing.Bind);
                    return;
                }
            }
            if (m_handleByKey.TryGetValue(bind.Key, out var oldHandle))
                OnHostDespawn(oldHandle);
            var entry = new Entry { Bind = new WKTEntityBind(), PendingSince = now };
            entry.Bind.CopyFrom(bind);
            m_entries.Add(bind.Handle, entry);
            m_handleByKey[bind.Key] = bind.Handle;
            if (m_unbound.TryGetValue(bind.Key, out var local)) {
                m_unbound.Remove(bind.Key);
                Attach(entry, local, false);
            }
        }

        public void OnHostDespawn(ushort handle, double now = 0) {
            if (!m_entries.TryGetValue(handle, out var entry)) return;
            m_entries.Remove(handle);
            if (m_handleByKey.TryGetValue(entry.Bind.Key, out var mapped) && mapped == handle)
                m_handleByKey.Remove(entry.Bind.Key);
            if (entry.Object == null) return;
            BoundCount--;
            if (entry.Dead && DeadDespawnGrace > 0) {
                m_dying.Add((entry.Object, now + DeadDespawnGrace));
                return;
            }
            m_actions.Destroy(entry.Object);
        }

        public void MarkDead(ushort handle) {
            if (m_entries.TryGetValue(handle, out var entry))
                entry.Dead = true;
        }


        public void Expect(ulong key, TObject obj) {
            if (m_handleByKey.TryGetValue(key, out var handle)) {
                var entry = m_entries[handle];
                if (entry.Object == null)
                    Attach(entry, obj, false);
                return;
            }
            m_unbound[key] = obj;
        }

        public bool Release(ushort handle) {
            if (!m_entries.TryGetValue(handle, out var entry)) return false;
            m_entries.Remove(handle);
            if (m_handleByKey.TryGetValue(entry.Bind.Key, out var mapped) && mapped == handle)
                m_handleByKey.Remove(entry.Bind.Key);
            if (entry.Object != null)
                BoundCount--;
            return true;
        }

        public void OnLocalRegister(ulong key, TObject obj) {
            if (m_handleByKey.TryGetValue(key, out var handle)) {
                var entry = m_entries[handle];
                if (entry.Object == null)
                    Attach(entry, obj, false);
                else if (!ReferenceEquals(entry.Object, obj))
                    m_actions.Destroy(obj);
                return;
            }
            if (m_unbound.TryGetValue(key, out var other) && !ReferenceEquals(other, obj)) {
                m_actions.Destroy(obj);
                return;
            }
            m_unbound[key] = obj;
            m_actions.Hide(obj);
        }

        public void OnLocalDestroyed(ulong key, TObject obj, double now) {
            if (m_unbound.TryGetValue(key, out var unbound) && ReferenceEquals(unbound, obj)) {
                m_unbound.Remove(key);
                return;
            }
            for (var i = m_dying.Count - 1; i >= 0; i--) {
                if (ReferenceEquals(m_dying[i].Object, obj))
                    m_dying.RemoveAt(i);
            }
            if (!m_handleByKey.TryGetValue(key, out var handle)) return;
            var entry = m_entries[handle];
            if (!ReferenceEquals(entry.Object, obj)) return;
            if (entry.Dead) {
                m_entries.Remove(handle);
                m_handleByKey.Remove(key);
                BoundCount--;
                return;
            }
            entry.Object = null;
            entry.Spawned = false;
            entry.PendingSince = now;
            BoundCount--;
        }

        public void Update(double now) {
            for (var i = m_dying.Count - 1; i >= 0; i--) {
                if (m_dying[i].DestroyAt > now) continue;
                var dying = m_dying[i].Object;
                m_dying.RemoveAt(i);
                m_actions.Destroy(dying);
            }
            m_pendingScratch.Clear();
            foreach (var pair in m_entries) {
                if (pair.Value.Object == null)
                    m_pendingScratch.Add(pair.Key);
            }
            foreach (var handle in m_pendingScratch) {
                var entry = m_entries[handle];
                var levelKey = entry.Bind.LevelKey;
                if (levelKey != 0 && !m_actions.IsLevelActive(levelKey)) {
                    entry.PendingSince = now;
                    continue;
                }
                if (now - entry.PendingSince < SpawnGrace && !m_actions.IsRuntimeOnly(entry.Bind)) continue;
                var spawned = m_actions.Spawn(entry.Bind);
                if (spawned == null) {
                    entry.PendingSince = now;
                    continue;
                }
                if (entry.Object == null)
                    Attach(entry, spawned, true);
                else
                    entry.Spawned = true;
            }
        }

        public void Clear() {
            m_entries.Clear();
            m_handleByKey.Clear();
            m_unbound.Clear();
            m_dying.Clear();
            BoundCount = 0;
        }

        private void Attach(Entry entry, TObject obj, bool spawned) {
            entry.Object = obj;
            entry.Spawned = spawned;
            BoundCount++;
            m_actions.Bind(obj, entry.Bind);
        }

        private sealed class Entry {
            public WKTEntityBind Bind = null!;
            public TObject? Object;
            public bool Spawned;
            public bool Dead;
            public double PendingSince;
        }
    }
}
