using System;
using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    internal static class WKTSharedProgressionOverride {
        private static readonly WKTProgressionProfile s_shared = new();
        private static readonly List<string> s_runSettings = new();
        private static readonly Predicate<GamemodeSetting.GamemodeSettingSaveData?> s_isNull = setting => setting == null;
        private static string? s_runGamemodeName;

        public static bool IsActive { get; private set; }

        public static void Activate(WKTProgressionProfile shared) {
            s_shared.CopyFrom(shared);
            IsActive = true;
        }

        public static void Deactivate() {
            IsActive = false;
            s_shared.Clear();
            s_runGamemodeName = null;
            s_runSettings.Clear();
        }

        public static void SetRunGamemodeSettings(string gamemodeName, List<string> settingIds) {
            s_runGamemodeName = gamemodeName;
            s_runSettings.Clear();
            s_runSettings.AddRange(settingIds);
        }

        public static bool IsUnlockShared(string? unlockId) => s_shared.HasUnlock(unlockId);

        public static bool FilterUnlock(string? unlockId, bool original) =>
            original && (!IsActive || s_shared.HasUnlock(unlockId));

        public static bool FilterAchievement(string? achievementId, bool original) =>
            original && (!IsActive || s_shared.HasAchievement(achievementId));

        public static void FilterSaveData(StatManager.SaveData saveData) {
            if (!IsActive) return;
            ApplyRunGamemodeSettings(saveData);
            if (saveData.flags != null) {
                foreach (var flag in saveData.flags) {
                    if (flag != null && flag.value && !s_shared.HasFlag(flag.name))
                        flag.value = false;
                }
            }
            if (saveData.facilities == null) return;
            foreach (var facility in saveData.facilities) {
                var upgrades = facility?.upgrades;
                if (upgrades == null) continue;
                for (var i = upgrades.Count - 1; i >= 0; i--) {
                    var upgrade = upgrades[i];
                    if (upgrade == null) continue;
                    if (!s_shared.HasUpgrade(facility!.id, upgrade.id))
                        upgrades.RemoveAt(i);
                    else if (upgrade.owned && !s_shared.OwnsUpgrade(facility.id, upgrade.id))
                        upgrade.owned = false;
                }
            }
        }

        private static void ApplyRunGamemodeSettings(StatManager.SaveData saveData) {
            if (s_runGamemodeName == null) return;
            var gameMode = FindGameMode(saveData, s_runGamemodeName);
            if (gameMode == null) {
                saveData.SetupGamemode(s_runGamemodeName);
                gameMode = FindGameMode(saveData, s_runGamemodeName)!;
            }
            var settings = gameMode.activeSettings ??= new List<GamemodeSetting.GamemodeSettingSaveData>();
            settings.RemoveAll(s_isNull);
            foreach (var setting in settings)
                setting.state = s_runSettings.Contains(setting.id);
            foreach (var id in s_runSettings) {
                if (!HasSetting(settings, id))
                    settings.Add(new GamemodeSetting.GamemodeSettingSaveData { id = id, state = true });
            }
        }

        private static bool HasSetting(List<GamemodeSetting.GamemodeSettingSaveData> settings, string id) {
            foreach (var setting in settings) {
                if (setting.id == id)
                    return true;
            }
            return false;
        }

        private static StatManager.SaveData.GameModeData? FindGameMode(StatManager.SaveData saveData, string name) {
            if (saveData.gameModes == null) return null;
            foreach (var gameMode in saveData.gameModes) {
                if (gameMode != null && gameMode.name == name)
                    return gameMode;
            }
            return null;
        }
    }
}
