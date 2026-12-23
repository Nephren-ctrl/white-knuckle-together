using System.Collections.Generic;
using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(App_PerkPage), "GenerateCards")]
    internal sealed class PerPlayerPerks_Patch {
        private static readonly AccessTools.FieldRef<App_PerkPage, PcgRandom> s_rng = AccessTools.FieldRefAccess<App_PerkPage, PcgRandom>("rng");
        private static readonly HashSet<int> s_seeded = new();

        [UsedImplicitly]
        private static void Prefix(App_PerkPage __instance) {
            var network = WKT.InstanceOrNull?.Network;
            if (network is not { IsMultiplayerRun: true } || network.LocalPlayer is not { } local || !s_seeded.Add(__instance.GetInstanceID())) return;
            ref var rng = ref s_rng(__instance);
            rng = new PcgRandom { inc = (uint)WKTPerkSeeds.ForPlayer(rng.Next(), local.Id) };
        }
    }

    [HarmonyPatch(typeof(App_PerkPage), nameof(App_PerkPage.PurchaseSelected))]
    internal sealed class SharedRoachPurchase_Patch {
        private static readonly AccessTools.FieldRef<App_PerkPage, App_PerkPage_Card?> s_selected = AccessTools.FieldRefAccess<App_PerkPage, App_PerkPage_Card?>("selectedCard");

        [UsedImplicitly]
        private static bool Prefix(App_PerkPage __instance) {
            var roaches = WKTSharedRoaches.Instance;
            if (roaches == null) return true;
            var card = s_selected(__instance);
            if (card == null || card.perk == null || !card.CanAfford()) return true;
            return roaches.BeforePurchase(card.perk.cost, static (page, _) => ((App_PerkPage)page).PurchaseSelected(), __instance);
        }
    }

    [HarmonyPatch(typeof(App_PerkPage), nameof(App_PerkPage.PurchaseRefresh))]
    internal sealed class SharedRoachRefresh_Patch {
        private static readonly AccessTools.FieldRef<App_PerkPage, bool> s_fulfilled = AccessTools.FieldRefAccess<App_PerkPage, bool>("fullfilled");
        private static readonly AccessTools.FieldRef<App_PerkPage, int> s_rerollsUsed = AccessTools.FieldRefAccess<App_PerkPage, int>("rerollsUsed");

        [UsedImplicitly]
        private static bool Prefix(App_PerkPage __instance) {
            var roaches = WKTSharedRoaches.Instance;
            if (roaches == null || s_fulfilled(__instance)) return true;
            var price = __instance.refreshCost * (s_rerollsUsed(__instance) + 1);
            if (CL_GameManager.GetRoaches() < price) return true;
            return roaches.BeforePurchase(price, static (page, _) => ((App_PerkPage)page).PurchaseRefresh(), __instance);
        }
    }

    [HarmonyPatch(typeof(App_ItemPrinter_Card), nameof(App_ItemPrinter_Card.PurchaseUpgrade))]
    internal sealed class SharedRoachPrint_Patch {
        private static readonly AccessTools.FieldRef<App_ItemPrinter_Card, bool> s_locked = AccessTools.FieldRefAccess<App_ItemPrinter_Card, bool>("locked");
        private static readonly AccessTools.FieldRef<App_ItemPrinter_Card, App_ItemPrinter> s_app = AccessTools.FieldRefAccess<App_ItemPrinter_Card, App_ItemPrinter>("slotHolder");

        [UsedImplicitly]
        private static bool Prefix(App_ItemPrinter_Card __instance) {
            var recipe = __instance.GetRecipe();
            if (recipe == null || recipe.unavailable || s_locked(__instance)) return true;
            if (CL_GameManager.GetRoaches() < recipe.GetCost()) return true;
            var app = s_app(__instance);
            var printer = app != null ? app.GetItemPrinter() : null;
            if (printer != null && WKTWorldSync.Instance?.Hazards.BeforePrint(__instance, printer) == false) return false;
            var roaches = WKTSharedRoaches.Instance;
            return roaches == null ||
                   roaches.BeforePurchase(recipe.GetCost(), static (card, _) => ((App_ItemPrinter_Card)card).PurchaseUpgrade(), __instance);
        }
    }

    [HarmonyPatch(typeof(ENV_VendingMachine), nameof(ENV_VendingMachine.Buy), typeof(int), typeof(bool), typeof(bool))]
    internal sealed class SharedRoachVending_Patch {
        private static readonly AccessTools.FieldRef<ENV_VendingMachine, bool> s_dead = AccessTools.FieldRefAccess<ENV_VendingMachine, bool>("dead");
        private static readonly AccessTools.FieldRef<ENV_VendingMachine, bool> s_blocked = AccessTools.FieldRefAccess<ENV_VendingMachine, bool>("isBlocked");

        [UsedImplicitly]
        private static bool Prefix(ENV_VendingMachine __instance, int i, bool force, bool free) {
            var roaches = WKTSharedRoaches.Instance;
            if (roaches == null || force || free || s_dead(__instance) || s_blocked(__instance)) return true;
            var button = __instance.buttons[i];
            if (!button.available || button.purchase.price > CL_GameManager.GetRoaches()) return true;
            return roaches.BeforePurchase(button.purchase.price, static (machine, index) => ((ENV_VendingMachine)machine).Buy(index), __instance, i);
        }
    }

    [HarmonyPatch(typeof(ENV_ItemRecoverer), nameof(ENV_ItemRecoverer.BuyRecovery))]
    internal sealed class SharedRoachRecovery_Patch {
        [UsedImplicitly]
        private static bool Prefix(ENV_ItemRecoverer __instance) {
            var roaches = WKTSharedRoaches.Instance;
            return roaches == null || roaches.BeforePurchase(__instance.recoveryCost, static (machine, _) => ((ENV_ItemRecoverer)machine).BuyRecovery(), __instance);
        }
    }

    [HarmonyPatch(typeof(CL_GameManager), nameof(CL_GameManager.AddRoaches))]
    internal sealed class SharedRoachChange_Patch {
        [UsedImplicitly]
        private static void Postfix(int i, bool global) {
            if (!global)
                WKTSharedRoaches.Instance?.OnLocalChange(i);
        }
    }

    internal static class WKTPerkSeeds {
        public static int ForPlayer(int shared, byte playerId) => unchecked(shared ^ (playerId + 1) * 0x2C1B3C6D);
    }
}
