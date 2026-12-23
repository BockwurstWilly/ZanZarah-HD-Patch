// ZanZarahHD.exe [/dir=<game folder>] [/lang=de|en] [/updated]
// /update looks for a new version and installs it without a window: exit code 0 = setup started, 2 = nothing new, 1 = error (%TEMP%\ZanZarahHD_Update.log).
// Tests: /trial=<file> opens the window invisibly and measures it. /snapshot=<folder> [/scale=1.5] [/screen=1920x1080x60] [/help] [/keys=<names, see LauncherForm.Press>]
using System;
using System.Globalization;
using System.Windows.Forms;

namespace ZanZarahHD
{
    static class Program
    {
        public static readonly string Version = typeof(Program).Assembly.GetName().Version.ToString(3);

        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string dir = Args.Get(args, "dir"), lang = Args.Get(args, "lang"), snap = Args.Get(args, "snapshot"), screen = Args.Get(args, "screen");
            if (dir != null && !Settings.IsGame(dir)) dir = null; else if (dir == null) dir = Settings.FindGame();
            if (dir == null)
            {
                if (snap != null) return 1;
                MessageBox.Show(T.S("ZanZarah wurde nicht gefunden. Lege den Launcher in den Spielordner.", "ZanZarah was not found. Put the launcher into the game folder."), "ZanZarah HD", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }
            if (screen != null)
            {
                var p = screen.Split('x');
                Screens.Test = new Mode { W = int.Parse(p[0]), H = int.Parse(p[1]), Hz = p.Length > 2 ? int.Parse(p[2]) : 60 };
            }
            var s = new Settings(System.IO.Path.GetFullPath(dir).TrimEnd('\\'));
            if (lang == null) lang = s.Language;
            if (lang == "de" || lang == "en") T.German = lang == "de";
            if (Args.Get(args, "update") != null) return Updater.Silent(s);
            string trial = Args.Get(args, "trial");
            if (trial != null) { new LauncherForm(s, false).Trial(trial); return 0; }
            using (var form = new LauncherForm(s, snap != null))
            {
                if (snap != null)
                    return form.Snapshot(snap, float.Parse(Args.Get(args, "scale") ?? "1", CultureInfo.InvariantCulture), Args.Get(args, "help") != null, Args.Get(args, "keys") ?? "");
                if (Args.Get(args, "updated") != null) form.Say(T.S("Aktualisiert auf Version ", "Updated to version ") + Version, false);
                Application.Run(form);
            }
            return 0;
        }
    }
}
