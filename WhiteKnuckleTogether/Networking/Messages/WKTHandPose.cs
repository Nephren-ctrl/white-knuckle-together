using System;
using UnityEngine;

namespace WhiteKnuckleTogether {
    public readonly struct WKTHandPose : IEquatable<WKTHandPose> {
        public const byte MAX_STAMINA = WKTFraction.MAX;
        public static readonly WKTHandPose Rested = new(false, Vector3.zero, MAX_STAMINA);

        public bool IsGrabbing { get; }
        public bool IsHanging { get; }
        public bool IsReaching { get; }
        public bool IsOpen { get; }
        public Vector3 Position { get; }
        public byte Stamina { get; }
        public float StaminaPercent => WKTFraction.ToFloat(Stamina);

        public WKTHandPose(bool isGrabbing, Vector3 position, byte stamina) : this(isGrabbing, position, stamina, false) { }

        public WKTHandPose(bool isGrabbing, Vector3 position, byte stamina, bool isHanging, bool isReaching = false, bool isOpen = false) {
            IsGrabbing = isGrabbing;
            IsHanging = isGrabbing && isHanging;
            IsReaching = !isGrabbing && isReaching;
            IsOpen = IsReaching && isOpen;
            Position = isGrabbing ? position : Vector3.zero;
            Stamina = stamina;
        }

        public WKTHandPose Shifted(Vector3 delta) => IsGrabbing ? new WKTHandPose(true, Position + delta, Stamina, IsHanging) : this;

        public static byte QuantizeStamina(float percent) => WKTFraction.Quantize(percent);

        public static bool IsValid(Vector3 position) =>
            WKTPlayerPose.IsCoordinate(position.x) && WKTPlayerPose.IsCoordinate(position.y) &&
            WKTPlayerPose.IsCoordinate(position.z);

        public static WKTHandPose Lerp(in WKTHandPose from, in WKTHandPose to, float t) {
            var stamina = WKTFraction.Lerp(from.Stamina, to.Stamina, t);
            var nearest = t >= 0.5f ? to : from;
            if (from.IsGrabbing && to.IsGrabbing)
                return new WKTHandPose(true, from.Position + (to.Position - from.Position) * t, stamina, nearest.IsHanging);
            return new WKTHandPose(nearest.IsGrabbing, nearest.Position, stamina, nearest.IsHanging, nearest.IsReaching, nearest.IsOpen);
        }

        public bool Equals(WKTHandPose other) =>
            IsGrabbing == other.IsGrabbing && IsHanging == other.IsHanging && IsReaching == other.IsReaching && IsOpen == other.IsOpen &&
            Position.Equals(other.Position) &&
            Stamina == other.Stamina;

        public override bool Equals(object? obj) => obj is WKTHandPose other && Equals(other);

        public override int GetHashCode() =>
            ((((IsGrabbing.GetHashCode() * 397 ^ IsHanging.GetHashCode()) * 397 ^ IsReaching.GetHashCode()) * 397 ^ IsOpen.GetHashCode()) * 397 ^
             Position.GetHashCode()) * 397 ^ Stamina;

        public override string ToString() =>
            IsGrabbing
                ? $"{(IsHanging ? "hanging" : "grabbing")} ({Position.x:F2}, {Position.y:F2}, {Position.z:F2}) stamina {Stamina}"
                : $"{(IsOpen ? "open" : IsReaching ? "reaching" : "free")} stamina {Stamina}";
    }
}
