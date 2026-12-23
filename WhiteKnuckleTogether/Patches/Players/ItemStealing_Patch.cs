using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(HandItem), nameof(HandItem.TryUse))]
    internal sealed class StolenItemUse_Patch {
        [UsedImplicitly]
        private static bool Prefix(HandItem __instance) => __instance.hand == null || !WKTItemStealing.IsLocked(__instance.hand.id);
    }
}
