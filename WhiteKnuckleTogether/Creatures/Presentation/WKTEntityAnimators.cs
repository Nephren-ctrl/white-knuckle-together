using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTEntityAnimators {
        private const BindingFlags c_flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private static readonly Dictionary<Type, FieldInfo?> s_fields = new();

        public static FieldInfo? GetField(Type type) {
            if (s_fields.TryGetValue(type, out var cached)) return cached;
            FieldInfo? found = null;
            for (var current = type; current != null && current != typeof(MonoBehaviour) && found == null; current = current.BaseType) {
                foreach (var field in current.GetFields(c_flags)) {
                    if (field.FieldType != typeof(Animator) || (!string.Equals(field.Name, "animator", StringComparison.OrdinalIgnoreCase) &&
                                                                !string.Equals(field.Name, "anim", StringComparison.Ordinal))) continue;
                    found = field;
                    break;
                }
            }
            s_fields[type] = found;
            return found;
        }

        public static Animator? Find(Component owner) {
            var field = GetField(owner.GetType());
            if (field != null && field.GetValue(owner) is Animator own && own != null) return own;
            return owner.GetComponentInChildren<Animator>();
        }
    }
}
