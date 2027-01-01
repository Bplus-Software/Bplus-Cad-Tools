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
            var rows = new System.Collections.Generic.List<string>();
            string[] panels = { "Points", "Quick design", "Coordinates", "Maps", "Edit", "Measure", "Quantities", "Output", "Settings" };
            for (int i = 0; i < 57; i++)
                rows.Add(panels[i % panels.Length] + "|BPTOOL" + i.ToString("00") + "|Tool " + (i + 1) + "|What tool " + (i + 1) + " does in AutoCAD");
            rows.Add("Settings|BPSETTINGS|Settings|Options, point defaults, updates");
            rows.Add("Settings|BPUPDATE|Check updates|Check GitHub for a newer version");
            rows.Add("Settings|BPABOUT|About|Version and where settings are kept");
            File.WriteAllLines(Path.Combine(dir, "tools.txt"), rows.ToArray());
            string dll = Path.Combine(target, "Contents", "net48", "BPlus.CadTools.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(dll));
            if (!File.Exists(dll)) File.WriteAllText(dll, "");
            Manager.PreviewFound = "Autodesk Civil 3D 2021 - English";
            // The test machine's own screen is 1024x768, so every case fits inside it and each picture shows the real window
            // rather than one Windows has shrunk to fit the test screen.
            var cases = new[]
            {
                new { Name = "100pct", Scale = 1.00f, Screen = new Size(1024, 728), Settings = false, Scroll = false },
                new { Name = "125pct", Scale = 1.25f, Screen = new Size(1024, 728), Settings = false, Scroll = false },
                new { Name = "150pct", Scale = 1.50f, Screen = new Size(1024, 728), Settings = false, Scroll = false },
                new { Name = "175pct", Scale = 1.75f, Screen = new Size(1024, 728), Settings = false, Scroll = false },
                new { Name = "150pct-1366x768", Scale = 1.50f, Screen = new Size(1366, 728), Settings = false, Scroll = false },
                new { Name = "settings-100pct", Scale = 1.00f, Screen = new Size(1024, 728), Settings = true, Scroll = false },
                new { Name = "settings-150pct", Scale = 1.50f, Screen = new Size(1024, 728), Settings = true, Scroll = false },
                new { Name = "settings-150pct-keys", Scale = 1.50f, Screen = new Size(1024, 728), Settings = true, Scroll = true },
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
                        if (c.Scroll) { f.AutoScrollPosition = new Point(0, 4000); Application.DoEvents(); System.Threading.Thread.Sleep(150); }
                        if (c.Scale > 1.4f)
                        {
                            var pt = new Point(f.ClientSize.Width - 12, f.ClientSize.Height - 90);
                            Control hit = f.GetChildAtPoint(pt);
                            string path = "";
                            for (int d = 0; d < 6 && hit != null; d++) { path += hit.GetType().Name + "[" + hit.Bounds + "] "; hit = hit.GetChildAtPoint(new Point(Math.Max(0, pt.X - hit.Left), Math.Max(0, pt.Y - hit.Top))); }
                            Console.WriteLine("DIAG at " + pt + " -> " + path);
                        }
                        var bmp = new Bitmap(f.Width, f.Height);
                        f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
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
