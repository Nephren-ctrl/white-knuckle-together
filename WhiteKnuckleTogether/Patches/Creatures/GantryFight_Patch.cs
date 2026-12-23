using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(Sequence_GantryFight), "Update")]
    internal sealed class GantryFight_Patch {
        [UsedImplicitly]
        private static bool Prefix(Sequence_GantryFight __instance, out bool __state) => WKTGantryFights.BeforeUpdate(__instance, out __state);

        [UsedImplicitly]
        private static void Postfix(Sequence_GantryFight __instance, bool __state) => WKTGantryFights.AfterUpdate(__instance, __state);
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(DEN_GantryTurret), nameof(DEN_GantryTurret.Knockout))]
    internal sealed class GantryKnockout_Patch {
        [UsedImplicitly]
        private static bool Prefix(DEN_GantryTurret __instance) => WKTWorldSync.Instance == null || !WKTWorldSync.IsPuppet(__instance);
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(DEN_GantryTurret), nameof(DEN_GantryTurret.DroneCheck))]
    internal sealed class GantryDrones_Patch {
        [UsedImplicitly]
        private static bool Prefix(DEN_GantryTurret __instance) => WKTGantryFights.BeforeDroneCheck(__instance);
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(DEN_GantryTurret), nameof(DEN_GantryTurret.ShockPlayer))]
    internal sealed class GantryShock_Patch {
        [UsedImplicitly]
        private static void Postfix(DEN_GantryTurret __instance) => WKTGantryFights.AfterShock(__instance);
    }
}
