using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public readonly struct WKTPlayerShot {
        public const float MAX_SPEED = 2000f;

        public readonly byte Shooter;
        public readonly string ItemPrefab;
        public readonly string Projectile;
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;
        public readonly Vector3 Velocity;

        public WKTPlayerShot(byte shooter, string itemPrefab, string projectile, Vector3 position, Quaternion rotation, Vector3 velocity) {
            Shooter = shooter;
            ItemPrefab = itemPrefab;
            Projectile = projectile;
            Position = position;
            Rotation = rotation;
            Velocity = velocity;
        }

        public void Write(NetDataWriter writer) {
            writer.Put(Shooter);
            writer.Put(ItemPrefab, WKTWire.MAX_ID_LENGTH);
            writer.Put(Projectile, WKTWire.MAX_ID_LENGTH);
            WKTWire.Put(writer, Position);
            WKTWire.Put(writer, Rotation);
            WKTWire.Put(writer, Velocity);
        }

        public static bool TryRead(NetDataReader reader, out WKTPlayerShot shot) {
            shot = default;
            if (!reader.TryGetByte(out var shooter)) return false;
            if (!WKTReaderUtility.TryGetBoundedString(reader, WKTWire.MAX_ID_LENGTH, out var itemPrefab) || itemPrefab.Length == 0) return false;
            if (!WKTReaderUtility.TryGetBoundedString(reader, WKTWire.MAX_ID_LENGTH, out var projectile) || projectile.Length == 0) return false;
            if (!WKTWire.TryGetPosition(reader, out var position) || !WKTWire.TryGetRotation(reader, out var rotation)) return false;
            if (!WKTWire.TryGetPosition(reader, out var velocity) || velocity.sqrMagnitude > MAX_SPEED * MAX_SPEED) return false;
            shot = new WKTPlayerShot(shooter, itemPrefab, projectile, position, rotation, velocity);
            return true;
        }
    }
}
