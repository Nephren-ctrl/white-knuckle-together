using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine;

namespace WhiteKnuckleTogether {
    /// <summary>
    /// The game seeds an object's random (<c>CL_GameManager.GetSeededRandom</c>) from its place under the nearest level with a
    /// seed, or the chamber it is in. In a multiplayer run that holds the same on every machine, except:
    /// <list type="bullet">
    /// <item>Under a level that has no seed yet (contents waking up as the loader builds the level), the game would go on to
    /// the level's place among all loaded levels, which differs per machine: the level's name is used instead.</item>
    /// <item>Outside every level and chamber (spawns made at the root of the scene), an object keyed by the mod is seeded
    /// from its key, the same on every machine.</item>
    /// </list>
    /// Singleplayer and everything else keep the game's seed.
    /// </summary>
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

        // The game mixes this machine's revive count into the seed, which differs per player: multiplayer leaves it out.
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
