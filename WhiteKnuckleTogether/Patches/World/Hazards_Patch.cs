using System;
using System.Reflection;
using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(DEN_DeathwallManager), nameof(DEN_DeathwallManager.StartIfNoneActive))]
    internal sealed class DeathwallStart_Patch {
        [UsedImplicitly]
        private static bool Prefix(DEN_DeathwallManager __instance) => WKTWorldSync.Instance?.Hazards.BeforeDeathwallStart(__instance) ?? true;
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(ENV_LightningDischarge), "Update")]
    internal sealed class LightningTimer_Patch {
        private static readonly AccessTools.FieldRef<ENV_LightningDischarge, float> s_wait = AccessTools.FieldRefAccess<ENV_LightningDischarge, float>("strikeWaitTime");

        [UsedImplicitly]
        private static bool Prefix(ENV_LightningDischarge __instance) {
            var hazards = WKTWorldSync.Instance?.Hazards;
            if (hazards == null) return true;
            if (!hazards.BeforeLightningTimer()) return false;
            if (s_wait(__instance) <= 0f)
                hazards.OnLightningStrike(__instance);
            return true;
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch]
    internal sealed class LightningStrikeScope_Patch {
        public static MethodBase GetTarget() {
            foreach (var nested in typeof(ENV_LightningDischarge).GetNestedTypes(BindingFlags.NonPublic)) {
                if (nested.Name.Contains("Discharge") && AccessTools.Method(nested, "MoveNext") is { } moveNext) return moveNext;
            }
            throw new InvalidOperationException("ENV_LightningDischarge's Discharge coroutine was not found.");
        }

        [UsedImplicitly]
        private static MethodBase TargetMethod() => GetTarget();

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

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(ENV_Flashflower), nameof(ENV_Flashflower.StartFlash))]
    internal sealed class FlowerFlash_Patch {
        [UsedImplicitly]
        private static void Prefix(ENV_Flashflower __instance) {
            if (__instance.active)
                WKTWorldSync.Instance?.Hazards.OnFlowerFlash(__instance);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(ENV_TickEggSack), nameof(ENV_TickEggSack.Damage))]
    internal sealed class EggSackBreak_Patch {
        [UsedImplicitly]
        private static void Postfix(ENV_TickEggSack __instance, bool __result) {
            if (__result)
                WKTWorldSync.Instance?.Hazards.OnEggSackBroken(__instance);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(UT_Damage), nameof(UT_Damage.Kill))]
    internal sealed class OrchidKill_Patch {
        [UsedImplicitly]
        private static void Prefix(UT_Damage __instance) => WKTWorldSync.Instance?.Hazards.OnDamageKill(__instance);
    }
}
