namespace WhiteKnuckleTogether {
    internal static class WKTPlayModeDefaults {
        private static readonly ModifierId[] s_coopOnly = { ModifierId.GrabAssists, ModifierId.ShareRoaches, ModifierId.KeepTogether };

        public static OrbRadiusId DefaultOrbRadius => OrbRadiusId.Medium;

        public static bool IsAvailable(PlayModeId mode, ModifierId modifier) =>
            mode == PlayModeId.Coop || System.Array.IndexOf(s_coopOnly, modifier) < 0;

        public static bool GetDefault(PlayModeId mode, ModifierId modifier, out bool hasDefault) {
            hasDefault = true;
            switch (modifier) {
                case ModifierId.IronKnuckle:
                case ModifierId.Hard:
                    hasDefault = false;
                    return false;
                case ModifierId.Instanced:
                    return mode == PlayModeId.Race;
                case ModifierId.ShareRoaches:
                case ModifierId.GrabAssists:
                case ModifierId.ProximityVoice:
                case ModifierId.DeadCanTalk:
                case ModifierId.ItemStealing:
                case ModifierId.ShareTimedHandholds:
                    return mode == PlayModeId.Coop;
                case ModifierId.InstancedArtifacts:
                    return true;
                case ModifierId.KeepTogether:
                    return false;
                default:
                    hasDefault = false;
                    return false;
            }
        }

        public static void Apply(PlayModeId mode) {
            WKTLobbyModifierToggle.ApplyDefaults(mode);
            WKTLobbyOrbRadiusDropdown.ApplyDefault();
        }
    }
}
