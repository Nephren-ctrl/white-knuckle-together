using BepInEx.Configuration;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal sealed class WKTKeyBinding {
        private readonly ConfigEntry<KeyCode> m_entry;

        public static bool IsCapturing { get; set; }
        public string DisplayName { get; }
        public KeyCode DefaultKey { get; }
        public KeyCode Key {
            get => m_entry.Value;
            set => m_entry.Value = value;
        }
        public bool IsDown => IsReadable && Input.GetKeyDown(Key);
        public bool IsHeld => IsReadable && Input.GetKey(Key);
        private bool IsReadable => !IsCapturing && Key != KeyCode.None;

        public WKTKeyBinding(ConfigFile file, string section, string key, string displayName, KeyCode defaultKey, string description) {
            DisplayName = displayName;
            DefaultKey = defaultKey;
            m_entry = file.Bind(section, key, defaultKey, description);
        }
    }
}
