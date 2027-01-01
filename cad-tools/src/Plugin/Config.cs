using System;
using BPlus.LiveMap.Core;

namespace BPlus.LiveMap
{
    static class Config
    {
        static KvFile F = new KvFile(Paths.Settings);
        static Config() { if (!string.IsNullOrEmpty(F.LoadNote)) Log.Write("Settings: " + F.LoadNote); }
        public static MapKind Kind
        {
            get { switch (F.Get("kind", "satellite")) { case "roadmap": return MapKind.Roadmap; case "hybrid": return MapKind.Hybrid; default: return MapKind.Satellite; } }
            set { F.Set("kind", value == MapKind.Roadmap ? "roadmap" : value == MapKind.Hybrid ? "hybrid" : "satellite"); F.Save(); }
        }
        public static int OpacityPercent { get { int v = F.GetInt("opacity", 100); return v < 10 ? 10 : v > 100 ? 100 : v; } set { F.Set("opacity", value); F.Save(); } }
        public static int WarnAt { get { return F.GetInt("warnAt", 50000); } set { F.Set("warnAt", value); F.Save(); } }

        /// <summary>Map data allowed per calendar month, in megabytes. Reached, the map stops fetching and says so.</summary>
        /// <summary>What happens to the rest of the map when it is cut: ask, keep, or delete.</summary>
        public static string CropRest { get { var v = F.Get("cropRest", "ask"); return v == "keep" || v == "delete" ? v : "ask"; } set { F.Set("cropRest", value); F.Save(); } }

        /// <summary>Map quality for every draw: 0 low, 1 normal (what the tool did before), 2 high, 3 very high. It is applied on
        /// the first draw, so choosing High gives a high-quality map straight away instead of needing Raise quality afterwards.
        /// A higher setting asks for a finer zoom and allows more tiles, which is more map data.</summary>
        static int _quality = 1;   // always Normal when a session starts: it is a choice for the moment, not a saved setting
        public static int Quality
        {
            get { return _quality; }
            set { _quality = value < 0 ? 0 : value > 3 ? 3 : value; }
        }
        public static string QualityName(int q) { return q <= 0 ? "Low" : q == 1 ? "Normal" : q == 2 ? "High" : "Very high"; }
        public static string QualityName() { return QualityName(Quality); }

        /// <summary>Tools he has chosen not to show in AutoCAD, as command names. Empty means everything is shown, which is how
        /// the ribbon has always been. The choice is reversible at any time from the B+ CAD Tools window.</summary>
        public static string HiddenTools { get { return F.Get("hiddenTools", ""); } set { F.Set("hiddenTools", value ?? ""); F.Save(); } }

        public static int CapMb { get { int v = F.GetInt("capMb", 100); return v < 1 ? 1 : v > 5000 ? 5000 : v; } set { F.Set("capMb", value); F.Save(); } }
        /// <summary>Image rows are handed to AutoCAD bottom row first unless this is turned off (BPGMAPFLIP).</summary>
        public static bool FlipRows { get { return F.GetInt("flipRows", 1) == 1; } set { F.Set("flipRows", value ? 1 : 0); F.Save(); } }
        /// <summary>One-time clean-up he asked for: the old map settings (the Google key, the shared-server mode) are dropped,
        /// and the live map is left on Esri only.</summary>
        public static void MigrateMapOnce()
        {
            try
            {
                if (F.GetInt("map-reset-esri", 0) == 1) return;
                F.Set("map-reset-esri", 1);
                F.Set("provider", "esri");
                F.Set("mode", "own");
                F.Save();
                try { KeyStore.Set(""); } catch { }
                Log.Write("Old map settings cleared once: source is Esri only, the saved Google key was removed.");
            }
            catch (Exception e) { Log.Write("Map settings clean-up failed: " + e.Message); }
        }

        public static bool TermsAccepted { get { return F.GetInt("terms", 0) == 1; } set { F.Set("terms", value ? 1 : 0); F.Save(); } }
        // "shared" = BPlus map server (default). "own" = the user's own Google key.
        public static bool SharedAvailable { get { return !Defaults.ServerUrl.Contains("@@"); } }
        public static bool UseOwnKey { get { if (!SharedAvailable) return true; return F.Get("mode", "shared") == "own"; } set { F.Set("mode", value ? "own" : "shared"); F.Save(); } }
        /// <summary>"google" (Google Map Tiles API, billed key) or "esri" (ArcGIS static basemap tiles, free key).</summary>
        public static string MapProvider { get { return F.Get("mapProvider", "google") == "esri" ? "esri" : "google"; } set { F.Set("mapProvider", value == "esri" ? "esri" : "google"); F.Save(); } }
        public static bool UseEsri { get { return MapProvider == "esri"; } }
        /// <summary>"auto" (follows Civil 3D), "ar" or "en".</summary>
        public static string Language { get { string v = F.Get("language", "auto"); return v == "ar" || v == "en" ? v : "auto"; } set { F.Set("language", value); F.Save(); Ar.Reset(); } }
        /// <summary>Automatic text height: about 2.5 mm on paper at the annotation scale (see TextH).</summary>
        public static bool AutoText { get { return F.GetInt("autoText", 1) == 1; } set { F.Set("autoText", value ? 1 : 0); F.Save(); } }
        public static double PaperTextMm { get { double v; return double.TryParse(F.Get("paperTextMm", "2.5"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && v > 0.3 && v <= 20 ? v : 2.5; } }
        /// <summary>Text height for labels the tools create. Automatic: paper height x annotation scale (CANNOSCALE). With an unscaled drawing (1:1), about 0.8% of the current view height, rounded to 1, 2, 2.5 or 5.</summary>
        public static double TextH()
        {
            if (!AutoText) return TextHeight;
            try
            {
                var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument; if (doc == null) return TextHeight;
                double unit = DrawingCs.LengthToMetre(doc.Database); if (!(unit > 0)) unit = 1;
                double ratio = PlotNaming.ParseScale(Convert.ToString(Autodesk.AutoCAD.ApplicationServices.Application.GetSystemVariable("CANNOSCALE")));
                double h;
                if (ratio > 1.0001) h = PaperTextMm * PlotNaming.DrawingUnitsPerPaperMm(ratio, unit);
                else { double vh = doc.Editor.GetCurrentView().Height; h = vh > 0 ? Nice(vh * 0.008) : TextHeight; }
                return h > 0 && !double.IsNaN(h) && !double.IsInfinity(h) ? Math.Min(h, 5000) : TextHeight;
            }
            catch { return TextHeight; }
        }
        static double Nice(double v) { double p = Math.Pow(10, Math.Floor(Math.Log10(v))); double m = v / p; double n = m < 1.5 ? 1 : m < 2.25 ? 2 : m < 3.5 ? 2.5 : m < 7 ? 5 : 10; return n * p; }
        public static string InstallToken { get { return F.Get("installToken", ""); } set { F.Set("installToken", value ?? ""); F.Save(); } }
        public static string ServerUrl { get { string o = F.Get("serverUrl", ""); return o.Length > 0 ? o : Defaults.ServerUrl; } }
        public static bool AutoUpdate { get { return F.GetInt("autoUpdate", 1) == 1; } set { F.Set("autoUpdate", value ? 1 : 0); F.Save(); } }
        public static string LastUpdateCheck { get { return F.Get("lastUpdateCheck", ""); } set { F.Set("lastUpdateCheck", value ?? ""); F.Save(); } }
        public static string PointOrder { get { string o = F.Get("pointOrder", "PENZD"); return PointText.ValidOrder(o) ? o.ToUpperInvariant() : "PENZD"; } set { F.Set("pointOrder", value); F.Save(); } }
        public static int Decimals { get { int v = F.GetInt("decimals", 3); return v < 0 ? 0 : v > 8 ? 8 : v; } set { F.Set("decimals", value); F.Save(); } }
        public static double TextHeight { get { double v; return double.TryParse(F.Get("textHeight", "1"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && v > 0 && v <= 50 ? v : 1; } set { F.Set("textHeight", value.ToString(System.Globalization.CultureInfo.InvariantCulture)); F.Save(); } }
        public static string ParkingPresets { get { return F.Get("parkingPresets", ""); } set { F.Set("parkingPresets", value ?? ""); F.Save(); } }
        public static string Assemblies { get { return F.Get("assemblies", ""); } set { F.Set("assemblies", value ?? ""); F.Save(); } }
        public static string RoadPresets { get { return F.Get("roadPresets", ""); } set { F.Set("roadPresets", value ?? ""); F.Save(); } }
        public static bool Enabled { get { return F.GetInt("enabled", 0) == 1; } set { F.Set("enabled", value ? 1 : 0); F.Save(); } }
    }
}
