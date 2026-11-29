using System;

namespace WhiteKnuckleTogether {
    /// <summary>
    /// Which projectile types other players see a cosmetic copy of. Return rebar is left out: a plain copy would let the watching
    /// player recall someone else's rebar into their own bag, so <see cref="WKTReturnRebarSync"/> shares it instead. Grapples
    /// are left out: their tether needs the shooter. A boomerang's copy (thrown scissors) flies back to its thrower as shown
    /// here and vanishes (see <see cref="WKTPlayerShots.BeforeBoomerangReturn"/>).
    /// </summary>
    internal static class WKTPlayerShotTypes {
        public static readonly Type[] Shown = { typeof(Projectile), typeof(Projectile_Homing), typeof(Projectile_Homing_Rocket), typeof(Projectile_Boomerang) };

        public static bool IsShown(Type type) => Array.IndexOf(Shown, type) >= 0;
    }
}
