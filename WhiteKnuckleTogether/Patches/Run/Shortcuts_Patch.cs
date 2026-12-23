using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(UT_CheckFlag), nameof(UT_CheckFlag.CheckFlag))]
    internal sealed class CheckFlag_Patch {
        private static readonly AccessTools.FieldRef<UT_CheckFlag, bool> s_hasRun = AccessTools.FieldRefAccess<UT_CheckFlag, bool>("hasRun");

        [UsedImplicitly]
        private static bool Prefix(UT_CheckFlag __instance, bool forced) {
            var open = WKTShortcutSync.GetFlagOverride(__instance.flagName);
            if (open == null) return true;
            if ((!__instance.active && !forced) || (__instance.runOnce && s_hasRun(__instance))) return false;
            s_hasRun(__instance) = true;
            if (open.Value)
                __instance.flagTrueEvent.Invoke();
            else
                __instance.flagFalseEvent.Invoke();
            return false;
        }
    }

    [HarmonyPatch(typeof(UT_Door), nameof(UT_Door.Open))]
    internal sealed class ShortcutDoorOpen_Patch {
        [UsedImplicitly]
        private static bool Prefix(UT_Door __instance) => WKTShortcutSync.AllowOpen(__instance);
    }

    [HarmonyPatch(typeof(CL_HoldLever), nameof(CL_HoldLever.SetLocked))]
    internal sealed class ShortcutLeverSetLocked_Patch {
        [UsedImplicitly]
        private static bool Prefix(CL_HoldLever __instance, bool b) => b || WKTShortcutSync.AllowOpen(__instance);
    }

    [HarmonyPatch(typeof(UT_EventController), nameof(UT_EventController.PlayEvent))]
    internal sealed class ShortcutComputerUnlock_Patch {
        [UsedImplicitly]
        private static bool Prefix(UT_EventController __instance, string eventName) =>
            eventName != WKTShortcuts.UNLOCK_EVENT || WKTShortcutSync.AllowOpen(__instance);
    }

    [HarmonyPatch(typeof(DEN_HadalDiver), nameof(DEN_HadalDiver.ExitDiver))]
    internal sealed class DiverExit_Patch {
        [UsedImplicitly]
        private static bool Prefix(DEN_HadalDiver __instance) {
            if (WKTDiverExit.IsApplying || WKTDoorSync.Instance is not { } sync) return true;
            if (ENT_Player.playerObject is { dead: true }) return false;
            sync.OnLocalDiverExit(WKTDiverExit.GetExit(__instance));
            return true;
        }
    }

    [HarmonyPatch(typeof(UT_PlayerTriggerRadius), "FixedUpdate")]
    internal sealed class DiverTriggerRadius_Patch {
        [UsedImplicitly]
        private static bool Prefix(UT_PlayerTriggerRadius __instance) {
            if (WKTDoorSync.Instance == null || !WKTDiverExit.IsPartOfDiver(__instance)) return true;
            if (ENT_Player.playerObject is { dead: true }) return false;
            WKTPlayerPositions.IsMeasuringLocalOnly = true;
            return true;
        }

        [UsedImplicitly]
        private static void Finalizer() => WKTPlayerPositions.IsMeasuringLocalOnly = false;
    }
}
