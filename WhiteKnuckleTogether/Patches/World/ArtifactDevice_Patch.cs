using System.Collections.Generic;
using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(ENV_ArtifactDevice), "Start")]
    internal sealed class OwnArtifactPicks_Patch {
        private static readonly AccessTools.FieldRef<ENV_ArtifactDevice, List<Item_Object>> s_spawned =
            AccessTools.FieldRefAccess<ENV_ArtifactDevice, List<Item_Object>>("spawnedArtifacts");

        public static byte? DealingFor { get; private set; }

        private static bool IsActive => WKT.InstanceOrNull?.Network is { IsMultiplayerRun: true } network && network.Session.IsSyncedWorld &&
                                        network.Session.InstancedArtifacts && network.LocalPlayer != null;

        [UsedImplicitly]
        private static void Prefix(out bool __state) {
            __state = IsActive;
            if (!__state) return;
            WKTWorldSync.LocalSpawnDepth++;
            DealingFor = WKT.Instance.Network.LocalPlayer!.Id;
        }

        [UsedImplicitly]
        private static void Postfix(ENV_ArtifactDevice __instance, bool __state) {
            if (!__state) return;
            foreach (var artifact in s_spawned(__instance)) {
                if (artifact != null && !artifact.TryGetComponent<WKTLocalObject>(out _))
                    artifact.gameObject.AddComponent<WKTLocalObject>();
            }
        }

        [UsedImplicitly]
        private static void Finalizer(bool __state) {
            if (!__state) return;
            WKTWorldSync.LocalSpawnDepth--;
            DealingFor = null;
        }
    }

    [HarmonyPatch(typeof(CL_GameManager), nameof(CL_GameManager.GetSeededRandom))]
    internal sealed class OwnArtifactPicksSeed_Patch {
        [UsedImplicitly]
        private static void Postfix(ref PcgRandom __result) {
            if (OwnArtifactPicks_Patch.DealingFor is { } player)
                __result.inc = WKTStableHash.Mix(__result.inc, player);
        }
    }
}
