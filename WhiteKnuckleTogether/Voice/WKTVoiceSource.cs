using System.Threading;
using JetBrains.Annotations;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal sealed class WKTVoiceSource : MonoBehaviour {
        private const int c_ring_samples = 32768;
        private const int c_scratch_samples = 16384;
        private const float c_clear_cutoff = 20000f;
        private const float c_max_cutoff_fraction = 0.45f;
        private static AudioClip? s_onesClip;
        private readonly float[] m_scratch = new float[c_scratch_samples];
        private AudioSource m_source = null!;
        private AudioReverbFilter m_reverb = null!;
        private AudioLowPassFilter m_lowPass = null!;
        private volatile float m_boost = 1f;
        private int m_starvedReads;
        private int m_reads;

        public WKTVoicePcmRing Ring { get; } = new(c_ring_samples);
        public int StarvedReads => Volatile.Read(ref m_starvedReads);
        public int Reads => Volatile.Read(ref m_reads);

        public static WKTVoiceSource Create(string name) {
            var obj = new GameObject(name);
            DontDestroyOnLoad(obj);
            var source = obj.AddComponent<AudioSource>();
            var voice = obj.AddComponent<WKTVoiceSource>();
            voice.m_source = source;
            voice.m_reverb = obj.AddComponent<AudioReverbFilter>();
            voice.m_lowPass = obj.AddComponent<AudioLowPassFilter>();
            voice.Setup();
            return voice;
        }

        [UsedImplicitly]
        private void OnAudioFilterRead(float[] data, int channels) {
            var frames = data.Length / channels;
            if (frames > m_scratch.Length)
                frames = m_scratch.Length;
            var real = Ring.Read(m_scratch, 0, frames);
            Interlocked.Increment(ref m_reads);
            if (real < frames)
                Interlocked.Increment(ref m_starvedReads);
            var boost = m_boost;
            for (var i = 0; i < frames; i++) {
                var sample = WKTVoiceRules.SoftClip(m_scratch[i] * boost);
                var start = i * channels;
                for (var c = 0; c < channels; c++)
                    data[start + c] *= sample;
            }
        }

        public void SetSpatial(bool spatial) {
            var blend = spatial ? 1f : 0f;
            if (m_source.spatialBlend != blend)
                m_source.spatialBlend = blend;
        }

        public void SetMix(float volume, float boost, float cutoff) {
            m_source.volume = volume;
            m_boost = boost;
            var muffled = cutoff < c_clear_cutoff;
            if (m_lowPass.enabled != muffled)
                m_lowPass.enabled = muffled;
            if (muffled)
                m_lowPass.cutoffFrequency = Mathf.Min(cutoff, AudioSettings.outputSampleRate * c_max_cutoff_fraction);
        }

        public void SetReverb(in WKTReverbSettings settings) => WKTVoiceRoomReverb.Apply(m_reverb, settings);

        public void Restart() {
            m_source.Stop();
            m_source.clip = GetOnesClip();
            m_source.Play();
        }

        private void Setup() {
            m_source.clip = GetOnesClip();
            m_source.loop = true;
            m_source.playOnAwake = false;
            m_source.dopplerLevel = 0f;
            m_source.spread = 0f;
            m_source.priority = 0;
            m_source.bypassReverbZones = true;
            m_source.reverbZoneMix = 0f;
            m_source.ignoreListenerPause = true;
            m_source.rolloffMode = AudioRolloffMode.Custom;
            m_source.maxDistance = WKTVoiceConsts.RANGE;
            m_source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, BuildRolloff());
            m_source.spatialBlend = 0f;
            m_reverb.reverbPreset = AudioReverbPreset.User;
            m_reverb.dryLevel = 0f;
            m_reverb.enabled = false;
            m_lowPass.enabled = false;
            m_lowPass.lowpassResonanceQ = 1f;
            m_source.Play();
        }

        private static AnimationCurve BuildRolloff() {
            var full = WKTVoiceConsts.FULL_VOLUME_DISTANCE / WKTVoiceConsts.RANGE;
            return new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(full, 1f), new Keyframe(0.3f, 0.4f), new Keyframe(0.6f, 0.12f),
                new Keyframe(1f, 0f));
        }

        private static AudioClip GetOnesClip() {
            var rate = AudioSettings.outputSampleRate;
            if (s_onesClip != null && s_onesClip.frequency == rate) return s_onesClip;
            var samples = new float[rate];
            for (var i = 0; i < samples.Length; i++)
                samples[i] = 1f;
            s_onesClip = AudioClip.Create("WKT Voice Carrier", samples.Length, 1, rate, false);
            s_onesClip.SetData(samples, 0);
            return s_onesClip;
        }
    }
}
