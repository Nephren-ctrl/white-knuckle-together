using System.Collections.Generic;
using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.ProgressionOverride), HarmonyPatch(typeof(Trinket), nameof(Trinket.IsUnlocked))]
    internal sealed class TrinketIsUnlocked_Patch {
        [UsedImplicitly]
        private static bool Prefix(Trinket __instance, ref bool __result) {
            var network = WKT.InstanceOrNull?.Network;
            if (network == null || network.Mode == NetworkMode.None || network.IsMultiplayerRun) return true;
            __result = network.IsLobbyTrinketAvailable(__instance);
            return false;
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionOverride), HarmonyPatch(typeof(M_Gamemode), nameof(M_Gamemode.StartFreshGamemode))]
    internal sealed class StartFreshGamemodeTrinkets_Patch {
        public static List<string>? RunTrinkets { get; private set; }

        [UsedImplicitly]
        private static void Prefix(M_Gamemode __instance) {
            var network = WKT.InstanceOrNull?.Network;
            if (network == null || !network.IsMultiplayerRun) return;
            WKTRunEvents.IsGrantingStartItems = true;
            RunTrinkets = WKTTrinkets.GetRunTrinkets(__instance);
            WKT.Instance.Logger.LogInfo($"Starting with trinkets [{string.Join(", ", RunTrinkets)}].");
        }

        [UsedImplicitly]
        private static void Finalizer() {
            if (!WKTRunEvents.IsGrantingStartItems) return;
            WKTRunEvents.IsGrantingStartItems = false;
            WKTRunEvents.MarkStartingItems();
            RunTrinkets = null;
            WKTTrinkets.ClearRunPicks();
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.ProgressionOverride), HarmonyPatch(typeof(StatManager.SaveData), nameof(StatManager.SaveData.GetGamemodeTrinkets))]
    internal sealed class GetGamemodeTrinkets_Patch {
        [UsedImplicitly]
        private static bool Prefix(ref List<string> __result) {
            var run = StartFreshGamemodeTrinkets_Patch.RunTrinkets;
            if (run == null) return true;
            __result = new List<string>(run);
            return false;
        }
    }
}
