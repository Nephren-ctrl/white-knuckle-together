using System;
using System.Collections.Generic;
using HarmonyLib;
using Steamworks.Data;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;
using Object = UnityEngine.Object;

namespace WhiteKnuckleTogether {
    /// <summary>
    /// The mass (death walls) in a synced co-op run. Since v0.70 a wall's speed depends on its player: it catches up the more
    /// levels behind that player it is, slows down near them and is held back by their mass resist. So only the host moves
    /// the walls in levels, for everyone:
    /// <list type="bullet">
    /// <item>The host's walls chase whoever is furthest back along the route (the earliest level any living player is in),
    /// as each wall chases its one player in singleplayer, held back by that player's mass resist.</item>
    /// <item>The host sends every running wall's spot and the path point it is on. Clients' managers never move a wall
    /// themselves: their walls follow the host's, start when the host's start and play each point's events as the host's
    /// wall reaches it.</item>
    /// <item>A wall already running is never started again (a trigger every player sets off would run it twice as fast).</item>
    /// </list>
    /// A chamber's walls are each machine's own, like its doors. Owned by <see cref="WKTWorldSync"/>.
    /// </summary>
    internal sealed class WKTDeathwalls {
        /// <summary>How often the host sends its walls.</summary>
        public const float SEND_RATE = 10f;
        /// <summary>How fast a client's wall closes the gap to the host's last spot, per second.</summary>
        public const float FOLLOW_SHARPNESS = 10f;
        /// <summary>How long a client waits before looking again for a wall of a level it has not built yet.</summary>
        private const float c_missing_retry_seconds = 1f;
        private static readonly AccessTools.FieldRef<DEN_DeathwallManager, List<DEN_Deathwall>> s_running =
            AccessTools.FieldRefAccess<DEN_DeathwallManager, List<DEN_Deathwall>>("runningDeathwalls");
        private readonly WKTWorldSync m_sync;
        private readonly WKTNetwork m_network;
        /// <summary>Started walls in levels, by content key, with the spot clients move them toward.</summary>
        private readonly Dictionary<ulong, Wall> m_walls = new();
        private readonly List<ulong> m_scratch = new();
        /// <summary>Whether each manager seen belongs to a chamber, by instance id.</summary>
        private readonly Dictionary<int, bool> m_inChamber = new();
        /// <summary>Client only: walls the host sent that are not here yet, by key, and when to look for them again.</summary>
        private readonly Dictionary<ulong, float> m_missing = new();
        private float m_nextSend;
        private int m_chasedFrame = -1;
        private Vector3 m_chasedPosition;
        private WorldLoader.LevelInfo? m_chasedLevel;
        /// <summary>The remote player chased, or <see cref="WKTEntityAuthority.NOBODY"/> for the host's own.</summary>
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

        /// <summary>Before a manager's <c>Update</c>. False on a client for walls in levels, which follow the host's instead.</summary>
        public static bool BeforeManagerUpdate(DEN_DeathwallManager manager) {
            var walls = WKTWorldSync.Instance?.Deathwalls;
            return walls == null || walls.m_sync.IsHost || walls.IsInChamber(manager);
        }

        /// <summary>Before a manager starts <paramref name="wall"/>. False for one already running, in a multiplayer run.</summary>
        public static bool BeforeStart(DEN_DeathwallManager manager, DEN_Deathwall wall) =>
            WKTWorldSync.Instance?.Deathwalls == null || !s_running(manager).Contains(wall);

        /// <summary>A wall started here (its <c>OnDeathwallStart</c>): clients now follow it, and the host sends it.</summary>
        public static void OnStarted(DEN_Deathwall wall) {
            var walls = WKTWorldSync.Instance?.Deathwalls;
            if (walls == null || wall.GetComponentInParent<M_Chamber>(true) != null || !WKTContentSeeding.TryGetKey(wall, out var key)) return;
            if (!walls.m_walls.ContainsKey(key))
                walls.m_walls.Add(key, new Wall(wall, wall.transform.position));
        }

        /// <summary>
        /// Replaces the local player's spot a manager's walls slow down near: on the host, the spot of whoever is furthest back.
        /// <paramref name="point"/> stays as it is outside a multiplayer run and on clients, whose managers do not move walls.
        /// </summary>
        public static Vector3 ChasedPoint(Vector3 point) {
            var walls = WKTWorldSync.Instance?.Deathwalls;
            if (walls == null || !walls.m_sync.IsHost) return point;
            walls.UpdateChased();
            return walls.m_chasedLevel != null ? walls.m_chasedPosition : point;
        }

        /// <summary>Replaces the local player's level a manager's walls catch up toward: on the host, the earliest level a living player is in.</summary>
        public static WorldLoader.LevelInfo? ChasedLevel(WorldLoader.BranchInfo branch) {
            var walls = WKTWorldSync.Instance?.Deathwalls;
            if (walls == null || !walls.m_sync.IsHost) return branch.currentLevel;
            walls.UpdateChased();
            return walls.m_chasedLevel ?? branch.currentLevel;
        }

        /// <summary>
        /// Replaces the local player's buff a manager's walls read (their mass resist): on the host, the chased player's, as their
        /// machine reports it.
        /// </summary>
        public static float ChasedBuff(GameEntity.EntityBuff buffs, string id) {
            var walls = WKTWorldSync.Instance?.Deathwalls;
            if (walls == null || !walls.m_sync.IsHost || id != WKTWorldPerkMath.MASS_RESIST_BUFF) return buffs.GetBuff(id);
            walls.UpdateChased();
            return walls.m_chasedRemote != WKTEntityAuthority.NOBODY && WKTPlayerPerks.TryGetMassBuffs(walls.m_chasedRemote, out var mass)
                ? mass.y
                : buffs.GetBuff(id);
        }

        /// <summary>Host: sends the walls. Client: moves each wall toward the host's last spot.</summary>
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

        /// <summary>Client only: the host's running walls.</summary>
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
                    // A wall the host started that never started here: started at its spot through its manager, as the host's
                    // was, so a client that takes over as host moves it on.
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

        /// <summary>Plays the events of the points the host's wall passed since this one did, as the game does on reaching each.</summary>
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

        /// <summary>Once per frame, whoever living is furthest back along the current branch: their spot and level.</summary>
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

        /// <summary>Chases the player at <paramref name="position"/> if they are in an earlier level than whoever is chased so far.</summary>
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
