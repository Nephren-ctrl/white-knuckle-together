using System;
using System.Collections.Generic;
using HarmonyLib;
using Steamworks.Data;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;
using Object = UnityEngine.Object;

namespace WhiteKnuckleTogether {
    internal sealed class WKTPlacedRopeSync {
        private const float c_surface_search = 0.5f;
        private const int c_max_tracked_shots = 64;
        private static readonly Action<M_Level, GameObject> s_addPlacedObject = AccessTools.MethodDelegate<Action<M_Level, GameObject>>(
            AccessTools.Method(typeof(M_Level), "AddPlacedObject"));
        private static readonly Dictionary<GameObject, bool> s_effectHasRope = new();
        private static readonly List<Projectile> s_projectileScratch = new();
        private static Projectile? s_hitting;
        private static sbyte s_hittingEffect;
        private static GameObject? s_hitSpawn;
        private static bool s_cosmeticHit;
        private readonly WKTWorldSync m_sync;
        private readonly WKTNetwork m_network;
        private readonly WKTPlacedRopeRegistry m_registry = new();
        private readonly Dictionary<Projectile, (string Item, string Projectile)> m_shots = new();
        private readonly Dictionary<ulong, List<WKTRopePlaced>> m_pending = new();
        private readonly HashSet<uint> m_built = new();
        private uint m_counter;

        public WKTPlacedRopeSync(WKTWorldSync sync, WKTNetwork network) {
            m_sync = sync;
            m_network = network;
        }

        #region Local

        public void OnLocalShot(HandItem handItem, Projectile projectile) {
            if (handItem.item == null || string.IsNullOrEmpty(handItem.item.prefabName) || !CanLeaveRope(projectile)) return;
            if (m_shots.Count >= c_max_tracked_shots)
                PruneShots();
            m_shots[projectile] = (handItem.item.prefabName, WKTPrefabSearch.GetPrefabName(projectile.name));
        }

        public static void BeginHit(Projectile projectile, Projectile.HitEffect effect) {
            s_cosmeticHit = WKTPlayerShots.IsCosmetic(projectile);
            var sync = WKTWorldSync.Instance;
            if (sync == null || !sync.PlacedRopes.m_shots.ContainsKey(projectile)) return;
            s_hitting = projectile;
            s_hittingEffect = IndexOf(projectile, effect);
            s_hitSpawn = null;
        }

        public static GameObject SpawnHitEffect(GameObject original, Vector3 position, Quaternion rotation) {
            if (s_cosmeticHit && HasRope(original)) {
                var placeholder = new GameObject(original.name + " (shown elsewhere)");
                placeholder.transform.SetPositionAndRotation(position, rotation);
                Object.Destroy(placeholder);
                return placeholder;
            }
            var spawned = Object.Instantiate(original, position, rotation);
            if (s_hitting != null && HasRope(original))
                s_hitSpawn = spawned;
            return spawned;
        }

        public static void EndHit() {
            var projectile = s_hitting;
            var spawned = s_hitSpawn;
            s_hitting = null;
            s_hitSpawn = null;
            s_cosmeticHit = false;
            var sync = WKTWorldSync.Instance;
            if (projectile == null || spawned == null || sync == null || !sync.PlacedRopes.m_shots.Remove(projectile, out var shot)) return;
            sync.PlacedRopes.OnLocalPlaced(shot.Item, shot.Projectile, s_hittingEffect, spawned);
        }

        private void OnLocalPlaced(string itemPrefab, string projectile, sbyte effect, GameObject spawned) {
            var local = m_network.LocalPlayer;
            var levelInfo = WorldLoader.initialized ? WorldLoader.GetCurrentLevelFromBounds() : null;
            var level = levelInfo?.GetLevel();
            if (local == null || level == null || !WKTContentSeeding.TryGetLevelKey(level, out var levelKey)) return;
            var spawnedTransform = spawned.transform;
            var placed = new WKTRopePlaced(WKTPitonRegistry.MakeId(local.Id, ++m_counter), itemPrefab, projectile, effect, levelKey,
                WKTWorldOffset.ToWire(spawnedTransform.position, WKTWorldOffset.Get()), spawnedTransform.rotation);
            if (!m_registry.Add(placed)) return;
            m_built.Add(placed.Id);
            m_sync.Ropes.PreKey(spawned, placed.Id);
            m_sync.Handholds.RegisterRoot(spawned, WKTHandholdKeys.GetRootKey(WKTHandholdKeys.PlacedRopeSalt, placed.Id));
            var writer = m_network.BeginMessage(WKTMessageId.RopePlaced);
            placed.Write(writer);
            if (m_sync.IsHost)
                m_network.Broadcast(writer, SendType.Reliable);
            else
                m_network.SendToHost(writer, SendType.Reliable);
        }

        private static bool CanLeaveRope(Projectile projectile) {
            if (projectile.hitEffect != null && HasRope(projectile.hitEffect)) return true;
            if (projectile.customHitEffects == null) return false;
            foreach (var effect in projectile.customHitEffects) {
                if (effect?.hitEffect != null && HasRope(effect.hitEffect)) return true;
            }
            return false;
        }

        private static bool HasRope(GameObject effect) {
            if (s_effectHasRope.TryGetValue(effect, out var hasRope)) return hasRope;
            hasRope = effect.GetComponentInChildren<ENV_Rope>(true) != null;
            s_effectHasRope[effect] = hasRope;
            return hasRope;
        }

        private static sbyte IndexOf(Projectile projectile, Projectile.HitEffect effect) {
            var effects = projectile.customHitEffects;
            if (effects == null) return WKTRopePlaced.DEFAULT_EFFECT;
            for (var i = 0; i < effects.Count && i <= sbyte.MaxValue; i++) {
                if (ReferenceEquals(effects[i], effect)) return (sbyte)i;
            }
            return WKTRopePlaced.DEFAULT_EFFECT;
        }

        private void PruneShots() {
            s_projectileScratch.Clear();
            foreach (var projectile in m_shots.Keys) {
                if (projectile == null)
                    s_projectileScratch.Add(projectile!);
            }
            foreach (var projectile in s_projectileScratch)
                m_shots.Remove(projectile);
            s_projectileScratch.Clear();
        }

        #endregion

        #region Remote

        public void OnPlaced(WKTPlayer sender, NetDataReader reader) {
            if (!WKTRopePlaced.TryRead(reader, out var placed)) return;
            if (m_sync.IsHost) {
                if (sender.IsHost || WKTPitonRegistry.GetPlayer(placed.Id) != sender.Id || !m_registry.Add(placed)) return;
                Build(placed);
                var writer = m_network.BeginMessage(WKTMessageId.RopePlaced);
                placed.Write(writer);
                m_network.Broadcast(writer, SendType.Reliable, sender);
                return;
            }
            if (!sender.IsHost) return;
            m_registry.Add(placed);
            Build(placed);
        }

        private void Build(in WKTRopePlaced placed) {
            if (m_built.Contains(placed.Id)) return;
            if (!WKTContentSeeding.TryGetLevel(placed.LevelKey, out var level)) {
                if (!m_pending.TryGetValue(placed.LevelKey, out var waiting)) {
                    waiting = new List<WKTRopePlaced>();
                    m_pending.Add(placed.LevelKey, waiting);
                }
                waiting.Add(placed);
                return;
            }
            if (!TryFindEffect(placed, out var prefab, out var disableOnNoParent)) return;
            m_built.Add(placed.Id);
            var position = WKTWorldOffset.FromWire(placed.Position, WKTWorldOffset.Get());
            var spawned = Object.Instantiate(prefab!, position, placed.Rotation, level!.transform);
            m_sync.Ropes.PreKey(spawned, placed.Id);
            m_sync.Handholds.RegisterRoot(spawned, WKTHandholdKeys.GetRootKey(WKTHandholdKeys.PlacedRopeSalt, placed.Id));
            var forward = placed.Rotation * Vector3.forward;
            if (Physics.Raycast(position - forward * c_surface_search, forward, out var surface, c_surface_search * 2f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore)) {
                var softParent = spawned.AddComponent<UT_SoftParent>();
                softParent.Initialize(surface.collider.transform);
                softParent.disableOnNoParent = disableOnNoParent;
            }
            s_addPlacedObject(level, spawned);
        }

        private bool TryFindEffect(in WKTRopePlaced placed, out GameObject? prefab, out bool disableOnNoParent) {
            prefab = null;
            disableOnNoParent = true;
            var projectile = m_sync.PlayerShots.FindPrefab(placed.ItemPrefab, placed.Projectile);
            if (projectile == null) return false;
            if (placed.Effect == WKTRopePlaced.DEFAULT_EFFECT)
                prefab = projectile.hitEffect;
            else if (projectile.customHitEffects != null && placed.Effect < projectile.customHitEffects.Count) {
                var effect = projectile.customHitEffects[placed.Effect];
                prefab = effect?.hitEffect;
                disableOnNoParent = effect?.disableOnNoParent ?? true;
            }
            return prefab != null && HasRope(prefab);
        }

        #endregion

        #region Lifetime

        public void OnLevelKeyed(ulong levelKey) {
            if (!m_pending.Remove(levelKey, out var waiting)) return;
            foreach (var placed in waiting)
                Build(placed);
        }

        public void OnLevelForgetting(ulong levelKey) {
            m_pending.Remove(levelKey);
            foreach (var placed in m_registry.Ropes) {
                if (placed.LevelKey == levelKey)
                    m_built.Remove(placed.Id);
            }
            if (m_sync.IsHost)
                m_registry.ForgetLevel(levelKey);
        }

        public void SendAll(WKTPlayer player) {
            foreach (var placed in m_registry.Ropes) {
                var writer = m_network.BeginMessage(WKTMessageId.RopePlaced);
                placed.Write(writer);
                m_network.SendToPlayer(player, writer, SendType.Reliable);
            }
        }

        #endregion
    }
}
