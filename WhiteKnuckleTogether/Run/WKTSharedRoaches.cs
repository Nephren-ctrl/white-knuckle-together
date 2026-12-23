using System;
using System.Collections.Generic;
using JetBrains.Annotations;
using UnityEngine;
using WhiteKnuckleTogether.Networking.LiteNetLib;
using Object = UnityEngine.Object;
using SendType = Steamworks.Data.SendType;

namespace WhiteKnuckleTogether {
    internal sealed class WKTSharedRoaches : MonoBehaviour {
        private const float c_hold_timeout = 15f;
        private const int c_max_change = 9999;
        private readonly Dictionary<(byte Player, byte Request), (int Cost, float Since)> m_holds = new();
        private readonly List<(byte, byte)> m_scratch = new();
        private WKTNetwork m_network = null!;
        private Action<Object, int>? m_pendingBuy;
        private Object? m_pendingTarget;
        private int m_pendingArg;
        private byte m_pendingRequest;
        private byte m_nextRequest;
        private int m_prepaid;
        private bool m_contributed;

        public static WKTSharedRoaches? Instance { get; private set; }
        public static bool IsApplying { get; private set; }

        [UsedImplicitly]
        private void Awake() {
            m_network = WKT.Instance.Network;
            if (!m_network.Session.ShareRoaches) {
                enabled = false;
                return;
            }
            Instance = this;
            m_network.Messages.Register(WKTMessageId.RoachChange, OnChange);
            m_network.Messages.Register(WKTMessageId.RoachTotal, OnTotal);
            m_network.Messages.Register(WKTMessageId.RoachSpendRequest, OnSpendRequest);
            m_network.Messages.Register(WKTMessageId.RoachSpendAnswer, OnSpendAnswer);
        }

        [UsedImplicitly]
        private void OnDestroy() {
            if (Instance != this) return;
            Instance = null;
            if (WKT.InstanceOrNull == null) return;
            m_network.Messages.Unregister(WKTMessageId.RoachChange);
            m_network.Messages.Unregister(WKTMessageId.RoachTotal);
            m_network.Messages.Unregister(WKTMessageId.RoachSpendRequest);
            m_network.Messages.Unregister(WKTMessageId.RoachSpendAnswer);
        }

        [UsedImplicitly]
        private void Update() {
            if (!m_contributed && ENT_Player.playerObject != null && CL_GameManager.gMan != null) {
                m_contributed = true;
                if (m_network.Mode != NetworkMode.Host)
                    SendChange(CL_GameManager.GetRoaches());
                else
                    BroadcastTotal();
            }
            if (m_network.Mode != NetworkMode.Host || m_holds.Count == 0) return;
            m_scratch.Clear();
            foreach (var pair in m_holds) {
                if (Time.unscaledTime - pair.Value.Since > c_hold_timeout)
                    m_scratch.Add(pair.Key);
            }
            foreach (var key in m_scratch)
                m_holds.Remove(key);
        }

        #region Changes

        public void OnLocalChange(int amount) {
            if (IsApplying || amount == 0) return;
            if (m_network.Mode == NetworkMode.Host) {
                BroadcastTotal();
                return;
            }
            if (amount < 0 && m_prepaid > 0) {
                var paid = Mathf.Min(m_prepaid, -amount);
                m_prepaid -= paid;
                SendChange(amount, paid);
                return;
            }
            SendChange(amount);
        }

        private void SendChange(int amount, int fromHold = 0) {
            var writer = m_network.BeginMessage(WKTMessageId.RoachChange);
            writer.Put(Mathf.Clamp(amount, -c_max_change, c_max_change));
            writer.Put(fromHold);
            m_network.SendToHost(writer, SendType.Reliable);
        }

        private void OnChange(WKTPlayer sender, NetDataReader reader) {
            if (m_network.Mode != NetworkMode.Host || sender.IsHost || !reader.TryGetInt(out var amount) || !reader.TryGetInt(out var fromHold) ||
                amount < -c_max_change || amount > c_max_change || fromHold < 0) return;
            if (fromHold > 0)
                ReleaseHold(sender.Id, fromHold);
            IsApplying = true;
            try {
                CL_GameManager.AddRoaches(amount);
            }
            finally {
                IsApplying = false;
            }
            BroadcastTotal();
        }

        private void ReleaseHold(byte player, int amount) {
            m_scratch.Clear();
            foreach (var pair in m_holds) {
                if (pair.Key.Player == player && amount > 0) {
                    amount -= pair.Value.Cost;
                    m_scratch.Add(pair.Key);
                }
            }
            foreach (var key in m_scratch)
                m_holds.Remove(key);
        }

        private void BroadcastTotal() {
            var writer = m_network.BeginMessage(WKTMessageId.RoachTotal);
            writer.Put(CL_GameManager.GetRoaches());
            m_network.Broadcast(writer, SendType.Reliable);
        }

        private void OnTotal(WKTPlayer sender, NetDataReader reader) {
            if (m_network.Mode == NetworkMode.Host || !sender.IsHost || !reader.TryGetInt(out var total) || total < 0) return;
            IsApplying = true;
            try {
                CL_GameManager.AddRoaches(total - CL_GameManager.GetRoaches());
            }
            finally {
                IsApplying = false;
            }
        }

        #endregion

        #region Purchases

        public bool BeforePurchase(int cost, Action<Object, int> buy, Object target, int arg = 0) {
            if (cost <= 0) return true;
            if (m_network.Mode == NetworkMode.Host) {
                if (CL_GameManager.GetRoaches() - GetHeld() >= cost) return true;
                WKTToast.Show("Not enough roaches: another player is buying with them.");
                return false;
            }
            if (m_prepaid >= cost) return true;
            if (m_pendingBuy != null) return false;
            m_pendingBuy = buy;
            m_pendingTarget = target;
            m_pendingArg = arg;
            m_pendingRequest = ++m_nextRequest;
            var writer = m_network.BeginMessage(WKTMessageId.RoachSpendRequest);
            writer.Put(m_pendingRequest);
            writer.Put(cost);
            m_network.SendToHost(writer, SendType.Reliable);
            return false;
        }

        private void OnSpendRequest(WKTPlayer sender, NetDataReader reader) {
            if (m_network.Mode != NetworkMode.Host || sender.IsHost || !reader.TryGetByte(out var request) || !reader.TryGetInt(out var cost) ||
                cost <= 0 || cost > c_max_change) return;
            var approved = CL_GameManager.GetRoaches() - GetHeld() >= cost;
            if (approved)
                m_holds[(sender.Id, request)] = (cost, Time.unscaledTime);
            var writer = m_network.BeginMessage(WKTMessageId.RoachSpendAnswer);
            writer.Put(request);
            writer.Put(approved);
            writer.Put(cost);
            m_network.SendToPlayer(sender, writer, SendType.Reliable);
        }

        private void OnSpendAnswer(WKTPlayer sender, NetDataReader reader) {
            if (!sender.IsHost || !reader.TryGetByte(out var request) || !reader.TryGetBool(out var approved) || !reader.TryGetInt(out var cost) ||
                request != m_pendingRequest || m_pendingBuy == null) return;
            var buy = m_pendingBuy;
            var target = m_pendingTarget;
            m_pendingBuy = null;
            m_pendingTarget = null;
            if (!approved) {
                WKTToast.Show("Not enough roaches: another player spent them first.");
                return;
            }
            m_prepaid = cost;
            if (target != null)
                buy(target, m_pendingArg);
            if (m_prepaid <= 0) return;
            m_prepaid = 0;
            SendChange(0, cost);
        }

        #endregion

        private int GetHeld() {
            var held = 0;
            foreach (var hold in m_holds.Values)
                held += hold.Cost;
            return held;
        }
    }
}
