namespace WhiteKnuckleTogether {
    public sealed class WKTSnapshotBuffer : WKTSnapshotBufferBase<WKTPlayerPose> {
        public bool Add(in WKTPlayerState state, double receiveTime) => Add(state.Sequence, state.Pose, receiveTime);
    }
}
