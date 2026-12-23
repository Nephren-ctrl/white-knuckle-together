using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    internal static class WKTVoiceCosmetics {
        private static readonly List<string> s_ids = new();

        public static List<string> GetLocalIds() {
            s_ids.Clear();
            var cosmeticData = SettingsManager.settings?.cosmeticSaveData;
            if (cosmeticData == null) return s_ids;
            foreach (var cosmetic in CL_CosmeticManager.GetAllLoadedCosmetics()) {
                if (cosmetic is not Cosmetic_Voice || cosmetic.cosmeticInfo == null) continue;
                if (cosmeticData.CosmeticIsActive(cosmetic.cosmeticInfo.id))
                    s_ids.Add(cosmetic.cosmeticInfo.id);
            }
            return s_ids;
        }

        public static void GetLocalPerkVoiceIds(ENT_Player player, List<string> ids) {
            ids.Clear();
            if (player.perks == null) return;
            foreach (var perk in player.perks) {
                if (perk != null && !string.IsNullOrEmpty(perk.id) && HasAudioOverride(perk))
                    ids.Add(perk.id);
            }
        }

        public static void Resolve(ENT_Player? localPlayer, string? memberData, IReadOnlyList<string> perkIds, List<AudioClipHandlerOverride> overrides) {
            overrides.Clear();
            var cosmetics = CL_CosmeticManager.GetAllLoadedCosmetics();
            var localHandler = localPlayer != null ? localPlayer.clipHandler : null;
            if (localHandler != null && localHandler.overrides != null) {
                foreach (var handlerOverride in localHandler.overrides) {
                    if (handlerOverride != null && !IsVoice(cosmetics, handlerOverride) && !IsFromPerk(localPlayer!, handlerOverride))
                        overrides.Add(handlerOverride);
                }
            }
            WKTLobbyData.ParseVoiceIds(memberData, s_ids);
            foreach (var id in s_ids) {
                var voice = FindVoice(cosmetics, id);
                if (voice != null)
                    overrides.Add(voice);
            }
            s_ids.Clear();
            foreach (var perkId in perkIds)
                AddPerkOverrides(WKTPerkAssets.Get(perkId), overrides);
        }

        private static void AddPerkOverrides(Perk? perk, List<AudioClipHandlerOverride> overrides) {
            if (perk == null || perk.modules == null) return;
            foreach (var module in perk.modules) {
                if (module is PerkModule_PlayerAudioOverride audio && audio.audioOverride != null)
                    overrides.Add(audio.audioOverride);
            }
        }

        private static bool HasAudioOverride(Perk perk) {
            if (perk.modules == null) return false;
            foreach (var module in perk.modules)
                if (module is PerkModule_PlayerAudioOverride audio && audio.audioOverride != null) return true;
            return false;
        }

        private static bool IsFromPerk(ENT_Player player, AudioClipHandlerOverride handlerOverride) {
            if (player.perks == null) return false;
            foreach (var perk in player.perks) {
                if (perk == null || perk.modules == null) continue;
                foreach (var module in perk.modules)
                    if (module is PerkModule_PlayerAudioOverride audio && audio.audioOverride == handlerOverride) return true;
            }
            return false;
        }

        private static bool IsVoice(List<Cosmetic_Base> cosmetics, AudioClipHandlerOverride handlerOverride) {
            foreach (var cosmetic in cosmetics)
                if (cosmetic is Cosmetic_Voice voice && voice.cosmeticData?.clipHandlerOverride == handlerOverride) return true;
            return false;
        }

        private static AudioClipHandlerOverride? FindVoice(List<Cosmetic_Base> cosmetics, string id) {
            foreach (var cosmetic in cosmetics) {
                if (cosmetic is Cosmetic_Voice voice && voice.cosmeticInfo?.id == id && voice.cosmeticData?.clipHandlerOverride != null)
                    return voice.cosmeticData.clipHandlerOverride;
            }
            return null;
        }
    }
}
