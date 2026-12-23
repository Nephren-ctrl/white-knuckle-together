using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.ProgressionOverride), HarmonyPatch(typeof(ProgressionUnlock), nameof(ProgressionUnlock.CheckUnlock))]
    internal sealed class ProgressionUnlockCheckUnlock_Patch {
        [UsedImplicitly]
        private static bool Prefix(ProgressionUnlock __instance, ref bool __result) {
            if (!WKTSharedProgressionOverride.IsActive) return true;
            var state = WKTSharedProgressionOverride.IsUnlockShared(__instance.id);
            __instance.state = state;
            if (CL_GameManager.gMan != null)
                CL_GameManager.SetGameFlag("unlock_" + __instance.name, state);
            __result = state;
            return false;
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionOverride), HarmonyPatch(typeof(CL_ProgressionManager), nameof(CL_ProgressionManager.HasProgressionUnlock))]
    internal sealed class ProgressionManagerHasProgressionUnlock_Patch {
        [UsedImplicitly]
        private static void Postfix(string unlockName, ref bool __result) =>
            __result = WKTSharedProgressionOverride.FilterUnlock(unlockName, __result);
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionOverride), HarmonyPatch(typeof(CL_AchievementManager), nameof(CL_AchievementManager.GetAchievementValue))]
    internal sealed class AchievementManagerGetAchievementValue_Patch {
        [UsedImplicitly]
        private static void Postfix(string name, ref bool __result) =>
            __result = WKTSharedProgressionOverride.FilterAchievement(name, __result);
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionOverride), HarmonyPatch(typeof(StatManager), nameof(StatManager.LoadStats))]
    internal sealed class StatManagerLoadStats_Patch {
        [UsedImplicitly]
        private static void Postfix(StatManager __instance) {
            if (!WKTSharedProgressionOverride.IsActive) return;
            if (__instance.gameObject.scene.name == WKTSceneConsts.MAIN_MENU) {
                WKTSharedProgressionOverride.Deactivate();
                return;
            }
            if (StatManager.saveData != null)
                WKTSharedProgressionOverride.FilterSaveData(StatManager.saveData);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionOverride), HarmonyPatch(typeof(SettingsManager), nameof(SettingsManager.SetSetting))]
    internal sealed class SettingsManagerSetSetting_Patch {
        [UsedImplicitly]
        private static void Postfix() {
            if (WKTSharedProgressionOverride.IsActive && SettingsManager.settings != null)
                SettingsManager.settings.unlockAll = false;
        }
    }
}
