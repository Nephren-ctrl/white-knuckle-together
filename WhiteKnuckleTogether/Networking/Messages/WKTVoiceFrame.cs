using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    internal static class WKTVoiceFrame {
        public const byte FLAG_TO_LIVING = 1;

        public static void Write(NetDataWriter writer, ushort sequence, byte[] packet, int length) {
            writer.Put(sequence);
            writer.Put((ushort)length);
            writer.Put(packet, 0, length);
        }

        public static bool TryRead(NetDataReader reader, out ushort sequence, byte[] packet, out int length) {
            length = 0;
            if (!reader.TryGetUShort(out sequence) || !reader.TryGetUShort(out var size)) return false;
            if (size == 0 || size > WKTVoiceConsts.MAX_PACKET_BYTES || reader.AvailableBytes < size) return false;
            reader.GetBytes(packet, size);
            length = size;
            return true;
        }

        public static void WriteToLiving(NetDataWriter writer, Vector3 wirePosition) {
            writer.Put(FLAG_TO_LIVING);
            WKTWire.Put(writer, wirePosition);
        }

        public static bool TryReadToLiving(NetDataReader reader, out Vector3 wirePosition) {
            wirePosition = default;
            if (!reader.TryGetByte(out var flags) || (flags & FLAG_TO_LIVING) == 0) return false;
            return WKTWire.TryGetPosition(reader, out wirePosition);
        }
    }
}
