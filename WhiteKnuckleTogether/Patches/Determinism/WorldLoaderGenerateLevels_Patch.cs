using System.Collections;
using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.RunSync), HarmonyPatch(typeof(WorldLoader), "GenerateLevels")]
    internal sealed class WorldLoaderGenerateLevels_Patch {
        [UsedImplicitly]
        private static void Postfix(ref IEnumerator __result, WorldLoader __instance, WorldLoader.BranchInfo branch) {
            var network = WKT.InstanceOrNull?.Network;
            if (network == null || !network.IsMultiplayerRun) return;
            WKTContentSeeding.EnsureBegun(network.Session.Run.Seed);
            IEnumerator generation = new WKTIsolatedRandomEnumerator<Random.State>(__result, UnityRandomStateAccess.Instance);
            if (WKTContentSeeding.TryGetGenerationSeed(branch.id, out var seed)) {
                var loader = __instance;
                generation = new WKTScopedValueEnumerator<int>(generation, () => loader.seed, value => loader.seed = value, seed);
            }
            __result = new WKTObservedEnumerator(generation, () => WKTContentSeeding.KeyNewLevels(branch));
        }
    }
}
