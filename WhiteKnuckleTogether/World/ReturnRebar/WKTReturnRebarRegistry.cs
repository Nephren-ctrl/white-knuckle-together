using System.Collections.Generic;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal sealed class WKTReturnRebarRegistry {
        public const byte NOBODY = byte.MaxValue;
        private readonly Dictionary<uint, Entry> m_rebars = new();
        private readonly HashSet<uint> m_removed = new();
        private readonly List<uint> m_idScratch = new();

        public int Count => m_rebars.Count;
        public Dictionary<uint, Entry>.ValueCollection Rebars => m_rebars.Values;

        public static byte GetAuthority(Entry entry, byte hostId) {
            if (entry.Recaller != NOBODY) return entry.Recaller;
            return entry.Thrown.IsOwnerless ? hostId : entry.Thrown.Owner;
        }

        public static bool IsClaimable(Entry entry, bool claimerDead, bool ownerDead, bool ownerPresent) =>
            entry.Recaller == NOBODY && !claimerDead && (entry.Thrown.IsOwnerless || ownerDead || !ownerPresent);

        public bool Add(WKTReturnRebarThrown thrown) {
            if (thrown.Id == 0 || WKTPitonRegistry.GetPlayer(thrown.Id) != thrown.Owner || m_removed.Contains(thrown.Id) || m_rebars.ContainsKey(thrown.Id))
                return false;
            var entry = new Entry();
            entry.Thrown.CopyFrom(thrown);
            m_rebars.Add(thrown.Id, entry);
            return true;
        }

        public bool TryGet(uint id, out Entry entry) => m_rebars.TryGetValue(id, out entry!);

        public bool Stick(uint id, byte player, byte hostId, ulong levelKey, Vector3 position, Quaternion rotation) {
            if (levelKey == 0 || !m_rebars.TryGetValue(id, out var entry) || entry.Recaller != NOBODY || GetAuthority(entry, hostId) != player) return false;
            var thrown = entry.Thrown;
            thrown.Flags |= WKTReturnRebarThrown.FLAG_STUCK;
            thrown.LevelKey = levelKey;
            thrown.Position = position;
            thrown.Rotation = rotation;
            thrown.Velocity = Vector3.zero;
            return true;
        }

        public bool OwnerRecall(uint id, byte player, bool ownerDead) {
            if (ownerDead || !m_rebars.TryGetValue(id, out var entry) || entry.Recaller != NOBODY || entry.Thrown.IsOwnerless || entry.Thrown.Owner != player)
                return false;
            SetRecaller(entry, player);
            return true;
        }

        public bool Claim(uint id, byte claimer, bool claimerDead, bool ownerDead, bool ownerPresent) {
            if (!m_rebars.TryGetValue(id, out var entry) || !IsClaimable(entry, claimerDead, ownerDead, ownerPresent)) return false;
            SetRecaller(entry, claimer);
            return true;
        }

        public bool Grant(uint id, byte recaller) {
            if (recaller == NOBODY || !m_rebars.TryGetValue(id, out var entry) || entry.Recaller != NOBODY) return false;
            SetRecaller(entry, recaller);
            return true;
        }

        public bool Release(uint id, byte player, byte hostId, bool authorityPresent, Vector3 position, Vector3 velocity) {
            if (!m_rebars.TryGetValue(id, out var entry)) return false;
            var byRecaller = entry.Recaller != NOBODY && player == entry.Recaller;
            var byHost = player == hostId && !authorityPresent;
            if (!byRecaller && !byHost) return false;
            entry.Recaller = NOBODY;
            var thrown = entry.Thrown;
            thrown.Flags = WKTReturnRebarThrown.FLAG_OWNERLESS;
            thrown.LevelKey = 0;
            thrown.Position = position;
            thrown.Velocity = velocity;
            return true;
        }

        public bool Remove(uint id, byte player, byte hostId) {
            if (!m_rebars.TryGetValue(id, out var entry) || GetAuthority(entry, hostId) != player) return false;
            m_rebars.Remove(id);
            m_removed.Add(id);
            return true;
        }

        public void ForgetLevel(ulong levelKey) {
            m_idScratch.Clear();
            foreach (var pair in m_rebars) {
                if (pair.Value.Recaller == NOBODY && pair.Value.Thrown.IsStuck && pair.Value.Thrown.LevelKey == levelKey)
                    m_idScratch.Add(pair.Key);
            }
            foreach (var id in m_idScratch)
                m_rebars.Remove(id);
            m_idScratch.Clear();
        }

        public void GetIds(List<uint> ids) {
            ids.Clear();
            foreach (var id in m_rebars.Keys)
                ids.Add(id);
        }

        private static void SetRecaller(Entry entry, byte recaller) {
            entry.Recaller = recaller;
            entry.Thrown.Flags = (byte)(entry.Thrown.Flags & ~WKTReturnRebarThrown.FLAG_STUCK);
            entry.Thrown.LevelKey = 0;
        }

        internal sealed class Entry {
            public WKTReturnRebarThrown Thrown { get; } = new();
            public byte Recaller { get; set; } = NOBODY;
        }
    }
}
