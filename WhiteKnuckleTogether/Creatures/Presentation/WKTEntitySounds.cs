using System.Collections.Generic;
using Steamworks.Data;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    internal sealed class WKTEntitySounds {
        private readonly WKTWorldSync m_sync;
        private readonly WKTNetwork m_network;
        private readonly Dictionary<int, Resolved> m_resolved = new();
        private readonly Dictionary<int, UT_AudioClipHandler[]> m_handlers = new();
        private readonly Dictionary<int, WKTNetIdentity> m_beside = new();
        private readonly Dictionary<string, AudioClip> m_lines = new();

        public WKTEntitySounds(WKTWorldSync sync, WKTNetwork network) {
            m_sync = sync;
            m_network = network;
        }

        public static bool BeforeSound(UT_AudioClipHandler handler, WKTEntitySoundKind kind, string sound, float volume, Vector3 position) {
            var sounds = WKTWorldSync.Instance?.Sounds;
            if (sounds == null || handler == null) return true;
            if (WKTMeleeReplay.SuppressesSound(sound) || TeethSpawnCue_Patch.IsMuting) return false;
            var localScope = WKTLocalReplayScope.IsOpen || WKTPuppetHitScope.IsOpen;
            var resolved = sounds.Resolve(handler);
            var identity = resolved.Identity;
            var replicated = identity != null && identity.Handle != 0 && identity.Entity != null;
            switch (WKTEntitySoundRules.Decide(replicated, replicated && identity!.IsPuppet, localScope)) {
                case WKTSoundRoute.Mute:
                    return false;
                case WKTSoundRoute.PlayAndSend:
                    sounds.Send(handler, identity!, resolved.Index, kind, sound, volume, position);
                    return true;
                default:
                    return true;
            }
        }

        public static void PlayLocal(UT_AudioClipHandler? handler, string sound) {
            if (handler == null) return;
            WKTLocalReplayScope.Enter();
            try {
                handler.PlaySound(sound);
            }
            finally {
                WKTLocalReplayScope.Exit();
            }
        }

        public void PlayAndSendExcept(UT_AudioClipHandler? handler, string sound, WKTPlayer? except) {
            if (handler == null) return;
            PlayLocal(handler, sound);
            SendExcept(handler, sound, except);
        }

        public void SendExcept(UT_AudioClipHandler? handler, string sound, WKTPlayer? except) {
            if (handler == null) return;
            var resolved = Resolve(handler);
            if (!m_sync.IsHost || resolved.Identity == null || !WKTEntitySoundRules.TryFind(handler.groups, sound, out var group, out var set)) return;
            SendNear(new WKTEntitySound(resolved.Identity.Handle, resolved.Index, WKTEntitySoundKind.Play, group, set), resolved.Identity.transform.position, except);
        }

        public void Register(WKTNetIdentity identity) {
            var root = GetSoundRoot(identity);
            if (root == identity.transform) return;
            foreach (var handler in root.GetComponentsInChildren<UT_AudioClipHandler>(true))
                m_beside[handler.GetInstanceID()] = identity;
        }

        public void Forget(WKTNetIdentity identity) => m_handlers.Remove(identity.GetInstanceID());

        public void Clear() {
            m_resolved.Clear();
            m_handlers.Clear();
            m_beside.Clear();
            m_lines.Clear();
        }

        public static bool BeforeBuddyLine(DEN_Buddy buddy, AudioClip? clip) {
            var sounds = WKTWorldSync.Instance?.Sounds;
            if (sounds == null || clip == null || WKTLocalReplayScope.IsOpen) return true;
            var identity = buddy.GetComponentInParent<WKTNetIdentity>();
            if (identity == null || identity.Handle == 0 || identity.Entity == null) return true;
            if (identity.IsPuppet) return false;
            var writer = sounds.m_network.BeginMessage(WKTMessageId.BuddyLine);
            writer.Put(identity.Handle);
            writer.Put(clip.name);
            if (sounds.m_sync.IsHost)
                sounds.SendNear(writer, identity.transform.position, null);
            else
                sounds.m_network.SendToHost(writer, SendType.Reliable);
            return true;
        }

        public void OnBuddyLine(WKTPlayer sender, NetDataReader reader) {
            if (!reader.TryGetUShort(out var handle) || !reader.TryGetString(out var clipName) || !m_sync.TryGetIdentity(handle, out var identity) ||
                identity!.Entity == null) return;
            if (m_sync.IsHost) {
                if (sender.IsHost || identity.Owner != sender.Id) return;
                var writer = m_network.BeginMessage(WKTMessageId.BuddyLine);
                writer.Put(handle);
                writer.Put(clipName);
                SendNear(writer, identity.transform.position, sender);
            }
            else if (!sender.IsHost) return;
            if (!identity.IsPuppet || identity.GetComponentInChildren<DEN_Buddy>() is not { } buddy || !TryFindLine(clipName, out var clip)) return;
            WKTLocalReplayScope.Enter();
            try {
                buddy.PlaySound(clip);
            }
            finally {
                WKTLocalReplayScope.Exit();
            }
        }

        private bool TryFindLine(string clipName, out AudioClip clip) {
            if (m_lines.TryGetValue(clipName, out clip) && clip != null) return true;
            foreach (var loaded in Resources.FindObjectsOfTypeAll<AudioClip>()) {
                if (loaded.name != clipName) continue;
                m_lines[clipName] = clip = loaded;
                return true;
            }
            return false;
        }

        private static Transform GetSoundRoot(WKTNetIdentity identity) {
            var own = identity.transform;
            return identity.Entity is DEN_Teeth && own.parent != null ? own.parent : own;
        }

        private Resolved Resolve(UT_AudioClipHandler handler) {
            var id = handler.GetInstanceID();
            if (m_resolved.TryGetValue(id, out var cached) && cached.Identity != null && cached.Identity.Handle != 0) return cached;
            var identity = handler.GetComponentInParent<WKTNetIdentity>(true);
            if (identity == null)
                m_beside.TryGetValue(id, out identity);
            if (identity == null || identity.Handle == 0) return default;
            var index = System.Array.IndexOf(GetHandlers(identity), handler);
            if (index < 0 || index > byte.MaxValue) return default;
            var resolved = new Resolved(identity, (byte)index);
            m_resolved[id] = resolved;
            return resolved;
        }

        private UT_AudioClipHandler[] GetHandlers(WKTNetIdentity identity) {
            var id = identity.GetInstanceID();
            if (m_handlers.TryGetValue(id, out var handlers)) return handlers;
            handlers = GetSoundRoot(identity).GetComponentsInChildren<UT_AudioClipHandler>(true);
            m_handlers[id] = handlers;
            return handlers;
        }

        private void Send(UT_AudioClipHandler handler, WKTNetIdentity identity, byte index, WKTEntitySoundKind kind, string sound, float volume, Vector3 position) {
            if (!WKTEntitySoundRules.TryFind(handler.groups, sound, out var group, out var set)) return;
            var wirePosition = kind == WKTEntitySoundKind.PlayAt ? WKTWorldOffset.ToWire(position, WKTWorldOffset.Get()) : Vector3.zero;
            var writer = m_network.BeginMessage(WKTMessageId.EntitySound);
            new WKTEntitySound(identity.Handle, index, kind, group, set, volume, wirePosition).Write(writer);
            if (m_sync.IsHost)
                SendNear(writer, identity.transform.position, null);
            else
                m_network.SendToHost(writer, SendType.Reliable);
        }

        private void SendNear(in WKTEntitySound sound, Vector3 position, WKTPlayer? except) {
            var writer = m_network.BeginMessage(WKTMessageId.EntitySound);
            sound.Write(writer);
            SendNear(writer, position, except);
        }

        private void SendNear(NetDataWriter writer, Vector3 position, WKTPlayer? except) {
            const float range_squared = WKTEntityStateSender.RELEVANCE_DISTANCE * WKTEntityStateSender.RELEVANCE_DISTANCE;
            for (var i = 0; i < WKTPlayerPositions.RemoteCount; i++) {
                var id = WKTPlayerPositions.GetRemoteId(i);
                if (except != null && except.Id == id) continue;
                if ((WKTPlayerPositions.GetRemotePosition(i) - position).sqrMagnitude > range_squared) continue;
                if (m_network.TryGetPlayer(id, out var player) && player != null)
                    m_network.SendToPlayer(player, writer, SendType.Reliable);
            }
        }

        public void OnSound(WKTPlayer sender, NetDataReader reader) {
            if (!WKTEntitySound.TryRead(reader, out var sound) || !m_sync.TryGetIdentity(sound.Handle, out var identity) || identity!.Entity == null) return;
            if (m_sync.IsHost) {
                if (sender.IsHost || identity.Owner != sender.Id) return;
                SendNear(sound, identity.transform.position, sender);
            }
            else if (!sender.IsHost) return;
            if (identity.IsPuppet)
                Play(identity, sound);
        }

        private void Play(WKTNetIdentity identity, in WKTEntitySound sound) {
            var handlers = GetHandlers(identity);
            if (sound.Handler >= handlers.Length || handlers[sound.Handler] == null) return;
            var handler = handlers[sound.Handler];
            handler.Initialize();
            var audioSet = WKTEntitySoundRules.Get(handler.groups, sound.Group, sound.Set);
            if (audioSet == null) return;
            switch (sound.Kind) {
                case WKTEntitySoundKind.Play:
                    audioSet.Play(1f);
                    break;
                case WKTEntitySoundKind.PlayVolume:
                    audioSet.Play(sound.Volume);
                    break;
                case WKTEntitySoundKind.PlayAt:
                    audioSet.PlayAtPoint(1f, WKTWorldOffset.FromWire(sound.Position, WKTWorldOffset.Get()));
                    break;
                case WKTEntitySoundKind.Stop:
                    audioSet.StopSound();
                    break;
            }
            if (sound.Kind == WKTEntitySoundKind.Play && identity.Entity is DEN_Teeth && audioSet.name == TeethSpawnCue_Patch.SPAWN_SET)
                CL_CameraControl.CalculateShake(identity.transform.position, TeethSpawnCue_Patch.SHAKE, TeethSpawnCue_Patch.SHAKE_DISTANCE);
        }

        private readonly struct Resolved {
            public readonly WKTNetIdentity? Identity;
            public readonly byte Index;

            public Resolved(WKTNetIdentity identity, byte index) {
                Identity = identity;
                Index = index;
            }
        }
    }
}
