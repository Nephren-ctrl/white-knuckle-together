using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WhiteKnuckleTogether {
    internal struct WKTReverbSettings {
        public const float SILENT_LEVEL = -10000f;
        public static readonly WKTReverbSettings Off = new() {
            Room = SILENT_LEVEL, RoomHF = SILENT_LEVEL, RoomLF = 0f, DecayTime = 1f, DecayHFRatio = 1f, Reflections = SILENT_LEVEL,
            ReflectionsDelay = 0f, Reverb = SILENT_LEVEL, ReverbDelay = 0f, HFReference = 5000f, LFReference = 250f, Diffusion = 100f,
            Density = 100f
        };
        public float Room;
        public float RoomHF;
        public float RoomLF;
        public float DecayTime;
        public float DecayHFRatio;
        public float Reflections;
        public float ReflectionsDelay;
        public float Reverb;
        public float ReverbDelay;
        public float HFReference;
        public float LFReference;
        public float Diffusion;
        public float Density;

        public bool IsAudible => Room > SILENT_LEVEL + 100f;

        public static WKTReverbSettings Lerp(in WKTReverbSettings a, in WKTReverbSettings b, float t) => new() {
            Room = Mathf.Lerp(a.Room, b.Room, t), RoomHF = Mathf.Lerp(a.RoomHF, b.RoomHF, t), RoomLF = Mathf.Lerp(a.RoomLF, b.RoomLF, t),
            DecayTime = Mathf.Lerp(a.DecayTime, b.DecayTime, t), DecayHFRatio = Mathf.Lerp(a.DecayHFRatio, b.DecayHFRatio, t),
            Reflections = Mathf.Lerp(a.Reflections, b.Reflections, t), ReflectionsDelay = Mathf.Lerp(a.ReflectionsDelay, b.ReflectionsDelay, t),
            Reverb = Mathf.Lerp(a.Reverb, b.Reverb, t), ReverbDelay = Mathf.Lerp(a.ReverbDelay, b.ReverbDelay, t),
            HFReference = Mathf.Lerp(a.HFReference, b.HFReference, t), LFReference = Mathf.Lerp(a.LFReference, b.LFReference, t),
            Diffusion = Mathf.Lerp(a.Diffusion, b.Diffusion, t), Density = Mathf.Lerp(a.Density, b.Density, t)
        };

        public void Accumulate(in WKTReverbSettings other, float weight) {
            Room += other.Room * weight;
            RoomHF += other.RoomHF * weight;
            RoomLF += other.RoomLF * weight;
            DecayTime += other.DecayTime * weight;
            DecayHFRatio += other.DecayHFRatio * weight;
            Reflections += other.Reflections * weight;
            ReflectionsDelay += other.ReflectionsDelay * weight;
            Reverb += other.Reverb * weight;
            ReverbDelay += other.ReverbDelay * weight;
            HFReference += other.HFReference * weight;
            LFReference += other.LFReference * weight;
            Diffusion += other.Diffusion * weight;
            Density += other.Density * weight;
        }
    }

    internal sealed class WKTVoiceRoomReverb {
        public const float SMOOTHING_SECONDS = 0.3f;
        private const float c_refresh_interval = 2f;
        private readonly List<AudioReverbZone> m_zones = new();
        private readonly List<(WKTReverbSettings, float)> m_weighted = new();
        private float m_nextRefresh;
        private bool m_hasCurrent;

        public WKTReverbSettings Current { get; private set; } = WKTReverbSettings.Off;

        public void Update(Vector3? listener, float deltaTime) {
            var target = WKTReverbSettings.Off;
            if (listener != null) {
                RefreshZones();
                target = GetRoom(listener.Value);
            }
            if (!m_hasCurrent) {
                m_hasCurrent = true;
                Current = target;
                return;
            }
            Current = WKTReverbSettings.Lerp(Current, target, GetSmoothing(deltaTime));
        }

        public static float GetSmoothing(float deltaTime) => deltaTime <= 0f ? 0f : 1f - Mathf.Exp(-deltaTime / SMOOTHING_SECONDS);

        public static float GetWeight(float distance, float minDistance, float maxDistance) {
            if (distance <= minDistance) return 1f;
            if (distance >= maxDistance || maxDistance <= minDistance) return 0f;
            return 1f - (distance - minDistance) / (maxDistance - minDistance);
        }

        public static WKTReverbSettings Blend(IReadOnlyList<(WKTReverbSettings Settings, float Weight)> zones) {
            var total = 0f;
            foreach (var zone in zones)
                total += Mathf.Max(0f, zone.Weight);
            if (total <= 0f) return WKTReverbSettings.Off;
            var scale = total > 1f ? 1f / total : 1f;
            var blended = default(WKTReverbSettings);
            foreach (var zone in zones)
                blended.Accumulate(zone.Settings, Mathf.Max(0f, zone.Weight) * scale);
            if (total < 1f)
                blended.Accumulate(WKTReverbSettings.Off, 1f - total);
            return blended;
        }

        private WKTReverbSettings GetRoom(Vector3 listener) {
            m_weighted.Clear();
            foreach (var zone in m_zones) {
                if (zone == null || !zone.isActiveAndEnabled) continue;
                var weight = GetWeight(Vector3.Distance(listener, zone.transform.position), zone.minDistance, zone.maxDistance);
                if (weight > 0f)
                    m_weighted.Add((Read(zone), weight));
            }
            return Blend(m_weighted);
        }

        private void RefreshZones() {
            var now = Time.unscaledTime;
            if (now < m_nextRefresh) return;
            m_nextRefresh = now + c_refresh_interval;
            m_zones.Clear();
            m_zones.AddRange(Object.FindObjectsByType<AudioReverbZone>(FindObjectsSortMode.None));
        }

        private static WKTReverbSettings Read(AudioReverbZone zone) => new() {
            Room = zone.room, RoomHF = zone.roomHF, RoomLF = zone.roomLF, DecayTime = zone.decayTime, DecayHFRatio = zone.decayHFRatio,
            Reflections = zone.reflections, ReflectionsDelay = zone.reflectionsDelay, Reverb = zone.reverb, ReverbDelay = zone.reverbDelay,
            HFReference = zone.HFReference, LFReference = zone.LFReference, Diffusion = zone.diffusion, Density = zone.density
        };

        public static void Apply(AudioReverbFilter filter, in WKTReverbSettings settings) {
            var audible = settings.IsAudible;
            if (filter.enabled != audible)
                filter.enabled = audible;
            if (!audible) return;
            filter.room = settings.Room;
            filter.roomHF = settings.RoomHF;
            filter.roomLF = settings.RoomLF;
            filter.decayTime = settings.DecayTime;
            filter.decayHFRatio = settings.DecayHFRatio;
            filter.reflectionsLevel = settings.Reflections;
            filter.reflectionsDelay = settings.ReflectionsDelay;
            filter.reverbLevel = settings.Reverb;
            filter.reverbDelay = settings.ReverbDelay;
            filter.hfReference = settings.HFReference;
            filter.lfReference = settings.LFReference;
            filter.diffusion = settings.Diffusion;
            filter.density = settings.Density;
        }
    }
}
