using System;
using System.Collections.Generic;
using HarmonyLib;
using Steamworks.Data;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;
using Object = UnityEngine.Object;

namespace WhiteKnuckleTogether {
    internal sealed class WKTDeathwalls {
        public const float SEND_RATE = 10f;
        public const float FOLLOW_SHARPNESS = 10f;
        private const float c_missing_retry_seconds = 1f;
        private static readonly AccessTools.FieldRef<DEN_DeathwallManager, List<DEN_Deathwall>> s_running =
            AccessTools.FieldRefAccess<DEN_DeathwallManager, List<DEN_Deathwall>>("runningDeathwalls");
        private readonly WKTWorldSync m_sync;
        private readonly WKTNetwork m_network;
        private readonly Dictionary<ulong, Wall> m_walls = new();
        private readonly List<ulong> m_scratch = new();
        private readonly Dictionary<int, bool> m_inChamber = new();
        private readonly Dictionary<ulong, float> m_missing = new();
        private float m_nextSend;
        private int m_chasedFrame = -1;
        private Vector3 m_chasedPosition;
        private WorldLoader.LevelInfo? m_chasedLevel;
        private byte m_chasedRemote = WKTEntityAuthority.NOBODY;

        public WKTDeathwalls(WKTWorldSync sync, WKTNetwork network) {
            m_sync = sync;
            m_network = network;
        }

        public void Clear() {
            m_walls.Clear();
            m_inChamber.Clear();
            m_missing.Clear();
            m_chasedFrame = -1;
            m_chasedLevel = null;
        }

        public static bool BeforeManagerUpdate(DEN_DeathwallManager manager) {
            var walls = WKTWorldSync.Instance?.Deathwalls;
            return walls == null || walls.m_sync.IsHost || walls.IsInChamber(manager);
        }

        public static bool BeforeStart(DEN_DeathwallManager manager, DEN_Deathwall wall) =>
            WKTWorldSync.Instance?.Deathwalls == null || !s_running(manager).Contains(wall);

        public static void OnStarted(DEN_Deathwall wall) {
            var walls = WKTWorldSync.Instance?.Deathwalls;
            if (walls == null || wall.GetComponentInParent<M_Chamber>(true) != null || !WKTContentSeeding.TryGetKey(wall, out var key)) return;
            if (!walls.m_walls.ContainsKey(key))
                walls.m_walls.Add(key, new Wall(wall, wall.transform.position));
        }

        public static Vector3 ChasedPoint(Vector3 point) {
            var walls = WKTWorldSync.Instance?.Deathwalls;
            if (walls == null || !walls.m_sync.IsHost) return point;
            walls.UpdateChased();
            return walls.m_chasedLevel != null ? walls.m_chasedPosition : point;
        }

        public static WorldLoader.LevelInfo? ChasedLevel(WorldLoader.BranchInfo branch) {
            var walls = WKTWorldSync.Instance?.Deathwalls;
            if (walls == null || !walls.m_sync.IsHost) return branch.currentLevel;
            walls.UpdateChased();
            return walls.m_chasedLevel ?? branch.currentLevel;
        }

        public static float ChasedBuff(GameEntity.EntityBuff buffs, string id) {
            var walls = WKTWorldSync.Instance?.Deathwalls;
            if (walls == null || !walls.m_sync.IsHost || id != WKTWorldPerkMath.MASS_RESIST_BUFF) return buffs.GetBuff(id);
            walls.UpdateChased();
            return walls.m_chasedRemote != WKTEntityAuthority.NOBODY && WKTPlayerPerks.TryGetMassBuffs(walls.m_chasedRemote, out var mass)
                ? mass.y
                : buffs.GetBuff(id);
        }

        public void Update() {
            if (m_walls.Count == 0) return;
            if (m_sync.IsHost) {
                if (Time.unscaledTime < m_nextSend) return;
                m_nextSend = Time.unscaledTime + 1f / SEND_RATE;
                Send();
                return;
            }
            var blend = 1f - Mathf.Exp(-FOLLOW_SHARPNESS * Time.deltaTime);
            foreach (var wall in m_walls.Values) {
                if (wall.Component == null || !wall.Component.isActiveAndEnabled) continue;
                var transform = wall.Component.transform;
                transform.position = Vector3.Lerp(transform.position, wall.Target, blend);
            }
        }

        public void OnStates(WKTPlayer sender, NetDataReader reader) {
            if (m_sync.IsHost || !sender.IsHost || !reader.TryGetByte(out var count)) return;
            var offset = WKTWorldOffset.Get();
            for (var i = 0; i < count; i++) {
                if (!reader.TryGetULong(out var key) || !reader.TryGetUShort(out var pointIndex) || !WKTWire.TryGetPosition(reader, out var wirePosition)) return;
                var position = WKTWorldOffset.FromWire(wirePosition, offset);
                if (!m_walls.TryGetValue(key, out var wall) || wall.Component == null) {
                    if (m_missing.TryGetValue(key, out var retry) && Time.unscaledTime < retry) continue;
                    if (FindWall(key) is not { } found) {
                        m_missing[key] = Time.unscaledTime + c_missing_retry_seconds;
                        continue;
                    }
                    m_missing.Remove(key);
                    found.transform.position = position;
                    DEN_DeathwallManager.ForceStart(found);
                    if (!m_walls.ContainsKey(key))
                        found.OnDeathwallStart();
                    if (!m_walls.TryGetValue(key, out wall)) continue;
                }
                wall.Target = position;
                ReachPoints(wall.Component, pointIndex);
            }
        }

        private void Send() {
            m_scratch.Clear();
            foreach (var pair in m_walls) {
                if (pair.Value.Component == null)
                    m_scratch.Add(pair.Key);
            }
            foreach (var key in m_scratch)
                m_walls.Remove(key);
            if (m_walls.Count == 0) return;
            var writer = m_network.BeginMessage(WKTMessageId.DeathwallStates);
            var count = Math.Min(m_walls.Count, byte.MaxValue);
            writer.Put((byte)count);
            var offset = WKTWorldOffset.Get();
            var written = 0;
            foreach (var pair in m_walls) {
                if (written++ == count) break;
                var wall = pair.Value.Component;
                writer.Put(pair.Key);
                writer.Put((ushort)Mathf.Clamp(wall.pointIndex, 0, ushort.MaxValue));
                WKTWire.Put(writer, WKTWorldOffset.ToWire(wall.transform.position, offset));
            }
            m_network.Broadcast(writer, SendType.Unreliable);
        }

        private static void ReachPoints(DEN_Deathwall wall, int hostIndex) {
            var points = wall.points;
            if (points == null) return;
            var target = Mathf.Min(hostIndex, points.Count);
            while (wall.pointIndex < target) {
                var point = points[wall.pointIndex];
                wall.pointIndex++;
                if (point == null) continue;
                point.onReached?.Invoke();
                point.onReached = null;
            }
        }

        private static DEN_Deathwall? FindWall(ulong key) {
            foreach (var wall in Object.FindObjectsByType<DEN_Deathwall>(FindObjectsInactive.Include, FindObjectsSortMode.None)) {
                if (wall != null && WKTContentSeeding.TryGetKey(wall, out var wallKey) && wallKey == key && wall.GetComponentInParent<M_Chamber>(true) == null)
                    return wall;
            }
            return null;
        }

        private bool IsInChamber(DEN_DeathwallManager manager) {
            var id = manager.GetInstanceID();
            if (m_inChamber.TryGetValue(id, out var inChamber)) return inChamber;
            inChamber = manager.GetComponentInParent<M_Chamber>(true) != null;
            m_inChamber[id] = inChamber;
            return inChamber;
        }

        private void UpdateChased() {
            if (m_chasedFrame == Time.frameCount) return;
            m_chasedFrame = Time.frameCount;
            m_chasedLevel = null;
            m_chasedRemote = WKTEntityAuthority.NOBODY;
            var tracker = WorldLoader.instance != null ? WorldLoader.instance.GetCurrentBranch()?.levelTracker : null;
            if (tracker == null || tracker.Count == 0) return;
            var earliest = int.MaxValue;
            if (ENT_Player.playerObject is { dead: false } local)
                Consider(tracker, local.transform.position, WKTEntityAuthority.NOBODY, ref earliest);
            for (var i = 0; i < WKTPlayerPositions.RemoteCount; i++) {
                if (!WKTPlayerPositions.IsRemoteDead(i))
                    Consider(tracker, WKTPlayerPositions.GetRemotePosition(i), WKTPlayerPositions.GetRemoteId(i), ref earliest);
            }
        }

        private void Consider(List<WorldLoader.LevelInfo> tracker, Vector3 position, byte remote, ref int earliest) {
            var level = WKTHostStreaming.FindClosestLevel(tracker, position);
            var built = level?.GetLevel();
            if (built == null) return;
            var index = built.transform.GetSiblingIndex();
            if (index >= earliest) return;
            earliest = index;
            m_chasedLevel = level;
            m_chasedPosition = position;
            m_chasedRemote = remote;
        }

        private sealed class Wall {
            public readonly DEN_Deathwall Component;
            public Vector3 Target;

            public Wall(DEN_Deathwall component, Vector3 target) {
                Component = component;
                Target = target;
            }
        }
    }
}
