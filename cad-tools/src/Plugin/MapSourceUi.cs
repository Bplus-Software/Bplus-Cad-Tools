using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using BPlus.LiveMap.Core;

namespace BPlus.LiveMap
{
    /// <summary>The one map window: Esri imagery with the ArcGIS Location Platform key, the map type, and a button that starts the map.
    /// The old Google-key and shared-server settings are gone; the key, the terms and the start button all live here.</summary>
    static class MapSourceUi
    {
        public static void Show()
        {
            using (var f = Theme.Base("B+ CAD Tools - Live Map", 660, 470))
            {
                int y = 14;
                f.Controls.Add(Theme.Lbl(Ar.T("Map type"), 16, y, 120)); y += 22;
                var kind = new ComboBox { Left = 140, Top = y - 2, Width = 220, DropDownStyle = ComboBoxStyle.DropDownList };
                Theme.Style(kind);
                kind.Items.AddRange(new object[] { Ar.T("Satellite"), Ar.T("Roadmap"), Ar.T("Hybrid (satellite + labels)") });
                kind.SelectedIndex = Config.Kind == MapKind.Roadmap ? 1 : Config.Kind == MapKind.Hybrid ? 2 : 0;
                f.Controls.Add(kind); y += 34;

                var state = Theme.Lbl(Ar.T("Esri: ArcGIS Location Platform key. The free tier is 2,000,000 tiles a month and needs no payment card."), 16, y, 620, true);
                state.Height = 34; f.Controls.Add(state); y += 40;

                f.Controls.Add(Theme.Lbl(Ar.T("Key"), 16, y + 3, 60));
                var key = new TextBox { Left = 84, Top = y, Width = 300, BorderStyle = BorderStyle.FixedSingle }; Theme.Style(key);
                key.Text = KeyStore.GetEsri(); f.Controls.Add(key);
                var test = Theme.Btn(Ar.T("Test"), 392, y, 80); f.Controls.Add(test);
                // Beside the key field: the short video that shows how to make the key.
                var video = Theme.Btn(Ar.T("Watch the video"), 480, y, 140); f.Controls.Add(video); y += 36;

                var result = Theme.Lbl("", 16, y, 620, true); result.Height = 40; result.ForeColor = Color.FromArgb(255, 200, 90); f.Controls.Add(result); y += 46;

                var steps = Theme.Lbl(Ar.T("1. Sign up free at location.arcgis.com, then in the portal: New item > Developer credentials > API key credentials.\n2. Choose Public application, tick both Basemaps privileges (Static basemap tiles and Basemap styles service), set the expiry to a year, and copy the key (Esri shows it once).\n3. Paste it above, press Test, then Show the map now."), 16, y, 620, true);
                steps.Height = 104; f.Controls.Add(steps);

                var flip = new CheckBox
                {
                    Left = 16, Top = 296, Width = 628, Height = 24,
                    Text = Ar.T("Flip the image rows (tick this if the map looks upside down)"),
                    ForeColor = Theme.Text, BackColor = Color.Transparent, Checked = Config.FlipRows
                };
                f.Controls.Add(flip);

                var terms = new CheckBox
                {
                    Left = 16, Top = 330, Width = 628, Height = 46,
                    Text = Ar.T("I accept the map terms: the imagery is for viewing only, I will not trace or digitize from it, and I keep the Esri credit line."),
                    ForeColor = Theme.Text, BackColor = Color.Transparent, Checked = Config.TermsAccepted
                };
                f.Controls.Add(terms);

                var get = Theme.Btn(Ar.T("Open the Esri key page..."), 16, 388, 190);
                var show = Theme.Btn(Ar.T("Show the map now"), 296, 388, 140, true);
                var save = Theme.Btn(Ar.T("Save"), 444, 388, 90); var cancel = Theme.Btn(Ar.T("Cancel"), 542, 388, 90);
                f.Controls.AddRange(new Control[] { get, show, save, cancel }); f.CancelButton = cancel;

                Func<string> apply = () =>
                {
                    if (!terms.Checked) return Ar.T("Tick the map terms first.");
                    string typed = (key.Text ?? "").Trim();
                    if (typed.Length == 0 && !KeyStore.HasEsriKey) return Ar.T("Paste the Esri key first, or open the Esri key page.");
                    if (typed.Length > 0) KeyStore.SetEsri(typed);
                    Config.MapProvider = "esri";
                    Config.Kind = kind.SelectedIndex == 1 ? MapKind.Roadmap : kind.SelectedIndex == 2 ? MapKind.Hybrid : MapKind.Satellite;
                    Config.TermsAccepted = true;
                    Config.FlipRows = flip.Checked;
                    Engine.ResetSource();
                    return null;
                };

                test.Click += (s, e) =>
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
                };
                get.Click += (s, e) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(EsriTiles.KeyPage) { UseShellExecute = true }); } catch (Exception ex) { Log.Write("Key page link: " + ex.Message); } };
                video.Click += (s, e) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(EsriTiles.KeyVideo) { UseShellExecute = true }); } catch (Exception ex) { Log.Write("Key video link: " + ex.Message); } };

                save.Click += (s, e) =>
                {
                    string problem = apply();
                    if (problem != null) { result.ForeColor = Color.FromArgb(255, 140, 140); result.Text = problem; return; }
                    f.DialogResult = DialogResult.OK;
                };
                show.Click += (s, e) =>
                {
                    string problem = apply();
                    if (problem != null) { result.ForeColor = Color.FromArgb(255, 140, 140); result.Text = problem; return; }
                    f.DialogResult = DialogResult.OK;
                    try
                    {
                        if (Engine.On) Engine.RefreshNow();
                        else
                        {
                            var d = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
                            if (d != null) d.SendStringToExecute("BPGMAP ", true, false, false);
                        }
                    }
                    catch (Exception ex) { Log.Write("Show the map: " + ex.Message); }
                };
                cancel.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                Autodesk.AutoCAD.ApplicationServices.Application.ShowModalDialog(f);
            }
        }
    }
}
