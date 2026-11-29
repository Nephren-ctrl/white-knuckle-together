using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    /// <summary>A client's managers never move walls in levels: they follow the host's (see <see cref="WKTDeathwalls"/>).</summary>
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(DEN_DeathwallManager), "Update")]
    internal sealed class DeathwallManagerUpdate_Patch {
        [UsedImplicitly]
        private static bool Prefix(DEN_DeathwallManager __instance) => WKTDeathwalls.BeforeManagerUpdate(__instance);
    }

    /// <summary>A wall already running is not started again in a multiplayer run (see <see cref="WKTDeathwalls"/>).</summary>
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(DEN_DeathwallManager), "StartDeathwall")]
    internal sealed class DeathwallStartOnce_Patch {
        [UsedImplicitly]
        private static bool Prefix(DEN_DeathwallManager __instance, DEN_Deathwall deathwall) => WKTDeathwalls.BeforeStart(__instance, deathwall);
    }

    /// <summary>Every started wall in a level is followed (client) or sent (host) (see <see cref="WKTDeathwalls"/>).</summary>
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(DEN_Deathwall), nameof(DEN_Deathwall.OnDeathwallStart))]
    internal sealed class DeathwallStarted_Patch {
        [UsedImplicitly]
        private static void Postfix(DEN_Deathwall __instance) => WKTDeathwalls.OnStarted(__instance);
    }

    /// <summary>
    /// The host's walls catch up toward, slow down near, and are held back by the mass resist of whoever is furthest back
    /// rather than the host's own player (see <see cref="WKTDeathwalls.ChasedLevel"/>, <see cref="WKTDeathwalls.ChasedPoint"/>
    /// and <see cref="WKTDeathwalls.ChasedBuff"/>).
    /// </summary>
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(DEN_DeathwallManager), "UpdateDeathwallsInLevel")]
    internal sealed class DeathwallChase_Patch {
        private static readonly FieldInfo s_currentLevel = AccessTools.Field(typeof(WorldLoader.BranchInfo), nameof(WorldLoader.BranchInfo.currentLevel));
        private static readonly MethodInfo s_chasedLevel = AccessTools.Method(typeof(WKTDeathwalls), nameof(WKTDeathwalls.ChasedLevel));
        private static readonly MethodInfo s_chasedPoint = AccessTools.Method(typeof(WKTDeathwalls), nameof(WKTDeathwalls.ChasedPoint));
        private static readonly MethodInfo s_getBuff = AccessTools.Method(typeof(GameEntity.EntityBuff), nameof(GameEntity.EntityBuff.GetBuff), new[] { typeof(string) });
        private static readonly MethodInfo s_chasedBuff = AccessTools.Method(typeof(WKTDeathwalls), nameof(WKTDeathwalls.ChasedBuff));

        [UsedImplicitly]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
            var list = new List<CodeInstruction>(instructions);
            var levelIndex = list.FindIndex(i => i.opcode == OpCodes.Ldfld && Equals(i.operand, s_currentLevel));
            if (levelIndex < 0) throw new InvalidOperationException("Found no current level read in DEN_DeathwallManager.UpdateDeathwallsInLevel.");
            // The player's spot is the last value stored before it: Vector3 point = player != null ? player.transform.position : NaN.
            var pointIndex = list.FindLastIndex(levelIndex, IsStore);
            if (pointIndex < 0) throw new InvalidOperationException("Found no player spot in DEN_DeathwallManager.UpdateDeathwallsInLevel.");
            list[levelIndex] = new CodeInstruction(OpCodes.Call, s_chasedLevel).MoveLabelsFrom(list[levelIndex]);
            var store = list[pointIndex];
            list.InsertRange(pointIndex + 1, new[] { LoadOf(store), new CodeInstruction(OpCodes.Call, s_chasedPoint), new CodeInstruction(store.opcode, store.operand) });
            var buffs = 0;
            for (var i = 0; i < list.Count; i++) {
                if (!list[i].Calls(s_getBuff)) continue;
                list[i] = new CodeInstruction(OpCodes.Call, s_chasedBuff).MoveLabelsFrom(list[i]);
                buffs++;
            }
            if (buffs == 0) throw new InvalidOperationException("Found no buff read in DEN_DeathwallManager.UpdateDeathwallsInLevel.");
            return list;
        }

        private static bool IsStore(CodeInstruction instruction) {
            var opcode = instruction.opcode;
            return opcode == OpCodes.Stloc_0 || opcode == OpCodes.Stloc_1 || opcode == OpCodes.Stloc_2 || opcode == OpCodes.Stloc_3 || opcode == OpCodes.Stloc_S ||
                   opcode == OpCodes.Stloc;
        }

        /// <summary>The load of the local <paramref name="store"/> stores to.</summary>
        private static CodeInstruction LoadOf(CodeInstruction store) {
            var opcode = store.opcode;
            if (opcode == OpCodes.Stloc_0) return new CodeInstruction(OpCodes.Ldloc_0);
            if (opcode == OpCodes.Stloc_1) return new CodeInstruction(OpCodes.Ldloc_1);
            if (opcode == OpCodes.Stloc_2) return new CodeInstruction(OpCodes.Ldloc_2);
            if (opcode == OpCodes.Stloc_3) return new CodeInstruction(OpCodes.Ldloc_3);
            return new CodeInstruction(opcode == OpCodes.Stloc_S ? OpCodes.Ldloc_S : OpCodes.Ldloc, store.operand);
        }
    }
}
