using System.Collections.Generic;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTRunEvents {
        public const string FOUND_DATA = "wktfound:1";
        private static readonly List<Renderer> s_renderers = new();
        private static readonly WKTPerkChoice s_perkChoice = new();

        public static bool IsGrantingStartItems { get; set; }

        public static void OnPickup(Item item) {
            if (!MarkFound(item) || IsGrantingStartItems || WKTMultiplayerHud.Instance == null || !WKTRunController.HasLocalSpawned) return;
            var color = OutlineColor(item);
            if (IsCommon(color)) return;
            var name = string.IsNullOrEmpty(item.itemName) ? item.prefabName : item.itemName;
            if (!string.IsNullOrEmpty(name))
                WKTChat.AnnounceFind(name, color);
        }

        public static void MarkStartingItems() {
            var inventory = Inventory.instance;
            if (inventory == null) return;
            foreach (var item in inventory.GetItems()) {
                if (item != null)
                    MarkFound(item);
            }
        }

        public static bool MarkFound(Item item) {
            item.data ??= new List<string>();
            if (item.data.Contains(FOUND_DATA)) return false;
            item.data.Add(FOUND_DATA);
            return true;
        }

        public static bool IsCommon(Color color) => color.r > 0.85f && color.g > 0.85f && color.b > 0.85f;

        public static string Article(string name) => name.Length > 0 && "AEIOUaeiou".IndexOf(name[0]) >= 0 ? "an" : "a";

        public static void OnPerkBought(Perk? perk) => s_perkChoice.Record(perk != null ? perk.id : null, Time.unscaledTime);

        public static void OnPerk(Perk perk) {
            if (WKTMultiplayerHud.Instance == null || !s_perkChoice.TryTake(perk.id, Time.unscaledTime)) return;
            var title = perk.GetTitle(true);
            if (string.IsNullOrEmpty(title))
                title = WKTChatText.Escape(perk.title ?? perk.id ?? "unknown");
            WKTChat.PostEvent($"{WKTChat.LocalName()} chose the {title} perk!");
        }

        private static Color OutlineColor(Item item) {
            var dropObject = item.GetDropObject(false);
            if (dropObject == null) return Color.white;
            dropObject.GetComponentsInChildren(true, s_renderers);
            try {
                foreach (var renderer in s_renderers) {
                    if (WKTItemOutline.TryGetColor(renderer, out var color))
                        return color;
                }
            }
            finally {
                s_renderers.Clear();
            }
            WKT.Instance.Logger.LogInfo($"Item {item.prefabName} has no outline renderer; told as common.");
            return Color.white;
        }
    }
}
