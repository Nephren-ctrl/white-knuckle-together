using System.Collections.Generic;
using Steamworks.Data;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal sealed class WKTTouchKills {
        public const float SQUISH_DISTANCE = 0.45f;
        public const double ROACH_SETTLE_TIME = 2.0;
        private const float c_check_margin = 3f;
        private const string c_roach_score = "Roaches Smashed";
        private const float c_roach_score_bonus = 10f;
        private const string c_pacifying_perk = "Perk_PheromoneGlands";
        private const string c_pacify_flag = "pacifyroaches";
        private const string c_squish_kill_type = "player";
        private static byte s_claimant = WKTEntityAuthority.NOBODY;
        private readonly WKTWorldSync m_sync;
        private readonly WKTNetwork m_network;
        private readonly Dictionary<ushort, double> m_puppets = new();
        private readonly List<ushort> m_scratch = new();

        public WKTTouchKills(WKTWorldSync sync, WKTNetwork network) {
            m_sync = sync;
            m_network = network;
        }

        public static bool IsTouchKillable(GameEntity? entity) => entity is DEN_Gasbag or DEN_Roach or DEN_Critter;

        public void OnPuppetBound(WKTNetIdentity identity) {
            if (IsTouchKillable(identity.Entity))
                m_puppets[identity.Handle] = Time.realtimeSinceStartupAsDouble;
        }

        public void Clear() {
            m_puppets.Clear();
            s_claimant = WKTEntityAuthority.NOBODY;
        }

        public void Update(double now) {
            if (m_puppets.Count == 0) return;
            var local = ENT_Player.playerObject;
            if (local == null || local.dead || local.cCon == null) return;
            m_scratch.Clear();
            foreach (var pair in m_puppets)
                m_scratch.Add(pair.Key);
            var position = local.transform.position;
            foreach (var handle in m_scratch) {
                if (!m_sync.TryGetIdentity(handle, out var identity) || !identity!.IsPuppet || identity.Entity == null || identity.Entity.dead) {
                    m_puppets.Remove(handle);
                    continue;
                }
                var entity = identity.Entity;
                if (!entity.isActiveAndEnabled) continue;
                var touched = entity switch {
                    DEN_Gasbag gasbag => IsNear(position, gasbag.transform.position, gasbag.explodeDetectRadius) && TryPop(identity),
                    DEN_Roach roach => now - m_puppets[handle] >= ROACH_SETTLE_TIME && TrySquishRoach(local, roach, identity),
                    DEN_Critter critter => TrySquishCritter(local, critter),
                    _ => false
                };
                if (!touched) continue;
                m_puppets.Remove(handle);
                m_sync.EnemyHits.SendHit(handle, 0, WKTPlayerHitKind.Triggered);
            }
            m_scratch.Clear();
        }

        private static bool IsNear(Vector3 player, Vector3 creature, float reach) {
            var range = reach + c_check_margin;
            return (player - creature).sqrMagnitude <= range * range;
        }

        private bool TryPop(WKTNetIdentity identity) => m_sync.RunPredictedKill(identity, static entity => ((DEN_Gasbag)entity).ExplodeScan());

        private bool TrySquishRoach(ENT_Player local, DEN_Roach roach, WKTNetIdentity identity) {
            if (!roach.canSquish || local.HasPerk(c_pacifying_perk) || CL_GameManager.HasActiveFlag(c_pacify_flag)) return false;
            var tagger = local.GetTagger();
            if (tagger == null || !tagger.HasTagInList(roach.fearTags) || !IsUnderfoot(local, roach.transform.position)) return false;
            if (!m_sync.RunPredictedKill(identity, static entity => entity.Kill(c_squish_kill_type, null))) return false;
            CL_ScoreManager.sessionScore?.AddScore(c_roach_score, c_roach_score, c_roach_score_bonus, 0f, 1);
            return true;
        }

        private static bool TrySquishCritter(ENT_Player local, DEN_Critter critter) {
            if (!critter.fearPlayer || (critter.playerMask.value & (1 << local.gameObject.layer)) == 0 || !IsUnderfoot(local, critter.transform.position)) return false;
            ShowSquish(critter);
            return true;
        }

        private static bool IsUnderfoot(ENT_Player local, Vector3 creature) =>
            Vector3.Distance(local.cCon.ClosestPoint(creature), creature) < SQUISH_DISTANCE;

        private static void ShowSquish(DEN_Critter critter) {
            if (critter.deathEffect != null)
                Object.Instantiate(critter.deathEffect, critter.transform.position, Quaternion.identity);
            critter.gameObject.SetActive(false);
        }

        public void OnClaim(WKTPlayer sender, WKTNetIdentity identity) {
            var entity = identity.Entity;
            if (entity == null || entity.dead || identity.IsPuppet || !IsTouchKillable(entity)) return;
            s_claimant = sender.Id;
            try {
                if (entity is DEN_Critter critter) {
                    Object.Instantiate(critter.deathEffect, critter.transform.position, Quaternion.identity);
                    DestroySquished(critter.gameObject);
                }
                else
                    entity.Kill(entity is DEN_Roach ? c_squish_kill_type : "", null);
            }
            finally {
                s_claimant = WKTEntityAuthority.NOBODY;
            }
        }

        public static void DestroySquished(Object target) {
            var sync = WKTWorldSync.Instance;
            if (sync != null && sync.IsHost && target is GameObject gameObject && gameObject.TryGetComponent<WKTNetIdentity>(out var identity) && identity.Handle != 0)
                sync.TouchKills.BroadcastSquish(identity.Handle);
            Object.Destroy(target);
        }

        private void BroadcastSquish(ushort handle) {
            var writer = m_network.BeginMessage(WKTMessageId.PlayerHit);
            new WKTPlayerHit(handle, WKTPlayerHitKind.Triggered, 0).Write(writer);
            var claimant = s_claimant != WKTEntityAuthority.NOBODY && m_network.TryGetPlayer(s_claimant, out var player) ? player : null;
            m_network.Broadcast(writer, SendType.Reliable, claimant);
        }

        public void OnRemoteSquish(WKTNetIdentity identity) {
            if (identity.IsPuppet && identity.Entity is DEN_Critter critter && critter.gameObject.activeSelf)
                ShowSquish(critter);
        }
    }
}
