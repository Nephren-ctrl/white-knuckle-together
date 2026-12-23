using System;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink), HarmonyPatch(typeof(StatManager), nameof(StatManager.SaveStats))]
    internal sealed class StatManagerSaveStats_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKTProgressionLock.ShouldRunOriginal("StatManager.SaveStats");
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink), HarmonyPatch(typeof(StatManager), nameof(StatManager.EraseStats), new Type[0])]
    internal sealed class StatManagerEraseStats_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKTProgressionLock.ShouldRunOriginal("StatManager.EraseStats()");
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink), HarmonyPatch(typeof(StatManager), nameof(StatManager.EraseStats), new[] { typeof(string[]) })]
    internal sealed class StatManagerEraseStatsArgs_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKTProgressionLock.ShouldRunOriginal("StatManager.EraseStats(string[])");
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink), HarmonyPatch(typeof(StatManager), nameof(StatManager.EraseFacilityData))]
    internal sealed class StatManagerEraseFacilityData_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKTProgressionLock.ShouldRunOriginal("StatManager.EraseFacilityData");
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink), HarmonyPatch(typeof(CL_AchievementManager), nameof(CL_AchievementManager.SaveAchievements))]
    internal sealed class AchievementManagerSaveAchievements_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKTProgressionLock.ShouldRunOriginal("CL_AchievementManager.SaveAchievements");
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink), HarmonyPatch(typeof(CL_AchievementManager), nameof(CL_AchievementManager.ResetAchievements))]
    internal sealed class AchievementManagerResetAchievements_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKTProgressionLock.ShouldRunOriginal("CL_AchievementManager.ResetAchievements");
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink), HarmonyPatch(typeof(CL_AchievementManager), nameof(CL_AchievementManager.ResetSteamAchievements))]
    internal sealed class AchievementManagerResetSteamAchievements_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKTProgressionLock.ShouldRunOriginal("CL_AchievementManager.ResetSteamAchievements");
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink), HarmonyPatch(typeof(CL_AchievementManager.GameAchievement), nameof(CL_AchievementManager.GameAchievement.SetState))]
    internal sealed class GameAchievementSetState_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKTProgressionLock.ShouldRunOriginal("CL_AchievementManager.GameAchievement.SetState");
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink), HarmonyPatch(typeof(SteamManager), nameof(SteamManager.GiveSteamAchievement))]
    internal sealed class SteamManagerGiveSteamAchievement_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKTProgressionLock.ShouldRunOriginal("SteamManager.GiveSteamAchievement");
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink), HarmonyPatch]
    internal sealed class SteamLeaderboardApiPlaceScore_Patch {
        [UsedImplicitly]
        private static MethodBase TargetMethod() =>
            AccessTools.Method(AccessTools.Inner(typeof(SteamManager), "SteamLeaderboardApi"), "PlaceScore");

        [UsedImplicitly]
        private static bool Prefix(ref Task<(bool scoreChanged, Task detailsUploadFinished)> __result) {
            if (WKTProgressionLock.ShouldRunOriginal("SteamManager.SteamLeaderboardApi.PlaceScore")) return true;
            __result = Task.FromResult((false, Task.CompletedTask));
            return false;
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink), HarmonyPatch(typeof(CL_Leaderboard.OfflineLeaderboard), "SubmitOfflineScore")]
    internal sealed class OfflineLeaderboardSubmitOfflineScore_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKTProgressionLock.ShouldRunOriginal("CL_Leaderboard.OfflineLeaderboard.SubmitOfflineScore");
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink), HarmonyPatch(typeof(CL_ProgressionManager), nameof(CL_ProgressionManager.AddExperience))]
    internal sealed class ProgressionManagerAddExperience_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKTProgressionLock.ShouldRunOriginal("CL_ProgressionManager.AddExperience");
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink), HarmonyPatch(typeof(CL_ProgressionManager), nameof(CL_ProgressionManager.UpdateUnlocks))]
    internal sealed class ProgressionManagerUpdateUnlocks_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKTProgressionLock.ShouldRunOriginal("CL_ProgressionManager.UpdateUnlocks");
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink), HarmonyPatch(typeof(CL_SaveManager), nameof(CL_SaveManager.SaveSessionToFile))]
    internal sealed class SaveManagerSaveSessionToFile_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKTProgressionLock.ShouldRunOriginal("CL_SaveManager.SaveSessionToFile");
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink), HarmonyPatch(typeof(CL_SaveManager), "DeleteSessionSave")]
    internal sealed class SaveManagerDeleteSessionSave_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKTProgressionLock.ShouldRunOriginal("CL_SaveManager.DeleteSessionSave");
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink), HarmonyPatch(typeof(CL_GameManager), nameof(CL_GameManager.WithdrawRoachesFromGlobalBank))]
    internal sealed class GameManagerWithdrawRoachesFromGlobalBank_Patch {
        [UsedImplicitly]
        private static bool Prefix(ref int __result) {
            if (WKTProgressionLock.ShouldRunOriginal("CL_GameManager.WithdrawRoachesFromGlobalBank")) return true;
            __result = 0;
            return false;
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink),
     HarmonyPatch(typeof(FacilityUpgrade), nameof(FacilityUpgrade.Purchase), typeof(StatManager.SaveData.Facility))]
    internal sealed class FacilityUpgradePurchase_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKTProgressionLock.ShouldRunOriginal("FacilityUpgrade.Purchase(Facility)");
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink), HarmonyPatch(typeof(FacilityUpgrade), nameof(FacilityUpgrade.Purchase), typeof(string))]
    internal sealed class FacilityUpgradePurchaseById_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKTProgressionLock.ShouldRunOriginal("FacilityUpgrade.Purchase(string)");
    }

    [HarmonyPatch(typeof(App_Facility_Card), nameof(App_Facility_Card.PurchaseUpgrade))]
    internal sealed class FacilityCardPurchase_Patch {
        [UsedImplicitly]
        private static bool Prefix() {
            if (!WKTProgressionLock.IsLocked) return true;
            WKTToast.Show("Facility upgrades can't be bought in multiplayer.");
            return false;
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionSink), HarmonyPatch(typeof(SpeedrunManager), nameof(SpeedrunManager.SaveLog))]
    internal sealed class SpeedrunManagerSaveLog_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKTProgressionLock.ShouldRunOriginal("SpeedrunManager.SaveLog");
    }
}
