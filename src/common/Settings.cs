// Everything the launcher can change: System\ZanZarahHD.ini (read by the patch) and a few values of Configs\game.cfg.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace ZanZarahHD
{
    // Keeps comments, order and unknown entries. ANSI without a mark, as GetPrivateProfileString expects it.
    sealed class Ini
    {
        readonly List<string> lines;
        readonly string path;

        public Ini(string path)
        {
            this.path = path;
            lines = File.Exists(path) ? new List<string>(File.ReadAllLines(path, Encoding.Default)) : new List<string>();
        }

        int Find(string section, string key, out int end)
        {
            bool inside = false; end = -1;
            for (int i = 0; i < lines.Count; i++)
            {
                string l = lines[i].Trim();
                if (l.StartsWith("["))
                {
                    if (inside) return -1;
                    inside = string.Equals(l, "[" + section + "]", StringComparison.OrdinalIgnoreCase);
                    if (inside) end = i + 1;
                }
                else if (inside && l.Length > 0)
                {
                    end = i + 1;
                    int eq = l.IndexOf('=');
                    if (l[0] != ';' && eq > 0 && string.Equals(l.Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase)) return i;
                }
            }
            return -1;
        }

        public string Get(string section, string key, string missing)
        {
            int end, i = Find(section, key, out end);
            return i < 0 ? missing : lines[i].Substring(lines[i].IndexOf('=') + 1).Trim();
        }

        public int Int(string section, string key, int missing)
        {
            int v; return int.TryParse(Get(section, key, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : missing;
        }

        public void Set(string section, string key, object value)
        {
            string line = key + "=" + Convert.ToString(value, CultureInfo.InvariantCulture);
            int end, i = Find(section, key, out end);
            if (i >= 0) lines[i] = line;
            else if (end >= 0) lines.Insert(end, line);
            else
            {
                if (lines.Count > 0 && lines[lines.Count - 1].Trim().Length > 0) lines.Add("");
                lines.Add("[" + section + "]"); lines.Add(line);
            }
        }

        public void Save()
        {
            string tmp = path + ".new";
            File.WriteAllLines(tmp, lines.ToArray(), Encoding.Default);
            if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
        }
    }

    struct Mode { public int W, H, Hz; }

    static class Screens
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
            public short SpecVersion, DriverVersion, Size, DriverExtra;
            public int Fields, X, Y, Orientation, FixedOutput;
            public short Color, Duplex, YResolution, TTOption, Collate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form;
            public short LogPixels;
            public int BitsPerPel, Width, Height, Flags, Frequency, ICMMethod, ICMIntent, MediaType, DitherType, R1, R2, PanningWidth, PanningHeight;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string device, int mode, ref DEVMODE d);

        public static Mode Test;            // /screen= for pictures of other monitors

        static bool Get(int n, out Mode m)
        {
            var d = new DEVMODE(); d.Size = (short)Marshal.SizeOf(typeof(DEVMODE));
            bool ok = EnumDisplaySettingsW(null, n, ref d);
            m = new Mode { W = d.Width, H = d.Height, Hz = d.Frequency };
            return ok && d.BitsPerPel == 32;
        }

        public static Mode Current()
        {
            Mode m;
            if (Test.W > 0) return Test;
            if (!Get(-1, out m) || m.W < 640) m = new Mode { W = 1920, H = 1080, Hz = 60 };
            foreach (int f in new[] { 59, 74, 119, 143, 164, 239 }) if (m.Hz == f) m.Hz++;       // Windows cuts 59.94 to 59
            if (m.Hz < 30 || m.Hz > 1000) m.Hz = 60;
            return m;
        }

        // sizes of the main screen, largest first, without the one in use
        public static List<Mode> Sizes()
        {
            var all = new List<Mode>(); Mode m, now = Current();
            for (int i = 0; i < 5000; i++)
            {
                if (!Get(i, out m)) { if (m.W == 0) break; continue; }
                if (m.W < 640 || m.H < 480 || m.W > now.W || m.H > now.H || m.W == now.W && m.H == now.H) continue;
                if (!all.Exists(o => o.W == m.W && o.H == m.H)) all.Add(m);
            }
            all.Sort((a, b) => a.W != b.W ? b.W - a.W : b.H - a.H);
            return all;
        }
    }

    enum Keys4 { Wasd, Arrows, Own }

    sealed class Settings
    {
        public const string SteamId = "384570";
        public const string Original = "game.cfg.original";      // in PatchFolder: the file before the first change, put back by the uninstaller
        public readonly string Game;
        public string IniPath { get { return Path.Combine(Game, @"System\ZanZarahHD.ini"); } }
        public string CfgPath { get { return Path.Combine(Game, @"Configs\game.cfg"); } }
        public string PatchFolder { get { return Path.Combine(Game, @"System\ZanZarahHD"); } }

        // ZanZarahHD.ini
        public int Width, Height, Fov, UiSize;
        public string Fps, Sound;
        public bool Modern;
        // game.cfg
        public bool HasCfg, Fresh;
        public int[] Details = { 4, 2, 3, 2, 1 };
        public static readonly int[] Top = { 4, 2, 3, 2, 1 };
        public Keys4 Walk;
        public bool MouseUp;
        // launcher
        public bool UpdateCheck = true;
        public string Language;

        string loaded;

        public Settings(string game) { Game = game; Load(); }

        public bool Installed { get { return File.Exists(Path.Combine(Game, @"System\version.dll")); } }
        public string PatchVersion
        {
            get { try { var v = FileVersionInfo.GetVersionInfo(Path.Combine(Game, @"System\version.dll")); return v.FileMajorPart + "." + v.FileMinorPart + "." + v.FileBuildPart; } catch (Exception) { return null; } }
        }

        public void Load()
        {
            var i = new Ini(IniPath);
            Width = i.Int("Display", "Width", 0); Height = i.Int("Display", "Height", 0);
            if (Width < 640 || Height < 480 || Width > 16384 || Height > 16384) Width = Height = 0;
            Fov = i.Int("Display", "Fov", 0); if (Fov != 0) Fov = Math.Max(50, Math.Min(150, Fov));
            UiSize = i.Int("Display", "UISize", 100);
            int n; string f = i.Get("Display", "FpsLimit", "Monitor");
            Fps = int.TryParse(f, out n) && n >= 0 ? (n <= 1000 ? n : 60).ToString(CultureInfo.InvariantCulture) : "Monitor";
            // without an entry the patch leaves the old sound alone
            string s = i.Get("Sound", "Output", File.Exists(IniPath) ? "Windows" : "Headphones").ToLowerInvariant();
            Sound = s.StartsWith("h") ? "Headphones" : s.StartsWith("s") ? "Speakers" : "Windows";
            Modern = i.Int("Input", "ModernDefaults", 1) != 0;
            UpdateCheck = i.Int("Launcher", "UpdateCheck", 1) != 0;
            Language = i.Get("Display", "Language", "").ToLowerInvariant();

            HasCfg = false; Fresh = false;
            try
            {
                var c = GameCfg.Load(CfgPath);
                HasCfg = true; Fresh = c.Fresh;
                Details = Read(c);
                if (Fresh && i.Int("Graphics", "MaxDetails", 1) != 0 && Shipped(Details)) Details = (int[])Top.Clone();
                Walk = c.WalksWithWasd ? Keys4.Wasd : c.WalksWithArrows ? Keys4.Arrows : Keys4.Own;
                MouseUp = c.MouseUpLooksUp;
            }
            catch (Exception) { }
            loaded = Mark();
        }

        static int[] Read(GameCfg c) { return new[] { c.Particles, c.World, c.Shadows, c.Effects, c.ExtraGeometry ? 1 : 0 }; }
        static bool Shipped(int[] d) { return Same(d, new[] { 2, 1, 1, 1, 0 }); }
        static bool Same(int[] a, int[] b) { for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }
        public bool AllDetails { get { return Same(Details, Top); } }

        string Mark() { return string.Join("|", new object[] { Width, Height, Fov, UiSize, Fps, Sound, Modern, string.Join(",", Array.ConvertAll(Details, d => d.ToString())), Walk, MouseUp }); }
        public bool Changed { get { return Mark() != loaded; } }

        // Writes what was changed. Throws if a file cannot be written.
        public void Save()
        {
            var i = new Ini(IniPath);
            i.Set("Display", "Width", Width); i.Set("Display", "Height", Height); i.Set("Display", "Fov", Fov); i.Set("Display", "UISize", UiSize);
            i.Set("Display", "FpsLimit", Fps);
            i.Set("Sound", "Output", Sound);
            i.Set("Input", "ModernDefaults", Modern ? 1 : 0);
            if (HasCfg)
            {
                // read again: the player may have changed something in the game
                var c = GameCfg.Load(CfgPath); byte[] before = c.ToArray();
                // a fresh file stays as shipped as long as the patch sets the highest levels itself
                bool byPatch = c.Fresh && AllDetails && Shipped(Read(c));
                if (c.Fresh) i.Set("Graphics", "MaxDetails", AllDetails ? 1 : 0);
                if (!byPatch) { c.Particles = Details[0]; c.World = Details[1]; c.Shadows = Details[2]; c.Effects = Details[3]; c.ExtraGeometry = Details[4] != 0; }
                if (!c.Fresh && !Fresh)
                {
                    if (Walk == Keys4.Wasd) c.SetWasd(); else if (Walk == Keys4.Arrows) c.SetArrows();
                    c.MouseUpLooksUp = MouseUp;
                }
                if (!Equal(before, c.ToArray()))
                {
                    Directory.CreateDirectory(PatchFolder);
                    c.Save(CfgPath, Path.Combine(PatchFolder, Original));
                }
            }
            i.Save();
            loaded = Mark();
        }

        static bool Equal(byte[] a, byte[] b) { if (a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }

        // settings of the launcher itself, stored at once
        public void SaveLauncher()
        {
            var i = new Ini(IniPath);
            i.Set("Launcher", "UpdateCheck", UpdateCheck ? 1 : 0);
            if (Language != "") i.Set("Display", "Language", Language);
            i.Save();
        }

        // ---- same rules as the patch ----
        public Mode Picture { get { var m = Screens.Current(); if (Width > 0) { m.W = Width; m.H = Height; } return m; } }
        public int FovAuto { get { var m = Picture; return (int)(2 * Math.Atan(0.75 * m.W / m.H) * 180 / Math.PI + 0.5); } }
        public int FovLow { get { return Math.Max(60, FovAuto - 30); } }
        public int FovHigh { get { return Math.Min(150, FovAuto + 20); } }

        public double Scale(int percent)
        {
            var m = Picture;
            double s = Math.Floor(m.H / 720.0 * percent / 100.0 * 4 + 0.5) / 4, most = Math.Min(m.W / 640.0, m.H / 480.0);
            if (s > most) s = Math.Floor(most * 4) / 4;
            return Math.Max(1, s);
        }

        // one percentage for every size that really differs
        public List<int> UiSizes()
        {
            var m = Picture; var list = new List<int>(); double most = Math.Floor(Math.Min(m.W / 640.0, m.H / 480.0) * 4) / 4;
            for (double s = 1; s <= Math.Max(1, most); s += 0.25) list.Add(Scale(100) == s ? 100 : (int)Math.Round(s * 72000 / m.H));
            return list;
        }

        // ---- the game ----
        public bool Running
        {
            get
            {
                foreach (var p in Process.GetProcessesByName("zanthp"))
                    using (p)
                        try { if (p.MainModule.FileName.StartsWith(Game.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return true; }
                        catch (Exception) { return true; }
                return false;
            }
        }

        // Steam starts its own installation, whatever folder the launcher sits in
        public bool FromSteam
        {
            get
            {
                try { return File.Exists(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Game.TrimEnd('\\'))), "appmanifest_" + SteamId + ".acf")); }
                catch (Exception) { return false; }
            }
        }

        public static bool IsGame(string dir)
        {
            try { return !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, @"System\zanthp.exe")); } catch (Exception) { return false; }
        }

        // the launcher's own folder, otherwise the installation Steam knows
        public static string FindGame()
        {
            string own = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            if (IsGame(own)) return own;
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                try
                {
                    using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (var k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App " + SteamId))
                        if (k != null && IsGame(k.GetValue("InstallLocation") as string)) return ((string)k.GetValue("InstallLocation")).TrimEnd('\\');
                }
                catch (Exception) { }
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    string steam = k == null ? null : k.GetValue("SteamPath") as string;
                    if (steam != null)
                        foreach (var l in File.ReadAllLines(Path.Combine(steam, @"steamapps\libraryfolders.vdf"), Encoding.UTF8))
                        {
                            var p = l.Trim().Split('"');
                            if (p.Length < 4 || p[1] != "path") continue;
                            string d = Path.Combine(p[3].Replace(@"\\", @"\"), @"steamapps\common\ZanZarah");
                            if (IsGame(d)) return d;
                        }
                }
            }
            catch (Exception) { }
            return null;
        }
    }
}
