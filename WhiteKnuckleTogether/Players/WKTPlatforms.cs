using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal sealed class WKTPlatforms {
        public const float MAX_CORRECTION = 6f;
        public const float MOVING_HOLD_SECONDS = 1f;
        public const float MOVING_SPEED = 0.05f;
        public const ulong DIVER_KEY = ulong.MaxValue;
        private const int c_max_search_depth = 24;
        private const int c_max_cached = 64;
        private const float c_retry_seconds = 1f;
        private static readonly AccessTools.FieldRef<ENT_Player, SoftParent?> s_softParent = AccessTools.FieldRefAccess<ENT_Player, SoftParent?>("softParent");
        private readonly ushort[] m_indices = new ushort[WKTPlatformRef.MAX_DEPTH];
        private readonly Dictionary<WKTPlatformRef, (Transform? Transform, float RetryAt)> m_resolved = new();
        private Transform? m_lastPlatform;
        private WKTPlatformRef m_lastFrame;
        private Vector3 m_lastPosition;
        private Quaternion m_lastRotation;
        private float m_lastTime;
        private float m_movingUntil;
        private Transform? m_fixedPlatform;
        private Vector3 m_fixedLocal;

        public void SampleFixed(ENT_Player player) {
            m_fixedPlatform = GetPlatform(player);
            if (m_fixedPlatform != null)
                m_fixedLocal = m_fixedPlatform.InverseTransformPoint(player.transform.position);
        }

        public WKTPlatformRef GetLocal(ENT_Player player) {
            var platform = GetPlatform(player);
            if (platform == null) return default;
            var now = Time.unscaledTime;
            platform.GetPositionAndRotation(out var position, out var rotation);
            if (platform != m_lastPlatform) {
                m_lastPlatform = platform;
                m_lastFrame = TryDescribe(platform, out var frame) ? frame : default;
                m_movingUntil = 0f;
            }
            else if (IsMoving(m_lastPosition, m_lastRotation, position, rotation, now - m_lastTime))
                m_movingUntil = now + MOVING_HOLD_SECONDS;
            m_lastPosition = position;
            m_lastRotation = rotation;
            m_lastTime = now;
            if (!m_lastFrame.IsSet || now >= m_movingUntil) return default;
            var frameRef = m_lastFrame;
            var local = platform == m_fixedPlatform ? m_fixedLocal : platform.InverseTransformPoint(player.transform.position);
            return new WKTPlatformRef(frameRef.LevelKey, frameRef.Depth, frameRef.PathLow, frameRef.PathHigh, frameRef.NameHash, local);
        }

        public WKTPlayerPose PlaceOnPlatform(in WKTPlayerPose pose, float worldOffset) {
            if (!pose.Platform.IsSet || !TryResolve(pose.Platform, out var platform)) return pose;
            var world = pose.Position;
            world.y += worldOffset;
            var delta = platform.TransformPoint(pose.Platform.Local) - world;
            return pose.Platform.LevelKey == DIVER_KEY || IsTrusted(delta) ? pose.Shifted(delta) : pose;
        }

        public static bool IsMoving(Vector3 fromPosition, Quaternion fromRotation, Vector3 toPosition, Quaternion toRotation, float deltaTime) {
            if (deltaTime <= 0f) return false;
            var limit = MOVING_SPEED * deltaTime;
            return (toPosition - fromPosition).sqrMagnitude > limit * limit || Quaternion.Angle(fromRotation, toRotation) * Mathf.Deg2Rad > limit;
        }

        public static bool IsTrusted(Vector3 delta) => delta.sqrMagnitude <= MAX_CORRECTION * MAX_CORRECTION;

        public void Clear() {
            m_resolved.Clear();
            m_lastPlatform = null;
            m_lastFrame = default;
            m_fixedPlatform = null;
        }

        private static Transform? GetPlatform(ENT_Player player) {
            var softParent = s_softParent(player);
            if (softParent != null && softParent.IsParented()) {
                var parent = softParent.GetParent();
                if (parent != null) return parent;
            }
            foreach (var hand in player.hands) {
                if (hand != null && IsOnHandhold(hand))
                    return hand.handhold.transform;
            }
            return null;
        }

        public static bool IsOnHandhold(ENT_Player.Hand hand) =>
            hand.handhold != null && (hand.IsHanging() || hand.interactState == ENT_Player.InteractType.hold);

        public bool TryDescribe(Transform platform, out WKTPlatformRef frame) {
            frame = default;
            var depth = 0;
            var current = platform;
            var diver = DEN_HadalDiver.instance != null ? DEN_HadalDiver.instance.transform : null;
            for (var step = 0; step < c_max_search_depth && current != null; step++) {
                var levelKey = DIVER_KEY;
                if (current == diver || (current.TryGetComponent<M_Level>(out var level) && WKTContentSeeding.TryGetLevelKey(level, out levelKey))) {
                    var pathLow = 0UL;
                    var pathHigh = 0UL;
                    for (var i = 0; i < depth; i++)
                        WKTPlatformRef.SetIndex(ref pathLow, ref pathHigh, i, m_indices[depth - 1 - i]);
                    frame = new WKTPlatformRef(levelKey, (byte)depth, pathLow, pathHigh, GetNameHash(platform), Vector3.zero);
                    return true;
                }
                if (depth == WKTPlatformRef.MAX_DEPTH) return false;
                var index = current.GetSiblingIndex();
                if (index > ushort.MaxValue) return false;
                m_indices[depth++] = (ushort)index;
                current = current.parent;
            }
            return false;
        }

        public bool TryResolve(in WKTPlatformRef platform, out Transform transform) {
            var frame = new WKTPlatformRef(platform.LevelKey, platform.Depth, platform.PathLow, platform.PathHigh, platform.NameHash, Vector3.zero);
            var now = Time.unscaledTime;
            if (m_resolved.TryGetValue(frame, out var cached)) {
                if (cached.Transform != null) {
                    transform = cached.Transform;
                    return true;
                }
                if (cached.Transform is null && now < cached.RetryAt) {
                    transform = null!;
                    return false;
                }
            }
            if (m_resolved.Count >= c_max_cached)
                m_resolved.Clear();
            var found = Walk(frame);
            m_resolved[frame] = (found, now + c_retry_seconds);
            transform = found!;
            return found != null;
        }

        private static Transform? Walk(in WKTPlatformRef frame) {
            Transform current;
            if (frame.LevelKey == DIVER_KEY) {
                if (DEN_HadalDiver.instance == null) return null;
                current = DEN_HadalDiver.instance.transform;
            }
            else if (WKTContentSeeding.TryGetLevel(frame.LevelKey, out var level))
                current = level!.transform;
            else
                return null;
            for (var i = 0; i < frame.Depth; i++) {
                var index = frame.GetIndex(i);
                if (index >= current.childCount) return null;
                current = current.GetChild(index);
            }
            return GetNameHash(current) == frame.NameHash ? current : null;
        }

        private static uint GetNameHash(Transform transform) => (uint)WKTStableHash.Of(transform.name);
    }
}
