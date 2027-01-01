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
            string outDir = args.Length > 0 ? args[0] : Path.Combine(Environment.CurrentDirectory, "preview");
            Directory.CreateDirectory(outDir);
            string target = InstallLogic.DefaultTarget();
            // The test machine's own screen is 1024x768, so every case fits inside it and each picture shows the real window
            // rather than one Windows has shrunk to fit the test screen.
            var cases = new[]
            {
                new { Name = "100pct", Scale = 1.00f, Screen = new Size(1024, 728), Settings = false },
                new { Name = "125pct", Scale = 1.25f, Screen = new Size(1024, 728), Settings = false },
                new { Name = "150pct", Scale = 1.50f, Screen = new Size(1024, 728), Settings = false },
                new { Name = "175pct", Scale = 1.75f, Screen = new Size(1024, 728), Settings = false },
                new { Name = "150pct-1366x768", Scale = 1.50f, Screen = new Size(1366, 728), Settings = false },
                new { Name = "settings-100pct", Scale = 1.00f, Screen = new Size(1024, 728), Settings = true },
                new { Name = "settings-150pct", Scale = 1.50f, Screen = new Size(1024, 728), Settings = true },
                new { Name = "settings-150pct-1366x768", Scale = 1.50f, Screen = new Size(1366, 728), Settings = true },
            };
            foreach (var c in cases)
            {
                try
                {
                    Manager.PreviewScale = c.Scale;
                    Manager.PreviewWorkArea = c.Screen;
                    using (var f = c.Settings ? Manager.BuildSettings() : Manager.Build(target, c.Scale))
                    {
                        Manager.PreviewFonts(f, c.Scale);
                        f.StartPosition = FormStartPosition.Manual;
                        f.Location = new Point(0, 0);
                        f.Show();
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(250);
                        Application.DoEvents();
                        var bmp = new Bitmap(f.Width, f.Height);
                        f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                        string name = (c.Settings ? "settings-" : "window-") + c.Name.Replace("settings-", "") + ".png";
                        bmp.Save(Path.Combine(outDir, name), ImageFormat.Png);
                        Console.WriteLine("saved " + name + " " + f.Width + "x" + f.Height);
                        bmp.Dispose();
                        f.Hide();
                    }
                }
                catch (Exception e) { Console.WriteLine("case " + c.Name + " failed: " + e); }
                finally { Manager.PreviewScale = 0f; Manager.PreviewWorkArea = Size.Empty; }
            }
            return 0;
        }
    }
}
