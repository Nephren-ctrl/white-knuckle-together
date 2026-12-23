using UnityEngine;

namespace WhiteKnuckleTogether {
    public readonly struct WKTRopeSample : IWKTInterpolatable<WKTRopeSample> {
        public readonly int From;
        public readonly int To;
        public readonly float T;
        public readonly Vector3 Velocity;

        public WKTRopeSample(int slot, Vector3 end, Vector3 velocity) : this(slot, slot, 0f, end, velocity) { }

        private WKTRopeSample(int from, int to, float t, Vector3 end, Vector3 velocity) {
            From = from;
            To = to;
            T = t;
            Position = end;
            Velocity = velocity;
        }

        public Vector3 Position { get; }

        public WKTRopeSample LerpTo(in WKTRopeSample to, float t) =>
            new(From, to.From, t, Position + (to.Position - Position) * t, Velocity + (to.Velocity - Velocity) * t);

        public WKTRopeSample WithPosition(Vector3 position) => this;
    }
}
