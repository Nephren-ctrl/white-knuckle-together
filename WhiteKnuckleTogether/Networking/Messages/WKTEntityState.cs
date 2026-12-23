using System;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public struct WKTEntityState {
        public const ushort FLAG_POSE = 1 << 0;
        public const ushort FLAG_HEALTH = 1 << 1;
        public const ushort FLAG_ANIMATOR = 1 << 2;
        public const ushort FLAG_DEAD = 1 << 3;
        public const ushort FLAG_ANIMATOR_STATES = 1 << 4;
        public const ushort FLAG_AI = 1 << 5;
        public const ushort FLAG_VELOCITY = 1 << 6;
        public const ushort FLAG_ENGAGED = 1 << 7;
        public const ushort FLAG_PLATFORM = 1 << 8;
        public const int MAX_ANIMATOR_VALUES = 16;
        public const int MAX_ANIMATOR_LAYERS = 4;
        public const int HEADER_SIZE = sizeof(ushort) + sizeof(byte);
        public const int MAX_ENTRY_SIZE = sizeof(ushort) + sizeof(ushort) + WKTWire.VECTOR3_SIZE + WKTWire.QUATERNION_SIZE + WKTPlatformRef.MAX_SIZE +
            sizeof(float) + sizeof(byte) + sizeof(float) * MAX_ANIMATOR_VALUES + sizeof(byte) + sizeof(int) * MAX_ANIMATOR_LAYERS + sizeof(byte) +
            WKTWire.VECTOR3_SIZE * 2 + sizeof(byte);
        public const int MAX_PACKET_SIZE = 1100;
        private const ushort c_known_flags = FLAG_POSE | FLAG_HEALTH | FLAG_ANIMATOR | FLAG_DEAD | FLAG_ANIMATOR_STATES | FLAG_AI |
            FLAG_VELOCITY | FLAG_ENGAGED | FLAG_PLATFORM;
        private const float c_max_health = 1e7f;

        public ushort Handle;
        public ushort Flags;
        public WKTEntityPose Pose;
        public float Health;
        public int AnimatorCount;
        public int StateCount;
        public byte AiBits;
        public Vector3 Velocity;
        public Vector3 AngularVelocity;
        public byte Engaged;

        public readonly bool Has(ushort flag) => (Flags & flag) != 0;

        public static int BeginBatch(NetDataWriter writer, ushort sequence) {
            writer.Put(sequence);
            var countPosition = writer.Length;
            writer.Put((byte)0);
            return countPosition;
        }

        public static void EndBatch(NetDataWriter writer, int countPosition, int count) => writer.Data[countPosition] = (byte)count;

        public int GetSize() {
            var size = sizeof(ushort) + sizeof(ushort);
            if (Has(FLAG_POSE))
                size += WKTWire.VECTOR3_SIZE + WKTWire.QUATERNION_SIZE;
            if (Has(FLAG_PLATFORM))
                size += Pose.Platform.GetSize();
            if (Has(FLAG_HEALTH))
                size += sizeof(float);
            if (Has(FLAG_ANIMATOR))
                size += sizeof(byte) + sizeof(float) * AnimatorCount;
            if (Has(FLAG_ANIMATOR_STATES))
                size += sizeof(byte) + sizeof(int) * StateCount;
            if (Has(FLAG_AI))
                size += sizeof(byte);
            if (Has(FLAG_VELOCITY))
                size += WKTWire.VECTOR3_SIZE * 2;
            if (Has(FLAG_ENGAGED))
                size += sizeof(byte);
            return size;
        }

        public void Write(NetDataWriter writer, ReadOnlySpan<float> animatorValues, ReadOnlySpan<int> animatorStates = default) {
            writer.Put(Handle);
            writer.Put(Flags);
            if (Has(FLAG_POSE)) {
                WKTWire.Put(writer, Pose.Position);
                WKTWire.Put(writer, Pose.Rotation);
            }
            if (Has(FLAG_PLATFORM))
                Pose.Platform.Write(writer);
            if (Has(FLAG_HEALTH))
                writer.Put(Health);
            if (Has(FLAG_ANIMATOR)) {
                writer.Put((byte)AnimatorCount);
                for (var i = 0; i < AnimatorCount; i++)
                    writer.Put(animatorValues[i]);
            }
            if (Has(FLAG_ANIMATOR_STATES)) {
                writer.Put((byte)StateCount);
                for (var i = 0; i < StateCount; i++)
                    writer.Put(animatorStates[i]);
            }
            if (Has(FLAG_AI))
                writer.Put(AiBits);
            if (Has(FLAG_VELOCITY)) {
                WKTWire.Put(writer, Velocity);
                WKTWire.Put(writer, AngularVelocity);
            }
            if (Has(FLAG_ENGAGED))
                writer.Put(Engaged);
        }

        public static bool TryReadHeader(NetDataReader reader, out ushort sequence, out int count) {
            count = 0;
            if (!reader.TryGetUShort(out sequence) || !reader.TryGetByte(out var rawCount)) return false;
            count = rawCount;
            return true;
        }

        public static bool TryRead(NetDataReader reader, out WKTEntityState state, Span<float> animatorValues, Span<int> animatorStates = default) {
            state = default;
            if (!reader.TryGetUShort(out var handle) || handle == 0) return false;
            if (!reader.TryGetUShort(out var flags) || (flags & ~c_known_flags) != 0) return false;
            state.Handle = handle;
            state.Flags = flags;
            if (state.Has(FLAG_PLATFORM) && !state.Has(FLAG_POSE)) return false;
            if (state.Has(FLAG_POSE)) {
                if (!WKTWire.TryGetPosition(reader, out var position) || !WKTWire.TryGetRotation(reader, out var rotation)) return false;
                var platform = default(WKTPlatformRef);
                if (state.Has(FLAG_PLATFORM) && !WKTPlatformRef.TryRead(reader, out platform)) return false;
                state.Pose = new WKTEntityPose(position, rotation, platform);
            }
            if (state.Has(FLAG_HEALTH)) {
                if (!reader.TryGetFloat(out var health) || !(health >= -c_max_health && health <= c_max_health)) return false;
                state.Health = health;
            }
            if (state.Has(FLAG_ANIMATOR)) {
                if (!reader.TryGetByte(out var animatorCount) || animatorCount > MAX_ANIMATOR_VALUES) return false;
                for (var i = 0; i < animatorCount; i++) {
                    if (!reader.TryGetFloat(out var value) || float.IsNaN(value) || float.IsInfinity(value)) return false;
                    animatorValues[i] = value;
                }
                state.AnimatorCount = animatorCount;
            }
            if (state.Has(FLAG_ANIMATOR_STATES)) {
                if (!reader.TryGetByte(out var stateCount) || stateCount > MAX_ANIMATOR_LAYERS || stateCount > animatorStates.Length) return false;
                for (var i = 0; i < stateCount; i++) {
                    if (!reader.TryGetInt(out var hash)) return false;
                    animatorStates[i] = hash;
                }
                state.StateCount = stateCount;
            }
            if (state.Has(FLAG_AI)) {
                if (!reader.TryGetByte(out var aiBits)) return false;
                state.AiBits = aiBits;
            }
            if (state.Has(FLAG_VELOCITY)) {
                if (!WKTWire.TryGetVelocity(reader, out var velocity) || !WKTWire.TryGetVelocity(reader, out var angular)) return false;
                state.Velocity = velocity;
                state.AngularVelocity = angular;
            }
            if (state.Has(FLAG_ENGAGED)) {
                if (!reader.TryGetByte(out var engaged)) return false;
                state.Engaged = engaged;
            }
            return true;
        }
    }
}
