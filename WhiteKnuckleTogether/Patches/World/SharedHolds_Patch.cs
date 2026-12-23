using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine;

namespace WhiteKnuckleTogether {
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(CL_Handhold), nameof(CL_Handhold.Interact))]
    internal sealed class HandholdInteract_Patch {
        [UsedImplicitly]
        private static void Postfix(CL_Handhold __instance, Clickable.InteractionInfo? info) {
            var sync = WKTWorldSync.Instance;
            if (sync != null && info != null && info.player != null && info.player == ENT_Player.playerObject)
                sync.OnLocalHandholdGrab(__instance);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(CL_Handhold), nameof(CL_Handhold.StopInteract))]
    internal sealed class HandholdStopInteract_Patch {
        [UsedImplicitly]
        private static void Postfix(CL_Handhold __instance, ENT_Player p) {
            var sync = WKTWorldSync.Instance;
            if (sync != null && p != null && p == ENT_Player.playerObject)
                sync.OnLocalHandholdRelease(__instance);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(HandholdModule_FlierSteering), nameof(HandholdModule_FlierSteering.LateUpdate))]
    internal sealed class FlierSteering_Patch {
        private static readonly AccessTools.FieldRef<HandholdModule, CL_Handhold> s_handhold = AccessTools.FieldRefAccess<HandholdModule, CL_Handhold>("handhold");
        private static readonly int s_hanging = Animator.StringToHash("Hanging");
        private static readonly AccessTools.FieldRef<CL_Handhold, List<ENT_Player.Hand>> s_hands = AccessTools.FieldRefAccess<CL_Handhold, List<ENT_Player.Hand>>("hands");

        [UsedImplicitly]
        private static bool Prefix(HandholdModule_FlierSteering __instance, out int __state) {
            __state = -1;
            var flier = __instance.basicFlier;
            if (WKTWorldSync.Instance == null || flier == null || flier.IsDead()) return true;
            if (!WKTWorldSync.IsPuppet(flier)) {
                __state = WKTSharedHolds.GetLocalHits(__instance);
                return true;
            }
            var handhold = s_handhold(__instance);
            var holding = handhold != null && handhold.GetHolding();
            WKTSharedHolds.RechargePuppet(__instance, holding);
            if (holding) {
                foreach (var hand in s_hands(handhold!))
                    hand.UpdateHandPosition();
            }
            if (__instance.animator != null)
                __instance.animator.SetBool(s_hanging, holding);
            return false;
        }

        [UsedImplicitly]
        private static void Postfix(HandholdModule_FlierSteering __instance, int __state) {
            var sync = WKTWorldSync.Instance;
            if (sync == null) return;
            if (__state >= 0 && WKTSharedHolds.GetLocalHits(__instance) > __state)
                sync.SharedHolds.OnLocalGameBuck(__instance);
            sync.SharedHolds.AfterFlierSteering(__instance);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch]
    internal sealed class FlierSteeringJump_Patch {
        public static IEnumerable<MethodBase> GetTargets() {
            yield return AccessTools.Method(typeof(HandholdModule_FlierSteering), nameof(HandholdModule_FlierSteering.OnJump));
            yield return AccessTools.Method(typeof(HandholdModule_FlierSteering), nameof(HandholdModule_FlierSteering.OnDoubleJump));
        }

        [UsedImplicitly]
        private static IEnumerable<MethodBase> TargetMethods() => GetTargets();

        [UsedImplicitly]
        private static bool Prefix(HandholdModule_FlierSteering __instance) {
            var sync = WKTWorldSync.Instance;
            var flier = __instance.basicFlier;
            if (sync == null || flier == null || !WKTWorldSync.IsPuppet(flier)) return true;
            sync.SharedHolds.OnPuppetJump();
            return false;
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch]
    internal sealed class PuppetPropVelocity_Patch {
        public static readonly MethodInfo SetLinearVelocity = AccessTools.PropertySetter(typeof(Rigidbody), nameof(Rigidbody.linearVelocity));
        private static readonly MethodInfo s_setVelocity = AccessTools.Method(typeof(WKTSharedHolds), nameof(WKTSharedHolds.SetVelocity));

        public static IEnumerable<MethodBase> GetTargets() {
            yield return AccessTools.Method(typeof(ENT_Player), nameof(ENT_Player.GrabPropUpdate));
            yield return AccessTools.Method(typeof(ENT_Player), "DropGrabbedProp");
        }

        [UsedImplicitly]
        private static IEnumerable<MethodBase> TargetMethods() => GetTargets();

        [UsedImplicitly]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod) {
            var result = WKTCallRewriter.RedirectCalls(instructions, SetLinearVelocity, s_setVelocity, out var count);
            if (count == 0)
                throw new InvalidOperationException($"Found no prop velocity to guard in {__originalMethod.DeclaringType?.Name}.{__originalMethod.Name}.");
            return result;
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(ENT_Player), nameof(ENT_Player.GrabPropUpdate))]
    internal sealed class PropHangLift_Patch {
        public static readonly MethodInfo PlayerAddForce = AccessTools.Method(typeof(ENT_Player), nameof(ENT_Player.AddForce), new[] { typeof(Vector3), typeof(string) });
        public static readonly MethodInfo EntityAddForce = AccessTools.Method(typeof(GameEntity), nameof(GameEntity.AddForce), new[] { typeof(Vector3), typeof(string) });
        private static readonly MethodInfo s_hangForce = AccessTools.Method(typeof(PropHangLift_Patch), nameof(AddHangForce));
        private static int s_hand;

        [UsedImplicitly]
        private static void Prefix(int hand) => s_hand = hand;

        [UsedImplicitly]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
            var result = WKTCallRewriter.RedirectCalls(instructions, PlayerAddForce, s_hangForce, out var count);
            result = WKTCallRewriter.RedirectCalls(result, EntityAddForce, s_hangForce, out var baseCount);
            if (count + baseCount != 1)
                throw new InvalidOperationException($"Expected one pull toward the held prop in ENT_Player.GrabPropUpdate, found {count + baseCount}.");
            return result;
        }

        public static void AddHangForce(GameEntity self, Vector3 force, string source) =>
            self.AddForce(WKTHoldMath.HangForce(force, IsAnchored(self)), source);

        private static bool IsAnchored(GameEntity self) {
            var sync = WKTWorldSync.Instance;
            if (sync == null || self is not ENT_Player player || player.hands == null || s_hand < 0 || s_hand >= player.hands.Length) return true;
            var prop = player.hands[s_hand]?.grabTarget;
            return prop == null || prop.stuck || !prop.TryGetComponent<WKTNetIdentity>(out var identity) || !sync.SharedHolds.IsHeldByOthers(identity);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(ENT_Player), nameof(ENT_Player.GrabPropUpdate))]
    internal sealed class SharedPropDrag_Patch {
        public static readonly MethodInfo GetLinearVelocity = AccessTools.PropertyGetter(typeof(Rigidbody), nameof(Rigidbody.linearVelocity));
        private static readonly MethodInfo s_dragVelocity = AccessTools.Method(typeof(SharedPropDrag_Patch), nameof(DragVelocity));

        [UsedImplicitly]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
            var result = WKTCallRewriter.RedirectCalls(instructions, GetLinearVelocity, s_dragVelocity, out var count);
            if (count != 1)
                throw new InvalidOperationException($"Expected one read of the held prop's speed in ENT_Player.GrabPropUpdate, found {count}.");
            return result;
        }

        public static Vector3 DragVelocity(Rigidbody body) {
            var sync = WKTWorldSync.Instance;
            if (sync == null || !body.TryGetComponent<WKTNetIdentity>(out var identity) || !sync.SharedHolds.IsHeldByOthers(identity)) return body.linearVelocity;
            return Vector3.zero;
        }
    }
}
