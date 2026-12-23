using System;
using System.Collections.Generic;
using Steamworks.Data;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    internal sealed class WKTAuthoritySync {
        public const byte HOST = WKTEntityAuthority.HOST;
        public const byte NOBODY = WKTEntityAuthority.NOBODY;
        public const double MIN_HOLD = 1.5;
        public const double DAMAGE_COOLDOWN = 0.5;
        public const double OWNER_TIMEOUT = 3.0;
        public const double HANDBACK = 0.35;
        public const float TAKEOVER_KEEP_DISTANCE = 3f;
        private const SendType c_state_send_type = SendType.Unreliable | SendType.NoNagle;
        private readonly WKTWorldSync m_sync;
        private readonly WKTNetwork m_network;
        private readonly WKTAuthorityTable<ushort> m_table;
        private readonly List<WKTAuthorityTable<ushort>.Change> m_changes = new();
        private readonly HashSet<ushort> m_owned = new();
        private readonly Dictionary<ushort, double> m_handbacks = new();
        private readonly Dictionary<ushort, byte> m_pendingOwners = new();
        private readonly Dictionary<ushort, OwnerState> m_latest = new();
        private readonly WKTEntityStateSender m_ownerSender = new(true);
        private readonly WKTSendClock m_ownerClock = new();
        private readonly float[] m_animatorValues = new float[WKTEntityState.MAX_ANIMATOR_VALUES];
        private readonly int[] m_animatorStates = new int[WKTEntityState.MAX_ANIMATOR_LAYERS];
        private readonly List<ushort> m_handleScratch = new();
        private readonly Func<NetDataWriter> m_beginOwnerPacket;
        private readonly Action<NetDataWriter> m_sendOwnerPacket;
        private readonly Action<byte, bool> m_onDeathChanged;
        private WKTDeathSync? m_deaths;

        public WKTAuthoritySync(WKTWorldSync sync, WKTNetwork network) {
            m_sync = sync;
            m_network = network;
            m_table = new WKTAuthorityTable<ushort>(IsEligible, MIN_HOLD, DAMAGE_COOLDOWN, OWNER_TIMEOUT);
            m_beginOwnerPacket = () => m_network.BeginMessage(WKTMessageId.OwnerStates);
            m_sendOwnerPacket = writer => m_network.SendToHost(writer, c_state_send_type);
            m_onDeathChanged = OnDeathChanged;
        }

        private byte LocalId => m_network.LocalPlayer?.Id ?? HOST;

        public bool SimulatesHere(WKTNetIdentity identity) =>
            identity.Owner == HOST ? m_sync.IsHost : identity.Owner == LocalId || m_handbacks.ContainsKey(identity.Handle);

        public bool IsOwnedHere(ushort handle) => m_owned.Contains(handle);

        public bool TryGetLatest(ushort handle, out OwnerState state) => m_latest.TryGetValue(handle, out state);

        public void Dispose() {
            if (m_deaths != null)
                m_deaths.DeathChanged -= m_onDeathChanged;
            m_deaths = null;
        }

        #region Ticks

        public void HostTick(double now) {
            WatchDeaths();
            m_table.HostId = LocalId;
            if (m_table.Count > 0) {
                m_changes.Clear();
                m_table.Expire(now, m_changes);
                ApplyChanges(m_changes, now);
            }
            foreach (var identity in m_sync.HostIdentities) {
                if (identity == null || identity.Entity == null || identity.Entity.dead || !identity.gameObject.activeInHierarchy ||
                    !WKTEngagement.Supports(identity.Entity)) continue;
                PollEngagement(identity, now);
            }
        }

        public void ClientTick(double now) {
            WatchDeaths();
            if (m_handbacks.Count > 0) {
                m_handleScratch.Clear();
                foreach (var pair in m_handbacks) {
                    if (now >= pair.Value)
                        m_handleScratch.Add(pair.Key);
                }
                foreach (var handle in m_handleScratch) {
                    m_handbacks.Remove(handle);
                    if (m_sync.TryGetIdentity(handle, out var identity) && !SimulatesHere(identity!))
                        WKTWorldSync.MakePuppet(identity!);
                }
            }
            if (m_owned.Count == 0 || !m_ownerClock.TryAdvance(now, out var sequence)) return;
            var offset = WKTWorldOffset.Get();
            var localId = LocalId;
            m_ownerSender.BeginTick();
            foreach (var handle in m_owned) {
                if (!m_sync.TryGetIdentity(handle, out var identity) || !identity!.gameObject.activeInHierarchy) continue;
                SubmitOwned(identity, offset, localId, now);
            }
            if (m_ownerSender.PendingCount > 0)
                m_ownerSender.Flush(Vector3.zero, sequence, m_beginOwnerPacket, m_sendOwnerPacket, relevance: float.PositiveInfinity);
        }

        private void SubmitOwned(WKTNetIdentity identity, float offset, byte localId, double now) {
            var objectTransform = identity.transform;
            var pose = new WKTEntityPose(WKTWorldOffset.ToWire(objectTransform.position, offset), objectTransform.rotation);
            var entity = identity.Entity;
            var body = identity.Body;
            var engaged = entity != null && WKTEngagement.Supports(entity) ? WKTEngagement.PlayerOf(WKTEngagement.ReadTarget(entity), localId) : NOBODY;
            var motion = body != null && !body.isKinematic
                ? new WKTEntityMotion(Vector3.ClampMagnitude(body.linearVelocity, WKTWire.MAX_SPEED), Vector3.ClampMagnitude(body.angularVelocity, WKTWire.MAX_SPEED), engaged)
                : new WKTEntityMotion(Vector3.zero, Vector3.zero, engaged);
            var animatorCount = WKTWorldSync.ReadAnimator(identity.Animator, m_animatorValues);
            var stateCount = WKTWorldSync.ReadAnimatorStates(identity.Animator, m_animatorStates);
            m_ownerSender.Submit(identity.Handle, pose, entity != null ? entity.health : 0f, entity != null && entity.dead, m_animatorValues.AsSpan(0, animatorCount), now,
                m_animatorStates.AsSpan(0, stateCount), WKTEnemyHits.GetAiBits(entity), motion);
        }

        private void PollEngagement(WKTNetIdentity identity, double now) {
            var handle = identity.Handle;
            var hostId = LocalId;
            var engaged = m_table.EngagedOf(handle);
            if (identity.Owner == HOST) {
                var seen = WKTEngagement.PlayerOf(WKTEngagement.ReadTarget(identity.Entity!), hostId);
                if (seen != engaged) {
                    Engage(handle, seen, seen == NOBODY ? WKTEngageReason.Lost : WKTEngageReason.Acquired, now);
                    engaged = m_table.EngagedOf(handle);
                }
            }
            if (engaged == NOBODY) return;
            var current = engaged == hostId ? WKTTargets.LOCAL : engaged;
            var nearest = WKTTargets.Choose(identity.transform.position, current);
            if (nearest == current || !MayEngage(identity.Entity, nearest)) return;
            Engage(handle, nearest == WKTTargets.LOCAL ? hostId : nearest, WKTEngageReason.Nearest, now);
        }

        private static bool MayEngage(GameEntity? entity, byte target) {
            Vector3 position;
            if (target == WKTTargets.LOCAL) {
                var local = ENT_Player.playerObject;
                if (local == null) return true;
                position = local.transform.position;
            }
            else if (!WKTPlayerPositions.TryGetRemotePosition(target, out position)) return true;
            return WKTSwimmers.MayEngage(entity, position);
        }

        #endregion

        #region Host decisions

        public void Engage(ushort handle, byte playerId, WKTEngageReason reason, double now) {
            if (!m_sync.IsHost || !m_sync.TryGetIdentity(handle, out var identity) || !WKTEngagement.Supports(identity!.Entity)) return;
            if (WKTEngagement.IsLatched(identity.Entity)) return;
            m_table.HostId = LocalId;
            if (m_table.SetEngaged(handle, playerId, reason, now, out var owner))
                ApplyChange(handle, owner, now);
        }

        public void OnLocalGrab(WKTNetIdentity identity, byte part, Vector3 anchor) {
            var handle = identity.Handle;
            if (handle == 0) return;
            var now = Time.realtimeSinceStartupAsDouble;
            if (m_sync.IsHost) {
                m_table.HostId = LocalId;
                if (m_table.Grab(handle, LocalId, now, out var owner))
                    ApplyChange(handle, owner, now);
                return;
            }
            m_handbacks.Remove(handle);
            if (identity.IsPuppet) {
                WKTWorldSync.ReleasePuppet(identity);
                m_sync.ClearBuffer(handle);
            }
            if (identity.Owner == HOST || identity.Owner == LocalId)
                m_owned.Add(handle);
            var writer = m_network.BeginMessage(WKTMessageId.EntityGrab);
            new WKTEntityGrab(handle, part, anchor).Write(writer);
            m_network.SendToHost(writer, SendType.Reliable);
        }

        public void OnLocalRelease(WKTNetIdentity identity) {
            var handle = identity.Handle;
            if (handle == 0) return;
            var now = Time.realtimeSinceStartupAsDouble;
            if (m_sync.IsHost) {
                if (m_table.Release(handle, LocalId, now, out var owner))
                    ApplyChange(handle, owner, now);
                return;
            }
            var writer = m_network.BeginMessage(WKTMessageId.EntityRelease);
            GetRelease(identity).Write(writer);
            m_network.SendToHost(writer, SendType.Reliable);
        }

        public void OnLocalUnstick(WKTNetIdentity identity) {
            if (identity.Handle == 0 || identity.IsPuppet) return;
            var writer = m_network.BeginMessage(WKTMessageId.PropUnstuck);
            writer.Put(identity.Handle);
            if (m_sync.IsHost)
                m_network.Broadcast(writer, SendType.Reliable);
            else
                m_network.SendToHost(writer, SendType.Reliable);
        }

        public void OnPropUnstuck(WKTPlayer sender, NetDataReader reader) {
            if (!reader.TryGetUShort(out var handle) || !m_sync.TryGetIdentity(handle, out var identity) || identity!.Prop == null) return;
            if (m_sync.IsHost) {
                if (sender.IsHost || identity.Owner != sender.Id) return;
                var writer = m_network.BeginMessage(WKTMessageId.PropUnstuck);
                writer.Put(handle);
                m_network.Broadcast(writer, SendType.Reliable, sender);
            }
            else if (!sender.IsHost) return;
            var prop = identity.Prop;
            if (!prop.stuck) return;
            if (!identity.IsPuppet) {
                prop.Unstick();
                return;
            }
            prop.stuck = false;
            identity.BodyWasKinematic = false;
        }

        private static WKTEntityRelease GetRelease(WKTNetIdentity identity) {
            var objectTransform = identity.transform;
            var body = identity.Body;
            var moving = body != null && !body.isKinematic;
            return new WKTEntityRelease(identity.Handle, new WKTEntityPose(WKTWorldOffset.ToWire(objectTransform.position, WKTWorldOffset.Get()), objectTransform.rotation),
                moving ? Vector3.ClampMagnitude(body!.linearVelocity, WKTWire.MAX_SPEED) : Vector3.zero,
                moving ? Vector3.ClampMagnitude(body!.angularVelocity, WKTWire.MAX_SPEED) : Vector3.zero);
        }

        public void OnEntityGrab(WKTPlayer sender, NetDataReader reader) {
            if (!m_sync.IsHost || sender.IsHost || !WKTEntityGrab.TryRead(reader, out var grab)) return;
            if (!m_sync.TryGetIdentity(grab.Handle, out var identity) || identity!.Entity == null || (identity.Entity.dead && identity.Prop == null)) {
                SendCurrent(sender, grab.Handle);
                return;
            }
            var now = Time.realtimeSinceStartupAsDouble;
            m_table.HostId = LocalId;
            if (m_table.Grab(grab.Handle, sender.Id, now, out var owner))
                ApplyChange(grab.Handle, owner, now);
            else
                SendCurrent(sender, grab.Handle);
            m_sync.SharedHolds.OnGrab(grab.Handle, sender.Id, grab.Anchor);
        }

        public void OnEntityRelease(WKTPlayer sender, NetDataReader reader) {
            if (!m_sync.IsHost || sender.IsHost || !WKTEntityRelease.TryRead(reader, out var release)) return;
            m_sync.SharedHolds.OnRelease(release.Handle, sender.Id);
            var now = Time.realtimeSinceStartupAsDouble;
            var wasOwner = m_table.OwnerOf(release.Handle) == sender.Id;
            if (!m_table.Release(release.Handle, sender.Id, now, out var owner)) return;
            if (wasOwner && m_latest.TryGetValue(release.Handle, out var latest))
                m_latest[release.Handle] = latest.With(release.Pose, new WKTEntityMotion(release.Velocity, release.AngularVelocity, latest.Motion.Engaged));
            ApplyChange(release.Handle, owner, now);
        }

        public void OnOwnerStates(WKTPlayer sender, NetDataReader reader) {
            if (!m_sync.IsHost || sender.IsHost || !WKTEntityState.TryReadHeader(reader, out var sequence, out var count)) return;
            var now = Time.realtimeSinceStartupAsDouble;
            for (var i = 0; i < count; i++) {
                if (!WKTEntityState.TryRead(reader, out var state, m_animatorValues, m_animatorStates)) return;
                if (!m_table.Heard(state.Handle, sender.Id, now) || !m_sync.TryGetIdentity(state.Handle, out var identity) || !identity!.IsPuppet) continue;
                m_sync.ApplyRemoteState(identity, sequence, state, m_animatorValues.AsSpan(0, state.Has(WKTEntityState.FLAG_ANIMATOR) ? state.AnimatorCount : 0),
                    m_animatorStates.AsSpan(0, state.Has(WKTEntityState.FLAG_ANIMATOR_STATES) ? state.StateCount : 0), now);
                m_latest.TryGetValue(state.Handle, out var latest);
                m_latest[state.Handle] = latest.With(state);
                if (state.Has(WKTEntityState.FLAG_ENGAGED) && identity.Entity != null && WKTEngagement.Supports(identity.Entity) && state.Engaged != sender.Id)
                    Engage(state.Handle, NOBODY, WKTEngageReason.Lost, now);
            }
        }

        private void ApplyChanges(List<WKTAuthorityTable<ushort>.Change> changes, double now) {
            foreach (var change in changes)
                ApplyChange(change.Handle, change.Owner, now);
            changes.Clear();
        }

        private void ApplyChange(ushort handle, byte owner, double now) {
            if (!m_sync.TryGetIdentity(handle, out var identity)) {
                m_table.Forget(handle);
                return;
            }
            var authority = GetHandoff(identity!, owner, m_table.EngagedOf(handle));
            var previous = identity!.Owner;
            if (owner == HOST)
                m_latest.Remove(handle);
            Apply(identity, authority, now);
            var writer = m_network.BeginMessage(WKTMessageId.EntityAuthority);
            authority.Write(writer);
            m_network.Broadcast(writer, SendType.Reliable);
            m_sync.SharedHolds.OnOwnerChanged(identity, previous, owner);
        }

        private WKTEntityAuthority GetHandoff(WKTNetIdentity identity, byte owner, byte engaged) {
            var health = identity.Entity != null ? identity.Entity.health : 0f;
            if (identity.Owner != HOST && m_latest.TryGetValue(identity.Handle, out var latest) && latest.HasPose)
                return new WKTEntityAuthority(identity.Handle, owner, latest.Pose, latest.Motion.Velocity, latest.Motion.AngularVelocity, health, engaged);
            var objectTransform = identity.transform;
            var body = identity.Body;
            var moving = body != null && !body.isKinematic;
            return new WKTEntityAuthority(identity.Handle, owner,
                new WKTEntityPose(WKTWorldOffset.ToWire(objectTransform.position, WKTWorldOffset.Get()), objectTransform.rotation),
                moving ? Vector3.ClampMagnitude(body!.linearVelocity, WKTWire.MAX_SPEED) : Vector3.zero,
                moving ? Vector3.ClampMagnitude(body!.angularVelocity, WKTWire.MAX_SPEED) : Vector3.zero, health, engaged);
        }

        private void SendCurrent(WKTPlayer player, ushort handle) {
            if (!m_sync.TryGetIdentity(handle, out var identity)) return;
            var writer = m_network.BeginMessage(WKTMessageId.EntityAuthority);
            GetHandoff(identity!, m_table.OwnerOf(handle), m_table.EngagedOf(handle)).Write(writer);
            m_network.SendToPlayer(player, writer, SendType.Reliable);
        }

        public void SendAll(WKTPlayer player) {
            foreach (var identity in m_sync.HostIdentities) {
                if (identity == null || identity.Owner == HOST) continue;
                var writer = m_network.BeginMessage(WKTMessageId.EntityAuthority);
                GetHandoff(identity, identity.Owner, m_table.EngagedOf(identity.Handle)).Write(writer);
                m_network.SendToPlayer(player, writer, SendType.Reliable);
            }
        }

        #endregion

        #region Applying

        public void OnEntityAuthority(WKTPlayer sender, NetDataReader reader) {
            if (m_sync.IsHost || !sender.IsHost || !WKTEntityAuthority.TryRead(reader, out var authority)) return;
            if (!m_sync.TryGetIdentity(authority.Handle, out var identity)) {
                if (authority.Owner == HOST)
                    m_pendingOwners.Remove(authority.Handle);
                else
                    m_pendingOwners[authority.Handle] = authority.Owner;
                return;
            }
            Apply(identity!, authority, Time.realtimeSinceStartupAsDouble);
        }

        public void OnBound(WKTNetIdentity identity) {
            identity.Owner = HOST;
            m_owned.Remove(identity.Handle);
            m_handbacks.Remove(identity.Handle);
            if (!m_pendingOwners.Remove(identity.Handle, out var owner)) return;
            identity.Owner = owner;
            if (owner != LocalId) return;
            WKTWorldSync.ReleasePuppet(identity);
            m_owned.Add(identity.Handle);
        }

        private void Apply(WKTNetIdentity identity, in WKTEntityAuthority authority, double now) {
            var handle = identity.Handle;
            var wasHere = SimulatesHere(identity);
            identity.Owner = authority.Owner;
            var local = LocalId;
            var here = authority.Owner == HOST ? m_sync.IsHost : authority.Owner == local;
            if (here)
                m_sync.ClearBuffer(handle);
            else
                m_sync.RestartBuffer(identity);
            if (here) {
                m_handbacks.Remove(handle);
                if (!m_sync.IsHost)
                    m_owned.Add(handle);
                if (identity.IsPuppet) {
                    WKTWorldSync.ReleasePuppet(identity);
                    TakeOver(identity, authority);
                    WKTBearTraps.OnTakenOver(identity);
                    m_sync.Presentation.OnTakenOver(identity);
                }
                if (identity.Entity != null && WKTEngagement.Supports(identity.Entity))
                    WKTEngagement.SetTarget(identity.Entity, TargetFor(authority.Engaged, local));
                return;
            }
            m_owned.Remove(handle);
            if (wasHere && !m_sync.IsHost)
                m_sync.SharedHolds.OnStoppedSimulating(identity);
            if (identity.IsPuppet) return;
            if (wasHere && !m_sync.IsHost && identity.Prop != null)
                m_handbacks[handle] = now + HANDBACK;
            else
                WKTWorldSync.MakePuppet(identity);
        }

        private static void TakeOver(WKTNetIdentity identity, in WKTEntityAuthority authority) {
            var position = WKTWorldOffset.FromWire(authority.Pose.Position, WKTWorldOffset.Get());
            if (identity.Prop != null || (identity.transform.position - position).sqrMagnitude > TAKEOVER_KEEP_DISTANCE * TAKEOVER_KEEP_DISTANCE)
                identity.transform.SetPositionAndRotation(position, authority.Pose.Rotation);
            var body = identity.Body;
            if (body != null && !body.isKinematic) {
                body.linearVelocity = authority.Velocity;
                body.angularVelocity = authority.AngularVelocity;
            }
            if (identity.Entity != null && !identity.Entity.dead)
                identity.Entity.health = authority.Health;
        }

        private Transform? TargetFor(byte engaged, byte localId) {
            if (engaged == NOBODY) return null;
            if (engaged == localId) {
                var local = ENT_Player.playerObject;
                return local != null && !local.dead ? local.transform : null;
            }
            return m_sync.IsHost && WKTPlayerProxy.TryGet(engaged, out var proxy) ? proxy!.transform : null;
        }

        #endregion

        #region Lifetime

        public void Reclaim(ushort handle) {
            if (!m_sync.IsHost) return;
            m_table.Forget(handle);
            ApplyChange(handle, HOST, Time.realtimeSinceStartupAsDouble);
        }

        public void Forget(ushort handle) {
            m_table.Forget(handle);
            m_latest.Remove(handle);
            m_owned.Remove(handle);
            m_handbacks.Remove(handle);
            m_pendingOwners.Remove(handle);
            m_ownerSender.Forget(handle);
        }

        public void OnPlayerLeft(byte playerId) {
            if (!m_sync.IsHost) return;
            var now = Time.realtimeSinceStartupAsDouble;
            m_sync.SharedHolds.OnPlayerGone(playerId);
            m_sync.Ropes.OnPlayerGone(playerId);
            m_changes.Clear();
            m_table.OnPlayerGone(playerId, now, m_changes);
            ApplyChanges(m_changes, now);
        }

        private void WatchDeaths() {
            var deaths = WKTPlayerDeaths.Sync;
            if (deaths == m_deaths) return;
            if (m_deaths != null)
                m_deaths.DeathChanged -= m_onDeathChanged;
            m_deaths = deaths;
            if (m_deaths != null)
                m_deaths.DeathChanged += m_onDeathChanged;
        }

        private void OnDeathChanged(byte playerId, bool dead) {
            if (!dead) return;
            if (playerId == LocalId && !m_sync.IsHost) {
                foreach (var handle in m_owned) {
                    if (m_sync.TryGetIdentity(handle, out var identity))
                        WKTWorldSync.MakePuppet(identity!);
                }
                m_owned.Clear();
                m_handbacks.Clear();
            }
            OnPlayerLeft(playerId);
        }

        public void OnHostChanged() {
            if (!m_sync.IsHost) {
                foreach (var handle in m_owned) {
                    if (m_sync.TryGetIdentity(handle, out var identity))
                        WKTWorldSync.MakePuppet(identity!);
                }
                foreach (var handle in m_handbacks.Keys) {
                    if (m_sync.TryGetIdentity(handle, out var identity))
                        WKTWorldSync.MakePuppet(identity!);
                }
            }
            foreach (var identity in UnityEngine.Object.FindObjectsByType<WKTNetIdentity>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                identity.Owner = HOST;
            m_owned.Clear();
            m_handbacks.Clear();
            m_pendingOwners.Clear();
            m_latest.Clear();
            m_table.Clear();
            m_table.HostId = LocalId;
            m_ownerSender.Clear();
        }

        private bool IsEligible(byte playerId) => m_network.TryGetPlayer(playerId, out var player) && player != null && !WKTPlayerDeaths.IsDead(playerId);

        #endregion

        public readonly struct OwnerState {
            public readonly WKTEntityPose Pose;
            public readonly WKTEntityMotion Motion;
            public readonly byte AiBits;
            public readonly bool HasPose;

            private OwnerState(in WKTEntityPose pose, in WKTEntityMotion motion, byte aiBits, bool hasPose) {
                Pose = pose;
                Motion = motion;
                AiBits = aiBits;
                HasPose = hasPose;
            }

            public OwnerState With(in WKTEntityState state) {
                var pose = state.Has(WKTEntityState.FLAG_POSE) ? state.Pose : Pose;
                var velocity = state.Has(WKTEntityState.FLAG_VELOCITY) ? state.Velocity : Motion.Velocity;
                var angular = state.Has(WKTEntityState.FLAG_VELOCITY) ? state.AngularVelocity : Motion.AngularVelocity;
                var engaged = state.Has(WKTEntityState.FLAG_ENGAGED) ? state.Engaged : Motion.Engaged;
                var aiBits = state.Has(WKTEntityState.FLAG_AI) ? state.AiBits : AiBits;
                return new OwnerState(pose, new WKTEntityMotion(velocity, angular, engaged), aiBits, HasPose || state.Has(WKTEntityState.FLAG_POSE));
            }

            public OwnerState With(in WKTEntityPose pose, in WKTEntityMotion motion) => new(pose, motion, AiBits, true);
        }
    }
}
