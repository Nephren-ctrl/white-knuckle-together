using System;
using Steamworks.Data;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    internal sealed class WKTPings {
        public const ushort UNKNOWN = ushort.MaxValue;
        public const float SEND_INTERVAL = 2f;
        private readonly ushort[] m_pings = new ushort[byte.MaxValue + 1];
        private readonly WKTNetwork m_network;
        private float m_nextSend;

        public WKTPings(WKTNetwork network) {
            m_network = network;
            Clear();
        }

        public event Action? Changed;

        public ushort Get(byte playerId) => m_pings[playerId];

        public void Clear() {
            for (var i = 0; i < m_pings.Length; i++)
                m_pings[i] = UNKNOWN;
            m_nextSend = 0f;
        }

        public static string Format(ushort ping) => ping == UNKNOWN ? string.Empty : ping >= 999 ? "999+ ms" : ping + " ms";

        public static ushort Clamp(int ping) => ping < 0 ? UNKNOWN : (ushort)Math.Min(ping, UNKNOWN - 1);

        public void Update(float time) {
            if (m_network.Mode != NetworkMode.Host || time < m_nextSend) return;
            m_nextSend = time + SEND_INTERVAL;
            var writer = m_network.BeginMessage(WKTMessageId.PlayerPings);
            var count = 0;
            foreach (var player in m_network.GetPlayersEnumerable())
                count++;
            writer.Put((byte)count);
            foreach (var player in m_network.GetPlayersEnumerable()) {
                var ping = player.IsHost ? (ushort)0 : Measure(player.Connection);
                m_pings[player.Id] = ping;
                writer.Put(player.Id);
                writer.Put(ping);
            }
            m_network.Broadcast(writer, SendType.Unreliable);
            Changed?.Invoke();
        }

        private static ushort Measure(Connection connection) {
            try {
                return Clamp(connection.QuickStatus().Ping);
            }
            catch (Exception) {
                return UNKNOWN;
            }
        }

        public void OnPings(WKTPlayer sender, NetDataReader reader) {
            if (!sender.IsHost || m_network.Mode != NetworkMode.Client || !reader.TryGetByte(out var count)) return;
            for (var i = 0; i < count; i++) {
                if (!reader.TryGetByte(out var id) || !reader.TryGetUShort(out var ping)) return;
                m_pings[id] = ping;
            }
            Changed?.Invoke();
        }
    }
}
