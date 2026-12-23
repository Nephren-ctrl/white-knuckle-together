using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public readonly struct WKTRopePlaced {
        public const sbyte DEFAULT_EFFECT = -1;

        public readonly uint Id;
        public readonly string ItemPrefab;
        public readonly string Projectile;
        public readonly sbyte Effect;
        public readonly ulong LevelKey;
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;

        public WKTRopePlaced(uint id, string itemPrefab, string projectile, sbyte effect, ulong levelKey, Vector3 position, Quaternion rotation) {
            Id = id;
            ItemPrefab = itemPrefab;
            Projectile = projectile;
            Effect = effect;
            LevelKey = levelKey;
            Position = position;
            Rotation = rotation;
        }

        public void Write(NetDataWriter writer) {
            writer.Put(Id);
            writer.Put(ItemPrefab, WKTWire.MAX_ID_LENGTH);
            writer.Put(Projectile, WKTWire.MAX_ID_LENGTH);
            writer.Put(Effect);
            writer.Put(LevelKey);
            WKTWire.Put(writer, Position);
            WKTWire.Put(writer, Rotation);
        }

        public static bool TryRead(NetDataReader reader, out WKTRopePlaced placed) {
            placed = default;
            if (!reader.TryGetUInt(out var id) || id == 0) return false;
            if (!WKTReaderUtility.TryGetBoundedString(reader, WKTWire.MAX_ID_LENGTH, out var itemPrefab) || itemPrefab.Length == 0) return false;
            if (!WKTReaderUtility.TryGetBoundedString(reader, WKTWire.MAX_ID_LENGTH, out var projectile) || projectile.Length == 0) return false;
            if (!reader.TryGetSByte(out var effect) || effect < DEFAULT_EFFECT) return false;
            if (!reader.TryGetULong(out var levelKey) || levelKey == 0) return false;
            if (!WKTWire.TryGetPosition(reader, out var position) || !WKTWire.TryGetRotation(reader, out var rotation)) return false;
            placed = new WKTRopePlaced(id, itemPrefab, projectile, effect, levelKey, position, rotation);
            return true;
        }
    }
}
