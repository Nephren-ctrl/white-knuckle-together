using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public static class WKTWire {
        public const int VECTOR3_SIZE = sizeof(float) * 3;
        public const int QUATERNION_SIZE = sizeof(float) * 4;
        public const float MAX_AMOUNT = 1e6f;
        public const int MAX_ID_LENGTH = 96;
        public const int MAX_ITEM_DATA = 16;
        public const int MAX_PATH_LENGTH = 256;
        public const float MAX_SPEED = 500f;
        private const float c_unit_tolerance = 0.01f;

        public static void Put(NetDataWriter writer, Vector3 value) {
            writer.Put(value.x);
            writer.Put(value.y);
            writer.Put(value.z);
        }

        public static void Put(NetDataWriter writer, Quaternion value) {
            writer.Put(value.x);
            writer.Put(value.y);
            writer.Put(value.z);
            writer.Put(value.w);
        }

        public static bool TryGetPosition(NetDataReader reader, out Vector3 value) {
            value = default;
            if (reader.AvailableBytes < VECTOR3_SIZE) return false;
            value = new Vector3(reader.GetFloat(), reader.GetFloat(), reader.GetFloat());
            return WKTPlayerPose.IsCoordinate(value.x) && WKTPlayerPose.IsCoordinate(value.y) && WKTPlayerPose.IsCoordinate(value.z);
        }

        public static bool TryGetVelocity(NetDataReader reader, out Vector3 value) {
            value = default;
            if (reader.AvailableBytes < VECTOR3_SIZE) return false;
            value = new Vector3(reader.GetFloat(), reader.GetFloat(), reader.GetFloat());
            var sqr = value.x * value.x + value.y * value.y + value.z * value.z;
            return sqr <= MAX_SPEED * MAX_SPEED;
        }

        public static bool TryGetRotation(NetDataReader reader, out Quaternion value) {
            value = Quaternion.identity;
            if (reader.AvailableBytes < QUATERNION_SIZE) return false;
            var x = reader.GetFloat();
            var y = reader.GetFloat();
            var z = reader.GetFloat();
            var w = reader.GetFloat();
            var sqr = x * x + y * y + z * z + w * w;
            if (float.IsNaN(sqr) || sqr < 1f - c_unit_tolerance || sqr > 1f + c_unit_tolerance) return false;
            var length = Mathf.Sqrt(sqr);
            value = new Quaternion(x / length, y / length, z / length, w / length);
            return true;
        }

        public static bool TryGetAmount(NetDataReader reader, out float value) =>
            reader.TryGetFloat(out value) && value >= 0f && value <= MAX_AMOUNT;
    }
}
