using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(ENT_Player), "LateUpdate")]
    internal sealed class DeadPlayerEffects_Patch {
        [UsedImplicitly]
        private static void Prefix(ENT_Player __instance, out float? __state) {
            __state = null;
            if (WKTPlayerDeaths.Sync is not { IsLocalDead: true } || __instance != ENT_Player.playerObject) return;
            __state = __instance.health;
            __instance.health = __instance.maxHealth;
        }

        [UsedImplicitly]
        private static void Postfix(ENT_Player __instance, float? __state) {
            if (__state.HasValue)
                __instance.health = __state.Value;
        }
    }

    [HarmonyPatch(typeof(ENT_Player), nameof(ENT_Player.FixedUpdate))]
    internal sealed class DeadPlayerHurtVignette_Patch {
        private const string c_hurt_vignette = "hurt";

        [UsedImplicitly]
        private static void Postfix(ENT_Player __instance) {
            if (WKTPlayerDeaths.Sync is not { IsLocalDead: true } || __instance != ENT_Player.playerObject || CL_UIManager.instance == null) return;
            CL_UIManager.instance.SetVignetteTarget(c_hurt_vignette, 0f);
        }
    }
}
