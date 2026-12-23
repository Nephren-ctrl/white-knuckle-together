using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public readonly struct WKTPitonChange {
        public const byte HAMMERED = 0;
        public const byte REMOVED = 1;
        public const float MAX_AMOUNT = 10f;
        public const int SIZE = sizeof(uint) + sizeof(byte) + sizeof(float);

        public readonly uint Id;
        public readonly byte Change;
        public readonly float Amount;

        public WKTPitonChange(uint id, byte change, float amount = 0f) {
            Id = id;
            Change = change;
            Amount = amount;
        }

        public void Write(NetDataWriter writer) {
            writer.Put(Id);
            writer.Put(Change);
            writer.Put(Amount);
        }

        public static bool TryRead(NetDataReader reader, out WKTPitonChange change) {
            change = default;
            if (!reader.TryGetUInt(out var id) || id == 0 || !reader.TryGetByte(out var kind) || kind > REMOVED) return false;
            if (!reader.TryGetFloat(out var amount) || !(amount >= 0f && amount <= MAX_AMOUNT)) return false;
            change = new WKTPitonChange(id, kind, amount);
            return true;
        }
    }
}
