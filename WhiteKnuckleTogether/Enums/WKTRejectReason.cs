namespace WhiteKnuckleTogether {
    public enum WKTRejectReason : byte {
        None,
        Malformed,
        ProtocolMismatch,
        GameVersionMismatch,
        ModVersionMismatch,
        LobbyFull,
        AlreadyConnected,
        HandshakeTimeout,
        RunInProgress,
        Kicked,
        Banned
    }
}
