using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using BPlus.LiveMap.Core;

namespace BPlus.LiveMap
{
    /// <summary>One small dialog for the map source: which service the live map draws from and the key it uses.
    /// Esri's static basemap tiles work with a free ArcGIS Location Platform key and need no payment card.</summary>
    static class MapSourceUi
    {
        public static void Show()
        {
            using (var f = Theme.Base("B+ CAD Tools - Live Map source and key", 660, 440))
            {
                int y = 14;
                f.Controls.Add(Theme.Lbl("Map source", 16, y, 300, true)); y += 26;
                var esri = AdjustUi.Rad(Ar.T("Esri imagery (free key, no card)"), 24, y, 560, Config.UseEsri); y += 26;
                var google = AdjustUi.Rad(Ar.T("Google Map Tiles (your billed key)"), 24, y, 560, !Config.UseEsri); y += 32;
                f.Controls.Add(esri); f.Controls.Add(google);

                var state = Theme.Lbl("", 16, y, 580, true); state.Height = 34; f.Controls.Add(state); y += 38;
                f.Controls.Add(Theme.Lbl(Ar.T("Key"), 16, y + 3, 60)); var key = new TextBox { Left = 84, Top = y, Width = 430, BorderStyle = BorderStyle.FixedSingle }; Theme.Style(key); f.Controls.Add(key); y += 32;
                var test = Theme.Btn(Ar.T("Test"), 524, y - 32, 80); f.Controls.Add(test);

                var result = Theme.Lbl("", 16, y, 580, true); result.Height = 40; result.ForeColor = Color.FromArgb(255, 200, 90); f.Controls.Add(result); y += 46;

                var steps = Theme.Lbl("", 16, y, 620, true); steps.Height = 118; f.Controls.Add(steps); y += 122;

                var get = Theme.Btn(Ar.T("Get a free Esri key..."), 16, 358, 190); var save = Theme.Btn(Ar.T("Save"), 444, 358, 90, true); var cancel = Theme.Btn(Ar.T("Cancel"), 542, 358, 90);
                f.Controls.AddRange(new Control[] { get, save, cancel }); f.CancelButton = cancel;

                Action refresh = () =>
                {
                    bool isEsri = esri.Checked;
                    bool saved = isEsri ? KeyStore.HasEsriKey : KeyStore.HasKey;
                    state.Text = isEsri
                        ? Ar.T("Esri: free ArcGIS Location Platform key. No payment card is needed for the free tier.")
                        : Ar.T("Google: Map Tiles API key on your own billing account.");
                    key.Text = isEsri ? KeyStore.GetEsri() : KeyStore.Get();
                    key.Enabled = true;
                    result.Text = saved ? Ar.T("A key is saved on this PC.") : Ar.T("No key is saved yet.");
                    result.ForeColor = saved ? Color.FromArgb(140, 220, 170) : Color.FromArgb(255, 200, 90);
                    steps.Text = isEsri
                        ? Ar.T("1. Open the free ArcGIS Location Platform page and sign up with your email (no card).\n2. In the portal: New item > Developer credentials > API key credentials. Choose Public application, tick Basemaps > Static basemap tiles, set the expiry to a year, then copy the key.\n3. Paste it above, press Test, then Save.")
                        : Ar.T("Google key: create it in Google Cloud, enable Map Tiles API, and restrict the key to that API.");
                };
                esri.CheckedChanged += (s, e) => { if (esri.Checked) google.Checked = false; refresh(); };
                google.CheckedChanged += (s, e) => { if (google.Checked) esri.Checked = false; refresh(); };
                refresh();

                test.Click += (s, e) =>
                {
                    if (esri.Checked)
                    {
                        result.ForeColor = Theme.Dim; result.Text = Ar.T("Testing the Esri key...");
                        var typed = key.Text;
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
                get.Click += (s, e) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(EsriTiles.SignUp) { UseShellExecute = true }); } catch (Exception ex) { Log.Write("Sign-up link: " + ex.Message); } };

                save.Click += (s, e) =>
                {
                    string typed = (key.Text ?? "").Trim();
                    if (esri.Checked)
                    {
                        if (typed.Length == 0 && !KeyStore.HasEsriKey) { MessageBox.Show(f, Ar.T("Paste the Esri key first, or press Get a free Esri key."), Ar.T("B+ CAD Tools")); return; }
                        if (typed.Length > 0) KeyStore.SetEsri(typed);
                        Config.MapProvider = "esri";
                    }
                    else
                    {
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
