using System;
using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    internal static class WKTEngagementKinds {
        private static readonly Type[] s_excluded = { typeof(DEN_Turret), typeof(DEN_Barnacle_Zombie) };
        private static readonly Dictionary<Type, WKTEngagementKind> s_kinds = new();

        public static WKTEngagementKind Of(Type type) {
            if (s_kinds.TryGetValue(type, out var kind)) return kind;
            kind = Classify(type);
            s_kinds[type] = kind;
            return kind;
        }

        private static WKTEngagementKind Classify(Type type) {
            foreach (var excluded in s_excluded) {
                if (excluded.IsAssignableFrom(type)) return WKTEngagementKind.None;
            }
            if (typeof(DEN_BasicDenizen).IsAssignableFrom(type) || typeof(DEN_BasicNavigator).IsAssignableFrom(type) ||
                typeof(DEN_BasicFlier).IsAssignableFrom(type)) return WKTEngagementKind.TargetComponent;
            if (typeof(DEN_Bloodbug).IsAssignableFrom(type)) return WKTEngagementKind.Bloodbug;
            return typeof(DEN_Drone).IsAssignableFrom(type) ? WKTEngagementKind.Drone : WKTEngagementKind.None;
        }
    }

    internal enum WKTEngagementKind : byte {
        None,
        TargetComponent,
        Bloodbug,
        Drone
    }
}
