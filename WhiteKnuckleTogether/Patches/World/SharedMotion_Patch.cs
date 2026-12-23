using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(UT_PathMover), "Awake")]
    internal sealed class PathMoverPhase_Patch {
        [UsedImplicitly]
        private static void Postfix(UT_PathMover __instance) => WKTSharedMotion.AfterMoverAwake(__instance);
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(UT_PathMover), "ArriveAtNode")]
    internal sealed class SecurityFieldEnd_Patch {
        [UsedImplicitly]
        private static void Prefix(UT_PathMover __instance, out bool __state) => __state = WKTSharedMotion.IsFieldReachingEnd(__instance);

        [UsedImplicitly]
        private static void Postfix(UT_PathMover __instance, bool __state) {
            if (__state)
                WKTSharedMotion.OnFieldReachedEnd(__instance);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(UT_Spin), "Update")]
    internal sealed class SpinPhase_Patch {
        [UsedImplicitly]
        private static bool Prefix(UT_Spin __instance) => !WKTSharedMotion.TrySpin(__instance);
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(UT_Spin), nameof(UT_Spin.SetSpinning))]
    internal sealed class SpinToggle_Patch {
        [UsedImplicitly]
        private static void Prefix(UT_Spin __instance, bool b) {
            if (__instance.spinning != b)
                WKTSharedMotion.OnSpinToggled(__instance);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(UT_Spin), nameof(UT_Spin.Reverse))]
    internal sealed class SpinReverse_Patch {
        [UsedImplicitly]
        private static void Prefix(UT_Spin __instance) => WKTSharedMotion.OnSpinToggled(__instance);
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(UT_Spin), nameof(UT_Spin.SetMultiplier))]
    internal sealed class SpinMultiplier_Patch {
        [UsedImplicitly]
        private static void Prefix(UT_Spin __instance) => WKTSharedMotion.OnSpinToggled(__instance);
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(UT_Spline_ArrayMover), "FixedUpdate")]
    internal sealed class SplineMoverPhase_Patch {
        [UsedImplicitly]
        private static bool Prefix(UT_Spline_ArrayMover __instance) => !WKTSharedMotion.TryMoveSpline(__instance);
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(UT_Gear), "Update")]
    internal sealed class GearPhase_Patch {
        [UsedImplicitly]
        private static bool Prefix(UT_Gear __instance) => !WKTSharedMotion.TryTurnGear(__instance);
    }
}
