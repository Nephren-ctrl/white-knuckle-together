using System;
using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.RunSync), HarmonyPatch(typeof(CL_GameManager), nameof(CL_GameManager.Die))]
    internal sealed class GameManagerDie_Patch {
        [UsedImplicitly]
        private static bool Prefix(CL_GameManager __instance, string type) {
            if (WKT.InstanceOrNull == null || !WKT.InstanceOrNull.Network.IsMultiplayerRun) return true;
            WKTPlayerDeaths.HandleLocalDeath(__instance, type ?? string.Empty);
            return false;
        }
    }

    [HarmonyPatch(typeof(UI_ScoreScreen), nameof(UI_ScoreScreen.ShowScreen))]
    internal sealed class ScoreScreenShowScreen_Patch {
        [UsedImplicitly]
        private static void Prefix(out bool? __state) {
            __state = null;
            var settings = SettingsManager.settings;
            if (settings == null || WKT.InstanceOrNull == null || !WKT.InstanceOrNull.Network.IsMultiplayerRun) return;
            __state = settings.g_skipDeathPopup;
            settings.g_skipDeathPopup = true;
        }

        [UsedImplicitly]
        private static Exception? Finalizer(Exception? __exception, bool? __state) {
            if (__state.HasValue && SettingsManager.settings != null)
                SettingsManager.settings.g_skipDeathPopup = __state.Value;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(CL_GameManager), nameof(CL_GameManager.RestartScene))]
    internal sealed class GameManagerRestartScene_Patch {
        [UsedImplicitly]
        private static bool Prefix() {
            if (WKT.InstanceOrNull == null || !WKT.InstanceOrNull.Network.IsMultiplayerRun) return true;
            WKT.InstanceOrNull.Logger.LogInfo("Blocked a local restart of a multiplayer run.");
            return false;
        }
    }

    [HarmonyPatch(typeof(OS_Computer_Interface), nameof(OS_Computer_Interface.ActivateComputer))]
    internal sealed class ComputerActivate_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKTPlayerDeaths.Sync is not { IsLocalDead: true };
    }
}
