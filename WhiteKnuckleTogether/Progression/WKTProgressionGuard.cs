namespace WhiteKnuckleTogether {
    internal static class WKTProgressionGuard {
        private static StatManager? s_statManagerDuringRun;

        public static void EngageForRun(WKTProgressionProfile shared) {
            if (!WKTProgressionLock.IsLocked) {
                s_statManagerDuringRun = StatManager.instance;
                WKTProgressionLock.Engage();
            }
            WKTSharedProgressionOverride.Activate(shared);
            ApplyToLoadedState();
        }

        public static void RollbackAndRelease() {
            if (!WKTProgressionLock.IsLocked) return;
            WKTSharedProgressionOverride.Deactivate();
            var statManager = StatManager.instance;
            if (statManager != null && ReferenceEquals(statManager, s_statManagerDuringRun))
                ReloadStats(statManager);
            s_statManagerDuringRun = null;
            if (CL_AchievementManager.instance != null && StatManager.saveData != null)
                CL_AchievementManager.LoadAchievements(StatManager.saveData.flags);
            WKTProgressionLock.Release();
            if (CL_ProgressionManager.instance == null || StatManager.saveData == null) return;
            var unlockAll = SettingsManager.settings != null && SettingsManager.settings.unlockAll;
            foreach (var unlock in CL_ProgressionManager.GetUnlockList()) {
                if (unlock != null)
                    unlock.state = unlockAll;
            }
            CL_ProgressionManager.RefreshExperience();
        }

        private static void ApplyToLoadedState() {
            if (SettingsManager.settings != null)
                SettingsManager.settings.unlockAll = false;
            var saveData = StatManager.saveData;
            if (saveData != null) {
                WKTSharedProgressionOverride.FilterSaveData(saveData);
                if (CL_AchievementManager.instance != null)
                    CL_AchievementManager.LoadAchievements(saveData.flags);
            }
            if (CL_ProgressionManager.instance == null) return;
            foreach (var unlock in CL_ProgressionManager.GetUnlockList()) {
                if (unlock != null)
                    unlock.state = WKTSharedProgressionOverride.IsUnlockShared(unlock.id);
            }
        }

        private static void ReloadStats(StatManager statManager) {
            WKT.Instance.Logger.LogInfo("Reloading stats that survived the multiplayer run.");
            StatManager.sessionStats = new StatManager.GameStats();
            StatManager.saveData = null;
            statManager.LoadStats();
            StatManager.saveData!.gameStats.InitializeDictionary();
            StatManager.sessionStats.InitializeDictionary();
            if (StatManager.saveData.gameModes == null) return;
            foreach (var gameMode in StatManager.saveData.gameModes)
                gameMode.stats.InitializeDictionary();
        }
    }
}
