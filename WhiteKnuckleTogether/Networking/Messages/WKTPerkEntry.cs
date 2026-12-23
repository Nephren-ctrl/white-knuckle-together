namespace WhiteKnuckleTogether {
    internal readonly struct WKTPerkEntry {
        public string Id { get; }
        public int Stack { get; }

        public WKTPerkEntry(string id, int stack) {
            Id = id;
            Stack = stack;
        }
    }
}
