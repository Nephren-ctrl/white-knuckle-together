using System;

namespace WhiteKnuckleTogether {
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    internal sealed class WKTCriticalPatchAttribute : Attribute {
        public WKTPatchCategory Category { get; }

        public WKTCriticalPatchAttribute(WKTPatchCategory category) => Category = category;
    }
}
