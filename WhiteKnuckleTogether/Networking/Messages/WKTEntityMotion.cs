using UnityEngine;

namespace WhiteKnuckleTogether {
    public readonly struct WKTEntityMotion {
        public Vector3 Velocity { get; }
        public Vector3 AngularVelocity { get; }
        public byte Engaged { get; }

        public WKTEntityMotion(Vector3 velocity, Vector3 angularVelocity, byte engaged) {
            Velocity = velocity;
            AngularVelocity = angularVelocity;
            Engaged = engaged;
        }
    }
}
