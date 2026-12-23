using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.RunSync), HarmonyPatch(typeof(UI_GamemodeScreen), nameof(UI_GamemodeScreen.LoadGamemode))]
    internal sealed class GamemodeScreenLoadGamemode_Patch {
        [UsedImplicitly]
        private static bool Prefix(UI_GamemodeScreen __instance) {
            var wkt = WKT.InstanceOrNull;
            if (wkt == null || wkt.Network.Mode == NetworkMode.None) return true;
            return wkt.Network.HandlePlayRequest(__instance.GetGamemode());
        }
    }
}
