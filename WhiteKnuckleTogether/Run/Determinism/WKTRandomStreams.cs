using System;
using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    internal sealed class WKTRandomStreams<TState> where TState : struct {
        public const int MAX_DEPTH = 64;
        private readonly IRandomStateAccess<TState> m_random;
        private readonly Func<int, TState> m_createState;
        private readonly Dictionary<int, ulong> m_componentKeys = new(4096);
        private readonly Dictionary<ulong, Stream> m_streams = new(1024);
        private readonly ulong[] m_scopeStack = new ulong[MAX_DEPTH];
        private int m_depth;

        public bool IsInScope => m_depth > 0;
        public int KeyCount => m_componentKeys.Count;
        public int StreamCount => m_streams.Count;

        public WKTRandomStreams(IRandomStateAccess<TState> random, Func<int, TState> createState) {
            m_random = random ?? throw new ArgumentNullException(nameof(random));
            m_createState = createState ?? throw new ArgumentNullException(nameof(createState));
        }

        public void SetKey(int componentId, ulong key) => m_componentKeys[componentId] = key;

        public bool TryGetKey(int componentId, out ulong key) => m_componentKeys.TryGetValue(componentId, out key);

        public void RemoveKey(int componentId) => m_componentKeys.Remove(componentId);

        public ulong NextSpawnKey() {
            if (m_depth == 0) throw new InvalidOperationException("No stream is entered.");
            var streamKey = m_scopeStack[m_depth - 1];
            var stream = m_streams[streamKey];
            stream.SpawnCount++;
            m_streams[streamKey] = stream;
            return WKTStableHash.Mix(streamKey, stream.SpawnCount);
        }

        public Token Enter(ulong componentKey, ulong methodSalt) {
            if (m_depth == MAX_DEPTH) return default;
            var streamKey = WKTStableHash.Mix(componentKey, methodSalt);
            var outer = m_random.State;
            if (!m_streams.TryGetValue(streamKey, out var stream)) {
                stream = new Stream { State = m_createState(WKTStableHash.ToSeed(streamKey)) };
                m_streams.Add(streamKey, stream);
            }
            m_random.State = stream.State;
            m_scopeStack[m_depth++] = streamKey;
            return new Token(streamKey, outer, m_depth);
        }

        public void Exit(in Token token) {
            if (!token.IsActive) return;
            if (token.Depth != m_depth) throw new InvalidOperationException($"Streams exited out of order: depth {token.Depth}, expected {m_depth}.");
            var stream = m_streams[token.StreamKey];
            stream.State = m_random.State;
            m_streams[token.StreamKey] = stream;
            m_random.State = token.Outer;
            m_depth--;
        }

        public void Clear() {
            if (m_depth != 0) throw new InvalidOperationException("Cannot clear while a stream is entered.");
            m_componentKeys.Clear();
            m_streams.Clear();
        }

        public readonly struct Token {
            public readonly ulong StreamKey;
            public readonly TState Outer;
            public readonly int Depth;

            public bool IsActive => Depth > 0;

            public Token(ulong streamKey, TState outer, int depth) {
                StreamKey = streamKey;
                Outer = outer;
                Depth = depth;
            }
        }

        private struct Stream {
            public TState State;
            public uint SpawnCount;
        }
    }
}
