using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;

namespace WhiteKnuckleTogether {
    internal static class WKTItemModules {
        public const string PREFIX = "wktmod";
        public const char KIND_TEXT = 't';
        public const char KIND_SPRITE = 's';
        public const string SHOP = PREFIX + "shop:";
        public const string UNPURCHASED = "unpurchased";
        public const string REWIND = PREFIX + "rewind:";
        private const string c_locked_tag = "ItemLocked";
        private const string c_vended_tag = "Vended";
        private static readonly AccessTools.FieldRef<Item_Object_Rewind, float> s_overcharge = AccessTools.FieldRefAccess<Item_Object_Rewind, float>("overcharge");

        public static void Pack(Item? item) {
            if (item == null) return;
            if (item.data != null)
                RemovePacked(item.data);
            if (item.HasTag(UNPURCHASED)) {
                item.data ??= new List<string>();
                item.data.Add(SHOP + item.worth.ToString(CultureInfo.InvariantCulture));
            }
            if (item.GetDropObject(false) is Item_Object_Rewind rewind && s_overcharge(rewind) > 0f)
                (item.data ??= new List<string>()).Add(REWIND + s_overcharge(rewind).ToString(CultureInfo.InvariantCulture));
            if (item.dataModules == null) return;
            for (var i = 0; i < item.dataModules.Count; i++) {
                switch (item.dataModules[i]) {
                    case Item_Data_Text_Random text when !string.IsNullOrEmpty(text.selectedString) && text.strings != null:
                        var index = text.strings.IndexOf(text.selectedString);
                        if (index >= 0)
                            (item.data ??= new List<string>()).Add(Format(i, KIND_TEXT, index.ToString(CultureInfo.InvariantCulture)));
                        break;
                    case Item_Data_HandSprite sprite when sprite.handSprite != null:
                        (item.data ??= new List<string>()).Add(Format(i, KIND_SPRITE, sprite.handSprite.name));
                        break;
                }
            }
        }

        public static void Unpack(Item? item, Item_Object? worldObject = null) {
            if (item == null) return;
            var forSale = false;
            var target = worldObject != null ? worldObject : item.GetDropObject(false);
            if (item.data != null) {
                foreach (var entry in item.data) {
                    if (TryParseShop(entry, out var worth)) {
                        forSale = true;
                        item.worth = worth;
                        continue;
                    }
                    if (entry != null && entry.StartsWith(REWIND, StringComparison.Ordinal)) {
                        if (target is Item_Object_Rewind rewind &&
                            float.TryParse(entry.Substring(REWIND.Length), NumberStyles.Float, CultureInfo.InvariantCulture, out var overcharge) && overcharge >= 0f)
                            s_overcharge(rewind) = overcharge;
                        continue;
                    }
                    if (item.dataModules == null || !TryParse(entry, out var module, out var kind, out var value) || module >= item.dataModules.Count) continue;
                    switch (item.dataModules[module]) {
                        case Item_Data_Text_Random text when kind == KIND_TEXT && text.strings != null:
                            if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index < text.strings.Count)
                                text.selectedString = text.strings[index];
                            break;
                        case Item_Data_HandSprite sprite when kind == KIND_SPRITE:
                            var asset = CL_AssetManager.GetSpriteAsset(value);
                            if (asset != null)
                                sprite.handSprite = asset;
                            break;
                    }
                }
            }
            SetForSale(item, forSale, target);
        }

        public static void MarkPaid(Item item, Item_Object? worldObject) => SetForSale(item, false, worldObject);

        private static void SetForSale(Item item, bool forSale, Item_Object? worldObject) {
            if (forSale == item.HasTag(UNPURCHASED)) return;
            item.itemTags ??= new List<string>();
            var tagger = worldObject != null ? worldObject.GetComponent<ObjectTagger>() : null;
            if (forSale) {
                item.itemTags.Add(UNPURCHASED);
                if (tagger == null) return;
                tagger.AddTag(c_locked_tag);
                tagger.AddTag(c_vended_tag);
                return;
            }
            item.itemTags.Remove(UNPURCHASED);
            if (tagger != null)
                tagger.RemoveTag(c_locked_tag);
        }

        public static string Format(int module, char kind, string value) =>
            PREFIX + module.ToString(CultureInfo.InvariantCulture) + ":" + kind + value;

        public static bool TryParseShop(string? entry, out int worth) {
            worth = 0;
            return entry != null && entry.StartsWith(SHOP, StringComparison.Ordinal) &&
                int.TryParse(entry.Substring(SHOP.Length), NumberStyles.None, CultureInfo.InvariantCulture, out worth);
        }

        public static bool TryParse(string? entry, out int module, out char kind, out string value) {
            module = 0;
            kind = '\0';
            value = string.Empty;
            if (entry == null || !entry.StartsWith(PREFIX, StringComparison.Ordinal)) return false;
            var colon = entry.IndexOf(':', PREFIX.Length);
            if (colon < 0 || colon + 1 >= entry.Length ||
                !int.TryParse(entry.Substring(PREFIX.Length, colon - PREFIX.Length), NumberStyles.None, CultureInfo.InvariantCulture, out module)) return false;
            kind = entry[colon + 1];
            value = entry.Substring(colon + 2);
            return true;
        }

        public static void RemovePacked(List<string> data) => data.RemoveAll(entry => entry != null && entry.StartsWith(PREFIX, StringComparison.Ordinal));
    }
}
