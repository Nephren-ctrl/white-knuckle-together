using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTPlayerPositions {
        private static readonly Vector3[] s_remotePositions = new Vector3[WKTLobbyConsts.MAX_PLAYERS];
        private static readonly byte[] s_remoteIds = new byte[WKTLobbyConsts.MAX_PLAYERS];
        private static readonly bool[] s_remoteDead = new bool[WKTLobbyConsts.MAX_PLAYERS];
        private static readonly bool[] s_remoteHanging = new bool[WKTLobbyConsts.MAX_PLAYERS];

        public static bool IsCoveringAllPlayers { get; set; }
        public static bool IsSharedWorld { get; set; }
        public static bool IsMeasuringLocalOnly { get; set; }
        public static int RemoteCount { get; private set; }

        public static Vector3 GetRemotePosition(int index) => s_remotePositions[index];

        public static byte GetRemoteId(int index) => s_remoteIds[index];

        public static bool TryGetRemotePosition(byte playerId, out Vector3 position) => TryGetRemote(playerId, out position, out _);

        public static bool TryGetRemote(byte playerId, out Vector3 position, out bool dead) {
            for (var i = 0; i < RemoteCount; i++) {
                if (s_remoteIds[i] != playerId) continue;
                position = s_remotePositions[i];
                dead = s_remoteDead[i];
                return true;
            }
            position = default;
            dead = false;
            return false;
        }

        public static bool IsRemoteDead(int index) => s_remoteDead[index];

        public static bool IsRemoteHanging(int index) => s_remoteHanging[index];

        public static void ClearRemotes() => RemoteCount = 0;

        public static void AddRemote(byte playerId, Vector3 position, bool dead = false, bool hanging = false) {
            if (RemoteCount == s_remotePositions.Length) return;
            s_remoteIds[RemoteCount] = playerId;
            s_remoteDead[RemoteCount] = dead;
            s_remoteHanging[RemoteCount] = hanging;
            s_remotePositions[RemoteCount++] = position;
        }

        public static void Reset() {
            IsCoveringAllPlayers = false;
            IsSharedWorld = false;
            RemoteCount = 0;
        }

        public static Vector3 Nearest(Vector3 from, Vector3 localPosition) {
            if (!IsCoveringAllPlayers) return localPosition;
            var nearest = localPosition;
            var nearestSqr = (localPosition - from).sqrMagnitude;
            for (var i = 0; i < RemoteCount; i++) {
                if (s_remoteDead[i]) continue;
                var sqr = (s_remotePositions[i] - from).sqrMagnitude;
                if (sqr >= nearestSqr) continue;
                nearestSqr = sqr;
                nearest = s_remotePositions[i];
            }
            return nearest;
        }

        public static Vector3 NearestTo(Component self) {
            var local = ENT_Player.GetPlayer().transform.position;
            return IsCoveringAllPlayers ? Nearest(self.transform.position, local) : local;
        }

        public static float DistanceToNearest(Vector3 local, Vector3 position) => Vector3.Distance(Nearest(position, local), position);

        public static float NearestDistance(CL_GameManager gameManager, Vector3 location) {
            var local = gameManager.PlayerDistance(location);
            if (!IsCoveringAllPlayers || IsMeasuringLocalOnly) return local;
            for (var i = 0; i < RemoteCount; i++) {
                if (s_remoteDead[i]) continue;
                var distance = Vector3.Distance(s_remotePositions[i], location);
                if (distance < local)
                    local = distance;
            }
            return local;
        }
    }
}
