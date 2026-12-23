using System;
using Steamworks.Data;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public sealed class WKTDeathSync {
        public const SendType SEND_TYPE = SendType.Reliable;
        public event Action<byte, bool>? DeathChanged;
        public event Action? RunOver;
        private readonly NetDataWriter m_writer = new();
        private readonly Action<NetDataWriter> m_sendToHost;
        private readonly Action<NetDataWriter, WKTPlayer?> m_broadcast;
        private readonly Func<byte, bool> m_isRemotePlayer;

        public WKTDeathRoster Roster { get; } = new();
        public bool IsHost { get; set; }
        public byte LocalPlayerId { get; }
        public bool IsLocalDead => Roster.IsDead(LocalPlayerId);
        public bool IsRunOver { get; private set; }

        public WKTDeathSync(bool isHost, byte localPlayerId, Func<byte, bool> isRemotePlayer, Action<NetDataWriter> sendToHost,
                            Action<NetDataWriter, WKTPlayer?> broadcast) {
            IsHost = isHost;
            LocalPlayerId = localPlayerId;
            m_isRemotePlayer = isRemotePlayer;
            m_sendToHost = sendToHost;
            m_broadcast = broadcast;
        }

        public bool SetLocalDead(bool dead) {
            if (!Roster.Set(LocalPlayerId, dead)) return false;
            DeathChanged?.Invoke(LocalPlayerId, dead);
            SendLocal();
            return true;
        }

        public void SendLocal() {
            var dead = IsLocalDead;
            if (IsHost) {
                WriteRelay(LocalPlayerId, dead);
                m_broadcast(m_writer, null);
                return;
            }
            WKTMessageDispatcher.BeginMessage(m_writer, WKTMessageId.PlayerDeath);
            m_writer.Put(dead);
            m_sendToHost(m_writer);
        }

        public bool HandlePlayerDeath(WKTPlayer sender, NetDataReader reader) {
            if (!IsHost || sender.IsHost || sender.Id == LocalPlayerId || !m_isRemotePlayer(sender.Id)) return false;
            if (!reader.TryGetBool(out var dead)) return false;
            var changed = Roster.Set(sender.Id, dead);
            WriteRelay(sender.Id, dead);
            m_broadcast(m_writer, sender);
            if (changed)
                DeathChanged?.Invoke(sender.Id, dead);
            return true;
        }

        public bool HandlePlayerDeathRelay(WKTPlayer sender, NetDataReader reader) {
            if (IsHost || !sender.IsHost) return false;
            if (!reader.TryGetByte(out var playerId) || playerId == LocalPlayerId || !m_isRemotePlayer(playerId)) return false;
            if (!reader.TryGetBool(out var dead)) return false;
            if (Roster.Set(playerId, dead))
                DeathChanged?.Invoke(playerId, dead);
            return true;
        }

        public bool HandleRunOver(WKTPlayer sender) {
            if (IsHost || !sender.IsHost) return false;
            return EndRun();
        }

        public bool TryEndRun(ReadOnlySpan<byte> playerIds, bool isAwaitingPlayers) {
            if (!IsHost || IsRunOver || isAwaitingPlayers || !Roster.AreAllDead(playerIds)) return false;
            WKTMessageDispatcher.BeginMessage(m_writer, WKTMessageId.RunOver);
            m_broadcast(m_writer, null);
            return EndRun();
        }

        public void Remove(byte playerId) {
            if (playerId != LocalPlayerId)
                Roster.Set(playerId, false);
        }

        private bool EndRun() {
            if (IsRunOver) return false;
            IsRunOver = true;
            RunOver?.Invoke();
            return true;
        }

        private void WriteRelay(byte playerId, bool dead) {
            WKTMessageDispatcher.BeginMessage(m_writer, WKTMessageId.PlayerDeathRelay);
            m_writer.Put(playerId);
            m_writer.Put(dead);
        }
    }
}
