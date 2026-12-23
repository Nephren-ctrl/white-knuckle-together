using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    public static class WKTHostSuccession {
        public static bool TryPickSuccessor(Dictionary<byte, WKTPlayer> players, byte leavingHostId, out WKTPlayer? successor) {
            successor = null;
            foreach (var player in players.Values) {
                if (player.Id == leavingHostId) continue;
                if (successor == null || player.Id < successor.Id)
                    successor = player;
            }
            return successor != null;
        }
    }
}
