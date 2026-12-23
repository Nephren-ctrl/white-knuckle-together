using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;
using SendType = Steamworks.Data.SendType;

namespace WhiteKnuckleTogether {
    public enum WKTMovingPartKind : byte {
        Door,
        Platform,
        Crane
    }

    internal sealed class WKTMovingParts {
        private const float c_send_interval = 0.1f;
        private const float c_platform_threshold = 0.01f;
        private const float c_crane_threshold = 0.01f;
        private static readonly AccessTools.FieldRef<VEH_Crane, float> s_craneAngle = AccessTools.FieldRefAccess<VEH_Crane, float>("curAngle");
        private static readonly AccessTools.FieldRef<VEH_Crane, float> s_craneTether = AccessTools.FieldRefAccess<VEH_Crane, float>("tetherDistanceTarget");
        private static readonly AccessTools.FieldRef<UT_Door, float> s_doorAmount = AccessTools.FieldRefAccess<UT_Door, float>("lerpAmount");
        private static readonly AccessTools.FieldRef<UT_Platform, float> s_platformSpeed = AccessTools.FieldRefAccess<UT_Platform, float>("moveSpeed");
        private readonly WKTNetwork m_network;
        private readonly Dictionary<UT_Door, float> m_movedDoors = new();
        private readonly Dictionary<ulong, UT_Platform> m_platforms = new();
        private readonly Dictionary<UT_Platform, (float Position, float Speed)> m_sentPlatforms = new();
        private readonly Dictionary<ulong, VEH_Crane> m_cranes = new();
        private readonly Dictionary<VEH_Crane, (float Angle, float Tether)> m_sentCranes = new();
        private readonly List<UT_Door> m_doorScratch = new();
        private float m_nextSend;
        private bool m_applying;

        public WKTMovingParts(WKTNetwork network) => m_network = network;

        public static bool IsApplying { get; private set; }

        public void Clear() {
            m_movedDoors.Clear();
            m_platforms.Clear();
            m_sentPlatforms.Clear();
            m_cranes.Clear();
            m_sentCranes.Clear();
        }

        public void OnLocalDoorMoved(UT_Door door) {
            if (!m_applying)
                m_movedDoors[door] = s_doorAmount(door);
        }

        public void Update(WKTDoorSync doors) {
            if (Time.unscaledTime < m_nextSend) return;
            m_nextSend = Time.unscaledTime + c_send_interval;
            if (m_movedDoors.Count > 0) {
                m_doorScratch.Clear();
                m_doorScratch.AddRange(m_movedDoors.Keys);
                foreach (var door in m_doorScratch) {
                    if (door != null && doors.TryGetDoorKey(door, out var key))
                        Send(WKTMovingPartKind.Door, key, s_doorAmount(door), 0f, null);
                }
                m_movedDoors.Clear();
            }
            if (m_network.Mode != NetworkMode.Host) return;
            foreach (var pair in m_platforms) {
                var platform = pair.Value;
                if (platform == null) continue;
                var state = (platform.curPosition, s_platformSpeed(platform));
                if (m_sentPlatforms.TryGetValue(platform, out var sent) && Mathf.Abs(sent.Position - state.Item1) < c_platform_threshold && sent.Speed == state.Item2) continue;
                m_sentPlatforms[platform] = state;
                Send(WKTMovingPartKind.Platform, pair.Key, state.Item1, state.Item2, null);
            }
            foreach (var pair in m_cranes) {
                var crane = pair.Value;
                if (crane == null) continue;
                var state = (s_craneAngle(crane), s_craneTether(crane));
                if (m_sentCranes.TryGetValue(crane, out var sent) && Mathf.Abs(sent.Angle - state.Item1) < c_crane_threshold &&
                    Mathf.Abs(sent.Tether - state.Item2) < c_crane_threshold) continue;
                m_sentCranes[crane] = state;
                Send(WKTMovingPartKind.Crane, pair.Key, state.Item1, state.Item2, null);
            }
        }

        public void IndexLevel(M_Level level) {
            foreach (var platform in level.GetComponentsInChildren<UT_Platform>(true)) {
                if (platform != null && WKTContentSeeding.TryGetKey(platform, out var key))
                    m_platforms[key] = platform;
            }
            foreach (var crane in level.GetComponentsInChildren<VEH_Crane>(true)) {
                if (crane != null && WKTContentSeeding.TryGetKey(crane, out var key))
                    m_cranes[key] = crane;
            }
        }

        private void Send(WKTMovingPartKind kind, ulong key, float value, float speed, WKTPlayer? except) {
            var writer = m_network.BeginMessage(WKTMessageId.MovingPart);
            writer.Put((byte)kind);
            writer.Put(key);
            writer.Put(value);
            writer.Put(speed);
            if (m_network.Mode == NetworkMode.Host)
                m_network.Broadcast(writer, SendType.Reliable, except);
            else
                m_network.SendToHost(writer, SendType.Reliable);
        }

        public void OnMessage(WKTPlayer sender, NetDataReader reader, WKTDoorSync doors) {
            if (!reader.TryGetByte(out var kindByte) || kindByte > (byte)WKTMovingPartKind.Crane || !reader.TryGetULong(out var key) ||
                !reader.TryGetFloat(out var value) || !reader.TryGetFloat(out var speed) || float.IsNaN(value) || float.IsNaN(speed)) return;
            var kind = (WKTMovingPartKind)kindByte;
            if (m_network.Mode == NetworkMode.Host) {
                if (sender.IsHost || kind != WKTMovingPartKind.Door) return;
                Send(kind, key, value, speed, sender);
            }
            else if (!sender.IsHost) return;
            m_applying = true;
            IsApplying = true;
            try {
                switch (kind) {
                    case WKTMovingPartKind.Door when doors.TryGetDoor(key, out var door):
                        MoveDoorTo(door!, Mathf.Clamp01(value));
                        break;
                    case WKTMovingPartKind.Platform when m_platforms.TryGetValue(key, out var platform) && platform != null:
                        platform.curPosition = value;
                        platform.SetMoveSpeed(speed);
                        break;
                    case WKTMovingPartKind.Crane when m_cranes.TryGetValue(key, out var crane) && crane != null:
                        s_craneAngle(crane) = value;
                        s_craneTether(crane) = speed;
                        break;
                }
            }
            finally {
                m_applying = false;
                IsApplying = false;
            }
        }

        private static void MoveDoorTo(UT_Door door, float amount) {
            if (door.moveSpeed <= 0f) return;
            var delta = (amount - s_doorAmount(door)) / door.moveSpeed;
            if (Mathf.Abs(delta) > 1e-5f)
                door.AddOpenAmount(delta);
        }
    }
}
