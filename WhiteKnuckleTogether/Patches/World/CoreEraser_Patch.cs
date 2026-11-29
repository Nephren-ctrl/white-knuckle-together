using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using JetBrains.Annotations;
using Random = UnityEngine.Random;

namespace WhiteKnuckleTogether {
    /// <summary>
    /// The Core's Eraser lights a random handful of its buttons at each stage. In a multiplayer run every step of a stage
    /// rolls from a state made from the Eraser's key and the stage, so every machine lights the same buttons however often a
    /// stage was started. Singleplayer keeps the plain random.
    /// </summary>
    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch]
    internal sealed class CoreEraser_Patch {
        private const string c_current_progress = "currentProgress";
        /// <summary>Made on first use: Harmony builds field accessors only under the game's runtime.</summary>
        private static AccessTools.FieldRef<Sequence_Core_Eraser, int>? s_currentProgress;
        private static readonly ulong s_salt = WKTStableHash.Of("Sequence_Core_Eraser.Progress");
        private static FieldInfo[] s_ownerChain = Array.Empty<FieldInfo>();

        [UsedImplicitly]
        private static MethodBase TargetMethod() {
            var stateMachine = FindAnimation(typeof(Sequence_Core_Eraser)) ??
                               throw new InvalidOperationException("Found no Animation coroutine in Sequence_Core_Eraser.Progress.");
            if (!WKTContentRandomTargets.TryGetOwnerChain(stateMachine, out s_ownerChain))
                throw new InvalidOperationException("The Eraser's Animation coroutine does not lead back to the Eraser.");
            if (AccessTools.Field(typeof(Sequence_Core_Eraser), c_current_progress)?.FieldType != typeof(int))
                throw new InvalidOperationException("Sequence_Core_Eraser has no int currentProgress.");
            return AccessTools.Method(stateMachine, nameof(IEnumerator.MoveNext));
        }

        [UsedImplicitly]
        private static void Prefix(object __instance, out (bool Active, Random.State Outer) __state) {
            __state = default;
            if (!WKTContentSeeding.IsActive || GetEraser(__instance) is not { } eraser || !WKTContentSeeding.TryGetKey(eraser, out var key)) return;
            s_currentProgress ??= AccessTools.FieldRefAccess<Sequence_Core_Eraser, int>(c_current_progress);
            __state = (true, Random.state);
            Random.InitState(WKTStableHash.ToSeed(WKTStableHash.Mix(WKTStableHash.Mix(key, s_salt), (uint)s_currentProgress(eraser))));
        }

        [UsedImplicitly]
        private static void Finalizer((bool Active, Random.State Outer) __state) {
            if (__state.Active)
                Random.state = __state.Outer;
        }

        private static Sequence_Core_Eraser? GetEraser(object stateMachine) {
            var current = stateMachine;
            foreach (var field in s_ownerChain) {
                current = field.GetValue(current);
                if (current == null) return null;
            }
            return current as Sequence_Core_Eraser;
        }

        /// <summary>The state machine of <c>Progress</c>'s local <c>Animation</c> coroutine, nested in its closure.</summary>
        private static Type? FindAnimation(Type container) {
            foreach (var nested in container.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)) {
                if (typeof(IEnumerator).IsAssignableFrom(nested) && nested.Name.Contains("g__Animation")) return nested;
                if (FindAnimation(nested) is { } found) return found;
            }
            return null;
        }
    }
}
