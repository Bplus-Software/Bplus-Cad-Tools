using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.Windows;
using BPlus.LiveMap.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using Exception = System.Exception;

namespace BPlus.LiveMap
{
    /// <summary>The quality choice on the right-click menu of a B+ map image: he selects the map and expects it there, next to the
    /// Image tab that AutoCAD opens. The menu only offers it when the selection holds a B+ map image, so no other image and no
    /// other object ever sees it, and nothing is added to the drawing.</summary>
    public class MapContextMenu : ContextMenuExtension
    {
        const string QualityText = "B+ map quality: Low / Normal / High / Very high";

        /// <summary>AutoCAD builds a new extension each time the menu opens, so the items here are made from the selection at that
        /// moment: the quality choice appears only when a B+ map image is in it.</summary>
        public MapContextMenu()
        {
            try { Title = "B+ CAD Tools"; } catch (Exception e) { Log.Write("Context menu title: " + e.Message); }
            // The items are made as the menu opens, from what is selected at that moment.
            Popup += (s, e) => Build();
        }

        void Build()
        {
            try
            {
                MenuItems.Clear();
                if (!SelectionHasMap()) return;
                var quality = new MenuItem(Ar.T(QualityText));
                quality.Click += (s, a) => { try { Send("BPMAPQUALITY "); } catch (Exception ex) { Log.Write("Quality from menu: " + ex.Message); } };
                MenuItems.Add(quality);
            }
            catch (Exception ex) { Log.Write("Context menu: " + ex.Message); }
        }

        /// <summary>True when the current selection includes a raster image on the map layer.</summary>
        static bool SelectionHasMap()
        {
            try
            {
                var doc = AcApp.DocumentManager.MdiActiveDocument;
                if (doc == null) return false;
                var psr = doc.Editor.SelectImplied();
                if (psr.Status != PromptStatus.OK || psr.Value == null) return false;
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    foreach (SelectedObject so in psr.Value)
                    {
                        if (so == null) continue;
                        var ent = tr.GetObject(so.ObjectId, OpenMode.ForRead, false) as Entity;
                        if (ent == null) continue;
                        if (ent is RasterImage && string.Equals(ent.Layer, MapImages.LayerName, StringComparison.OrdinalIgnoreCase)) return true;
                    }
                }
            }
            catch (Exception e) { Log.Write("Selection check: " + e.Message); }
            return false;
        }

        static void Send(string command)
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            doc.SendStringToExecute(command, true, false, false);
        }
    }
}
