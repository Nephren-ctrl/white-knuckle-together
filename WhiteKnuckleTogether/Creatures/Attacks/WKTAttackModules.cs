using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTAttackModules {
        private const BindingFlags c_fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        public static readonly Type[] ContactAttackTypes = { typeof(DEN_Drone), typeof(DEN_Bloodbug), typeof(DEN_BasicFlier) };
        private static readonly Dictionary<Type, FieldInfo?> s_moduleFields = new();

        public static bool TryGet(Component? owner, out DenizenAttackModule_Basic? module) {
            module = null;
            if (owner == null) return false;
            var field = GetField(owner.GetType());
            module = field?.GetValue(owner) as DenizenAttackModule_Basic;
            return module != null;
        }

        public static FieldInfo? GetField(Type type) {
            if (s_moduleFields.TryGetValue(type, out var cached)) return cached;
            FieldInfo? found = null;
            for (var current = type; current != null && current != typeof(MonoBehaviour) && found == null; current = current.BaseType) {
                foreach (var field in current.GetFields(c_fields)) {
                    if (!typeof(DenizenAttackModule).IsAssignableFrom(field.FieldType)) continue;
                    found = field;
                    break;
                }
            }
            s_moduleFields[type] = found;
            return found;
        }

        public static bool IsContactAttacker(Type type) => Array.IndexOf(ContactAttackTypes, type) >= 0;

        public static bool IsClientDecided(Component? attacker) =>
            attacker is not DEN_Turret &&
            (attacker is DEN_Hunter || HasReplicatedTongues(attacker) || (attacker != null && IsContactAttacker(attacker.GetType())) || TryGet(attacker, out _));

        public static bool HasReplicatedTongues(Component? entity) =>
            entity is DEN_Barnacle barnacle && barnacle.tongueInterface is Barnacle_Tongue_Interface_Module_Basic;
    }
}
