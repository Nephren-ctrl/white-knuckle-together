using System.Collections.Generic;
using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    /// <summary>
    /// Artifact altars (<c>ENV_ArtifactDevice</c>) with "own artifact picks" on in a synced co-op run: every machine deals its
    /// own pair, from the altar's seeded random with the player's id mixed in (see <see cref="OwnArtifactPicksSeed_Patch"/>),
    /// and keeps them to itself (<see cref="WKTLocalObject"/>), so each player picks their own artifact. Off, the host's pair
    /// is everyone's (see the host's pickup handling). They are marked as they are made: their props register on being
    /// enabled, inside the altar's Start, and registered alike on every machine, one player's pickup took everyone's.
    /// </summary>
    [HarmonyPatch(typeof(ENV_ArtifactDevice), "Start")]
    internal sealed class OwnArtifactPicks_Patch {
        private static readonly AccessTools.FieldRef<ENV_ArtifactDevice, List<Item_Object>> s_spawned =
            AccessTools.FieldRefAccess<ENV_ArtifactDevice, List<Item_Object>>("spawnedArtifacts");

        /// <summary>The local player's id while an altar deals its own pair here, else null.</summary>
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

        /// <summary>Even if Start throws, later spawns are shared again.</summary>
        [UsedImplicitly]
        private static void Finalizer(bool __state) {
            if (!__state) return;
            WKTWorldSync.LocalSpawnDepth--;
            DealingFor = null;
        }
    }

    /// <summary>An altar dealing its own pair here rolls from its seeded random with the local player's id mixed in.</summary>
    [HarmonyPatch(typeof(CL_GameManager), nameof(CL_GameManager.GetSeededRandom))]
    internal sealed class OwnArtifactPicksSeed_Patch {
        [UsedImplicitly]
        private static void Postfix(ref PcgRandom __result) {
            if (OwnArtifactPicks_Patch.DealingFor is { } player)
                __result.inc = WKTStableHash.Mix(__result.inc, player);
        }
    }
}
