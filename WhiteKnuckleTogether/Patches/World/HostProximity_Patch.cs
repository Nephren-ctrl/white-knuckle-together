using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.HostSimulation), HarmonyPatch]
    internal sealed class NearestPlayerPosition_Patch {
        private static readonly MethodInfo s_nearestTo = AccessTools.Method(typeof(WKTPlayerPositions), nameof(WKTPlayerPositions.NearestTo));

        public static IEnumerable<MethodBase> GetTargets() {
            yield return AccessTools.Method(typeof(CL_Prop), nameof(CL_Prop.TickUpdate));
            yield return AccessTools.Method(typeof(ENV_DenizenWaveZone), nameof(ENV_DenizenWaveZone.SpawnRoutine));
        }

        [UsedImplicitly]
        private static IEnumerable<MethodBase> TargetMethods() => GetTargets();

        [UsedImplicitly, HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod) {
            var result = WKTCallRewriter.RewritePlayerPosition(instructions, s_nearestTo, out var count);
            if (count == 0)
                throw new InvalidOperationException($"Found no player position to redirect in {__originalMethod.DeclaringType?.Name}.{__originalMethod.Name}.");
            return result;
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.HostSimulation), HarmonyPatch]
    internal sealed class NearestPlayerDistance_Patch {
        public static readonly MethodInfo PlayerDistance = AccessTools.Method(typeof(CL_GameManager), nameof(CL_GameManager.PlayerDistance));
        private static readonly MethodInfo s_nearestDistance = AccessTools.Method(typeof(WKTPlayerPositions), nameof(WKTPlayerPositions.NearestDistance));
        private static readonly System.Type[] s_types = { typeof(UT_TriggerSpawner), typeof(UT_PlayerTriggerRadius), typeof(DEN_Teeth) };

        public static List<MethodBase> GetTargets() {
            var targets = new List<MethodBase>();
            var callees = new List<MethodBase>();
            foreach (var type in s_types) {
                foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)) {
                    callees.Clear();
                    if (WKTILCallReader.TryGetCallees(method, callees) && callees.Contains(PlayerDistance))
                        targets.Add(method);
                }
            }
            return targets;
        }

        [UsedImplicitly]
        private static IEnumerable<MethodBase> TargetMethods() => GetTargets();

        [UsedImplicitly]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
            WKTCallRewriter.RedirectCalls(instructions, PlayerDistance, s_nearestDistance, out _);
    }

    [WKTCriticalPatch(WKTPatchCategory.HostSimulation), HarmonyPatch(typeof(DEN_Roach), nameof(DEN_Roach.Update))]
    internal sealed class RoachNearestPlayer_Patch {
        public static readonly MethodInfo Distance = AccessTools.Method(typeof(Vector3), nameof(Vector3.Distance), new[] { typeof(Vector3), typeof(Vector3) });
        private static readonly MethodInfo s_nearest = AccessTools.Method(typeof(WKTPlayerPositions), nameof(WKTPlayerPositions.DistanceToNearest));

        [UsedImplicitly]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
            var result = WKTCallRewriter.RedirectCalls(instructions, Distance, s_nearest, out var count);
            if (count != 1)
                throw new InvalidOperationException($"Expected one distance check in DEN_Roach.Update, found {count}.");
            return result;
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.HostSimulation), HarmonyPatch(typeof(ENV_DenizenWaveZone), nameof(ENV_DenizenWaveZone.IsPlayerInWaveZone))]
    internal sealed class WaveZoneOccupied_Patch {
        [UsedImplicitly]
        private static void Postfix(ENV_DenizenWaveZone __instance, ref bool __result) {
            if (__result || !WKTPlayerPositions.IsCoveringAllPlayers) return;
            var bounds = __instance.waveZoneBounds;
            for (var i = 0; i < WKTPlayerPositions.RemoteCount; i++) {
                if (WKTPlayerPositions.IsRemoteDead(i)) continue;
                if (!bounds.Contains(__instance.transform.InverseTransformPoint(WKTPlayerPositions.GetRemotePosition(i)))) continue;
                __result = true;
                return;
            }
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.HostSimulation), HarmonyPatch(typeof(ENV_DenizenWaveZone), nameof(ENV_DenizenWaveZone.GetManhattenDistanceFromPlayer))]
    internal sealed class WaveZoneDistance_Patch {
        [UsedImplicitly]
        private static void Postfix(Vector3 position, ref float __result) {
            if (!WKTPlayerPositions.IsCoveringAllPlayers) return;
            for (var i = 0; i < WKTPlayerPositions.RemoteCount; i++) {
                if (WKTPlayerPositions.IsRemoteDead(i)) continue;
                var offset = position - WKTPlayerPositions.GetRemotePosition(i);
                var distance = Mathf.Abs(offset.x) + Mathf.Abs(offset.y) + Mathf.Abs(offset.z);
                if (distance < __result)
                    __result = distance;
            }
        }
    }
}
