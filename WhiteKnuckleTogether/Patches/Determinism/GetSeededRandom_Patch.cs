using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.RunSync), HarmonyPatch(typeof(CL_GameManager), nameof(CL_GameManager.GetSeededRandom))]
    internal sealed class GetSeededRandom_Patch {
        private static readonly ulong s_salt = WKTStableHash.Of("CL_GameManager.GetSeededRandom");

        [UsedImplicitly]
        private static bool Prefix(Transform? obj, ref PcgRandom __result) {
            if (obj == null || !WKTContentSeeding.IsActive) return true;
            var path = s_salt;
            for (var current = obj; current != null; current = current.parent) {
                if (current.TryGetComponent<M_Chamber>(out _)) return true;
                if (current.TryGetComponent<M_Level>(out var level)) {
                    if (level.GetLevelSeed() != 0) return true;
                    __result = new PcgRandom { inc = WKTStableHash.Mix(path, WKTStableHash.Of(level.name)) };
                    return false;
                }
                path = WKTStableHash.Mix(path, (uint)(current.GetSiblingIndex() + 11));
            }
            if (!WKTContentSeeding.TryGetObjectKey(obj, out var key)) return true;
            __result = new PcgRandom { inc = WKTStableHash.Mix(key, s_salt) };
            return false;
        }

        [UsedImplicitly]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
            var list = new List<CodeInstruction>(instructions);
            var revives = list.FindIndex(i => i.opcode == OpCodes.Ldstr && (string)i.operand == "revives");
            var getValue = revives < 0 ? -1 : list.FindIndex(revives, i => i.opcode == OpCodes.Callvirt && i.operand is MethodInfo { Name: "GetValue" });
            if (getValue < 0) throw new InvalidOperationException("CL_GameManager.GetSeededRandom no longer reads the revives statistic.");
            list.Insert(getValue + 1, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(GetSeededRandom_Patch), nameof(SharedRevives))));
            return list;
        }

        private static object? SharedRevives(object? revives) => WKTContentSeeding.IsActive ? null : revives;
    }
}
