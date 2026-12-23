using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(Barnacle_Tongue_Basic), "AI")]
    internal sealed class BarnacleTongueAI_Patch {
        [UsedImplicitly]
        private static bool Prefix(Barnacle_Tongue_Basic __instance, float __0) {
            var sync = WKTWorldSync.Instance;
            if (sync == null || sync.IsHost || !WKTTongueSync.IsPuppetTongue(__instance, out var barnacle)) return true;
            sync.Tongues.PuppetTick(__instance, barnacle!, __0);
            return false;
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(Barnacle_Tongue_Basic), nameof(Barnacle_Tongue_Basic.KillTongue))]
    internal sealed class BarnacleTongueKill_Patch {
        [UsedImplicitly]
        private static void Postfix(Barnacle_Tongue_Basic __instance) {
            var sync = WKTWorldSync.Instance;
            if (sync == null || sync.IsHost || !WKTTongueSync.IsPuppetTongue(__instance, out var barnacle)) return;
            sync.Tongues.OnPuppetTongueKilled(__instance, barnacle!);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(Barnacle_Tongue_Basic), "ScanForHitEntity")]
    internal sealed class BarnacleTongueScan_Patch {
        [UsedImplicitly]
        private static bool Prefix(Barnacle_Tongue_Basic __instance) {
            var sync = WKTWorldSync.Instance;
            return sync == null || !sync.IsHost || WKTTongueSync.AllowHostScan(__instance);
        }
    }
}
