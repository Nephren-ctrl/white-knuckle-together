using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(SSM_PerkChecker), nameof(SSM_PerkChecker.Check))]
    internal sealed class PerkChecker_Patch {
        [UsedImplicitly]
        private static bool Prefix(SSM_PerkChecker __instance, ref float __result) {
            if (WKTWorldSync.Instance == null || !WKTPlayerPerks.HasAny(__instance.perk != null ? __instance.perk.id : __instance.perkID)) return true;
            __result = __instance.trueValue;
            return false;
        }
    }

    [HarmonyPatch]
    internal sealed class ClientWorldPerkBlock_Patch {
        [UsedImplicitly]
        private static IEnumerable<MethodBase> TargetMethods() {
            yield return AccessTools.Method(typeof(PerkModule_ObjectSpawner), nameof(PerkModule_ObjectSpawner.Update));
            yield return AccessTools.Method(typeof(PerkModule_Hunted), nameof(PerkModule_Hunted.Update));
        }

        [UsedImplicitly]
        private static bool Prefix() => !ClientSpawnerBlock_Patch.IsSyncedClient();
    }
}
