using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public readonly struct WKTTongueEvent {
        public const byte NOBODY = byte.MaxValue;
        public const byte MAX_STATE = 3;
        public const int SIZE = sizeof(ushort) + sizeof(byte) + sizeof(byte) + WKTWire.VECTOR3_SIZE + sizeof(byte);

        public readonly ushort Handle;
        public readonly byte Tongue;
        public readonly byte State;
        public readonly Vector3 Target;
        public readonly byte Grabbed;

        public WKTTongueEvent(ushort handle, byte tongue, byte state, Vector3 target, byte grabbed) {
            Handle = handle;
            Tongue = tongue;
            State = state;
            Target = target;
            Grabbed = grabbed;
        }

        public void Write(NetDataWriter writer) {
            writer.Put(Handle);
            writer.Put(Tongue);
            writer.Put(State);
            WKTWire.Put(writer, Target);
            writer.Put(Grabbed);
        }

        public static bool TryRead(NetDataReader reader, out WKTTongueEvent tongueEvent) {
            tongueEvent = default;
            if (!reader.TryGetUShort(out var handle) || handle == 0 || !reader.TryGetByte(out var tongue)) return false;
            if (!reader.TryGetByte(out var state) || state > MAX_STATE) return false;
            if (!WKTWire.TryGetPosition(reader, out var target) || !reader.TryGetByte(out var grabbed)) return false;
            tongueEvent = new WKTTongueEvent(handle, tongue, state, target, grabbed);
            return true;
        }
    }
}
