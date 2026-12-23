using System;
using System.Reflection;

namespace WhiteKnuckleTogether {
    internal static class WKTGameTypes {
        private static Type[]? s_types;

        public static Type[] All => s_types ??= Load(typeof(GameEntity).Assembly);

        public static Type[] Load(Assembly assembly) {
            try {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e) {
                return Array.FindAll(e.Types, t => t != null);
            }
        }
    }
}
