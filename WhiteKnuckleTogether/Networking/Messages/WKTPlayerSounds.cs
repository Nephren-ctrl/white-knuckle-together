using System;

namespace WhiteKnuckleTogether {
    public readonly struct WKTPlayerSounds : IEquatable<WKTPlayerSounds> {
        public const int CAPACITY = 4;
        internal const int ENTRY_BITS = 16;
        private const int c_max_ahead = 128;
        private readonly ulong m_entries;

        public byte Newest { get; }
        public int Count { get; }

        internal WKTPlayerSounds(byte newest, int count, ulong entries) {
            Newest = newest;
            Count = count;
            m_entries = count >= CAPACITY ? entries : entries & ((1UL << (count * ENTRY_BITS)) - 1);
        }

        public WKTPlayerSounds Push(in WKTPlayerSound sound) =>
            new((byte)(Newest + 1), Count < CAPACITY ? Count + 1 : CAPACITY, m_entries << ENTRY_BITS | Pack(sound));

        public WKTPlayerSound Get(int age) {
            if (age < 0 || age >= Count) throw new ArgumentOutOfRangeException(nameof(age), age, "No sound is kept at this age.");
            var entry = m_entries >> (age * ENTRY_BITS);
            return new WKTPlayerSound((WKTPlayerSoundId)(byte)entry, (byte)(entry >> 8));
        }

        public int CountSince(int lastPlayed) {
            if (lastPlayed < 0) return 0;
            var ahead = (byte)(Newest - lastPlayed);
            if (ahead >= c_max_ahead) return 0;
            return ahead < Count ? ahead : Count;
        }

        public bool Equals(WKTPlayerSounds other) => Newest == other.Newest && Count == other.Count && m_entries == other.m_entries;

        public override bool Equals(object? obj) => obj is WKTPlayerSounds other && Equals(other);

        public override int GetHashCode() => (m_entries.GetHashCode() * 397 ^ Newest) * 397 ^ Count;

        public override string ToString() => $"{Count} sounds up to {Newest}";

        internal static ulong Pack(in WKTPlayerSound sound) => (ulong)sound.Material << 8 | (byte)sound.Id;
    }
}
