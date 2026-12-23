using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.RunSync), HarmonyPatch(typeof(Item), nameof(Item.Initialize))]
    internal sealed class ItemInitializeCosmetic_Patch {
        [UsedImplicitly]
        private static void Prefix(Item __instance, out bool __state) {
            __state = false;
            if (!WKTContentSeeding.IsActive || !__instance.allowCosmetics) return;
            var cosmetic = CL_CosmeticManager.GetActiveItemCosmetic(__instance.prefabName);
            if (cosmetic == null || cosmetic.swapItem == null) return;
            __instance.allowCosmetics = false;
            __state = true;
        }

        [UsedImplicitly]
        private static void Finalizer(Item __instance, bool __state) {
            if (__state)
                __instance.allowCosmetics = true;
        }
    }
}
