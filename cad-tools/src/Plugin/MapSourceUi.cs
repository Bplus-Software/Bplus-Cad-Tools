using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using BPlus.LiveMap.Core;

namespace BPlus.LiveMap
{
    /// <summary>One small dialog for the map source: which service the live map draws from, and the Google key when Google is chosen.
    /// Esri's ArcGIS Online basemaps need no key, no account and no card, so that choice asks for nothing.</summary>
    static class MapSourceUi
    {
        public static void Show()
        {
            using (var f = Theme.Base("B+ CAD Tools - Live Map source and key", 660, 400))
            {
                int y = 14;
                f.Controls.Add(Theme.Lbl("Map source", 16, y, 300, true)); y += 26;
                var esri = AdjustUi.Rad(Ar.T("Esri imagery, no key and no card"), 24, y, 600, Config.UseEsri); y += 26;
                var google = AdjustUi.Rad(Ar.T("Google Map Tiles, your billed key"), 24, y, 600, !Config.UseEsri); y += 32;
                f.Controls.Add(esri); f.Controls.Add(google);

                var state = Theme.Lbl("", 16, y, 620, true); state.Height = 34; f.Controls.Add(state); y += 38;

                var keyLabel = Theme.Lbl(Ar.T("Key"), 16, y + 3, 60);
                var key = new TextBox { Left = 84, Top = y, Width = 430, BorderStyle = BorderStyle.FixedSingle }; Theme.Style(key);
                var test = Theme.Btn(Ar.T("Test"), 524, y, 80);
                f.Controls.AddRange(new Control[] { keyLabel, key, test }); y += 36;

                var result = Theme.Lbl("", 16, y, 620, true); result.Height = 40; result.ForeColor = Color.FromArgb(255, 200, 90); f.Controls.Add(result); y += 46;

                var steps = Theme.Lbl("", 16, y, 620, true); steps.Height = 104; f.Controls.Add(steps);

                var save = Theme.Btn(Ar.T("Save"), 444, 318, 90, true); var cancel = Theme.Btn(Ar.T("Cancel"), 542, 318, 90);
                f.Controls.AddRange(new Control[] { save, cancel }); f.CancelButton = cancel;

                Action refresh = () =>
                {
                    bool isEsri = esri.Checked;
                    keyLabel.Visible = key.Visible = !isEsri;
                    state.Text = isEsri
                        ? Ar.T("Esri: satellite imagery straight from ArcGIS Online. No key, no account, no card.")
                        : Ar.T("Google: Map Tiles API key on your own billing account.");
                    if (!isEsri) key.Text = KeyStore.Get();
                    result.Text = "";
                    steps.Text = isEsri
                        ? Ar.T("1. Nothing to sign up for and no key to paste.\n2. Pick Esri imagery and press Save.\n3. Run the live map (BPGMAP) and the Esri imagery draws in the drawing.")
                        : Ar.T("1. Create a key in Google Cloud and enable Map Tiles API.\n2. Paste it above, press Test, then Save.\n3. The Google key is checked when the map first draws.");
                };
                esri.CheckedChanged += (s, e) => { if (esri.Checked) google.Checked = false; refresh(); };
                google.CheckedChanged += (s, e) => { if (google.Checked) esri.Checked = false; refresh(); };
                refresh();

                test.Click += (s, e) =>
                {
                    if (esri.Checked)
                    {
                        result.ForeColor = Theme.Dim; result.Text = Ar.T("Testing the Esri map...");
                        Task.Run(async () =>
                        {
                            string err;
                            try { err = await EsriTiles.TestAsync(CancellationToken.None).ConfigureAwait(false); }
                            catch (Exception ex) { err = ex.Message; }
                            f.BeginInvoke((Action)(() =>
                            {
                                result.ForeColor = err == null ? Color.FromArgb(140, 220, 170) : Color.FromArgb(255, 140, 140);
                                result.Text = err == null ? Ar.T("Esri imagery works.") : err;
                            }));
                        });
                    }
                    else
                    {
                        result.ForeColor = Color.FromArgb(140, 220, 170);
                        result.Text = Ar.T("The Google key is checked when the map first draws.");
                    }
                };

                save.Click += (s, e) =>
                {
                    if (esri.Checked) Config.MapProvider = "esri";
                    else
                    {
                        string typed = (key.Text ?? "").Trim();
                        if (typed.Length == 0 && !KeyStore.HasKey) { MessageBox.Show(f, Ar.T("Paste the Google key first."), Ar.T("B+ CAD Tools")); return; }
                        if (typed.Length > 0) KeyStore.Set(typed);
                        Config.MapProvider = "google";
                    }
                    Engine.ResetSource();
                    f.DialogResult = DialogResult.OK;
                };
                cancel.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                Autodesk.AutoCAD.ApplicationServices.Application.ShowModalDialog(f);
            }
        }
    }
}
