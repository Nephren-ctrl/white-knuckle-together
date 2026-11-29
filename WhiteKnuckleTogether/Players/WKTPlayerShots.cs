using System;
using System.Collections.Generic;
using HarmonyLib;
using Steamworks.Data;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;
using Object = UnityEngine.Object;

namespace WhiteKnuckleTogether {
    /// <summary>
    /// Shots and throws players fire from hand items in a synced co-op run. The shooter's own shot is the game's: it recoils,
    /// pushes and hits at once, and its hits on host objects go to the host like any other. Everyone else is sent the shot and
    /// shows a cosmetic copy that never hits anything. A rebar left in a wall becomes a shared world item through the local
    /// spawn scope (see <see cref="WKTWorldSync.BeginLocalSpawn"/>), so anyone can climb or take it. Return rebars are shared
    /// by <see cref="WKTReturnRebarSync"/> instead. Owned by <see cref="WKTWorldSync"/>.
    /// </summary>
    internal sealed class WKTPlayerShots {
        private const int c_max_cosmetic = 256;
        /// <summary>How close to its thrower a boomerang is caught (<c>Projectile_Boomerang.ReturnUpdate</c>).</summary>
        private const float c_catch_distance = 1.5f;
        /// <summary>How far from its thrower a boomerang turns back by itself.</summary>
        private const float c_return_distance = 100f;
        /// <summary>How long after the throw a boomerang can be caught without having turned back.</summary>
        private const float c_early_catch_seconds = 0.25f;
        private static readonly AccessTools.FieldRef<Projectile, Vector3> s_velocity = AccessTools.FieldRefAccess<Projectile, Vector3>("velocity");
        private static readonly AccessTools.FieldRef<Projectile_Boomerang, float> s_returnTime = AccessTools.FieldRefAccess<Projectile_Boomerang, float>("curReturnTime");
        private static readonly Action<Projectile_Boomerang> s_startReturn =
            AccessTools.MethodDelegate<Action<Projectile_Boomerang>>(AccessTools.Method(typeof(Projectile_Boomerang), "StartReturn"));
        private static readonly HashSet<Projectile> s_cosmetic = new();
        /// <summary>Who threw each boomerang shown here.</summary>
        private static readonly Dictionary<Projectile_Boomerang, byte> s_throwers = new();
        private static readonly HashSet<string> s_unshown = new();
        private readonly WKTWorldSync m_sync;
        private readonly WKTNetwork m_network;
        /// <summary>Projectile prefabs by item and projectile name, found once.</summary>
        private readonly Dictionary<(string Item, string Projectile), Projectile?> m_prefabs = new();

        public WKTPlayerShots(WKTWorldSync sync, WKTNetwork network) {
            m_sync = sync;
            m_network = network;
        }

        /// <summary>Whether a projectile is another player's shot shown here, which must never hit anything.</summary>
        public static bool IsCosmetic(Projectile projectile) => s_cosmetic.Count != 0 && s_cosmetic.Contains(projectile);

        /// <summary>The scissors throwing while their <c>Throw</c> runs here, else null.</summary>
        public static HandItem? Throwing { get; set; }

        public static void ClearCosmetic() {
            s_cosmetic.Clear();
            s_throwers.Clear();
        }

        /// <summary>
        /// Instead of a boomerang's own return, for another player's shown here: the game's follows the local player's aim and
        /// flies back to and gives itself to them. This one follows its thrower's aim as shown here, turns back as the game's
        /// does, flies to its thrower and is gone on reaching them. False skips the game's.
        /// </summary>
        public static bool BeforeBoomerangReturn(Projectile_Boomerang boomerang) {
            if (!IsCosmetic(boomerang)) return true;
            if (!s_throwers.TryGetValue(boomerang, out var thrower) || !WKTPlayerPositions.TryGetRemotePosition(thrower, out var target)) {
                Remove(boomerang);
                return false;
            }
            var position = boomerang.transform.position;
            var distance = Vector3.Distance(target, position);
            if (!boomerang.returning && (distance > c_return_distance || s_returnTime(boomerang) > boomerang.returnTimer)) {
                s_startReturn(boomerang);
                return false;
            }
            if ((boomerang.returning || s_returnTime(boomerang) > c_early_catch_seconds) && distance < c_catch_distance) {
                Remove(boomerang);
                return false;
            }
            var velocity = s_velocity(boomerang);
            if (boomerang.returning)
                s_velocity(boomerang) = Vector3.Lerp(velocity.normalized, (target - position).normalized, Time.deltaTime * boomerang.returnRotate).normalized *
                                        boomerang.returnSpeed;
            else if (WKTPlayerSync.Instance != null && WKTPlayerSync.Instance.TryGetRemote(thrower, out var remote)) {
                // Steers toward where the thrower looks, at its distance from them, as the game's does from the local camera.
                var head = remote.Head;
                var aim = head.position + head.forward * Vector3.Distance(head.position, position);
                s_velocity(boomerang) = Vector3.Lerp(velocity.normalized, (aim - position).normalized, Time.deltaTime * boomerang.camFollow).normalized * boomerang.speed;
            }
            return false;
        }

        private static void Remove(Projectile_Boomerang boomerang) {
            s_throwers.Remove(boomerang);
            s_cosmetic.Remove(boomerang);
            Object.Destroy(boomerang.gameObject);
        }

        /// <summary>Makes a projectile only show, never hitting anything, or makes it hit again.</summary>
        public static void SetCosmetic(Projectile projectile, bool cosmetic) {
            if (!cosmetic) {
                s_cosmetic.Remove(projectile);
                return;
            }
            if (s_cosmetic.Count >= c_max_cosmetic)
                s_cosmetic.RemoveWhere(p => p == null);
            s_cosmetic.Add(projectile);
        }

        /// <summary>The local player fired <paramref name="projectile"/> from <paramref name="handItem"/>: everyone else is told.</summary>
        public void OnLocalShot(HandItem handItem, Projectile? projectile) {
            if (projectile == null || handItem.item == null || string.IsNullOrEmpty(handItem.item.prefabName)) return;
            var local = m_network.LocalPlayer;
            if (local == null) return;
            m_sync.PlacedRopes.OnLocalShot(handItem, projectile);
            if (projectile is Projectile_ReturnRebar rebar) {
                m_sync.ReturnRebars.OnLocalThrow(handItem, rebar);
                return;
            }
            if (!WKTPlayerShotTypes.IsShown(projectile.GetType())) {
                if (s_unshown.Add(projectile.GetType().Name))
                    WKT.Instance.Logger.LogInfo($"Shots of type {projectile.GetType().Name} are not shown to other players.");
                return;
            }
            var shotTransform = projectile.transform;
            var velocity = Vector3.ClampMagnitude(s_velocity(projectile), WKTPlayerShot.MAX_SPEED);
            var shot = new WKTPlayerShot(local.Id, handItem.item.prefabName, WKTPrefabSearch.GetPrefabName(projectile.name),
                WKTWorldOffset.ToWire(shotTransform.position, WKTWorldOffset.Get()), shotTransform.rotation, velocity);
            var writer = m_network.BeginMessage(WKTMessageId.PlayerShot);
            shot.Write(writer);
            if (m_sync.IsHost)
                m_network.Broadcast(writer, SendType.Reliable);
            else
                m_network.SendToHost(writer, SendType.Reliable);
        }

        public void OnShot(WKTPlayer sender, NetDataReader reader) {
            if (!WKTPlayerShot.TryRead(reader, out var shot)) return;
            if (m_sync.IsHost) {
                if (sender.IsHost) return;
                // Whoever sent it fired it.
                shot = new WKTPlayerShot(sender.Id, shot.ItemPrefab, shot.Projectile, shot.Position, shot.Rotation, shot.Velocity);
                Show(shot);
                var writer = m_network.BeginMessage(WKTMessageId.PlayerShot);
                shot.Write(writer);
                m_network.Broadcast(writer, SendType.Reliable, sender);
                return;
            }
            if (!sender.IsHost || shot.Shooter == m_network.LocalPlayer?.Id) return;
            Show(shot);
        }

        private void Show(in WKTPlayerShot shot) {
            var prefab = FindPrefab(shot.ItemPrefab, shot.Projectile);
            if (prefab == null || !WKTPlayerShotTypes.IsShown(prefab.GetType())) return;
            var instance = Object.Instantiate(prefab, WKTWorldOffset.FromWire(shot.Position, WKTWorldOffset.Get()), shot.Rotation);
            SetCosmetic(instance, true);
            if (instance is Projectile_Boomerang boomerang)
                s_throwers[boomerang] = shot.Shooter;
            // Initialize scales its direction by the prefab's speed; the shot carries the velocity itself.
            instance.Initialize(instance.speed > 0f ? shot.Velocity / instance.speed : shot.Velocity);
        }

        /// <summary>The projectile prefab named <paramref name="projectile"/> among <paramref name="itemPrefab"/>'s, searched once.</summary>
        public Projectile? FindPrefab(string itemPrefab, string projectile) {
            var key = (itemPrefab, projectile);
            if (m_prefabs.TryGetValue(key, out var cached)) return cached;
            Projectile? found = null;
            try {
                var item = CL_AssetManager.GetItemObjectPrefab(itemPrefab);
                var handItem = item != null && item.itemData != null ? item.itemData.handItemAsset : null;
                if (handItem != null)
                    found = WKTPrefabSearch.FindProjectile(handItem.gameObject, projectile);
            }
            catch (Exception) {
                // Unknown ids throw inside the asset manager.
            }
            m_prefabs[key] = found;
            if (found == null && s_unshown.Add($"{itemPrefab}/{projectile}"))
                WKT.Instance.Logger.LogWarning($"Cannot show other players' {projectile} shots from {itemPrefab}: no such projectile.");
            return found;
        }
    }
}
