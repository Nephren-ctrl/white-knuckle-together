using UnityEngine;

namespace WhiteKnuckleTogether {
    internal struct WKTRemainsHazard {
        public const float KILL_DELAY = 2f;

        public float Count;
        public float KillTime;
        public float Blend;

        public bool Step(float distance, float radius, float buildRate, float noise, float deltaTime) {
            var due = false;
            if (distance < radius) {
                Count = Mathf.Clamp01(Count + deltaTime * buildRate * (1f - distance / radius));
                if (Count >= 1f) {
                    KillTime += deltaTime;
                    due = KillTime > KILL_DELAY;
                }
                else if (KillTime > 0f)
                    KillTime -= deltaTime * 2f;
            }
            else
                Count = Mathf.Clamp01(Count - deltaTime * buildRate);
            Blend = Mathf.Lerp(Blend, noise * 0.5f * Count + 0.5f * Count, deltaTime * 10f);
            return due;
        }

        public readonly float LoopVolume => Count * 0.2f;
    }
}
