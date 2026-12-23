using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public readonly struct WKTRiderBuck {
        public const int SIZE = sizeof(ushort) + sizeof(float) + sizeof(byte);
        public const float MAX_TIME = 1e4f;

        public ushort Handle { get; }
        public float Time { get; }
        public byte Hits { get; }

        public WKTRiderBuck(ushort handle, float time, byte hits) {
            Handle = handle;
            Time = time;
            Hits = hits;
        }

        public void Write(NetDataWriter writer) {
            writer.Put(Handle);
            writer.Put(Time);
            writer.Put(Hits);
        }

        public static bool TryRead(NetDataReader reader, out WKTRiderBuck value) {
            value = default;
            if (!reader.TryGetUShort(out var handle) || handle == 0 || !reader.TryGetFloat(out var time) || !(time >= -MAX_TIME && time <= MAX_TIME)) return false;
            if (!reader.TryGetByte(out var hits)) return false;
            value = new WKTRiderBuck(handle, time, hits);
            return true;
        }
    }
}
