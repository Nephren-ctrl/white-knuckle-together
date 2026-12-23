using HarmonyLib;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal sealed class WKTPlayerSoundRecorder {
        private const float c_prime_repeat_seconds = 0.25f;
        private static readonly AccessTools.FieldRef<ENT_Player, ENT_Player.Footsteps?> s_currentFootstep =
            AccessTools.FieldRefAccess<ENT_Player, ENT_Player.Footsteps?>("curFootstep");
        private readonly UT_AudioClipHandler.AudioSet?[] m_sets = new UT_AudioClipHandler.AudioSet?[(int)WKTPlayerSound.MAX_ID + 1];
        private float m_lastPrime = float.NegativeInfinity;

        public static WKTPlayerSoundRecorder? Active { get; private set; }
        public ENT_Player Player { get; }
        public WKTPlayerSounds Sounds { get; private set; }

        private WKTPlayerSoundRecorder(ENT_Player player) {
            Player = player;
            WKTPlayerSoundSets.Resolve(player.clipHandler, m_sets);
        }

        public static void Start(ENT_Player player) => Active = new WKTPlayerSoundRecorder(player);

        public static void Stop() => Active = null;

        public void OnSetPlayed(UT_AudioClipHandler.AudioSet set) {
            for (var id = 0; id < m_sets.Length; id++) {
                if (id == (int)WKTPlayerSoundId.LandMaterial || !ReferenceEquals(m_sets[id], set)) continue;
                if (id == (int)WKTPlayerSoundId.JumpBoostPrime) {
                    if (Time.time - m_lastPrime < c_prime_repeat_seconds) return;
                    m_lastPrime = Time.time;
                }
                Record(new WKTPlayerSound((WKTPlayerSoundId)id));
                return;
            }
        }

        public void OnSetPlayedClip(UT_AudioClipHandler.AudioSet set) {
            if (!ReferenceEquals(m_sets[(int)WKTPlayerSoundId.LandHeavy], set)) return;
            Record(new WKTPlayerSound(WKTPlayerSoundId.LandMaterial, GetMaterial(s_currentFootstep(Player))));
        }

        public void OnFootstep(ENT_Player player, ENT_Player.Footsteps? footstep) {
            if (player == Player)
                Record(new WKTPlayerSound(WKTPlayerSoundId.Footstep, GetMaterial(footstep)));
        }

        public void OnHandholdSound(ENT_Player player, string? material) {
            if (player != Player) return;
            Record(new WKTPlayerSound(WKTPlayerSoundId.Grab, WKTPlayerSoundSets.GetHandholdMaterial(material)));
        }

        private static byte GetMaterial(ENT_Player.Footsteps? footstep) => footstep == null ? (byte)0 : (byte)footstep.material;

        private void Record(in WKTPlayerSound sound) => Sounds = Sounds.Push(sound);
    }
}
