using System;
using HarmonyLib;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTLevelAccess {
        private const float c_entrance_margin = 1f;
        private static readonly AccessTools.FieldRef<WorldLoader.LevelInfo, WorldLoader.BranchInfo.LevelId> s_levelId =
            AccessTools.FieldRefAccess<WorldLoader.LevelInfo, WorldLoader.BranchInfo.LevelId>("levelID");
        private static float[] s_entrances = new float[32];

        public static WorldLoader.BranchInfo.LevelId? GetLevelId(WorldLoader.LevelInfo info) => s_levelId(info);

        public static int GetGenerationIndex(WorldLoader.BranchInfo branch, WorldLoader.LevelInfo info) {
            var id = GetLevelId(info);
            var ids = branch.GetLevelIds();
            return id == null || ids == null ? -1 : ids.IndexOf(id);
        }

        public static int GetRouteRoom(Vector3 position) {
            var loader = WorldLoader.instance;
            if (loader == null) return -1;
            var branch = loader.GetCurrentBranch();
            var tracker = branch?.levelTracker;
            if (tracker == null || tracker.Count == 0) return -1;
            if (s_entrances.Length < tracker.Count)
                s_entrances = new float[Mathf.NextPowerOfTwo(tracker.Count)];
            for (var i = 0; i < tracker.Count; i++) {
                var info = tracker[i];
                s_entrances[i] = info != null ? info.lowBounds + c_entrance_margin : float.PositiveInfinity;
            }
            var index = FindRoom(s_entrances.AsSpan(0, tracker.Count), position.y);
            return index < 0 ? -1 : GetGenerationIndex(branch!, tracker[index]);
        }

        public static int GetLevelRoom(M_Level? level) {
            var branch = WorldLoader.instance != null ? WorldLoader.instance.GetCurrentBranch() : null;
            if (branch == null || level == null) return -1;
            var info = branch.GetLevelInfoFromLevel(level);
            return info == null ? -1 : GetGenerationIndex(branch, info);
        }

        public static int FindRoom(ReadOnlySpan<float> entrances, float height) {
            var best = -1;
            for (var i = 0; i < entrances.Length; i++) {
                if (entrances[i] <= height && (best < 0 || entrances[i] >= entrances[best]))
                    best = i;
            }
            return best;
        }
    }
}
