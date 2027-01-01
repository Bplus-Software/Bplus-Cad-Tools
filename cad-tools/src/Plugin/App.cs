using System;
using System.Collections.Generic;
using System.Reflection;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using BPlus.LiveMap.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using Exception = System.Exception;

[assembly: ExtensionApplication(typeof(BPlus.LiveMap.App))]
[assembly: CommandClass(typeof(BPlus.LiveMap.Commands))]

namespace BPlus.LiveMap
{
    public class App : IExtensionApplication
    {
        public static string Version = "0.4.75-experimental";
        public void Initialize()
        {
            try
            {
                Log.Write("Startup. Plugin " + Version + ", runtime " + System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription + ", AutoCAD " + AcApp.Version + ", DLL " + Assembly.GetExecutingAssembly().Location);
                Config.MigrateMapOnce();
                Engine.Init();
                Ribbon.Install();
                InstallMapContextMenu();
                CuiSetup.StartupCheck();
                UpdateCheck.StartupCheck();
                var ed = AcApp.DocumentManager.MdiActiveDocument?.Editor;
                if (ed != null) ed.WriteMessage(Ar.T("\nB+ CAD Tools ") + Version + Ar.T(" loaded. Use the B+ CAD Tools tab.\n"));
            }
            catch (Exception e) { Log.Write("Startup failed: " + e); Commands.LastError = e.Message; }
        }
        /// <summary>Puts the quality choice on the right-click menu of a B+ map image. Registered once, for raster images only;
        /// the menu itself decides from the selection, so no other object or image is affected.</summary>
        static MapContextMenu _mapMenu;
        static void InstallMapContextMenu()
        {
            try
            {
                _mapMenu = new MapContextMenu();
                AcApp.AddObjectContextMenuExtension(RXObject.GetClass(typeof(RasterImage)), _mapMenu);
                Log.Write("Map context menu registered for raster images.");
            }
            catch (Exception e) { Log.Write("Map context menu not registered: " + e.Message); }
        }

        public void Terminate()
        {
            try { if (_mapMenu != null) AcApp.RemoveObjectContextMenuExtension(RXObject.GetClass(typeof(RasterImage)), _mapMenu); } catch { }
            Engine.Shutdown(); Log.Write("Shutdown.");
        }
    }

    public partial class Commands
    {
        public static string LastError = "";
        static void Guard(string name, Action a)
        {
            try { a(); }
            catch (Exception e) { LastError = name + ": " + e.Message; Log.Write(name + " failed: " + e); try { AcApp.DocumentManager.MdiActiveDocument.Editor.WriteMessage("\n[BPlus map] " + name + " failed: " + e.Message + " (details in " + Paths.LogFile + ")\n"); } catch { } }
        }
        static Document Doc { get { return AcApp.DocumentManager.MdiActiveDocument; } }

        /// <summary>Runs a command that needs no drawing, for the ribbon: with no drawing open the ribbon cannot send a command
        /// to an editor, and AutoCAD greys out every document command, which used to take Settings, Updates and About with it.</summary>
        public static bool RunWithoutDocument(string command)
        {
            switch ((command ?? "").Trim().TrimStart('_', '-', '.').ToUpperInvariant())
            {
                case "BPSETTINGS": GeneralSet(); return true;
                case "BPUPDATE": Update(); return true;
                case "BPABOUT": About(); return true;
                default: return false;
            }
        }

        [CommandMethod("BPGMAP")]
        public static void Toggle() { Guard("BPGMAP", () => { if (Engine.On) Off(); else On(); }); }

        /// <summary>What still stops the map from starting: the terms, or the key of the source that is selected.</summary>
        static bool Ready(out string blocker)
        {
            blocker = null;
            if (!Config.TermsAccepted) { blocker = Ar.T("the map terms were not accepted."); return false; }
            if (Config.UseEsri && !KeyStore.HasEsriKey) { blocker = Ar.T("no Esri key is saved. Paste your key in the map settings."); return false; }
            if (!Config.UseEsri && Config.UseOwnKey && !KeyStore.HasKey) { blocker = Ar.T("no Google key is saved. Paste your key in the map settings."); return false; }
            return true;
        }

        public static void On()
        {
            Guard("BPGMAP", () =>
            {
                var doc = Doc; if (doc == null) return;
                string blocker;
                if (!Ready(out blocker))
                {
                    doc.Editor.WriteMessage(Ar.T("\n[BPlus map] ") + blocker + "\n");
                    MapSourceUi.Show();
                    if (!Ready(out blocker))
                    {
                        System.Windows.Forms.MessageBox.Show(Ar.T("The live map did not start: ") + blocker, Ar.T("B+ CAD Tools - Live Map"), System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Information);
                        return;
                    }
                }
                var p = Engine.EnsureProvider(doc, true);
                if (p == null)
                {
                    var answer = System.Windows.Forms.MessageBox.Show(Ar.T("This drawing has no coordinate system, so the map cannot tell where it is on the earth.\n\nChoose the coordinate system now?"), Ar.T("B+ CAD Tools - Live Map"), System.Windows.Forms.MessageBoxButtons.YesNo, System.Windows.Forms.MessageBoxIcon.Question);
                    if (answer == System.Windows.Forms.DialogResult.Yes) doc.SendStringToExecute("BPGMAPCS ", true, false, false);
                    return;
                }
                string source = Ar.T("Esri imagery");
                doc.Editor.WriteMessage(Ar.T("\n[BPlus map] Live map on. Coordinate system: ") + p.Description + Ar.T(" (from ") + p.Source + Ar.T(").\n") + source + Ar.T(" is for viewing only. Do not trace or digitize from it.\n"));
                Engine.SetOn(true);
                System.Windows.Forms.MessageBox.Show(Ar.T("Live map is on.\n\n") + source + Ar.T(" is drawn behind the whole drawing view, in the drawing's coordinate system (") + p.Description + Ar.T("). Use PLAN > World first, then pan and zoom. Run BPGMAP again to turn it off.\n\nIf you see nothing: run BPGMAPTEST, or BPCHECK and send the result."), Ar.T("B+ CAD Tools - Live Map"), System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Information);
            });
        }
        public static void Off() { Guard("BPGMAP", () => { Engine.SetOn(false); Doc?.Editor.WriteMessage(Ar.T("\n[BPlus map] Live map off.\n")); }); }

        [CommandMethod("BPGMAPSET")] public static void Set() { Guard("BPGMAPSET", MapSourceUi.Show); }

        [CommandMethod("BPGMAPTYPE")]
        public static void Type()
        {
            Guard("BPGMAPTYPE", () =>
            {
                var o = new PromptKeywordOptions(Ar.T("\nMap type [Satellite/Roadmap/Hybrid]"), Ar.T("Satellite Roadmap Hybrid")) { AllowNone = false };
                var r = Doc.Editor.GetKeywords(o); if (r.Status != PromptStatus.OK) return;
                Config.Kind = r.StringResult == "Roadmap" ? MapKind.Roadmap : r.StringResult == "Hybrid" ? MapKind.Hybrid : MapKind.Satellite;
                Engine.RefreshNow();
            });
        }

        [CommandMethod("BPGMAPOPACITY")]
        public static void Opacity()
        {
            Guard("BPGMAPOPACITY", () =>
            {
                var o = new PromptIntegerOptions(Ar.T("\nMap opacity percent (10-100)")) { DefaultValue = Config.OpacityPercent, UseDefaultValue = true, LowerLimit = 10, UpperLimit = 100 };
                var r = Doc.Editor.GetInteger(o); if (r.Status != PromptStatus.OK) return;
                Config.OpacityPercent = r.Value; Engine.RefreshNow();
            });
        }

        [CommandMethod("BPGMAPREFRESH")] public static void Refresh() { Guard("BPGMAPREFRESH", () => Engine.RefreshNow(true)); }

        [CommandMethod("BPGMAPCS")]
        public static void ChooseCs()
        {
            Guard("BPGMAPCS", () =>
            {
                var doc = Doc; string pw; bool pt; int prevPick = DrawingCs.CurrentFor(doc.Database, out pw, out pt); int epsg = CsPicker.Ask(); if (epsg <= 0) return;
                var cs = CoordSys.FromEpsg(epsg); if (cs == null) return;
                int o = AssignCs.Offer(doc, cs, prevPick); if (o == 0) return;
                if (o != 3) using (doc.LockDocument()) DrawingCs.SaveEpsg(doc.Database, epsg);
                doc.Editor.WriteMessage(o == 3 ? "\n[BPlus map] Set as the drawing's coordinate system and the objects were moved. UNDO should reverse it.\n" : o == 2 ? "\n[BPlus map] Also set as the drawing's coordinate system. No object was moved.\n" : "\n[BPlus map] Used in B+ tools only. The drawing's own setting was not changed.\n");
                Engine.ForgetProvider(doc);
                var p = Engine.EnsureProvider(doc, false);
                doc.Editor.WriteMessage(Ar.T("\n[BPlus map] Coordinate system: ") + (p != null ? p.Description + Ar.T(" (from ") + p.Source + ")" : Ar.T("not set")) + "\n");
            });
        }

        [CommandMethod("BPLIBDUMP")]
        public static void LibDump()
        {
            Guard("BPLIBDUMP", () =>
            {
                var ed = Doc.Editor; var r = ed.GetString(new PromptStringOptions(Ar.T("\nWord to look for in the coordinate library (e.g. GRF17, Saudi, UTM; Enter = everything): ")) { AllowSpaces = true });
                if (r.Status != PromptStatus.OK && r.Status != PromptStatus.None) return;
                string path = AssignCs.DumpLibrary(r.StringResult);
                ed.WriteMessage(Ar.T("\n[BPlus map] Library list written to: ") + path + "\n");
                try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\""); } catch { }
            });
        }

        [CommandMethod("BPGMAPFLIP")]
        public static void Flip() { Guard("BPGMAPFLIP", () => { Config.FlipRows = !Config.FlipRows; Doc.Editor.WriteMessage(Ar.T("\n[BPlus map] Image rows flipped: ") + (Config.FlipRows ? Ar.T("yes") : "no") + "\n"); Engine.RefreshNow(); }); }

        [CommandMethod("BPGMAPTILE")]
        public static void TileTest() { Guard("BPGMAPTILE", () => Engine.ShowTileTest(Doc)); }

        /// <summary>Kept so the old name still works: it opens the one quality tool.</summary>
        [CommandMethod("BPMAPSHARP")] public static void Sharp() { Guard("BPMAPSHARP", () => MapQualityUi.Show(Doc)); }

        /// <summary>Kept so the old name still works: it opens the one quality tool, which raises the selected saved map.</summary>
        [CommandMethod("BPMAPRAISE")] public static void RaiseQuality() { Guard("BPMAPRAISE", () => Engine.RaiseQuality(Doc)); }

        [CommandMethod("BPMAPCROP")] public static void CropMap() { Guard("BPMAPCROP", () => Engine.CaptureArea(Doc, 2)); }

        [CommandMethod("BPMAPCAPTURE")] public static void Capture() { Guard("BPMAPCAPTURE", () => Engine.CaptureArea(Doc, 0)); }

        /// <summary>Captures exactly the area he picks, at its best quality, with the cost shown first.</summary>
        [CommandMethod("BPMAPAREA")] public static void CaptureArea() { Guard("BPMAPAREA", () => Engine.CaptureArea(Doc)); }

        /// <summary>Low, Normal, High or Very high: applied to the very next draw.</summary>
        [CommandMethod("BPMAPQUALITY")] public static void MapQuality() { Guard("BPMAPQUALITY", () => MapQualityUi.Show(Doc)); }

        /// <summary>The map data counter in plain words, from the Maps panel and from the command line.</summary>
        [CommandMethod("BPMAPUSAGE", CommandFlags.Session)]
        public static void MapUsage()
        {
            Guard("BPMAPUSAGE", () =>
            {
                var doc = AcApp.DocumentManager.MdiActiveDocument; var ed = doc == null ? null : doc.Editor;
                string line = Ar.T("Map data this month: ") + Engine.Usage.MegabytesThisMonth + " MB" + Ar.T(" of ") + Config.CapMb + Ar.T(" MB");
                if (ed != null)
                {
                    ed.WriteMessage("\n" + line);
                    ed.WriteMessage(Ar.T("\nTile requests this month: ") + Engine.Usage.ThisMonth);
                    ed.WriteMessage(Ar.T("\nThe counter is kept in a file next to the add-in settings, so it survives restarts and a new AutoCAD session. It counts every byte the map downloads; panning, zooming and redrawing from the drawing cost nothing. It starts again on the first of the month."));
                }
                System.Windows.Forms.MessageBox.Show(line + Ar.T(".\n\nIt counts every byte the map downloads, it is kept between sessions, and it starts again on the first of the month. Panning and zooming cost nothing: only a draw downloads."),
                    Ar.T("B+ CAD Tools - map data"), System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Information);
            });
        }

        [CommandMethod("BPGMAPINFO")]
        public static void Info() { Guard("BPGMAPINFO", () => Engine.DumpPlan(Doc)); }

        [CommandMethod("BPGMAPTEST")]
        public static void Test()
        {
            Guard("BPGMAPTEST", () =>
            {
                string prob; var vi = Engine.ReadView(Doc, out prob);
                if (vi == null) { Doc.Editor.WriteMessage(Ar.T("\n[BPlus map] ") + prob + "\n"); return; }
                Engine.ShowTestCard(Doc, vi);
            });
        }

        /// <summary>The source the map is really drawn from. This line used to report the old Google setting, so it said
        /// "your own Google key (NOT saved)" while Esri tiles were being drawn.</summary>
        static string MapSourceLine()
        {
            try
            {
                if (Config.UseEsri) return "Esri World Imagery" + (string.IsNullOrEmpty(KeyStore.GetEsri()) ? " (NO key saved)" : " (key saved)");
                if (Config.UseOwnKey) return "Google, own key (" + (KeyStore.HasKey ? "saved" : "NOT saved") + ")";
                return "BPlus map server " + Config.ServerUrl + " (" + (Config.InstallToken.Length > 0 ? "registered" : "not registered yet") + ")";
            }
            catch (Exception e) { return "unknown: " + e.Message; }
        }

        [CommandMethod("BPCHECK")]
        public static void Check()
        {
            Guard("BPCHECK", () =>
            {
                var doc = Doc; var ed = doc.Editor;
                var p = Engine.ProviderFor(doc) ?? DrawingCs.Get(doc.Database);
                string prob; Engine.ReadView(doc, out prob);
                ed.WriteMessage(Ar.T("\n--- B+ CAD Tools check ---"));
                ed.WriteMessage(Ar.T("\nPlugin version : ") + App.Version);
                ed.WriteMessage(Ar.T("\nAutoCAD        : ") + AcApp.Version);
                ed.WriteMessage(Ar.T("\nRuntime        : ") + System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription);
                ed.WriteMessage(Ar.T("\nPlugin DLL     : ") + Assembly.GetExecutingAssembly().Location);
                ed.WriteMessage(Ar.T("\nLog file       : ") + Paths.LogFile);
                ed.WriteMessage(Ar.T("\nMap source     : ") + MapSourceLine());
                ed.WriteMessage(Ar.T("\nTerms accepted : ") + (Config.TermsAccepted ? Ar.T("yes") : "no"));
                ed.WriteMessage(Ar.T("\nCoord system   : ") + (p != null ? p.Description + Ar.T(" (from ") + p.Source + ")" : Ar.T("none yet")));
                // Every place the drawing keeps a coordinate system, so a drawing where nothing is found can be diagnosed where it is.
                try { ed.WriteMessage(Ar.T("\nCS sources     : ") + DrawingCs.Diagnose(doc.Database)); } catch (Exception e) { ed.WriteMessage("\nCS sources     : " + e.Message); }
                ed.WriteMessage(Ar.T("\nPlan view      : ") + (prob == null ? Ar.T("yes") : "no - " + prob));
                ed.WriteMessage(Ar.T("\nLive map       : ") + (Engine.On ? "on" : Ar.T("off")));
                ed.WriteMessage(Ar.T("\nRequests/month : ") + Engine.Usage.ThisMonth);
                ed.WriteMessage(Ar.T("\nMap data       : ") + Engine.Usage.MegabytesThisMonth + " MB" + Ar.T(" of ") + Config.CapMb + Ar.T(" MB this month"));
                try
                {
                    var names = new List<string>();
                    foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        string n = asm.GetName().Name;
                        if (n != null && n.StartsWith("BPlus", StringComparison.OrdinalIgnoreCase)) names.Add(n + " @ " + (asm.IsDynamic ? "dynamic" : asm.Location));
                    }
                    ed.WriteMessage(Ar.T("\nB+ assemblies  : ") + string.Join(" | ", names.ToArray()));
                }
                catch (Exception e) { ed.WriteMessage("\nB+ assemblies  : " + e.Message); }
                ed.WriteMessage(Ar.T("\nMap pictures   : ") + MapImages.CountIn(doc) + Ar.T(" (live map and captures in this drawing)"));
                ed.WriteMessage(Ar.T("\nLast error     : ") + (string.IsNullOrEmpty(Engine.LastError) ? (string.IsNullOrEmpty(LastError) ? Ar.T("none") : LastError) : Engine.LastError) + "\n");
            });
        }
    }
}
