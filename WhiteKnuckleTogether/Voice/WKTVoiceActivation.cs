using System;

namespace WhiteKnuckleTogether {
    internal sealed class WKTVoiceActivation {
        public const float HANGOVER_SECONDS = 0.3f;
        public const float PUSH_TO_TALK_TAIL_SECONDS = 0.15f;
        public const float SILENCE_DB = -100f;
        private static readonly int s_hangoverFrames = (int)Math.Ceiling(HANGOVER_SECONDS / WKTVoiceConsts.FRAME_SECONDS);
        private static readonly int s_tailFrames = (int)Math.Ceiling(PUSH_TO_TALK_TAIL_SECONDS / WKTVoiceConsts.FRAME_SECONDS);
        private int m_openFrames;

        public bool IsOpen { get; private set; }

        public bool Update(VoiceInputMode mode, float levelDb, float thresholdDb, bool keyHeld) {
            if (mode == VoiceInputMode.Disabled) {
                Reset();
                return false;
            }
            var trigger = mode == VoiceInputMode.PushToTalk ? keyHeld : levelDb >= thresholdDb;
            if (trigger) {
                m_openFrames = mode == VoiceInputMode.PushToTalk ? s_tailFrames : s_hangoverFrames;
                IsOpen = true;
                return true;
            }
            IsOpen = m_openFrames > 0;
            if (IsOpen)
                m_openFrames--;
            return IsOpen;
        }

        public void Reset() {
            m_openFrames = 0;
            IsOpen = false;
        }

        public static float GetLevelDb(float[] samples, int count, float gain = 1f) {
            if (count <= 0) return SILENCE_DB;
            var sum = 0d;
            for (var i = 0; i < count; i++)
                sum += samples[i] * samples[i];
            var rms = Math.Sqrt(sum / count) * gain;
            return rms <= 1e-5d ? SILENCE_DB : (float)(20d * Math.Log10(rms));
        }
    }
}
