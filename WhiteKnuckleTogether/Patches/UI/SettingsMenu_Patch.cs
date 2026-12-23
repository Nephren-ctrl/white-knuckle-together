using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(UI_SettingsMenu), "Start")]
    internal sealed class SettingsMenuStart_Patch {
        [UsedImplicitly]
        private static void Postfix(UI_SettingsMenu __instance) => WKTSettingsInjector.Inject(__instance.transform);
    }

    [HarmonyPatch(typeof(UI_CloseButtonOnBack), "Update")]
    internal sealed class CloseButtonOnBackUpdate_Patch {
        [UsedImplicitly]
        private static bool Prefix() => !WKTKeyRebindRow.OwnsEscape && !WKTChat.OwnsKeyboard;
    }
}
