using System.Collections.Generic;
using HarmonyLib;
using Steamworks.Data;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    internal sealed class WKTSharedHolds {
        private const SendType c_input_send_type = SendType.Unreliable | SendType.NoNagle;
        private static readonly AccessTools.FieldRef<HandholdModule, CL_Handhold> s_moduleHandhold = AccessTools.FieldRefAccess<HandholdModule, CL_Handhold>("handhold");
        private static readonly AccessTools.FieldRef<CL_Prop, List<ENT_Player.Hand>> s_handsHolding = AccessTools.FieldRefAccess<CL_Prop, List<ENT_Player.Hand>>("handsHolding");
        private const double c_timer_handover = 1.0;
        private const string c_buck_sound = "denizen:buck";
        private static readonly AccessTools.FieldRef<HandholdModule_FlierSteering, float> s_buckTime = AccessTools.FieldRefAccess<HandholdModule_FlierSteering, float>("buckTime");
        private static readonly AccessTools.FieldRef<HandholdModule_FlierSteering, int> s_buckHits =
            AccessTools.FieldRefAccess<HandholdModule_FlierSteering, int>("currentBuckDropHits");
        private static readonly int s_hanging = Animator.StringToHash("Hanging");
        private static readonly int s_buck = Animator.StringToHash("Buck");
        private static readonly List<CL_Handhold> s_handholdScratch = new();
        private readonly WKTWorldSync m_sync;
        private readonly WKTNetwork m_network;
        private readonly Dictionary<ushort, Holders> m_holds = new();
        private readonly Stack<Holders> m_pool = new();
        private readonly WKTRiderTimers m_timers = new();
        private readonly List<ushort> m_handleScratch = new();
        private readonly HashSet<ushort> m_heldHere = new();
        private readonly List<ushort> m_heldScratch = new();
        private readonly WKTSendClock m_inputClock = new();
        private HandholdModule_FlierSteering? m_ridden;
        private ushort m_riddenHandle;
        private byte m_jumps;

        public WKTSharedHolds(WKTWorldSync sync, WKTNetwork network) {
            m_sync = sync;
            m_network = network;
        }

        public static void SetVelocity(Rigidbody body, Vector3 velocity) {
            if (!body.isKinematic)
                body.linearVelocity = velocity;
        }

        #region Holders

        public void OnGrab(ushort handle, byte playerId, Vector3 anchor) {
            if (!m_holds.TryGetValue(handle, out var holders)) {
                holders = m_pool.Count > 0 ? m_pool.Pop() : new Holders();
                m_holds.Add(handle, holders);
            }
            holders.Set(playerId, anchor);
        }

        public void OnRelease(ushort handle, byte playerId) {
            m_timers.OnDismount(handle, playerId, Time.realtimeSinceStartupAsDouble);
            if (!m_holds.TryGetValue(handle, out var holders) || !holders.Remove(playerId) || holders.Count > 0) return;
            ReturnHolders(handle);
        }

        public void OnPlayerGone(byte playerId) {
            m_timers.ForgetPlayer(playerId);
            m_handleScratch.Clear();
            foreach (var pair in m_holds) {
                if (pair.Value.Remove(playerId) && pair.Value.Count == 0)
                    m_handleScratch.Add(pair.Key);
            }
            foreach (var handle in m_handleScratch)
                ReturnHolders(handle);
        }

        public void Forget(ushort handle) {
            if (m_riddenHandle == handle)
                StopRiding();
            m_timers.Forget(handle);
            ReturnHolders(handle);
        }

        public void Clear() {
            foreach (var holders in m_holds.Values) {
                holders.Clear();
                m_pool.Push(holders);
            }
            m_holds.Clear();
            m_heldHere.Clear();
            m_timers.Clear();
            StopRiding();
        }

        private void ReturnHolders(ushort handle) {
            if (!m_holds.Remove(handle, out var holders)) return;
            holders.Clear();
            m_pool.Push(holders);
        }

        #endregion

        #region Props

        public void Update(double now) {
            if (!m_sync.IsHost) {
                SendRiderInput(now);
                return;
            }
            UpdateHeldCreatures();
            if (m_holds.Count == 0) return;
            foreach (var pair in m_holds) {
                if (!m_sync.TryGetIdentity(pair.Key, out var identity) || identity!.IsPuppet || identity.Owner != WKTAuthoritySync.HOST ||
                    identity.Prop is not { isActiveAndEnabled: true } prop) continue;
                PullProp(prop, identity.Body, pair.Value);
            }
        }

        private void UpdateHeldCreatures() {
            foreach (var pair in m_holds) {
                if (pair.Value.Count == 0 || m_heldHere.Contains(pair.Key) || !TryGetHeldCreature(pair.Key, true, out var prop) || IsHeldHere(prop!)) continue;
                m_heldHere.Add(pair.Key);
                prop!.onGrabEvent?.Invoke();
            }
            if (m_heldHere.Count == 0) return;
            m_heldScratch.Clear();
            foreach (var handle in m_heldHere) {
                var simulated = TryGetHeldCreature(handle, true, out var prop);
                if (simulated && IsHeldHere(prop!)) {
                    m_heldScratch.Add(handle);
                    continue;
                }
                if (simulated && m_holds.TryGetValue(handle, out var holders) && holders.Count > 0) continue;
                if (simulated || TryGetHeldCreature(handle, false, out prop))
                    prop!.onDropEvent?.Invoke();
                m_heldScratch.Add(handle);
            }
            foreach (var handle in m_heldScratch)
                m_heldHere.Remove(handle);
            m_heldScratch.Clear();
        }

        private bool TryGetHeldCreature(ushort handle, bool simulatedHere, out CL_Prop? prop) {
            prop = null;
            if (!m_sync.TryGetIdentity(handle, out var identity) || identity!.Prop == null || identity.Prop == identity.Entity || !identity.Prop.isActiveAndEnabled) return false;
            if (simulatedHere && (identity.IsPuppet || identity.Owner != WKTAuthoritySync.HOST)) return false;
            prop = identity.Prop;
            return true;
        }

        private static bool IsHeldHere(CL_Prop prop) => s_handsHolding(prop) is { Count: > 0 };

        private static void PullProp(CL_Prop prop, Rigidbody? body, Holders holders) {
            if (body == null || body.isKinematic) return;
            var propTransform = prop.transform;
            var mass = Mathf.Max(body.mass, 0.01f);
            var deltaTime = Time.deltaTime;
            var hostHolding = s_handsHolding(prop).Count > 0;
            var pulls = hostHolding ? body.linearVelocity - Vector3.down * mass : Vector3.zero;
            var any = hostHolding;
            for (var i = 0; i < holders.Count; i++) {
                if (!WKTPlayerProxy.TryGet(holders.PlayerAt(i), out var proxy) || proxy!.Remote == null || proxy.dead) continue;
                var head = proxy.Remote.Head;
                var anchorWorld = propTransform.TransformPoint(holders.AnchorAt(i));
                WKTHoldMath.PropVelocity(head.position, head.forward, prop.holdDistance, head.TransformVector(prop.holdOffset), anchorWorld,
                    propTransform.position, mass, deltaTime, out var force, out var pull);
                if (prop.stuck) {
                    prop.AddBreakingVelocity(pull / mass);
                    continue;
                }
                pulls += WKTHoldMath.PullVelocity(pull, mass);
                any = true;
                body.AddForceAtPosition(force, anchorWorld);
            }
            if (any && !prop.stuck)
                body.linearVelocity = WKTHoldMath.SharedVelocity(pulls, mass);
        }

        public bool IsHeldByOthers(WKTNetIdentity identity) =>
            identity.Handle != 0 && (m_sync.IsHost ? m_holds.TryGetValue(identity.Handle, out var holders) && holders.Count > 0 : identity.IsPuppet);

        #endregion

        #region Riders

        public void OnRiderInput(WKTPlayer sender, NetDataReader reader) {
            if (!m_sync.IsHost || sender.IsHost || !WKTRiderInput.TryRead(reader, out var input)) return;
            if (m_holds.TryGetValue(input.Handle, out var holders))
                holders.SetInput(sender.Id, input);
        }

        public void AfterFlierSteering(HandholdModule_FlierSteering module) {
            var flier = module.basicFlier;
            if (!m_sync.IsHost || flier == null || flier.IsDead() || WKTWorldSync.IsPuppet(flier) || !flier.TryGetComponent<WKTNetIdentity>(out var identity) ||
                !m_holds.TryGetValue(identity.Handle, out var holders) || holders.LastFrame == Time.frameCount) return;
            holders.LastFrame = Time.frameCount;
            var settings = new WKTHoldMath.SteerSettings(module.steerHorizontalForce, module.steerDownwardsForce, module.steerUpwardsForce, module.gravityForce,
                module.placementDistance, module.placementHeight, module.forceMult);
            var offset = WKTWorldOffset.Get();
            var target = Vector3.zero;
            var cameras = Vector3.zero;
            var riders = 0;
            var handhold = s_moduleHandhold(module);
            var local = ENT_Player.playerObject;
            if (handhold != null && handhold.GetHolding() && local != null && local.cam != null) {
                var cam = local.cam.transform;
                var move = InputManager.GetVector("Move").vector;
                target += WKTHoldMath.SteerTarget(settings, cam.position, cam.forward, cam.right, new Vector2(move.x, move.y));
                cameras += cam.position;
                riders++;
            }
            for (var i = 0; i < holders.Count; i++) {
                if (!holders.TryGetInput(i, out var input)) continue;
                var cameraPosition = WKTWorldOffset.FromWire(input.CameraPosition, offset);
                target += WKTHoldMath.SteerTarget(settings, cameraPosition, input.CameraForward, WKTHoldMath.RightOf(input.CameraForward), input.Move);
                cameras += cameraPosition;
                riders++;
                Buck(module, identity.Handle, holders.PlayerAt(i));
                var jumps = (byte)(input.Jumps - holders.JumpsAt(i));
                if (jumps == 0) continue;
                holders.SetJumps(i, input.Jumps);
                flier.AddForce(Vector3.up * (module.jumpBoost * jumps));
            }
            if (riders == 0) return;
            target /= riders;
            cameras /= riders;
            var flierTransform = flier.transform;
            flier.SetTargetPosition(target);
            flier.movementModule?.SetLookVector(cameras - flierTransform.position);
            var facing = Vector3.ProjectOnPlane(cameras - flierTransform.position, Vector3.up);
            if (facing.sqrMagnitude > 1e-6f)
                flierTransform.rotation = Quaternion.LookRotation(facing);
            if (module.animator != null)
                module.animator.SetBool(s_hanging, true);
            flier.SetHome();
        }

        private void Buck(HandholdModule_FlierSteering module, ushort handle, byte playerId) {
            if (!module.canBuck || WKTPlayerDeaths.IsDead(playerId)) return;
            if (!m_timers.Tick(handle, playerId, Time.deltaTime, Time.realtimeSinceStartupAsDouble, SettingsOf(module), out var throwOff)) return;
            WKTTargets.SendEffect(playerId,
                new WKTPlayerEffect(WKTPlayerEffectId.Buck, module.buckDamage, vector: new Vector3(module.buckStaminaDamage, 0f, 0f), flag: throwOff,
                    text: module.attackDamageTag));
            ShowBuck(module);
            SendBucked(null, handle);
        }

        private static WKTBuckSettings SettingsOf(HandholdModule_FlierSteering module) =>
            new(module.buckWait, module.buckRate, module.maxBuckDropHits, module.buckRechargeSpeed);

        #endregion

        #region Bucking

        public static void RechargePuppet(HandholdModule_FlierSteering module, bool localHolding) {
            if (!module.canBuck || localHolding) return;
            ref var time = ref s_buckTime(module);
            if (time < module.buckWait)
                time += Time.deltaTime * module.buckRechargeSpeed;
            s_buckHits(module) = 0;
        }

        public static int GetLocalHits(HandholdModule_FlierSteering module) => s_buckHits(module);

        public void OnLocalGameBuck(HandholdModule_FlierSteering module) {
            var flier = module.basicFlier;
            if (flier == null || !flier.TryGetComponent<WKTNetIdentity>(out var identity) || identity.Handle == 0) return;
            SendBucked(null, identity.Handle);
        }

        public void OnOwnerChanged(WKTNetIdentity identity, byte previous, byte owner) {
            if (!m_sync.IsHost || identity.Entity == null || FindSteering(identity.Entity) is not { } module) return;
            var now = Time.realtimeSinceStartupAsDouble;
            if (owner == WKTAuthoritySync.HOST) {
                if (previous != WKTAuthoritySync.HOST)
                    m_timers.Await(identity.Handle, previous, now + c_timer_handover);
                return;
            }
            if (!m_timers.TryGet(identity.Handle, owner, now, SettingsOf(module), out var timer) || !m_network.TryGetPlayer(owner, out var player) || player == null)
                return;
            var writer = m_network.BeginMessage(WKTMessageId.RiderBuck);
            new WKTRiderBuck(identity.Handle, timer.Time, (byte)Mathf.Clamp(timer.Hits, 0, byte.MaxValue)).Write(writer);
            m_network.SendToPlayer(player, writer, SendType.Reliable);
        }

        public void OnStoppedSimulating(WKTNetIdentity identity) {
            if (m_sync.IsHost || identity.Handle == 0 || identity.Entity == null || FindSteering(identity.Entity) is not { } module) return;
            var writer = m_network.BeginMessage(WKTMessageId.RiderBuck);
            new WKTRiderBuck(identity.Handle, Mathf.Clamp(s_buckTime(module), -WKTRiderBuck.MAX_TIME, WKTRiderBuck.MAX_TIME),
                (byte)Mathf.Clamp(s_buckHits(module), 0, byte.MaxValue)).Write(writer);
            m_network.SendToHost(writer, SendType.Reliable);
        }

        public void OnRiderBuck(WKTPlayer sender, NetDataReader reader) {
            if (m_sync.IsHost == sender.IsHost || !WKTRiderBuck.TryRead(reader, out var buck) || !m_sync.TryGetIdentity(buck.Handle, out var identity) ||
                identity!.Entity == null || FindSteering(identity.Entity) is not { } module) return;
            if (m_sync.IsHost) {
                var riding = m_holds.TryGetValue(buck.Handle, out var holders) && holders.Contains(sender.Id);
                m_timers.Set(buck.Handle, sender.Id, new WKTBuckTimer(buck.Time, buck.Hits), riding, Time.realtimeSinceStartupAsDouble);
                return;
            }
            s_buckTime(module) = buck.Time;
            s_buckHits(module) = buck.Hits;
        }

        public void OnFlierBucked(WKTPlayer sender, NetDataReader reader) {
            if (m_sync.IsHost == sender.IsHost || !WKTEntityEvent.TryReadHandle(reader, out var bucked) || !m_sync.TryGetIdentity(bucked.Handle, out var identity) ||
                identity!.Entity == null || FindSteering(identity.Entity) is not { } module) return;
            if (m_sync.IsHost) {
                if (identity.Owner != sender.Id) return;
                SendBucked(sender, bucked.Handle);
            }
            ShowBuck(module);
        }

        private void SendBucked(WKTPlayer? except, ushort handle) {
            var writer = m_network.BeginMessage(WKTMessageId.FlierBucked);
            WKTEntityEvent.Despawn(handle).WriteHandle(writer);
            if (m_sync.IsHost)
                m_network.Broadcast(writer, SendType.Reliable, except);
            else
                m_network.SendToHost(writer, SendType.Reliable);
        }

        private static void ShowBuck(HandholdModule_FlierSteering module) {
            if (module.animator != null)
                module.animator.SetTrigger(s_buck);
            WKTEntitySounds.PlayLocal(module.basicFlier.clipHandler, c_buck_sound);
        }

        private static HandholdModule_FlierSteering? FindSteering(GameEntity flier) {
            flier.GetComponentsInChildren(true, s_handholdScratch);
            foreach (var handhold in s_handholdScratch) {
                if (handhold.modules == null) continue;
                foreach (var module in handhold.modules) {
                    if (module is HandholdModule_FlierSteering steering && steering.basicFlier == flier) return steering;
                }
            }
            return null;
        }

        #endregion

        #region Rider input

        public void OnLocalRideGrab(HandholdModule_FlierSteering module, ushort handle) {
            if (m_sync.IsHost) return;
            m_ridden = module;
            m_riddenHandle = handle;
        }

        public void OnLocalRideRelease(ushort handle) {
            if (m_riddenHandle == handle)
                StopRiding();
        }

        public void OnPuppetJump() {
            if (m_ridden != null)
                m_jumps++;
        }

        private void StopRiding() {
            m_ridden = null;
            m_riddenHandle = 0;
        }

        private void SendRiderInput(double now) {
            if (m_ridden == null || m_riddenHandle == 0 || !m_inputClock.TryAdvance(now, out _)) return;
            var flier = m_ridden.basicFlier;
            var local = ENT_Player.playerObject;
            if (flier == null || !WKTWorldSync.IsPuppet(flier) || local == null || local.cam == null) return;
            var cam = local.cam.transform;
            var move = InputManager.GetVector("Move").vector;
            var clamped = new Vector2(Mathf.Clamp(move.x, -1f, 1f), Mathf.Clamp(move.y, -1f, 1f));
            var writer = m_network.BeginMessage(WKTMessageId.RiderInput);
            new WKTRiderInput(m_riddenHandle, clamped, WKTWorldOffset.ToWire(cam.position, WKTWorldOffset.Get()), cam.forward, m_jumps).Write(writer);
            m_network.SendToHost(writer, c_input_send_type);
        }

        #endregion

        private sealed class Holders {
            private readonly Holder[] m_holders = new Holder[WKTLobbyConsts.MAX_PLAYERS];

            public int Count { get; private set; }
            public int LastFrame { get; set; } = -1;

            public byte PlayerAt(int index) => m_holders[index].PlayerId;

            public bool Contains(byte playerId) => IndexOf(playerId) >= 0;

            public Vector3 AnchorAt(int index) => m_holders[index].Anchor;

            public byte JumpsAt(int index) => m_holders[index].Jumps;

            public void SetJumps(int index, byte jumps) => m_holders[index].Jumps = jumps;

            public bool TryGetInput(int index, out WKTRiderInput input) {
                input = m_holders[index].Input;
                return m_holders[index].HasInput;
            }

            public void Set(byte playerId, Vector3 anchor) {
                var index = IndexOf(playerId);
                if (index < 0) {
                    if (Count == m_holders.Length) return;
                    index = Count++;
                    m_holders[index] = new Holder { PlayerId = playerId };
                }
                m_holders[index].Anchor = anchor;
            }

            public void SetInput(byte playerId, in WKTRiderInput input) {
                var index = IndexOf(playerId);
                if (index < 0) return;
                if (!m_holders[index].HasInput)
                    m_holders[index].Jumps = input.Jumps;
                m_holders[index].Input = input;
                m_holders[index].HasInput = true;
            }

            public bool Remove(byte playerId) {
                var index = IndexOf(playerId);
                if (index < 0) return false;
                m_holders[index] = m_holders[--Count];
                m_holders[Count] = default;
                return true;
            }

            public void Clear() {
                for (var i = 0; i < Count; i++)
                    m_holders[i] = default;
                Count = 0;
                LastFrame = -1;
            }

            private int IndexOf(byte playerId) {
                for (var i = 0; i < Count; i++) {
                    if (m_holders[i].PlayerId == playerId) return i;
                }
                return -1;
            }
        }

        private struct Holder {
            public byte PlayerId;
            public Vector3 Anchor;
            public WKTRiderInput Input;
            public bool HasInput;
            public byte Jumps;
        }
    }
}
