using System;
using UnityEngine;

namespace WhiteKnuckleTogether {
    public readonly struct WKTPlayerPose : IEquatable<WKTPlayerPose>, IWKTInterpolatable<WKTPlayerPose> {
        public const float MAX_PITCH = 90f;
        public const float MAX_COORDINATE = 1e7f;
        public const byte MAX_HEALTH = WKTFraction.MAX;

        public Vector3 Position { get; }
        public float Yaw { get; }
        public float Pitch { get; }
        public byte Crouch { get; }
        public float CrouchPercent => WKTFraction.ToFloat(Crouch);
        public WKTHandPose Left { get; }
        public WKTHandPose Right { get; }
        public WKTPlayerSounds Sounds { get; }
        public bool Dead { get; }
        public bool Grounded { get; }
        public byte Health { get; }
        public float HealthPercent => WKTFraction.ToFloat(Health);
        public WKTPlatformRef Platform { get; }

        public WKTPlayerPose(Vector3 position, float yaw, float pitch)
            : this(position, yaw, pitch, 0, WKTHandPose.Rested, WKTHandPose.Rested) { }

        public WKTPlayerPose(Vector3 position, float yaw, float pitch, in WKTHandPose left, in WKTHandPose right)
            : this(position, yaw, pitch, 0, left, right) { }

        public WKTPlayerPose(Vector3 position, float yaw, float pitch, byte crouch, in WKTHandPose left, in WKTHandPose right)
            : this(position, yaw, pitch, crouch, left, right, default) { }

        public WKTPlayerPose(Vector3 position, float yaw, float pitch, byte crouch, in WKTHandPose left, in WKTHandPose right,
                             in WKTPlayerSounds sounds, bool dead = false, byte health = MAX_HEALTH, bool grounded = false,
                             in WKTPlatformRef platform = default) {
            Dead = dead;
            Platform = platform;
            Grounded = grounded;
            Health = health;
            Position = position;
            Yaw = NormalizeYaw(yaw);
            Pitch = pitch;
            Crouch = crouch;
            Left = left;
            Right = right;
            Sounds = sounds;
        }

        public static bool IsValid(Vector3 position, float yaw, float pitch) =>
            IsCoordinate(position.x) && IsCoordinate(position.y) && IsCoordinate(position.z) &&
            !float.IsNaN(yaw) && !float.IsInfinity(yaw) && pitch >= -MAX_PITCH && pitch <= MAX_PITCH;

        public static float NormalizeYaw(float yaw) {
            var normalized = yaw % 360f;
            if (normalized < 0f)
                normalized += 360f;
            return normalized >= 360f ? 0f : normalized;
        }

        public static float DeltaYaw(float from, float to) {
            var delta = NormalizeYaw(to - from);
            return delta > 180f ? delta - 360f : delta;
        }

        public static byte QuantizeHealth(float health, float maxHealth) =>
            maxHealth > 0f ? WKTFraction.Quantize(health / maxHealth) : MAX_HEALTH;

        public static bool IsCoordinate(float value) => value >= -MAX_COORDINATE && value <= MAX_COORDINATE;

        public static WKTPlayerPose Lerp(in WKTPlayerPose from, in WKTPlayerPose to, float t) =>
            new(from.Position + (to.Position - from.Position) * t, from.Yaw + DeltaYaw(from.Yaw, to.Yaw) * t,
                from.Pitch + (to.Pitch - from.Pitch) * t, WKTFraction.Lerp(from.Crouch, to.Crouch, t),
                WKTHandPose.Lerp(from.Left, to.Left, t), WKTHandPose.Lerp(from.Right, to.Right, t),
                t >= 1f ? to.Sounds : from.Sounds, t >= 1f ? to.Dead : from.Dead, WKTFraction.Lerp(from.Health, to.Health, t),
                t >= 0.5f ? to.Grounded : from.Grounded, WKTPlatformRef.Lerp(from.Platform, to.Platform, t));

        public WKTPlayerPose WithPosition(Vector3 position) => new(position, Yaw, Pitch, Crouch, Left, Right, Sounds, Dead, Health, Grounded, Platform);

        public WKTPlayerPose Shifted(Vector3 delta) =>
            new(Position + delta, Yaw, Pitch, Crouch, Left.Shifted(delta), Right.Shifted(delta), Sounds, Dead, Health, Grounded, Platform);

        public WKTPlayerPose LerpTo(in WKTPlayerPose to, float t) => Lerp(this, to, t);

        public bool Equals(WKTPlayerPose other) =>
            Position.Equals(other.Position) && Yaw.Equals(other.Yaw) && Pitch.Equals(other.Pitch) && Crouch == other.Crouch &&
            Left.Equals(other.Left) && Right.Equals(other.Right) && Sounds.Equals(other.Sounds) && Dead == other.Dead &&
            Health == other.Health && Grounded == other.Grounded && Platform.Equals(other.Platform);

        public override bool Equals(object? obj) => obj is WKTPlayerPose other && Equals(other);

        public override int GetHashCode() {
            var hash = ((Position.GetHashCode() * 397 ^ Yaw.GetHashCode()) * 397 ^ Pitch.GetHashCode()) * 397 ^ Crouch;
            hash = ((hash * 397 ^ Left.GetHashCode()) * 397 ^ Right.GetHashCode()) * 397 ^ Sounds.GetHashCode();
            hash = ((hash * 397 ^ Health) * 2 + (Dead ? 1 : 0)) * 2 + (Grounded ? 1 : 0);
            return hash * 397 ^ Platform.GetHashCode();
        }

        public override string ToString() =>
            $"({Position.x:F2}, {Position.y:F2}, {Position.z:F2}) yaw {Yaw:F1} pitch {Pitch:F1} crouch {Crouch} left {Left} right {Right} {Sounds} health {Health}{(Dead ? " dead" : "")}{(Grounded ? " grounded" : "")}{(Platform.IsSet ? " " + Platform : "")}";
    }
}
