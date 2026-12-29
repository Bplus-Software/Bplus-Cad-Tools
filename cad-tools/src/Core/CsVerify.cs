using System;

namespace BPlus.LiveMap.Core
{
    /// <summary>Decides whether what AutoCAD stored back is the coordinate system that was asked for.
    /// AutoCAD rewrites a definition into its own normalised XML, so the text rarely matches byte for byte;
    /// what matters is the EPSG code the stored definition resolves to.</summary>
    public static class CsVerify
    {
        public static bool Same(string stored, string expectedId, string expectedXml, int expectedEpsg, Func<string, int> epsgOf)
        {
            if (string.IsNullOrWhiteSpace(stored)) return false;
            if (string.Equals(stored.Trim(), (expectedId ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrWhiteSpace(expectedXml) && Squash(stored) == Squash(expectedXml)) return true;
            if (expectedEpsg <= 0 || epsgOf == null) return false;
            try { return epsgOf(stored) == expectedEpsg; } catch { return false; }
        }

        public static string Squash(string x)
        {
            if (string.IsNullOrEmpty(x)) return "";
            var sb = new System.Text.StringBuilder(x.Length);
            foreach (char c in x) if (!char.IsWhiteSpace(c)) sb.Append(c);
            return sb.ToString();
        }
    }
}
