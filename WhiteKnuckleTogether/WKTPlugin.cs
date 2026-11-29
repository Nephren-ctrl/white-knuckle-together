using System;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using JetBrains.Annotations;

namespace WhiteKnuckleTogether {
    [BepInPlugin(GUID, NAME, VERSION)]
    public sealed class WKTPlugin : BaseUnityPlugin {
        public const string GUID = "danon5.WhiteKnuckleTogether";
        public const string NAME = "White Knuckle Together";
        public const string VERSION = "0.2.7";
        private readonly Harmony m_harmony = new(GUID);

        internal static WKTConfig? ModConfig { get; private set; }
        /// <summary>
        /// False if any patch failed to apply. The mod then removes all its patches, so the game runs as it ships.
        /// </summary>
        internal static bool IsMultiplayerAvailable { get; private set; }

        [UsedImplicitly]
        private void Awake() {
            ModConfig = new WKTConfig(Config);
            Logger.LogMessage("Patching...");
            ApplyPatches();
        }

        /// <summary>Patches one class at a time so a single broken patch is isolated and its criticality known.</summary>
        private void ApplyPatches() {
            var applied = 0;
            var failed = 0;
            var criticalFailed = 0;
            foreach (var type in AccessTools.GetTypesFromAssembly(Assembly.GetExecutingAssembly())) {
                if (!type.IsDefined(typeof(HarmonyAttribute), false)) continue;
                var isCritical = type.IsDefined(typeof(WKTCriticalPatchAttribute), false);
                try {
                    var patched = m_harmony.CreateClassProcessor(type).Patch();
                    if (patched == null || patched.Count == 0)
                        throw new Exception("No methods were patched.");
                    applied++;
                }
                catch (Exception e) {
                    failed++;
                    if (isCritical)
                        criticalFailed++;
                    // BepInEx's interpolated-string overloads need C# 10, so messages are formatted up front.
                    Logger.LogError(string.Format("Failed to apply {0}patch {1}: {2}", isCritical ? "critical " : string.Empty, type.Name, e));
                }
            }
            if (failed == 0) {
                IsMultiplayerAvailable = true;
                Logger.LogMessage(string.Format("Applied {0} patches.", applied));
                return;
            }
            // A patch that no longer fits the game means the game changed under the mod: leave the game exactly as it ships.
            m_harmony.UnpatchSelf();
            gameObject.AddComponent<WKTDisabledNotice>();
            Logger.LogError(string.Format("{0} of {1} patches failed ({2} critical). The mod is switched off and every patch was removed: the game runs unmodded.",
                failed, applied + failed, criticalFailed));
        }
    }
}
