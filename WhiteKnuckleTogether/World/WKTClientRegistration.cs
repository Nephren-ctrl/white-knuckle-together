namespace WhiteKnuckleTogether {
    internal static class WKTClientRegistration {
        public static WKTUnclaimedAction Decide(bool claimed, bool keyed, bool active, bool inWorld, bool replicated) {
            if (claimed) return WKTUnclaimedAction.Keep;
            if (!replicated || !inWorld) return WKTUnclaimedAction.Forget;
            if (active) return WKTUnclaimedAction.Hide;
            return keyed ? WKTUnclaimedAction.Keep : WKTUnclaimedAction.Forget;
        }
    }
}
