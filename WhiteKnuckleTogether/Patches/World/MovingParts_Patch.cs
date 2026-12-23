using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(UT_Door), nameof(UT_Door.AddOpenAmount))]
    internal sealed class CrankDoorAdd_Patch {
        [UsedImplicitly]
        private static void Postfix(UT_Door __instance) {
            if (!WKTMovingParts.IsApplying)
                WKTDoorSync.Instance?.OnLocalDoorMoved(__instance);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(UT_Door), nameof(UT_Door.SetOpenAmount))]
    internal sealed class CrankDoorSet_Patch {
        [UsedImplicitly]
        private static void Postfix(UT_Door __instance) {
            if (!WKTMovingParts.IsApplying)
                WKTDoorSync.Instance?.OnLocalDoorMoved(__instance);
        }
    }
}
