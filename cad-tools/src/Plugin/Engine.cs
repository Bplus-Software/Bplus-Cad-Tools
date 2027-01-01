using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using BPlus.LiveMap.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace BPlus.LiveMap
{
    sealed class ViewInfo
    {
        public Point3d[] Corners = new Point3d[4]; // DCS lower-left, lower-right, upper-right, upper-left, in WCS
        public Vector3d RightDir; public double Height, Width; public int ScreenH; public string Signature;
    }

    sealed class Plan
    {
        public MapKind Kind; public int Zoom; public int Opacity; public bool Flip;
        public List<TileId> Tiles = new List<TileId>();
        public Dictionary<TileId, Tuple<Point3d, Vector3d, Vector3d>> Place = new Dictionary<TileId, Tuple<Point3d, Vector3d, Vector3d>>();
        public double South, West, North, East; public ViewInfo View; public CancellationTokenSource Cts;
        // The whole grid is handed to the drawing as one picture, so the tiles cannot drift apart at their edges.
        public int GridX0, GridY0, GridX1, GridY1, ImageWidth, ImageHeight;
        public Point3d ImageOrigin; public Vector3d ImageU, ImageV;
    }

    static class Engine
    {
        public static readonly TileCache Cache = new TileCache(1500);
        public static readonly UsageCounter Usage = new UsageCounter(Paths.Usage);
        static GoogleTiles _google; static Core.EsriTiles _esri;
        /// <summary>The imagery source for this session: Google (billed key) or Esri (ArcGIS Location Platform key).</summary>
        public static Core.ITileSource Client
        {
            get
            {
                if (Config.UseEsri) return _esri ?? (_esri = new Core.EsriTiles(EsriCredential, Cache, Usage));
                return _google ?? (_google = new GoogleTiles(Credential, () => Config.UseOwnKey ? "" : Config.ServerUrl, Cache, Usage));
            }
        }
        /// <summary>Drops the cached clients so a source change takes effect without restarting AutoCAD.</summary>
        public static void ResetSource() { try { _google = null; _esri = null; Cache.Clear(); } catch { } }
        static System.Threading.Tasks.Task<string> EsriCredential(System.Threading.CancellationToken ct) { return System.Threading.Tasks.Task.FromResult(KeyStore.GetEsri()); }
        static readonly System.Net.Http.HttpClient Reg = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        static readonly SemaphoreSlim RegLock = new SemaphoreSlim(1, 1);

        // Shared mode: the install token from the BPlus map server stands in for the Google key. Own mode: the user's own key.
        static async Task<string> Credential(CancellationToken ct)
        {
            if (Config.UseOwnKey) return KeyStore.Get();
            string t = Config.InstallToken; if (t.Length > 0) return t;
            await RegLock.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                t = Config.InstallToken; if (t.Length > 0) return t;
                string url = Config.ServerUrl; if (string.IsNullOrEmpty(url) || url.Contains("@@")) throw new InvalidOperationException("This build has no map server address. Use your own Google key in BPGMAPSET.");
                var resp = await Reg.PostAsync(url.TrimEnd('/') + "/v1/register", new System.Net.Http.StringContent("{}", System.Text.Encoding.UTF8, "application/json"), ct).ConfigureAwait(false);
                string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode) throw new InvalidOperationException(GoogleTiles.Explain((int)resp.StatusCode, body));
                var m = System.Text.RegularExpressions.Regex.Match(body, "\"token\"\\s*:\\s*\"([0-9a-f.]+)\"");
                if (!m.Success) throw new InvalidOperationException("The map server gave an unexpected answer.");
                Config.InstallToken = m.Groups[1].Value; Log.Write("Registered this install with the map server.");
                return Config.InstallToken;
            }
            finally { RegLock.Release(); }
        }
        static SynchronizationContext _ui;
        static MapDrawable _drawable; static bool _transientAdded;
        static readonly Dictionary<Database, CsProvider> Providers = new Dictionary<Database, CsProvider>();
        static string _sig = "", _renderedSig = ""; static DateTime _changedAt = DateTime.MinValue;
        static Plan _current; static bool _busy; static DateTime _lastMsg = DateTime.MinValue; static bool _warned;
        public static bool On { get; private set; }
        public static string LastError = "";
        /// <summary>What the last picture cost: how many tiles were needed, how many were downloaded and how many were reused.</summary>
        public static string LastCost = "";

        /// <summary>The map data figure shown on the ribbon and in Settings, so the cost is visible without typing a command.</summary>
        public static string UsageLabel
        {
            get
            {
                try { return Usage.MegabytesThisMonth.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/" + Config.CapMb + " MB"; }
                catch { return ""; }
            }
        }
        public static string UsageTip
        {
            get { return Ar.T("Map data used this month, of the monthly limit. It counts every byte the map actually downloaded; panning and zooming cost nothing."); }
        }

        public static void Init()
        {
            _ui = SynchronizationContext.Current ?? new System.Windows.Forms.WindowsFormsSynchronizationContext();
            _mainThreadId = System.Threading.Thread.CurrentThread.ManagedThreadId;   // never the default context: it would run Apply on a pool thread
            AcApp.DocumentManager.DocumentActivated += (s, e) => { _renderedSig = ""; _sig = ""; HookSave(AcApp.DocumentManager.MdiActiveDocument); };
            // The map is a real image while it is on. It is taken out just before a save and put back just after, so it is
            // never stored in his drawing.
            HookSave(AcApp.DocumentManager.MdiActiveDocument);
        }

        public static void Shutdown() { try { SetOn(false); } catch { } }

        // ---------- keep the map picture with the drawing ----------
        static readonly HashSet<Document> _saveHooked = new HashSet<Document>();

        /// <summary>Watches the save commands of this drawing, so the map picture follows a drawing that has just been saved
        /// under a name (it is written into the BPLUS_MAP folder next to the drawing).</summary>
        static void HookSave(Document doc)
        {
            if (doc == null) return;
            lock (_saveHooked) { if (_saveHooked.Contains(doc)) return; _saveHooked.Add(doc); }
            try
            {
                doc.CommandWillStart += OnCommandWillStart;
                doc.CommandEnded += OnCommandEnded;
                doc.CommandFailed += OnCommandEnded;
                doc.CommandCancelled += OnCommandEnded;
                Log.Write("Save commands are watched in " + doc.Name + ": the map picture stays with the drawing.");
            }
            catch (Exception e) { Log.Write("Save hooks failed: " + e.Message); }
        }

        static bool IsSaveCommand(string name)
        {
            switch ((name ?? "").Trim().TrimStart('_', '-', '.').ToUpperInvariant())
            {
                case "SAVE": case "QSAVE": case "SAVEAS": case "SAVEALL": return true;
                default: return false;
            }
        }

        static void OnCommandWillStart(object sender, Autodesk.AutoCAD.ApplicationServices.CommandEventArgs e)
        {
            // nothing to do before a save: the map is saved with the drawing on purpose
        }

        static void OnCommandEnded(object sender, Autodesk.AutoCAD.ApplicationServices.CommandEventArgs e)
        {
            // A save never redraws the map: the picture is part of the drawing and saving costs nothing.
        }

        public static CsProvider ProviderFor(Document doc) { CsProvider p; return Providers.TryGetValue(doc.Database, out p) ? p : null; }
        public static CsProvider EnsureProvider(Document doc, bool interactive)
        {
            var p = ProviderFor(doc);
            if (p == null) { p = DrawingCs.Get(doc.Database); if (p != null) Providers[doc.Database] = p; }
            if (p == null && interactive)
            {
                int epsg = CsPicker.Ask();
                if (epsg > 0)
                {
                    using (doc.LockDocument()) DrawingCs.SaveEpsg(doc.Database, epsg);
                    p = DrawingCs.Get(doc.Database); if (p != null) Providers[doc.Database] = p;
                }
            }
            return p;
        }
        public static void ForgetProvider(Document doc) { Providers.Remove(doc.Database); _renderedSig = ""; }
        public static void SetProvider(Document doc, CsProvider p) { Providers[doc.Database] = p; _renderedSig = ""; }

        /// <summary>Draws the current view again with the quality just chosen, when the map is on.</summary>
        public static void RedrawForQuality(Document doc)
        {
            if (doc == null) doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null || !On) return;
            try { DrawOnce(0); } catch (Exception e) { Log.Write("Redraw for quality: " + e.Message); }
        }

        /// <summary>The quality setting as the ribbon button shows it.</summary>
        public static string QualityLabel { get { return Ar.T("Quality: ") + Ar.T(Config.QualityName()); } }

        /// <summary>Raised when the map is turned on or off, so the ribbon's map box can show which it is.</summary>
        public static event Action<bool> OnChanged;

        public static void SetOn(bool on)
        {
            On = on; Config.Enabled = on;
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            if (!on)
            {
                if (_current != null && _current.Cts != null) _current.Cts.Cancel();
                RemoveTransient();
                ClearTileTest();
                // The picture stays in the drawing, only hidden: showing it again costs nothing and it does not move.
                try { if (!MapImages.SetVisible(doc, false)) MapImages.Hide(doc); } catch { }
            }
            else
            {
                _renderedSig = ""; _sig = ""; _transientTries = 0; _errShown = false;
                bool had = false;
                try { had = MapImages.SetVisible(doc, true); } catch { }
                if (!had) DrawOnce();
            }
            try { Ribbon.SyncUsage(); } catch { }
            try { var h = OnChanged; if (h != null) h(on); } catch { }
        }

        // Picture memory is handed to AutoCAD as a raw pointer. It is freed one update later, never in the same call that replaces or erases it.
        // Several generations of pixel buffers are kept before any is freed: the graphics system can still be drawing the
        // previous set, and freeing it underneath produces the repeating stripes that were reported.
        static readonly List<List<PlacedTile>> _grave = new List<List<PlacedTile>>();
        static void FreeLater(List<PlacedTile> tiles)
        {
            if (tiles != null && tiles.Count > 0) _grave.Add(tiles);
            while (_grave.Count > 4) { foreach (var t in _grave[0]) { try { t.Dispose(); } catch { } } _grave.RemoveAt(0); }
        }

        static void EraseMapTransient()
        {
            try
            {
                if (_drawable != null && _transientAdded)
                    TransientManager.CurrentTransientManager.EraseTransient(_drawable, new IntegerCollection());
            }
            catch (Exception e) { Log.Write("Erase transient: " + e.Message); }
            _transientAdded = false;
            if (_drawable != null) { FreeLater(new List<PlacedTile>(_drawable.Tiles)); _drawable.Tiles = new List<PlacedTile>(); _drawable = null; }
        }
        static void RemoveTransient() { EraseMapTransient(); }

        // The single-tile test draws its own transient. It used to stay on screen for ever, which is a picture of the map at a
        // far lower zoom sitting on top of the drawing. It is now removed as soon as the map draws or the test runs again.
        static MapDrawable _testTile; static bool _testTileAdded;
        static void ClearTileTest()
        {
            try
            {
                if (_testTile != null && _testTileAdded)
                    TransientManager.CurrentTransientManager.EraseTransient(_testTile, new IntegerCollection());
            }
            catch (Exception e) { Log.Write("Erase tile test: " + e.Message); }
            _testTileAdded = false;
            if (_testTile != null) { FreeLater(new List<PlacedTile>(_testTile.Tiles)); _testTile.Tiles = new List<PlacedTile>(); _testTile = null; }
        }

        // ---------- view ----------
        public static ViewInfo ReadView(Document doc, out string problem)
        {
            problem = null;
            ViewTableRecord v;
            try { v = doc.Editor.GetCurrentView(); } catch (Exception e) { problem = "Could not read the view: " + e.Message; return null; }
            if (!v.ViewDirection.IsCodirectionalTo(Vector3d.ZAxis)) { problem = "The view is not a plan view. Run PLAN, then World, to see the live map."; return null; }
            var m = Matrix3d.Rotation(-v.ViewTwist, v.ViewDirection, v.Target) * Matrix3d.Displacement(v.Target - Point3d.Origin) * Matrix3d.PlaneToWorld(v.ViewDirection);
            double cx = v.CenterPoint.X, cy = v.CenterPoint.Y, hw = v.Width / 2, hh = v.Height / 2;
            var vi = new ViewInfo { Height = v.Height, Width = v.Width };
            vi.Corners[0] = new Point3d(cx - hw, cy - hh, 0).TransformBy(m);
            vi.Corners[1] = new Point3d(cx + hw, cy - hh, 0).TransformBy(m);
            vi.Corners[2] = new Point3d(cx + hw, cy + hh, 0).TransformBy(m);
            vi.Corners[3] = new Point3d(cx - hw, cy + hh, 0).TransformBy(m);
            vi.RightDir = (vi.Corners[1] - vi.Corners[0]).GetNormal();
            try { var s = (Point2d)AcApp.GetSystemVariable("SCREENSIZE"); vi.ScreenH = (int)Math.Max(200, s.Y); } catch { vi.ScreenH = 900; }
            vi.Signature = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}|{1:F3},{2:F3}|{3:F3}|{4:F3}|{5}|{6}|{7}|{8}", doc.Name, vi.Corners[0].X, vi.Corners[0].Y, vi.Width, vi.Height, vi.RightDir.Y.ToString("F4"), Config.Kind, Config.OpacityPercent, Config.FlipRows);
            return vi;
        }

        static bool _errShown; static bool _unitNoteShown; static int _transientTries; static int _mainThreadId; static bool _imageNotice;
        /// <summary>The first tile failure of the session is worth a dialog: a console line alone is easy to miss and the map just stays empty.</summary>
        static void ShowErrorOnce(string err)
        {
            if (_errShown) return; _errShown = true;
            try { System.Windows.Forms.MessageBox.Show(err + Ar.T("\n\nThe live map is still on. Fix the cause and run BPGMAP again."), Ar.T("B+ CAD Tools - Live Map"), System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Warning); } catch { }
        }

        static void Say(string msg, bool force = false)
        {
            if (!force && (DateTime.Now - _lastMsg).TotalSeconds < 20) return;
            _lastMsg = DateTime.Now;
            try { var d = AcApp.DocumentManager.MdiActiveDocument; if (d != null) d.Editor.WriteMessage(Ar.T("\n[BPlus map] ") + msg + "\n"); } catch { }
            Log.Write(msg);
        }

        /// <summary>Draws the map once for the view as it is now. There is no automatic redraw: the map is a picture that stays
        /// where it was drawn until it is asked for again, so nothing can stack up while panning or zooming.</summary>
        public static void DrawOnce() { DrawOnce(DefaultBoost); }

        /// <summary>Draws the map for the view as it is now and leaves it in the drawing. Nothing redraws it afterwards: panning
        /// and zooming move the picture with the drawing and cost no data. "Sharper" draws the same area finer, on purpose.</summary>
        static DateTime _lastDrawAt = DateTime.MinValue;

        /// <summary>How much finer than the screen the first picture is drawn. One level is twice the screen's resolution in each
        /// direction, which keeps it sharp until the view is zoomed in to twice the scale it was drawn at; the cost is four times
        /// the tiles of a screen-resolution draw.</summary>
        public const int DefaultBoost = 1;   // kept for the draw floor; the zoom itself is now chosen by the budget

        public static void DrawOnce(int zoomBoost)
        {
            if (_busy) return;
            // A hard floor between two draws: no code path, and no drift in the view values, can turn the map into a loop that
            // keeps fetching. One draw per second and a half at most, and only when someone asked for one.
            if ((DateTime.Now - _lastDrawAt).TotalMilliseconds < 1500 && zoomBoost <= DefaultBoost) return;
            _lastDrawAt = DateTime.Now;
            try
            {
                var doc = AcApp.DocumentManager.MdiActiveDocument; if (doc == null) return;
                var prov = ProviderFor(doc) ?? EnsureProvider(doc, false);
                if (prov == null) { Say("This drawing has no coordinate system yet. Run BPGMAPCS to choose one.", true); return; }
                string problem; var vi = ReadView(doc, out problem);
                if (vi == null) { Say(problem ?? "No view.", true); return; }
                _sig = vi.Signature; _renderedSig = vi.Signature; _changedAt = DateTime.Now;
                Refresh(doc, prov, vi, zoomBoost);
            }
            catch (Exception ex) { Log.Write("Draw once: " + ex); Say("Problem while drawing the map: " + ex.Message, true); }
        }

        /// <summary>Same area, finer pictures: the deliberate quality step. Only the tiles that are not already in hand are fetched.</summary>
        public static void Sharpen() { DrawOnce(3); }

        /// <summary>Redraws one saved map at a finer zoom, in the same place. He selects the saved map and presses Raise quality.</summary>
        public static void RaiseQuality(Document doc)
        {
            if (doc == null) doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            ObjectId id = SelectedSavedMap(doc);
            if (id.IsNull)
            {
                var r = doc.Editor.GetEntity(Ar.T("\nSelect the saved map to raise its quality: "));
                if (r.Status != PromptStatus.OK) return;
                id = r.ObjectId;
            }
            RaiseQuality(doc, id);
        }

        /// <summary>The one saved map that is selected in the drawing, or ObjectId.Null.</summary>
        public static ObjectId SelectedSavedMap(Document doc)
        {
            try
            {
                if (doc == null) return ObjectId.Null;
                var sel = doc.Editor.SelectImplied();
                if (sel.Status != PromptStatus.OK || sel.Value == null || sel.Value.Count != 1) return ObjectId.Null;
                Point3d o; Vector3d u, v; string why;
                return MapImages.SavedMapExtent(doc, sel.Value[0].ObjectId, out o, out u, out v, out why) ? sel.Value[0].ObjectId : ObjectId.Null;
            }
            catch { return ObjectId.Null; }
        }

        public static void RaiseQuality(Document doc, ObjectId id)
        {
            try
            {
                if (doc == null) doc = AcApp.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                Point3d origin; Vector3d u, v; string why; int pxW, pxH;
                if (!MapImages.SavedMapExtent(doc, id, out origin, out u, out v, out why, out pxW, out pxH)) { Say(why ?? Ar.T("That is not a saved map."), true); return; }
                var prov = ProviderFor(doc) ?? EnsureProvider(doc, true);
                if (prov == null) { Say(Ar.T("This drawing has no coordinate system yet. Run BPGMAPCS to choose one."), true); return; }
                var vi = new ViewInfo { Width = u.Length, Height = v.Length };
                vi.Corners[0] = origin; vi.Corners[1] = origin + u; vi.Corners[2] = origin + u + v; vi.Corners[3] = origin + v;
                vi.RightDir = u.GetNormal();
                try { var s = (Point2d)AcApp.GetSystemVariable("SCREENSIZE"); vi.ScreenH = (int)Math.Max(200, s.Y); } catch { vi.ScreenH = 900; }
                vi.Signature = "raise|" + id.Handle + "|" + origin.X.ToString("F3") + "," + origin.Y.ToString("F3");
                // How fine the saved map already is, from its own pixels: raising must never hand back a coarser picture. The old
                // code planned from the screen height instead, so a map saved at a fine zoom was re-drawn at a coarse one and the
                // quality visibly went down.
                double lon0, lat0; prov.ToLonLat(origin.X + (u.X + v.X) / 2, origin.Y + (u.Y + v.Y) / 2, out lon0, out lat0);
                int floorZoom = 0;
                if (pxH > 0 && v.Length > 0) floorZoom = Mercator.ZoomFor(v.Length / pxH, lat0, Client.MaxZoom);
                // A picture from an earlier version, or one placed by hand, may be showing the wrong place: the build with the unit
                // fault fetched imagery for the numbers read as feet. Raising it replaces its pixels with the imagery for the ground
                // it covers now, which puts such a picture right, but that is a change he should agree to, not discover.
                if (!MapImages.MadeByThisVersion(doc, id))
                {
                    var ans = System.Windows.Forms.MessageBox.Show(
                        Ar.T("This map picture was not made by this version of the tool. Raising it replaces its pixels with the imagery for the ground it covers now, at a finer zoom. If it was showing the wrong place because of the old unit fault, this puts it right; if it was placed by hand somewhere else, the picture will show that other ground.\n\nRaise it?"),
                        Ar.T("B+ CAD Tools - raise an older map"), System.Windows.Forms.MessageBoxButtons.YesNo, System.Windows.Forms.MessageBoxIcon.Question, System.Windows.Forms.MessageBoxDefaultButton.Button2);
                    if (ans != System.Windows.Forms.DialogResult.Yes) { Say(Ar.T("Nothing was changed."), true); return; }
                }
                // The quality he picked says how much finer than what the map already has: Normal keeps it, High adds one level,
                // Very high two. It is never lowered, because a saved map must never come back coarser than it was.
                int target = floorZoom + Math.Max(0, Config.Quality - MapQuality.Normal);
                if (target > Client.MaxZoom) target = Client.MaxZoom;
                Plan plan;
                try { plan = MakePlan(prov, vi, 0, 0, target); } catch (Exception e) { Say("Could not work out the map area: " + e.Message, true); return; }
                if (floorZoom > 0 && plan.Zoom < floorZoom)
                {
                    Say(Ar.T("That saved map is already at the finest zoom this area can be captured at (") + Mercator.MetresPerPixel(lat0, floorZoom).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + Ar.T(" m per pixel). Nothing was changed."), true);
                    return;
                }
                Say(Ar.T("Redrawing that saved map at the finest zoom the data allowance allows..."), true);
                Task.Run(async () =>
                {
                    Fetched f;
                    try { f = await BuildImageAsync(plan, CancellationToken.None, z => MakePlan(prov, vi, 0, z, Math.Min(z, floorZoom))).ConfigureAwait(false); }
                    catch (Exception e) { f = new Fetched { Error = e.Message }; }
                    var got = f; var used = f.Plan ?? plan;
                    _ui.Post(_ => FinishRaise(doc, used, got, id, floorZoom), null);
                });
            }
            catch (Exception e) { Say("Could not redraw that map: " + e.Message, true); }
        }

        static void FinishRaise(Document doc, Plan plan, Fetched f, ObjectId id, int floorZoom)
        {
            try
            {
                if (f == null || f.Image == null) { Say(f != null && !string.IsNullOrEmpty(f.Error) ? f.Error : Ar.T("Nothing came back, so the saved map was not changed."), true); return; }
                // Whatever went wrong, a raise never leaves a coarser map than the one that was there.
                if (floorZoom > 0 && plan.Zoom < floorZoom) { Say(Ar.T("Esri has no finer pictures here, so the saved map was left exactly as it is."), true); return; }
                byte[] png = MapImages.EncodePng(new PreparedTile { Pixels = f.Image, Width = plan.ImageWidth, Height = plan.ImageHeight }, AttributionLine());
                bool ok = MapImages.ReplaceSavedMap(doc, id, png, plan.ImageOrigin, plan.ImageU, plan.ImageV);
                string res = "0.00";
                try { double lo2, la2; var pr = ProviderFor(doc); if (pr != null) { pr.ToLonLat(plan.ImageOrigin.X, plan.ImageOrigin.Y, out lo2, out la2); res = Mercator.MetresPerPixel(la2, plan.Zoom).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); } } catch { }
                Say(ok ? Ar.T("That saved map is redrawn at zoom ") + plan.Zoom + Ar.T(" (") + res + Ar.T(" m per pixel) and put back in its place.") : (MapImages.LastProblem ?? Ar.T("The saved map could not be replaced.")), true);
                try { doc.Editor.Regen(); doc.Editor.UpdateScreen(); } catch { }
            }
            catch (Exception e) { Say("Could not redraw that map: " + e.Message, true); }
        }

        /// <summary>Captures exactly the area he picks, at the finest zoom that fits the picture limits, whatever the screen happens
        /// to show. The area is picked by two corners or by a closed polyline, the cost is shown before anything is downloaded,
        /// and the picture is cut to the area itself, not to the tile grid that covers it.</summary>
        public static void CaptureArea(Document doc) { CaptureArea(doc, 0); }

        /// <summary>mode 0 asks what to do with the area, 1 downloads a new picture of it, 2 cuts the map already in the drawing
        /// down to it. One tool for both, because a kept map and a cut map are now the same thing in the drawing.</summary>
        public static void CaptureArea(Document doc, int mode)
        {
            try
            {
                if (doc == null) doc = AcApp.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                var ed = doc.Editor;
                var prov = ProviderFor(doc) ?? EnsureProvider(doc, true);
                if (prov == null) { Say(Ar.T("This drawing has no coordinate system yet. Run BPGMAPCS to choose one."), true); return; }
                if (Config.UseEsri && string.IsNullOrEmpty(KeyStore.GetEsri())) { Say(Ar.T("No Esri key is saved yet. Run BPGMAPSET and paste your Esri key."), true); return; }

                Point3d a, b;
                var po = new PromptPointOptions(Ar.T("\nFirst corner of the area to capture (or type P for a closed polyline, or press Enter for the view you are looking at): "));
                po.Keywords.Add("Polyline"); po.Keywords.Add("P"); po.AllowNone = true;
                var r1 = ed.GetPoint(po);
                if (r1.Status == PromptStatus.None)
                {
                    string vp; var vv = ReadView(doc, out vp);
                    if (vv == null) { Say(vp ?? Ar.T("No view."), true); return; }
                    double vx0 = double.MaxValue, vy0 = double.MaxValue, vx1 = double.MinValue, vy1 = double.MinValue;
                    foreach (var q in vv.Corners) { vx0 = Math.Min(vx0, q.X); vy0 = Math.Min(vy0, q.Y); vx1 = Math.Max(vx1, q.X); vy1 = Math.Max(vy1, q.Y); }
                    a = new Point3d(vx0, vy0, 0); b = new Point3d(vx1, vy1, 0);
                }
                else if (r1.Status == PromptStatus.Keyword)
                {
                    var sel = Sel.Get(ed, new PromptSelectionOptions { MessageForAdding = Ar.T("\nSelect the closed polyline that limits the area: ") }, "LWPOLYLINE,POLYLINE");
                    if (sel.Status != PromptStatus.OK || sel.Value.Count == 0) return;
                    double mx0 = double.MaxValue, my0 = double.MaxValue, mx1 = double.MinValue, my1 = double.MinValue;
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        var e = (Entity)tr.GetObject(sel.Value.Ids[0], OpenMode.ForRead);
                        var ex = e.GeometricExtents;
                        mx0 = ex.MinPoint.X; my0 = ex.MinPoint.Y; mx1 = ex.MaxPoint.X; my1 = ex.MaxPoint.Y;
                        tr.Commit();
                    }
                    a = new Point3d(mx0, my0, 0); b = new Point3d(mx1, my1, 0);
                }
                else if (r1.Status == PromptStatus.OK)
                {
                    var r2 = ed.GetCorner(new PromptCornerOptions(Ar.T("\nOpposite corner: "), r1.Value));
                    if (r2.Status != PromptStatus.OK) return;
                    a = r1.Value; b = r2.Value;
                }
                else return;

                double x0 = Math.Min(a.X, b.X), x1 = Math.Max(a.X, b.X), y0 = Math.Min(a.Y, b.Y), y1 = Math.Max(a.Y, b.Y);
                if (x1 - x0 < 1e-6 || y1 - y0 < 1e-6) { Say(Ar.T("That area has no size, so nothing was captured."), true); return; }

                if (mode == 0) mode = MapImages.HasPicture(doc) ? AreaCaptureUi.Ask() : 1;
                if (mode == 0) { Say(Ar.T("Nothing was captured."), true); return; }
                if (mode == 2) { TrimToArea(doc, new Point3d(x0, y0, 0), new Point3d(x1, y1, 0)); return; }

                var vi = new ViewInfo { Width = x1 - x0, Height = y1 - y0, ScreenH = 1000 };
                vi.Corners[0] = new Point3d(x0, y0, 0); vi.Corners[1] = new Point3d(x1, y0, 0);
                vi.Corners[2] = new Point3d(x1, y1, 0); vi.Corners[3] = new Point3d(x0, y1, 0);
                vi.RightDir = Vector3d.XAxis;
                vi.Signature = "area|" + x0.ToString("F3") + "," + y0.ToString("F3") + "|" + x1.ToString("F3") + "," + y1.ToString("F3");

                double west = 999, east = -999, south = 999, north = -999;
                foreach (var q in vi.Corners)
                {
                    double lo, la; prov.ToLonLat(q.X, q.Y, out lo, out la);
                    west = Math.Min(west, lo); east = Math.Max(east, lo); south = Math.Min(south, la); north = Math.Max(north, la);
                }
                double cLon = (west + east) / 2, cLat = (south + north) / 2;

                // The finest zoom whose picture can actually be built for this area: at most 400 tiles and at most 8192 px a side.
                int zoom = Client.MaxZoom, nx = 1, ny = 1;
                for (; zoom > 1; zoom--)
                {
                    TileSpan(west, south, east, north, zoom, out nx, out ny);
                    if ((long)nx * ny <= 400 && (long)nx * TileComposite.TilePixels <= 8192 && (long)ny * TileComposite.TilePixels <= 8192) break;
                }
                long tiles = (long)nx * ny;
                double mpp = Mercator.MetresPerPixel(cLat, zoom);
                int pxW = nx * TileComposite.TilePixels, pxH = ny * TileComposite.TilePixels;
                double estMb = tiles * 20.0 / 1024.0;

                if (AreaCaptureUi.Show(x1 - x0, y1 - y0, zoom, mpp, pxW, pxH, tiles, estMb, Usage.MegabytesThisMonth, Config.CapMb) <= 0)
                { Say(Ar.T("Nothing was captured."), true); return; }

                Plan plan;
                try { plan = MakePlan(prov, vi, 0, zoom, zoom); } catch (Exception e) { Say("Could not work out the map area: " + e.Message, true); return; }
                Say(Ar.T("Capturing the area at zoom ") + plan.Zoom + Ar.T(", ") + Mercator.MetresPerPixel(cLat, plan.Zoom).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + Ar.T(" m per pixel..."), true);
                Task.Run(async () =>
                {
                    Fetched f;
                    try { f = await BuildImageAsync(plan, CancellationToken.None, z => MakePlan(prov, vi, 0, z, z)).ConfigureAwait(false); }
                    catch (Exception e) { f = new Fetched { Error = e.Message }; }
                    var got = f; var used = f.Plan ?? plan;
                    _ui.Post(_ => FinishAreaCapture(doc, used, got, x0, y0, x1, y1), null);
                });
            }
            catch (Exception e) { Say("Could not capture that area: " + e.Message, true); }
        }

        static void FinishAreaCapture(Document doc, Plan plan, Fetched f, double x0, double y0, double x1, double y1)
        {
            try
            {
                if (f == null || f.Image == null)
                {
                    Say(f != null && !string.IsNullOrEmpty(f.Error) ? f.Error : Ar.T("Nothing to capture: no map picture came back."), true);
                    return;
                }
                int w = plan.ImageWidth, h = plan.ImageHeight;
                double uw = plan.ImageU.Length, vh = plan.ImageV.Length;
                if (w <= 0 || h <= 0 || uw <= 0 || vh <= 0) { Say(Ar.T("The picture came back without a size, so nothing was captured."), true); return; }
                int cx0 = (int)Math.Round((x0 - plan.ImageOrigin.X) / uw * w);
                int cx1 = (int)Math.Round((x1 - plan.ImageOrigin.X) / uw * w);
                int rowBottom = (int)Math.Round((y0 - plan.ImageOrigin.Y) / vh * h);
                int rowTop = (int)Math.Round((y1 - plan.ImageOrigin.Y) / vh * h);
                // Row 0 of the picture is the north edge, so a drawing Y counts down from the top.
                int cy0 = Math.Max(0, h - rowTop), cy1 = Math.Min(h, h - rowBottom);
                cx0 = Math.Max(0, cx0); cx1 = Math.Min(w, cx1);
                if (cx1 - cx0 < 8 || cy1 - cy0 < 8) { Say(Ar.T("That area is too small to capture at this zoom."), true); return; }
                byte[] crop = TileComposite.Crop(f.Image, w, h, cx0, cy0, cx1 - cx0, cy1 - cy0);
                if (crop == null) { Say(Ar.T("The picture could not be cut to that area, so nothing was captured."), true); return; }
                byte[] png = MapImages.EncodePng(new PreparedTile { Pixels = crop, Width = cx1 - cx0, Height = cy1 - cy0 }, AttributionLine());
                bool ok = MapImages.AddCapture(doc, png, new Point3d(x0, y0, 0), new Vector3d(x1 - x0, 0, 0), new Vector3d(0, y1 - y0, 0));
                if (ok) Say(Ar.T("Map ") + MapImages.LastCaptureNumber + Ar.T(" is the area you picked, at zoom ") + plan.Zoom + Ar.T(", ") + (cx1 - cx0) + " x " + (cy1 - cy0) + Ar.T(" pixels, saved beside the drawing in ") + MapImages.LastCaptureFile + Ar.T(". It opens without internet and it plots."), true);
                else Say(MapImages.LastProblem ?? Ar.T("The map could not be captured."), true);
                if (doc != null) { try { doc.Editor.Regen(); doc.Editor.UpdateScreen(); } catch { } }
            }
            catch (Exception e) { Say("Could not capture that area: " + e.Message, true); }
        }

        /// <summary>What Crop did before, kept inside the one tool: cut the map already in the drawing down to the picked area, with
        /// no download at all, and either keep the rest as a saved map or delete it.</summary>
        static void TrimToArea(Document doc, Point3d a, Point3d b)
        {
            try
            {
                if (!MapImages.HasPicture(doc)) { Say(Ar.T("There is no map in this drawing to cut. Choose Download to capture this area instead."), true); return; }
                bool keep = true;
                string mode = Config.CropRest;
                if (mode == "delete") keep = false;
                else if (mode == "keep") keep = true;
                else
                {
                    var q = System.Windows.Forms.MessageBox.Show(
                        Ar.T("The rest of the map: keep it or delete it?\n\nYes: keep it as a saved map beside the drawing.\nNo: delete it, so only the part you picked stays in the drawing."),
                        Ar.T("B+ CAD Tools - live map"), System.Windows.Forms.MessageBoxButtons.YesNo, System.Windows.Forms.MessageBoxIcon.Question, System.Windows.Forms.MessageBoxDefaultButton.Button1);
                    keep = q == System.Windows.Forms.DialogResult.Yes;
                }
                bool ok = MapImages.Crop(doc, a, b, keep, AttributionLine());
                Say(ok
                    ? (keep
                        ? Ar.T("The map is cut down to the part you picked, and the whole map was kept as saved map ") + MapImages.LastCaptureNumber + Ar.T(" beside the drawing.")
                        : Ar.T("The map is cut down to the part you picked. The rest was deleted."))
                    : (MapImages.LastProblem ?? Ar.T("The map could not be cut.")), true);
                try { doc.Editor.Regen(); doc.Editor.UpdateScreen(); } catch { }
            }
            catch (Exception e) { Say("Could not cut the map: " + e.Message, true); }
        }

        /// <summary>Cuts the map down to a part he picks, and asks what to do with the rest. The question is skipped when the
        /// choice is set in Settings.</summary>
        public static void CropMap(Document doc)
        {
            try
            {
                if (doc == null) doc = AcApp.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                if (!MapImages.HasPicture(doc)) { Say(Ar.T("There is no map in this drawing to cut. Draw one first with Create."), true); return; }
                var ed = doc.Editor;
                var r1 = ed.GetPoint(new PromptPointOptions(Ar.T("\nPick the first corner of the part of the map to keep: ")));
                if (r1.Status != PromptStatus.OK) return;
                var r2 = ed.GetCorner(new PromptCornerOptions(Ar.T("\nPick the opposite corner: "), r1.Value));
                if (r2.Status != PromptStatus.OK) return;
                bool keep = true;
                string mode = Config.CropRest;
                if (mode == "delete") keep = false;
                else if (mode == "keep") keep = true;
                else
                {
                    var q = System.Windows.Forms.MessageBox.Show(
                        Ar.T("The rest of the map: keep it or delete it?\n\nYes: keep it as a saved map beside the drawing.\nNo: delete it, so only the part you picked stays in the drawing."),
                        Ar.T("B+ CAD Tools - live map"), System.Windows.Forms.MessageBoxButtons.YesNo, System.Windows.Forms.MessageBoxIcon.Question, System.Windows.Forms.MessageBoxDefaultButton.Button1);
                    keep = q == System.Windows.Forms.DialogResult.Yes;
                }
                bool ok = MapImages.Crop(doc, r1.Value, r2.Value, keep, AttributionLine());
                Say(ok
                    ? (keep
                        ? Ar.T("The map is cut down to the part you picked, and the whole map was kept as saved map ") + MapImages.LastCaptureNumber + Ar.T(" beside the drawing.")
                        : Ar.T("The map is cut down to the part you picked. The rest was deleted."))
                    : (MapImages.LastProblem ?? Ar.T("The map could not be cut.")), true);
                try { ed.Regen(); ed.UpdateScreen(); } catch { }
            }
            catch (Exception e) { Say("Could not cut the map: " + e.Message, true); }
        }

        /// <summary>Draws the map again for the current view. Used by BPGMAPREFRESH and after a save. When a map is already in
        /// the drawing it asks whether to keep it first: kept maps are numbered and stay beside the drawing, so a new area never
        /// takes the place of the one before it.</summary>
        public static void RefreshNow(bool askKeep = false)
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            if (askKeep && doc != null && MapImages.HasPicture(doc))
            {
                var r = System.Windows.Forms.MessageBox.Show(
                    Ar.T("Keep the map that is in the drawing now?\n\nYes: keep it as a saved map beside the drawing and draw a new one.\nNo: delete it and draw a new one.\nCancel: do nothing."),
                    Ar.T("B+ CAD Tools - live map"), System.Windows.Forms.MessageBoxButtons.YesNoCancel, System.Windows.Forms.MessageBoxIcon.Question, System.Windows.Forms.MessageBoxDefaultButton.Button1);
                if (r == System.Windows.Forms.DialogResult.Cancel) return;
                if (r == System.Windows.Forms.DialogResult.Yes)
                {
                    int n = MapImages.KeepCurrent(doc);
                    Say(n > 0
                        ? Ar.T("Map ") + n + Ar.T(" is saved beside the drawing in ") + MapImages.LastCaptureFile + Ar.T(". The new one is drawn now.")
                        : (MapImages.LastProblem ?? Ar.T("There was nothing to keep, so the new map simply replaces it.")), true);
                }
            }
            _renderedSig = ""; _sig = "";
            DrawOnce();
        }

        // ---------- plan (UI thread) ----------
        static Plan MakePlan(CsProvider prov, ViewInfo vi) { return MakePlan(prov, vi, 0); }
        static Plan MakePlan(CsProvider prov, ViewInfo vi, int zoomBoost) { return MakePlan(prov, vi, zoomBoost, 0); }
        static Plan MakePlan(CsProvider prov, ViewInfo vi, int zoomBoost, int maxZoom) { return MakePlan(prov, vi, zoomBoost, maxZoom, 0); }

        /// <summary>maxZoom above zero caps the zoom below the source's own top zoom: used when the source has no pictures
        /// at the top zoom over this area, so the same view is drawn one level lower instead of coming back empty.</summary>
        /// <summary>minZoom is a floor the picture must not fall below: raising a saved map must never hand back a coarser picture
        /// than the one already in the drawing. TileComposite cannot build a picture over 8192 px, so the zoom is also lowered
        /// until the picture fits instead of coming back empty.</summary>
        static Plan MakePlan(CsProvider prov, ViewInfo vi, int zoomBoost, int maxZoom, int minZoom)
        {
            int top = maxZoom > 0 ? Math.Min(maxZoom, Client.MaxZoom) : Client.MaxZoom;
            var p = new Plan { Kind = Config.Kind, Opacity = Config.OpacityPercent, Flip = Config.FlipRows, View = vi };
            double minLon = 999, maxLon = -999, minLat = 999, maxLat = -999;
            var pts = new List<Point3d>(vi.Corners);
            pts.Add(Mid(vi.Corners[0], vi.Corners[1])); pts.Add(Mid(vi.Corners[1], vi.Corners[2])); pts.Add(Mid(vi.Corners[2], vi.Corners[3])); pts.Add(Mid(vi.Corners[3], vi.Corners[0]));
            foreach (var q in pts)
            {
                double lon, lat; prov.ToLonLat(q.X, q.Y, out lon, out lat);
                minLon = Math.Min(minLon, lon); maxLon = Math.Max(maxLon, lon); minLat = Math.Min(minLat, lat); maxLat = Math.Max(maxLat, lat);
            }
            double padX = (maxLon - minLon) * 0.03, padY = (maxLat - minLat) * 0.03;
            p.West = minLon - padX; p.East = maxLon + padX; p.South = minLat - padY; p.North = maxLat + padY;
            double cLat = (minLat + maxLat) / 2;
            double groundH = Haversine(Mid2(vi.Corners[0], vi.Corners[1]), Mid2(vi.Corners[3], vi.Corners[2]), prov);
            double mpp = groundH / vi.ScreenH;
            // The quality he picked is applied here, on the first draw: a higher setting starts one or two levels finer and is
            // allowed more tiles, so High gives a high-quality map without a second Raise quality step.
            int qual = Config.Quality;
            int zoom = MapQuality.ZoomFor(mpp, cLat, top, qual, zoomBoost);
            if (minZoom > 0 && zoom < minZoom) zoom = Math.Min(minZoom, top);
            int budget = MapQuality.TileBudget(qual, zoomBoost);
            // As sharp as the data budget allows, up to the finest picture the source has: a small working view reaches the
            // source's top zoom instead of stopping at the screen's resolution.
            for (; ; )
            {
                if (zoom >= top) break;
                if (TileCount(p.West, p.South, p.East, p.North, zoom + 1) > budget) break;
                zoom++;
            }
            if (zoom > top) zoom = top;
            p.Tiles = Mercator.Cover(p.West, p.South, p.East, p.North, ref zoom, budget);
            if (minZoom > 0 && zoom < Math.Min(minZoom, top))
            {
                // The floor matters more than the tile budget: the picture must not come back coarser than the one already there.
                zoom = Math.Min(minZoom, top);
                p.Tiles = Mercator.Cover(p.West, p.South, p.East, p.North, ref zoom, Math.Max(budget, 2000));
            }
            // A picture wider or taller than this cannot be composed at all, so step down until it can.
            for (int guard = 0; guard < 8 && zoom > 1; guard++)
            {
                int nx, ny; TileSpan(p.West, p.South, p.East, p.North, zoom, out nx, out ny);
                if ((long)nx * TileComposite.TilePixels <= 8192 && (long)ny * TileComposite.TilePixels <= 8192) break;
                zoom--;
                p.Tiles = Mercator.Cover(p.West, p.South, p.East, p.North, ref zoom, Math.Max(budget, 2000));
            }
            p.Zoom = zoom;
            int gx0 = int.MaxValue, gy0 = int.MaxValue, gx1 = int.MinValue, gy1 = int.MinValue;
            double ux0 = double.MaxValue, uy0 = double.MaxValue, ux1 = double.MinValue, uy1 = double.MinValue;
            foreach (var t in p.Tiles)
            {
                double w = Mercator.TileLon(t.X, t.Z), e2 = Mercator.TileLon(t.X + 1, t.Z), n = Mercator.TileLat(t.Y, t.Z), s = Mercator.TileLat(t.Y + 1, t.Z);
                double x0, y0, x1, y1, x2, y2, x3, y3;
                prov.FromLonLat(w, s, out x0, out y0); prov.FromLonLat(e2, s, out x1, out y1);
                prov.FromLonLat(w, n, out x2, out y2); prov.FromLonLat(e2, n, out x3, out y3);
                double minX = Math.Min(Math.Min(x0, x1), Math.Min(x2, x3)), maxX = Math.Max(Math.Max(x0, x1), Math.Max(x2, x3));
                double minY = Math.Min(Math.Min(y0, y1), Math.Min(y2, y3)), maxY = Math.Max(Math.Max(y0, y1), Math.Max(y2, y3));
                p.Place[t] = Tuple.Create(new Point3d(minX, minY, 0), new Vector3d(maxX - minX, 0, 0), new Vector3d(0, maxY - minY, 0));
                gx0 = Math.Min(gx0, t.X); gx1 = Math.Max(gx1, t.X); gy0 = Math.Min(gy0, t.Y); gy1 = Math.Max(gy1, t.Y);
                ux0 = Math.Min(ux0, minX); uy0 = Math.Min(uy0, minY); ux1 = Math.Max(ux1, maxX); uy1 = Math.Max(uy1, maxY);
            }
            if (p.Tiles.Count > 0)
            {
                p.GridX0 = gx0; p.GridY0 = gy0; p.GridX1 = gx1; p.GridY1 = gy1;
                p.ImageWidth = (gx1 - gx0 + 1) * TileComposite.TilePixels;
                p.ImageHeight = (gy1 - gy0 + 1) * TileComposite.TilePixels;
                var up = new Vector3d(-vi.RightDir.Y, vi.RightDir.X, 0);
                // The picture starts at the south-west corner of the south-west tile and is measured along the view's own
                // right and up directions, so a twisted view rotates the whole picture instead of shearing it.
                p.ImageOrigin = p.Place[p.Tiles[0]].Item1;
                foreach (var t in p.Tiles) { var pl = p.Place[t]; var o = pl.Item1; var uu = pl.Item2; var vv = pl.Item3; p.ImageOrigin = new Point3d(Math.Min(p.ImageOrigin.X, o.X), Math.Min(p.ImageOrigin.Y, o.Y), 0); }
                double wMax = 0, hMax = 0;
                foreach (var t in p.Tiles)
                {
                    var pl = p.Place[t]; var o = pl.Item1; var uu = pl.Item2; var vv = pl.Item3;
                    for (int c = 0; c < 4; c++)
                    {
                        var corner = o + (c == 1 || c == 2 ? uu : new Vector3d()) + (c >= 2 ? vv : new Vector3d());
                        var d = corner - p.ImageOrigin;
                        wMax = Math.Max(wMax, d.DotProduct(vi.RightDir));
                        hMax = Math.Max(hMax, d.DotProduct(up));
                    }
                }
                p.ImageU = vi.RightDir * wMax;
                p.ImageV = up * hMax;
            }
            return p;
        }

        /// <summary>Tiles across and down at a zoom, without building the list.</summary>
        static void TileSpan(double west, double south, double east, double north, int z, out int nx, out int ny)
        {
            nx = ny = 0;
            try
            {
                int x0 = (int)Math.Floor(Mercator.TileXf(west, z)), x1 = (int)Math.Floor(Mercator.TileXf(east, z));
                int y0 = (int)Math.Floor(Mercator.TileYf(north, z)), y1 = (int)Math.Floor(Mercator.TileYf(south, z));
                nx = Math.Max(1, x1 - x0 + 1); ny = Math.Max(1, y1 - y0 + 1);
            }
            catch { nx = ny = 1; }
        }

        /// <summary>How many tiles a zoom level would need for this box, without building the list.</summary>
        static int TileCount(double west, double south, double east, double north, int z)
        {
            try
            {
                int x0 = (int)Math.Floor(Mercator.TileXf(west, z)), x1 = (int)Math.Floor(Mercator.TileXf(east, z));
                int y0 = (int)Math.Floor(Mercator.TileYf(north, z)), y1 = (int)Math.Floor(Mercator.TileYf(south, z));
                long n = (long)(x1 - x0 + 1) * (y1 - y0 + 1);
                return n > 100000 ? 100000 : (int)n;
            }
            catch { return int.MaxValue; }
        }

        static Point3d Mid(Point3d a, Point3d b) { return new Point3d((a.X + b.X) / 2, (a.Y + b.Y) / 2, 0); }
        static Point3d Mid2(Point3d a, Point3d b) { return Mid(a, b); }
        static double Haversine(Point3d a, Point3d b, CsProvider prov)
        {
            double lo1, la1, lo2, la2; prov.ToLonLat(a.X, a.Y, out lo1, out la1); prov.ToLonLat(b.X, b.Y, out lo2, out la2);
            double R = 6371008.8, dLa = (la2 - la1) * Math.PI / 180, dLo = (lo2 - lo1) * Math.PI / 180;
            double h = Math.Sin(dLa / 2) * Math.Sin(dLa / 2) + Math.Cos(la1 * Math.PI / 180) * Math.Cos(la2 * Math.PI / 180) * Math.Sin(dLo / 2) * Math.Sin(dLo / 2);
            return 2 * R * Math.Asin(Math.Min(1, Math.Sqrt(h)));
        }

        static void Refresh(Document doc, CsProvider prov, ViewInfo vi) { Refresh(doc, prov, vi, 0); }

        static void Refresh(Document doc, CsProvider prov, ViewInfo vi, int zoomBoost)
        {
            Plan plan;
            try { plan = MakePlan(prov, vi, zoomBoost); } catch (Exception e) { Say("Could not work out the map area: " + e.Message, true); return; }
            if (Usage.MegabytesThisMonth >= Config.CapMb)
            {
                Say(Ar.T("The map has used its monthly data allowance (") + Usage.MegabytesThisMonth + " MB of " + Config.CapMb + Ar.T(" MB). It will not fetch more this month. You can raise the allowance in BPGMAPSET, or keep what is already captured in the drawing."), true);
                On = false; Config.Enabled = false; RemoveTransient();
                return;
            }
            if (Config.UseEsri && string.IsNullOrEmpty(KeyStore.GetEsri())) { Say(Ar.T("No Esri key is saved yet. Run BPGMAPSET and paste your Esri key."), true); try { System.Windows.Forms.MessageBox.Show(Ar.T("No Esri key is saved, so the live map was turned off. Open Settings > Live map source and key and paste your Esri key."), Ar.T("B+ CAD Tools - Live Map")); } catch { } On = false; Config.Enabled = false; RemoveTransient(); return; }
            if (!Config.UseEsri && Config.UseOwnKey && string.IsNullOrEmpty(KeyStore.Get())) { Say(Ar.T("No Google API key is saved yet. Run BPGMAPSET and paste your key."), true); try { System.Windows.Forms.MessageBox.Show(Ar.T("No Google key is saved, so the live map was turned off. Open Settings > Live Map settings and Google key and paste your key."), Ar.T("B+ CAD Tools - Live Map")); } catch { } On = false; Config.Enabled = false; RemoveTransient(); return; }
            if (_current != null && _current.Cts != null) _current.Cts.Cancel();
            plan.Cts = new CancellationTokenSource(); _current = plan; _busy = true;
            if (!Config.UseEsri && !_warned && Usage.ThisMonth >= Config.WarnAt) { _warned = true; Say("Google tile requests this month: " + Usage.ThisMonth + " (your warning level is " + Config.WarnAt + ").", true); }
            var ct = plan.Cts.Token;
            Task.Run(async () =>
            {
                Fetched f;
                try { f = await BuildImageAsync(plan, ct, z => MakePlan(prov, vi, zoomBoost, z)).ConfigureAwait(false); }
                catch (OperationCanceledException) { _ui.Post(_ => { _busy = false; }, null); return; }
                catch (Exception e) { f = new Fetched { Error = e.Message }; }
                var got = f; var used = f.Plan ?? plan;
                _ui.Post(_ => { _busy = false; if (!ct.IsCancellationRequested) Apply(used, got.Image, got.Error, got.OriginalZoom); }, null);
            });
        }

        /// <summary>One view fetched, decoded and joined into a single picture. Runs on a background thread; the drawing thread
        /// only hands the finished picture to AutoCAD.</summary>
        sealed class Fetched { public byte[] Image; public string Error; public int Tiles, Downloaded, FromCache, FromCoarser, Missing; public Plan Plan; public int OriginalZoom; }

        static async Task<Fetched> BuildImageAsync(Plan plan, CancellationToken ct)
        {
            return await BuildImageAsync(plan, ct, null).ConfigureAwait(false);
        }

        /// <summary>Builds the picture. When every tile at the chosen zoom comes back as "no picture here" (404), the same view
        /// is planned one zoom lower and tried again, so a place the imagery does not cover at the top zoom still gets a map
        /// instead of an error.</summary>
        static async Task<Fetched> BuildImageAsync(Plan plan, CancellationToken ct, Func<int, Plan> replan)
        {
            int orig = plan.Zoom;
            for (int attempt = 0; ; attempt++)
            {
                var f = await BuildOnceAsync(plan, ct).ConfigureAwait(false);
                f.Plan = plan; f.OriginalZoom = orig;
                if (f.Image != null) return f;
                if (replan == null || attempt >= 3 || plan.Zoom <= 14 || f.Missing == 0) return f;
                Plan lower;
                try { lower = replan(plan.Zoom - 1); } catch { return f; }
                if (lower == null || lower.Tiles.Count == 0 || lower.Zoom >= plan.Zoom) return f;
                Log.Write("No pictures at zoom " + plan.Zoom + " here (404); trying zoom " + lower.Zoom + ".");
                plan = lower;
            }
        }

        static async Task<Fetched> BuildOnceAsync(Plan plan, CancellationToken ct)
        {
            var f = new Fetched();
            var prepared = new Dictionary<TileId, PreparedTile>();

            // What is already in hand costs nothing: a tile fetched for an earlier view is reused as it is, and a tile that has
            // never been fetched is stood in for by the quarter of the coarser tile that covers it. Only what is left over is
            // requested, which is what keeps a zoom from costing a whole new set of pictures.
            var toFetch = new List<TileId>();
            foreach (var t in plan.Tiles)
            {
                if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
                byte[] cached;
                if (Cache.TryGetAny(TileKeys.For(plan.Kind, t), out cached))
                {
                    try { prepared[t] = PlacedTile.Prepare(cached, null, plan.Opacity, false); f.FromCache++; continue; }
                    catch (Exception e) { Log.Write("Cached tile " + t + ": " + e.Message); }
                }
                // The finer tile is always asked for. Standing in a cached coarser tile here (which this code used to do) meant a
                // raised zoom was drawn as an upscale of the level below and never fetched its own pictures, so raising the
                // quality made the map blurrier. The coarser stand-in is now used only after a tile has actually failed.
                toFetch.Add(t);
            }

            if (toFetch.Count > 0)
            {
                var got = new Dictionary<TileId, byte[]>(); var overlays = new Dictionary<TileId, byte[]>();
                try
                {
                    await Client.UpdateViewportAsync(plan.Kind, plan.Zoom, plan.South, plan.West, plan.North, plan.East, ct).ConfigureAwait(false);
                    var sem = new SemaphoreSlim(10);
                    var tasks = toFetch.Select(async t =>
                    {
                        await sem.WaitAsync(ct).ConfigureAwait(false);
                        try
                        {
                            var r = await Client.GetTileAsync(plan.Kind, t, ct).ConfigureAwait(false);
                            if (r.Data != null) lock (got) got[t] = r.Data;
                            else
                            {
                                lock (got) { if (r.Missing) f.Missing++; }
                                if (f.Error == null) f.Error = r.Error;
                            }
                            if (r.Overlay != null) lock (overlays) overlays[t] = r.Overlay;
                        }
                        finally { sem.Release(); }
                    }).ToArray();
                    await Task.WhenAll(tasks).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception e) { f.Error = e.Message; }

                // A tile the source does not have at this zoom is filled from the quarter of the coarser tile that covers it.
                if (f.Missing > 0)
                {
                    var parents = new Dictionary<TileId, TileId>();
                    foreach (var t in toFetch)
                    {
                        if (got.ContainsKey(t)) continue;
                        var parent = TileKeys.Parent(t);
                        if (parent.Z >= 1) parents[t] = parent;
                    }
                    foreach (var pair in parents)
                    {
                        try
                        {
                            if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
                            var pr = await Client.GetTileAsync(plan.Kind, pair.Value, ct).ConfigureAwait(false);
                            if (pr.Data == null) continue;
                            var pp = PlacedTile.Prepare(pr.Data, null, plan.Opacity, false);
                            byte[] q = TileResample.Quadrant(pp.Pixels, pp.Width, pp.Height, TileKeys.Quadrant(pair.Key), pp.Width, pp.Height);
                            if (q != null) { prepared[pair.Key] = new PreparedTile { Pixels = q, Width = pp.Width, Height = pp.Height }; f.FromCoarser++; }
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception e) { Log.Write("Coarser stand-in for " + pair.Key + ": " + e.Message); }
                    }
                }
                foreach (var pair in got)
                {
                    if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
                    byte[] overlay; overlays.TryGetValue(pair.Key, out overlay);
                    try { prepared[pair.Key] = PlacedTile.Prepare(pair.Value, overlay, plan.Opacity, false); }
                    catch (Exception e) { Log.Write("Tile " + pair.Key + " could not be decoded: " + e.Message); }
                }
            }

            f.Tiles = prepared.Count;
            f.Downloaded = toFetch.Count;
            LastCost = "tiles " + prepared.Count + " (downloaded " + f.Downloaded + ", reused " + f.FromCache + ", stood in by coarser " + f.FromCoarser + "), map data this month " + Usage.MegabytesThisMonth + " of " + Config.CapMb + " MB";
            if (prepared.Count > 0 && plan.ImageWidth > 0 && plan.ImageHeight > 0)
            {
                // Row 0 of the picture is the northern edge, because the picture is written to a file and AutoCAD draws an image
                // file upright. Stacking the tiles from the bottom row instead put every row where another row belonged: that is
                // what the bands were.
                var patches = new List<TilePatch>();
                int cell = 0;
                foreach (var pair in prepared) if (pair.Value.Width > cell) cell = pair.Value.Width;   // 256 normally, never assumed
                if (cell <= 0) cell = TileComposite.TilePixels;
                foreach (var pair in prepared)
                {
                    var t = pair.Key;
                    patches.Add(new TilePatch
                    {
                        Dx = (t.X - plan.GridX0) * cell,
                        Dy = (t.Y - plan.GridY0) * cell,
                        Pixels = pair.Value.Pixels, Width = pair.Value.Width, Height = pair.Value.Height
                    });
                }
                f.Image = TileComposite.Compose(plan.ImageWidth, plan.ImageHeight, patches);
            }
            return f;
        }

        /// <summary>Fixes the map view that is on screen into the drawing as a picture beside the drawing: it opens without
        /// internet and it plots, because it sits on its own plotting layer and nothing removes it.</summary>
        public static void Capture(Document doc)
        {
            try
            {
                if (doc == null) doc = AcApp.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                string problem; var vi = ReadView(doc, out problem);
                if (vi == null) { Say(problem ?? "No view.", true); return; }
                var prov = ProviderFor(doc) ?? EnsureProvider(doc, true);
                if (prov == null) { Say(Ar.T("This drawing has no coordinate system yet. Run BPGMAPCS to choose one."), true); return; }
                if (Config.UseEsri && string.IsNullOrEmpty(KeyStore.GetEsri())) { Say(Ar.T("No Esri key is saved yet. Run BPGMAPSET and paste your Esri key."), true); return; }
                Plan plan;
                try { plan = MakePlan(prov, vi); } catch (Exception e) { Say("Could not work out the map area: " + e.Message, true); return; }
                Say(Ar.T("Capturing the map view..."), true);
                Task.Run(async () =>
                {
                    Fetched f;
                    try { f = await BuildImageAsync(plan, CancellationToken.None, z => MakePlan(prov, vi, 0, z)).ConfigureAwait(false); }
                    catch (Exception e) { f = new Fetched { Error = e.Message }; }
                    var got = f; var used = f.Plan ?? plan;
                    _ui.Post(_ => PlaceCapture(doc, used, got), null);
                });
            }
            catch (Exception e) { Say("Could not capture the map: " + e.Message, true); }
        }

        /// <summary>The line written into every saved or captured map picture: the source must travel with the picture.</summary>
        static string AttributionLine()
        {
            try { string cr = Client.Copyright; return Client.Attribution + (string.IsNullOrEmpty(cr) ? "" : "  |  " + cr); }
            catch { return "Powered by Esri"; }
        }

        static void PlaceCapture(Document doc, Plan plan, Fetched f)
        {
            try
            {
                if (f == null || f.Image == null)
                {
                    Say(f != null && !string.IsNullOrEmpty(f.Error) ? f.Error : Ar.T("Nothing to capture: no map picture came back."), true);
                    return;
                }
                byte[] png = MapImages.EncodePng(new PreparedTile { Pixels = f.Image, Width = plan.ImageWidth, Height = plan.ImageHeight }, AttributionLine());
                bool ok = MapImages.AddCapture(doc, png, plan.ImageOrigin, plan.ImageU, plan.ImageV);
                Say(ok
                    ? Ar.T("Map ") + MapImages.LastCaptureNumber + Ar.T(" is saved beside the drawing in ") + MapImages.LastCaptureFile +
                      Ar.T(". It opens without internet and it plots, and the maps you saved before are still there. Turn the live map off to see it on its own.")
                    : (MapImages.LastProblem ?? Ar.T("The map could not be captured.")), true);
                if (doc != null) doc.Editor.UpdateScreen();
            }
            catch (Exception e) { Say("Could not capture the map: " + e.Message, true); }
        }

        static void Apply(Plan plan, byte[] image, string err, int droppedFrom = 0)
        {
            if (!On) return;
            if (image == null)
            {
                if (err != null)
                {
                    LastError = err; Say(err, true);
                    // "No picture at this zoom here" is answered by drawing lower, not by a warning box over his work.
                    if (err.IndexOf("404", StringComparison.Ordinal) < 0) ShowErrorOnce(err);
                }
                return;
            }
            try
            {
                var vi = plan.View;
                var prepared = new PreparedTile { Pixels = image, Width = plan.ImageWidth, Height = plan.ImageHeight };

                // The map goes behind the drawing, always: one temporary image on its own non-plotting layer, sent to the bottom
                // of the draw order, so no line, point or label of his is ever hidden by it. A transient can only draw on top,
                // so it is kept as the fallback for a window that refuses the image.
                var idoc = AcApp.DocumentManager.MdiActiveDocument;
                bool drawn = false;
                try
                {
                    byte[] png = MapImages.EncodePng(prepared, AttributionLine());
                    drawn = MapImages.ShowMap(idoc, png, plan.ImageOrigin, plan.ImageU, plan.ImageV);
                }
                catch (Exception ie) { Log.Write("Image drawing failed: " + ie.Message); }
                if (drawn)
                {
                    EraseMapTransient();
                    ClearTileTest();
                    if (MapImages.DrawOrderFailed) { MapImages.DrawOrderFailed = false; Say(Ar.T("The map picture is in the drawing but it could not be put behind your drawing: run BPMAPINFO and send me the line. Turning the live map off still removes it."), true); }
                    if (MapImages.OrderWasRepaired) { MapImages.OrderWasRepaired = false; Say(Ar.T("AutoCAD's draw order sorting was off in this drawing, which is why the map covered your work. It is on now, so the picture stays behind everything you draw."), true); }
                    Ribbon.SyncUsage();
                    if (droppedFrom > plan.Zoom) Say(Ar.T("Esri has no pictures at zoom ") + droppedFrom + Ar.T(" here, so the map is drawn at zoom ") + plan.Zoom + Ar.T("."), true);
                    try
                    {
                        if (Config.Quality >= 2 || plan.Zoom >= Client.MaxZoom)
                        {
                            double lon1, lat1;
                            var pr0 = ProviderFor(idoc) ?? null; double mppv = 0;
                            if (pr0 != null) { pr0.ToLonLat(plan.ImageOrigin.X, plan.ImageOrigin.Y, out lon1, out lat1); mppv = Mercator.MetresPerPixel(lat1, plan.Zoom); }
                            Say(Ar.T("Map quality ") + Config.QualityName() + Ar.T(": zoom ") + plan.Zoom + (mppv > 0 ? Ar.T(", ") + mppv.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + Ar.T(" m per pixel") : "")
                                + (plan.Zoom >= Client.MaxZoom ? Ar.T(". That is the finest picture Esri has here.") : Ar.T(".")), true);
                        }
                    }
                    catch { }
                    if (!_unitNoteShown && !string.IsNullOrEmpty(DrawingCs.UnitNote)) { _unitNoteShown = true; Say(Ar.T("The drawing's coordinate system: ") + DrawingCs.UnitNote, true); }
                    if (!_imageNotice) { _imageNotice = true; Say(Ar.T("The map is drawn behind the drawing as an image on layer BPLUS_LIVEMAP and saved with the drawing, in a folder called BPLUS_MAP next to it: it does not plot, and it is removed when the map is turned off."), true); }
                    if (idoc != null) { try { idoc.Editor.Regen(); } catch { } idoc.Editor.UpdateScreen(); }
                    return;
                }

                // Nothing is ever drawn on top of the drawing. A temporary graphic can only draw over everything, and covering
                // his work is worse than showing no map at all, so that fallback is gone: the reason is said out loud instead.
                EraseMapTransient();
                ClearTileTest();
                string why = MapImages.LastProblem;
                LastError = why ?? Ar.T("No map was drawn: the picture could not be placed behind the drawing.");
                Say(LastError, true);
                ShowErrorOnce(Ar.T("No map was drawn, so nothing is covering your drawing."));
                return;
                var dd = AcApp.DocumentManager.MdiActiveDocument; if (dd != null) { try { dd.Editor.Regen(); } catch { } dd.Editor.UpdateScreen(); }
            }
            catch (Exception e) { Log.Write("Apply: " + e); Say("Could not draw the map: " + e.Message, true); }
        }

        /// <summary>Draws exactly one Esri tile at the centre of the view. One tile either looks like a map or it does not, which
        /// separates "the pixels are wrong" from "many tiles are placed wrong" without guessing.</summary>
        public static void ShowTileTest(Document doc)
        {
            string problem; var vi = ReadView(doc, out problem);
            if (vi == null) { Say(problem ?? "No view.", true); return; }
            Task.Run(async () =>
            {
                try
                {
                    var r = await Client.GetTileAsync(Config.Kind, new TileId(12, 2579, 1757), CancellationToken.None).ConfigureAwait(false);
                    if (r.Data == null) { _ui.Post(_ => Say(r.Error ?? "Esri returned no tile.", true), null); return; }
                    var prepared = PlacedTile.Prepare(r.Data, r.Overlay, 100, Config.FlipRows);
                    _ui.Post(_ =>
                    {
                        try
                        {
                            double size = Math.Min(vi.Width, vi.Height) * 0.6;
                            var centre = new Point3d((vi.Corners[0].X + vi.Corners[2].X) / 2, (vi.Corners[0].Y + vi.Corners[2].Y) / 2, 0);
                            var up = new Vector3d(-vi.RightDir.Y, vi.RightDir.X, 0);
                            var origin = centre - vi.RightDir * (size / 2) - up * (size / 2);
                            ClearTileTest();
                            _testTile = new MapDrawable();
                            _testTile.Tiles.Add(PlacedTile.FromPrepared(prepared, origin, vi.RightDir * size, up * size));
                            TransientManager.CurrentTransientManager.AddTransient(_testTile, TransientDrawingMode.Main, 128, new IntegerCollection());
                            _testTileAdded = true;
                            doc.Editor.UpdateScreen();
                            Say(Ar.T("One Esri tile is drawn at the centre of the view. If it looks like a map, the tiles are fine and the fault is in how many tiles are placed; if it is striped or upside down, the pixels are the fault."), true);
                        }
                        catch (Exception e) { Say(Ar.T("The tile could not be drawn: ") + e.Message, true); }
                    }, null);
                }
                catch (Exception e) { _ui.Post(_ => Say("Tile test failed: " + e.Message, true), null); }
            });
        }

        /// <summary>Prints the numbers behind the current map: the view, the zoom, the tiles and the first tiles' placement.
        /// One screenshot of this tells us whether the plan or the drawing is at fault.</summary>
        public static void DumpPlan(Document doc)
        {
            try
            {
                string problem; var vi = ReadView(doc, out problem);
                if (vi == null) { Say(problem ?? "No view.", true); return; }
                var prov = ProviderFor(doc) ?? EnsureProvider(doc, false);
                if (prov == null) { Say("No coordinate system.", true); return; }
                var plan = MakePlan(prov, vi);
                var sb = new System.Text.StringBuilder();
                sb.Append("Plugin " + App.Version + " | map data " + Usage.MegabytesThisMonth + " of " + Config.CapMb + " MB this month | ");
                if (!string.IsNullOrEmpty(LastCost)) sb.Append("last draw " + LastCost + " | ");
                sb.Append("picture route " + (MapImages.Active ? "image on " + MapImages.LayerName : "not drawn yet") + ", map pictures in this drawing " + MapImages.CountIn(doc) + " | ");
                try { sb.Append("SORTENTS " + Convert.ToInt64(AcApp.GetSystemVariable("SORTENTS")) + " | "); } catch { }
                if (!string.IsNullOrEmpty(MapImages.LastProblem)) sb.Append("last picture problem: " + MapImages.LastProblem + " | ");
                sb.Append("Source " + (Config.UseEsri ? "Esri" : "Google") + ", type " + plan.Kind + ", max zoom " + Client.MaxZoom + " | ");
                sb.Append("CS " + prov.Description + " from " + prov.Source + " | ");
                sb.Append("View " + vi.Width.ToString("F1") + " x " + vi.Height.ToString("F1") + " | ");
                sb.Append("lon " + plan.West.ToString("F5") + ".." + plan.East.ToString("F5") + " lat " + plan.South.ToString("F5") + ".." + plan.North.ToString("F5") + " | ");
                sb.Append("zoom " + plan.Zoom + ", tiles " + plan.Tiles.Count + " | ");
                sb.Append("picture " + plan.ImageWidth + " x " + plan.ImageHeight + " px at " + plan.ImageOrigin.X.ToString("F1") + "," + plan.ImageOrigin.Y.ToString("F1") + " size " + plan.ImageU.Length.ToString("F1") + " x " + plan.ImageV.Length.ToString("F1") + " | ");
                foreach (var t in plan.Tiles.Take(2))
                {
                    var pl = plan.Place[t];
                    sb.Append(t + " origin " + pl.Item1.X.ToString("F1") + "," + pl.Item1.Y.ToString("F1") + " u " + pl.Item2.Length.ToString("F1") + " v " + pl.Item3.Length.ToString("F1") + " | ");
                }
                Say(sb.ToString(), true);
            }
            catch (Exception e) { Say("Could not dump the plan: " + e.Message, true); }
        }

        // ---------- test card (orientation / draw order check) ----------
        public static void ShowTestCard(Document doc, ViewInfo vi)
        {
            using (var bmp = new System.Drawing.Bitmap(256, 256))
            {
                using (var g = System.Drawing.Graphics.FromImage(bmp))
                {
                    g.Clear(System.Drawing.Color.FromArgb(255, 30, 120, 200));
                    using (var f = new System.Drawing.Font("Arial", 28, System.Drawing.FontStyle.Bold))
                    {
                        g.DrawString("TOP", f, System.Drawing.Brushes.White, 80, 8);
                        g.DrawString("BOTTOM", f, System.Drawing.Brushes.Yellow, 40, 210);
                        g.DrawString("L", f, System.Drawing.Brushes.White, 6, 110);
                        g.DrawString("R", f, System.Drawing.Brushes.White, 220, 110);
                    }
                }
                var ms = new System.IO.MemoryStream(); bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                var centre = new Point3d((vi.Corners[0].X + vi.Corners[2].X) / 2, (vi.Corners[0].Y + vi.Corners[2].Y) / 2, 0);
                double size = Math.Min(vi.Width, vi.Height) * 0.5;
                var up = new Vector3d(-vi.RightDir.Y, vi.RightDir.X, 0);
                var origin = centre - vi.RightDir * (size / 2) - up * (size / 2);
                var dr = new MapDrawable();
                dr.Tiles.Add(PlacedTile.From(ms.ToArray(), origin, vi.RightDir * size, up * size, 100, Config.FlipRows));
                var tm = TransientManager.CurrentTransientManager;
                try
                {
                    tm.AddTransient(dr, TransientDrawingMode.Main, 128, new IntegerCollection());
                    doc.Editor.UpdateScreen();
                }
                catch (Exception te)
                {
                    Log.Write("Test card transient refused: " + te.GetType().Name + ": " + te.Message);
                    if (MapImages.ShowOne(doc, ms.ToArray(), origin, vi.RightDir * size, up * size, "testcard"))
                    {
                        doc.Editor.UpdateScreen();
                        Say(Ar.T("The test card is drawn as a temporary image because this window refused transient graphics. That is why the map could not show; the map now uses the same image route."), true);
                    }
                }
                var o = new PromptStringOptions(Ar.T("\nTest card shown. Is the word TOP at the top, and do your drawing lines show over the blue card? Press Enter to remove it")) { AllowSpaces = true };
                doc.Editor.GetString(o);
                tm.EraseTransient(dr, new IntegerCollection());
                FreeLater(new List<PlacedTile>(dr.Tiles));
            }
        }
    }
}
