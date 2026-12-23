using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Random = UnityEngine.Random;

namespace WhiteKnuckleTogether {
    internal static class WKTContentRandomTargets {
        public const string COROUTINE_OWNER_FIELD = "<>4__this";
        private const int c_max_call_depth = 5;
        private const int c_max_closure_depth = 2;
        private const BindingFlags c_declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public |
            BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private static readonly string[] s_lifecycleNames = { "Awake", "OnEnable", "Start" };
        private const string c_spawn_prefix = "Spawn";

        public static List<MethodBase> Find(Assembly gameAssembly) {
            var scan = new RandomUseScan(gameAssembly, false);
            var spawnScan = new RandomUseScan(gameAssembly, true);
            var targets = new List<MethodBase>();
            foreach (var type in WKTGameTypes.Load(gameAssembly)) {
                if (!IsPatchableBehaviour(type)) continue;
                foreach (var method in type.GetMethods(c_declared)) {
                    if (IsContentMethodName(method.Name) && HasBody(method) && GetScan(method.Name, scan, spawnScan).UsesRandom(method))
                        targets.Add(method);
                }
                AddCoroutines(type, type, 0, scan, spawnScan, targets);
            }
            var entityOnEnable = typeof(GameEntity).GetMethod("OnEnable", c_declared);
            if (entityOnEnable != null && !targets.Contains(entityOnEnable))
                targets.Add(entityOnEnable);
            targets.Sort((a, b) => string.CompareOrdinal(GetId(a), GetId(b)));
            return targets;
        }

        public static bool TryGetOwnerChain(Type stateMachine, out FieldInfo[] chain) {
            chain = Array.Empty<FieldInfo>();
            var fields = new List<FieldInfo>(2);
            for (var current = stateMachine; fields.Count <= c_max_closure_depth;) {
                var field = current.GetField(COROUTINE_OWNER_FIELD, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (field == null) return false;
                fields.Add(field);
                if (typeof(MonoBehaviour).IsAssignableFrom(field.FieldType)) {
                    chain = fields.ToArray();
                    return true;
                }
                current = field.FieldType;
            }
            return false;
        }

        public static string GetId(MethodBase method) {
            var parameters = method.GetParameters();
            var parameterTypes = new string[parameters.Length];
            for (var i = 0; i < parameters.Length; i++)
                parameterTypes[i] = parameters[i].ParameterType.Name;
            return $"{method.DeclaringType!.FullName}.{method.Name}({string.Join(",", parameterTypes)})";
        }

        public static bool TryGetCoroutineMethodName(Type type, out string methodName) {
            methodName = string.Empty;
            var name = type.Name;
            if (!typeof(IEnumerator).IsAssignableFrom(type)) return false;
            var start = 0;
            while (start < name.Length && name[start] == '<')
                start++;
            if (start == 0) return false;
            var end = name.IndexOf('>', start);
            if (end <= start) return false;
            methodName = name.Substring(start, end - start);
            return true;
        }

        private static void AddCoroutines(Type owner, Type container, int depth, RandomUseScan scan, RandomUseScan spawnScan, List<MethodBase> targets) {
            foreach (var nested in container.GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public)) {
                if (depth < c_max_closure_depth)
                    AddCoroutines(owner, nested, depth + 1, scan, spawnScan, targets);
                if (!TryGetCoroutineMethodName(nested, out var kickoffName) || !IsContentMethodName(kickoffName)) continue;
                if (!TryGetOwnerChain(nested, out var chain) || !chain[chain.Length - 1].FieldType.IsAssignableFrom(owner)) continue;
                var moveNext = nested.GetMethod(nameof(IEnumerator.MoveNext), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (moveNext != null && GetScan(kickoffName, scan, spawnScan).UsesRandom(moveNext))
                    targets.Add(moveNext);
            }
        }

        private static bool IsContentMethodName(string name) =>
            Array.IndexOf(s_lifecycleNames, name) >= 0 || IsSpawnName(name);

        private static bool IsSpawnName(string name) => name.StartsWith(c_spawn_prefix, StringComparison.Ordinal);

        private static RandomUseScan GetScan(string methodName, RandomUseScan scan, RandomUseScan spawnScan) =>
            IsSpawnName(methodName) ? spawnScan : scan;

        private static bool IsPatchableBehaviour(Type type) =>
            type.IsClass && !type.ContainsGenericParameters && typeof(MonoBehaviour).IsAssignableFrom(type);

        private static bool HasBody(MethodInfo method) => !method.IsAbstract && !method.IsStatic && method.GetMethodBody() != null;

        private sealed class RandomUseScan {
            private readonly Assembly m_gameAssembly;
            private readonly bool m_countsInstantiate;
            private readonly HashSet<MethodBase> m_usesRandom = new();
            private readonly Dictionary<MethodBase, int> m_cleanToDepth = new();
            private readonly HashSet<MethodBase> m_inProgress = new();

            public RandomUseScan(Assembly gameAssembly, bool countsInstantiate) {
                m_gameAssembly = gameAssembly;
                m_countsInstantiate = countsInstantiate;
            }

            public bool UsesRandom(MethodBase method) => UsesRandom(method, c_max_call_depth, out _);

            private bool UsesRandom(MethodBase method, int remainingDepth, out bool hitCycle) {
                hitCycle = false;
                if (m_usesRandom.Contains(method)) return true;
                if (m_cleanToDepth.TryGetValue(method, out var cleanDepth) && cleanDepth >= remainingDepth) return false;
                if (!m_inProgress.Add(method)) {
                    hitCycle = true;
                    return false;
                }
                var result = ScanBody(method, remainingDepth, ref hitCycle);
                m_inProgress.Remove(method);
                if (result)
                    m_usesRandom.Add(method);
                else if (!hitCycle)
                    m_cleanToDepth[method] = remainingDepth;
                return result;
            }

            private bool ScanBody(MethodBase method, int remainingDepth, ref bool hitCycle) {
                var callees = new List<MethodBase>();
                if (!WKTILCallReader.TryGetCallees(method, callees)) return false;
                foreach (var callee in callees) {
                    var declaringType = callee.DeclaringType;
                    if (declaringType == typeof(Random)) return true;
                    if (m_countsInstantiate && declaringType == typeof(UnityEngine.Object) && callee.Name == nameof(UnityEngine.Object.Instantiate)) return true;
                    if (remainingDepth == 0 || declaringType == null || declaringType.Assembly != m_gameAssembly || callee.IsAbstract) continue;
                    if (UsesRandom(callee, remainingDepth - 1, out var calleeHitCycle)) return true;
                    hitCycle |= calleeHitCycle;
                }
                return false;
            }
        }
    }
}
