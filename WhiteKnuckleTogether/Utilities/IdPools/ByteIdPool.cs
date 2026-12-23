using System;

namespace WhiteKnuckleTogether {
    public sealed class ByteIdPool : IdPoolBase<byte> {
        public ByteIdPool() => Reset();

        public void SkipInUse(byte maxId, Func<byte, bool> isInUse) {
            for (var step = 0; step < byte.MaxValue; step++) {
                var id = GetNext();
                if (!isInUse(id))
                    Recycle(id);
                if (id >= maxId) return;
            }
        }

        protected override byte GetMinimum() => 1;

        protected override void Increment(ref byte value) => value++;

        protected override bool IsMaxValue(byte value) => value == byte.MaxValue;
    }
}
