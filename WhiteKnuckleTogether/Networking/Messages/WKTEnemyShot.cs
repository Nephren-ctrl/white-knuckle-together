using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public static class WKTShotId {
        public const uint MAX_SEQUENCE = 0xFFFFFF;

        public static uint Of(byte origin, uint sequence) => ((uint)origin << 24) | (sequence & MAX_SEQUENCE);

        public static byte OriginOf(uint shotId) => (byte)(shotId >> 24);

        public static uint Next(uint sequence) => (sequence & MAX_SEQUENCE) == MAX_SEQUENCE ? 1 : sequence + 1;
    }

    public readonly struct WKTShotFired {
        public readonly uint ShotId;
        public readonly ushort Shooter;
        public readonly string Prefab;
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;
        public readonly Vector3 Direction;
        public readonly float Damage;
        public readonly bool Held;

        public WKTShotFired(uint shotId, ushort shooter, string prefab, Vector3 position, Quaternion rotation, Vector3 direction, float damage, bool held) {
            ShotId = shotId;
            Shooter = shooter;
            Prefab = prefab;
            Position = position;
            Rotation = rotation;
            Direction = direction;
            Damage = damage;
            Held = held;
        }

        public void Write(NetDataWriter writer) {
            writer.Put(ShotId);
            writer.Put(Shooter);
            writer.Put(Prefab, WKTWire.MAX_ID_LENGTH);
            WKTWire.Put(writer, Position);
            WKTWire.Put(writer, Rotation);
            WKTWire.Put(writer, Direction);
            writer.Put(Damage);
            writer.Put(Held);
        }

        public static bool TryRead(NetDataReader reader, out WKTShotFired shot) {
            shot = default;
            if (!reader.TryGetUInt(out var shotId) || shotId == 0 || !reader.TryGetUShort(out var shooter) || shooter == 0) return false;
            if (!WKTReaderUtility.TryGetBoundedString(reader, WKTWire.MAX_ID_LENGTH, out var prefab) || string.IsNullOrEmpty(prefab)) return false;
            if (!WKTWire.TryGetPosition(reader, out var position) || !WKTWire.TryGetRotation(reader, out var rotation)) return false;
            if (!WKTWire.TryGetPosition(reader, out var direction) || direction.sqrMagnitude > 1.01f) return false;
            if (!WKTWire.TryGetAmount(reader, out var damage) || !reader.TryGetBool(out var held)) return false;
            shot = new WKTShotFired(shotId, shooter, prefab, position, rotation, direction, damage, held);
            return true;
        }
    }

    public readonly struct WKTShotPose {
        public readonly uint ShotId;
        public readonly ushort Shooter;
        public readonly string Prefab;
        public readonly Vector3 Position;
        public readonly Vector3 Direction;
        public readonly Quaternion Rotation;

        private WKTShotPose(uint shotId, ushort shooter, string prefab, Vector3 position, Vector3 direction, Quaternion rotation) {
            ShotId = shotId;
            Shooter = shooter;
            Prefab = prefab;
            Position = position;
            Direction = direction;
            Rotation = rotation;
        }

        public static WKTShotPose Released(uint shotId, Vector3 position, Vector3 direction) =>
            new(shotId, 0, string.Empty, position, Vector3.ClampMagnitude(direction, 1f), Quaternion.identity);

        public static WKTShotPose Stuck(uint shotId, ushort shooter, string prefab, Vector3 position, Quaternion rotation) =>
            new(shotId, shooter, prefab, position, Vector3.zero, rotation);

        public void WriteReleased(NetDataWriter writer) {
            writer.Put(ShotId);
            WKTWire.Put(writer, Position);
            WKTWire.Put(writer, Direction);
        }

        public void WriteStuck(NetDataWriter writer) {
            writer.Put(ShotId);
            writer.Put(Shooter);
            writer.Put(Prefab, WKTWire.MAX_ID_LENGTH);
            WKTWire.Put(writer, Position);
            WKTWire.Put(writer, Rotation);
        }

        public static bool TryReadReleased(NetDataReader reader, out WKTShotPose pose) {
            pose = default;
            if (!reader.TryGetUInt(out var shotId) || shotId == 0 || !WKTWire.TryGetPosition(reader, out var position) ||
                !WKTWire.TryGetPosition(reader, out var direction) || direction.sqrMagnitude > 1.01f) return false;
            pose = Released(shotId, position, direction);
            return true;
        }

        public static bool TryReadStuck(NetDataReader reader, out WKTShotPose pose) {
            pose = default;
            if (!reader.TryGetUInt(out var shotId) || shotId == 0 || !reader.TryGetUShort(out var shooter)) return false;
            if (!WKTReaderUtility.TryGetBoundedString(reader, WKTWire.MAX_ID_LENGTH, out var prefab) || string.IsNullOrEmpty(prefab)) return false;
            if (!WKTWire.TryGetPosition(reader, out var position) || !WKTWire.TryGetRotation(reader, out var rotation)) return false;
            pose = Stuck(shotId, shooter, prefab, position, rotation);
            return true;
        }
    }
}
