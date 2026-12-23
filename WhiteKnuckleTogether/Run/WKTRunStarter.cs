using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine.SceneManagement;

namespace WhiteKnuckleTogether {
    internal static class WKTRunStarter {
        private static readonly List<string> s_settingIds = new();

        public static bool TryStart(WKTRunStart run, M_Gamemode gamemode, byte localPlayerId, WKTSession session) {
            var logger = WKT.Instance.Logger;
            if (SceneManager.GetActiveScene().name != WKTSceneConsts.MAIN_MENU) {
                logger.LogError("Cannot start a multiplayer run outside the main menu.");
                return false;
            }
            if (!session.TryBegin(run, localPlayerId)) {
                logger.LogError(session.IsRunActive ? "Cannot start a multiplayer run. One is already active." :
                    $"Cannot start a multiplayer run. Player {localPlayerId} has no spawn slot.");
                return false;
            }
            var active = session.Run;
            try {
                WKTTrinkets.CaptureRunPicks(gamemode);
                WKTRunGamemodeSettings.Resolve(gamemode, active, s_settingIds);
                WKTProgressionGuard.EngageForRun(active.SharedProgression);
                WKTSharedProgressionOverride.SetRunGamemodeSettings(gamemode.gamemodeName, s_settingIds);
                if (StatManager.saveData != null)
                    WKTSharedProgressionOverride.FilterSaveData(StatManager.saveData);
                CL_SaveManager.loadSessionSaveOnLoad = false;
                WorldLoader.SetPresetSeed(active.Seed.ToString(CultureInfo.InvariantCulture));
                CL_GameManager.gamemode = gamemode;
                logger.LogInfo($"Starting multiplayer run: seed {active.Seed}, gamemode {active.Gamemode}, " +
                    $"settings [{string.Join(", ", s_settingIds)}], slot {session.LocalSlot} of {active.SlotCount}.");
                SceneManager.LoadScene(gamemode.gamemodeScene);
            }
            catch (Exception e) {
                logger.LogError($"Failed to start multiplayer run: {e}");
                Abort(session);
                return false;
            }
            if (UI_GamemodeScreen.instance != null && UI_GamemodeScreen.instance.loadingText != null)
                UI_GamemodeScreen.instance.loadingText.SetActive(true);
            return true;
        }

        private static void Abort(WKTSession session) {
            session.End();
            try {
                WorldLoader.SetPresetSeed("0");
            }
            finally {
                WKTProgressionGuard.RollbackAndRelease();
            }
        }
    }
}
