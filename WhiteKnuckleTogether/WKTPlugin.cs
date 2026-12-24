using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine;

namespace WhiteKnuckleTogether {
    [BepInPlugin(GUID, NAME, VERSION)]
    public sealed class WKTPlugin : BaseUnityPlugin {
        public const string GUID = "danon5.WhiteKnuckleTogether";
        public const string NAME = "White Knuckle Together";
        public const string VERSION = "0.3.1";
        private static readonly Harmony s_harmony = new(GUID);
        private static ManualLogSource? s_logger;

        internal static WKTConfig? ModConfig { get; private set; }
        internal static bool IsMultiplayerAvailable { get; private set; }

        [UsedImplicitly]
        private void Awake() {
            s_logger = Logger;
            ModConfig = new WKTConfig(Config);
            if (!FitsTheGame()) {
                SwitchOff("it uses parts of the game that this version no longer has");
                return;
            }
            Logger.LogMessage("Patching...");
            ApplyPatches();
        }

        internal static void SwitchOff(string reason) {
            IsMultiplayerAvailable = false;
            s_harmony.UnpatchSelf();
            var notice = new GameObject(nameof(WKTDisabledNotice));
            DontDestroyOnLoad(notice);
            notice.AddComponent<WKTDisabledNotice>();
            s_logger?.LogError(string.Format("Switched off and removed every patch, so the game runs unmodded: {0}.", reason));
        }

        private bool FitsTheGame() {
            var watch = Stopwatch.StartNew();
            var missing = new List<string>();
            try {
                WKTGameCompatibility.FindMissing(Assembly.GetExecutingAssembly(), new[] { Paths.ManagedPath, Paths.BepInExAssemblyDirectory }, missing);
            }
            catch (Exception e) {
                missing.Add(e.ToString());
            }
            foreach (var member in missing)
                Logger.LogError(string.Format("Missing from the game: {0}", member));
            Logger.LogInfo(string.Format("Checked the game in {0} ms.", watch.ElapsedMilliseconds));
            return missing.Count == 0;
        }

        private void ApplyPatches() {
            var applied = 0;
            var failed = 0;
            var criticalFailed = 0;
            foreach (var type in AccessTools.GetTypesFromAssembly(Assembly.GetExecutingAssembly())) {
                if (!type.IsDefined(typeof(HarmonyAttribute), false)) continue;
                var isCritical = type.IsDefined(typeof(WKTCriticalPatchAttribute), false);
                try {
                    var patched = s_harmony.CreateClassProcessor(type).Patch();
                    if (patched == null || patched.Count == 0)
                        throw new Exception("No methods were patched.");
                    applied++;
                }
                catch (Exception e) {
                    failed++;
                    if (isCritical)
                        criticalFailed++;
                    Logger.LogError(string.Format("Failed to apply {0}patch {1}: {2}", isCritical ? "critical " : string.Empty, type.Name, e));
                }
            }
            if (failed == 0) {
                IsMultiplayerAvailable = true;
                Logger.LogMessage(string.Format("Applied {0} patches.", applied));
                return;
            }
            SwitchOff(string.Format("{0} of {1} patches failed ({2} critical)", failed, applied + failed, criticalFailed));
        }
    }
}
