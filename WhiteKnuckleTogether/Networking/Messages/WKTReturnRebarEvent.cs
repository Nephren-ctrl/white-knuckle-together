using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public readonly struct WKTReturnRebarEvent {
        public const byte STUCK = 0;
        public const byte RECALL = 1;
        public const byte CLAIM = 2;
        public const byte RELEASED = 3;
        public const byte REMOVED = 4;
        public const int SIZE = sizeof(uint) + sizeof(byte) * 2 + sizeof(ulong) + WKTWire.VECTOR3_SIZE * 2 + WKTWire.QUATERNION_SIZE;

        public readonly uint Id;
        public readonly byte Kind;
        public readonly byte Player;
        public readonly ulong LevelKey;
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;
        public readonly Vector3 Velocity;

        public WKTReturnRebarEvent(uint id, byte kind, byte player, ulong levelKey, Vector3 position, Quaternion rotation, Vector3 velocity) {
            Id = id;
            Kind = kind;
            Player = player;
            LevelKey = levelKey;
            Position = position;
            Rotation = rotation;
            Velocity = velocity;
        }

        public static WKTReturnRebarEvent Of(uint id, byte kind, byte player) => new(id, kind, player, 0, Vector3.zero, Quaternion.identity, Vector3.zero);

        public WKTReturnRebarEvent WithPlayer(byte player) => new(Id, Kind, player, LevelKey, Position, Rotation, Velocity);

        public void Write(NetDataWriter writer) {
            writer.Put(Id);
            writer.Put(Kind);
            writer.Put(Player);
            writer.Put(LevelKey);
            WKTWire.Put(writer, Position);
            WKTWire.Put(writer, Rotation);
            WKTWire.Put(writer, Velocity);
        }

        public static bool TryRead(NetDataReader reader, out WKTReturnRebarEvent rebarEvent) {
            rebarEvent = default;
            if (!reader.TryGetUInt(out var id) || id == 0 || !reader.TryGetByte(out var kind) || kind > REMOVED || !reader.TryGetByte(out var player)) return false;
            if (!reader.TryGetULong(out var levelKey) || (kind == STUCK && levelKey == 0)) return false;
            if (!WKTWire.TryGetPosition(reader, out var position) || !WKTWire.TryGetRotation(reader, out var rotation)) return false;
            if (!WKTWire.TryGetPosition(reader, out var velocity) || velocity.sqrMagnitude > WKTPlayerShot.MAX_SPEED * WKTPlayerShot.MAX_SPEED) return false;
            rebarEvent = new WKTReturnRebarEvent(id, kind, player, levelKey, position, rotation, velocity);
            return true;
        }
    }
}
