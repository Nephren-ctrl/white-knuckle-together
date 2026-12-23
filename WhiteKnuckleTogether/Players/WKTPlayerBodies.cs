using System;
using System.Collections.Generic;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;
using SendType = Steamworks.Data.SendType;

namespace WhiteKnuckleTogether {
    public readonly struct WKTPlayerBodyState {
        public const int MAX_VOICE_PERKS = 8;
        public const float MIN_SCALE_BUFF = -0.9f;
        public const float MAX_SCALE_BUFF = 4f;
        public const float MIN_WIDTH_BUFF = -0.25f;
        public const float MAX_WIDTH_BUFF = 2f;
        private const float c_buff_tolerance = 0.01f;
        public readonly byte PlayerId;
        public readonly float ScaleBuff;
        public readonly float WidthBuff;
        private readonly string[]? m_voicePerks;

        public WKTPlayerBodyState(byte playerId, float scaleBuff, float widthBuff, string[]? voicePerks) {
            PlayerId = playerId;
            ScaleBuff = scaleBuff;
            WidthBuff = widthBuff;
            m_voicePerks = voicePerks;
        }

        public IReadOnlyList<string> VoicePerks => m_voicePerks ?? Array.Empty<string>();

        public WKTPlayerBodyState WithShape(byte playerId, float scaleBuff, float widthBuff) => new(playerId, scaleBuff, widthBuff, m_voicePerks);

        public bool HasSameShape(in WKTPlayerBodyState other) =>
            Mathf.Abs(ScaleBuff - other.ScaleBuff) <= c_buff_tolerance && Mathf.Abs(WidthBuff - other.WidthBuff) <= c_buff_tolerance;

        public bool DiffersFrom(in WKTPlayerBodyState other) => !HasSameShape(other) || !HasVoicePerks(other.VoicePerks);

        public bool HasVoicePerks(IReadOnlyList<string> perkIds) {
            var own = VoicePerks;
            if (own.Count != perkIds.Count) return false;
            for (var i = 0; i < own.Count; i++)
                if (!string.Equals(own[i], perkIds[i], StringComparison.Ordinal)) return false;
            return true;
        }

        public void Write(NetDataWriter writer) {
            writer.Put(PlayerId);
            writer.Put(ScaleBuff);
            writer.Put(WidthBuff);
            var perks = VoicePerks;
            writer.Put((byte)perks.Count);
            foreach (var perk in perks)
                writer.Put(perk, WKTWire.MAX_ID_LENGTH);
        }

        public static bool TryRead(NetDataReader reader, out WKTPlayerBodyState state) {
            state = default;
            if (!reader.TryGetByte(out var playerId) || !TryGetBuff(reader, MIN_SCALE_BUFF, MAX_SCALE_BUFF, out var scale) ||
                !TryGetBuff(reader, MIN_WIDTH_BUFF, MAX_WIDTH_BUFF, out var width) || !reader.TryGetByte(out var count) || count > MAX_VOICE_PERKS) return false;
            var perks = count == 0 ? null : new string[count];
            for (var i = 0; i < count; i++) {
                if (!WKTReaderUtility.TryGetBoundedString(reader, WKTWire.MAX_ID_LENGTH, out var perk) || perk.Length == 0) return false;
                perks![i] = perk;
            }
            state = new WKTPlayerBodyState(playerId, scale, width, perks);
            return true;
        }

        private static bool TryGetBuff(NetDataReader reader, float min, float max, out float value) =>
            reader.TryGetFloat(out value) && value >= min && value <= max;
    }

    internal sealed class WKTPlayerBodies {
        private const float c_poll_interval = 0.5f;
        private const string c_scale_buff = "addPlayerScale";
        private const string c_width_buff = "addPlayerWidth";
        private readonly WKTNetwork m_network;
        private readonly Dictionary<byte, WKTPlayerBodyState> m_states = new();
        private readonly List<string> m_perkIds = new();
        private WKTPlayerBodyState m_sent;
        private bool m_sentOnce;
        private float m_nextPoll;

        public WKTPlayerBodies(WKTNetwork network) => m_network = network;

        public WKTPlayerBodyState LastSent => m_sent;

        public bool TryGet(byte playerId, out WKTPlayerBodyState state) => m_states.TryGetValue(playerId, out state);

        public void Forget(byte playerId) => m_states.Remove(playerId);

        public void Update(ENT_Player player) {
            if (m_network.LocalPlayer is not { } local || Time.unscaledTime < m_nextPoll) return;
            m_nextPoll = Time.unscaledTime + c_poll_interval;
            var buffs = player.curBuffs;
            var scale = buffs == null ? 0f : Clamp(buffs.GetBuff(c_scale_buff), WKTPlayerBodyState.MIN_SCALE_BUFF, WKTPlayerBodyState.MAX_SCALE_BUFF);
            var width = buffs == null ? 0f : Clamp(buffs.GetBuff(c_width_buff), WKTPlayerBodyState.MIN_WIDTH_BUFF, WKTPlayerBodyState.MAX_WIDTH_BUFF);
            ReadVoicePerks(player);
            var body = m_sent.HasVoicePerks(m_perkIds) ? m_sent.WithShape(local.Id, scale, width) : new WKTPlayerBodyState(local.Id, scale, width, ToArrayOrNull(m_perkIds));
            if (m_sentOnce && !body.DiffersFrom(m_sent)) return;
            m_sentOnce = true;
            m_sent = body;
            var writer = m_network.BeginMessage(WKTMessageId.PlayerBody);
            m_sent.Write(writer);
            if (m_network.Mode == NetworkMode.Host)
                m_network.Broadcast(writer, SendType.Reliable);
            else
                m_network.SendToHost(writer, SendType.Reliable);
        }

        public void OnMessage(WKTPlayer sender, NetDataReader reader) {
            if (!WKTPlayerBodyState.TryRead(reader, out var state)) return;
            if (m_network.Mode == NetworkMode.Host) {
                if (sender.IsHost || state.PlayerId != sender.Id) return;
                var relay = m_network.BeginMessage(WKTMessageId.PlayerBody);
                state.Write(relay);
                m_network.Broadcast(relay, SendType.Reliable, sender);
            }
            else if (!sender.IsHost) return;
            m_states[state.PlayerId] = state;
        }

        public void SendAll(WKTPlayer player) {
            foreach (var state in m_states.Values) {
                if (state.PlayerId == player.Id) continue;
                var writer = m_network.BeginMessage(WKTMessageId.PlayerBody);
                state.Write(writer);
                m_network.SendToPlayer(player, writer, SendType.Reliable);
            }
            if (!m_sentOnce) return;
            var own = m_network.BeginMessage(WKTMessageId.PlayerBody);
            m_sent.Write(own);
            m_network.SendToPlayer(player, own, SendType.Reliable);
        }

        private void ReadVoicePerks(ENT_Player player) {
            WKTVoiceCosmetics.GetLocalPerkVoiceIds(player, m_perkIds);
            m_perkIds.RemoveAll(id => id.Length > WKTWire.MAX_ID_LENGTH);
            if (m_perkIds.Count > WKTPlayerBodyState.MAX_VOICE_PERKS)
                m_perkIds.RemoveRange(WKTPlayerBodyState.MAX_VOICE_PERKS, m_perkIds.Count - WKTPlayerBodyState.MAX_VOICE_PERKS);
        }

        private static string[]? ToArrayOrNull(IReadOnlyList<string> ids) {
            if (ids.Count == 0) return null;
            var array = new string[ids.Count];
            for (var i = 0; i < array.Length; i++)
                array[i] = ids[i];
            return array;
        }

        private static float Clamp(float value, float min, float max) => float.IsNaN(value) ? 0f : Mathf.Clamp(value, min, max);
    }
}
