using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    public sealed class WKTReconnectRoster {
        private readonly Dictionary<ulong, WKTPlayer> m_players = new();
        private float m_deadline;

        public int Count => m_players.Count;
        public Dictionary<ulong, WKTPlayer>.ValueCollection Players => m_players.Values;

        public void Add(WKTPlayer player, float deadline) {
            m_players[player.friend.Id.Value] = player;
            m_deadline = deadline;
        }

        public bool Contains(ulong steamId) => m_players.ContainsKey(steamId);

        public bool TryClaim(ulong steamId, out WKTPlayer player) => m_players.Remove(steamId, out player);

        public void CollectExpired(float time, List<WKTPlayer> expired) {
            if (m_players.Count == 0 || time < m_deadline) return;
            expired.AddRange(m_players.Values);
            m_players.Clear();
        }
    }
}
