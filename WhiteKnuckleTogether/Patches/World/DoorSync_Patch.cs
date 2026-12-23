using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine;
using UnityEngine.Events;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(UT_Door), "Start")]
    internal sealed class DoorStart_Patch {
        [UsedImplicitly]
        private static void Prefix(out bool __state) {
            __state = WKTDoorSync.Instance != null;
            if (__state)
                WKTDoorSync.DoorStartDepth++;
        }

        [UsedImplicitly]
        private static void Postfix(UT_Door __instance) {
            WKTDoorSync.Instance?.OnDoorStarted(__instance);
            WKTSharedMotion.OnDoorStarted(__instance);
        }

        [UsedImplicitly]
        private static void Finalizer(bool __state) {
            if (__state)
                WKTDoorSync.DoorStartDepth--;
        }
    }

    [HarmonyPatch(typeof(UT_Timer), nameof(UT_Timer.Play))]
    internal sealed class TimerPlay_Patch {
        [UsedImplicitly]
        private static void Prefix(UT_Timer __instance, bool reset) {
            if (TimerUpdate_Patch.Ticking != __instance)
                WKTDoorSync.Instance?.OnTimerPlay(__instance, reset);
        }
    }

    [HarmonyPatch(typeof(UT_Timer), "Update")]
    internal sealed class TimerUpdate_Patch {
        public static UT_Timer? Ticking { get; private set; }

        [UsedImplicitly]
        private static void Prefix(UT_Timer __instance) => Ticking = __instance;

        [UsedImplicitly]
        private static void Finalizer() => Ticking = null;
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch]
    internal sealed class DoorOpenClose_Patch {
        public static IEnumerable<MethodBase> GetTargets() {
            yield return AccessTools.Method(typeof(UT_Door), nameof(UT_Door.Open));
            yield return AccessTools.Method(typeof(UT_Door), nameof(UT_Door.Close));
        }

        [UsedImplicitly]
        private static IEnumerable<MethodBase> TargetMethods() => GetTargets();

        [UsedImplicitly]
        private static bool Prefix(UT_Door __instance) {
            var sync = WKTDoorSync.Instance;
            return sync == null || sync.AllowDoorChange(__instance);
        }

        [UsedImplicitly]
        private static void Postfix(UT_Door __instance) {
            var sync = WKTDoorSync.Instance;
            if (sync != null && sync.IsHost)
                sync.OnHostDoorChanged(__instance);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(UnityEvent), nameof(UnityEvent.Invoke), new Type[0])]
    internal sealed class UnityEventInvoke_Patch {
        [UsedImplicitly]
        private static bool Prefix(UnityEventBase __instance) {
            var sync = WKTDoorSync.Instance;
            return (sync == null || sync.OnInvoke(__instance, null)) && WKTEntityEvents.BeforeInvoke(__instance, null);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(UnityEvent<Transform>), nameof(UnityEvent<Transform>.Invoke), typeof(Transform))]
    internal sealed class UnityEventTransformInvoke_Patch {
        [UsedImplicitly]
        private static bool Prefix(UnityEventBase __instance, Transform __0) {
            var sync = WKTDoorSync.Instance;
            return (sync == null || sync.OnInvoke(__instance, __0)) && WKTEntityEvents.BeforeInvoke(__instance, __0);
        }
    }
}
