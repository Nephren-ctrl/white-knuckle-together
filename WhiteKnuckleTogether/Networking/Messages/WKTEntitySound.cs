using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public readonly struct WKTEntitySound {
        public const float MAX_VOLUME = 16f;
        private const byte c_max_kind = (byte)WKTEntitySoundKind.Stop;

        public readonly ushort Handle;
        public readonly byte Handler;
        public readonly WKTEntitySoundKind Kind;
        public readonly byte Group;
        public readonly byte Set;
        public readonly float Volume;
        public readonly Vector3 Position;

        public WKTEntitySound(ushort handle, byte handler, WKTEntitySoundKind kind, byte group, byte set, float volume = 0f, Vector3 position = default) {
            Handle = handle;
            Handler = handler;
            Kind = kind;
            Group = group;
            Set = set;
            Volume = volume;
            Position = position;
        }

        public void Write(NetDataWriter writer) {
            writer.Put(Handle);
            writer.Put(Handler);
            writer.Put((byte)Kind);
            writer.Put(Group);
            writer.Put(Set);
            switch (Kind) {
                case WKTEntitySoundKind.PlayVolume:
                    writer.Put(Mathf.Clamp(Volume, 0f, MAX_VOLUME));
                    break;
                case WKTEntitySoundKind.PlayAt:
                    WKTWire.Put(writer, Position);
                    break;
            }
        }

        public static bool TryRead(NetDataReader reader, out WKTEntitySound sound) {
            sound = default;
            if (!reader.TryGetUShort(out var handle) || handle == 0 || !reader.TryGetByte(out var handler) || !reader.TryGetByte(out var kind) ||
                kind > c_max_kind || !reader.TryGetByte(out var group) || !reader.TryGetByte(out var set)) return false;
            var volume = 0f;
            var position = Vector3.zero;
            switch ((WKTEntitySoundKind)kind) {
                case WKTEntitySoundKind.PlayVolume:
                    if (!reader.TryGetFloat(out volume) || !(volume >= 0f && volume <= MAX_VOLUME)) return false;
                    break;
                case WKTEntitySoundKind.PlayAt:
                    if (!WKTWire.TryGetPosition(reader, out position)) return false;
                    break;
            }
            sound = new WKTEntitySound(handle, handler, (WKTEntitySoundKind)kind, group, set, volume, position);
            return true;
        }
    }
}
