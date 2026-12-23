using System;
using System.Collections.Generic;
using HarmonyLib;
using Steamworks.Data;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;
using Object = UnityEngine.Object;

namespace WhiteKnuckleTogether {
    internal sealed class WKTPlayerShots {
        private const int c_max_cosmetic = 256;
        private const float c_catch_distance = 1.5f;
        private const float c_return_distance = 100f;
        private const float c_early_catch_seconds = 0.25f;
        private static readonly AccessTools.FieldRef<Projectile, Vector3> s_velocity = AccessTools.FieldRefAccess<Projectile, Vector3>("velocity");
        private static readonly AccessTools.FieldRef<Projectile_Boomerang, float> s_returnTime = AccessTools.FieldRefAccess<Projectile_Boomerang, float>("curReturnTime");
        private static readonly Action<Projectile_Boomerang> s_startReturn =
            AccessTools.MethodDelegate<Action<Projectile_Boomerang>>(AccessTools.Method(typeof(Projectile_Boomerang), "StartReturn"));
        private static readonly HashSet<Projectile> s_cosmetic = new();
        private static readonly Dictionary<Projectile_Boomerang, byte> s_throwers = new();
        private static readonly HashSet<string> s_unshown = new();
        private readonly WKTWorldSync m_sync;
        private readonly WKTNetwork m_network;
        private readonly Dictionary<(string Item, string Projectile), Projectile?> m_prefabs = new();

        public WKTPlayerShots(WKTWorldSync sync, WKTNetwork network) {
            m_sync = sync;
            m_network = network;
        }

        public static bool IsCosmetic(Projectile projectile) => s_cosmetic.Count != 0 && s_cosmetic.Contains(projectile);

        public static HandItem? Throwing { get; set; }

        public static void ClearCosmetic() {
            s_cosmetic.Clear();
            s_throwers.Clear();
        }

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

        public static void SetCosmetic(Projectile projectile, bool cosmetic) {
            if (!cosmetic) {
                s_cosmetic.Remove(projectile);
                return;
            }
            if (s_cosmetic.Count >= c_max_cosmetic)
                s_cosmetic.RemoveWhere(p => p == null);
            s_cosmetic.Add(projectile);
        }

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
            instance.Initialize(instance.speed > 0f ? shot.Velocity / instance.speed : shot.Velocity);
        }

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
            }
            m_prefabs[key] = found;
            if (found == null && s_unshown.Add($"{itemPrefab}/{projectile}"))
                WKT.Instance.Logger.LogWarning($"Cannot show other players' {projectile} shots from {itemPrefab}: no such projectile.");
            return found;
        }
    }
}
