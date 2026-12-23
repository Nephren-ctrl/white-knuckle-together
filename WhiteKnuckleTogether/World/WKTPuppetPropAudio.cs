using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTPuppetPropAudio {
        public const float FOLLOW_RATE = 12f;
        public const float SILENT_VOLUME = 0.005f;
        private static readonly AccessTools.FieldRef<CL_Prop, AudioSource?> s_dragAud = AccessTools.FieldRefAccess<CL_Prop, AudioSource?>("dragAud");
        private static readonly AccessTools.FieldRef<CL_Prop, bool> s_colliding = AccessTools.FieldRefAccess<CL_Prop, bool>("colliding");
        private static readonly AccessTools.FieldRef<CL_Prop, bool> s_isDragAudPlaying = AccessTools.FieldRefAccess<CL_Prop, bool>("isDragAudPlaying");
        private static readonly AccessTools.FieldRef<CL_Prop, Vector3> s_lastPos = AccessTools.FieldRefAccess<CL_Prop, Vector3>("lastPos");

        public static void FixedUpdate(CL_Prop prop) {
            var audio = s_dragAud(prop);
            var position = prop.transform.position;
            var speed = (position - s_lastPos(prop)).magnitude / Time.fixedDeltaTime;
            s_lastPos(prop) = position;
            if (audio == null) return;
            var playing = audio.isPlaying;
            s_isDragAudPlaying(prop) = playing;
            if (!playing) return;
            var sounds = prop.dragSounds;
            var touching = s_colliding(prop) && !prop.stuck && sounds != null && sounds.Count > 0;
            var target = 0f;
            if (touching) {
                var effect = sounds![GetEffectIndex(sounds, speed)];
                target = GetDragVolume(prop.dragVolume, effect.maxVolume, effect.maxVelocity, speed);
                audio.pitch = Mathf.Lerp(effect.minPitch, effect.maxPitch, effect.maxVelocity > 0f ? speed / effect.maxVelocity : 0f);
            }
            audio.volume = Mathf.Lerp(audio.volume, target, Time.fixedDeltaTime * FOLLOW_RATE);
            if (audio.volume < SILENT_VOLUME) {
                audio.volume = 0f;
                audio.Pause();
                s_isDragAudPlaying(prop) = false;
            }
        }

        public static int GetEffectIndex(IReadOnlyList<CL_Prop.PropAudioEffect> effects, float speed) {
            var index = 0;
            for (var i = 0; i < effects.Count; i++) {
                if (effects[i] != null && speed > effects[i].minVelocity)
                    index = i;
            }
            return index;
        }

        public static float GetDragVolume(float dragVolume, float maxVolume, float maxVelocity, float speed) =>
            maxVelocity > 0f && speed > 0f ? dragVolume * maxVolume * (speed / maxVelocity) : 0f;
    }
}
