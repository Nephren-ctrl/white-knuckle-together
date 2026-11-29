using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    /// <summary>Only the host's recyclers run (see <see cref="WKTRecyclers"/>).</summary>
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(ENV_Recycler), "Update")]
    internal sealed class RecyclerUpdate_Patch {
        [UsedImplicitly]
        private static bool Prefix(ENV_Recycler __instance) => WKTWorldSync.Instance?.Recyclers.BeforeUpdate(__instance) ?? true;

        [UsedImplicitly]
        private static void Finalizer() => WKTWorldSync.Instance?.Recyclers.AfterUpdate();
    }

    /// <summary>
    /// The host's recycler just destroyed what it took and played its <c>recycleEvent</c>, which every client plays too (see
    /// <see cref="WKTHazardSync"/>). This runs right after it for items and creatures alike.
    /// </summary>
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(ENV_Recycler), "TriggerRecycleEventsFor")]
    internal sealed class RecyclerRecycle_Patch {
        [UsedImplicitly]
        private static void Prefix(ENV_Recycler __instance, ObjectTagger __0) {
            if (WKTWorldSync.Instance is { IsHost: true } sync)
                sync.Hazards.OnRecycler(__instance, WKTHazardCall.RecyclerRecycle, WKTHazardSync.RecycleTags(__instance, __0));
        }
    }

    /// <summary>
    /// The item a recycler takes is noted, so its payout reaches whoever dropped it. An item a client's amalgamator uses up,
    /// or pays to the Bazaar's trading post with, is removed by the host.
    /// </summary>
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(Item), nameof(Item.Destroy), typeof(bool))]
    internal sealed class RecycledItem_Patch {
        [UsedImplicitly]
        private static void Prefix(Item __instance) {
            var sync = WKTWorldSync.Instance;
            if (sync == null) return;
            sync.Recyclers.OnItemDestroyed(__instance);
            if (BazaarPurchase_Patch.IsTrading || BazaarSold_Patch.TakeSold(__instance)) {
                // One dropped onto the post too recently for the host to know of it is simply never sent.
                sync.CancelLocalDrop(__instance);
                sync.OnLocalConsume(__instance);
            }
            else if (AmalgamatorCraft_Patch.IsCrafting)
                sync.OnLocalConsume(__instance);
        }
    }

    /// <summary>
    /// A recycler's delayed payout (its <c>WaitToAddRoaches</c> coroutine) goes to the player whose item it took instead of
    /// always the local player. A remote payee is paid the plain count, and their machine adds their own deposit buff.
    /// </summary>
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch]
    internal sealed class RecyclerPayout_Patch {
        private static readonly MethodInfo s_addRoaches = AccessTools.Method(typeof(CL_GameManager), nameof(CL_GameManager.AddRoaches), new[] { typeof(int), typeof(bool) });
        private static readonly MethodInfo s_pay = AccessTools.Method(typeof(RecyclerPayout_Patch), nameof(Pay));
        private static readonly MethodInfo s_getBuff = AccessTools.Method(typeof(GameEntity.EntityBuff), nameof(GameEntity.EntityBuff.GetBuff), new[] { typeof(string) });
        private static readonly MethodInfo s_depositBuff = AccessTools.Method(typeof(RecyclerPayout_Patch), nameof(DepositBuff));

        public static MethodBase GetTarget() {
            foreach (var nested in typeof(ENV_Recycler).GetNestedTypes(BindingFlags.NonPublic)) {
                if (!nested.Name.Contains("WaitToAddRoaches")) continue;
                var moveNext = AccessTools.Method(nested, "MoveNext");
                if (moveNext != null) return moveNext;
            }
            throw new InvalidOperationException("ENV_Recycler's WaitToAddRoaches coroutine was not found.");
        }

        [UsedImplicitly]
        private static MethodBase TargetMethod() => GetTarget();

        [UsedImplicitly]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original) {
            var owner = FindOwnerField(original.DeclaringType!);
            var list = new List<CodeInstruction>(instructions);
            var count = 0;
            var buffs = 0;
            for (var i = 0; i < list.Count; i++) {
                var isPay = list[i].Calls(s_addRoaches);
                var isBuff = list[i].Calls(s_getBuff);
                if (!isPay && !isBuff) continue;
                // AddRoaches(amount, global) becomes Pay(amount, global, recycler), and GetBuff(id) DepositBuff(buffs, id,
                // recycler): the recycler is pushed where the call was.
                var call = list[i];
                var self = new CodeInstruction(OpCodes.Ldarg_0);
                call.MoveLabelsTo(self);
                call.MoveBlocksTo(self);
                list.Insert(i, self);
                list.Insert(i + 1, new CodeInstruction(OpCodes.Ldfld, owner));
                list[i + 2] = new CodeInstruction(OpCodes.Call, isPay ? s_pay : s_depositBuff);
                i += 2;
                if (isPay)
                    count++;
                else
                    buffs++;
            }
            if (buffs == 0) throw new InvalidOperationException("Found no deposit buff in ENV_Recycler's WaitToAddRoaches.");
            return count > 0 ? list : throw new InvalidOperationException("Found no payout to redirect in ENV_Recycler's WaitToAddRoaches.");
        }

        /// <summary>The local player's buff, or none for a payout to a remote player, whose machine adds theirs.</summary>
        private static float DepositBuff(GameEntity.EntityBuff buffs, string id, ENV_Recycler recycler) =>
            WKTWorldSync.Instance?.Recyclers is { } recyclers && recyclers.IsRemotePayout(recycler) ? 0f : buffs.GetBuff(id);

        private static FieldInfo FindOwnerField(Type coroutine) {
            foreach (var field in coroutine.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) {
                if (field.FieldType == typeof(ENV_Recycler)) return field;
            }
            throw new InvalidOperationException("ENV_Recycler's WaitToAddRoaches coroutine does not hold its recycler.");
        }

        private static void Pay(int amount, bool global, ENV_Recycler recycler) {
            var recyclers = WKTWorldSync.Instance?.Recyclers;
            if (recyclers == null)
                CL_GameManager.AddRoaches(amount, global);
            else
                recyclers.Pay(recycler, amount, global);
        }
    }
}
