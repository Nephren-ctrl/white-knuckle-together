using System;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTAmbientMotion {
        public static readonly Type[] FarVisibleTypes = { typeof(DEN_PathSteerer), typeof(DEN_Strider) };

        public static bool IsFarVisible(Type type) {
            foreach (var farVisible in FarVisibleTypes) {
                if (farVisible.IsAssignableFrom(type)) return true;
            }
            return false;
        }

        public static bool IsSelfDriven(GameObject ownerObject) => ownerObject.TryGetComponent<UT_Wiggle>(out var wiggle) && wiggle.enabled;
    }
}
