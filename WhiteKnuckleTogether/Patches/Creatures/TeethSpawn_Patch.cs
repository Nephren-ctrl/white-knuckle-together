using System;
using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(DEN_Teeth), "Awake")]
    internal sealed class TeethSpawnCue_Patch {
        public const string SPAWN_SOUND = "teeth:spawn";
        public const string SPAWN_SET = "spawn";
        public const float SHAKE = 0.15f;
        public const float SHAKE_DISTANCE = 40f;
        private static readonly Action<float> s_noShake = _ => { };

        public static bool IsMuting { get; private set; }

        [UsedImplicitly]
        private static void Prefix(out Action<float>? __state) {
            __state = null;
            if (WKTWorldSync.Instance is not { IsHost: false }) return;
            IsMuting = true;
            __state = CL_CameraControl.Shake;
            CL_CameraControl.Shake = s_noShake;
        }

        [UsedImplicitly]
        private static void Finalizer(Action<float>? __state) {
            if (!IsMuting) return;
            IsMuting = false;
            CL_CameraControl.Shake = __state;
        }
    }
}
