namespace WhiteKnuckleTogether {
    internal static class WKTWorldPerkMath {
        public const string MASS_SPEED_BUFF = "massSpeedMult";
        public const string MASS_RESIST_BUFF = "massResist";
        public const string MASS_SLOW_BUFF = "massSlow";
        public const string MASS_LIMIT_BUFF = "limitMassDistance";
        public const float LIMIT_MARGIN = 2f;
        public const float HUNT_LEASH = 40f;

        public static float GetMassFactor(float localSpeed, float localResist, float localSlow, float otherSpeed, float otherResist, float otherSlow) =>
            (1f + localSpeed + otherSpeed) / (1f + localSpeed) * ((1f + localResist) / (1f + localResist + otherResist)) *
            ((1f + localSlow) / (1f + localSlow + otherSlow));

        public static bool IsBeyondLeash(float playerHeight, float gooHeight, float leash) => playerHeight - gooHeight > leash;
    }
}
