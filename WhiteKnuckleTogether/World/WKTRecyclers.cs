using System.Collections.Generic;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal sealed class WKTRecyclers {
        private readonly WKTWorldSync m_sync;
        private readonly WKTNetwork m_network;
        private readonly Dictionary<ushort, byte> m_droppers = new();
        private readonly Dictionary<int, Queue<byte>> m_payouts = new();
        private ENV_Recycler? m_running;

        public WKTRecyclers(WKTWorldSync sync, WKTNetwork network) {
            m_sync = sync;
            m_network = network;
        }

        public static byte PayeeOf(bool hasDropper, byte dropper, byte hostId) => hasDropper ? dropper : hostId;

        public byte PayeeOf(Component? dropObject) {
            var hasDropper = false;
            byte dropper = 0;
            if (dropObject != null && dropObject.TryGetComponent<WKTNetIdentity>(out var identity) && identity.Handle != 0)
                hasDropper = m_droppers.TryGetValue(identity.Handle, out dropper);
            return PayeeOf(hasDropper, dropper, m_network.LocalPlayer?.Id ?? WKTEntityAuthority.NOBODY);
        }

        public void Clear() {
            m_droppers.Clear();
            m_payouts.Clear();
            m_running = null;
        }

        public void OnDropped(ushort handle, byte playerId) {
            if (handle != 0)
                m_droppers[handle] = playerId;
        }

        public void Forget(ushort handle) => m_droppers.Remove(handle);

        public bool BeforeUpdate(ENV_Recycler recycler) {
            if (!m_sync.IsHost) return false;
            m_running = recycler;
            return true;
        }

        public void AfterUpdate() => m_running = null;

        public void OnItemDestroyed(Item item) {
            if (m_running == null || item.hasBeenDestroyed) return;
            var id = m_running.GetInstanceID();
            if (!m_payouts.TryGetValue(id, out var queue)) {
                queue = new Queue<byte>();
                m_payouts[id] = queue;
            }
            queue.Enqueue(PayeeOf(item.GetDropObject(false)));
        }

        public bool IsRemotePayout(ENV_Recycler recycler) =>
            m_payouts.TryGetValue(recycler.GetInstanceID(), out var queue) && queue.Count > 0 && queue.Peek() is var payee &&
            payee != WKTEntityAuthority.NOBODY && payee != m_network.LocalPlayer?.Id;

        public void Pay(ENV_Recycler recycler, int amount, bool global) {
            m_sync.Hazards.OnRecycler(recycler, WKTHazardCall.RecyclerCash);
            var payee = m_payouts.TryGetValue(recycler.GetInstanceID(), out var queue) && queue.Count > 0 ? queue.Dequeue() : WKTEntityAuthority.NOBODY;
            if (payee == WKTEntityAuthority.NOBODY || payee == m_network.LocalPlayer?.Id) {
                CL_GameManager.AddRoaches(amount, global);
                return;
            }
            WKTTargets.SendEffect(payee, new WKTPlayerEffect(WKTPlayerEffectId.AddRoaches, amount));
        }
    }
}
