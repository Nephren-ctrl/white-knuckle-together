using System.Collections.Generic;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal sealed class WKTDoorGrouping {
        public const float HYSTERESIS = 1.5f;
        public const float BEHIND_SECONDS = 1f;
        private readonly Dictionary<ulong, WKTGateLatch[]> m_latches = new();

        public void Evaluate(IReadOnlyList<WKTGroupGate> gates, IReadOnlyList<WKTGroupPlayer> players, float deltaTime, List<bool> open, List<bool> passed) {
            open.Clear();
            passed.Clear();
            for (var g = 0; g < gates.Count; g++) {
                var gate = gates[g];
                var latches = GetLatches(gate.Key);
                var living = 0;
                var through = 0;
                var blocked = false;
                for (var p = 0; p < players.Count; p++) {
                    var player = players[p];
                    if (!player.Alive) continue;
                    ref var latch = ref latches[player.Id];
                    var side = GetSide(player.Position, gate.ZoneMin, gate.ZoneMax);
                    if (side == WKTGateSide.Through && !CanReach(player.Room, gate.LevelRoom))
                        side = WKTGateSide.Near;
                    UpdateLatch(ref latch, side, player.Room, gate.Room, gate.Current, deltaTime);
                    living++;
                    if (latch.Through)
                        through++;
                    if (!blocked && !IsInside(player.Position, gate.ZoneMin, gate.ZoneMax) && IsInside(player.Position, gate.DoorwayMin, gate.DoorwayMax))
                        blocked = true;
                }
                var isPassed = living == 0 ? !gate.Current : through == living;
                passed.Add(isPassed);
                open.Add(Decide(isPassed, blocked, gate.Current));
            }
        }

        public void Forget(ulong key) => m_latches.Remove(key);

        public void Clear() => m_latches.Clear();

        public static bool CanReach(int playerRoom, int levelRoom) => playerRoom < 0 || levelRoom < 0 || playerRoom >= levelRoom - 1;

        public bool IsThrough(ulong key, byte playerId) => m_latches.TryGetValue(key, out var latches) && latches[playerId].Through;

        private WKTGateLatch[] GetLatches(ulong key) {
            if (m_latches.TryGetValue(key, out var latches)) return latches;
            latches = new WKTGateLatch[byte.MaxValue + 1];
            m_latches.Add(key, latches);
            return latches;
        }

        public static WKTGateSide GetSide(Vector3 position, Vector3 zoneMin, Vector3 zoneMax) {
            var overZone = position.x >= zoneMin.x && position.x <= zoneMax.x && position.z >= zoneMin.z && position.z <= zoneMax.z;
            if (overZone && position.y >= zoneMin.y) return WKTGateSide.Through;
            return position.y < zoneMin.y - HYSTERESIS ? WKTGateSide.Below : WKTGateSide.Near;
        }

        public static void UpdateLatch(ref WKTGateLatch latch, WKTGateSide side, int playerRoom, int gateRoom, bool gateOpen, float deltaTime) {
            if (!latch.Known) {
                latch.Known = true;
                latch.Through = side == WKTGateSide.Through ||
                    (side == WKTGateSide.Near && gateRoom >= 0 && (playerRoom > gateRoom || (!gateOpen && playerRoom == gateRoom)));
                latch.BehindTime = 0f;
                return;
            }
            if (side == WKTGateSide.Through) {
                latch.Through = true;
                latch.BehindTime = 0f;
                return;
            }
            if (!latch.Through) return;
            if (!IsTrulyBehind(side, playerRoom, gateRoom)) {
                latch.BehindTime = 0f;
                return;
            }
            latch.BehindTime += deltaTime;
            if (latch.BehindTime < BEHIND_SECONDS) return;
            latch.Through = false;
            latch.BehindTime = 0f;
        }

        public static bool IsTrulyBehind(WKTGateSide side, int playerRoom, int gateRoom) =>
            side == WKTGateSide.Below && (playerRoom < 0 || gateRoom < 0 || playerRoom < gateRoom);

        public static int RememberRoom(int room, ref int lastRoom) {
            if (room < 0) return lastRoom;
            lastRoom = room;
            return room;
        }

        public static bool Decide(bool passed, bool blocked, bool current) => !passed || (blocked && current);

        public static int GetGateRoom(int zoneRoom, int levelRoom) {
            if (levelRoom < 0) return zoneRoom;
            return zoneRoom < 0 ? levelRoom : Mathf.Clamp(zoneRoom, levelRoom - 1, levelRoom + 1);
        }

        private static bool IsInside(Vector3 position, Vector3 min, Vector3 max) =>
            position.x >= min.x && position.x <= max.x && position.y >= min.y && position.y <= max.y && position.z >= min.z && position.z <= max.z;
    }

    internal readonly struct WKTGroupGate {
        public readonly ulong Key;
        public readonly Vector3 ZoneMin;
        public readonly Vector3 ZoneMax;
        public readonly Vector3 DoorwayMin;
        public readonly Vector3 DoorwayMax;
        public readonly int Room;
        public readonly int LevelRoom;
        public readonly bool Current;

        public WKTGroupGate(ulong key, Vector3 zoneMin, Vector3 zoneMax, Vector3 doorwayMin, Vector3 doorwayMax, int room, bool current, int levelRoom = -1) {
            LevelRoom = levelRoom;
            Key = key;
            ZoneMin = zoneMin;
            ZoneMax = zoneMax;
            DoorwayMin = doorwayMin;
            DoorwayMax = doorwayMax;
            Room = room;
            Current = current;
        }
    }

    internal readonly struct WKTGroupPlayer {
        public readonly byte Id;
        public readonly Vector3 Position;
        public readonly int Room;
        public readonly bool Alive;

        public WKTGroupPlayer(byte id, Vector3 position, int room, bool alive) {
            Id = id;
            Position = position;
            Room = room;
            Alive = alive;
        }
    }

    internal enum WKTGateSide : byte {
        Near,
        Through,
        Below
    }

    internal struct WKTGateLatch {
        public bool Known;
        public bool Through;
        public float BehindTime;
    }
}
