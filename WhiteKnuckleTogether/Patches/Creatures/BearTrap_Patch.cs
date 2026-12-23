using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(ENV_BearTrap), nameof(ENV_BearTrap.TryGrabEntity))]
    internal sealed class BearTrapGrab_Patch {
        [UsedImplicitly]
        private static bool Prefix(ENV_BearTrap __instance, Transform t) => WKTBearTraps.TryCatch(__instance, t);
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(ENV_BearTrap), "LateUpdate")]
    internal sealed class BearTrapRelease_Patch {
        [UsedImplicitly]
        private static void Postfix(ENV_BearTrap __instance) => WKTBearTraps.OnLateUpdate(__instance);
    }
}
