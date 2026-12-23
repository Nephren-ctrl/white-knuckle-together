using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.RunSync), HarmonyPatch(typeof(CL_GameManager), nameof(CL_GameManager.GetRunSeed))]
    internal sealed class GetRunSeed_Patch {
        [UsedImplicitly]
        private static bool Prefix(ref int __result) {
            var network = WKT.InstanceOrNull?.Network;
            if (network == null || !network.IsMultiplayerRun) return true;
            __result = network.Session.Run.Seed;
            return false;
        }
    }
}
