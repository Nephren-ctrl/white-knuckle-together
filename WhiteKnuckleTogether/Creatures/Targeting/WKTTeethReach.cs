using System.Collections.Generic;
using Pathfinding;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTTeethReach {
        public const float REACH_DISTANCE = 3f;
        public const float GOAL_DISTANCE = 2f;
        public const float FORGET_SECONDS = 12f;
        public const float PROBE_INTERVAL = 2f;
        public const float PROBE_RANGE = 80f;
        private static readonly Dictionary<(int Teeth, byte Player), float> s_unreachable = new();
        private static readonly HashSet<(int Teeth, byte Player)> s_probing = new();
        private static float s_nextProbe;

        public static void Reset() {
            s_unreachable.Clear();
            s_probing.Clear();
            s_nextProbe = 0f;
        }

        public static bool? Judges(bool failed, Vector3 goal, Vector3 end, Vector3 target) {
            if ((goal - target).sqrMagnitude > GOAL_DISTANCE * GOAL_DISTANCE) return null;
            return !failed && (end - goal).sqrMagnitude <= REACH_DISTANCE * REACH_DISTANCE;
        }

        public static void OnPathComplete(DEN_Teeth teeth, bool failed, Vector3 goal, Vector3 end) {
            var target = teeth.target;
            if (target == null || Judges(failed, goal, end, target.position) is not { } reached) return;
            Mark((teeth.GetInstanceID(), WKTTargets.TargetOf(teeth)), reached);
        }

        public static void Probe(List<WKTNetIdentity> teeth) {
            if (!WKTPlayerPositions.IsCoveringAllPlayers || Time.time < s_nextProbe || AstarPath.active == null) return;
            s_nextProbe = Time.time + PROBE_INTERVAL;
            foreach (var identity in teeth) {
                if (identity == null || identity.IsPuppet || identity.Entity is not DEN_Teeth entity || !entity.isActiveAndEnabled) continue;
                var tags = entity.TryGetComponent<Seeker>(out var seeker) ? seeker.traversableTags : -1;
                if (ENT_Player.playerObject is { dead: false } local)
                    StartProbe(entity, WKTTargets.LOCAL, local.transform.position, tags);
                for (var i = 0; i < WKTPlayerPositions.RemoteCount; i++) {
                    if (!WKTPlayerPositions.IsRemoteDead(i))
                        StartProbe(entity, WKTPlayerPositions.GetRemoteId(i), WKTPlayerPositions.GetRemotePosition(i), tags);
                }
            }
        }

        public static bool IsUnreachable(Component teeth, byte playerId) =>
            s_unreachable.Count > 0 && s_unreachable.TryGetValue((teeth.GetInstanceID(), playerId), out var until) && until > Time.time;

        public static bool HasUnreachable(Component teeth) {
            if (s_unreachable.Count == 0) return false;
            var id = teeth.GetInstanceID();
            var now = Time.time;
            foreach (var pair in s_unreachable) {
                if (pair.Key.Teeth == id && pair.Value > now) return true;
            }
            return false;
        }

        private static void StartProbe(DEN_Teeth teeth, byte playerId, Vector3 target, int tags) {
            var from = teeth.transform.position;
            if ((target - from).sqrMagnitude > PROBE_RANGE * PROBE_RANGE) return;
            var key = (teeth.GetInstanceID(), playerId);
            if (!s_probing.Add(key)) return;
            var path = ABPath.Construct(from, target, p => OnProbed(key, p));
            path.enabledTags = tags;
            AstarPath.StartPath(path);
        }

        private static void OnProbed((int Teeth, byte Player) key, Path path) {
            if (!s_probing.Remove(key) || path is not ABPath probe) return;
            Mark(key, Judges(probe.error, probe.originalEndPoint, probe.endPoint, probe.originalEndPoint) == true);
        }

        private static void Mark((int Teeth, byte Player) key, bool reached) {
            if (reached)
                s_unreachable.Remove(key);
            else
                s_unreachable[key] = Time.time + FORGET_SECONDS;
        }
    }
}
