using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(ENT_Player), nameof(ENT_Player.FixedUpdate))]
    internal sealed class PlayerCollision_Patch {
        [UsedImplicitly]
        private static void Prefix(ENT_Player __instance) {
            if (__instance == ENT_Player.playerObject)
                WKTPlayerCollision.Step(__instance);
        }
    }
}
