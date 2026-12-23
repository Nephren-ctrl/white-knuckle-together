namespace WhiteKnuckleTogether {
    internal interface IRandomStateAccess<TState> where TState : struct {
        TState State { get; set; }
    }
}
