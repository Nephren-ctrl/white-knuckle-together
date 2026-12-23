using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;

namespace WhiteKnuckleTogether {
    internal sealed class WKTRhoAltars {
        public const byte NO_REWARD = byte.MaxValue;
        private static readonly AccessTools.FieldRef<ENV_RhoAltar, int> s_currentTrades = AccessTools.FieldRefAccess<ENV_RhoAltar, int>("currentTrades");
        private static readonly AccessTools.FieldRef<ENV_RhoAltar, int> s_currentValue = AccessTools.FieldRefAccess<ENV_RhoAltar, int>("currentValue");
        private static readonly AccessTools.FieldRef<ENV_RhoAltar, List<GameObject>> s_ignoreList = AccessTools.FieldRefAccess<ENV_RhoAltar, List<GameObject>>("ignoreList");
        private readonly WKTWorldSync m_sync;
        private readonly Dictionary<int, byte> m_payees = new();
        private readonly HashSet<int> m_wired = new();
        private ENV_RhoAltar? m_running;
        private int m_before;
        private byte m_taker;
        private byte m_reward = NO_REWARD;

        public WKTRhoAltars(WKTWorldSync sync) => m_sync = sync;

        public static void Replay(ENV_RhoAltar altar, WKTHazardCall call, byte reward) {
            var position = altar.transform.position;
            switch (call) {
                case WKTHazardCall.AltarPlace:
                    RunPresentation(altar.placeEvent);
                    break;
                case WKTHazardCall.AltarDeny:
                    AudioManager.PlaySound(altar.denySound, position);
                    break;
                case WKTHazardCall.AltarReceive:
                    AudioManager.PlaySound(altar.recieveSound, position);
                    RunPresentation(altar.recieveEvent);
                    break;
                case WKTHazardCall.AltarTrade:
                    if (altar.rewards != null && reward < altar.rewards.Count)
                        RunPresentation(altar.rewards[reward]?.tradeEvent);
                    if (altar.acceptSounds is { Count: > 0 } sounds)
                        AudioManager.PlaySound(sounds[Random.Range(0, sounds.Count)], position);
                    RunPresentation(altar.tradeEvent);
                    break;
            }
        }

        public void Clear() {
            m_payees.Clear();
            m_wired.Clear();
            m_running = null;
        }

        public bool BeforeCheck(ENV_RhoAltar altar, Item_Object item, out int ignored) {
            ignored = -1;
            if (!m_sync.IsHost) return false;
            var list = s_ignoreList(altar);
            if (s_currentTrades(altar) < altar.maxTrades && !list.Contains(item.gameObject))
                ignored = list.Count;
            return true;
        }

        public void AfterCheck(ENV_RhoAltar altar, int ignored) {
            if (ignored >= 0)
                m_sync.Hazards.OnAltar(altar, s_ignoreList(altar).Count > ignored ? WKTHazardCall.AltarPlace : WKTHazardCall.AltarDeny);
        }

        public bool BeforeTake(ENV_RhoAltar altar, Item_Object? item) {
            if (item == null || item.itemData == null || item.itemData.hasBeenDestroyed) return false;
            m_running = altar;
            m_before = s_currentValue(altar);
            m_taker = m_sync.Recyclers.PayeeOf(item);
            WKTMotherTrades.BeginReward(m_taker);
            return true;
        }

        public void AfterTake() {
            WKTMotherTrades.EndReward();
            var altar = m_running;
            m_running = null;
            if (altar == null || s_currentValue(altar) <= m_before) return;
            m_payees[altar.GetInstanceID()] = m_taker;
            m_sync.Hazards.OnAltar(altar, WKTHazardCall.AltarReceive);
        }

        public bool BeforeTrade(ENV_RhoAltar altar) {
            if (!m_sync.IsHost) return false;
            Wire(altar);
            m_running = altar;
            m_before = s_currentTrades(altar);
            m_reward = NO_REWARD;
            if (m_payees.TryGetValue(altar.GetInstanceID(), out var payee))
                WKTMotherTrades.BeginReward(payee);
            return true;
        }

        public void AfterTrade() {
            WKTMotherTrades.EndReward();
            var altar = m_running;
            m_running = null;
            if (altar == null || s_currentTrades(altar) == m_before) return;
            m_payees.Remove(altar.GetInstanceID());
            m_sync.Hazards.OnAltar(altar, WKTHazardCall.AltarTrade, m_reward);
        }

        private static void RunPresentation(UnityEvent? unityEvent) {
            if (unityEvent == null) return;
            var masks = default(WKTListenerMasks);
            var count = unityEvent.GetPersistentEventCount();
            for (var i = 0; i < count; i++) {
                var target = unityEvent.GetPersistentTarget(i);
                masks = masks.With(i, target != null && (target is UT_ScrawlEffect || WKTWorldWiring.IsEntityLocalTarget(target.GetType(), false)));
            }
            WKTUnityEventFields.InvokeFiltered(unityEvent, null, masks, false);
        }

        private void Wire(ENV_RhoAltar altar) {
            if (altar.rewards == null || !m_wired.Add(altar.GetInstanceID())) return;
            for (var i = 0; i < altar.rewards.Count && i < NO_REWARD; i++) {
                var index = (byte)i;
                altar.rewards[i]?.tradeEvent?.AddListener(() => m_reward = index);
            }
        }
    }
}
