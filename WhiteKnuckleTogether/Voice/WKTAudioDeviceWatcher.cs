using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WhiteKnuckleTogether {
    internal sealed class WKTAudioDeviceWatcher {
        private const float c_snapshot_seconds = 30f;
        private readonly HashSet<AudioSource> m_playingLoops = new();
        private float m_snapshotTime = float.NegativeInfinity;

        public void Snapshot() {
            m_playingLoops.Clear();
            foreach (var source in Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None)) {
                if (source.loop && source.isPlaying && !IsVoice(source))
                    m_playingLoops.Add(source);
            }
            m_snapshotTime = Time.unscaledTime;
        }

        public int RestoreLoops() {
            var useSnapshot = Time.unscaledTime - m_snapshotTime < c_snapshot_seconds;
            var restarted = 0;
            foreach (var source in Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None)) {
                if (!source.loop || source.isPlaying || source.clip == null || !source.isActiveAndEnabled || IsVoice(source)) continue;
                if (useSnapshot ? !m_playingLoops.Contains(source) : !source.playOnAwake) continue;
                source.Play();
                restarted++;
            }
            m_playingLoops.Clear();
            m_snapshotTime = float.NegativeInfinity;
            return restarted;
        }

        public static void LogState(string reason, string microphone) {
            var config = AudioSettings.GetConfiguration();
            var mix = string.Empty;
            var manager = AudioManager.instance;
            var mixer = manager != null && manager.gameMixer != null ? manager.gameMixer.audioMixer : null;
            if (mixer != null && mixer.GetFloat("MasterVolume", out var master) && mixer.GetFloat("pitch", out var pitch))
                mix = $", game mix {master:0.#} dB at pitch {pitch:0.##}";
            WKT.Instance.Logger.LogInfo($"Audio ({reason}): {config.sampleRate} Hz {config.speakerMode}, buffer {config.dspBufferSize}, " +
                $"master {AudioListener.volume:0.##}{(AudioListener.pause ? " paused" : string.Empty)}, focused {Application.isFocused}{mix}, " +
                $"microphone '{microphone}'.");
        }

        private static bool IsVoice(AudioSource source) => source.TryGetComponent<WKTVoiceSource>(out _);
    }
}
