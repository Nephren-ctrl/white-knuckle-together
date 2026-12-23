using System;
using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    internal static class WKTPerkAssets {
        private static readonly Dictionary<string, Perk?> s_perks = new();

        public static Perk? Get(string id) {
            if (s_perks.TryGetValue(id, out var perk)) return perk;
            try {
                perk = CL_AssetManager.GetPerkAsset(id);
            }
            catch (Exception) {
                perk = null;
            }
            s_perks[id] = perk;
            return perk;
        }
    }
}
