using System;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTRaceRules {
        public const byte NO_WINNER = byte.MaxValue;
        public const float GRACE_SECONDS = 10f;
        public const float ORB_SPEED = 12f;
        public const float ORB_SMOOTH_TIME = 0.6f;
        public const float CATCH_UP_PER_RADIUS = 4f;
        public const float MAX_LAG = 0.25f;
        public const float DAMAGE_DELAY_SECONDS = 1f;
        public const float MIN_DAMAGE_PER_SECOND = 0.02f;
        public const float MAX_DAMAGE_PER_SECOND = 0.202f;
        public const float RAMP_SECONDS = 9f;
        public const float DAMAGE_TICK_SECONDS = 0.5f;
        public const float CENTER_HEIGHT = 1f;

        public static Vector3 MoveOrb(Vector3 center, Vector3 target, ref Vector3 velocity, float radius, float deltaTime) {
            var lag = radius > 0f ? Vector3.Distance(center, target) / radius : 0f;
            var maxSpeed = ORB_SPEED * (1f + CATCH_UP_PER_RADIUS * lag);
            var moved = Vector3.SmoothDamp(center, target, ref velocity, ORB_SMOOTH_TIME, maxSpeed, deltaTime);
            return ClampLag(moved, target, radius);
        }

        public static Vector3 ClampLag(Vector3 center, Vector3 target, float radius) {
            var maxLag = MAX_LAG * radius;
            var offset = center - target;
            return offset.sqrMagnitude > maxLag * maxLag ? target + offset.normalized * maxLag : center;
        }

        public static float GetRadius(OrbRadiusId id) => id switch {
            OrbRadiusId.Small => 15f,
            OrbRadiusId.Large => 45f,
            _ => 30f
        };

        public static float GetDamagePerSecond(float secondsOutside) {
            if (!IsDamaging(secondsOutside)) return 0f;
            return Mathf.Lerp(MIN_DAMAGE_PER_SECOND, MAX_DAMAGE_PER_SECOND, Mathf.Clamp01((secondsOutside - DAMAGE_DELAY_SECONDS) / RAMP_SECONDS));
        }

        public static bool IsDamaging(float secondsOutside) => secondsOutside >= DAMAGE_DELAY_SECONDS;

        public static bool IsHurting(float secondsSinceStart) => secondsSinceStart >= GRACE_SECONDS;

        public static bool IsOutside(Vector3 position, Vector3 center, float radius) => (position - center).sqrMagnitude > radius * radius;

        public static int GetStandings(byte winner, ReadOnlySpan<byte> players, ReadOnlySpan<bool> dead, ReadOnlySpan<byte> eliminated, Span<byte> standings) {
            var count = 0;
            if (winner != NO_WINNER && players.IndexOf(winner) >= 0)
                standings[count++] = winner;
            for (var i = 0; i < players.Length; i++) {
                if (!dead[i] && players[i] != winner)
                    standings[count++] = players[i];
            }
            for (var i = eliminated.Length - 1; i >= 0; i--) {
                var id = eliminated[i];
                var index = players.IndexOf(id);
                if (id == winner || index < 0 || !dead[index] || standings.Slice(0, count).IndexOf(id) >= 0) continue;
                standings[count++] = id;
            }
            for (var i = 0; i < players.Length; i++) {
                if (dead[i] && players[i] != winner && standings.Slice(0, count).IndexOf(players[i]) < 0)
                    standings[count++] = players[i];
            }
            return count;
        }

        public static bool IsDecided(int started, int alive, byte lastAlive, out byte winner) {
            winner = NO_WINNER;
            if (alive == 0) return true;
            if (started < 2 || alive > 1) return false;
            winner = lastAlive;
            return true;
        }
    }
}
