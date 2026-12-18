using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    /// <summary>The Core's gantry fight steers the gantry only where it is simulated, and tells everyone each stage it reaches (see <see cref="WKTGantryFights"/>).</summary>
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(Sequence_GantryFight), "Update")]
    internal sealed class GantryFight_Patch {
        [UsedImplicitly]
        private static bool Prefix(Sequence_GantryFight __instance, out bool __state) => WKTGantryFights.BeforeUpdate(__instance, out __state);

        [UsedImplicitly]
        private static void Postfix(Sequence_GantryFight __instance, bool __state) => WKTGantryFights.AfterUpdate(__instance, __state);
    }

    /// <summary>
    /// A gantry is knocked out only where it is simulated. Pulling a battery runs on every machine and knocks out each copy, so
    /// a puppet played the knockout's sounds and events on top of the simulator's, which reach it anyway.
    /// </summary>
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(DEN_GantryTurret), nameof(DEN_GantryTurret.Knockout))]
    internal sealed class GantryKnockout_Patch {
        [UsedImplicitly]
        private static bool Prefix(DEN_GantryTurret __instance) => WKTWorldSync.Instance == null || !WKTWorldSync.IsPuppet(__instance);
    }

    /// <summary>A gantry's drones are launched by the host for everyone (see <see cref="WKTGantryFights.BeforeDroneCheck"/>).</summary>
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(DEN_GantryTurret), nameof(DEN_GantryTurret.DroneCheck))]
    internal sealed class GantryDrones_Patch {
        [UsedImplicitly]
        private static bool Prefix(DEN_GantryTurret __instance) => WKTGantryFights.BeforeDroneCheck(__instance);
    }

    /// <summary>A gantry's shock reaches every player near it (see <see cref="WKTGantryFights.AfterShock"/>).</summary>
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(DEN_GantryTurret), nameof(DEN_GantryTurret.ShockPlayer))]
    internal sealed class GantryShock_Patch {
        [UsedImplicitly]
        private static void Postfix(DEN_GantryTurret __instance) => WKTGantryFights.AfterShock(__instance);
    }
}
