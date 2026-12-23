using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WorldSyncTargets {
        private const BindingFlags c_declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        public static List<MethodBase> Find(string[] names, Type[]? parameterTypes = null) {
            var targets = new List<MethodBase>();
            foreach (var type in WKTGameTypes.All) {
                if (!typeof(GameEntity).IsAssignableFrom(type) || typeof(ENT_Player).IsAssignableFrom(type) || type.ContainsGenericParameters) continue;
                foreach (var method in type.GetMethods(c_declared)) {
                    if (method.IsAbstract || Array.IndexOf(names, method.Name) < 0) continue;
                    if (parameterTypes != null && !HasParameters(method, parameterTypes)) continue;
                    targets.Add(method);
                }
            }
            targets.Sort((a, b) => string.CompareOrdinal($"{a.DeclaringType!.FullName}.{a.Name}", $"{b.DeclaringType!.FullName}.{b.Name}"));
            return targets;
        }

        private static bool HasParameters(MethodInfo method, Type[] types) {
            var parameters = method.GetParameters();
            if (parameters.Length != types.Length) return false;
            for (var i = 0; i < types.Length; i++) {
                if (parameters[i].ParameterType != types[i]) return false;
            }
            return true;
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch]
    internal sealed class WorldSyncRegistration_Patch {
        public static IEnumerable<MethodBase> GetTargets() {
            yield return AccessTools.Method(typeof(GameEntity), "OnEnable");
            yield return AccessTools.Method(typeof(Item_Object), nameof(Item_Object.Start));
        }

        [UsedImplicitly]
        private static IEnumerable<MethodBase> TargetMethods() => GetTargets();

        [UsedImplicitly]
        private static void Postfix(Component __instance) => WKTWorldSync.Instance?.Register(__instance);
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch]
    internal sealed class HiddenOnEnableRegistration_Patch {
        private const BindingFlags c_declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private static readonly Type[] s_local = { typeof(DEN_EngravedDoor) };

        public static List<MethodBase> GetTargets() {
            var targets = new List<MethodBase>();
            foreach (var type in WKTGameTypes.All) {
                if (type == typeof(GameEntity) || !typeof(GameEntity).IsAssignableFrom(type) || typeof(ENT_Player).IsAssignableFrom(type) ||
                    type.ContainsGenericParameters || Array.IndexOf(s_local, type) >= 0) continue;
                var method = type.GetMethod("OnEnable", c_declared, null, Type.EmptyTypes, null);
                if (method != null && !method.IsAbstract && method.GetBaseDefinition() == method && !method.IsVirtual)
                    targets.Add(method);
            }
            targets.Sort((a, b) => string.CompareOrdinal(a.DeclaringType!.FullName, b.DeclaringType!.FullName));
            return targets;
        }

        [UsedImplicitly]
        private static IEnumerable<MethodBase> TargetMethods() => GetTargets();

        [UsedImplicitly]
        private static void Prefix(Component __instance) => WKTWorldSync.Instance?.Register(__instance);
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch]
    internal sealed class PuppetTick_Patch {
        public static readonly string[] Names = { "Update", "FixedUpdate", "LateUpdate", "TickUpdate" };
        public static readonly MethodBase BarnacleTick = AccessTools.Method(typeof(DEN_Barnacle), "LateUpdate");
        public static readonly MethodBase[] AllowedOnPuppets = {
            BarnacleTick, AccessTools.Method(typeof(DEN_Teeth), "LateUpdate"), AccessTools.Method(typeof(DEN_Hunter), "LateUpdate"),
            AccessTools.Method(typeof(DEN_Face), "LateUpdate"), AccessTools.Method(typeof(DEN_EngravedDoor), "Update"), AccessTools.Method(typeof(DEN_Pseudopod), "Update"),
            AccessTools.Method(typeof(ENV_BearTrap), "LateUpdate")
        };

        [UsedImplicitly]
        private static IEnumerable<MethodBase> TargetMethods() => WorldSyncTargets.Find(Names);

        [UsedImplicitly]
        private static bool Prefix(GameEntity __instance, MethodBase __originalMethod) =>
            !WKTWorldSync.IsPuppet(__instance) ||
            (Array.IndexOf(AllowedOnPuppets, __originalMethod) >= 0 && (__originalMethod != BarnacleTick || WKTAttackModules.HasReplicatedTongues(__instance)));
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch]
    internal sealed class PuppetDamage_Patch {
        public static readonly Type[] Parameters = { typeof(Damageable.DamageInfo) };

        [UsedImplicitly]
        private static IEnumerable<MethodBase> TargetMethods() => WorldSyncTargets.Find(new[] { nameof(GameEntity.Damage) }, Parameters);

        [UsedImplicitly]
        private static bool Prefix(GameEntity __instance, Damageable.DamageInfo __0, ref bool __result, out byte __state) {
            __state = WKTDamageCause.Current;
            if ((WKTPuppetHitScope.IsOpen || WKTSharedEffectScope.SkipsEntities(WKTWorldSync.Instance?.IsHost ?? true)) && __instance is not ENT_Player) {
                __result = false;
                return false;
            }
            if (!WKTWorldSync.TryForwardDamage(__instance, __0)) {
                if (WKTWorldSync.Instance != null) {
                    WKTDamageCause.Enter(WKTWorldSync.CauseOf(__0));
                    WKTWorldSync.OnDamagedHere(__instance, __0);
                }
                return true;
            }
            __result = false;
            return false;
        }

        [UsedImplicitly]
        private static void Finalizer(byte __state) => WKTDamageCause.Exit(__state);
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch]
    internal sealed class EntityGib_Patch {
        [UsedImplicitly]
        private static IEnumerable<MethodBase> TargetMethods() => WorldSyncTargets.Find(new[] { nameof(GameEntity.Gib) }, Type.EmptyTypes);

        [UsedImplicitly]
        private static void Prefix(GameEntity __instance) {
            if (!WKTWorldSync.AllowHostKill)
                WKTWorldSync.Instance?.OnLocalGib(__instance);
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch]
    internal sealed class EntityKill_Patch {
        public static readonly Type[] Parameters = { typeof(string), typeof(Damageable.DamageInfo) };

        [UsedImplicitly]
        private static IEnumerable<MethodBase> TargetMethods() => WorldSyncTargets.Find(new[] { nameof(GameEntity.Kill) }, Parameters);

        [UsedImplicitly]
        private static bool Prefix(GameEntity __instance) =>
            !WKTPuppetHitScope.IsOpen && (WKTWorldSync.AllowHostKill || !WKTWorldSync.IsPuppet(__instance));

        [UsedImplicitly]
        private static void Postfix(GameEntity __instance, string __0, Damageable.DamageInfo __1) => WKTWorldSync.Instance?.OnLocalKill(__instance, __0, __1);
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch]
    internal sealed class ClientSpawnerBlock_Patch {
        public static IEnumerable<MethodBase> GetTargets() {
            yield return AccessTools.Method(typeof(ENV_DenizenWaveZone), "Update");
            yield return AccessTools.Method(typeof(UT_TriggerSpawner), nameof(UT_TriggerSpawner.Spawn));
        }

        [UsedImplicitly]
        private static IEnumerable<MethodBase> TargetMethods() => GetTargets();

        [UsedImplicitly]
        private static bool Prefix() => !IsSyncedClient();

        public static bool IsSyncedClient() {
            var sync = WKTWorldSync.Instance;
            return sync != null && !sync.IsHost;
        }
    }

    [WKTCriticalPatch(WKTPatchCategory.WorldSync), HarmonyPatch(typeof(CL_GameManager.ReplaceInfo), nameof(CL_GameManager.ReplaceInfo.ShouldReplace))]
    internal sealed class ClientReplacementBlock_Patch {
        [UsedImplicitly]
        private static bool Prefix(ref bool __result) {
            if (!ClientSpawnerBlock_Patch.IsSyncedClient()) return true;
            __result = false;
            return false;
        }
    }
}
