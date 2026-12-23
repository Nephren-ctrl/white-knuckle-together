namespace WhiteKnuckleTogether {
    public static class WKTVoiceConsts {
        public const int SAMPLE_RATE = 48000;
        public const int FRAME_SAMPLES = 960;
        public const float FRAME_SECONDS = (float)FRAME_SAMPLES / SAMPLE_RATE;
        public const int BITRATE = 48000;
        public const int MAX_PACKET_BYTES = 400;
        public const float RANGE = 60f;
        public const float FULL_VOLUME_DISTANCE = 4.5f;
        public const float PLAYBACK_GAIN = 1.2f;
        public const float MANUAL_MIC_GAIN = 2f;
    }
}
