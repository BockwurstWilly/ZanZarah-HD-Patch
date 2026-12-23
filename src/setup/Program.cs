// ZanZarahHD_Setup.exe [/install | /uninstall] [/dir=<game folder>] [/silent] [/nodesktop] [/nostartmenu] [/keepsettings] [/lang=de|en]
// Without /silent the window opens; /install then starts at once, /uninstall asks first.
// Update out of the launcher: /install /silent /waitpid=<launcher> /restart. Exit code 0 = done, 1 = error (%TEMP%\ZanZarahHD_Setup.log).
// Test: /snapshot=<folder> [/scale=1.5] draws every state of the window.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ZanZarahHD
{
    static class Program
    {
        public static readonly string Version = typeof(Program).Assembly.GetName().Version.ToString(3);
        static string LogPath { get { return Path.Combine(Path.GetTempPath(), "ZanZarahHD_Setup.log"); } }

        [STAThread]
        static int Main(string[] args)
        {
            try { return Run(args); }
            finally
            {
                // the copy that removed the installation removes itself
                if (Args.Get(args, "fromtemp") != null)
                    Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 >nul & del \"" + Application.ExecutablePath + "\"") { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
            }
        }

        // the setup kept in System\ZanZarahHD belongs to the game folder above it
        static string OwnGame()
        {
            string here = Path.GetDirectoryName(Application.ExecutablePath);
            if (!here.EndsWith("\\" + Installer.Own, StringComparison.OrdinalIgnoreCase)) return null;
            string game = Path.GetDirectoryName(Path.GetDirectoryName(here));
            return Settings.IsGame(game) ? game : null;
        }

        static int Run(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string lang = Args.Get(args, "lang"), snap = Args.Get(args, "snapshot"), own = OwnGame(), dir = Args.Get(args, "dir") ?? own ?? Settings.FindGame();
            bool silent = Args.Get(args, "silent") != null, install = Args.Get(args, "install") != null, uninstall = Args.Get(args, "uninstall") != null;
            if (dir != null) try { dir = Path.GetFullPath(dir).TrimEnd('\\'); } catch (Exception) { dir = null; }
            if (lang == null && dir != null) try { lang = new Settings(dir).Language; } catch (Exception) { }
            if (lang == "de" || lang == "en") T.German = lang == "de";

            // it cannot delete itself from where it runs
            if (uninstall && own != null && Args.Get(args, "fromtemp") == null)
            {
                string tmp = Path.Combine(Path.GetTempPath(), "ZanZarahHD_Remove" + Process.GetCurrentProcess().Id + ".exe");
                File.Copy(Application.ExecutablePath, tmp, true);
                string pass = "/uninstall /fromtemp /dir=\"" + dir + "\" /lang=" + (T.German ? "de" : "en") + (silent ? " /silent" : "") + (Args.Get(args, "keepsettings") != null ? " /keepsettings" : "");
                using (var p = Process.Start(new ProcessStartInfo(tmp, pass) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() }))
                    if (!silent) p.WaitForInputIdle(5000);
                return 0;
            }

            int pid;
            if (int.TryParse(Args.Get(args, "waitpid"), out pid)) try { using (var p = Process.GetProcessById(pid)) p.WaitForExit(60000); } catch (Exception) { }

            bool desktop = Args.Get(args, "nodesktop") == null, menu = Args.Get(args, "nostartmenu") == null;
            if (silent && (install || uninstall))
            {
                var log = new StringBuilder(); int code = 0;
                try
                {
                    if (dir == null) throw new InvalidOperationException(T.S("ZanZarah wurde nicht gefunden.", "ZanZarah was not found."));
                    var i = new Installer(dir, (t, p) => log.AppendLine(p + " % " + t));
                    if (install) i.Install(desktop, menu); else i.Remove(Args.Get(args, "keepsettings") != null);
                }
                catch (Exception e) { log.AppendLine("!! " + e); code = 1; if (Args.Get(args, "restart") != null) MessageBox.Show(T.S("Das Update wurde nicht installiert:\n\n", "The update was not installed:\n\n") + e.Message + "\n\n" + LogPath, "ZanZarah HD", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                try { File.WriteAllText(LogPath, log.ToString(), new UTF8Encoding(true)); } catch (Exception) { }
                if (Args.Get(args, "restart") != null && dir != null && File.Exists(Path.Combine(dir, Installer.Launcher)))
                    Process.Start(new ProcessStartInfo(Path.Combine(dir, Installer.Launcher), "/lang=" + (T.German ? "de" : "en") + (code == 0 ? " /updated" : "")) { UseShellExecute = false, WorkingDirectory = dir });
                return code;
            }

            using (var form = new SetupForm(dir, snap != null))
            {
                if (snap != null) { form.Snapshots(snap, float.Parse(Args.Get(args, "scale") ?? "1", CultureInfo.InvariantCulture)); return 0; }
                if (Args.Get(args, "trial") != null) { form.Trial(Args.Get(args, "trial")); return 0; }
                if (!desktop) form.OnDesktop = false; if (!menu) form.InMenu = false;
                form.Shown += delegate { if (install) form.Start(); else if (uninstall) form.AskRemove(); };
                Application.Run(form);
            }
            return 0;
        }
    }
}
