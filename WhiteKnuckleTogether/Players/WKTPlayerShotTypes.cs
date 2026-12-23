using System;

namespace WhiteKnuckleTogether {
    internal static class WKTPlayerShotTypes {
        public static readonly Type[] Shown = { typeof(Projectile), typeof(Projectile_Homing), typeof(Projectile_Homing_Rocket), typeof(Projectile_Boomerang) };

        public static bool IsShown(Type type) => Array.IndexOf(Shown, type) >= 0;
    }
}
