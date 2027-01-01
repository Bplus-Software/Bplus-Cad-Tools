using System;

namespace BPlus.LiveMap.Core
{
    /// <summary>The buttons that are always in the ribbon: Settings, Check updates and About. They are what gets a user out of a
    /// bad state, so they are never taken off, and a hidden entry saved for one of them by an older version is ignored.</summary>
    public static class AlwaysOn
    {
        public static readonly string[] Commands = { "BPSETTINGS", "BPUPDATE", "BPABOUT" };

        public static bool Has(string command)
        {
            if (string.IsNullOrEmpty(command)) return false;
            foreach (var c in Commands) if (string.Equals(c, command.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
