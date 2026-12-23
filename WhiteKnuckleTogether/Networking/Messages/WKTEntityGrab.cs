using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public readonly struct WKTEntityGrab {
        public const int SIZE = sizeof(ushort) + sizeof(byte) + WKTWire.VECTOR3_SIZE;
        public const float MAX_ANCHOR = 100f;

        public ushort Handle { get; }
        public byte Part { get; }
        public Vector3 Anchor { get; }

        public WKTEntityGrab(ushort handle, byte part, Vector3 anchor) {
            Handle = handle;
            Part = part;
            Anchor = anchor;
        }

        public void Write(NetDataWriter writer) {
            writer.Put(Handle);
            writer.Put(Part);
            WKTWire.Put(writer, Anchor);
        }

        public static bool TryRead(NetDataReader reader, out WKTEntityGrab value) {
            value = default;
            if (!reader.TryGetUShort(out var handle) || handle == 0 || !reader.TryGetByte(out var part)) return false;
            if (!WKTWire.TryGetPosition(reader, out var anchor) || !(anchor.sqrMagnitude <= MAX_ANCHOR * MAX_ANCHOR)) return false;
            value = new WKTEntityGrab(handle, part, anchor);
            return true;
        }
    }
}
