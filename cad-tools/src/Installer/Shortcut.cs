using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Microsoft.Win32;
using BPlus.LiveMap.Core;

namespace BPlus.LiveMap.Setup
{
    /// <summary>The desktop icon: a shortcut with the tool's own logo that starts the AutoCAD-based program he actually uses
    /// (Civil 3D when it is installed) with B+ CAD Tools loaded. The bundle sits in ApplicationPlugins with
    /// LoadOnAutoCADStartup, so starting the program is what loads the tool; the shortcut adds nothing to that and changes nothing
    /// in the drawing.</summary>
    public static class Shortcut
    {
        public const string LinkName = "B+ CAD Tools.lnk";
        const string IconResource = "app.ico", IconFileName = "BPlusCadTools.ico";

        /// <summary>Every AutoCAD-based program registered on this machine, read from the registry AutoCAD itself writes, with a
        /// search of the Autodesk folders as the fallback.</summary>
        public static List<CadProduct> FindProducts(Action<string> log)
        {
            var found = new List<CadProduct>();
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (var acad = hklm.OpenSubKey(@"SOFTWARE\Autodesk\AutoCAD"))
                    {
                        if (acad == null) continue;
                        foreach (var rel in acad.GetSubKeyNames())
                        {
                            using (var relKey = acad.OpenSubKey(rel))
                            {
                                if (relKey == null) continue;
                                foreach (var prod in relKey.GetSubKeyNames())
                                {
                                    using (var k = relKey.OpenSubKey(prod))
                                    {
                                        if (k == null) continue;
                                        string loc = Convert.ToString(k.GetValue("AcadLocation"));
                                        string name = Convert.ToString(k.GetValue("ProductName"));
                                        string ver = Convert.ToString(k.GetValue("Version"));
                                        if (string.IsNullOrEmpty(loc)) continue;
                                        string exe = Path.Combine(loc, "acad.exe");
                                        if (!File.Exists(exe)) continue;
                                        found.Add(new CadProduct(name, exe, ver));
                                        if (log != null) log("Found " + name + " " + ver + " at " + exe);
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception e) { if (log != null) log("Registry read (" + view + "): " + e.Message); }
            }
            if (found.Count == 0)
            {
                // No registry entry: look in the usual install folders.
                foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
                {
                    try
                    {
                        if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                        var autodesk = Path.Combine(root, "Autodesk");
                        if (!Directory.Exists(autodesk)) continue;
                        foreach (var dir in Directory.GetDirectories(autodesk))
                        {
                            string exe = Path.Combine(dir, "acad.exe");
                            if (File.Exists(exe)) { found.Add(new CadProduct(Path.GetFileName(dir), exe, "")); if (log != null) log("Found " + dir + " by folder"); }
                        }
                    }
                    catch (Exception e) { if (log != null) log("Folder search: " + e.Message); }
                }
            }
            return found;
        }

        static string DesktopLink() { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), LinkName); }

        static string PublicLink() { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), LinkName); }

        static void WriteIcon(string bundleTarget, Action<string> log)
        {
            try
            {
                string dir = Path.Combine(bundleTarget, "Contents");
                Directory.CreateDirectory(dir);
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(IconResource))
                {
                    if (s == null) { log("No icon inside the installer; the shortcut will use the program's own icon."); return; }
                    using (var f = File.Create(Path.Combine(dir, IconFileName))) s.CopyTo(f);
                }
            }
            catch (Exception e) { log("Writing the icon: " + e.Message); }
        }

        /// <summary>Creates or replaces the desktop icon. Called on every install, so an in-app update from an older version puts
        /// it there too. Returns the program it opens, or null when no AutoCAD-based program was found.</summary>
        public static CadProduct Create(string managerExe, string bundleTarget, Action<string> log)
        {
            try
            {
                var product = ShortcutChoice.Best(FindProducts(log));
                if (product == null) log("No AutoCAD or Civil 3D found: the icon still opens the B+ CAD Tools window, which says so.");
                WriteIcon(bundleTarget, log);
                string icon = Path.Combine(bundleTarget, "Contents", IconFileName);
                string link = DesktopLink();
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) { log("Windows scripting is not available, so the desktop icon was not created."); return null; }
                dynamic shell = Activator.CreateInstance(shellType);
                dynamic lnk = shell.CreateShortcut(link);
                // The icon opens our own window, outside AutoCAD, not AutoCAD itself.
                lnk.TargetPath = managerExe;
                lnk.Arguments = "";
                lnk.WorkingDirectory = Path.GetDirectoryName(managerExe);
                lnk.IconLocation = (File.Exists(icon) ? icon : managerExe) + ",0";
                lnk.Description = "B+ CAD Tools - update it, change its settings, or add it to AutoCAD";
                lnk.WindowStyle = 1;
                lnk.Save();
                log("Desktop icon created: " + link + " -> " + managerExe + (product != null ? " (AutoCAD found: " + product.Name + ")" : ""));
                return product;
            }
            catch (Exception e) { log("Desktop icon: " + e.Message); return null; }
        }

        /// <summary>Removes the icon on uninstall, from this user's desktop and from the shared one, and only when it is ours.</summary>
        public static void Remove(Action<string> log)
        {
            foreach (var path in new[] { DesktopLink(), PublicLink() })
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    File.Delete(path);
                    log("Desktop icon removed: " + path);
                }
                catch (Exception e) { log("Removing the desktop icon (" + path + "): " + e.Message); }
            }
        }
    }
}
