using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public readonly struct WKTEntityAuthority {
        public const byte HOST = 255;
        public const byte NOBODY = 255;
        public const int SIZE = sizeof(ushort) + sizeof(byte) + WKTWire.VECTOR3_SIZE * 3 + WKTWire.QUATERNION_SIZE + sizeof(float) + sizeof(byte);
        private const float c_max_health = 1e7f;

        public ushort Handle { get; }
        public byte Owner { get; }
        public WKTEntityPose Pose { get; }
        public Vector3 Velocity { get; }
        public Vector3 AngularVelocity { get; }
        public float Health { get; }
        public byte Engaged { get; }

        public WKTEntityAuthority(ushort handle, byte owner, in WKTEntityPose pose, Vector3 velocity, Vector3 angularVelocity, float health, byte engaged) {
            Handle = handle;
            Owner = owner;
            Pose = pose;
            Velocity = velocity;
            AngularVelocity = angularVelocity;
            Health = health;
            Engaged = engaged;
        }

        public void Write(NetDataWriter writer) {
            writer.Put(Handle);
            writer.Put(Owner);
            WKTWire.Put(writer, Pose.Position);
            WKTWire.Put(writer, Pose.Rotation);
            WKTWire.Put(writer, Velocity);
            WKTWire.Put(writer, AngularVelocity);
            writer.Put(Health);
            writer.Put(Engaged);
        }

        public static bool TryRead(NetDataReader reader, out WKTEntityAuthority value) {
            value = default;
            if (!reader.TryGetUShort(out var handle) || handle == 0 || !reader.TryGetByte(out var owner)) return false;
            if (!WKTWire.TryGetPosition(reader, out var position) || !WKTWire.TryGetRotation(reader, out var rotation)) return false;
            if (!WKTWire.TryGetVelocity(reader, out var velocity) || !WKTWire.TryGetVelocity(reader, out var angular)) return false;
            if (!reader.TryGetFloat(out var health) || !(health >= -c_max_health && health <= c_max_health)) return false;
            if (!reader.TryGetByte(out var engaged)) return false;
            value = new WKTEntityAuthority(handle, owner, new WKTEntityPose(position, rotation), velocity, angular, health, engaged);
            return true;
        }
    }
}
