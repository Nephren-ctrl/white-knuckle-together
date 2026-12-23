using UnityEngine;

namespace WhiteKnuckleTogether {
    internal static class WKTGrabAssistMath {
        public const float EXTRA_REACH = 2f;
        public const float HAND_RADIUS = 0.35f;
        public const float GROUNDED_PULL = 0.25f;
        public const float HOST_SLACK = 2f;

        public static bool IsAimedAt(Vector3 eye, Vector3 direction, Vector3 hand, float reach, out float distance) {
            var toHand = hand - eye;
            distance = Vector3.Dot(toHand, direction);
            if (distance <= 0f || toHand.sqrMagnitude > reach * reach) return false;
            var closest = eye + direction * distance;
            return (hand - closest).sqrMagnitude <= HAND_RADIUS * HAND_RADIUS;
        }

        public static bool IsOffering(bool holdsItem, bool grabHeld, bool needsFocus, bool inFocus) => !holdsItem && grabHeld && (!needsFocus || inFocus);

        public static Vector3 GetHoldPoint(Vector3 localAnchor, Vector3 partnerHand, bool localGrounded, bool partnerGrounded) =>
            localGrounded && !partnerGrounded ? Vector3.Lerp(localAnchor, partnerHand, GROUNDED_PULL) : partnerHand;

        public static Vector3 LimitRise(Vector3 wantedHold, float currentHold, bool partnerAnchored) {
            if (!partnerAnchored && wantedHold.y > currentHold)
                wantedHold.y = currentHold;
            return wantedHold;
        }

        public static bool IsAnchored(bool grounded, bool leftHanging, bool leftLinked, bool rightHanging, bool rightLinked) =>
            grounded || (leftHanging && !leftLinked) || (rightHanging && !rightLinked);
    }
}
