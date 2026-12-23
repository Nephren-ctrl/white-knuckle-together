using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine;

namespace WhiteKnuckleTogether {
    [HarmonyPatch(typeof(UT_AudioClipHandler.AudioSet), nameof(UT_AudioClipHandler.AudioSet.Play), typeof(float), typeof(AudioSource))]
    internal sealed class AudioSetPlay_Patch {
        [UsedImplicitly]
        private static void Prefix(UT_AudioClipHandler.AudioSet __instance) => WKTPlayerSoundRecorder.Active?.OnSetPlayed(__instance);
    }

    [HarmonyPatch(typeof(UT_AudioClipHandler.AudioSet), nameof(UT_AudioClipHandler.AudioSet.PlaySound))]
    internal sealed class AudioSetPlaySound_Patch {
        [UsedImplicitly]
        private static void Prefix(UT_AudioClipHandler.AudioSet __instance) => WKTPlayerSoundRecorder.Active?.OnSetPlayedClip(__instance);
    }

    [HarmonyPatch(typeof(ENT_Player), "PlayHandholdSound")]
    internal sealed class PlayerHandholdSound_Patch {
        [UsedImplicitly]
        private static void Prefix(ENT_Player __instance, string handholdMaterial) => WKTPlayerSoundRecorder.Active?.OnHandholdSound(__instance, handholdMaterial);
    }

    [HarmonyPatch(typeof(ENT_Player), "FootstepAudio")]
    internal sealed class PlayerFootstepAudio_Patch {
        [UsedImplicitly]
        private static void Prefix(float ___footstepTime, out float __state) => __state = ___footstepTime;

        [UsedImplicitly]
        private static void Postfix(ENT_Player __instance, float ___footstepTime, float __state, ENT_Player.Footsteps? ___curFootstep) {
            if (___footstepTime > __state)
                WKTPlayerSoundRecorder.Active?.OnFootstep(__instance, ___curFootstep);
        }
    }
}
