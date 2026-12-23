using Steamworks.Data;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    internal sealed class WKTSharedClock {
        public const double REQUEST_INTERVAL = 2.0;
        private readonly WKTWorldSync m_sync;
        private readonly WKTNetwork m_network;
        private readonly WKTClockOffset m_gameTime = new();
        private readonly WKTClockOffset m_unscaledTime = new();
        private double m_nextRequest;

        public WKTSharedClock(WKTWorldSync sync, WKTNetwork network) {
            m_sync = sync;
            m_network = network;
        }

        public static bool IsReady => WKTWorldSync.Instance is { } sync && (sync.IsHost || sync.Clock.m_gameTime.HasOffset);

        public static float GetTime() {
            var clock = WKTWorldSync.Instance?.Clock;
            return clock == null || !clock.m_gameTime.HasOffset ? Time.time : (float)(Time.timeAsDouble + clock.m_gameTime.Offset);
        }

        public static float GetUnscaledTime() {
            var clock = WKTWorldSync.Instance?.Clock;
            return clock == null || !clock.m_unscaledTime.HasOffset ? Time.unscaledTime : (float)(Time.unscaledTimeAsDouble + clock.m_unscaledTime.Offset);
        }

        public void Update(double now) {
            if (m_sync.IsHost) return;
            var deltaTime = Time.unscaledDeltaTime;
            m_gameTime.Update(deltaTime);
            m_unscaledTime.Update(deltaTime);
            if (now < m_nextRequest) return;
            m_nextRequest = now + REQUEST_INTERVAL;
            var writer = m_network.BeginMessage(WKTMessageId.ClockSync);
            writer.Put(now);
            m_network.SendToHost(writer, SendType.Unreliable);
        }

        public void OnClockSync(WKTPlayer sender, NetDataReader reader) {
            if (!reader.TryGetDouble(out var sent)) return;
            if (m_sync.IsHost) {
                if (sender.IsHost || !m_network.TryGetPlayer(sender.Id, out var player) || player == null) return;
                var writer = m_network.BeginMessage(WKTMessageId.ClockSync);
                writer.Put(sent);
                writer.Put(Time.timeAsDouble);
                writer.Put(Time.unscaledTimeAsDouble);
                m_network.SendToPlayer(player, writer, SendType.Unreliable);
                return;
            }
            if (!sender.IsHost || !reader.TryGetDouble(out var hostTime) || !reader.TryGetDouble(out var hostUnscaledTime)) return;
            var received = Time.realtimeSinceStartupAsDouble;
            m_gameTime.AddSample(sent, received, hostTime, Time.timeAsDouble);
            m_unscaledTime.AddSample(sent, received, hostUnscaledTime, Time.unscaledTimeAsDouble);
        }

        public void Reset() {
            m_gameTime.Reset();
            m_unscaledTime.Reset();
            m_nextRequest = 0.0;
        }
    }
}
