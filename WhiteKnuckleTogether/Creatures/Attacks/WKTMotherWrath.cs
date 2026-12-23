using System.Collections;
using System.Collections.Generic;
using Steamworks.Data;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    internal sealed class WKTMotherWrath {
        public const byte NOBODY = WKTDamageCause.NOBODY;
        public const int MAX_LINE_LENGTH = 512;
        private const float c_glare_seconds = 10f;
        private readonly WKTWorldSync m_sync;
        private readonly WKTNetwork m_network;
        private readonly Dictionary<int, byte> m_culprits = new();

        public WKTMotherWrath(WKTWorldSync sync, WKTNetwork network) {
            m_sync = sync;
            m_network = network;
        }

        public static byte ChooseCulprit(byte cause, byte caller) => cause != NOBODY ? cause : caller;

        private byte LocalId => m_network.LocalPlayer?.Id ?? NOBODY;

        public void Clear() => m_culprits.Clear();

        public bool BeforeEnrage(DEN_Mother mother, bool crush) {
            if (!mother.TryGetComponent<WKTNetIdentity>(out var identity) || identity.Handle == 0) return true;
            var culprit = ChooseCulprit(WKTDamageCause.Current, LocalId);
            if (!m_sync.IsHost) {
                if (!identity.IsPuppet) return true;
                var writer = m_network.BeginMessage(WKTMessageId.MotherEnrage);
                writer.Put(identity.Handle);
                writer.Put(crush);
                writer.Put(culprit);
                m_network.SendToHost(writer, SendType.Reliable);
                return false;
            }
            if (!crush || mother.angry || mother.focused || !mother.canAnger) return true;
            m_culprits[mother.GetInstanceID()] = culprit;
            if (culprit == LocalId)
                Glare(mother);
            else if (m_network.TryGetPlayer(culprit, out var player) && player != null) {
                var writer = m_network.BeginMessage(WKTMessageId.MotherGlare);
                writer.Put(identity.Handle);
                m_network.SendToPlayer(player, writer, SendType.Reliable);
            }
            return true;
        }

        public void OnGlare(WKTPlayer sender, NetDataReader reader) {
            if (m_sync.IsHost || !sender.IsHost || !reader.TryGetUShort(out var handle) || !m_sync.TryGetIdentity(handle, out var identity) ||
                identity!.Entity is not DEN_Mother mother) return;
            Glare(mother);
        }

        private static void Glare(DEN_Mother mother) {
            var anger = mother.angerEvent;
            for (var i = 0; i < anger.GetPersistentEventCount(); i++) {
                if (anger.GetPersistentTarget(i) is not UT_ForceCameraLookAt lookAt || lookAt == null || !lookAt.isActiveAndEnabled) continue;
                lookAt.SetActive(true);
                lookAt.StartCoroutine(EndGlare(lookAt));
            }
        }

        private static IEnumerator EndGlare(UT_ForceCameraLookAt lookAt) {
            yield return new WaitForSeconds(c_glare_seconds);
            lookAt.SetActive(false);
        }

        public void OnEnrage(WKTPlayer sender, NetDataReader reader) {
            if (!m_sync.IsHost || sender.IsHost || !reader.TryGetUShort(out var handle) || !reader.TryGetBool(out var crush) ||
                !reader.TryGetByte(out var culprit) || !m_sync.TryGetIdentity(handle, out var identity) || identity!.Entity is not DEN_Mother mother) return;
            if (!m_network.TryGetPlayer(culprit, out _))
                culprit = sender.Id;
            var previous = WKTDamageCause.Enter(culprit);
            try {
                mother.Enrage(crush);
            }
            finally {
                WKTDamageCause.Exit(previous);
            }
        }

        public bool BeforeKillPlayer(DEN_Mother mother) {
            if (!m_sync.IsHost) return false;
            if (!m_culprits.Remove(mother.GetInstanceID(), out var culprit) || culprit == NOBODY || culprit == LocalId) return true;
            WKTTargets.SendEffect(culprit, WKTTargets.KillEffect("mother", null, mother.transform.position));
            return false;
        }

        public bool BeforeLine(DEN_Mother mother, string? line) {
            if (!m_sync.IsHost) return true;
            if (WKTMotherTrades.IsTrading(mother) && mother.TryGetComponent<WKTNetIdentity>(out var trading) && trading.Handle != 0) {
                var broadcast = m_network.BeginMessage(WKTMessageId.MotherLine);
                broadcast.Put(trading.Handle);
                broadcast.Put(line ?? string.Empty, MAX_LINE_LENGTH);
                m_network.Broadcast(broadcast, SendType.Reliable);
                return true;
            }
            if (!m_culprits.TryGetValue(mother.GetInstanceID(), out var culprit) || culprit == NOBODY || culprit == LocalId) return true;
            if (!mother.TryGetComponent<WKTNetIdentity>(out var identity) || identity.Handle == 0 ||
                !m_network.TryGetPlayer(culprit, out var player) || player == null) return true;
            var writer = m_network.BeginMessage(WKTMessageId.MotherLine);
            writer.Put(identity.Handle);
            writer.Put(line ?? string.Empty, MAX_LINE_LENGTH);
            m_network.SendToPlayer(player, writer, SendType.Reliable);
            return false;
        }

        public void OnLine(WKTPlayer sender, NetDataReader reader) {
            if (m_sync.IsHost || !sender.IsHost || !reader.TryGetUShort(out var handle) ||
                !WKTReaderUtility.TryGetBoundedString(reader, MAX_LINE_LENGTH, out var line) || !m_sync.TryGetIdentity(handle, out var identity) ||
                identity!.Entity is not DEN_Mother { psychicCommunicator: { } communicator }) return;
            communicator.PlayString(line);
        }
    }
}
