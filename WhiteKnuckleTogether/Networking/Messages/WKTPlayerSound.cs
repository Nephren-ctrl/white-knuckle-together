using System;

namespace WhiteKnuckleTogether {
    public readonly struct WKTPlayerSound : IEquatable<WKTPlayerSound> {
        public const WKTPlayerSoundId MAX_ID = WKTPlayerSoundId.JumpBoostPrime;

        public WKTPlayerSoundId Id { get; }
        public byte Material { get; }

        public WKTPlayerSound(WKTPlayerSoundId id, byte material = 0) {
            Id = id;
            Material = material;
        }

        public static bool IsDefined(WKTPlayerSoundId id) => id > WKTPlayerSoundId.None && id <= MAX_ID;

        public bool Equals(WKTPlayerSound other) => Id == other.Id && Material == other.Material;

        public override bool Equals(object? obj) => obj is WKTPlayerSound other && Equals(other);

        public override int GetHashCode() => (int)Id << 8 | Material;

        public override string ToString() => $"{Id} material {Material}";
    }
}
