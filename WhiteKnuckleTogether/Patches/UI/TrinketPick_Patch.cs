using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(UI_TrinketPicker), nameof(UI_TrinketPicker.SelectTrinket))]
    internal sealed class TrinketPickerSelectTrinket_Patch {
        [UsedImplicitly]
        private static void Postfix() {
            var network = WKT.InstanceOrNull?.Network;
            if (network == null || network.Mode == NetworkMode.None || network.IsMultiplayerRun || !network.IsLocalReady) return;
            network.SetLocalReady(false);
        }
    }
}
