using UnityEngine;

namespace WhiteKnuckleTogether {
    public interface IWKTInterpolatable<TPose> where TPose : struct {
        Vector3 Position { get; }

        TPose LerpTo(in TPose to, float t);

        TPose WithPosition(Vector3 position);
    }
}
