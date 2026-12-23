using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public readonly struct WKTHandholdEvent {
        public const byte BROKE = 0;
        public const byte TIMER_FINISHED = 1;
        public const int SIZE = sizeof(ulong) + sizeof(byte) * 2;

        public readonly ulong Key;
        public readonly byte Kind;
        public readonly byte Module;

        public WKTHandholdEvent(ulong key, byte kind, byte module = 0) {
            Key = key;
            Kind = kind;
            Module = module;
        }

        public void Write(NetDataWriter writer) {
            writer.Put(Key);
            writer.Put(Kind);
            writer.Put(Module);
        }

        public static bool TryRead(NetDataReader reader, out WKTHandholdEvent handholdEvent) {
            handholdEvent = default;
            if (!reader.TryGetULong(out var key) || key == 0 || !reader.TryGetByte(out var kind) || kind > TIMER_FINISHED ||
                !reader.TryGetByte(out var module)) return false;
            handholdEvent = new WKTHandholdEvent(key, kind, module);
            return true;
        }
    }
}
