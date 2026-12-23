using System;
using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    internal static class WKTRunGamemodeSettings {
        public const string IRON_KNUCKLE_SETTING = "ironknuckle";
        public const string HARD_MODE_SETTING = "hardmode";
        private static readonly ModifierId[] s_modifiers = (ModifierId[])Enum.GetValues(typeof(ModifierId));

        public static bool TryGetSettingId(ModifierId modifier, out string settingId) {
            switch (modifier) {
                case ModifierId.IronKnuckle:
                    settingId = IRON_KNUCKLE_SETTING;
                    return true;
                case ModifierId.Hard:
                    settingId = HARD_MODE_SETTING;
                    return true;
                case ModifierId.Instanced:
                case ModifierId.ShareTimedHandholds:
                case ModifierId.ShareRoaches:
                case ModifierId.ItemStealing:
                case ModifierId.InstancedArtifacts:
                case ModifierId.GrabAssists:
                case ModifierId.ProximityVoice:
                case ModifierId.DeadCanTalk:
                case ModifierId.KeepTogether:
                    settingId = string.Empty;
                    return false;
                default:
                    throw new ArgumentOutOfRangeException(nameof(modifier), modifier, null);
            }
        }

        public static bool IsSettingUnlocked(bool hasUnlock, string? unlockId, WKTProgressionProfile shared) =>
            !hasUnlock || shared.HasUnlock(unlockId);

        public static void Resolve(M_Gamemode gamemode, WKTRunStart run, List<string> settingIds) {
            settingIds.Clear();
            foreach (var modifier in s_modifiers) {
                if (!run.HasModifier(modifier) || !TryGetSettingId(modifier, out var settingId)) continue;
                var setting = FindSetting(gamemode, settingId);
                if (setting != null && IsSettingUnlocked(setting.unlock != null, setting.unlock?.id, run.SharedProgression)) {
                    settingIds.Add(settingId);
                    continue;
                }
                WKT.Instance.Logger.LogInfo(setting == null ?
                    $"Dropped modifier {modifier}: gamemode {gamemode.gamemodeName} has no '{settingId}' setting." :
                    $"Dropped modifier {modifier}: not every player has unlocked it.");
                run.SetModifier(modifier, false);
            }
        }

        private static GamemodeSetting? FindSetting(M_Gamemode gamemode, string settingId) {
            if (gamemode.gamemodeSettings == null) return null;
            foreach (var setting in gamemode.gamemodeSettings) {
                if (setting != null && setting.id == settingId)
                    return setting;
            }
            return null;
        }
    }
}
