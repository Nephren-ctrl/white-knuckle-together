using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.ProgressionGate), HarmonyPatch(typeof(CL_GameManager), nameof(CL_GameManager.AreAchievementsAllowed))]
    internal sealed class GameManagerAreAchievementsAllowed_Patch {
        [UsedImplicitly]
        private static void Postfix(ref bool __result) {
            if (WKTProgressionLock.IsLocked)
                __result = false;
        }
    }
}
