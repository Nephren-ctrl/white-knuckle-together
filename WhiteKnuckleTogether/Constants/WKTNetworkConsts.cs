namespace WhiteKnuckleTogether {
    public static class WKTNetworkConsts {
        public const int SEND_RATE = 20;
        public const float SEND_DELTA = 1f / SEND_RATE;
        public const ushort PROTOCOL_VERSION = 50;
        public const int MAX_MESSAGE_SIZE = 512 * 1024;
        public const int MAX_VERSION_LENGTH = 64;
        public const float HANDSHAKE_TIMEOUT = 10f;
        public const float MIGRATION_TIMEOUT = 20f;
        public const float MIGRATION_RETRY_DELAY = 1f;
        public const float RECONNECT_TIMEOUT = 30f;
        public const int MAX_PROFILE_ENTRIES = 1024;
        public const int MAX_PROFILE_FACILITIES = 64;
        public const int MAX_PROFILE_ID_LENGTH = 96;
    }
}
