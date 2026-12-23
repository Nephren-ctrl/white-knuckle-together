using System;
using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    internal sealed class WKTAuthorityTable<THandle> where THandle : unmanaged, IEquatable<THandle> {
        public const byte HOST = WKTAuthorityTable.HOST;
        public const byte NOBODY = WKTAuthorityTable.NOBODY;
        private readonly Dictionary<THandle, Record> m_records = new();
        private readonly List<THandle> m_scratch = new();
        private readonly Func<byte, bool> m_isEligible;

        public byte HostId { get; set; } = HOST;
        public double MinHold { get; }
        public double DamageCooldown { get; }
        public double Timeout { get; }
        public int Count => m_records.Count;

        public WKTAuthorityTable(Func<byte, bool> isEligible, double minHold, double damageCooldown, double timeout) {
            m_isEligible = isEligible;
            MinHold = minHold;
            DamageCooldown = damageCooldown;
            Timeout = timeout;
        }

        public byte OwnerOf(THandle handle) => m_records.TryGetValue(handle, out var record) ? record.Owner : HOST;

        public bool IsHeldBy(THandle handle, byte playerId) => m_records.TryGetValue(handle, out var record) && record.Grabbers.Contains(playerId);

        public byte EngagedOf(THandle handle) =>m_records.TryGetValue(handle, out var record) ? record.Engaged : NOBODY;

        public bool Grab(THandle handle, byte playerId, double now, out byte owner) {
            var record = Get(handle);
            record.Grabbers.Add(playerId);
            return Commit(handle, record, now, out owner);
        }

        public bool Release(THandle handle, byte playerId, double now, out byte owner) {
            if (!m_records.TryGetValue(handle, out var record) || !record.Grabbers.Remove(playerId)) {
                owner = OwnerOf(handle);
                return false;
            }
            return Commit(handle, record, now, out owner);
        }

        public bool SetEngaged(THandle handle, byte playerId, WKTEngageReason reason, double now, out byte owner) {
            var record = Get(handle);
            if (record.Engaged == playerId || !MayEngage(record, playerId, reason, now)) {
                owner = record.Owner;
                return false;
            }
            record.Engaged = playerId;
            record.EngagedAt = now;
            if (reason == WKTEngageReason.Damage)
                record.DamagedAt = now;
            return Commit(handle, record, now, out owner);
        }

        public bool Heard(THandle handle, byte playerId, double now) {
            if (!m_records.TryGetValue(handle, out var record) || record.Owner != playerId) return false;
            record.LastHeard = now;
            m_records[handle] = record;
            return true;
        }

        public void OnPlayerGone(byte playerId, double now, List<Change> changes) {
            CollectKeys();
            foreach (var handle in m_scratch) {
                var record = m_records[handle];
                var touched = record.Grabbers.Remove(playerId);
                if (record.Engaged == playerId) {
                    record.Engaged = NOBODY;
                    record.EngagedAt = now;
                    touched = true;
                }
                if (touched || record.Owner == playerId)
                    CommitInto(handle, record, now, changes);
            }
        }

        public void Expire(double now, List<Change> changes) {
            CollectKeys();
            foreach (var handle in m_scratch) {
                var record = m_records[handle];
                if (IsIdle(record, now)) {
                    m_records.Remove(handle);
                    continue;
                }
                if (record.Owner == HOST || now - record.LastHeard <= Timeout) continue;
                var silent = record.Owner;
                record.Grabbers.Remove(silent);
                if (record.Engaged == silent) {
                    record.Engaged = NOBODY;
                    record.EngagedAt = now;
                }
                CommitInto(handle, record, now, changes);
            }
        }

        public void Forget(THandle handle) => m_records.Remove(handle);

        public void Clear() => m_records.Clear();

        private bool MayEngage(in Record record, byte playerId, WKTEngageReason reason, double now) {
            if (playerId != NOBODY && playerId != HostId && !m_isEligible(playerId)) return false;
            switch (reason) {
                case WKTEngageReason.Lost:
                    return true;
                case WKTEngageReason.Acquired:
                case WKTEngageReason.Nearest:
                    return now - record.EngagedAt >= MinHold;
                case WKTEngageReason.Damage:
                    return playerId != NOBODY && now - record.DamagedAt >= DamageCooldown;
                default:
                    return false;
            }
        }

        private bool IsIdle(in Record record, double now) =>
            record.Owner == HOST && record.Grabbers.Count == 0 && record.Engaged == NOBODY && now - record.EngagedAt >= MinHold &&
            now - record.DamagedAt >= DamageCooldown;

        private Record Get(THandle handle) => m_records.TryGetValue(handle, out var record) ? record : Record.Empty;

        private bool Commit(THandle handle, Record record, double now, out byte owner) {
            var previous = record.Owner;
            owner = WKTAuthorityTable.Resolve(record.Grabbers, record.Engaged, m_isEligible, HostId);
            record.Owner = owner;
            if (owner != previous)
                record.LastHeard = now;
            if (IsIdle(record, now))
                m_records.Remove(handle);
            else
                m_records[handle] = record;
            return owner != previous;
        }

        private void CommitInto(THandle handle, Record record, double now, List<Change> changes) {
            if (Commit(handle, record, now, out var owner))
                changes.Add(new Change(handle, owner));
        }

        private void CollectKeys() {
            m_scratch.Clear();
            foreach (var handle in m_records.Keys)
                m_scratch.Add(handle);
        }

        public readonly struct Change {
            public readonly THandle Handle;
            public readonly byte Owner;

            public Change(THandle handle, byte owner) {
                Handle = handle;
                Owner = owner;
            }
        }

        private struct Record {
            public static readonly Record Empty = new() {
                Owner = HOST,
                Engaged = NOBODY,
                EngagedAt = double.NegativeInfinity,
                DamagedAt = double.NegativeInfinity
            };
            public WKTGrabberSet Grabbers;
            public byte Owner;
            public byte Engaged;
            public double EngagedAt;
            public double DamagedAt;
            public double LastHeard;
        }
    }

    internal static class WKTAuthorityTable {
        public const byte HOST = 255;
        public const byte NOBODY = 255;

        public static byte Resolve(in WKTGrabberSet grabbers, byte engaged, Func<byte, bool> isEligible, byte hostId) {
            var holder = HOST;
            var holders = 0;
            for (var i = 0; i < grabbers.Count; i++) {
                var grabber = grabbers[i];
                if (grabber != hostId && !isEligible(grabber)) continue;
                holder = grabber;
                holders++;
            }
            switch (holders) {
                case 1:
                    return holder == hostId ? HOST : holder;
                case > 1:
                    return HOST;
            }
            if (engaged == NOBODY || engaged == hostId || !isEligible(engaged)) return HOST;
            return engaged;
        }
    }
}
