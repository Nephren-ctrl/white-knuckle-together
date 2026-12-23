namespace WhiteKnuckleTogether {
    internal enum WKTVoiceFrameKind : byte {
        Silence,
        Packet,
        FromNext,
        Lost
    }
}
