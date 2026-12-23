namespace WhiteKnuckleTogether {
    public class WKTSnapshotBufferBase<TPose> where TPose : struct, IWKTInterpolatable<TPose> {
        public const int CAPACITY = 32;
        public const double INTERPOLATION_DELAY = 2.0 * WKTNetworkConsts.SEND_DELTA;
        public const double MAX_EXTRAPOLATION = 2.0 * WKTNetworkConsts.SEND_DELTA;
        public const float TELEPORT_DISTANCE = 10f;
        private const double c_offset_rise = 0.05;
        private const double c_resync_threshold = 1.0;
        private readonly Snapshot[] m_snapshots = new Snapshot[CAPACITY];
        private int m_start;
        private long m_latestTick;
        private double m_clockOffset;
        private TPose m_seed;
        private bool m_hasSeed;

        public int Count { get; private set; }
        public ushort LatestSequence { get; private set; }

        public bool Add(ushort sequence, in TPose pose, double receiveTime) {
            long tick;
            if (Count == 0) {
                tick = sequence;
            } else {
                var difference = unchecked((short)(sequence - LatestSequence));
                if (difference <= 0) return false;
                tick = m_latestTick + difference;
            }
            var senderTime = tick * (double)WKTNetworkConsts.SEND_DELTA;
            var offset = receiveTime - senderTime;
            if (Count == 0 || offset < m_clockOffset || offset - m_clockOffset > c_resync_threshold)
                m_clockOffset = offset;
            else
                m_clockOffset += (offset - m_clockOffset) * c_offset_rise;
            if (m_hasSeed) {
                m_hasSeed = false;
                m_snapshots[m_start] = new Snapshot(senderTime - INTERPOLATION_DELAY, m_seed);
                Count = 1;
            }
            if (Count == CAPACITY) {
                m_start = (m_start + 1) % CAPACITY;
                Count--;
            }
            m_snapshots[(m_start + Count) % CAPACITY] = new Snapshot(senderTime, pose);
            Count++;
            m_latestTick = tick;
            LatestSequence = sequence;
            return true;
        }

        public bool TrySample(double now, out TPose pose) {
            pose = default;
            if (Count == 0) {
                if (!m_hasSeed) return false;
                pose = m_seed;
                return true;
            }
            var renderTime = now - m_clockOffset - INTERPOLATION_DELAY;
            ref readonly var oldest = ref Get(0);
            if (Count == 1 || renderTime <= oldest.time) {
                pose = oldest.pose;
                return true;
            }
            ref readonly var newest = ref Get(Count - 1);
            if (renderTime >= newest.time) {
                pose = Extrapolate(renderTime - newest.time);
                return true;
            }
            for (var i = Count - 2; i >= 0; i--) {
                ref readonly var from = ref Get(i);
                if (from.time > renderTime) continue;
                ref readonly var to = ref Get(i + 1);
                pose = Blend(from, to, (float)((renderTime - from.time) / (to.time - from.time)));
                return true;
            }
            pose = oldest.pose;
            return true;
        }

        public void Clear() {
            m_start = 0;
            Count = 0;
            m_latestTick = 0;
            m_clockOffset = 0;
            LatestSequence = 0;
            m_hasSeed = false;
        }

        public void Restart(in TPose from) {
            Clear();
            m_seed = from;
            m_hasSeed = true;
        }

        private static TPose Blend(in Snapshot from, in Snapshot to, float t) {
            if ((to.pose.Position - from.pose.Position).sqrMagnitude > TELEPORT_DISTANCE * TELEPORT_DISTANCE)
                return from.pose;
            return from.pose.LerpTo(to.pose, t);
        }

        private TPose Extrapolate(double elapsed) {
            ref readonly var newest = ref Get(Count - 1);
            if (Count < 2 || elapsed <= 0) return newest.pose;
            ref readonly var previous = ref Get(Count - 2);
            var interval = newest.time - previous.time;
            var motion = newest.pose.Position - previous.pose.Position;
            if (interval > MAX_EXTRAPOLATION || motion.sqrMagnitude > TELEPORT_DISTANCE * TELEPORT_DISTANCE) return newest.pose;
            var scale = (float)((elapsed < MAX_EXTRAPOLATION ? elapsed : MAX_EXTRAPOLATION) / interval);
            return newest.pose.WithPosition(newest.pose.Position + motion * scale);
        }

        private ref readonly Snapshot Get(int index) => ref m_snapshots[(m_start + index) % CAPACITY];

        private readonly struct Snapshot {
            public readonly double time;
            public readonly TPose pose;

            public Snapshot(double time, in TPose pose) {
                this.time = time;
                this.pose = pose;
            }
        }
    }
}
