using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    internal sealed class WKTGantryTurretPresenter : WKTPuppetPresenterBase {
        private readonly DEN_GantryTurret m_gantry;
        private readonly WKTTurretSegmentsPresenter m_segments;
        private readonly EyeTurn[] m_turns;
        private bool m_hasTarget;

        public override bool HasState => true;

        public WKTGantryTurretPresenter(GameEntity entity) : base(entity) {
            m_gantry = (DEN_GantryTurret)entity;
            m_segments = new WKTTurretSegmentsPresenter(entity);
            m_turns = new EyeTurn[m_gantry.eyes?.Count ?? 0];
        }

        public override void WriteState(NetDataWriter writer) {
            m_segments.WriteState(writer);
            writer.Put(m_gantry.targetComponent != null && m_gantry.targetComponent.HasTarget());
        }

        public override bool ReadState(NetDataReader reader) => m_segments.ReadState(reader) && reader.TryGetBool(out m_hasTarget);

        public override void PuppetUpdate(float deltaTime) {
            m_segments.PuppetUpdate(deltaTime);
            for (var i = 0; i < m_turns.Length; i++) {
                var eye = m_gantry.eyes[i];
                if (eye == null) continue;
                ref var turn = ref m_turns[i];
                if (turn.Left <= 0f) {
                    if (!m_hasTarget) continue;
                    turn = new EyeTurn(eye.localRotation, Quaternion.Euler(0f, 0f, Random.Range(-90, 90)), Random.Range(0.5f, 1.5f));
                }
                turn.Left -= deltaTime;
                eye.localRotation = Quaternion.Slerp(turn.From, turn.To, Mathf.SmoothStep(0f, 1f, 1f - Mathf.Max(turn.Left, 0f) / turn.Duration));
            }
        }

        private struct EyeTurn {
            public readonly Quaternion From;
            public readonly Quaternion To;
            public readonly float Duration;
            public float Left;

            public EyeTurn(Quaternion from, Quaternion to, float duration) {
                From = from;
                To = to;
                Duration = duration;
                Left = duration;
            }
        }
    }
}
