namespace WhiteKnuckleTogether {
    public sealed class WKTSettings {
        public LobbyVisibilityId LocalLobbyVisibilityId { get; set; }
        public GamemodeId LocalSelectedGamemodeId { get; set; }
        public PlayModeId LocalPlayModeId { get; set; }
        public GooFollowId LocalGooFollowId { get; set; }
        public OrbRadiusId LocalOrbRadiusId { get; set; } = OrbRadiusId.Medium;
        public PlayerCollisionId LocalPlayerCollisionId { get; set; } = PlayerCollisionId.Soft;
        public byte LocalUntickedShortcuts { get; set; }
        public string LocalLobbyName { get; set; } = string.Empty;
    }
}