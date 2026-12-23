using System;
using System.Collections;

namespace WhiteKnuckleTogether {
    internal sealed class WKTIsolatedRandomEnumerator<TState> : IEnumerator where TState : struct {
        private readonly IEnumerator m_inner;
        private readonly IRandomStateAccess<TState> m_random;
        private TState m_innerState;
        private bool m_hasInnerState;

        public object? Current => m_inner.Current;

        public WKTIsolatedRandomEnumerator(IEnumerator inner, IRandomStateAccess<TState> random) {
            m_inner = inner ?? throw new ArgumentNullException(nameof(inner));
            m_random = random ?? throw new ArgumentNullException(nameof(random));
        }

        public bool MoveNext() {
            var outerState = m_random.State;
            if (m_hasInnerState)
                m_random.State = m_innerState;
            try {
                return m_inner.MoveNext();
            }
            finally {
                m_innerState = m_random.State;
                m_hasInnerState = true;
                m_random.State = outerState;
            }
        }

        public void Reset() => throw new NotSupportedException();
    }
}
