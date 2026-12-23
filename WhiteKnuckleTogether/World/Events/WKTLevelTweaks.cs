using System;
using UnityEngine;
using UnityEngine.Events;

namespace WhiteKnuckleTogether {
    internal static class WKTLevelTweaks {
        private static readonly Tweak[] s_tweaks = {
            new("M3_Habitation_Shaft_Intro", "Scripting/Body Cavity - Intro Event/Trigger - Check Event",
                new[] { "SetSaveFlag", "SetActive", "FadeTo", "Play" })
        };

        public static void Apply(M_Level level) {
            foreach (var tweak in s_tweaks) {
                if (!level.name.StartsWith(tweak.Level, StringComparison.Ordinal)) continue;
                var target = level.transform.Find(tweak.Path);
                if (target == null) {
                    WKT.Instance.Logger.LogWarning($"Level {level.name} has no {tweak.Path} to change.");
                    continue;
                }
                var muted = 0;
                foreach (var behaviour in target.GetComponents<MonoBehaviour>()) {
                    if (behaviour == null) continue;
                    foreach (var field in WKTUnityEventFields.Get(behaviour.GetType())) {
                        if (field.GetValue(behaviour) is UnityEventBase unityEvent)
                            muted += Mute(unityEvent, tweak.Methods);
                    }
                }
                WKT.Instance.Logger.LogInfo($"Switched off {muted} listeners of {tweak.Path} in {level.name}.");
            }
        }

        public static int Mute(UnityEventBase unityEvent, string[] methods) {
            var muted = 0;
            var count = unityEvent.GetPersistentEventCount();
            for (var i = 0; i < count; i++) {
                if (Array.IndexOf(methods, unityEvent.GetPersistentMethodName(i)) < 0) continue;
                unityEvent.SetPersistentListenerState(i, UnityEventCallState.Off);
                muted++;
            }
            return muted;
        }

        private readonly struct Tweak {
            public readonly string Level;
            public readonly string Path;
            public readonly string[] Methods;

            public Tweak(string level, string path, string[] methods) {
                Level = level;
                Path = path;
                Methods = methods;
            }
        }
    }
}
