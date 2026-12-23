using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(CL_GameManager), nameof(CL_GameManager.RefreshTimescale))]
    internal sealed class MultiplayerTimescale_Patch {
        private static readonly AccessTools.FieldRef<float> s_perceived = AccessTools.StaticFieldRefAccess<float>(AccessTools.Field(typeof(CL_GameManager), "playerPerceivedTimeScale"));

        [UsedImplicitly]
        private static void Postfix() {
            if (WKT.InstanceOrNull?.Network is not { IsMultiplayerRun: true }) return;
            Time.timeScale = WKTTimeRules.Resolve(CL_GameManager.GetBaseTimescale(), WKTLoadingSync.Waiting > 0);
            s_perceived() = 1f;
        }
    }

    [HarmonyPatch(typeof(CL_GameManager), nameof(CL_GameManager.FreezeForTime))]
    internal sealed class MultiplayerHitFreeze_Patch {
        [UsedImplicitly]
        private static bool Prefix() => WKT.InstanceOrNull?.Network is not { IsMultiplayerRun: true };
    }

    [HarmonyPatch(typeof(CL_GameManager), nameof(CL_GameManager.SetLoading))]
    internal sealed class LoadingState_Patch {
        [UsedImplicitly]
        private static void Postfix(bool b) {
            WKTLoadingSync.Instance?.OnLocalLoading(b);
            CL_GameManager.RefreshTimescale();
        }
    }
}
