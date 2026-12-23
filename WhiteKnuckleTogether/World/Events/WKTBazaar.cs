using UnityEngine.Events;

namespace WhiteKnuckleTogether {
    internal static class WKTBazaar {
        private const string c_chamber_prefix = "C_Roach_Bazaar";
        private const string c_unpurchased = "unpurchased";
        private const string c_enter = nameof(UT_ChamberLoader.EnterChamber);
        private const string c_leave = nameof(M_Chamber.LeaveChamber);
        private const string c_check = nameof(UT_EventChance.Check);
        private const int c_max_drops = 32;

        public static bool IsApplyingLeave { get; private set; }

        public static bool IsBazaar(M_Chamber? chamber) => chamber != null && chamber.name.StartsWith(c_chamber_prefix, System.StringComparison.Ordinal);

        public static bool IsHatch(CL_Button button) => IsHatchEvent(button.activeEvent, true);

        public static M_Chamber? GetCurrent() {
            var parent = WorldLoader.GetCurrentLevelParentRoot();
            return parent != null && parent.TryGetComponent<M_Chamber>(out var chamber) && IsBazaar(chamber) ? chamber : null;
        }

        public static void LeaveHere() {
            if (GetCurrent() is not { } chamber) return;
            DropUnpaidStock();
            IsApplyingLeave = true;
            try {
                chamber.LeaveChamber();
            }
            finally {
                IsApplyingLeave = false;
            }
            WKT.Instance.Logger.LogInfo("Left the Bazaar with the group.");
        }

        private static bool IsHatchEvent(UnityEventBase? unityEvent, bool followChance) {
            if (unityEvent == null) return false;
            var count = unityEvent.GetPersistentEventCount();
            for (var i = 0; i < count; i++) {
                var method = unityEvent.GetPersistentMethodName(i);
                switch (unityEvent.GetPersistentTarget(i)) {
                    case UT_ChamberLoader loader when method == c_enter && LoadsBazaar(loader):
                    case M_Chamber chamber when method == c_leave && IsBazaar(chamber):
                    case UT_EventChance chance when followChance && method == c_check &&
                                                    (IsHatchEvent(chance.successEvent, false) || IsHatchEvent(chance.failEvent, false)):
                        return true;
                }
            }
            return false;
        }

        private static bool LoadsBazaar(UT_ChamberLoader loader) {
            if (loader.chambers == null) return false;
            foreach (var chamber in loader.chambers) {
                if (IsBazaar(chamber)) return true;
            }
            return false;
        }

        private static void DropUnpaidStock() {
            var inventory = Inventory.instance;
            if (inventory == null || ENT_Player.playerObject is not { } player) return;
            var position = player.transform.position;
            for (var i = 0; i < c_max_drops && inventory.GetItemByTag(c_unpurchased) is { } item; i++) {
                var hand = HandOf(inventory, item);
                if (hand >= 0)
                    inventory.DropItemFromHand(position, hand, force: true);
                else {
                    inventory.bagItems.Remove(item);
                    inventory.DropItemIntoWorld(item, position, false);
                    inventory.CalculateEncumberance();
                }
            }
        }

        private static int HandOf(Inventory inventory, Item item) {
            for (var h = 0; h < inventory.itemHands.Length; h++) {
                if (inventory.itemHands[h].currentItem == item) return h;
            }
            return -1;
        }
    }
}
