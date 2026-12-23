using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public readonly struct WKTAttackEvent {
        public const int SIZE = sizeof(ushort) + sizeof(byte);

        public readonly ushort Handle;
        public readonly byte Attack;

        public WKTAttackEvent(ushort handle, byte attack) {
            Handle = handle;
            Attack = attack;
        }

        public void Write(NetDataWriter writer) {
            writer.Put(Handle);
            writer.Put(Attack);
        }

        public static bool TryRead(NetDataReader reader, out WKTAttackEvent attackEvent) {
            attackEvent = default;
            if (!reader.TryGetUShort(out var handle) || handle == 0 || !reader.TryGetByte(out var attack)) return false;
            attackEvent = new WKTAttackEvent(handle, attack);
            return true;
        }
    }
}
