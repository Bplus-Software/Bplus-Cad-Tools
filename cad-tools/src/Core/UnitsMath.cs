using System;

namespace BPlus.LiveMap.Core
{
    /// <summary>Drawing unit codes (the AutoCAD INSUNITS values) and the factor between them (BPUNITS).</summary>
    public static class UnitsMath
    {
        public const int Meters = 6;
        /// <summary>Meters in one unit, or 0 when the code is not a length we know (0 = undefined).</summary>
        public static double ToMeters(int code)
        {
            switch (code)
            {
                case 1: return 0.0254; case 2: return 0.3048; case 3: return 1609.344; case 4: return 0.001; case 5: return 0.01; case 6: return 1; case 7: return 1000;
                case 8: return 2.54e-8; case 9: return 2.54e-5; case 10: return 0.9144;
                case 11: return 1e-10; case 12: return 1e-9; case 13: return 1e-6; case 14: return 0.1; case 15: return 10; case 16: return 100;
                case 21: return 1200.0 / 3937.0; case 22: return 1.0 / 39.37; case 23: return 3600.0 / 3937.0; case 24: return 6336000.0 / 3937.0;
                default: return 0;
            }
        }
        public static string Name(int code)
        {
            switch (code)
            {
                case 0: return "Unitless"; case 1: return "Inches"; case 2: return "Feet"; case 3: return "Miles"; case 4: return "Millimeters"; case 5: return "Centimeters"; case 6: return "Meters"; case 7: return "Kilometers";
                case 10: return "Yards"; case 14: return "Decimeters"; case 15: return "Dekameters"; case 16: return "Hectometers"; case 21: return "US survey feet"; case 22: return "US survey inches"; case 23: return "US survey yards"; case 24: return "US survey miles";
                default: return "Unit " + code;
            }
        }
        /// <summary>Factor that turns a number in 'from' into meters. 0 when unknown.</summary>
        public static double Factor(int from) { return ToMeters(from); }
        /// <summary>True when two sides of a scaled thing agree with the expected factor (relative tolerance).</summary>
        public static bool Scaled(double before, double after, double f, double tol = 1e-3)
        {
            if (before == 0 && after == 0) return true; double e = before * f; return Math.Abs(after - e) <= tol * Math.Max(Math.Abs(e), 1e-9);
        }
    }
}
