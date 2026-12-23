namespace WhiteKnuckleTogether {
    public sealed class WKTSession {
        public WKTRunStart Run { get; } = new();
        public bool IsRunActive { get; private set; }
        public byte LocalSlot { get; private set; }
        public byte OpenShortcutMask => IsRunActive ? Run.GetOpenShortcutMask() : (byte)0;

        public bool IsSyncedWorld => IsRunActive && !Run.HasModifier(ModifierId.Instanced);
        public bool IsRace => IsRunActive && Run.PlayMode == PlayModeId.Race;
        public bool IsSyncedCoop => IsSyncedWorld && Run.PlayMode == PlayModeId.Coop;
        public bool ShareRoaches => IsRunActive && Run.HasModifier(ModifierId.ShareRoaches);
        public bool ItemStealing => IsSyncedWorld && Run.HasModifier(ModifierId.ItemStealing);
        public bool InstancedArtifacts => IsRunActive && (!IsSyncedWorld || Run.HasModifier(ModifierId.InstancedArtifacts));
        public bool GrabAssists => IsSyncedCoop && Run.HasModifier(ModifierId.GrabAssists);
        public bool ProximityVoice => IsRunActive && Run.HasModifier(ModifierId.ProximityVoice);
        public bool DeadCanTalk => IsRunActive && Run.HasModifier(ModifierId.DeadCanTalk);
        public bool KeepTogether => IsRunActive && !IsRace && Run.HasModifier(ModifierId.KeepTogether);
        public bool ShareTimedHandholds => IsSyncedWorld && Run.HasModifier(ModifierId.ShareTimedHandholds);
        public GooFollowId GooFollow => Run.GooFollow;

        public PlayerCollisionId PlayerCollision => Run.PlayerCollision;

        public bool IsShortcutOpen(ShortcutId id) => (OpenShortcutMask & (1 << (int)id)) != 0;

        public bool IsMultiplayerRun(NetworkMode mode) => IsRunActive && mode != NetworkMode.None;

        public bool TryBegin(WKTRunStart run, byte localPlayerId) {
            if (IsRunActive || !run.TryGetSlot(localPlayerId, out var slot)) return false;
            Run.CopyFrom(run);
            LocalSlot = slot;
            IsRunActive = true;
            return true;
        }

        public void End() {
            IsRunActive = false;
            LocalSlot = 0;
            Run.Clear();
        }
    }
}
