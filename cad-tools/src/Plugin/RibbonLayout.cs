using System;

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
        public static Panel[] Create(Func<string, string> translate)
        {
            Button L(string fullLabel, string command, string icon, string tip, string shortLabel = null) =>
                new Button(translate(shortLabel ?? fullLabel), translate(fullLabel), command, icon, translate(tip));
            Panel P(string title, bool large, params Button[] buttons) => new Panel(translate(title), large, buttons);
            return new[]
            {
                P("Points", false, L("Import points", "BPIMPORT ", "import", "Import a points file (txt, csv, xlsx) as points with codes and layers"), L("Show / hide", "BPISOLATE ", "layers", "Show or hide point categories"), L("Connect points", "BPCONNECT ", "connect", "Draw lines through points by code and point number"), L("Vertices to points", "BPVERTS ", "verts", "Make a numbered point at every vertex", "Verts to points"), L("Convert points", "BPCONVPTS ", "convpts", "Convert AutoCAD points to Civil 3D COGO points and back. Needs Civil 3D"), L("QA / QC", "BPQAQC ", "qa", "Check points: repeated numbers, duplicates, missing code or elevation, spikes"), L("Shift", "BPSHIFT ", "shift", "Move the selection by dE, dN, dZ, or orient a plan: by one point, or by several points with real coordinates")),
                P("Quick design", false, L("Parking", "BPPARKING ", "parking", "Draw parking stalls (parallel, 90 or 45 degrees) along a line, with editable sizes"), L("Auto parking", "BPPARKAUTO ", "parkauto", "Pick a closed area and the stalls are laid out to fit: stall type and sizes, aisle, setback, accessible stalls at the row ends, numbering and a summary table"), L("Quick profile", "BPPROFILE ", "profile", "Quick longitudinal profile along a line from points or the line's own levels (drawn as plain geometry, not a Civil 3D profile)"), L("Quick section", "BPSECTION ", "section", "Cross-sections along a line from points and/or a typical or existing road (lanes, sidewalks). Drawn as plain geometry, not Civil 3D sections"), L("Quick contour", "BPCONTOUR ", "contour", "Contour lines from points, 3D faces or a Civil 3D surface: interval, index lines, elevation labels, colour by class or level (drawn as plain polylines)"), L("Grid", "BPGRID ", "grid", "Fill a closed polyline with a grid of rectangles (spacing along X and Y, angle), with optional points at the intersections, levels from a Civil 3D surface"), L("Grid axes", "BPAXIS ", "axis", "Grid axes with bubbles (number, letter or text), automatic or by clicking each axis, in any colour and shape, with automatic or manual dimensions")),
                P("Coordinates", false, L("Coordinate system", "BPGMAPCS ", "cs", "Choose the coordinate system of the drawing: search by name, EPSG or country", "Coord system"), L("Convert coordinates", "BPCONVCS ", "convcs", "Convert selected objects or a coordinate file from one coordinate system to another", "Convert coords"), L("Traverse", "BPTRAVERSE ", "traverse", "Adjust a traverse (Bowditch) from the points' coordinates: misclosure, precision, corrected points and an optional table"), L("Units to meters", "BPUNITS ", "units", "Set the drawing units to meters (DWG units, UNITS, Civil 3D settings): labels only or convert and scale"), L("Scale factor", "BPSCALEFACTOR ", "scalef", "Scale factor from the coordinate system (grid to ground) or between drawing and field coordinates")),
                P("Edit", false, L("Offset", "BPOFFSET ", "offset", "Offset lines, arcs, circles and polylines to one or both sides, with an option for points at the vertices"), L("Join", "BPJOIN ", "join", "Join lines, polylines and arcs, closing small gaps"), L("Trim", "BPTRIM ", "trim", "Trim to a closed boundary: keep inside or outside"), L("Label", "BPLABEL ", "label", "Write length and area next to the selected polylines"), L("Auto leader", "BPLEADER ", "leader", "Select shapes: make a leader from each with its length or area"), L("Merge hatch", "BPHATCHMERGE ", "merge", "Combine several hatches into one"), L("Split hatch", "BPHATCHSPLIT ", "split", "Split a hatch into one hatch per separate area")),
                P("Measure", false, L("Area", "BPAREA ", "area", "Area of closed polylines in m2, with perimeter in m"), L("Distance", "BPDIST ", "dist", "Distance, azimuth and bearing between two points"), L("Auto dimensions", "BPDIMAUTO ", "dimauto", "Pick shapes and every side is dimensioned on the outside (horizontal, vertical or aligned), with overall width and height, circles and arcs, as native dimensions", "Auto dims"), L("Chain length", "BPCHAIN ", "chain", "Length along many picked points, with each segment"), L("Area by points", "BPAREAPTS ", "areapts", "Area and perimeter of picked corners"), L("Angle", "BPANGLE ", "angle", "Angle between two lines, from three points"), L("Pick coordinates", "BPPICK ", "pickxy", "E, N, Z of picked points, with latitude and longitude when a coordinate system is set", "Pick coords")),
                P("Quantities", false, L("Sinks", "BPSINKS ", "sinks", "Find where water collects on a surface: sinks with E, N, Z, depth, area and volume"), L("Cut and fill", "BPCUTFILL ", "cutfill", "Cut and fill volumes (m3) between the ground and another surface, a level or a plane"), L("Lengths", "BPLENGTHS ", "lengths", "List length and area of selected polylines, with table, CSV and labels")),
                P("Plot", true, L("Plot layouts", "BPPLOT ", "plot", "Plot the layouts you tick: each layout's own page setup or your settings, to PDF or a printer")),
                P("Output", false, L("Export points", "BPEXPORT ", "export", "Export points to a clean text or csv file"), L("Coordinates", "BPCOORD ", "coord", "Write E and N at points and vertices")),
                P("Settings", false, L("Settings", "BPSETTINGS ", "sliders", "Options, point defaults, updates"), L("Check updates", "BPUPDATE ", "update", "Check GitHub for a newer version and install it", "Updates"), L("About", "BPABOUT ", "about", "Version and where settings are kept"), L("Clean drawing", "BPCLEAN ", "clean", "Remove empty layers, unused blocks and styles, zero-length objects (and duplicates if ticked) to make the file smaller. Saves a backup first")),
            };
        }

        // Width is based on the longest rendered label in each stack. Allow room for the
        // 16-DIP icon, its gap, insets and a small margin for host font/theme differences.
        public static double StackWidth(double maxTextWidth) => Math.Max(46, Math.Ceiling(maxTextWidth) + 36);
    }
}
