namespace WhiteKnuckleTogether {
    internal static class WKTChargeBits {
        public const int MAX_ATTACK_INDEX = 126;
        private const byte c_charging = 1;

        public static byte Encode(bool charging, int attack) =>
            charging && attack >= 0 && attack <= MAX_ATTACK_INDEX ? (byte)(c_charging | ((attack + 1) << 1)) : (byte)0;

        public static bool TryDecode(byte bits, out int attack) {
            attack = (bits >> 1) - 1;
            return (bits & c_charging) != 0 && attack >= 0;
        }
    }
}
