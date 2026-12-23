using System;
using System.Collections.Generic;
using HarmonyLib;
using Steamworks.Data;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    internal sealed class WKTRopeSync {
        public const byte HOST = WKTEntityAuthority.HOST;
        public const double HANDBACK = WKTAuthoritySync.HANDBACK;
        public const double RELEASE_GRACE = 0.15;
        public const double AWAKE_AFTER_HOLD = 1.0;
        public const double KEYFRAME_INTERVAL = 2.0;
        public const double SWING_STALE = 0.25;
        public const float MOVE_THRESHOLD = 0.001f;
        public const float SPEED_THRESHOLD = 0.05f;
        private const float c_silent_speed = 1e-3f;
        private const int c_max_packet = 1100;
        private const SendType c_state_send_type = SendType.Unreliable | SendType.NoNagle;
        private static readonly AccessTools.FieldRef<CL_Handhold_Rope, ENV_Rope> s_handholdRope = AccessTools.FieldRefAccess<CL_Handhold_Rope, ENV_Rope>("rope");
        private static readonly Action<ENV_Rope> s_renderRope = AccessTools.MethodDelegate<Action<ENV_Rope>>(AccessTools.Method(typeof(ENV_Rope), "RenderRope"));
        private static readonly HashSet<string> s_unsynced = new();
        private static readonly List<ENV_Rope> s_ropeScratch = new();
        private static bool s_applyingPush;
        private static bool s_grabbing;
        private readonly WKTWorldSync m_sync;
        private readonly WKTNetwork m_network;
        private readonly WKTAuthorityTable<ulong> m_table;
        private readonly List<WKTAuthorityTable<ulong>.Change> m_changes = new();
        private readonly Dictionary<ulong, WKTSyncedRope> m_byKey = new();
        private readonly Dictionary<ENV_Rope, WKTSyncedRope> m_byRope = new();
        private readonly Dictionary<Rigidbody, WKTSyncedRope> m_byBody = new();
        private readonly List<WKTSyncedRope> m_unkeyed = new();
        private readonly Dictionary<int, ulong> m_preKeys = new();
        private readonly Dictionary<ulong, byte> m_pendingOwners = new();
        private readonly WKTSendClock m_clock = new();
        private readonly WKTRopeLink[] m_links = new WKTRopeLink[WKTRopeState.MAX_LINKS];
        private readonly Vector3[] m_nodes = new Vector3[WKTRopeCodec.MAX_NODES];

        public WKTRopeSync(WKTWorldSync sync, WKTNetwork network) {
            m_sync = sync;
            m_network = network;
            m_table = new WKTAuthorityTable<ulong>(IsEligible, WKTAuthoritySync.MIN_HOLD, WKTAuthoritySync.DAMAGE_COOLDOWN, WKTAuthoritySync.OWNER_TIMEOUT);
        }

        private byte LocalId => m_network.LocalPlayer?.Id ?? HOST;

        public static Vector3 GetVelocity(Rigidbody body) {
            var sync = WKTWorldSync.Instance;
            if (sync != null && sync.Ropes.m_byBody.TryGetValue(body, out var rope) && rope.IsPuppet) return rope.ShownVelocity;
            return body.linearVelocity;
        }

        public static void SetGrabbing(bool grabbing) => s_grabbing = grabbing;

        #region Registration

        public void Register(ENV_Rope rope) {
            if (m_byRope.ContainsKey(rope)) return;
            var nodeCount = rope.nodes.Count;
            if (nodeCount < 2 || nodeCount > WKTRopeCodec.MAX_NODES || rope.GetTargetRigidbody() == null) {
                if (s_unsynced.Add(rope.name))
                    WKT.Instance.Logger.LogWarning($"Rope {rope.name} has {nodeCount} nodes and cannot be synced. Each player sees their own.");
                return;
            }
            var entry = new WKTSyncedRope(rope, nodeCount);
            m_byRope[rope] = entry;
            m_byBody[entry.Target!] = entry;
            if (!TryKey(entry))
                m_unkeyed.Add(entry);
        }

        public void RegisterExisting() {
            foreach (var rope in UnityEngine.Object.FindObjectsByType<ENV_Rope>(FindObjectsInactive.Include, FindObjectsSortMode.None)) {
                if (rope.nodes.Count > 0)
                    Register(rope);
            }
        }

        public void PreKey(GameObject root, uint placedId) {
            root.GetComponentsInChildren(true, s_ropeScratch);
            for (var i = 0; i < s_ropeScratch.Count; i++)
                m_preKeys[s_ropeScratch[i].GetInstanceID()] = WKTPlacedRopeRegistry.GetRopeKey(placedId, i);
            s_ropeScratch.Clear();
        }

        public void Unregister(ENV_Rope rope) {
            if (!m_byRope.Remove(rope, out var entry)) return;
            m_preKeys.Remove(rope.GetInstanceID());
            if (entry.Target != null)
                m_byBody.Remove(entry.Target);
            m_unkeyed.Remove(entry);
            if (entry.Key == 0 || !m_byKey.TryGetValue(entry.Key, out var keyed) || keyed != entry) return;
            m_byKey.Remove(entry.Key);
            m_table.Forget(entry.Key);
        }

        private bool TryKey(WKTSyncedRope entry) {
            var rope = entry.Rope;
            if (!m_preKeys.Remove(rope.GetInstanceID(), out var key) && !WKTContentSeeding.TryGetKey(rope, out key)) return false;
            if (m_byKey.TryGetValue(key, out var existing) && existing.Rope != null) {
                if (s_unsynced.Add(rope.name))
                    WKT.Instance.Logger.LogWarning($"Rope {rope.name} has the same key as {existing.Rope.name} and cannot be synced.");
                return true;
            }
            entry.Key = key;
            m_byKey[key] = entry;
            if (m_pendingOwners.Remove(key, out var owner))
                entry.Owner = owner;
            return true;
        }

        private void KeyPending() {
            for (var i = m_unkeyed.Count - 1; i >= 0; i--) {
                var entry = m_unkeyed[i];
                if (entry.Rope == null || TryKey(entry))
                    m_unkeyed.RemoveAt(i);
            }
        }

        #endregion

        #region Ticks

        public void Update(double now) {
            if (m_unkeyed.Count > 0)
                KeyPending();
            foreach (var entry in m_byKey.Values) {
                if (entry.ReleaseAt <= now)
                    FinishRelease(entry, now);
                if (entry.HandbackUntil <= 0 || now < entry.HandbackUntil) continue;
                entry.HandbackUntil = 0;
                UpdatePuppet(entry);
            }
            if (!m_clock.TryAdvance(now, out var sequence)) return;
            if (m_sync.IsHost && m_table.Count > 0) {
                m_changes.Clear();
                m_table.Expire(now, m_changes);
                ApplyChanges(now);
            }
            SendStates(sequence, now);
            if (!m_sync.IsHost)
                SendSwings(now);
        }

        public bool BeforeFixedUpdate(ENV_Rope rope) {
            if (!m_byRope.TryGetValue(rope, out var entry) || CL_GameManager.gMan == null || CL_GameManager.gMan.isPaused) return true;
            var now = Time.realtimeSinceStartupAsDouble;
            if (!entry.IsPuppet) {
                if (m_sync.IsHost)
                    ApplyRemoteSwings(entry, now);
                return true;
            }
            if (entry.Buffer.TrySample(now, entry.Shown, out var velocity))
                entry.ShownVelocity = velocity;
            Show(entry);
            return false;
        }

        public bool BeforeAddVelocity(ENV_Rope rope, Vector3 push) {
            if (s_applyingPush || !m_byRope.TryGetValue(rope, out var entry) || !entry.IsPuppet) return true;
            if (s_grabbing) {
                var writer = m_network.BeginMessage(WKTMessageId.RopeForce);
                new WKTRopeForce(entry.Key, push, WKTRopeForce.FLAG_IMPULSE).Write(writer);
                m_network.SendToHost(writer, SendType.Reliable);
            }
            else {
                entry.LocalSwing = push;
                entry.LocalSwingTime = Time.realtimeSinceStartupAsDouble;
            }
            return false;
        }

        #endregion

        #region Sending

        private void SendStates(ushort sequence, double now) {
            NetDataWriter? writer = null;
            var countAt = 0;
            var count = 0;
            foreach (var entry in m_byKey.Values) {
                if (!Owns(entry) || entry.Rope == null || !entry.Rope.isActiveAndEnabled) continue;
                var velocity = Capture(entry);
                if (!IsAwake(entry, velocity, now) && now - entry.LastSent < KEYFRAME_INTERVAL) continue;
                entry.Rebuilt.CopyTo(entry.Sent, 0);
                entry.LastSent = now;
                if (writer != null && (count == byte.MaxValue || writer.Length + WKTRopeState.GetEntrySize(entry.Links.Length) > c_max_packet)) {
                    FlushStates(writer, countAt, count, null);
                    writer = null;
                }
                if (writer == null) {
                    writer = BeginStates(sequence, out countAt);
                    count = 0;
                }
                WKTRopeState.WriteEntry(writer, entry.Key, velocity, entry.Links);
                count++;
            }
            if (writer != null)
                FlushStates(writer, countAt, count, null);
        }

        private NetDataWriter BeginStates(ushort sequence, out int countAt) {
            var writer = m_network.BeginMessage(WKTMessageId.RopeStates);
            writer.Put(sequence);
            countAt = writer.Length;
            writer.Put((byte)0);
            return writer;
        }

        private void FlushStates(NetDataWriter writer, int countAt, int count, WKTPlayer? except) {
            writer.Data[countAt] = (byte)count;
            if (m_sync.IsHost)
                m_network.Broadcast(writer, c_state_send_type, except);
            else
                m_network.SendToHost(writer, c_state_send_type);
        }

        private static bool IsAwake(WKTSyncedRope entry, Vector3 velocity, double now) {
            if (entry.LocalHolding || velocity.sqrMagnitude > SPEED_THRESHOLD * SPEED_THRESHOLD || now - entry.LastHoldChange < AWAKE_AFTER_HOLD) return true;
            for (var i = 1; i < entry.NodeCount; i++) {
                if ((entry.Rebuilt[i] - entry.Sent[i]).sqrMagnitude > MOVE_THRESHOLD * MOVE_THRESHOLD) return true;
            }
            return false;
        }

        private void SendSwings(double now) {
            foreach (var entry in m_byKey.Values) {
                if (!entry.LocalHolding || !entry.IsPuppet || now - entry.LocalSwingTime >= SWING_STALE || entry.LocalSwing.sqrMagnitude <= 0f) continue;
                var writer = m_network.BeginMessage(WKTMessageId.RopeForce);
                new WKTRopeForce(entry.Key, entry.LocalSwing, 0).Write(writer);
                m_network.SendToHost(writer, c_state_send_type);
            }
        }

        private static Vector3 Capture(WKTSyncedRope entry) {
            var rope = entry.Rope;
            var ropeTransform = rope.transform;
            var anchor = ropeTransform.position;
            var inverse = Quaternion.Inverse(ropeTransform.rotation);
            var nodes = rope.nodes;
            for (var i = 0; i < entry.NodeCount; i++)
                entry.Local[i] = inverse * (nodes[i].position - anchor);
            WKTRopeCodec.Encode(entry.Local, entry.MaxLength, entry.Links, entry.Rebuilt);
            var target = entry.Target;
            return target != null && !target.isKinematic ? target.linearVelocity : entry.ShownVelocity;
        }

        private Vector3 WriteCurrent(NetDataWriter writer, WKTSyncedRope entry) {
            Vector3 velocity;
            if (m_sync.IsHost && entry.Owner != HOST && entry.HasLatest) {
                WKTRopeCodec.Encode(entry.Latest, entry.MaxLength, entry.Links, entry.Rebuilt);
                velocity = entry.LatestVelocity;
            }
            else if (!entry.IsPuppet && entry.Rope != null)
                velocity = Capture(entry);
            else {
                WKTRopeCodec.Encode(entry.Shown, entry.MaxLength, entry.Links, entry.Rebuilt);
                velocity = entry.ShownVelocity;
            }
            WKTRopeState.WriteEntry(writer, entry.Key, velocity, entry.Links);
            return velocity;
        }

        #endregion

        #region Receiving

        public void OnRopeStates(WKTPlayer sender, NetDataReader reader) {
            if (!reader.TryGetUShort(out var sequence) || !reader.TryGetByte(out var count)) return;
            var isHost = m_sync.IsHost;
            if (isHost == sender.IsHost) return;
            var now = Time.realtimeSinceStartupAsDouble;
            NetDataWriter? relay = null;
            var countAt = 0;
            var relayed = 0;
            for (var i = 0; i < count; i++) {
                if (!WKTRopeState.TryReadEntry(reader, out var key, out var velocity, m_links, out var linkCount)) break;
                m_byKey.TryGetValue(key, out var entry);
                if (isHost) {
                    if (!m_table.Heard(key, sender.Id, now)) continue;
                    relay ??= BeginStates(sequence, out countAt);
                    WKTRopeState.WriteEntry(relay, key, velocity, m_links.AsSpan(0, linkCount));
                    relayed++;
                }
                if (entry == null || entry.Rope == null || linkCount != entry.NodeCount - 1 || Owns(entry)) continue;
                var nodes = m_nodes.AsSpan(0, entry.NodeCount);
                WKTRopeCodec.Decode(m_links.AsSpan(0, linkCount), entry.MaxLength, nodes);
                entry.Buffer.Add(sequence, nodes, velocity, now);
                if (isHost) {
                    nodes.CopyTo(entry.Latest);
                    entry.LatestVelocity = velocity;
                    entry.HasLatest = true;
                }
                if (entry.HasShown) continue;
                nodes.CopyTo(entry.Shown);
                entry.ShownVelocity = velocity;
                entry.HasShown = true;
                UpdatePuppet(entry);
            }
            if (relay != null && relayed > 0)
                FlushStates(relay, countAt, relayed, sender);
        }

        public void OnRopeHold(WKTPlayer sender, NetDataReader reader) {
            if (!m_sync.IsHost || sender.IsHost || !reader.TryGetByte(out var hold) ||
                !WKTRopeState.TryReadEntry(reader, out var key, out var velocity, m_links, out var linkCount) || !m_byKey.TryGetValue(key, out var entry)) return;
            var now = Time.realtimeSinceStartupAsDouble;
            m_table.HostId = LocalId;
            if (hold == WKTRopeState.HOLD_GRABBED) {
                entry.LastHoldChange = now;
                if (m_table.Grab(key, sender.Id, now, out var owner))
                    ApplyChange(entry, owner, now);
                else
                    SendCurrent(sender, entry);
                return;
            }
            ClearRemoteSwing(entry, sender.Id);
            var wasOwner = m_table.OwnerOf(key) == sender.Id;
            if (!m_table.Release(key, sender.Id, now, out var newOwner)) return;
            entry.LastHoldChange = now;
            if (wasOwner && linkCount == entry.NodeCount - 1) {
                WKTRopeCodec.Decode(m_links.AsSpan(0, linkCount), entry.MaxLength, entry.Latest);
                entry.LatestVelocity = velocity;
                entry.HasLatest = true;
            }
            ApplyChange(entry, newOwner, now);
        }

        public void OnRopeAuthority(WKTPlayer sender, NetDataReader reader) {
            if (m_sync.IsHost || !sender.IsHost || !reader.TryGetByte(out var owner) ||
                !WKTRopeState.TryReadEntry(reader, out var key, out var velocity, m_links, out var linkCount)) return;
            if (!m_byKey.TryGetValue(key, out var entry) || entry.Rope == null) {
                if (owner == HOST)
                    m_pendingOwners.Remove(key);
                else
                    m_pendingOwners[key] = owner;
                return;
            }
            if (linkCount != entry.NodeCount - 1) return;
            var nodes = m_nodes.AsSpan(0, entry.NodeCount);
            WKTRopeCodec.Decode(m_links.AsSpan(0, linkCount), entry.MaxLength, nodes);
            Apply(entry, owner, nodes, velocity, Time.realtimeSinceStartupAsDouble);
        }

        public void OnRopeForce(WKTPlayer sender, NetDataReader reader) {
            if (!m_sync.IsHost || sender.IsHost || !WKTRopeForce.TryRead(reader, out var force) || !m_byKey.TryGetValue(force.Key, out var entry) ||
                entry.Rope == null || !m_table.IsHeldBy(force.Key, sender.Id)) return;
            if (force.IsImpulse) {
                if (!entry.IsPuppet)
                    Push(entry, force.Force);
                return;
            }
            var slots = entry.RemoteSwings;
            var free = -1;
            for (var i = 0; i < slots.Length; i++) {
                if (slots[i].Player == sender.Id && slots[i].Time > 0) {
                    free = i;
                    break;
                }
                if (free < 0 && slots[i].Time <= 0)
                    free = i;
            }
            if (free < 0) return;
            slots[free] = new WKTSyncedRope.RemoteSwing { Player = sender.Id, Force = force.Force, Time = Time.realtimeSinceStartupAsDouble };
        }

        #endregion

        #region Holds

        public void OnLocalGrab(CL_Handhold_Rope handhold) {
            var rope = s_handholdRope(handhold);
            if (rope == null || !m_byRope.TryGetValue(rope, out var entry)) return;
            entry.ReleaseAt = double.PositiveInfinity;
            if (entry.LocalHolding) return;
            var now = Time.realtimeSinceStartupAsDouble;
            entry.LocalHolding = true;
            entry.LastHoldChange = now;
            if (entry.Key != 0)
                AnnounceGrab(entry, now);
        }

        private void AnnounceGrab(WKTSyncedRope entry, double now) {
            if (m_sync.IsHost) {
                m_table.HostId = LocalId;
                if (m_table.Grab(entry.Key, LocalId, now, out var owner))
                    ApplyChange(entry, owner, now);
                return;
            }
            if (entry.Owner == HOST || entry.Owner == LocalId) {
                entry.Owner = LocalId;
                entry.HandbackUntil = 0;
                entry.Buffer.Clear();
                UpdatePuppet(entry);
            }
            SendHold(entry, WKTRopeState.HOLD_GRABBED);
        }

        public void OnLocalRelease(CL_Handhold_Rope handhold) {
            var rope = s_handholdRope(handhold);
            if (rope == null || !m_byRope.TryGetValue(rope, out var entry) || !entry.LocalHolding || IsHeldHere(rope)) return;
            entry.ReleaseAt = Time.realtimeSinceStartupAsDouble + RELEASE_GRACE;
        }

        private void FinishRelease(WKTSyncedRope entry, double now) {
            entry.ReleaseAt = double.PositiveInfinity;
            if (entry.Rope == null || IsHeldHere(entry.Rope)) return;
            entry.LocalHolding = false;
            entry.LastHoldChange = now;
            if (entry.Key == 0) return;
            if (m_sync.IsHost) {
                if (m_table.Release(entry.Key, LocalId, now, out var owner))
                    ApplyChange(entry, owner, now);
                return;
            }
            SendHold(entry, 0);
        }

        private void SendHold(WKTSyncedRope entry, byte hold) {
            var writer = m_network.BeginMessage(WKTMessageId.RopeHold);
            writer.Put(hold);
            WriteCurrent(writer, entry);
            m_network.SendToHost(writer, SendType.Reliable);
        }

        private static bool IsHeldHere(ENV_Rope rope) {
            foreach (var node in rope.nodes) {
                if (node.mesh != null && node.mesh.TryGetComponent<CL_Handhold_Rope>(out var link) && link.GetHolding()) return true;
            }
            return false;
        }

        #endregion

        #region Authority

        private void ApplyChanges(double now) {
            foreach (var change in m_changes) {
                if (m_byKey.TryGetValue(change.Handle, out var entry))
                    ApplyChange(entry, change.Owner, now);
                else
                    m_table.Forget(change.Handle);
            }
            m_changes.Clear();
        }

        private void ApplyChange(WKTSyncedRope entry, byte owner, double now) {
            var writer = m_network.BeginMessage(WKTMessageId.RopeAuthority);
            writer.Put(owner);
            var velocity = WriteCurrent(writer, entry);
            Apply(entry, owner, entry.Rebuilt, velocity, now);
            if (owner == HOST)
                entry.HasLatest = false;
            m_network.Broadcast(writer, SendType.Reliable);
        }

        private void SendCurrent(WKTPlayer player, WKTSyncedRope entry) {
            var writer = m_network.BeginMessage(WKTMessageId.RopeAuthority);
            writer.Put(m_table.OwnerOf(entry.Key));
            WriteCurrent(writer, entry);
            m_network.SendToPlayer(player, writer, SendType.Reliable);
        }

        public void SendAll(WKTPlayer player) {
            foreach (var entry in m_byKey.Values) {
                if (entry.Rope != null)
                    SendCurrent(player, entry);
            }
        }

        private void Apply(WKTSyncedRope entry, byte owner, ReadOnlySpan<Vector3> shape, Vector3 velocity, double now) {
            var wasOwner = Owns(entry);
            entry.Owner = owner;
            entry.Buffer.Clear();
            shape.CopyTo(entry.Shown);
            entry.ShownVelocity = velocity;
            entry.HasShown = true;
            if (Owns(entry))
                entry.HandbackUntil = 0;
            else if (wasOwner && !m_sync.IsHost && !entry.IsPuppet)
                entry.HandbackUntil = now + HANDBACK;
            UpdatePuppet(entry);
        }

        public void OnPlayerGone(byte playerId) {
            if (!m_sync.IsHost) return;
            var now = Time.realtimeSinceStartupAsDouble;
            foreach (var entry in m_byKey.Values)
                ClearRemoteSwing(entry, playerId);
            m_changes.Clear();
            m_table.OnPlayerGone(playerId, now, m_changes);
            ApplyChanges(now);
        }

        public void OnHostChanged() {
            m_table.Clear();
            m_table.HostId = LocalId;
            m_pendingOwners.Clear();
            var now = Time.realtimeSinceStartupAsDouble;
            foreach (var entry in m_byKey.Values) {
                if (!entry.IsPuppet && entry.Rope != null && entry.Rope.isActiveAndEnabled) {
                    entry.ShownVelocity = Capture(entry);
                    entry.Rebuilt.CopyTo(entry.Shown, 0);
                    entry.HasShown = true;
                }
                entry.Owner = HOST;
                entry.HandbackUntil = 0;
                entry.HasLatest = false;
                entry.Buffer.Clear();
                for (var i = 0; i < entry.RemoteSwings.Length; i++)
                    entry.RemoteSwings[i] = default;
                UpdatePuppet(entry);
            }
            foreach (var entry in m_byKey.Values) {
                if (entry.LocalHolding && entry.Rope != null)
                    AnnounceGrab(entry, now);
            }
        }

        private bool Owns(WKTSyncedRope entry) => entry.Owner == HOST ? m_sync.IsHost : entry.Owner == LocalId;

        private bool IsEligible(byte playerId) => m_network.TryGetPlayer(playerId, out var player) && player != null && !WKTPlayerDeaths.IsDead(playerId);

        #endregion

        #region Puppets

        private void UpdatePuppet(WKTSyncedRope entry) {
            if (entry.Rope == null) return;
            var puppet = entry.Key != 0 && entry.HasShown && entry.HandbackUntil <= 0 && !Owns(entry);
            if (puppet == entry.IsPuppet) return;
            if (puppet)
                MakePuppet(entry);
            else
                ReleasePuppet(entry);
        }

        private static void MakePuppet(WKTSyncedRope entry) {
            entry.IsPuppet = true;
            var target = entry.Target;
            if (target == null) return;
            entry.TargetWasKinematic = target.isKinematic;
            target.isKinematic = true;
        }

        private static void ReleasePuppet(WKTSyncedRope entry) {
            entry.IsPuppet = false;
            Show(entry);
            foreach (var node in entry.Rope.nodes)
                node.velocity = Vector3.zero;
            var target = entry.Target;
            if (target == null) return;
            target.isKinematic = entry.TargetWasKinematic;
            if (target.isKinematic) return;
            target.linearVelocity = entry.ShownVelocity;
            target.angularVelocity = Vector3.zero;
        }

        private static void Show(WKTSyncedRope entry) {
            var rope = entry.Rope;
            var ropeTransform = rope.transform;
            var anchor = ropeTransform.position;
            var rotation = ropeTransform.rotation;
            var nodes = rope.nodes;
            for (var i = 0; i < entry.NodeCount; i++) {
                var position = anchor + rotation * entry.Shown[i];
                var node = nodes[i];
                node.position = position;
                node.previousPosition = position;
            }
            if (rope.target != null)
                rope.target.position = nodes[entry.NodeCount - 1].position;
            s_renderRope(rope);
            var speed = entry.ShownVelocity.magnitude;
            UpdateSwingAudio(rope, rope.swingAudio01, speed, true);
            UpdateSwingAudio(rope, rope.swingAudio02, speed, false);
        }

        private static void UpdateSwingAudio(ENV_Rope rope, AudioSource? source, float speed, bool pitched) {
            if (source == null) return;
            if (speed < c_silent_speed) {
                if (source.isPlaying)
                    source.Pause();
            }
            else if (!source.isPlaying)
                source.Play();
            var level = speed * rope.swingAudioVelocityMagnitude;
            source.volume = Mathf.Clamp01(level) * rope.swingAudioVolume;
            if (pitched)
                source.pitch = Mathf.Clamp(level, rope.swingAudioPitchMin, rope.swingAudioPitchMax);
        }

        private static void ApplyRemoteSwings(WKTSyncedRope entry, double now) {
            var slots = entry.RemoteSwings;
            for (var i = 0; i < slots.Length; i++) {
                if (slots[i].Time <= 0) continue;
                if (now - slots[i].Time >= SWING_STALE) {
                    slots[i] = default;
                    continue;
                }
                Push(entry, slots[i].Force);
            }
        }

        private static void ClearRemoteSwing(WKTSyncedRope entry, byte playerId) {
            var slots = entry.RemoteSwings;
            for (var i = 0; i < slots.Length; i++) {
                if (slots[i].Player == playerId)
                    slots[i] = default;
            }
        }

        private static void Push(WKTSyncedRope entry, Vector3 push) {
            s_applyingPush = true;
            try {
                entry.Rope.AddVelocity(push);
            }
            finally {
                s_applyingPush = false;
            }
        }

        #endregion
    }
}
