using System;
using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(Inventory), nameof(Inventory.AddItemToHand), typeof(Item), typeof(ENT_Player.Hand))]
    internal sealed class InventoryAddItemToHand_Patch {
        [UsedImplicitly]
        private static void Prefix(Item? i) {
            if (i == null) return;
            WKTWorldSync.Instance?.OnLocalPickup(i);
            if (!WKTItemStealing.IsGiving)
                WKTRunEvents.OnPickup(i);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(DEN_Hopper_Thief), nameof(DEN_Hopper_Thief.Attach))]
    internal sealed class ThiefAttach_Patch {
        [UsedImplicitly]
        private static void Prefix(DEN_Hopper_Thief __instance, GameEntity gameEntity) {
            if (gameEntity != ENT_Player.GetPlayer() || !__instance.TryGetComponent<Item_Object>(out var item) || item.itemData == null) return;
            WKTWorldSync.Instance?.OnLocalPickup(item.itemData);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(Inventory), nameof(Inventory.DropItemFromHand))]
    internal sealed class InventoryStow_Patch {
        [UsedImplicitly]
        private static void Prefix(bool addtoInventory) => WKTWorldSync.IsStowing = WKTWorldSync.Instance != null && (addtoInventory || Inventory.IsShowingInventory());

        [UsedImplicitly]
        private static void Finalizer() => WKTWorldSync.IsStowing = false;
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(Inventory), nameof(Inventory.DropItemIntoWorld))]
    internal sealed class InventoryDropItemIntoWorld_Patch {

        [UsedImplicitly]
        private static void Postfix(Item? item) {
            if (item != null && WKTPlayerShots.Throwing == null)
                WKTWorldSync.Instance?.OnLocalDrop(item);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(ENV_VendingMachine), nameof(ENV_VendingMachine.Buy), typeof(int), typeof(bool), typeof(bool))]
    internal sealed class VendingMachineBuy_Patch {
        [UsedImplicitly]
        private static void Prefix(ENV_VendingMachine __instance, out int __state) {
            var parent = __instance.transform.parent;
            __state = WKTWorldSync.Instance != null && !WKTWorldSync.Instance.IsHost && parent != null ? parent.childCount : -1;
        }

        [UsedImplicitly]
        private static void Postfix(ENV_VendingMachine __instance, int __state) {
            var sync = WKTWorldSync.Instance;
            var parent = __instance.transform.parent;
            if (__state < 0 || sync == null || parent == null) return;
            for (var i = __state; i < parent.childCount; i++) {
                if (parent.GetChild(i).TryGetComponent<Item_Object>(out var itemObject))
                    sync.OnLocalSpawnedItem(itemObject);
            }
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(ENV_ItemRecoverer), nameof(ENV_ItemRecoverer.SpawnRecoveryItems))]
    internal sealed class ItemRecovererSpawn_Patch {
        [UsedImplicitly]
        private static void Prefix(out bool __state) => __state = WKTWorldSync.BeginLocalSpawn();

        [UsedImplicitly]
        private static Exception? Finalizer(Exception? __exception, bool __state) {
            WKTWorldSync.EndLocalSpawn(__state);
            return __exception;
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(ENV_ItemPrinter), nameof(ENV_ItemPrinter.CreateItem))]
    internal sealed class ItemPrinterCreate_Patch {
        [UsedImplicitly]
        private static void Prefix(ENV_ItemPrinter __instance, out int __state) {
            var spawn = __instance.itemSpawn;
            __state = WKTWorldSync.Instance != null && !WKTWorldSync.Instance.IsHost && spawn != null ? spawn.childCount : -1;
        }

        [UsedImplicitly]
        private static void Postfix(ENV_ItemPrinter __instance, int __state) {
            var sync = WKTWorldSync.Instance;
            var spawn = __instance.itemSpawn;
            if (__state < 0 || sync == null || spawn == null) return;
            for (var i = __state; i < spawn.childCount; i++) {
                if (spawn.GetChild(i).TryGetComponent<Item_Object>(out var itemObject))
                    sync.OnLocalSpawnedItem(itemObject);
            }
        }
    }


    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(App_ItemPrinter), nameof(App_ItemPrinter.OnPurchaseUpgrade))]
    internal sealed class ItemPrinterPrint_Patch {
        [UsedImplicitly]
        private static void Postfix(App_ItemPrinter __instance) {
            var printer = __instance.GetItemPrinter();
            if (printer != null)
                WKTWorldSync.Instance?.Hazards.OnPrinterPrint(printer);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(CL_Prop), nameof(CL_Prop.Interact))]
    internal sealed class PropInteract_Patch {
        [UsedImplicitly]
        private static void Prefix(CL_Prop __instance, Clickable.InteractionInfo? info) {
            var sync = WKTWorldSync.Instance;
            if (sync != null && info != null && info.player == ENT_Player.playerObject)
                sync.OnLocalGrab(__instance, info.hand != null ? info.hand.holdPosition : __instance.anchorPoint);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(CL_Prop), nameof(CL_Prop.Unstick))]
    internal sealed class PropUnstick_Patch {
        [UsedImplicitly]
        private static void Prefix(CL_Prop __instance, out bool __state) => __state = __instance.stuck;

        [UsedImplicitly]
        private static void Postfix(CL_Prop __instance, bool __state) {
            if (__state && !__instance.stuck && WKTWorldSync.Instance is { } sync && __instance.TryGetComponent<WKTNetIdentity>(out var identity))
                sync.Authority.OnLocalUnstick(identity);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(CL_Prop), nameof(CL_Prop.StopInteract))]
    internal sealed class PropStopInteract_Patch {
        private static readonly AccessTools.FieldRef<CL_Prop, System.Collections.Generic.List<ENT_Player.Hand>> s_handsHolding =
            AccessTools.FieldRefAccess<CL_Prop, System.Collections.Generic.List<ENT_Player.Hand>>("handsHolding");

        [UsedImplicitly]
        private static void Postfix(CL_Prop __instance, ENT_Player p) {
            var sync = WKTWorldSync.Instance;
            if (sync != null && p == ENT_Player.playerObject && s_handsHolding(__instance).Count == 0)
                sync.OnLocalRelease(__instance);
        }
    }

    [HarmonyPatch(typeof(CL_Prop), nameof(CL_Prop.FixedUpdate))]
    internal sealed class PuppetPropAudio_Patch {
        [UsedImplicitly]
        private static void Postfix(CL_Prop __instance) {
            if (WKTWorldSync.IsPuppet(__instance))
                WKTPuppetPropAudio.FixedUpdate(__instance);
        }
    }
}
