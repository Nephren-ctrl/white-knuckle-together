using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTWorldOffset {
        public static float Get(CL_GameManager gameManager) => -gameManager.GetCorrectedPosition(Vector3.zero).y;

        public static float Get() {
            var gameManager = CL_GameManager.gMan;
            return gameManager == null ? 0f : Get(gameManager);
        }

        public static Vector3 ToWire(Vector3 position, float offset) => new(position.x, position.y - offset, position.z);

        public static Vector3 FromWire(Vector3 position, float offset) => new(position.x, position.y + offset, position.z);
    }
}
