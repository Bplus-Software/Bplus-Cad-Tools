using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using BPlus.LiveMap.Setup;

namespace BPlus.LiveMap.Setup
{
    /// <summary>Builds the window and saves a real rendering of it at each text scale and screen size. Nothing is installed and
    /// nothing is downloaded: the window is built, sized and drawn to a bitmap.</summary>
    static class Preview
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            string outDir = args.Length > 0 ? args[0] : Path.Combine(Environment.CurrentDirectory, "preview");
            Directory.CreateDirectory(outDir);
            string target = InstallLogic.DefaultTarget();
            var cases = new[]
            {
                // The test machine's own screen is 1024x768, so every case fits inside it and the pictures show the
                // real window, not one Windows has shrunk to the test screen.
                new { Name = "100pct", Scale = 1.00f, Screen = new Size(1024, 728) },
                new { Name = "125pct", Scale = 1.25f, Screen = new Size(1024, 728) },
                new { Name = "150pct", Scale = 1.50f, Screen = new Size(1024, 728) },
                new { Name = "175pct", Scale = 1.75f, Screen = new Size(1024, 728) },
                new { Name = "150pct-1366x768", Scale = 1.50f, Screen = new Size(1366, 728) },
            };
            foreach (var c in cases)
            {
                try
                {
                    Manager.PreviewScale = c.Scale;
                    Manager.PreviewWorkArea = c.Screen;
                    using (var f = Manager.Build(target, c.Scale))
                    {
                        Manager.PreviewFonts(f, c.Scale);
                        f.StartPosition = FormStartPosition.Manual;
                        f.Location = new Point(0, 0);
                        f.Show();
                        Application.DoEvents();
                        // give the layout pass a moment, then render the whole window including its caption
                        System.Threading.Thread.Sleep(250);
                        Application.DoEvents();
                        var bmp = new Bitmap(f.Width, f.Height);
                        f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                        bmp.Save(Path.Combine(outDir, "window-" + c.Name + ".png"), ImageFormat.Png);
                        Console.WriteLine("saved window-" + c.Name + ".png " + f.Width + "x" + f.Height);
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
