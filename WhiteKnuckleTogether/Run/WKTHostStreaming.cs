using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTHostStreaming {
        public const int UNLOAD_KEEP_BELOW = 5;
        private static readonly AccessTools.FieldRef<WorldLoader, bool> s_loading = AccessTools.FieldRefAccess<WorldLoader, bool>("loading");
        private static readonly System.Func<WorldLoader, WorldLoader.BranchInfo, WorldLoader.GenerationParameters, IEnumerator> s_generateLevels =
            AccessTools.MethodDelegate<System.Func<WorldLoader, WorldLoader.BranchInfo, WorldLoader.GenerationParameters, IEnumerator>>(
                AccessTools.Method(typeof(WorldLoader), "GenerateLevels"));
        private static readonly HashSet<WorldLoader.LevelInfo> s_keep = new();
        private static readonly List<WorldLoader.LevelInfo> s_remoteLevels = new(4);

        public static void BeforeLoadUnload(WorldLoader loader) {
            s_keep.Clear();
            s_remoteLevels.Clear();
            if (!WKTPlayerPositions.IsCoveringAllPlayers) return;
            var branch = loader.GetCurrentBranch();
            if (branch?.levelTracker == null) return;
            for (var i = 0; i < WKTPlayerPositions.RemoteCount; i++) {
                var level = FindReportedLevel(loader, branch, WKTPlayerPositions.GetRemoteId(i)) ??
                    FindClosestLevel(branch.levelTracker, WKTPlayerPositions.GetRemotePosition(i));
                if (level == null) continue;
                s_remoteLevels.Add(level);
                s_keep.Add(level);
                if (level.connectedLevels == null) continue;
                foreach (var connected in level.connectedLevels) {
                    if (connected != null)
                        s_keep.Add(connected);
                }
            }
        }

        private static WorldLoader.LevelInfo? FindReportedLevel(WorldLoader loader, WorldLoader.BranchInfo current, byte playerId) {
            var info = GetReportedLevel(loader, playerId, out var branch, out var level);
            if (info == null) return null;
            if (branch == current) return info;
            KeepActive(info, level!);
            return null;
        }

        private static WorldLoader.LevelInfo? GetReportedLevel(WorldLoader loader, byte playerId, out WorldLoader.BranchInfo? branch, out M_Level? level) {
            branch = null;
            level = null;
            var room = WKTPlayerRooms.Get(playerId);
            if (room == WKTPlayerRooms.UNKNOWN || !WKTContentSeeding.TryGetLevel(room, out level) || level == null) return null;
            branch = loader.GetBranchOfLevel(level);
            return branch?.GetLevelInfoFromLevel(level);
        }

        private static void KeepActive(WorldLoader.LevelInfo info, M_Level level) {
            var wasLoaded = info.loaded;
            if (!level.gameObject.activeSelf)
                level.gameObject.SetActive(true);
            info.loaded = true;
            if (wasLoaded) return;
            level.OnLevelActivate();
            WorldLoader.onLevelActivate?.Invoke(info);
        }

        public static bool TryKeepLoaded(WorldLoader.LevelInfo info, WorldLoader.LevelInfo? current) {
            if (s_keep.Count == 0 || info == current || !s_keep.Contains(info)) return false;
            if (current?.connectedLevels != null && current.connectedLevels.Contains(info)) return false;
            var level = info.GetLevel();
            if (level == null) return false;
            info.adjacent = true;
            KeepActive(info, level);
            return true;
        }

        public static void AfterLoadUnload(WorldLoader loader) {
            if (s_remoteLevels.Count == 0 || s_loading(loader)) return;
            var branch = loader.GetCurrentBranch();
            var tracker = branch?.levelTracker;
            if (tracker == null || tracker.Count == 0) return;
            var last = tracker[tracker.Count - 1];
            var lastLevel = last.GetLevel();
            if (!s_remoteLevels.Contains(last) || last.stopLevel || lastLevel == null || lastLevel.IsPausingGeneration()) return;
            var parameters = new WorldLoader.GenerationParameters { lastRegion = lastLevel.region };
            WKT.Instance.Logger.LogInfo($"A remote player reached the last level {lastLevel.name}. Continuing generation.");
            loader.UnloadPreviousLevels(UNLOAD_KEEP_BELOW);
            loader.StartCoroutine(s_generateLevels(loader, branch!, parameters));
        }

        public static bool TryUnloadPreviousLevels(WorldLoader loader, int offset) {
            if (!WKTPlayerPositions.IsSharedWorld) return false;
            var branch = loader.GetCurrentBranch();
            var tracker = branch?.levelTracker;
            if (tracker == null) return false;
            Span<int> indices = stackalloc int[WKTLobbyConsts.MAX_PLAYERS + 1];
            var count = 0;
            if (ENT_Player.playerObject is { dead: false } local)
                indices[count++] = IndexOf(tracker, FindClosestLevel(tracker, local.transform.position));
            for (var i = 0; i < WKTPlayerPositions.RemoteCount && count < indices.Length; i++) {
                if (WKTPlayerPositions.IsRemoteDead(i)) continue;
                var reported = GetReportedLevel(loader, WKTPlayerPositions.GetRemoteId(i), out var reportedBranch, out _);
                var level = reportedBranch == branch ? reported : FindClosestLevel(tracker, WKTPlayerPositions.GetRemotePosition(i));
                indices[count++] = IndexOf(tracker, level);
            }
            if (count == 0)
                indices[count++] = tracker.IndexOf(branch!.currentLevel);
            var end = GetUnloadCount(indices.Slice(0, count), offset);
            if (end <= 0) return true;
            for (var i = 0; i < end; i++) {
                tracker[i].DestroyLevelObject();
                tracker[i].GetLevelAssetReference().UnloadLevelAsset();
            }
            tracker.RemoveRange(0, end);
            return true;
        }

        public static int GetUnloadCount(ReadOnlySpan<int> playerIndices, int offset) {
            var lowest = int.MaxValue;
            foreach (var index in playerIndices) {
                if (index < 0) return 0;
                lowest = Math.Min(lowest, index);
            }
            return lowest == int.MaxValue ? 0 : Math.Max(0, lowest - offset);
        }

        public static void Reset() {
            s_keep.Clear();
            s_remoteLevels.Clear();
        }

        public static bool IsLoading(WorldLoader loader) => s_loading(loader);

        private static int IndexOf(List<WorldLoader.LevelInfo> tracker, WorldLoader.LevelInfo? level) => level == null ? -1 : tracker.IndexOf(level);

        public static WorldLoader.LevelInfo? FindClosestLevel(List<WorldLoader.LevelInfo> levels, Vector3 position) {
            WorldLoader.LevelInfo? closest = null;
            var closestSqr = float.PositiveInfinity;
            foreach (var info in levels) {
                var level = info?.GetLevel();
                if (level == null) continue;
                var local = level.transform.worldToLocalMatrix.MultiplyPoint(position);
                var bounds = level.GetLocalBounds();
                if (bounds.Contains(local)) return info;
                var sqr = bounds.SqrDistance(local);
                if (sqr >= closestSqr) continue;
                closestSqr = sqr;
                closest = info;
            }
            return closest;
        }
    }
}
