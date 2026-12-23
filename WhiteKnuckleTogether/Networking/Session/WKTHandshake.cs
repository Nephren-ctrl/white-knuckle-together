using System;

namespace WhiteKnuckleTogether {
    public static class WKTHandshake {
        public static WKTRejectReason Validate(in WKTHelloMessage hello, string gameVersion, string modVersion,
                                               int playerCount, int maxPlayers, bool alreadyConnected,
                                               bool runInProgress, bool banned = false) {
            if (hello.ProtocolVersion != WKTNetworkConsts.PROTOCOL_VERSION)
                return WKTRejectReason.ProtocolMismatch;
            if (!string.Equals(hello.ModVersion, modVersion, StringComparison.Ordinal))
                return WKTRejectReason.ModVersionMismatch;
            if (!string.Equals(hello.GameVersion, gameVersion, StringComparison.Ordinal))
                return WKTRejectReason.GameVersionMismatch;
            if (banned)
                return WKTRejectReason.Banned;
            if (alreadyConnected)
                return WKTRejectReason.AlreadyConnected;
            if (runInProgress)
                return WKTRejectReason.RunInProgress;
            if (playerCount >= maxPlayers)
                return WKTRejectReason.LobbyFull;
            return WKTRejectReason.None;
        }
    }
}
