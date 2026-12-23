using System;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTGooRubberband {
        public const float FOLLOW_RATE = 12f;
        public const float LOG_INTERVAL = 5f;
        private static readonly float[] s_remoteHeights = new float[WKTLobbyConsts.MAX_PLAYERS];
        private static readonly bool[] s_remoteDead = new bool[WKTLobbyConsts.MAX_PLAYERS];
        private static float s_followHeight;
        private static int s_followFrame = -1;
        private static float s_followTarget;
        private static float s_nextLog;
        private static readonly StringBuilder s_log = new();

        public static float Distance(float localDistance, DEN_DeathFloor self) {
            if (!WKTPlayerPositions.IsCoveringAllPlayers) return localDistance;
            var local = ENT_Player.playerObject;
            var localAlive = local != null && !local.dead;
            var localHeight = local != null ? local.transform.position.y : 0f;
            if (!TryGetFollowHeight(localAlive, localHeight, out var height)) return localDistance;
            var distance = Above(self.transform.position.y, height);
            LogIfDue(self, height, distance, localAlive, localHeight);
            return distance;
        }

        public static float TravelDistance(float localTravel, DEN_DeathFloor self) {
            var local = ENT_Player.playerObject;
            if (!WKTPlayerPositions.IsCoveringAllPlayers || local == null || self == null) return localTravel;
            var localHeight = local.transform.position.y;
            return TryGetFollowHeight(!local.dead, localHeight, out var height) ? localTravel + (height - localHeight) : localTravel;
        }

        private static bool TryGetFollowHeight(bool localAlive, float localHeight, out float height) {
            var count = CollectRemotes();
            if (!TryGetReference(GetFollow(), localAlive, localHeight, s_remoteHeights.AsSpan(0, count), s_remoteDead.AsSpan(0, count), out var target)) {
                s_followFrame = -1;
                height = 0f;
                return false;
            }
            s_followTarget = target;
            var frame = Time.frameCount;
            if (frame != s_followFrame) {
                s_followHeight = s_followFrame >= 0 && frame - s_followFrame == 1 ? StepFollow(s_followHeight, target, Time.deltaTime) : target;
                s_followFrame = frame;
            }
            height = s_followHeight;
            return true;
        }

        public static float StepFollow(float current, float target, float deltaTime) => Mathf.MoveTowards(current, target, FOLLOW_RATE * deltaTime);

        public static float TravelDistance(GooFollowId follow, float localTravel, bool localAlive, float localHeight, ReadOnlySpan<float> remoteHeights,
                                           ReadOnlySpan<bool> remoteDead) =>
            TryGetReference(follow, localAlive, localHeight, remoteHeights, remoteDead, out var reference) ? localTravel + (reference - localHeight) : localTravel;

        private static int CollectRemotes() {
            var count = WKTPlayerPositions.RemoteCount;
            for (var i = 0; i < count; i++) {
                s_remoteHeights[i] = WKTPlayerPositions.GetRemotePosition(i).y;
                s_remoteDead[i] = WKTPlayerPositions.IsRemoteDead(i);
            }
            return count;
        }

        private static GooFollowId GetFollow() => WKT.InstanceOrNull?.Network.Session.GooFollow ?? default;

        public static float Distance(GooFollowId follow, float gooHeight, float localDistance, bool localAlive, float localHeight,
                                     ReadOnlySpan<float> remoteHeights, ReadOnlySpan<bool> remoteDead) =>
            TryGetReference(follow, localAlive, localHeight, remoteHeights, remoteDead, out var reference) ? Above(gooHeight, reference) : localDistance;

        private static float Above(float gooHeight, float height) => Math.Max(height - gooHeight, 0f);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void LogIfDue(DEN_DeathFloor goo, float height, float distance, bool localAlive, float localHeight) {
            if (Time.unscaledTime < s_nextLog) return;
            s_nextLog = Time.unscaledTime + LOG_INTERVAL;
            s_log.Clear();
            s_log.Append("Goo follows ").Append(GetFollow()).Append(": goo y ").Append(goo.transform.position.y.ToString("F1"))
                .Append(", followed ").Append(height.ToString("F1")).Append(" (players at ").Append(s_followTarget.ToString("F1"))
                .Append("), distance ").Append(distance.ToString("F1")).Append(", natural speed ").Append(goo.speed.ToString("F3"))
                .Append('/').Append(goo.maxSpeed.ToString("F3")).Append(", travel ").Append(CL_GameManager.GetPlayerTravelDistance().ToString("F1"))
                .Append(". Local ").Append(localHeight.ToString("F1")).Append(localAlive ? string.Empty : " dead");
            for (var i = 0; i < WKTPlayerPositions.RemoteCount; i++) {
                s_log.Append(", player ").Append(WKTPlayerPositions.GetRemoteId(i)).Append(' ')
                    .Append(WKTPlayerPositions.GetRemotePosition(i).y.ToString("F1")).Append(WKTPlayerPositions.IsRemoteDead(i) ? " dead" : string.Empty);
            }
            WKT.Instance.Logger.LogInfo(s_log.Append('.').ToString());
        }

        private static bool TryGetReference(GooFollowId follow, bool localAlive, float localHeight, ReadOnlySpan<float> remoteHeights,
                                            ReadOnlySpan<bool> remoteDead, out float reference) {
            var count = 0;
            var lowest = float.PositiveInfinity;
            var highest = float.NegativeInfinity;
            var sum = 0d;
            if (localAlive)
                Add(localHeight, ref count, ref lowest, ref highest, ref sum);
            for (var i = 0; i < remoteHeights.Length; i++) {
                if (!remoteDead[i])
                    Add(remoteHeights[i], ref count, ref lowest, ref highest, ref sum);
            }
            reference = follow switch {
                GooFollowId.Average => (float)(sum / count),
                GooFollowId.Highest => highest,
                _ => lowest
            };
            return count > 0;
        }

        private static void Add(float height, ref int count, ref float lowest, ref float highest, ref double sum) {
            count++;
            sum += height;
            if (height < lowest)
                lowest = height;
            if (height > highest)
                highest = height;
        }
    }
}
