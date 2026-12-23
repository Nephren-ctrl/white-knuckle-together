using HarmonyLib;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTSwimmers {
        private static readonly AccessTools.FieldRef<DEN_SimpleSwimmer, UT_SwimZone?> s_zone = AccessTools.FieldRefAccess<DEN_SimpleSwimmer, UT_SwimZone?>("startingSwimZone");

        public static void EnsureZone(DEN_SimpleSwimmer swimmer) {
            if (s_zone(swimmer) == null)
                s_zone(swimmer) = UT_SwimZone.GetTargetSwimZone(swimmer.transform.position);
        }

        public static bool MayDieForNoWater() => WKTWorldSync.Instance is not { IsHost: false };

        public static bool MayEngage(GameEntity? entity, Vector3 position) {
            if (entity is not DEN_SimpleSwimmer { canTargetOutsideOfWater: false } swimmer) return true;
            var zone = s_zone(swimmer);
            return zone == null || zone.IsPositionInSwimZone(position);
        }
    }
}
