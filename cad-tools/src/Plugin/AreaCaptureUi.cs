using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace BPlus.LiveMap
{
    /// <summary>The cost of a capture, before anything is downloaded: the area, the zoom and resolution it will be captured at,
    /// the pixels, the tiles and the data it will use. Capture or Cancel; there is nothing else to get wrong.</summary>
    static class AreaCaptureUi
    {
        /// <summary>What to do with the area he picked, when the drawing already holds a map: download a new picture of it, or cut
        /// the map that is already there down to it. 1 = download, 2 = cut, 0 = cancel.</summary>
        public static int Ask()
        {
            using (var f = Theme.Base("B+ CAD Tools - Capture an area", 520, 300))
            {
                f.AutoScaleDimensions = new SizeF(96f, 96f); f.AutoScaleMode = AutoScaleMode.Dpi;
                var wa = Screen.FromControl(f).WorkingArea; f.StartPosition = FormStartPosition.Manual;
                var bar = new Panel { Dock = DockStyle.Bottom, Height = 52, BackColor = Theme.Bar };
                var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bar };
                f.Controls.Add(body); f.Controls.Add(bar); bar.BringToFront(); body.BringToFront();
                var head = Theme.Lbl("What do you want for this area?", 16, 12, 470, false); head.Height = 22; head.Font = new Font(f.Font, FontStyle.Bold);
                var a1 = Theme.Lbl("Download: a new picture of exactly this area at its best quality, saved beside the drawing. It uses map data.", 16, 44, 470, true);
                var a2 = Theme.Lbl("Cut: keep only this part of the map already in the drawing. Nothing is downloaded.", 16, 92, 470, true);
                body.Controls.AddRange(new Control[] { head, a1, a2 });
                var dl = Theme.Btn("Download", 0, 12, 120, true); var cut = Theme.Btn("Cut", 0, 12, 90); var cancel = Theme.Btn("Cancel", 0, 12, 90);
                dl.Anchor = cut.Anchor = cancel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                bar.Controls.AddRange(new Control[] { dl, cut, cancel });
                Action place = () => { cancel.Left = bar.ClientSize.Width - cancel.Width - 16; cut.Left = cancel.Left - cut.Width - 10; dl.Left = cut.Left - dl.Width - 10; };
                bar.Resize += (s, e) => place();
                int r = 0;
                dl.Click += (s, e) => { r = 1; f.DialogResult = DialogResult.OK; };
                cut.Click += (s, e) => { r = 2; f.DialogResult = DialogResult.OK; };
                cancel.Click += (s, e) => { r = 0; f.DialogResult = DialogResult.Cancel; };
                f.AcceptButton = dl; f.CancelButton = cancel;
                Theme.Fit(f, body, bar, wa, 520, 130);
                f.Load += (s, e) => place();
                AcApp.ShowModalDialog(f);
                return r;
            }
        }

        public static int Show(double widthM, double heightM, int zoom, double mpp, int pxW, int pxH, long tiles, double estMb, double usedMb, int capMb)
        {
            var inv = CultureInfo.InvariantCulture;
            using (var f = Theme.Base("B+ CAD Tools - Capture an area", 520, 400))
            {
                f.AutoScaleDimensions = new SizeF(96f, 96f); f.AutoScaleMode = AutoScaleMode.Dpi;
                var wa = Screen.FromControl(f).WorkingArea; f.StartPosition = FormStartPosition.Manual;
                var bar = new Panel { Dock = DockStyle.Bottom, Height = 52, BackColor = Theme.Bar };
                var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bar };
                f.Controls.Add(body); f.Controls.Add(bar); bar.BringToFront(); body.BringToFront();

                var head = Theme.Lbl("Capture the area you picked at the best quality it can have", 16, 12, 470, false); head.Height = 22; head.Font = new Font(f.Font, FontStyle.Bold);
                var area = Theme.Lbl(widthM.ToString("0.0", inv) + " x " + heightM.ToString("0.0", inv) + " m", 16, 42, 470, false);
                var qual = Theme.Lbl("Zoom " + zoom + ", " + mpp.ToString("0.00", inv) + " m per pixel: the finest Esri has for this area.", 16, 70, 470, true);
                var size = Theme.Lbl(pxW.ToString(inv) + " x " + pxH.ToString(inv) + " pixels, " + tiles + " tiles, about " + estMb.ToString("0.0", inv) + " MB to download.", 16, 94, 470, false);
                var usage = Theme.Lbl("Map data this month after it: about " + (usedMb + estMb).ToString("0.0", inv) + " of " + capMb + " MB.", 16, 122, 470, true);
                var note = Theme.Lbl("Nothing is downloaded until you press Capture. The picture is cut to exactly this area, saved beside the drawing as a numbered map, opens without internet and plots.", 16, 156, 470, true);
                body.Controls.AddRange(new Control[] { head, area, qual, size, usage, note });

                var ok = Theme.Btn("Capture", 0, 12, 110, true); var cancel = Theme.Btn("Cancel", 0, 12, 90);
                ok.Anchor = cancel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                bar.Controls.AddRange(new Control[] { ok, cancel });
                Action place = () => { cancel.Left = bar.ClientSize.Width - cancel.Width - 16; ok.Left = cancel.Left - ok.Width - 10; };
                bar.Resize += (s, e) => place();
                ok.Click += (s, e) => { f.DialogResult = DialogResult.OK; };
                cancel.Click += (s, e) => { f.DialogResult = DialogResult.Cancel; };
                f.AcceptButton = ok; f.CancelButton = cancel;
                Theme.Fit(f, body, bar, wa, 520, 210);
                f.Load += (s, e) => place();
                return AcApp.ShowModalDialog(f) == DialogResult.OK ? zoom : 0;
            }
        }
    }
}
