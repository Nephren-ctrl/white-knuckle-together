namespace WhiteKnuckleTogether {
    public static class WKTLobbyJoinRequest {
        public static WKTLobbyJoinAction Decide(NetworkMode mode, bool isOnMainMenu, ulong requestedLobbyId, ulong currentLobbyId) {
            if (mode != NetworkMode.None && requestedLobbyId == currentLobbyId) return WKTLobbyJoinAction.Ignore;
            if (!isOnMainMenu) return WKTLobbyJoinAction.Defer;
            return mode == NetworkMode.None ? WKTLobbyJoinAction.Join : WKTLobbyJoinAction.LeaveThenJoin;
        }
    }
}
