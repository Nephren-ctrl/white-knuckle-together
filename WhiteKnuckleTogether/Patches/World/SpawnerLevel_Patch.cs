using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(UT_SPT_Spawner), nameof(UT_SPT_Spawner.Spawn), typeof(string))]
    internal sealed class SpawnerLevel_Patch {
        public static readonly MethodInfo GetCurrentLevel = AccessTools.Method(typeof(WorldLoader), nameof(WorldLoader.GetCurrentLevel));
        private static UT_SPT_Spawner? s_spawner;

        [UsedImplicitly]
        private static void Prefix(UT_SPT_Spawner __instance, out UT_SPT_Spawner? __state) {
            __state = s_spawner;
            s_spawner = __instance;
        }

        [UsedImplicitly]
        private static Exception? Finalizer(Exception? __exception, UT_SPT_Spawner? __state) {
            s_spawner = __state;
            return __exception;
        }

        [UsedImplicitly]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
            WKTCallRewriter.RedirectCalls(instructions, GetCurrentLevel, AccessTools.Method(typeof(SpawnerLevel_Patch), nameof(LevelFor)), out _);

        public static WorldLoader.LevelInfo LevelFor(WorldLoader loader) {
            var spawner = s_spawner;
            if (WKTWorldSync.Instance == null || spawner == null) return loader.GetCurrentLevel();
            var levels = loader.GetCurrentBranch()?.levelTracker;
            return (levels != null ? WKTHostStreaming.FindClosestLevel(levels, spawner.transform.position) : null) ?? loader.GetCurrentLevel();
        }
    }
}
