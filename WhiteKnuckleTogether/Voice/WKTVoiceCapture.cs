using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WhiteKnuckleTogether {
    internal sealed class WKTVoiceCapture : IDisposable {
        private const int c_clip_seconds = 1;
        private readonly WKTVoiceResampler m_resampler = new(WKTVoiceConsts.SAMPLE_RATE, WKTVoiceConsts.SAMPLE_RATE);
        private readonly WKTVoiceFrameBuffer m_frames = new(WKTVoiceConsts.FRAME_SAMPLES * 8);
        private AudioClip? m_clip;
        private string? m_device;
        private float[] m_chunk = Array.Empty<float>();
        private float[] m_resampled = Array.Empty<float>();
        private int m_readPosition;

        public bool IsRecording => m_clip != null;
        public string RequestedDevice { get; private set; } = string.Empty;

        public static string ResolveDevice(string requested) {
            var devices = Microphone.devices;
            if (!string.IsNullOrEmpty(requested) && Array.IndexOf(devices, requested) >= 0) return requested;
            return devices.Length > 0 ? devices[0] : string.Empty;
        }

        public bool Start(string deviceName) {
            Stop();
            RequestedDevice = deviceName;
            m_device = string.IsNullOrEmpty(deviceName) || Array.IndexOf(Microphone.devices, deviceName) < 0 ? null : deviceName;
            if (Microphone.devices.Length == 0) return false;
            Microphone.GetDeviceCaps(m_device, out var minRate, out var maxRate);
            var rate = minRate == 0 && maxRate == 0 ? WKTVoiceConsts.SAMPLE_RATE : Mathf.Clamp(WKTVoiceConsts.SAMPLE_RATE, minRate, maxRate);
            m_clip = Microphone.Start(m_device, true, c_clip_seconds, rate);
            if (m_clip == null) return false;
            rate = m_clip.frequency;
            m_chunk = new float[rate / 100];
            m_resampler.SetRates(rate, WKTVoiceConsts.SAMPLE_RATE);
            m_resampled = new float[m_resampler.MaxOutput(m_chunk.Length)];
            m_frames.Clear();
            m_readPosition = Microphone.GetPosition(m_device);
            return true;
        }

        public void Stop() {
            if (m_clip == null) return;
            Microphone.End(m_device);
            Object.Destroy(m_clip);
            m_clip = null;
        }

        public void Pump() {
            if (m_clip == null) return;
            if (!Microphone.IsRecording(m_device)) {
                Start(RequestedDevice);
                return;
            }
            var length = m_clip.samples;
            var position = Microphone.GetPosition(m_device);
            var available = (position - m_readPosition + length) % length;
            while (available >= m_chunk.Length) {
                m_clip.GetData(m_chunk, m_readPosition);
                m_readPosition = (m_readPosition + m_chunk.Length) % length;
                available -= m_chunk.Length;
                var resampled = m_resampler.Process(m_chunk, m_chunk.Length, m_resampled, 0);
                m_frames.Write(m_resampled, 0, resampled);
            }
        }

        public bool TryReadFrame(float[] frame) => m_frames.TryReadFrame(frame);

        public void Dispose() => Stop();
    }
}
