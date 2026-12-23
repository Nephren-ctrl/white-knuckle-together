using System;

namespace WhiteKnuckleTogether {
    internal sealed class WKTVoiceJitterBuffer {
        public const int CAPACITY = 32;
        public const int MIN_DELAY_FRAMES = 2;
        public const int START_DELAY_FRAMES = 3;
        public const int MAX_DELAY_FRAMES = 8;
        public const int STOP_AFTER_EMPTY_PULLS = 10;
        public const int SHRINK_AFTER_FRAMES = 500;
        private readonly byte[][] m_packets = new byte[CAPACITY][];
        private readonly int[] m_lengths = new int[CAPACITY];
        private readonly ushort[] m_sequences = new ushort[CAPACITY];
        private readonly bool[] m_filled = new bool[CAPACITY];
        private int m_filledCount;
        private ushort m_next;
        private bool m_playing;
        private int m_emptyPulls;
        private int m_smoothFrames;

        public int DelayFrames { get; private set; } = START_DELAY_FRAMES;
        public bool IsPlaying => m_playing;
        public int BufferedCount => m_filledCount;

        public WKTVoiceJitterBuffer() {
            for (var i = 0; i < CAPACITY; i++)
                m_packets[i] = new byte[WKTVoiceConsts.MAX_PACKET_BYTES];
        }

        public bool Insert(ushort sequence, byte[] data, int offset, int length) {
            if (length <= 0 || length > WKTVoiceConsts.MAX_PACKET_BYTES) return false;
            if (m_playing) {
                var ahead = Delta(sequence, m_next);
                if (ahead < 0) return false;
                if (ahead >= CAPACITY)
                    Restart();
            }
            var slot = sequence % CAPACITY;
            if (m_filled[slot]) {
                if (m_sequences[slot] == sequence) return false;
                m_filledCount--;
            }
            Buffer.BlockCopy(data, offset, m_packets[slot], 0, length);
            m_lengths[slot] = length;
            m_sequences[slot] = sequence;
            m_filled[slot] = true;
            m_filledCount++;
            return true;
        }

        public WKTVoiceFrameKind Pull(out byte[] packet, out int length) {
            packet = Array.Empty<byte>();
            length = 0;
            if (!m_playing && !TryStart()) return WKTVoiceFrameKind.Silence;
            var slot = m_next % CAPACITY;
            if (IsWaiting(slot, m_next)) {
                packet = m_packets[slot];
                length = m_lengths[slot];
                Take(slot);
                return Advance(WKTVoiceFrameKind.Packet);
            }
            if (m_filledCount == 0) {
                if (++m_emptyPulls == 1)
                    Grow();
                if (m_emptyPulls >= STOP_AFTER_EMPTY_PULLS)
                    Restart();
                return m_playing ? WKTVoiceFrameKind.Lost : WKTVoiceFrameKind.Silence;
            }
            var nextSequence = (ushort)(m_next + 1);
            var nextSlot = nextSequence % CAPACITY;
            if (IsWaiting(nextSlot, nextSequence)) {
                packet = m_packets[nextSlot];
                length = m_lengths[nextSlot];
                return Advance(WKTVoiceFrameKind.FromNext);
            }
            return Advance(WKTVoiceFrameKind.Lost);
        }

        public static int Delta(ushort a, ushort b) => (short)(a - b);

        private bool IsWaiting(int slot, ushort sequence) => m_filled[slot] && m_sequences[slot] == sequence;

        private void Take(int slot) {
            m_filled[slot] = false;
            m_filledCount--;
        }

        private WKTVoiceFrameKind Advance(WKTVoiceFrameKind kind) {
            m_next++;
            m_emptyPulls = 0;
            if (++m_smoothFrames >= SHRINK_AFTER_FRAMES) {
                m_smoothFrames = 0;
                if (DelayFrames > MIN_DELAY_FRAMES)
                    DelayFrames--;
            }
            return kind;
        }

        private bool TryStart() {
            if (m_filledCount < DelayFrames) return false;
            var found = false;
            ushort oldest = 0;
            for (var i = 0; i < CAPACITY; i++) {
                if (!m_filled[i]) continue;
                if (!found || Delta(m_sequences[i], oldest) < 0)
                    oldest = m_sequences[i];
                found = true;
            }
            m_next = oldest;
            m_playing = true;
            m_emptyPulls = 0;
            return true;
        }

        private void Grow() {
            m_smoothFrames = 0;
            if (DelayFrames < MAX_DELAY_FRAMES)
                DelayFrames++;
        }

        private void Restart() {
            Array.Clear(m_filled, 0, CAPACITY);
            m_filledCount = 0;
            m_playing = false;
            m_emptyPulls = 0;
        }
    }
}
