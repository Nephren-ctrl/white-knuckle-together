using System;

namespace WhiteKnuckleTogether {
    internal sealed class WKTVoiceAutoGain {
        public const float TARGET_DB = -20f;
        public const float MAX_GAIN_DB = 24f;
        public const float MIN_GAIN_DB = -18f;
        public const float RISE_DB_PER_SECOND = 10f;
        public const float FALL_DB_PER_SECOND = 120f;
        private const float c_floor_db = -75f;
        private const float c_pause_db = 15f;
        private const float c_level_attack = 0.3f;
        private const float c_level_release = 0.05f;
        private static readonly float s_riseStep = RISE_DB_PER_SECOND * WKTVoiceConsts.FRAME_SECONDS;
        private static readonly float s_fallStep = FALL_DB_PER_SECOND * WKTVoiceConsts.FRAME_SECONDS;
        private float m_levelDb;
        private bool m_hasLevel;

        public float GainDb { get; private set; }
        public float Gain => (float)Math.Pow(10d, GainDb / 20d);

        public void Reset() {
            m_hasLevel = false;
            m_levelDb = 0f;
            GainDb = 0f;
        }

        public void Update(ReadOnlySpan<float> samples) {
            if (samples.Length == 0) return;
            var sum = 0d;
            for (var i = 0; i < samples.Length; i++)
                sum += samples[i] * samples[i];
            var levelDb = (float)(10d * Math.Log10(Math.Max(sum / samples.Length, 1e-20)));
            if (levelDb < c_floor_db) return;
            if (!m_hasLevel) {
                m_levelDb = levelDb;
                m_hasLevel = true;
                GainDb = GetWantedGainDb();
                return;
            }
            if (levelDb > m_levelDb)
                m_levelDb += (levelDb - m_levelDb) * c_level_attack;
            else if (levelDb > m_levelDb - c_pause_db)
                m_levelDb += (levelDb - m_levelDb) * c_level_release;
            else
                return;
            var wanted = GetWantedGainDb();
            GainDb = wanted > GainDb ? Math.Min(GainDb + s_riseStep, wanted) : Math.Max(GainDb - s_fallStep, wanted);
        }

        private float GetWantedGainDb() => Math.Min(Math.Max(TARGET_DB - m_levelDb, MIN_GAIN_DB), MAX_GAIN_DB);
    }
}
