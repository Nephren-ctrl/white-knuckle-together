namespace WhiteKnuckleTogether {
    internal static class WKTVoiceRules {
        public const float CLEAR_CUTOFF = 22000f;
        public const float ONE_WALL_CUTOFF = 3000f;
        public const float WALLS_CUTOFF = 1400f;
        public const float ONE_WALL_GAIN = 0.85f;
        public const float WALLS_GAIN = 0.7f;
        public const float GHOST_MAX_ALPHA = 0.12f;
        public const float GHOST_QUIET_DB = -50f;
        public const float GHOST_LOUD_DB = -20f;
        public const float SOFT_CLIP_KNEE = 0.6f;
        public const float SOFT_CLIP_LIMIT = 1f;
        public const string HANDS_FREE_WARNING =
            "Your microphone is a Bluetooth headset's: while it is open, Windows drops your game audio to phone quality or cuts it. " +
            "Pick another microphone, or set Input Mode to Disabled to still hear everyone.";
        private static readonly string[] s_handsFreeMarks = { "hands-free", "handsfree", "hands free", "ag audio", "hf audio" };

        public static bool CanHear(bool speakerDead, bool speakerVoiceOff, bool listenerDead, bool listenerVoiceOff, bool runOver, bool toLiving = false) =>
            !speakerVoiceOff && !listenerVoiceOff && (runOver || !speakerDead || listenerDead || toLiving);

        public static float GhostAlpha(float levelDb) {
            var t = (levelDb - GHOST_QUIET_DB) / (GHOST_LOUD_DB - GHOST_QUIET_DB);
            return GHOST_MAX_ALPHA * (t <= 0f ? 0f : t >= 1f ? 1f : t);
        }

        public static bool IsSpatial(bool inRun, bool runOver, bool proximity, bool speakerDead, bool hasBody) =>
            inRun && !runOver && proximity && !speakerDead && hasBody;

        public static float GetCutoff(int walls) => walls switch {
            <= 0 => CLEAR_CUTOFF,
            1 => ONE_WALL_CUTOFF,
            _ => WALLS_CUTOFF
        };

        public static float GetWallGain(int walls) => walls switch {
            <= 0 => 1f,
            1 => ONE_WALL_GAIN,
            _ => WALLS_GAIN
        };

        public static float SoftClip(float sample) {
            if (float.IsNaN(sample) || float.IsInfinity(sample)) return 0f;
            var magnitude = sample < 0f ? -sample : sample;
            if (magnitude <= SOFT_CLIP_KNEE) return sample;
            const float room = SOFT_CLIP_LIMIT - SOFT_CLIP_KNEE;
            var over = (magnitude - SOFT_CLIP_KNEE) / room;
            var clipped = SOFT_CLIP_KNEE + room * over / (1f + over);
            return sample < 0f ? -clipped : clipped;
        }

        public static bool IsHandsFreeDevice(string? deviceName) {
            if (string.IsNullOrEmpty(deviceName)) return false;
            foreach (var mark in s_handsFreeMarks) {
                if (deviceName!.IndexOf(mark, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        public static void SplitVolume(float total, out float sourceVolume, out float sampleGain) {
            if (total <= 1f) {
                sourceVolume = total < 0f ? 0f : total;
                sampleGain = 1f;
                return;
            }
            sourceVolume = 1f;
            sampleGain = total;
        }
    }
}
