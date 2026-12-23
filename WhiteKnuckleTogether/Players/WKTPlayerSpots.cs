using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTPlayerSpots {
        public const float RADIUS = 1f;

        public static Vector3 Offset(int slot) {
            var angle = slot * (360f / WKTLobbyConsts.MAX_PLAYERS) * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * RADIUS;
        }
    }
}
