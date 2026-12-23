namespace WhiteKnuckleTogether {
    internal struct WKTBuckTimer {
        public float Time { get; private set; }
        public int Hits { get; private set; }

        public WKTBuckTimer(float time, int hits) {
            Time = time;
            Hits = hits;
        }

        public static WKTBuckTimer Rested(float wait) => new(wait, 0);

        public bool Tick(float deltaTime, in WKTBuckSettings settings, out bool throwOff) {
            throwOff = false;
            Time -= deltaTime;
            if (Time > 0f) return false;
            Time = settings.Rate;
            Hits++;
            throwOff = Hits > settings.MaxHits;
            return true;
        }

        public void Recharge(float seconds, in WKTBuckSettings settings) {
            Hits = 0;
            if (Time >= settings.Wait || seconds <= 0f) return;
            var recharged = Time + seconds * settings.RechargeSpeed;
            Time = recharged < settings.Wait ? recharged : settings.Wait;
        }
    }

    internal readonly struct WKTBuckSettings {
        public readonly float Wait;
        public readonly float Rate;
        public readonly int MaxHits;
        public readonly float RechargeSpeed;

        public WKTBuckSettings(float wait, float rate, int maxHits, float rechargeSpeed) {
            Wait = wait;
            Rate = rate;
            MaxHits = maxHits;
            RechargeSpeed = rechargeSpeed;
        }
    }
}
