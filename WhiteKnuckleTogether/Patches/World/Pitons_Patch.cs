using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WhiteKnuckleTogether {
    /// <summary>A piton the local player places is shared with everyone.</summary>
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(HandItem_Piton), nameof(HandItem_Piton.PitonHit))]
    internal sealed class PitonPlace_Patch {
        private static readonly MethodInfo s_hook = AccessTools.Method(typeof(PitonPlace_Patch), nameof(Instantiate));
        private static GameObject? s_placed;

        [UsedImplicitly]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
            var result = WKTCallRewriter.RedirectCalls(instructions, LocalPrefabSpawn_Patch.InstantiateAtPose, s_hook, out var count);
            if (count == 0)
                throw new InvalidOperationException("Found no piton spawn to redirect in HandItem_Piton.PitonHit.");
            return result;
        }

        /// <summary>Spawns like <c>Object.Instantiate</c>, remembering a piton (the object with a handhold) for the postfix.</summary>
        public static GameObject Instantiate(GameObject original, Vector3 position, Quaternion rotation) {
            var spawned = Object.Instantiate(original, position, rotation);
            if (spawned.TryGetComponent<CL_Handhold>(out _))
                s_placed = spawned;
            return spawned;
        }

        [UsedImplicitly]
        private static Exception? Finalizer(Exception? __exception, HandItem_Piton __instance) {
            var placed = s_placed;
            s_placed = null;
            if (__exception == null && placed != null)
                WKTWorldSync.Instance?.Pitons.OnLocalPlaced(__instance, placed);
            return __exception;
        }
    }

    /// <summary>A hammer hit on a shared piton plays out for everyone.</summary>
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(CL_Handhold), nameof(CL_Handhold.HammerIn))]
    internal sealed class PitonHammer_Patch {
        [UsedImplicitly]
        private static void Postfix(CL_Handhold __instance, float amount) => WKTWorldSync.Instance?.Pitons.OnLocalHammer(__instance, amount);
    }

    /// <summary>
    /// A shared piton the local player takes back out of the wall is gone for everyone. Any other world handhold that gives
    /// an item once (the gantry's fuel cells) gives it to whoever reaches the host first (see <see cref="WKTHazardSync"/>).
    /// </summary>
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(HandholdModule_GrantItemOnRelease), nameof(HandholdModule_GrantItemOnRelease.GiveItem))]
    internal sealed class PitonTake_Patch {
        private static readonly AccessTools.FieldRef<HandholdModule, CL_Handhold> s_handhold = AccessTools.FieldRefAccess<HandholdModule, CL_Handhold>("handhold");
        private static readonly AccessTools.FieldRef<HandholdModule_GrantItemOnRelease, bool> s_released =
            AccessTools.FieldRefAccess<HandholdModule_GrantItemOnRelease, bool>("hasReleased");
        private static readonly AccessTools.FieldRef<HandholdModule_GrantItemOnRelease, bool> s_destroyed =
            AccessTools.FieldRefAccess<HandholdModule_GrantItemOnRelease, bool>("hasDestroyed");
        private static readonly AccessTools.FieldRef<HandholdModule_GrantItemOnRelease, float> s_startTime =
            AccessTools.FieldRefAccess<HandholdModule_GrantItemOnRelease, float>("startTime");

        [UsedImplicitly]
        private static bool Prefix(HandholdModule_GrantItemOnRelease __instance, ENT_Player p, ENT_Player.Hand hand, out CL_Handhold? __state) {
            __state = null;
            var sync = WKTWorldSync.Instance;
            // Refused after the take was claimed or shared, nobody would get the item.
            if (sync == null || s_released(__instance) || s_destroyed(__instance) || !PassesTheGamesChecks(__instance, p, hand)) return true;
            var handhold = s_handhold(__instance);
            if (handhold == null) return true;
            if (handhold.TryGetComponent<WKTPlacedPiton>(out var marker)) {
                if (__instance.destroyOnRelease)
                    marker.Taken = true;
                return true;
            }
            if (!WKTHazardSync.GivesOnce(__instance)) return true;
            if (!sync.Hazards.BeforeGiveItem(__instance, handhold, p, hand)) return false;
            // The host tells everyone it took it; a client's take was told by the host as it said so.
            if (sync.IsHost)
                __state = handhold;
            return true;
        }

        /// <summary>What <c>GiveItem</c> checks before giving anything: grip stamina, time held, and every perk allowing it.</summary>
        private static bool PassesTheGamesChecks(HandholdModule_GrantItemOnRelease grant, ENT_Player player, ENT_Player.Hand hand) {
            if (hand.GetGripStrength() <= grant.minimumStamina || (grant.minimumTime > 0f && Time.time - s_startTime(grant) < grant.minimumTime)) return false;
            if (player.perks == null || grant.itemAsset == null) return true;
            var tagger = grant.itemAsset.GetTagger();
            foreach (var perk in player.perks) {
                if (perk != null && !perk.AllowInteraction(tagger, hand, out _))
                    return false;
            }
            return true;
        }

        [UsedImplicitly]
        private static void Postfix(CL_Handhold? __state) {
            if (__state != null)
                WKTWorldSync.Instance?.Hazards.OnHandholdTaken(__state);
        }
    }
}
