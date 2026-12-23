using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(CL_GameManager), nameof(CL_GameManager.Pause))]
    internal sealed class GameManagerPause_Patch {
        [UsedImplicitly]
        private static bool Prefix(CL_GameManager __instance) => !WKTMultiplayerPause.TryOpen(__instance);
    }

    [HarmonyPatch(typeof(CL_GameManager), nameof(CL_GameManager.UnPause))]
    internal sealed class GameManagerUnPause_Patch {
        [UsedImplicitly]
        private static void Postfix() => WKTMultiplayerPause.OnClosed();
    }

    [HarmonyPatch(typeof(InputManager), nameof(InputManager.UpdateInputs))]
    internal sealed class InputManagerUpdateInputs_Patch {
        [UsedImplicitly]
        private static void Postfix(InputManager __instance) {
            WKTMultiplayerPause.IsLookCleared = false;
            WKTDeadPlayerInput.Filter(__instance);
            WKTMultiplayerPause.FilterInput(__instance);
        }
    }

    [HarmonyPatch(typeof(InputManager), "ApplyGyroInput")]
    internal sealed class InputManagerGyro_Patch {
        [UsedImplicitly]
        private static bool Prefix(ref Vector3 ___currentGyro) {
            if (!WKTMultiplayerPause.IsLookCleared) return true;
            ___currentGyro = Vector3.zero;
            return false;
        }
    }
}
