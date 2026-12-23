using System.Collections.Generic;
using JetBrains.Annotations;
using UnityEngine;

namespace WhiteKnuckleTogether {
    internal sealed class WKTAnimatorMemory : MonoBehaviour {
        private readonly Dictionary<string, bool> m_bools = new();
        private readonly List<string> m_triggers = new();
        private Animator? m_animator;
        private bool m_pending;

        public static void Remember(Animator animator, string parameter, bool value) => Get(animator).m_bools[parameter] = value;

        public static void RememberTrigger(Animator animator, string parameter) {
            var memory = Get(animator);
            if (!memory.m_triggers.Contains(parameter))
                memory.m_triggers.Add(parameter);
        }

        private static WKTAnimatorMemory Get(Animator animator) {
            if (!animator.TryGetComponent<WKTAnimatorMemory>(out var memory))
                memory = animator.gameObject.AddComponent<WKTAnimatorMemory>();
            memory.m_animator = animator;
            memory.m_pending = true;
            return memory;
        }

        [UsedImplicitly]
        private void OnEnable() => m_pending = m_bools.Count > 0 || m_triggers.Count > 0;

        [UsedImplicitly]
        private void Update() {
            if (!m_pending || m_animator == null || !m_animator.isActiveAndEnabled) return;
            m_pending = false;
            foreach (var pair in m_bools)
                m_animator.SetBool(pair.Key, pair.Value);
            foreach (var trigger in m_triggers)
                m_animator.SetTrigger(trigger);
            m_triggers.Clear();
        }
    }
}
