using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace WhiteKnuckleTogether {
    internal static class WKTContentSeeding {
        private const string c_run_salt = "WKT.ContentSeeding";
        private const int c_max_ancestor_depth = 16;
        private static readonly List<MonoBehaviour> s_behaviours = new(1024);
        private static readonly HashSet<int> s_unkeyable = new();
        private static readonly Dictionary<int, int[]> s_levelComponents = new();
        private static readonly Dictionary<int, ulong> s_levelKeys = new();
        private static readonly Dictionary<ulong, M_Level> s_levelsByKey = new();
        private static readonly Dictionary<string, int> s_generationCounts = new();
        private static WKTRandomStreams<Random.State>? s_streams;
        private static ulong s_runKey;

        public static bool IsActive => s_streams != null;

        public static event Action<M_Level, ulong>? LevelKeyed;
        public static event Action<M_Level>? LevelForgetting;

        public static void EnsureBegun(int runSeed) {
            var runKey = WKTStableHash.Mix(WKTStableHash.Of(c_run_salt), (uint)runSeed);
            if (s_streams != null && s_runKey == runKey) return;
            End();
            s_streams = new WKTRandomStreams<Random.State>(UnityRandomStateAccess.Instance, CreateState);
            s_runKey = runKey;
            WKT.Instance.Logger.LogInfo($"Content seeding started for seed {runSeed}.");
        }

        public static void End() {
            if (s_streams == null) return;
            if (s_streams.IsInScope) {
                WKT.Instance.Logger.LogError("Content seeding ended while a stream was entered. Its state is lost.");
                return;
            }
            s_streams.Clear();
            s_streams = null;
            WKTBranchIds.Clear();
            s_levelComponents.Clear();
            s_levelKeys.Clear();
            s_levelsByKey.Clear();
            s_generationCounts.Clear();
            s_unkeyable.Clear();
        }

        public static WKTRandomStreams<Random.State>.Token Enter(MonoBehaviour component, ulong methodSalt) {
            var streams = s_streams;
            if (streams == null) return default;
            var id = component.GetInstanceID();
            if (!streams.TryGetKey(id, out var key)) {
                if (streams.IsInScope)
                    KeyHierarchy(component.transform, streams.NextSpawnKey(), streams, null);
                else if (s_unkeyable.Contains(id) || !TryKeyFromAncestor(component, streams)) {
                    s_unkeyable.Add(id);
                    return default;
                }
                if (!streams.TryGetKey(id, out key)) return default;
            }
            return streams.Enter(key, methodSalt);
        }

        private static bool TryKeyFromAncestor(MonoBehaviour component, WKTRandomStreams<Random.State> streams) {
            var path = WKTStableHash.Of(null);
            var current = component.transform;
            for (var depth = 0; depth < c_max_ancestor_depth; depth++) {
                path = WKTStableHash.Mix(WKTStableHash.Mix(path, WKTStableHash.Of(current.name)), (uint)GetSameNameIndex(current));
                var parent = current.parent;
                if (parent == null) return false;
                if (TryGetAnyKey(parent, streams, out var ancestorKey)) {
                    KeyHierarchy(component.transform, WKTStableHash.Mix(ancestorKey, path), streams, null);
                    return true;
                }
                current = parent;
            }
            return false;
        }

        private static int GetSameNameIndex(Transform transform) {
            var parent = transform.parent;
            if (parent == null) return 0;
            var name = transform.name;
            var index = 0;
            for (var i = 0; i < parent.childCount; i++) {
                var sibling = parent.GetChild(i);
                if (sibling == transform) break;
                if (sibling.name == name)
                    index++;
            }
            return index;
        }

        private static bool TryGetAnyKey(Transform transform, WKTRandomStreams<Random.State> streams, out ulong key) {
            transform.GetComponents(s_behaviours);
            try {
                foreach (var behaviour in s_behaviours) {
                    if (behaviour != null && streams.TryGetKey(behaviour.GetInstanceID(), out key)) return true;
                }
            }
            finally {
                s_behaviours.Clear();
            }
            key = 0;
            return false;
        }

        public static bool TryGetGenerationSeed(string? branchId, out int seed) {
            seed = 0;
            if (s_streams == null) return false;
            var key = branchId ?? string.Empty;
            s_generationCounts.TryGetValue(key, out var count);
            s_generationCounts[key] = count + 1;
            if (s_generationCounts.Count == 1 && count == 0) return false;
            seed = GetGenerationSeed(s_runKey, key, count);
            return true;
        }

        public static int GetGenerationSeed(ulong runKey, string branchId, int generation) {
            var key = WKTStableHash.Mix(WKTStableHash.Mix(runKey, WKTStableHash.Of(branchId)), (uint)generation);
            return 1 + (int)(key % (WKTRunStart.MAX_SEED - 2));
        }

        public static WKTRandomStreams<Random.State>.Token EnterRunStream(ulong salt) => s_streams?.Enter(s_runKey, salt) ?? default;

        public static WKTRandomStreams<Random.State>.Token EnterLevelStream(M_Level? level, ulong salt) =>
            s_streams != null && level != null && TryGetLevelKey(level, out var levelKey) ? s_streams.Enter(levelKey, salt) : default;

        public static void Exit(in WKTRandomStreams<Random.State>.Token token) => s_streams?.Exit(token);

        public static void KeyNewLevels(WorldLoader.BranchInfo branch) {
            var streams = s_streams;
            if (streams == null || branch.levelTracker == null) return;
            for (var i = branch.levelTracker.Count - 1; i >= 0; i--) {
                var info = branch.levelTracker[i];
                var level = info?.GetLevel();
                if (info == null || level == null) continue;
                if (s_levelComponents.ContainsKey(level.gameObject.GetInstanceID())) break;
                KeyLevel(branch, info, level, streams);
            }
        }

        public static bool TryGetKey(Component component, out ulong key) {
            key = 0;
            return s_streams != null && s_streams.TryGetKey(component.GetInstanceID(), out key);
        }

        public static bool TryGetObjectKey(Transform transform, out ulong key) {
            key = 0;
            return s_streams != null && TryGetAnyKey(transform, s_streams, out key);
        }

        public static bool TryGetLevelKey(M_Level level, out ulong key) => s_levelKeys.TryGetValue(level.gameObject.GetInstanceID(), out key);

        public static void GetLevels(List<KeyValuePair<ulong, M_Level>> levels) {
            foreach (var pair in s_levelsByKey) {
                if (pair.Value != null)
                    levels.Add(pair);
            }
        }

        public static bool TryGetLevel(ulong key, out M_Level? level) {
            if (s_levelsByKey.TryGetValue(key, out level) && level != null) return true;
            level = null;
            return false;
        }

        public static bool TryFind<T>(ulong levelKey, ulong key, List<T> scratch, out T? found) where T : Component {
            found = null;
            if (!TryGetLevel(levelKey, out var level)) return false;
            level!.GetComponentsInChildren(true, scratch);
            foreach (var component in scratch) {
                if (component != null && TryGetKey(component, out var componentKey) && componentKey == key) {
                    found = component;
                    break;
                }
            }
            scratch.Clear();
            return found != null;
        }

        public static void ForgetLevel(M_Level? level) {
            var streams = s_streams;
            if (streams == null || level == null) return;
            if (s_levelKeys.ContainsKey(level.gameObject.GetInstanceID()))
                LevelForgetting?.Invoke(level);
            if (s_levelKeys.Remove(level.gameObject.GetInstanceID(), out var levelKey))
                s_levelsByKey.Remove(levelKey);
            if (!s_levelComponents.Remove(level.gameObject.GetInstanceID(), out var ids)) return;
            foreach (var id in ids)
                streams.RemoveKey(id);
        }

        private static void KeyLevel(WorldLoader.BranchInfo branch, WorldLoader.LevelInfo info, M_Level level, WKTRandomStreams<Random.State> streams) {
            var index = WKTLevelAccess.GetGenerationIndex(branch, info);
            if (index < 0) {
                WKT.Instance.Logger.LogError($"Cannot key level {level.name}: it is missing from branch {branch.id}. Its contents may differ between players.");
                s_levelComponents[level.gameObject.GetInstanceID()] = Array.Empty<int>();
                return;
            }
            var levelKey = WKTStableHash.Mix(WKTStableHash.Mix(s_runKey, WKTStableHash.Of(branch.id)), (uint)index);
            var ids = new List<int>(256);
            var fingerprint = KeyHierarchy(level.transform, levelKey, streams, ids);
            s_levelComponents[level.gameObject.GetInstanceID()] = ids.ToArray();
            s_levelKeys[level.gameObject.GetInstanceID()] = levelKey;
            s_levelsByKey[levelKey] = level;
            WKT.Instance.Logger.LogInfo($"Keyed level {level.name} ({branch.id} #{index}): {ids.Count} components, fingerprint {fingerprint:X16}.");
            LevelKeyed?.Invoke(level, levelKey);
        }

        private static ulong KeyHierarchy(Transform root, ulong rootKey, WKTRandomStreams<Random.State> streams, List<int>? keyedIds) {
            root.GetComponentsInChildren(true, s_behaviours);
            var fingerprint = rootKey;
            for (var i = 0; i < s_behaviours.Count; i++) {
                var behaviour = s_behaviours[i];
                if (behaviour == null) continue;
                var id = behaviour.GetInstanceID();
                if (streams.TryGetKey(id, out _)) continue;
                streams.SetKey(id, WKTStableHash.Mix(rootKey, (uint)i));
                keyedIds?.Add(id);
                fingerprint = WKTStableHash.Mix(fingerprint, WKTStableHash.Of(behaviour.GetType().Name));
            }
            s_behaviours.Clear();
            return fingerprint;
        }

        private static Random.State CreateState(int seed) {
            var outer = Random.state;
            Random.InitState(seed);
            var state = Random.state;
            Random.state = outer;
            return state;
        }
    }
}
