using System;
using System.Collections.Generic;

namespace BPlus.LiveMap
{
    // Single definition for the code-built tab and the manually generated partial CUIX.
    static class RibbonLayout
    {
        public const int Rows = 3;
        public sealed class Button
        {
            public readonly string Label, FullLabel, Command, Icon, Tip;
            public Button(string label, string fullLabel, string command, string icon, string tip)
            {
                Label = label; FullLabel = fullLabel; Command = command; Icon = icon;
                Tip = label == fullLabel ? tip : fullLabel + "\n" + tip;
            }
        }
        public sealed class Panel
        {
            public readonly string Title;
            public readonly bool Large;
            public readonly Button[] Buttons;
            public Panel(string title, bool large, Button[] buttons) { Title = title; Large = large; Buttons = buttons; }
        }
        /// <summary>Everything the ribbon can show, as command, panel, label and what it does. The B+ CAD Tools window lists the
        /// same things and writes the hidden ones into the settings, so the two can never disagree.</summary>
        public static System.Collections.Generic.List<string[]> Catalog(Func<string, string> translate)
        {
            var list = new System.Collections.Generic.List<string[]>();
            foreach (var panel in Create(translate, null))
                foreach (var b in panel.Buttons)
                    list.Add(new[] { panel.Title, b.Command.Trim(), b.Label, b.Tip });
            return list;
        }

        /// <summary>The buttons that are always in the ribbon: Settings, Check updates and About. They are what a user needs to
        /// get out of a bad state, so they are never taken off, and a hidden entry saved for one of them is ignored.</summary>
        public static readonly string[] AlwaysShown = BPlus.LiveMap.Core.AlwaysOn.Commands;

        public static bool IsAlwaysShown(string command) { return BPlus.LiveMap.Core.AlwaysOn.Has(command); }

        /// <summary>hidden: command names not to show, or null for everything.</summary>
        public static Panel[] Create(Func<string, string> translate) { return Create(translate, null); }

        public static Panel[] Create(Func<string, string> translate, Func<string, bool> hidden)
        {
            Button L(string fullLabel, string command, string icon, string tip, string shortLabel = null) =>
                new Button(translate(shortLabel ?? fullLabel), translate(fullLabel), command, icon, translate(tip));
            Panel P(string title, bool large, params Button[] buttons)
            {
                if (hidden != null)
                {
                    var keep = new System.Collections.Generic.List<Button>();
                    foreach (var b in buttons) if (IsAlwaysShown(b.Command) || !hidden(b.Command.Trim())) keep.Add(b);
                    buttons = keep.ToArray();
                }
                return new Panel(translate(title), large, buttons);
            }
            return new[]
            {
                P("Points", false, L("Import points", "BPIMPORT ", "import", "Import a points file (txt, csv, xlsx) as points with codes and layers"), L("Show / hide", "BPISOLATE ", "layers", "Show or hide point categories"), L("Connect points", "BPCONNECT ", "connect", "Draw lines through points by code and point number"), L("Vertices to points", "BPVERTS ", "verts", "Make a numbered point at every vertex", "Verts to points"), L("Convert points", "BPCONVPTS ", "convpts", "Convert AutoCAD points to Civil 3D COGO points and back. Needs Civil 3D"), L("QA / QC", "BPQAQC ", "qa", "Check points: repeated numbers, duplicates, missing code or elevation, spikes"), L("Shift", "BPSHIFT ", "shift", "Move the selection by dE, dN, dZ, or orient a plan: by one point, or by several points with real coordinates")),
                P("Quick design", false, L("Parking", "BPPARKING ", "parking", "Draw parking stalls (parallel, 90 or 45 degrees) along a line, with editable sizes"), L("Auto parking", "BPPARKAUTO ", "parkauto", "Pick a closed area and the stalls are laid out to fit: stall type and sizes, aisle, setback, accessible stalls at the row ends, numbering and a summary table"), L("Quick profile", "BPPROFILE ", "profile", "Quick longitudinal profile along a line from points or the line's own levels (drawn as plain geometry, not a Civil 3D profile)"), L("Quick section", "BPSECTION ", "section", "Cross-sections along a line from points and/or a typical or existing road (lanes, sidewalks). Drawn as plain geometry, not Civil 3D sections"), L("Quick contour", "BPCONTOUR ", "contour", "Contour lines from points, 3D faces or a Civil 3D surface: interval, index lines, elevation labels, colour by class or level (drawn as plain polylines)"), L("Grid", "BPGRID ", "grid", "Fill a closed polyline with a grid of rectangles (spacing along X and Y, angle), with optional points at the intersections, levels from a Civil 3D surface"), L("Grid axes", "BPAXIS ", "axis", "Grid axes with bubbles (number, letter or text), automatic or by clicking each axis, in any colour and shape, with automatic or manual dimensions")),
                P("Coordinates", false, L("Coordinate system", "BPGMAPCS ", "cs", "Choose the coordinate system of the drawing: search by name, EPSG or country", "Coord system"), L("Convert coordinates", "BPCONVCS ", "convcs", "Convert selected objects or a coordinate file from one coordinate system to another", "Convert coords"), L("Traverse", "BPTRAVERSE ", "traverse", "Adjust a traverse (Bowditch) from the points' coordinates: misclosure, precision, corrected points and an optional table"), L("Units to meters", "BPUNITS ", "units", "Set units without scaling, change Civil 3D display units, or make a separate scaled DWG"), L("Scale factor", "BPSCALEFACTOR ", "scalef", "Scale factor from the coordinate system (grid to ground) or between drawing and field coordinates")),
                P("Maps", false, L("Live map", "BPGMAP ", "map", "Turn the live map on or off: it is drawn behind the whole view, in the drawing's coordinate system"), L("Raise quality", "BPMAPRAISE ", "raise", "Makes the saved map you have selected sharper: the same ground, at a finer zoom, never coarser than it already is. Select the map picture first"), L("Map quality", "BPMAPQUALITY ", "map", "The level every new draw starts at: Low, Normal, High or Very high. With a saved map selected, choosing a level raises that map by that much. Higher settings use more of the monthly map data"), L("Map source", "BPGMAPSET ", "mapsrc", "The map source and its key, the map type and the terms. This is where the map is switched on from"), L("Map type", "BPGMAPTYPE ", "maptype", "Satellite, streets or satellite with street names"), L("Opacity", "BPGMAPOPACITY ", "opacity", "How strong the map is under the drawing: 10 to 100 per cent"), L("Create", "BPGMAPREFRESH ", "refresh", "Draw a map for the view you are looking at. If a map is already in the drawing it asks whether to keep it: a kept map is numbered and saved beside the drawing, and the new one is drawn on top of the drawing order as usual, never over your work"), L("Capture area", "BPMAPAREA ", "capture", "Pick an area and that is what is captured and kept: two corners, a closed polyline, or Enter for the view you are looking at. It shows the map data cost before anything is downloaded, and it can also cut the map already in the drawing down to that area without downloading"), L("Map data", "BPMAPUSAGE ", "map", "Map data used this month, of the monthly limit. Only a draw downloads; panning and zooming cost nothing")),
                P("Edit", false, L("Offset", "BPOFFSET ", "offset", "Offset lines, arcs, circles and polylines to one or both sides, with an option for points at the vertices"), L("Join", "BPJOIN ", "join", "Join lines, polylines and arcs, closing small gaps"), L("Trim", "BPTRIM ", "trim", "Trim to a closed boundary: keep inside or outside"), L("Label", "BPLABEL ", "label", "Write length and area next to the selected polylines"), L("Auto leader", "BPLEADER ", "leader", "Select shapes: make a leader from each with its length or area"), L("Merge hatch", "BPHATCHMERGE ", "merge", "Combine several hatches into one"), L("Split hatch", "BPHATCHSPLIT ", "split", "Split a hatch into one hatch per separate area")),
                P("Measure", false, L("Area", "BPAREA ", "area", "Area of closed polylines in m2, with perimeter in m"), L("Distance", "BPDIST ", "dist", "Distance, azimuth and bearing between two points"), L("Auto dimensions", "BPDIMAUTO ", "dimauto", "Pick shapes and every side is dimensioned on the outside (horizontal, vertical or aligned), with overall width and height, circles and arcs, as native dimensions", "Auto dims"), L("Chain length", "BPCHAIN ", "chain", "Length along many picked points, with each segment"), L("Area by points", "BPAREAPTS ", "areapts", "Area and perimeter of picked corners"), L("Angle", "BPANGLE ", "angle", "Angle between two lines, from three points"), L("Pick coordinates", "BPPICK ", "pickxy", "E, N, Z of picked points, with latitude and longitude when a coordinate system is set", "Pick coords")),
                P("Quantities", false, L("Sinks", "BPSINKS ", "sinks", "Find where water collects on a surface: sinks with E, N, Z, depth, area and volume"), L("Cut and fill", "BPCUTFILL ", "cutfill", "Cut and fill volumes (m3) between the ground and another surface, a level or a plane"), L("Lengths", "BPLENGTHS ", "lengths", "List length and area of selected polylines, with table, CSV and labels")),
                P("Plot", true, L("Plot layouts", "BPPLOT ", "plot", "Plot the layouts you tick: each layout's own page setup or your settings, to PDF or a printer")),
                P("Output", false, L("Export points", "BPEXPORT ", "export", "Export points to a clean text or csv file"), L("Coordinates", "BPCOORD ", "coord", "Write E and N at points and vertices")),
                P("Settings", false, L("Settings", "BPSETTINGS ", "sliders", "Options, point defaults, updates"), L("Check updates", "BPUPDATE ", "update", "Check GitHub for a newer version and install it", "Updates"), L("About", "BPABOUT ", "about", "Version and where settings are kept"), L("Clean drawing", "BPCLEAN ", "clean", "Remove empty layers, unused blocks and styles, zero-length objects (and duplicates if ticked) to make the file smaller. Saves a backup first")),
            };
        }

        /// <summary>A panel whose tools are all hidden is not a panel any more: it must not take width or a tab, so what is left
        /// can fit in fewer tabs. If everything is hidden the ribbon still needs one empty tab rather than none.</summary>
        public static Panel[] WithoutEmpty(Panel[] panels)
        {
            var keep = new System.Collections.Generic.List<Panel>();
            if (panels != null) foreach (var p in panels) if (p != null && p.Buttons != null && p.Buttons.Length > 0) keep.Add(p);
            if (keep.Count == 0) keep.Add(new Panel("", false, new Button[0]));
            return keep.ToArray();
        }

        /// <summary>How many panels go on each tab so that no tab is wider than the ribbon, using as few tabs as possible
        /// and splitting the panels evenly between them. A panel wider than the whole ribbon still gets a tab of its own:
        /// nothing is dropped and no label is hidden.</summary>
        public static int[] PackTabs(IList<double> panelWidths, double available) { return PackTabs(panelWidths, available, 0); }

        /// <summary>The same packing, but never more than maxTabs tabs: past that the panels are split as evenly as their number
        /// allows, and the host is left to fold a panel that no longer fits instead of hiding the tab behind the screen edge.</summary>
        public static int[] PackTabs(IList<double> panelWidths, double available, int maxTabs)
        {
            var counts = PackTabsFitting(panelWidths, available);
            if (maxTabs <= 0 || counts.Length <= maxTabs) return counts;
            int n = panelWidths == null ? 0 : panelWidths.Count;
            var even = new int[Math.Min(maxTabs, n)];
            int each = n / even.Length, extra = n % even.Length;
            for (int i = 0; i < even.Length; i++) even[i] = each + (i < extra ? 1 : 0);
            return even;
        }

        static int[] PackTabsFitting(IList<double> panelWidths, double available)
        {
            if (panelWidths == null || panelWidths.Count == 0) return new int[0];
            int n = panelWidths.Count;
            var w = new double[n];
            for (int i = 0; i < n; i++) { double v = panelWidths[i]; w[i] = (double.IsNaN(v) || v < 0) ? 0 : v; }
            if (double.IsNaN(available) || available <= 0) return new[] { n };

            int fewest = 1; double used = 0;
            for (int i = 0; i < n; i++)
            {
                if (used > 0 && used + w[i] > available) { fewest++; used = 0; }
                used += w[i];
            }

            var prefix = new double[n + 1];
            for (int i = 0; i < n; i++) prefix[i + 1] = prefix[i] + w[i];
            var best = new double[fewest + 1, n + 1];
            var from = new int[fewest + 1, n + 1];
            for (int j = 0; j <= fewest; j++) for (int i = 0; i <= n; i++) best[j, i] = double.MaxValue;
            best[0, 0] = 0;
            for (int j = 1; j <= fewest; j++)
                for (int i = 1; i <= n; i++)
                    for (int k = 0; k < i; k++)
                    {
                        if (best[j - 1, k] == double.MaxValue) continue;
                        double part = prefix[i] - prefix[k];
                        double worst = Math.Max(best[j - 1, k], part);
                        if (worst < best[j, i]) { best[j, i] = worst; from[j, i] = k; }
                    }
            var counts = new int[fewest];
            int end = n;
            for (int j = fewest; j >= 1; j--) { int k = from[j, end]; counts[j - 1] = end - k; end = k; }
            return counts;
        }

        // Width is based on the longest rendered label in each stack. Allow room for the
        // 16-DIP icon, its gap, insets and a small margin for host font/theme differences.
        public static double StackWidth(double maxTextWidth) => Math.Max(46, Math.Ceiling(maxTextWidth) + 36);
    }
}
