using System;
using Steamworks.Data;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public sealed class WKTPlayerStateSync {
        public const SendType SEND_TYPE = SendType.Unreliable | SendType.NoNagle;
        private readonly WKTSnapshotBuffer?[] m_buffers = new WKTSnapshotBuffer?[byte.MaxValue + 1];
        private readonly NetDataWriter m_writer = new();
        private readonly WKTSendClock m_clock = new();
        private readonly Action<NetDataWriter> m_sendToHost;
        private readonly Action<NetDataWriter, WKTPlayer?> m_broadcast;
        private readonly Func<byte, bool> m_isRemotePlayer;

        public bool IsHost { get; set; }
        public byte LocalPlayerId { get; }

        public WKTPlayerStateSync(bool isHost, byte localPlayerId, Func<byte, bool> isRemotePlayer,
                                  Action<NetDataWriter> sendToHost, Action<NetDataWriter, WKTPlayer?> broadcast) {
            IsHost = isHost;
            LocalPlayerId = localPlayerId;
            m_isRemotePlayer = isRemotePlayer;
            m_sendToHost = sendToHost;
            m_broadcast = broadcast;
        }

        public bool TrySendLocal(double realtime, in WKTPlayerPose pose) {
            if (!m_clock.TryAdvance(realtime, out var sequence)) return false;
            var state = new WKTPlayerState(sequence, pose);
            if (IsHost) {
                WriteRelay(LocalPlayerId, state);
                m_broadcast(m_writer, null);
            } else {
                WKTMessageDispatcher.BeginMessage(m_writer, WKTMessageId.PlayerState);
                state.Write(m_writer);
                m_sendToHost(m_writer);
            }
            return true;
        }

        public bool HandlePlayerState(WKTPlayer sender, NetDataReader reader, double receiveTime) {
            if (!IsHost || sender.IsHost || sender.Id == LocalPlayerId || !m_isRemotePlayer(sender.Id)) return false;
            if (!WKTPlayerState.TryRead(reader, out var state)) return false;
            if (!GetOrCreateBuffer(sender.Id).Add(state, receiveTime)) return false;
            WriteRelay(sender.Id, state);
            m_broadcast(m_writer, sender);
            return true;
        }

        public bool HandlePlayerStateRelay(WKTPlayer sender, NetDataReader reader, double receiveTime) {
            if (IsHost || !sender.IsHost) return false;
            if (!reader.TryGetByte(out var playerId) || playerId == LocalPlayerId || !m_isRemotePlayer(playerId)) return false;
            if (!WKTPlayerState.TryRead(reader, out var state)) return false;
            return GetOrCreateBuffer(playerId).Add(state, receiveTime);
        }

        public bool TrySample(byte playerId, double now, out WKTPlayerPose pose) {
            var buffer = m_buffers[playerId];
            if (buffer != null) return buffer.TrySample(now, out pose);
            pose = default;
            return false;
        }

        public bool HasState(byte playerId) => m_buffers[playerId]?.Count > 0;

        public void Remove(byte playerId) => m_buffers[playerId]?.Clear();

        private void WriteRelay(byte playerId, in WKTPlayerState state) {
            WKTMessageDispatcher.BeginMessage(m_writer, WKTMessageId.PlayerStateRelay);
            m_writer.Put(playerId);
            state.Write(m_writer);
        }

        private WKTSnapshotBuffer GetOrCreateBuffer(byte playerId) => m_buffers[playerId] ??= new WKTSnapshotBuffer();
    }
}
