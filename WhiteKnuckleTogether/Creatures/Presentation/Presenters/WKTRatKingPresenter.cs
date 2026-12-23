using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    internal sealed class WKTRatKingPresenter : WKTPuppetPresenterBase {
        private const float c_spark_speed = 1f;
        private const float c_collision_shake_distance = 30f;
        private const float c_speed_smoothing = 8f;
        private readonly DEN_RatKing m_ratKing;
        private WKTSlamReplay m_slams;
        private Vector3 m_lastPosition;
        private float m_speed;
        private bool m_hasPosition;

        public override bool HasState => true;

        public WKTRatKingPresenter(GameEntity entity) : base(entity) => m_ratKing = (DEN_RatKing)entity;

        public void OnCollision(float impulse) => m_slams.Record(m_ratKing.collideShakeAmount * impulse, impulse > m_ratKing.minimumSlamVelocity);

        public override void WriteState(NetDataWriter writer) => m_slams.Write(writer);

        public override bool ReadState(NetDataReader reader) => m_slams.Read(reader);

        public override void PuppetUpdate(float deltaTime) {
            var position = m_ratKing.transform.position;
            if (m_hasPosition && deltaTime > 0f)
                m_speed = Mathf.Lerp(m_speed, Vector3.Distance(position, m_lastPosition) / deltaTime, 1f - Mathf.Exp(-c_speed_smoothing * deltaTime));
            m_lastPosition = position;
            m_hasPosition = true;
            var sparks = m_ratKing.particleSparks;
            if (sparks != null) {
                if (m_speed > c_spark_speed) {
                    if (!sparks.isPlaying)
                        sparks.Play();
                }
                else if (sparks.isPlaying)
                    sparks.Stop();
            }
            if (!m_slams.TakeDue()) return;
            CL_CameraControl.ShakeAtPosition(position, m_slams.Strength, c_collision_shake_distance);
            if (m_slams.Flag && m_ratKing.particleSlam != null)
                m_ratKing.particleSlam.Play();
        }
    }
}
