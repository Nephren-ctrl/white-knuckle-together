using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(DiscordManager), "UpdateRichPresence")]
    internal sealed class DiscordPresence_Patch {
        [UsedImplicitly]
        private static bool Prefix(DiscordManager __instance) => WKTDiscordPresence.BeforeUpdate(__instance);
    }
}
