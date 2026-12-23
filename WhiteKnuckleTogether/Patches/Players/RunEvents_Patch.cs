using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(ENT_Player), nameof(ENT_Player.AddPerk))]
    internal sealed class PerkEvent_Patch {
        [UsedImplicitly]
        private static void Postfix(ENT_Player __instance, Perk __0, bool __2) {
            if (__2 && __0 != null && __instance == ENT_Player.playerObject)
                WKTRunEvents.OnPerk(__0);
        }
    }

    [HarmonyPatch(typeof(App_PerkPage), nameof(App_PerkPage.PurchaseSelected))]
    internal sealed class PerkPurchase_Patch {
        private static readonly AccessTools.FieldRef<App_PerkPage, App_PerkPage_Card?> s_selectedCard =
            AccessTools.FieldRefAccess<App_PerkPage, App_PerkPage_Card?>("selectedCard");
        private static readonly AccessTools.FieldRef<App_PerkPage, OS_Manager?> s_os = AccessTools.FieldRefAccess<App_PerkPage, OS_Manager?>("os");
        private static readonly AccessTools.FieldRef<App_PerkPage, bool> s_fulfilled = AccessTools.FieldRefAccess<App_PerkPage, bool>("fullfilled");

        [UsedImplicitly]
        private static void Prefix(App_PerkPage __instance) {
            var card = s_selectedCard(__instance);
            if (card != null)
                WKTRunEvents.OnPerkBought(card.perk);
        }

        [UsedImplicitly]
        private static void Postfix(App_PerkPage __instance) {
            if (s_fulfilled(__instance) && s_os(__instance)?.worldInterface is { } computer && WKTDoorSync.Instance is { } sync)
                sync.Buttons.OnLocalPerkPicked(computer.computerID);
        }
    }
}
