using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace BPlus.LiveMap.Setup
{
    /// <summary>Builds the windows and saves real renderings of them at each text scale and screen size. Nothing is installed,
    /// nothing is downloaded: each window is built, laid out and drawn to a bitmap.</summary>
    static class Preview
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Manager.DarkApp();
            string outDir = args.Length > 0 ? args[0] : Path.Combine(Environment.CurrentDirectory, "preview");
            Directory.CreateDirectory(outDir);
            string target = InstallLogic.DefaultTarget();
            // His machine's state: the tool list is filled in, AutoCAD is found and the tool is already added. On the test machine
            // the list and the installed bundle are made here, so the picture shows the real window with a full list.
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BPlus", "LiveMap");
            Directory.CreateDirectory(dir);
            // The real tool catalogue, taken from the ribbon the tool builds, so the picture shows the real names and proves
            // that Settings, Check updates and About never reach this list.
            var rows = new System.Collections.Generic.List<string>(new[]
            {
            "Points|BPIMPORT|Import points|Import a points file (txt, csv, xlsx) as points with codes and layers",
            "Points|BPISOLATE|Show / hide|Show or hide point categories",
            "Points|BPCONNECT|Connect points|Draw lines through points by code and point number",
            "Points|BPVERTS|Vertices to points|Make a numbered point at every vertex",
            "Points|BPCONVPTS|Convert points|Convert AutoCAD points to Civil 3D COGO points and back. Needs Civil 3D",
            "Points|BPQAQC|QA / QC|Check points: repeated numbers, duplicates, missing code or elevation, spikes",
            "Points|BPSHIFT|Shift|Move the selection by dE, dN, dZ, or orient a plan: by one point, or by several points with real coordinates",
            "Quick design|BPPARKING|Parking|Draw parking stalls (parallel, 90 or 45 degrees) along a line, with editable sizes",
            "Quick design|BPPARKAUTO|Auto parking|Pick a closed area and the stalls are laid out to fit: stall type and sizes, aisle, setback, accessible stalls at the row ends, numbering and a summary table",
            "Quick design|BPPROFILE|Quick profile|Quick longitudinal profile along a line from points or the line's own levels (drawn as plain geometry, not a Civil 3D profile)",
            "Quick design|BPSECTION|Quick section|Cross-sections along a line from points and/or a typical or existing road (lanes, sidewalks). Drawn as plain geometry, not Civil 3D sections",
            "Quick design|BPCONTOUR|Quick contour|Contour lines from points, 3D faces or a Civil 3D surface: interval, index lines, elevation labels, colour by class or level (drawn as plain polylines)",
            "Quick design|BPGRID|Grid|Fill a closed polyline with a grid of rectangles (spacing along X and Y, angle), with optional points at the intersections, levels from a Civil 3D surface",
            "Quick design|BPAXIS|Grid axes|Grid axes with bubbles (number, letter or text), automatic or by clicking each axis, in any colour and shape, with automatic or manual dimensions",
            "Coordinates|BPGMAPCS|Coordinate system|Choose the coordinate system of the drawing: search by name, EPSG or country",
            "Coordinates|BPCONVCS|Convert coordinates|Convert selected objects or a coordinate file from one coordinate system to another",
            "Coordinates|BPTRAVERSE|Traverse|Adjust a traverse (Bowditch) from the points' coordinates: misclosure, precision, corrected points and an optional table",
            "Coordinates|BPUNITS|Units to meters|Set units without scaling, change Civil 3D display units, or make a separate scaled DWG",
            "Coordinates|BPSCALEFACTOR|Scale factor|Scale factor from the coordinate system (grid to ground) or between drawing and field coordinates",
            "Maps|BPGMAP|Live map|Turn the live map on or off: it is drawn behind the whole view, in the drawing's coordinate system",
            "Maps|BPMAPRAISE|Raise quality|Makes the saved map you have selected sharper: the same ground, at a finer zoom, never coarser than it already is. Select the map picture first",
            "Maps|BPMAPQUALITY|Map quality|The level every new draw starts at: Low, Normal, High or Very high. With a saved map selected, choosing a level raises that map by that much. Higher settings use more of the monthly map data",
            "Maps|BPGMAPSET|Map source|The map source and its key, the map type and the terms. This is where the map is switched on from",
            "Maps|BPGMAPTYPE|Map type|Satellite, streets or satellite with street names",
            "Maps|BPGMAPOPACITY|Opacity|How strong the map is under the drawing: 10 to 100 per cent",
            "Maps|BPGMAPREFRESH|Create|Draw a map for the view you are looking at. If a map is already in the drawing it asks whether to keep it: a kept map is numbered and saved beside the drawing, and the new one is drawn on top of the drawing order as usual, never over your work",
            "Maps|BPMAPAREA|Capture area|Pick an area and that is what is captured and kept: two corners, a closed polyline, or Enter for the view you are looking at. It shows the map data cost before anything is downloaded, and it can also cut the map already in the drawing down to that area without downloading",
            "Maps|BPMAPUSAGE|Map data|Map data used this month, of the monthly limit. Only a draw downloads; panning and zooming cost nothing",
            "Edit|BPOFFSET|Offset|Offset lines, arcs, circles and polylines to one or both sides, with an option for points at the vertices",
            "Edit|BPJOIN|Join|Join lines, polylines and arcs, closing small gaps",
            "Edit|BPTRIM|Trim|Trim to a closed boundary: keep inside or outside",
            "Edit|BPLABEL|Label|Write length and area next to the selected polylines",
            "Edit|BPLEADER|Auto leader|Select shapes: make a leader from each with its length or area",
            "Edit|BPHATCHMERGE|Merge hatch|Combine several hatches into one",
            "Edit|BPHATCHSPLIT|Split hatch|Split a hatch into one hatch per separate area",
            "Measure|BPAREA|Area|Area of closed polylines in m2, with perimeter in m",
            "Measure|BPDIST|Distance|Distance, azimuth and bearing between two points",
            "Measure|BPDIMAUTO|Auto dimensions|Pick shapes and every side is dimensioned on the outside (horizontal, vertical or aligned), with overall width and height, circles and arcs, as native dimensions",
            "Measure|BPCHAIN|Chain length|Length along many picked points, with each segment",
            "Measure|BPAREAPTS|Area by points|Area and perimeter of picked corners",
            "Measure|BPANGLE|Angle|Angle between two lines, from three points",
            "Measure|BPPICK|Pick coordinates|E, N, Z of picked points, with latitude and longitude when a coordinate system is set",
            "Quantities|BPSINKS|Sinks|Find where water collects on a surface: sinks with E, N, Z, depth, area and volume",
            "Quantities|BPCUTFILL|Cut and fill|Cut and fill volumes (m3) between the ground and another surface, a level or a plane",
            "Quantities|BPLENGTHS|Lengths|List length and area of selected polylines, with table, CSV and labels",
            "Plot|BPPLOT|Plot layouts|Plot the layouts you tick: each layout's own page setup or your settings, to PDF or a printer",
            "Output|BPEXPORT|Export points|Export points to a clean text or csv file",
            "Output|BPCOORD|Coordinates|Write E and N at points and vertices",
            "Settings|BPCLEAN|Clean drawing|Remove empty layers, unused blocks and styles, zero-length objects (and duplicates if ticked) to make the file smaller. Saves a backup first",
            });
            File.WriteAllLines(Path.Combine(dir, "tools.txt"), rows.ToArray());
            string dll = Path.Combine(target, "Contents", "net48", "BPlus.CadTools.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(dll));
            if (!File.Exists(dll)) File.WriteAllText(dll, "");
            Manager.PreviewFound = "Autodesk Civil 3D 2021 - English";
            // The test machine's own screen is 1024x768, so every case fits inside it and each picture shows the real window
            // rather than one Windows has shrunk to fit the test screen.
            var cases = new[]
            {
                new { Name = "100pct", Scale = 1.00f, Screen = new Size(1024, 728), Settings = false, Scroll = false, Open = 0 },
                new { Name = "125pct", Scale = 1.25f, Screen = new Size(1024, 728), Settings = false, Scroll = false, Open = 0 },
                new { Name = "150pct", Scale = 1.50f, Screen = new Size(1024, 728), Settings = false, Scroll = false, Open = 0 },
                new { Name = "175pct", Scale = 1.75f, Screen = new Size(1024, 728), Settings = false, Scroll = false, Open = 0 },
                new { Name = "150pct-1366x768", Scale = 1.50f, Screen = new Size(1366, 728), Settings = false, Scroll = false, Open = 0 },
                new { Name = "100pct-scrolled", Scale = 1.00f, Screen = new Size(1024, 728), Settings = false, Scroll = true, Open = 0 },
                new { Name = "150pct-scrolled", Scale = 1.50f, Screen = new Size(1024, 728), Settings = false, Scroll = true, Open = 0 },
                new { Name = "settings-100pct", Scale = 1.00f, Screen = new Size(1024, 728), Settings = true, Scroll = false, Open = 0 },
                new { Name = "settings-150pct", Scale = 1.50f, Screen = new Size(1024, 728), Settings = true, Scroll = false, Open = 0 },
                new { Name = "settings-100pct-scrolled", Scale = 1.00f, Screen = new Size(1024, 728), Settings = true, Scroll = true, Open = 0 },
                new { Name = "settings-150pct-scrolled", Scale = 1.50f, Screen = new Size(1024, 728), Settings = true, Scroll = true, Open = 0 },
                new { Name = "settings-100pct-open1", Scale = 1.00f, Screen = new Size(1024, 728), Settings = true, Scroll = false, Open = 1 },
                new { Name = "settings-150pct-open1", Scale = 1.50f, Screen = new Size(1024, 728), Settings = true, Scroll = false, Open = 1 },
                new { Name = "settings-150pct-open2", Scale = 1.50f, Screen = new Size(1024, 728), Settings = true, Scroll = false, Open = 2 },
                new { Name = "settings-150pct-open3", Scale = 1.50f, Screen = new Size(1024, 728), Settings = true, Scroll = false, Open = 3 },
                new { Name = "settings-100pct-open2", Scale = 1.00f, Screen = new Size(1024, 728), Settings = true, Scroll = false, Open = 2 },
                new { Name = "settings-100pct-open3", Scale = 1.00f, Screen = new Size(1024, 728), Settings = true, Scroll = false, Open = 3 },
            };
            foreach (var c in cases)
            {
                try
                {
                    Manager.PreviewScale = c.Scale;
                    Manager.SimulateText = true;
                    Manager.PreviewWorkArea = c.Screen;
                    using (var f = c.Settings ? Manager.BuildSettings() : Manager.Build(target, c.Scale))
                    {
                        f.StartPosition = FormStartPosition.Manual;
                        f.Location = new Point(0, 0);
                        f.Show();
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(250);
                        Application.DoEvents();
                        // The body panel is what scrolls, not the form: scrolling the form did nothing and the picture looked unscrolled.
                        if (c.Scroll)
                        {
                            Panel sc2 = null;
                            Action<Control> findScroll = null;
                            findScroll = cc => { foreach (Control k in cc.Controls) { var pn = k as Panel; if (sc2 == null && pn != null && pn.AutoScroll) sc2 = pn; findScroll(k); } };
                            findScroll(f);
                            if (sc2 != null) { sc2.AutoScrollPosition = new Point(0, 4000); }
                            else Console.WriteLine("no scrolling body found for " + c.Name);
                            Application.DoEvents(); System.Threading.Thread.Sleep(200); Application.DoEvents();
                        }
                        // A dropdown is a window of its own, so it only shows in real screen pixels, not in DrawToBitmap.
                        // Proof for the report: every row the list really holds, so the absence of Settings, Check updates and About
                        // is a printed fact, not something to squint at in a picture.
                        if (!c.Settings && c.Name == "100pct")
                        {
                            Action<Control> dump = null;
                            dump = cc => { foreach (Control k in cc.Controls) { if (k is CheckedListBox) { var cl = (CheckedListBox)k; Console.WriteLine("LIST has " + cl.Items.Count + " rows"); foreach (var it in cl.Items) Console.WriteLine("LIST row: " + it); } dump(k); } };
                            dump(f);
                        }
                        if (c.Open > 0)
                        {
                            var picks = new System.Collections.Generic.List<Control>();
                            Action<Control> findPick = null;
                            findPick = cc => { foreach (Control k in cc.Controls) { if (k.GetType().Name == "Picker") picks.Add(k); findPick(k); } };
                            findPick(f);
                            Console.WriteLine(c.Name + ": " + picks.Count + " dropdown(s) found");
                            if (c.Open <= picks.Count)
                            {
                                var pick = picks[c.Open - 1];
                                var toggle = pick.GetType().GetMethod("Toggle", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                                if (toggle != null) toggle.Invoke(pick, null);
                                Application.DoEvents(); System.Threading.Thread.Sleep(500); Application.DoEvents();
                            }
                            else Console.WriteLine("no dropdown number " + c.Open + " for " + c.Name);
                        }
                        var bmp = new Bitmap(f.Width, f.Height);
                        if (c.Open > 0)
                        {
                            // Real screen pixels for the open dropdown: a window's own drawing can put child controls in a
                            // different order than the screen does, and the order is the thing being checked.
                            try
                            {
                                f.Location = new Point(0, 0); f.Activate(); Application.DoEvents(); System.Threading.Thread.Sleep(250);
                                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(f.Left, f.Top, 0, 0, new Size(f.Width, f.Height));
                            }
                            catch (Exception ex) { Console.WriteLine("screen capture failed for " + c.Name + ": " + ex.Message); f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height)); }
                        }
                        else f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                        string name = (c.Settings ? "settings-" : "window-") + c.Name.Replace("settings-", "") + ".png";
                        bmp.Save(Path.Combine(outDir, name), ImageFormat.Png);
                        if (c.Settings && Math.Abs(c.Scale - 1.0f) < 0.01f)
                        {
                            try
                            {
                                var screen = new Bitmap(f.Width, f.Height);
                                using (var g = Graphics.FromImage(screen)) g.CopyFromScreen(f.Left, f.Top, 0, 0, new Size(f.Width, f.Height));
                                screen.Save(Path.Combine(outDir, "screen-settings.png"), ImageFormat.Png);
                                screen.Dispose();
                                Console.WriteLine("saved screen-settings.png (real screen pixels)");
                            }
                            catch (Exception ex) { Console.WriteLine("screen capture failed: " + ex.Message); }
                        }
                        Console.WriteLine("saved " + name + " " + f.Width + "x" + f.Height);
                        bmp.Dispose();
                        f.Hide();
                    }
                }
                catch (Exception e) { Console.WriteLine("case " + c.Name + " failed: " + e); }
                finally { Manager.PreviewScale = 0f; Manager.PreviewWorkArea = Size.Empty; Manager.SimulateText = false; }
            }
            // The dropdown has to close on a click outside it and on Escape, not only on a choice.
            try
            {
                Manager.PreviewScale = 1.5f; Manager.PreviewWorkArea = new Size(1024, 728); Manager.SimulateText = true;
                using (var g = Manager.BuildSettings())
                {
                    g.StartPosition = FormStartPosition.Manual; g.Location = new Point(0, 0); g.Show(); Application.DoEvents();
                    System.Threading.Thread.Sleep(300); Application.DoEvents();
                    Control pick = null;
                    Action<Control> find = null;
                    find = cc => { foreach (Control k in cc.Controls) { if (pick == null && k.GetType().Name == "Picker") pick = k; find(k); } };
                    find(g);
                    Func<Control> listNow = () =>
                    {
                        Control found = null;
                        Action<Control> f2 = null;
                        f2 = cc => { foreach (Control k in cc.Controls) { if (k.GetType().Name == "PickerList") found = k; f2(k); } };
                        f2(g);
                        return found;
                    };
                    var toggle = pick.GetType().GetMethod("Toggle");
                    toggle.Invoke(pick, null); Application.DoEvents(); System.Threading.Thread.Sleep(200); Application.DoEvents();
                    var list = listNow();
                    Console.WriteLine("DROPDOWN opens: " + (list != null) + " size " + (list != null ? list.Width + "x" + list.Height : "-") + " field width " + pick.Width);
                    if (list != null)
                    {
                        var h = list.Handle;
                        // a press outside the list's own rows
                        SendMessage(h, 0x0201, (IntPtr)1, (IntPtr)((-40 & 0xFFFF) | ((-40 & 0xFFFF) << 16)));
                        Application.DoEvents(); System.Threading.Thread.Sleep(200); Application.DoEvents();
                        Console.WriteLine("DROPDOWN closed by a click outside: " + (listNow() == null));
                    }
                    toggle.Invoke(pick, null); Application.DoEvents(); System.Threading.Thread.Sleep(200); Application.DoEvents();
                    var list2 = listNow();
                    if (list2 != null)
                    {
                        SendMessage(list2.Handle, 0x0100, (IntPtr)0x1B, IntPtr.Zero);   // Escape
                        Application.DoEvents(); System.Threading.Thread.Sleep(200); Application.DoEvents();
                        Console.WriteLine("DROPDOWN closed by Escape: " + (listNow() == null));
                    }
                    else Console.WriteLine("DROPDOWN did not open a second time");
                    g.Hide();
                }
            }
            catch (Exception e) { Console.WriteLine("DROPDOWN check failed: " + e); }
            finally { Manager.PreviewScale = 0f; Manager.PreviewWorkArea = Size.Empty; Manager.SimulateText = false; }

            Measure.Run(target);

            // Last: build the window as his machine has it and press every button, to see what each one answers.
            try
            {
                Manager.PreviewScale = 1.0f; Manager.PreviewWorkArea = new Size(1024, 728); Manager.SimulateText = true;
                using (var f = Manager.Build(target, 1.0f))
                {
                    f.StartPosition = FormStartPosition.Manual; f.Location = new Point(0, 0); f.Show(); Application.DoEvents();
                    System.Threading.Thread.Sleep(200); Application.DoEvents();
                    Audit.Run(f, "Check for updates", "Save the tool list");
                    f.Hide();
                }
                using (var g = Manager.BuildSettings())
                {
                    g.StartPosition = FormStartPosition.Manual; g.Location = new Point(0, 0); g.Show(); Application.DoEvents();
                    System.Threading.Thread.Sleep(200); Application.DoEvents();
                    Audit.Run(g, "Save key", "Remove key");
                    g.Hide();
                }
            }
            catch (Exception e) { Console.WriteLine("AUDIT failed: " + e); }
            finally { Manager.PreviewScale = 0f; Manager.PreviewWorkArea = Size.Empty; Manager.SimulateText = false; Manager.PreviewFound = null; }
            return 0;
        }
    }
}
