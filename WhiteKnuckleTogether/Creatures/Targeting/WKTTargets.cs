using System;
using System.Collections.Generic;
using HarmonyLib;
using Steamworks.Data;
using UnityEngine;
using Color = UnityEngine.Color;

namespace WhiteKnuckleTogether {
    internal static class WKTTargets {
        public const byte LOCAL = byte.MaxValue;
        public const float SWITCH_RATIO = 0.8f;
        private const int c_prune_interval = 600;
        private const float c_buck_shake = 0.1f;
        private const float c_buck_drop_cooldown = 0.3f;
        private const string c_resisted_source = "denizen";
        private const string c_deposit_buff = "addRoachDepositMult";
        private const string c_teeth_damage = "teeth";
        private static readonly Dictionary<int, Assignment> s_assignments = new(256);
        private static readonly List<int> s_pruneScratch = new();
        private static readonly HashSet<int> s_pinned = new();
        private static readonly byte[] s_ids = new byte[WKTLobbyConsts.MAX_PLAYERS];
        private static readonly Vector3[] s_positions = new Vector3[WKTLobbyConsts.MAX_PLAYERS];
        private static readonly bool[] s_eligible = new bool[WKTLobbyConsts.MAX_PLAYERS];
        private static readonly Action<ENT_Player, bool, float> s_dropEverything =
            AccessTools.MethodDelegate<Action<ENT_Player, bool, float>>(AccessTools.Method(typeof(ENT_Player), "DropEverything"));
        private static readonly WKTForceAccumulator s_forces = new();
        private static readonly Func<byte, bool> s_isEligible = IsEligible;
        private static readonly Func<byte, bool> s_isReachable = IsReachable;
        private static int s_lastPrune;
        private static Component? s_choosing;

        public static byte TargetOf(Component? self) =>
            WKTPlayerPositions.IsCoveringAllPlayers && !ReferenceEquals(self, null) ? ChooseFor(self) : LOCAL;

        private static byte ChooseFor(Component self) {
            if (self == null) return LOCAL;
            var id = self.GetInstanceID();
            var frame = Time.frameCount;
            if (s_assignments.TryGetValue(id, out var assignment) && (assignment.Frame == frame || (s_pinned.Contains(id) && IsEligible(assignment.PlayerId)))) {
                if (assignment.Frame != frame)
                    s_assignments[id] = new Assignment(assignment.PlayerId, frame);
                return assignment.PlayerId;
            }
            s_choosing = self is DEN_Teeth && WKTTeethReach.HasUnreachable(self) && AnyReachable(self) ? self : null;
            var isEligible = s_choosing != null ? s_isReachable : s_isEligible;
            if (WKTProgressTargets.Covers(self) && WKTProgressTargets.TryChoose(self, isEligible, out var chosen)) {
                s_choosing = null;
                s_assignments[id] = new Assignment(chosen, frame);
                return chosen;
            }
            var target = Choose(self.transform.position, assignment.Frame != 0 ? assignment.PlayerId : LOCAL);
            s_choosing = null;
            s_assignments[id] = new Assignment(target, frame);
            if (frame - s_lastPrune > c_prune_interval)
                Prune(frame);
            return target;
        }

        public static byte Choose(Vector3 position, byte current) {
            var local = ENT_Player.playerObject;
            var count = WKTPlayerPositions.RemoteCount;
            for (var i = 0; i < count; i++) {
                var id = WKTPlayerPositions.GetRemoteId(i);
                s_ids[i] = id;
                s_positions[i] = WKTPlayerPositions.GetRemotePosition(i);
                s_eligible[i] = !WKTPlayerPositions.IsRemoteDead(i) && WKTPlayerProxy.TryGet(id, out _) && (s_choosing == null || !WKTTeethReach.IsUnreachable(s_choosing, id));
            }
            var localEligible = local != null && !local.dead && (s_choosing == null || !WKTTeethReach.IsUnreachable(s_choosing, LOCAL));
            return Choose(position, current, localEligible, local != null ? local.transform.position : Vector3.zero,
                s_ids.AsSpan(0, count), s_positions.AsSpan(0, count), s_eligible.AsSpan(0, count));
        }

        public static byte Choose(Vector3 position, byte current, bool localAlive, Vector3 localPosition, ReadOnlySpan<byte> ids,
                                  ReadOnlySpan<Vector3> positions, ReadOnlySpan<bool> eligible) {
            var best = LOCAL;
            var bestSqr = float.PositiveInfinity;
            var currentSqr = float.PositiveInfinity;
            if (localAlive) {
                bestSqr = (localPosition - position).sqrMagnitude;
                if (current == LOCAL)
                    currentSqr = bestSqr;
            }
            for (var i = 0; i < ids.Length; i++) {
                if (!eligible[i]) continue;
                var sqr = (positions[i] - position).sqrMagnitude;
                if (ids[i] == current)
                    currentSqr = sqr;
                if (sqr >= bestSqr) continue;
                bestSqr = sqr;
                best = ids[i];
            }
            return !float.IsPositiveInfinity(currentSqr) && bestSqr >= currentSqr * SWITCH_RATIO * SWITCH_RATIO ? current : best;
        }

        public static void Pin(Component self, bool pinned) {
            if (pinned)
                s_pinned.Add(self.GetInstanceID());
            else if (s_pinned.Count != 0)
                s_pinned.Remove(self.GetInstanceID());
        }

        public static void Assign(Component self, byte playerId) => s_assignments[self.GetInstanceID()] = new Assignment(playerId, Time.frameCount);

        public static void Reset() {
            s_assignments.Clear();
            s_pinned.Clear();
            WKTProgressTargets.Reset();
            WKTTeethReach.Reset();
        }

        private static bool IsEligible(byte playerId) {
            if (playerId == LOCAL) return ENT_Player.playerObject is { dead: false };
            for (var i = 0; i < WKTPlayerPositions.RemoteCount; i++) {
                if (WKTPlayerPositions.GetRemoteId(i) == playerId)
                    return !WKTPlayerPositions.IsRemoteDead(i) && WKTPlayerProxy.TryGet(playerId, out _);
            }
            return false;
        }

        private static bool IsReachable(byte playerId) => IsEligible(playerId) && !WKTTeethReach.IsUnreachable(s_choosing!, playerId);

        private static bool AnyReachable(Component teeth) {
            if (IsEligible(LOCAL) && !WKTTeethReach.IsUnreachable(teeth, LOCAL)) return true;
            for (var i = 0; i < WKTPlayerPositions.RemoteCount; i++) {
                var id = WKTPlayerPositions.GetRemoteId(i);
                if (IsEligible(id) && !WKTTeethReach.IsUnreachable(teeth, id)) return true;
            }
            return false;
        }

        public static bool EngagesRemote(Component self) => TryGetRemote(self, out _);

        private static bool TryGetRemote(Component? self, out WKTPlayerProxy? proxy) {
            proxy = null;
            var target = TargetOf(self);
            return target != LOCAL && WKTPlayerProxy.TryGet(target, out proxy);
        }

        private static bool IsLocalPlayer(GameEntity entity) => entity is ENT_Player && entity == ENT_Player.playerObject;

        #region Replacements

        public static Transform TransformFor(Component? self) =>
            TryGetRemote(self, out var proxy) ? proxy!.transform : ENT_Player.GetPlayer().transform;

        public static bool HasPerkOf(ENT_Player player, string perkId, Component? self) =>
            TryGetRemote(self, out var proxy) && IsLocalPlayer(player) ? WKTPlayerPerks.Has(proxy!.PlayerId, perkId) : player.HasPerk(perkId);

        public static Camera CamOf(ENT_Player player, Component? self) => TryGetRemote(self, out var proxy) ? proxy!.Head : player.cam;

        public static bool CanSeeTargetOf(CL_CameraControl camera, Transform target, float maxAngle, Component? self) {
            if (!TryGetRemote(self, out var proxy) || camera != ENT_Player.playerObject.camRoot) return camera.CanSeeTarget(target, maxAngle);
            var head = proxy!.Head.transform;
            var forward = proxy.Remote != null ? proxy.Remote.Head.forward : head.forward;
            return Vector3.Angle(forward, (target.position - head.position).normalized) < maxAngle;
        }

        public static Vector3 VelocityOf(ENT_Player player, Component? self) =>
            TryGetRemote(self, out var proxy) && IsLocalPlayer(player) ? proxy!.GetTrueVelocity() : player.cCon.velocity;

        public static bool DeadOf(GameEntity entity, Component? self) =>
            TryGetRemote(self, out var proxy) && IsLocalPlayer(entity) ? proxy!.dead : entity.dead;

        public static bool IsDeadOf(GameEntity entity, Component? self) =>
            TryGetRemote(self, out var proxy) && IsLocalPlayer(entity) ? proxy!.dead : entity.IsDead();

        public static bool DamageVia(GameEntity entity, Damageable.DamageInfo info, Component? self) {
            if (!TryGetRemote(self, out var proxy) || !IsLocalPlayer(entity)) return entity.Damage(info);
            return !WKTAttackModules.IsClientDecided(self) && proxy!.Damage(info);
        }

        public static void AddForceVia(GameEntity entity, Vector3 v, string source, Component? self) {
            if (entity is WKTPlayerProxy proxy || (TryGetRemote(self, out proxy) && IsLocalPlayer(entity))) {
                if (self != null && !WKTAttackModules.IsClientDecided(self))
                    s_forces.Add(proxy!.PlayerId, v, WKTForceAccumulator.IsResisted(source));
                return;
            }
            entity.AddForce(v, source);
        }

        public static void SetDirectionalForceVia(GameEntity entity, Vector3 v, Component? self) {
            if (entity is WKTPlayerProxy proxy || (TryGetRemote(self, out proxy) && IsLocalPlayer(entity))) {
                if (self != null && !WKTAttackModules.IsClientDecided(self))
                    SendEffect(proxy!.PlayerId, new WKTPlayerEffect(WKTPlayerEffectId.SetDirectionalForce, vector: ClampVector(v)), self);
                return;
            }
            entity.SetDirectionalForce(v);
        }

        public static void DropHang(ENT_Player player, float grabCooldown, float gripStrengthLoss, bool cooldownOnlyOnHangingHands, string stopInteractType,
            bool canResist, Component? self) {
            if (!TryGetRemote(self, out var proxy) || !IsLocalPlayer(player)) {
                player.DropHang(grabCooldown, gripStrengthLoss, cooldownOnlyOnHangingHands, stopInteractType, canResist);
                return;
            }
            if (!WKTAttackModules.IsClientDecided(self))
                SendEffect(proxy!.PlayerId, new WKTPlayerEffect(WKTPlayerEffectId.DropHang, grabCooldown, flag: canResist), self);
        }

        public static void FlushForces() {
            while (s_forces.TryTake(out var player, out var force, out var resisted))
                SendEffect(player, new WKTPlayerEffect(WKTPlayerEffectId.AddForce, vector: ClampVector(force), flag: resisted));
        }

        public static void KillVia(GameEntity entity, string type, Damageable.DamageInfo info, Component? self) {
            if (TryGetRemote(self, out var proxy) && IsLocalPlayer(entity))
                proxy!.Kill(type, info);
            else
                entity.Kill(type, info);
        }

        public static void SetGrappledVia(GameEntity entity, bool b, AIGameEntity.Grappler grappler, Component? self) {
            if (TryGetRemote(self, out var proxy) && IsLocalPlayer(entity))
                SendEffect(proxy!.PlayerId, new WKTPlayerEffect(WKTPlayerEffectId.SetGrappled, flag: b, handle: HandleOf(grappler)), self);
            else
                entity.SetGrappled(b, grappler);
        }

        private static ushort HandleOf(AIGameEntity.Grappler? grappler) =>
            grappler is Component component && component != null && component.TryGetComponent<WKTNetIdentity>(out var identity) ? identity.Handle : (ushort)0;

        public static bool IsHanging(ENT_Player player, Component? self) {
            if (!TryGetRemote(self, out var proxy)) return player.IsHanging();
            for (var i = 0; i < WKTPlayerPositions.RemoteCount; i++) {
                if (WKTPlayerPositions.GetRemoteId(i) == proxy!.PlayerId)
                    return WKTPlayerPositions.IsRemoteHanging(i);
            }
            return false;
        }

        public static float GetCurrentFallDistance(ENT_Player player, Component? self) =>
            TryGetRemote(self, out var proxy) ? WKTRemoteFalls.Get(proxy!.PlayerId) : player.GetCurrentFallDistance();

        public static void DropEverything(ENT_Player player, bool destroyItems, float dropTime, Component? self) {
            if (TryGetRemote(self, out var proxy))
                SendEffect(proxy!.PlayerId, new WKTPlayerEffect(WKTPlayerEffectId.DropEverything, dropTime, flag: destroyItems), self);
            else
                s_dropEverything(player, destroyItems, dropTime);
        }

        public static void Lock(ENT_Player player, Component? self) {
            if (TryGetRemote(self, out var proxy))
                SendEffect(proxy!.PlayerId, new WKTPlayerEffect(WKTPlayerEffectId.Lock), self);
            else
                player.Lock();
        }

        public static void SetGravity(ENT_Player player, bool b, Component? self) {
            if (TryGetRemote(self, out var proxy))
                SendEffect(proxy!.PlayerId, new WKTPlayerEffect(WKTPlayerEffectId.SetGravity, flag: b), self);
            else
                player.SetGravity(b);
        }

        public static void SetGravityMult(ENT_Player player, float g, Component? self) {
            if (TryGetRemote(self, out var proxy))
                SendEffect(proxy!.PlayerId, new WKTPlayerEffect(WKTPlayerEffectId.SetGravityMult, g), self);
            else
                player.SetGravityMult(g);
        }

        public static void ScaleVelocityMagnitude(ENT_Player player, float magnitude, Component? self) {
            if (TryGetRemote(self, out var proxy))
                SendEffect(proxy!.PlayerId, new WKTPlayerEffect(WKTPlayerEffectId.ScaleVelocityMagnitude, magnitude), self);
            else
                player.ScaleVelocityMagnitude(magnitude);
        }

        public static void AddRotationVelocity(ENT_Player player, Vector3 v, Component? self) {
            if (TryGetRemote(self, out var proxy))
                SendEffect(proxy!.PlayerId, new WKTPlayerEffect(WKTPlayerEffectId.AddRotationVelocity, vector: v), self);
            else
                player.AddRotationVelocity(v);
        }

        public static void DamageGripStrength(ENT_Player player, float amount, bool onlyToGrabbingHands, Component? self) {
            if (TryGetRemote(self, out var proxy))
                SendEffect(proxy!.PlayerId, new WKTPlayerEffect(WKTPlayerEffectId.DamageGripStrength, amount, flag: onlyToGrabbingHands), self);
            else
                player.DamageGripStrength(amount, onlyToGrabbingHands);
        }

        public static void AddGripStrength(ENT_Player player, float amount, bool onlyToGrabbingHands, bool food, Component? self) {
            if (TryGetRemote(self, out var proxy))
                SendEffect(proxy!.PlayerId, new WKTPlayerEffect(WKTPlayerEffectId.AddGripStrength, amount, flag: onlyToGrabbingHands), self);
            else
                player.AddGripStrength(amount, onlyToGrabbingHands, food);
        }

        public static void SplatterScreenBlood(ENT_Player player, int amount, Component? self) {
            if (TryGetRemote(self, out var proxy))
                SendEffect(proxy!.PlayerId, new WKTPlayerEffect(WKTPlayerEffectId.SplatterScreenBlood, amount), self);
            else
                player.SplatterScreenBlood(amount);
        }

        public static void SplatterScreenBloodColored(ENT_Player player, int amount, Color color, Component? self) {
            if (TryGetRemote(self, out var proxy))
                SendEffect(proxy!.PlayerId, new WKTPlayerEffect(WKTPlayerEffectId.SplatterScreenBlood, amount), self);
            else
                player.SplatterScreenBlood(amount, color);
        }

        public static void SplatterScreenBloodTagged(ENT_Player player, int amount, List<string> tags, Component? self) {
            if (TryGetRemote(self, out var proxy))
                SendEffect(proxy!.PlayerId, new WKTPlayerEffect(WKTPlayerEffectId.SplatterScreenBlood, amount), self);
            else
                player.SplatterScreenBlood(amount, tags);
        }

        #endregion

        #region Effects

        public static WKTPlayerEffect DamageEffect(Damageable.DamageInfo info) =>
            new(WKTPlayerEffectId.Damage, Mathf.Clamp(info.amount, 0f, WKTWire.MAX_AMOUNT), WKTWorldOffset.ToWire(info.position, WKTWorldOffset.Get()),
                ClampVector(info.force), false, info.type);

        public static WKTPlayerEffect KillEffect(string? type, Damageable.DamageInfo? info, Vector3 fallbackPosition) =>
            new(WKTPlayerEffectId.Kill, 0f, WKTWorldOffset.ToWire(info?.position ?? fallbackPosition, WKTWorldOffset.Get()), default, false, type);

        public static void SendEffect(byte playerId, in WKTPlayerEffect effect, Component? self = null) {
            if (WKTAttackModules.IsClientDecided(self)) return;
            var network = WKT.InstanceOrNull?.Network;
            if (network == null || network.Mode != NetworkMode.Host || !network.TryGetPlayer(playerId, out var player) || player == null) return;
            var writer = network.BeginMessage(WKTMessageId.PlayerEffect);
            effect.Write(writer);
            network.SendToPlayer(player, writer, SendType.Reliable);
        }

        public static void Apply(ENT_Player player, in WKTPlayerEffect effect) {
            switch (effect.Effect) {
                case WKTPlayerEffectId.Damage:
                    var viewers = WKTWorldSync.Instance?.Viewers;
                    var teethBite = string.Equals(effect.Text, c_teeth_damage, StringComparison.OrdinalIgnoreCase);
                    if (teethBite && viewers != null && viewers.TeethKills.IsDying) break;
                    var damage = Damageable.DamageInfo.CreateDamageInfo(effect.Amount, effect.Text);
                    damage.position = WKTWorldOffset.FromWire(effect.Position, WKTWorldOffset.Get());
                    damage.force = effect.Vector;
                    if (player.Damage(damage) && teethBite)
                        viewers?.OnLethalTeethBite(player);
                    break;
                case WKTPlayerEffectId.Kill:
                    var kill = Damageable.DamageInfo.CreateDamageInfo(0f, effect.Text);
                    kill.position = WKTWorldOffset.FromWire(effect.Position, WKTWorldOffset.Get());
                    player.Kill(effect.Text, kill);
                    break;
                case WKTPlayerEffectId.DropEverything:
                    s_dropEverything(player, effect.Flag, effect.Amount);
                    break;
                case WKTPlayerEffectId.Lock:
                    player.Lock();
                    break;
                case WKTPlayerEffectId.SetGravity:
                    player.SetGravity(effect.Flag);
                    break;
                case WKTPlayerEffectId.SetGravityMult:
                    player.SetGravityMult(effect.Amount);
                    break;
                case WKTPlayerEffectId.ScaleVelocityMagnitude:
                    player.ScaleVelocityMagnitude(effect.Amount);
                    break;
                case WKTPlayerEffectId.AddRotationVelocity:
                    player.AddRotationVelocity(effect.Vector);
                    break;
                case WKTPlayerEffectId.DamageGripStrength:
                    player.DamageGripStrength(effect.Amount, effect.Flag);
                    break;
                case WKTPlayerEffectId.AddGripStrength:
                    player.AddGripStrength(effect.Amount, effect.Flag);
                    break;
                case WKTPlayerEffectId.SplatterScreenBlood:
                    player.SplatterScreenBlood(Mathf.RoundToInt(effect.Amount));
                    break;
                case WKTPlayerEffectId.SetGrappled:
                    WKTNetIdentity? grappler = null;
                    WKTWorldSync.Instance?.TryGetIdentity(effect.Handle, out grappler);
                    player.SetGrappled(effect.Flag, grappler != null ? grappler.Entity as AIGameEntity.Grappler : null);
                    break;
                case WKTPlayerEffectId.AddForce:
                    player.AddForce(effect.Vector, effect.Flag ? c_resisted_source : string.Empty);
                    break;
                case WKTPlayerEffectId.SetDirectionalForce:
                    player.SetDirectionalForce(effect.Vector);
                    break;
                case WKTPlayerEffectId.DropHang:
                    player.DropHang(effect.Amount, canResist: effect.Flag);
                    break;
                case WKTPlayerEffectId.AddRoaches:
                    if (effect.Amount >= 1f)
                        CL_GameManager.AddRoaches(Mathf.CeilToInt(Mathf.RoundToInt(effect.Amount) * (1f + player.curBuffs.GetBuff(c_deposit_buff))));
                    break;
                case WKTPlayerEffectId.Buck:
                    player.Damage(Damageable.DamageInfo.CreateDamageInfo(effect.Amount, effect.Text));
                    CL_CameraControl.Shake(c_buck_shake);
                    player.DamageGripStrength(effect.Vector.x, onlyToGrabbingHands: true);
                    if (effect.Flag)
                        player.DropHang(c_buck_drop_cooldown);
                    break;
            }
        }

        private static Vector3 ClampVector(Vector3 vector) {
            var limit = WKTPlayerPose.MAX_COORDINATE;
            return new Vector3(Mathf.Clamp(vector.x, -limit, limit), Mathf.Clamp(vector.y, -limit, limit), Mathf.Clamp(vector.z, -limit, limit));
        }

        #endregion

        private static void Prune(int frame) {
            s_lastPrune = frame;
            s_pruneScratch.Clear();
            foreach (var pair in s_assignments) {
                if (frame - pair.Value.Frame > c_prune_interval)
                    s_pruneScratch.Add(pair.Key);
            }
            foreach (var id in s_pruneScratch) {
                s_assignments.Remove(id);
                s_pinned.Remove(id);
            }
        }

        private readonly struct Assignment {
            public readonly byte PlayerId;
            public readonly int Frame;

            public Assignment(byte playerId, int frame) {
                PlayerId = playerId;
                Frame = frame;
            }
        }
    }
}
