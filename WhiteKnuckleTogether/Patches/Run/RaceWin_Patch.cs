using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(CL_GameManager), nameof(CL_GameManager.Win))]
    internal sealed class GameManagerWin_Patch {
        [UsedImplicitly]
        private static bool Prefix() => !WKTRace.TryHandleFinish();
    }
}
