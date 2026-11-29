using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    /// <summary>
    /// The game seeds per-event session randoms and objects outside any level from the live <see cref="WorldLoader.seed"/>,
    /// which each machine moves forward on its own when its player reaches the end of the generated levels. In a multiplayer
    /// run it is the run's seed instead, the same on every machine. Singleplayer keeps the live seed.
    /// </summary>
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
