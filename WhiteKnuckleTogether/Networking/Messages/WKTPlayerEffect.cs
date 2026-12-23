using System;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public readonly struct WKTPlayerEffect {
        private static readonly bool[] s_known = BuildKnown();

        public WKTPlayerEffectId Effect { get; }
        public float Amount { get; }
        public Vector3 Position { get; }
        public Vector3 Vector { get; }
        public bool Flag { get; }
        public string Text { get; }
        public ushort Handle { get; }

        public WKTPlayerEffect(WKTPlayerEffectId effect, float amount = 0f, Vector3 position = default, Vector3 vector = default, bool flag = false,
                               string? text = null, ushort handle = 0) {
            Effect = effect;
            Amount = amount;
            Position = position;
            Vector = vector;
            Flag = flag;
            Text = text ?? string.Empty;
            Handle = handle;
        }

        public void Write(NetDataWriter writer) {
            writer.Put((byte)Effect);
            writer.Put(Amount);
            WKTWire.Put(writer, Position);
            WKTWire.Put(writer, Vector);
            writer.Put(Flag);
            writer.Put(Text, WKTWire.MAX_ID_LENGTH);
            writer.Put(Handle);
        }

        public static bool TryRead(NetDataReader reader, out WKTPlayerEffect effect) {
            effect = default;
            if (!reader.TryGetByte(out var id) || !s_known[id]) return false;
            if (!reader.TryGetFloat(out var amount) || float.IsNaN(amount) || Math.Abs(amount) > WKTWire.MAX_AMOUNT) return false;
            if (!WKTWire.TryGetPosition(reader, out var position) || !WKTWire.TryGetPosition(reader, out var vector)) return false;
            if (!reader.TryGetByte(out var flag) || flag > 1) return false;
            if (!WKTReaderUtility.TryGetBoundedString(reader, WKTWire.MAX_ID_LENGTH, out var text) || !reader.TryGetUShort(out var handle)) return false;
            effect = new WKTPlayerEffect((WKTPlayerEffectId)id, amount, position, vector, flag == 1, text, handle);
            return true;
        }

        private static bool[] BuildKnown() {
            var known = new bool[byte.MaxValue + 1];
            foreach (WKTPlayerEffectId effect in Enum.GetValues(typeof(WKTPlayerEffectId)))
                known[(byte)effect] = true;
            return known;
        }
    }
}
