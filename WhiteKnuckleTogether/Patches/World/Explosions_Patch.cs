using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(UT_Explosion), nameof(UT_Explosion.Explode))]
    internal sealed class SharedExplosion_Patch {
        [UsedImplicitly]
        private static void Prefix(out bool __state) {
            __state = WKTWorldSync.Instance != null;
            if (__state)
                WKTSharedEffectScope.Enter();
        }

        [UsedImplicitly]
        private static void Finalizer(bool __state) {
            if (__state)
                WKTSharedEffectScope.Exit();
        }
    }
}
