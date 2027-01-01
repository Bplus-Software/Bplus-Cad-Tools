using System;
using System.Collections.Generic;

namespace BPlus.LiveMap.Core
{
    /// <summary>One AutoCAD-based program found on the machine: its name as Windows reports it, the acad.exe to start, and its
    /// version.</summary>
    public sealed class CadProduct
    {
        public string Name, Exe, Version;
        public CadProduct() { }
        public CadProduct(string name, string exe, string version) { Name = name; Exe = exe; Version = version; }
    }

    /// <summary>Which program the desktop icon should open. His drawings are Civil 3D drawings, so Civil 3D wins whenever it is
    /// installed; plain AutoCAD is next; "Civil 3D as AutoCAD" last, because that mode is AutoCAD without the Civil 3D features
    /// his drawings need.</summary>
    public static class ShortcutChoice
    {
        public static bool IsCivil3D(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("Civil 3D", StringComparison.OrdinalIgnoreCase) >= 0
                && name.IndexOf("as AutoCAD", StringComparison.OrdinalIgnoreCase) < 0;
        }

        public static bool IsCivil3DAsAutoCad(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("Civil 3D", StringComparison.OrdinalIgnoreCase) >= 0
                && name.IndexOf("as AutoCAD", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>3 for Civil 3D, 2 for AutoCAD, 1 for Civil 3D as AutoCAD, 0 for anything else.</summary>
        public static int Rank(string name)
        {
            if (IsCivil3D(name)) return 3;
            if (IsCivil3DAsAutoCad(name)) return 1;
            if (!string.IsNullOrEmpty(name) && name.IndexOf("AutoCAD", StringComparison.OrdinalIgnoreCase) >= 0) return 2;
            return 0;
        }

        static Version Parse(string v)
        {
            Version parsed;
            if (!string.IsNullOrEmpty(v) && Version.TryParse(v, out parsed)) return parsed;
            return new Version(0, 0);
        }

        /// <summary>The program to open: the highest rank first, then the newest version. Null when the list holds nothing usable.</summary>
        public static CadProduct Best(IEnumerable<CadProduct> products)
        {
            CadProduct best = null;
            if (products == null) return null;
            foreach (var p in products)
            {
                if (p == null || string.IsNullOrEmpty(p.Exe)) continue;
                if (best == null) { best = p; continue; }
                int r = Rank(p.Name), rb = Rank(best.Name);
                if (r > rb) { best = p; continue; }
                if (r < rb) continue;
                if (Parse(p.Version) > Parse(best.Version)) best = p;
            }
            return best;
        }
    }
}
