using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [HarmonyPatch]
    internal sealed class ButtonPress_Patch {
        private static int s_depth;

        [UsedImplicitly]
        private static IEnumerable<MethodBase> TargetMethods() {
            yield return AccessTools.Method(typeof(CL_Button), nameof(CL_Button.Interact), Type.EmptyTypes);
            yield return AccessTools.Method(typeof(CL_ToggleButton), nameof(CL_ToggleButton.Interact), Type.EmptyTypes);
        }

        [UsedImplicitly]
        private static bool Prefix(CL_Button __instance, out Press __state) {
            __state = default;
            var sync = WKTDoorSync.Instance;
            if (sync == null || WKTButtonSync.IsApplying || WKTDoorSync.IsApplying) return true;
            if (++s_depth > 1) {
                __state = new Press(true, false, 0, false);
                return true;
            }
            if (__instance.CanInteract() && !sync.Buttons.AllowPress(__instance)) {
                __state = new Press(true, false, 0, false);
                return false;
            }
            __state = new Press(true, true, PressField.Get(__instance), __instance is CL_ToggleButton { state: true });
            return true;
        }

        [UsedImplicitly]
        private static void Postfix(CL_Button __instance, Press __state) {
            if (!__state.IsOuter || WKTDoorSync.Instance is not { } sync) return;
            var toggled = __instance is CL_ToggleButton toggle && toggle.state != __state.On;
            if (toggled || PressField.Get(__instance) != __state.Presses)
                sync.Buttons.OnLocalPress(__instance);
        }

        [UsedImplicitly]
        private static Exception? Finalizer(Exception? __exception, Press __state) {
            if (__state.Counted)
                s_depth--;
            return __exception;
        }

        private static class PressField {
            private static readonly AccessTools.FieldRef<CL_Button, int> s_presses = AccessTools.FieldRefAccess<CL_Button, int>("presses");

            public static int Get(CL_Button button) => s_presses(button);
        }

        private readonly struct Press {
            public readonly bool Counted;
            public readonly bool IsOuter;
            public readonly int Presses;
            public readonly bool On;

            public Press(bool counted, bool isOuter, int presses, bool on) {
                Counted = counted;
                IsOuter = isOuter;
                Presses = presses;
                On = on;
            }
        }
    }

    [HarmonyPatch(typeof(CL_Button), nameof(CL_Button.SetInteractable))]
    internal sealed class ButtonSetInteractable_Patch {
        [UsedImplicitly]
        private static void Postfix(CL_Button __instance) {
            if (WKTButtonSync.IsApplying || WKTDoorSync.Instance is not { IsHost: true } sync) return;
            sync.Buttons.OnHostInteractableChanged(__instance);
        }
    }
}
