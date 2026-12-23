using System;
using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.RunSync), HarmonyPatch(typeof(SSM_DateTimeRange), nameof(SSM_DateTimeRange.Check))]
    internal sealed class DateTimeRange_Patch {
        [UsedImplicitly]
        private static bool Prefix(SSM_DateTimeRange __instance, ref float __result) {
            var network = WKT.InstanceOrNull?.Network;
            if (network == null || !network.IsMultiplayerRun || (__instance.failIfSeededRun && CL_GameManager.IsSeededRun())) return true;
            __result = WKTSharedDate.Check(__instance.startTime, __instance.endTime, new DateTime(network.Session.Run.ClockTicks), __instance.trueValue,
                __instance.falseValue);
            return false;
        }
    }
}
