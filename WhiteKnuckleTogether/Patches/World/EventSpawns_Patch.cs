using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(SessionEventModule_LocatorSpawner), nameof(SessionEventModule_LocatorSpawner.Spawn))]
    internal sealed class EventSpawns_Patch {
        [UsedImplicitly]
        private static bool Prefix(SessionEventModule_LocatorSpawner __instance) => WKTWorldSync.Instance?.EventSpawns.BeforeSpawn(__instance) ?? true;

        [UsedImplicitly]
        private static void Finalizer() => WKTWorldSync.Instance?.EventSpawns.AfterSpawn();
    }
}
