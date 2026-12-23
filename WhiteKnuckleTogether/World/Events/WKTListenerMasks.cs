namespace WhiteKnuckleTogether {
    internal readonly struct WKTListenerMasks {
        public const int MAX_TRACKED = 64;

        public ulong World { get; }
        public ulong Local { get; }
        public ulong Skipped { get; }
        public int Count { get; }

        public bool HasWorld => World != 0 || Count > MAX_TRACKED;
        public bool HasLocal => Local != 0;
        public bool HasSkipped => Skipped != 0;

        private WKTListenerMasks(ulong world, ulong local, ulong skipped, int count) {
            World = world;
            Local = local;
            Skipped = skipped;
            Count = count;
        }

        public WKTListenerMasks With(int index, bool isLocal) {
            var count = index >= Count ? index + 1 : Count;
            if (index >= MAX_TRACKED) return new WKTListenerMasks(World, Local, Skipped, count);
            var bit = 1UL << index;
            return isLocal
                ? new WKTListenerMasks(World & ~bit, Local | bit, Skipped & ~bit, count)
                : new WKTListenerMasks(World | bit, Local & ~bit, Skipped & ~bit, count);
        }

        public WKTListenerMasks WithSkipped(int index) {
            var count = index >= Count ? index + 1 : Count;
            if (index >= MAX_TRACKED) return new WKTListenerMasks(World, Local, Skipped, count);
            var bit = 1UL << index;
            return new WKTListenerMasks(World & ~bit, Local & ~bit, Skipped | bit, count);
        }

        public bool IsWorld(int index) => index >= MAX_TRACKED ? index < Count : (World & (1UL << index)) != 0;
        public bool IsLocal(int index) => index < MAX_TRACKED && (Local & (1UL << index)) != 0;
    }
}
