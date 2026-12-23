using System.Collections.Generic;

namespace WhiteKnuckleTogether {
    internal static class WKTComputerLevers {
        private static readonly List<OS_Computer_Interface> s_computers = new();

        public static void Collect(M_Level level, HashSet<int> levers) {
            level.GetComponentsInChildren(true, s_computers);
            foreach (var computer in s_computers) {
                if (computer != null && computer.lever != null)
                    levers.Add(computer.lever.GetInstanceID());
            }
            s_computers.Clear();
        }
    }
}
