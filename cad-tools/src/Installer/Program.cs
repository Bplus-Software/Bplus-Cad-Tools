using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BPlus.LiveMap.Setup
{
    static class Program
    {
        static readonly System.Collections.Generic.Dictionary<string, string> Ar = new System.Collections.Generic.Dictionary<string, string> {
            ["Ask AutoCAD to close again"] = "اطلب من AutoCAD الإغلاق مرة أخرى",
            ["Cancel"] = "إلغاء",
            ["B+ CAD Tools update"] = "تحديث B+ CAD Tools",
            ["Waiting for AutoCAD to close...\n\nIf AutoCAD asks you to save a drawing, answer it there. This window does not block AutoCAD."] = "بانتظار إغلاق AutoCAD...\n\nإذا طلب منك AutoCAD حفظ رسم فأجب هناك. هذه النافذة لا تعطّل AutoCAD.",
            ["AutoCAD is still open. If you kept a drawing, save it and close AutoCAD: the update then continues by itself. Nothing is closed by force.\n\n(If AutoCAD runs as administrator, Windows blocks the close request: close it yourself.)"] = "AutoCAD ما زال مفتوحًا. إذا أبقيت رسمًا مفتوحًا فاحفظه وأغلق AutoCAD: يتابع التحديث بعدها تلقائيًا. لا يُغلق شيء بالقوة.\n\n(إذا كان AutoCAD يعمل بصلاحية المسؤول فإن ويندوز يمنع طلب الإغلاق: أغلقه بنفسك.)",
            ["AutoCAD closed. Installing..."] = "أُغلق AutoCAD. جارٍ التثبيت...",
            ["B+ CAD Tools was removed. Your Google key and settings were kept in "] = "أُزيل B+ CAD Tools. بقي مفتاح Google وإعداداتك في ",
            [".\nRestart AutoCAD."] = ".\nأعد تشغيل AutoCAD.",
            ["B+ CAD Tools is already installed. Update it?"] = "B+ CAD Tools مثبّت بالفعل. هل تحدّثه؟",
            ["Install B+ CAD Tools (experimental) for AutoCAD and Civil 3D 2021 to 2026?"] = "هل تثبّت B+ CAD Tools (تجريبي) لبرنامجي AutoCAD وCivil 3D من 2021 إلى 2026؟",
            ["\n\nIt installs for your Windows user only."] = "\n\nيُثبَّت لمستخدم ويندوز الحالي فقط.",
            ["\n\nAutoCAD or Civil 3D is open. It will be closed the normal way: AutoCAD asks you to save any unsaved drawing, nothing is forced. You can then reopen it from this installer."] = "\n\nبرنامج AutoCAD أو Civil 3D مفتوح. سيُغلق بالطريقة المعتادة: يطلب منك حفظ أي رسم غير محفوظ ولا يُجبَر شيء. ويمكنك بعدها إعادة فتحه من هذا المثبّت.",
            ["\n\nThe map includes Google Maps content. Its use is subject to the Google Maps/Google Earth Additional Terms (maps.google.com/help/terms_maps) and the Google Privacy Policy (policies.google.com/privacy). Imagery is for viewing only: do not trace or digitize from it. Do not distribute this plugin in China, Crimea, Cuba, Donetsk, Iran, Luhansk, North Korea, Syria or Vietnam."] = "\n\nتتضمن الخريطة محتوى من Google Maps، واستخدامها خاضع لشروط Google Maps/Google Earth الإضافية (maps.google.com/help/terms_maps) وسياسة خصوصية Google (policies.google.com/privacy). الصور للعرض فقط: لا تُستخدم للتتبع أو الرقمنة. لا توزّع هذه الإضافة في الصين أو القرم أو كوبا أو دونيتسك أو إيران أو لوغانسك أو كوريا الشمالية أو سوريا أو فيتنام.",
            ["B+ CAD Tools setup"] = "إعداد B+ CAD Tools",
            ["Windows would not let the installer replace the files in\n"] = "لم يسمح ويندوز للمثبّت باستبدال الملفات في\n",
            [" is open and is probably holding them. Close it completely (check Task Manager for acad.exe)."] = " مفتوح وربما يحتجزها. أغلقه تمامًا (تحقق من مدير المهام لوجود acad.exe).",
            ["\nSomething else is holding them (antivirus, a file window or a command prompt open in that folder). Close those."] = "\nشيء آخر يحتجزها (مضاد فيروسات أو نافذة ملفات أو موجّه أوامر مفتوح في ذلك المجلد). أغلق هذه.",
            ["\n\nPress Retry after closing.\n\n("] = "\n\nاضغط إعادة المحاولة (Retry) بعد الإغلاق.\n\n(",
            ["Installed "] = "تم تثبيت ",
            [".\n\nOpen AutoCAD again now?"] = ".\n\nهل تفتح AutoCAD الآن؟",
            [" Your "] = " سيُعاد فتح ",
            [" saved drawing(s) will be opened again."] = " رسم محفوظ.",
            [" (Your earlier drawings are not reopened.)"] = " (لن تُعاد رسوماتك السابقة).",
            ["\n\nYou will see a B+ CAD Tools tab. Type BPCHECK to check the install."] = "\n\nسترى تبويب B+ CAD Tools. اكتب BPCHECK لفحص التثبيت.",
            [".\n\nRestart AutoCAD or Civil 3D. You will see a B+ CAD Tools tab. Type BPCHECK to check the install.\nInstall log: "] = ".\n\nأعد تشغيل AutoCAD أو Civil 3D. سترى تبويب B+ CAD Tools. اكتب BPCHECK لفحص التثبيت.\nسجل التثبيت: ",
            ["Uninstall failed:\n"] = "فشل الإزالة:\n",["\n\nClose AutoCAD and Civil 3D completely, then run it again.\n\nLog: "] = "\n\nأغلق AutoCAD وCivil 3D تمامًا ثم شغّل المثبّت تاني.\n\nالسجل: ",["The update was not installed because AutoCAD was still open. Your current version is unchanged."] = "لم يتم تثبيت التحديث لأن AutoCAD كان لسه مفتوح. نسختك الحالية زي ما هي.",["Install failed:\n"] = "فشل التثبيت:\n",
            ["\n\nLog: "] = "\n\nالسجل: ",
            ["\n\nA B+ CAD Tools icon is on your desktop: it opens "] = "\n\nأيقونة B+ CAD Tools على سطح المكتب: تفتح ", [" with the tool loaded."] = " والأداة محمّلة." };
        static string Tr(string en) { string v; if (!System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ar", StringComparison.OrdinalIgnoreCase)) return en; return Ar.TryGetValue(en, out v) ? v : en; }
        const string UninstKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\BPlusCadTools", LegacyUninstKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\BPlusLiveMap";
        static string LogPath { get { string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BPlus", "LiveMap"); Directory.CreateDirectory(d); return Path.Combine(d, "install-log.txt"); } }
        static void Log(string m) { try { File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + m + Environment.NewLine); } catch { } }

        // Read from the installer itself, so the version shown in Apps and features and in the messages is never stale.
        static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

        sealed class WaitForm : Form
        {
            public Label Msg = new Label { Left = 16, Top = 14, Width = 448, Height = 70, AutoSize = false };
            public Button Again = new Button { Text = Tr("Ask AutoCAD to close again"), Left = 16, Top = 96, Width = 190, Height = 28 };
            public Button Cancel2 = new Button { Text = Tr("Cancel"), Left = 374, Top = 96, Width = 90, Height = 28 };
            public bool Cancelled, AskAgain;
            protected override bool ShowWithoutActivation { get { return true; } }
            public WaitForm()
            {
                Text = Tr("B+ CAD Tools update"); ClientSize = new System.Drawing.Size(480, 138); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = true; ShowInTaskbar = true; TopMost = true; StartPosition = FormStartPosition.Manual;
                var wa = Screen.PrimaryScreen.WorkingArea; Location = new System.Drawing.Point(wa.Right - Width - 20, wa.Bottom - Height - 20);
                Controls.AddRange(new Control[] { Msg, Again, Cancel2 });
                Again.Click += (s, e) => AskAgain = true; Cancel2.Click += (s, e) => Cancelled = true; FormClosing += (s, e) => { if (!Cancelled) { Cancelled = true; } };
            }
        }

        static System.Diagnostics.Process[] CadProcs() { try { return System.Diagnostics.Process.GetProcessesByName("acad"); } catch { return new System.Diagnostics.Process[0]; } }

        // Asks every AutoCAD / Civil 3D window to close the normal way (AutoCAD shows its own save prompts). Never kills a process. Returns false if the user cancels or 10 minutes pass.
        static int CadWaitSeconds = 600;   // the test passes /CADWAIT to shorten this; the real run waits ten minutes

        static bool CloseCad(System.Collections.Generic.List<string> reopen)
        {
            var procs = CadProcs(); if (procs.Length == 0) return true;
            foreach (var p in procs) { try { string f = p.MainModule.FileName; if (!reopen.Contains(f)) reopen.Add(f); } catch (Exception e) { Log("Path of " + p.Id + ": " + e.Message); } }
            Log("Asking " + procs.Length + " AutoCAD process(es) to close.");
            Action ask = () => { foreach (var p in CadProcs()) { try { if (!p.CloseMainWindow()) Log("CloseMainWindow refused for " + p.Id); } catch (Exception e) { Log("Close request failed: " + e.Message); } } };
            ask();
            using (var f = new WaitForm())
            {
                f.Msg.Text = Tr("Waiting for AutoCAD to close...\n\nIf AutoCAD asks you to save a drawing, answer it there. This window does not block AutoCAD."); f.Show();
                var start = DateTime.UtcNow; bool slow = false;
                while (true)
                {
                    Application.DoEvents(); System.Threading.Thread.Sleep(250);
                    if (f.Cancelled) return false;
                    if (f.AskAgain) { f.AskAgain = false; ask(); }
                    var left = CadProcs(); if (left.Length == 0) break;
                    double sec = (DateTime.UtcNow - start).TotalSeconds;
                    if (sec > CadWaitSeconds) return false;
                    if (!slow && sec > 20) { slow = true; f.Msg.Text = Tr("AutoCAD is still open. If you kept a drawing, save it and close AutoCAD: the update then continues by itself. Nothing is closed by force.\n\n(If AutoCAD runs as administrator, Windows blocks the close request: close it yourself.)"); }
                }
                f.Msg.Text = Tr("AutoCAD closed. Installing...");
                Application.DoEvents(); System.Threading.Thread.Sleep(800);
            }
            return true;
        }

        static string RunningCad()
        {
            try { var p = System.Diagnostics.Process.GetProcessesByName("acad"); int n = p.Length; foreach (var x in p) x.Dispose(); return n == 0 ? null : (n == 1 ? "AutoCAD or Civil 3D" : "AutoCAD or Civil 3D (" + n + " windows)"); } catch { return null; }
        }

        // The window outside AutoCAD is this same program, copied into a folder of its own version. Only that copy is
        // started with no arguments and shows the window; the setup file, wherever it was downloaded to, installs.
        static bool IsInstalledCopy()
        {
            try
            {
                string me = Path.GetFullPath(System.Reflection.Assembly.GetExecutingAssembly().Location);
                string root = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BPlus", "CadTools")) + Path.DirectorySeparatorChar;
                return me.StartsWith(root, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        [STAThread]
        static int Main(string[] args)
        {
            bool silent = Array.Exists(args, a => a.Equals("/S", StringComparison.OrdinalIgnoreCase));
            bool un = Array.Exists(args, a => a.Equals("/U", StringComparison.OrdinalIgnoreCase));
            bool manager = Array.Exists(args, a => a.Equals("/M", StringComparison.OrdinalIgnoreCase)) || (args.Length == 0 && IsInstalledCopy());
            bool confirmed = Array.Exists(args, a => a.Equals("/CONFIRMED", StringComparison.OrdinalIgnoreCase));
            Application.EnableVisualStyles();
            try
            {
                string target = InstallLogic.DefaultTarget();
                // Launched from the desktop icon: the window outside AutoCAD, never an install. What decides it is where
                // this file lives, not the argument list. An old window's update button starts the downloaded setup with no
                // arguments at all, and that setup must install; opening a second window beside the old one was his bug.
                if (manager && !un)
                {
                    if (Directory.Exists(target) || true) { Manager.Show(); return 0; }
                }
                if (un)
                {
                    try { InstallLogic.Uninstall(target, Log); InstallLogic.Uninstall(InstallLogic.LegacyTarget(), Log); }
                    catch (Exception ux) { Log("UNINSTALL FAILED: " + ux); if (!silent) MessageBox.Show(Tr("Uninstall failed:\n") + ux.Message + Tr("\n\nClose AutoCAD and Civil 3D completely, then run it again.\n\nLog: ") + LogPath, "B+ CAD Tools", MessageBoxButtons.OK, MessageBoxIcon.Error); return 2; }
                    try { Shortcut.Remove(Log); } catch (Exception sx) { Log("Desktop icon removal: " + sx.Message); }
                    try { string mdir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BPlus", "CadTools"); if (Directory.Exists(mdir)) Directory.Delete(mdir, true); } catch (Exception mx) { Log("Removing the manager program: " + mx.Message); }
                    try { Registry.CurrentUser.DeleteSubKeyTree(UninstKey, false); Registry.CurrentUser.DeleteSubKeyTree(LegacyUninstKey, false); } catch { }
                    if (!silent) MessageBox.Show(Tr("B+ CAD Tools was removed. Your Google key and settings were kept in ") + Path.GetDirectoryName(LogPath) + Tr(".\nRestart AutoCAD."), "B+ CAD Tools", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                if (!silent && !confirmed)
                {
                    bool exists = Directory.Exists(target) || Directory.Exists(InstallLogic.LegacyTarget());
                    var r = MessageBox.Show((exists ? Tr("B+ CAD Tools is already installed. Update it?") : Tr("Install B+ CAD Tools (experimental) for AutoCAD and Civil 3D 2021 to 2026?")) + Tr("\n\nIt installs for your Windows user only.") + (RunningCad() != null ? Tr("\n\nAutoCAD or Civil 3D is open. It will be closed the normal way: AutoCAD asks you to save any unsaved drawing, nothing is forced. You can then reopen it from this installer.") : "") + Tr("\n\nThe map includes Google Maps content. Its use is subject to the Google Maps/Google Earth Additional Terms (maps.google.com/help/terms_maps) and the Google Privacy Policy (policies.google.com/privacy). Imagery is for viewing only: do not trace or digitize from it. Do not distribute this plugin in China, Crimea, Cuba, Donetsk, Iran, Luhansk, North Korea, Syria or Vietnam."), Tr("B+ CAD Tools setup"), MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
                    if (r != DialogResult.OK) return 1;
                }
                var reopen = new System.Collections.Generic.List<string>();
                var drawings = new System.Collections.Generic.List<string>(); string cadExe = null;
                try
                {
                    int di = Array.FindIndex(args, a => a.Equals("/DRAWINGS", StringComparison.OrdinalIgnoreCase));
                    if (di >= 0 && di + 1 < args.Length && File.Exists(args[di + 1]))
                    {
                        var ls = File.ReadAllLines(args[di + 1]); if (ls.Length > 0 && ls[0].Length > 0 && File.Exists(ls[0])) cadExe = ls[0];
                        for (int i = 1; i < ls.Length; i++) if (File.Exists(ls[i]) && ls[i].EndsWith(".dwg", StringComparison.OrdinalIgnoreCase)) drawings.Add(ls[i]);
                        Log("Drawings to reopen: " + drawings.Count);
                    }
                }
                catch (Exception e) { Log("Reopen list: " + e.Message); }
                int wi = Array.FindIndex(args, a => a.Equals("/CADWAIT", StringComparison.OrdinalIgnoreCase));
                int wsec = 0;
                bool waitSet = wi >= 0 && wi + 1 < args.Length && int.TryParse(args[wi + 1], out wsec) && wsec > 0;
                if (waitSet) CadWaitSeconds = wsec;
                if (waitSet) Log("AutoCAD wait set to " + CadWaitSeconds + " seconds (test only).");
                if (!silent || waitSet) { if (confirmed) System.Threading.Thread.Sleep(1500); if (!CloseCad(reopen)) { Log("Cancelled while waiting for AutoCAD to close."); if (!silent) MessageBox.Show(Tr("The update was not installed because AutoCAD was still open. Your current version is unchanged."), "B+ CAD Tools", MessageBoxButtons.OK, MessageBoxIcon.Information); return 1; } }
                Log("Install started. Installer " + Assembly.GetExecutingAssembly().GetName().Version + ", OS " + Environment.OSVersion);
                InstallLogic.RemoveLegacy(InstallLogic.LegacyTarget(), Log);
                try { Registry.CurrentUser.DeleteSubKeyTree(LegacyUninstKey, false); } catch { }
                while (true)
                {
                    try
                    {
                        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("bundle.zip"))
                        {
                            if (s == null) throw new InvalidOperationException("The installer is damaged (no package inside).");
                            InstallLogic.Install(s, target, Log);
                        }
                        break;
                    }
                    catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is LockedException) && !silent)
                    {
                        Log("Install problem: " + ex);
                        string run = RunningCad();
                        var rr = MessageBox.Show(Tr("Windows would not let the installer replace the files in\n") + target + "\n" + (run != null ? "\n" + run + Tr(" is open and is probably holding them. Close it completely (check Task Manager for acad.exe).") : Tr("\nSomething else is holding them (antivirus, a file window or a command prompt open in that folder). Close those.")) + Tr("\n\nPress Retry after closing.\n\n(") + ex.Message + ")", Tr("B+ CAD Tools setup"), MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning);
                        if (rr != DialogResult.Retry) throw;
                    }
                }
                // The desktop icon opens our own window outside AutoCAD: update, settings, and add to AutoCAD. The program is
                // copied out of the setup file, so the icon keeps working after the setup file is deleted, and it is re-created on
                // every install, so an in-app update from an older version puts the icon there too.
                BPlus.LiveMap.Core.CadProduct iconProduct = null;
                string managerExe = null;
                string managerProblem = null;
                bool closedManager = false;
                try
                {
                    // The window outside AutoCAD is this same program, so it can never be replaced while it runs: an update that
                    // copied over it left the old file in place and the desktop icon kept opening the old version. It is now put
                    // in a folder of its own version, the icon is pointed at it, and older folders are removed afterwards, so an
                    // update never has to overwrite a running program.
                    string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BPlus", "CadTools");
                    string dir = Path.Combine(root, Version);
                    Directory.CreateDirectory(dir);
                    managerExe = Path.Combine(dir, "BPlusCadTools.exe");
                    foreach (var mp in System.Diagnostics.Process.GetProcessesByName("BPlusCadTools"))
                    {
                        try
                        {
                            if (mp.Id != System.Diagnostics.Process.GetCurrentProcess().Id)
                            {
                                Log("Asking the open B+ CAD Tools window (" + mp.Id + ") to close.");
                                mp.CloseMainWindow(); closedManager = true;
                                if (!mp.WaitForExit(10000)) Log("The open window did not close in 10 seconds.");
                            }
                        }
                        catch (Exception ce) { Log("Closing the open window: " + ce.Message); }
                        finally { mp.Dispose(); }
                    }
                    for (int attempt = 0; ; attempt++)
                    {
                        try { File.Copy(Assembly.GetExecutingAssembly().Location, managerExe, true); break; }
                        catch (Exception ce)
                        {
                            if (attempt >= 20)
                            {
                                managerProblem = ce.Message;
                                Log("The window program could not be written: " + ce);
                                break;
                            }
                            System.Threading.Thread.Sleep(250);
                        }
                    }
                    // Old versions of the window, including the one file older installs kept beside these folders. Best effort:
                    // a window that is still open holds its own file and is left alone.
                    try
                    {
                        foreach (var d in Directory.GetDirectories(root))
                            if (!string.Equals(d, dir, StringComparison.OrdinalIgnoreCase))
                                try { Directory.Delete(d, true); Log("Removed the older window folder " + d); } catch (Exception de) { Log("Keeping " + d + ": " + de.Message); }
                        string legacy = Path.Combine(root, "BPlusCadTools.exe");
                        if (File.Exists(legacy)) try { File.Delete(legacy); Log("Removed the old window program beside the folders."); } catch (Exception le) { Log("Old window program kept: " + le.Message); }
                    }
                    catch (Exception ce) { Log("Cleaning older window folders: " + ce.Message); }
                    Log("Manager program: " + managerExe + (managerProblem == null ? "" : " (NOT replaced)"));
                }
                catch (Exception me) { managerProblem = me.Message; Log("Copying the manager program: " + me.Message); }
                try { iconProduct = Shortcut.Create(managerExe ?? Assembly.GetExecutingAssembly().Location, target, Log); } catch (Exception se) { Log("Desktop icon failed: " + se); }
                using (var k = Registry.CurrentUser.CreateSubKey(UninstKey))
                {
                    string exe = Assembly.GetExecutingAssembly().Location;
                    k.SetValue("DisplayName", "B+ CAD Tools (experimental)");
                    k.SetValue("DisplayVersion", Version);
                    k.SetValue("Publisher", "BPlus Software");
                    k.SetValue("InstallLocation", target);
                    k.SetValue("UninstallString", "\"" + exe + "\" /U");
                    // The icon lives in the installed bundle, not in the setup file the user may delete after installing.
                    string shown = Path.Combine(target, "Contents", "net48", "BPlus.CadTools.dll");
                    if (File.Exists(shown)) k.SetValue("DisplayIcon", shown);
                    try { long total = 0; foreach (var f in new DirectoryInfo(target).GetFiles("*", SearchOption.AllDirectories)) total += f.Length; k.SetValue("EstimatedSize", (int)(total / 1024), Microsoft.Win32.RegistryValueKind.DWord); } catch { }
                    k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1);
                }
                Log("Install finished OK.");
                if (!silent)
                {
                    if (managerProblem != null)
                        MessageBox.Show(Tr("The tool is installed, but the window outside AutoCAD could not be replaced because it is still open. Close it completely and run the setup again.\n\n(") + managerProblem + ")", "B+ CAD Tools", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    else if (managerExe != null && File.Exists(managerExe))
                    {
                        // The new window is opened, so he is left with exactly one and it is the new version: an update
                        // pressed in a window closes that window first, and an update with no window open still shows the
                        // new one instead of finishing silently.
                        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(managerExe) { UseShellExecute = true }); Log("The new window was opened."); }
                        catch (Exception oe) { Log("Opening the new window: " + oe.Message); }
                    }
                    string iconLine = iconProduct != null ? Tr("\n\nA B+ CAD Tools icon is on your desktop: it opens ") + iconProduct.Name + Tr(" with the tool loaded.") : "";
                    if (reopen.Count > 0)
                    {
                        if (MessageBox.Show(Tr("Installed ") + Version + iconLine + Tr(".\n\nOpen AutoCAD again now?") + (drawings.Count > 0 ? Tr(" Your ") + drawings.Count + Tr(" saved drawing(s) will be opened again.") : Tr(" (Your earlier drawings are not reopened.)")) + Tr("\n\nYou will see a B+ CAD Tools tab. Type BPCHECK to check the install."), "B+ CAD Tools", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                            foreach (var exe in reopen) { try { string a = (cadExe != null && string.Equals(exe, cadExe, StringComparison.OrdinalIgnoreCase)) ? string.Join(" ", drawings.ConvertAll(d => "\"" + d + "\"").ToArray()) : ""; System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, a) { UseShellExecute = true }); } catch (Exception ex) { Log("Reopen failed: " + ex.Message); } }
                    }
                    else MessageBox.Show(Tr("Installed ") + Version + iconLine + Tr(".\n\nRestart AutoCAD or Civil 3D. You will see a B+ CAD Tools tab. Type BPCHECK to check the install.\nInstall log: ") + LogPath, "B+ CAD Tools", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return 0;
            }
            catch (Exception e)
            {
                Log("FAILED: " + e);
                if (!silent) MessageBox.Show(Tr("Install failed:\n") + e.Message + Tr("\n\nLog: ") + LogPath, "B+ CAD Tools", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 2;
            }
        }
    }
}
