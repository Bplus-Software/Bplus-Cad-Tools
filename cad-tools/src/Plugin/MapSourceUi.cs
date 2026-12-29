using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using BPlus.LiveMap.Core;

namespace BPlus.LiveMap
{
    /// <summary>One small dialog for the map source: which service the live map draws from, and the key that service uses.
    /// Esri needs an ArcGIS Location Platform key (free tier, no card) with the Basemaps > Static basemap tiles privilege.</summary>
    static class MapSourceUi
    {
        public static void Show()
        {
            using (var f = Theme.Base("B+ CAD Tools - Live Map source and key", 660, 430))
            {
                int y = 14;
                f.Controls.Add(Theme.Lbl("Map source", 16, y, 300, true)); y += 26;
                var esri = AdjustUi.Rad(Ar.T("Esri imagery, free key, no card"), 24, y, 600, Config.UseEsri); y += 26;
                var google = AdjustUi.Rad(Ar.T("Google Map Tiles, your billed key"), 24, y, 600, !Config.UseEsri); y += 32;
                f.Controls.Add(esri); f.Controls.Add(google);

                var state = Theme.Lbl("", 16, y, 620, true); state.Height = 34; f.Controls.Add(state); y += 38;

                f.Controls.Add(Theme.Lbl(Ar.T("Key"), 16, y + 3, 60));
                var key = new TextBox { Left = 84, Top = y, Width = 430, BorderStyle = BorderStyle.FixedSingle }; Theme.Style(key); f.Controls.Add(key);
                var test = Theme.Btn(Ar.T("Test"), 524, y, 80); f.Controls.Add(test); y += 36;

                var result = Theme.Lbl("", 16, y, 620, true); result.Height = 40; result.ForeColor = Color.FromArgb(255, 200, 90); f.Controls.Add(result); y += 46;

                var steps = Theme.Lbl("", 16, y, 620, true); steps.Height = 118; f.Controls.Add(steps);

                var get = Theme.Btn(Ar.T("Open the Esri key page..."), 16, 348, 200);
                var save = Theme.Btn(Ar.T("Save"), 444, 348, 90, true); var cancel = Theme.Btn(Ar.T("Cancel"), 542, 348, 90);
                f.Controls.AddRange(new Control[] { get, save, cancel }); f.CancelButton = cancel;

                Action refresh = () =>
                {
                    bool isEsri = esri.Checked;
                    state.Text = isEsri
                        ? Ar.T("Esri: ArcGIS Location Platform key. The free tier is 2,000,000 tiles a month and needs no payment card.")
                        : Ar.T("Google: Map Tiles API key on your own billing account.");
                    key.Text = isEsri ? KeyStore.GetEsri() : KeyStore.Get();
                    result.Text = "";
                    steps.Text = isEsri
                        ? Ar.T("1. Sign up free at location.arcgis.com, then in the portal: New item > Developer credentials > API key credentials.\n2. Choose Public application, tick both Basemaps privileges (Static basemap tiles and Basemap styles service), set the expiry to a year, and copy the key (Esri shows it once).\n3. Paste it above, press Test, then Save.")
                        : Ar.T("1. Create a key in Google Cloud and enable Map Tiles API.\n2. Paste it above, press Test, then Save.\n3. The Google key is checked when the map first draws.");
                };
                esri.CheckedChanged += (s, e) => { if (esri.Checked) google.Checked = false; refresh(); };
                google.CheckedChanged += (s, e) => { if (google.Checked) esri.Checked = false; refresh(); };
                refresh();

                test.Click += (s, e) =>
                {
                    if (esri.Checked)
                    {
                        string typed = (key.Text ?? "").Trim();
                        if (typed.Length == 0) { result.ForeColor = Color.FromArgb(255, 140, 140); result.Text = Ar.T("Paste the key first."); return; }
                        result.ForeColor = Theme.Dim; result.Text = Ar.T("Testing the Esri key...");
                        Task.Run(async () =>
                        {
                            string err;
                            try { err = await EsriTiles.TestAsync(typed, CancellationToken.None).ConfigureAwait(false); }
                            catch (Exception ex) { err = ex.Message; }
                            f.BeginInvoke((Action)(() =>
                            {
                                result.ForeColor = err == null ? Color.FromArgb(140, 220, 170) : Color.FromArgb(255, 140, 140);
                                result.Text = err == null ? Ar.T("The Esri key works.") : err;
                            }));
                        });
                    }
                    else
                    {
                        result.ForeColor = Color.FromArgb(140, 220, 170);
                        result.Text = Ar.T("The Google key is checked when the map first draws.");
                    }
                };
                get.Click += (s, e) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(EsriTiles.KeyPage) { UseShellExecute = true }); } catch (Exception ex) { Log.Write("Key page link: " + ex.Message); } };

                save.Click += (s, e) =>
                {
                    string typed = (key.Text ?? "").Trim();
                    if (esri.Checked)
                    {
                        if (typed.Length == 0 && !KeyStore.HasEsriKey) { MessageBox.Show(f, Ar.T("Paste the Esri key first, or open the Esri key page."), Ar.T("B+ CAD Tools")); return; }
                        if (typed.Length > 0) KeyStore.SetEsri(typed);
                        Config.MapProvider = "esri";
                    }
                    else
                    {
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
