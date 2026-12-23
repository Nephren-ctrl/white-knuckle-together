using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    internal abstract class WKTPuppetPresenterBase {
        public const int MAX_STATE_SIZE = byte.MaxValue;

        public GameEntity Entity { get; }
        public virtual bool HasState => false;

        protected WKTPuppetPresenterBase(GameEntity entity) => Entity = entity;

        public virtual void WriteState(NetDataWriter writer) { }

        public virtual bool ReadState(NetDataReader reader) => true;

        public virtual void PuppetUpdate(float deltaTime) { }

        public virtual void PuppetFixedUpdate(float fixedDeltaTime) { }

        public virtual void OnTakenOver() { }
    }
}
