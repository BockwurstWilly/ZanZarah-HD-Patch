// Installs, updates and removes the patch. It only adds files: the launcher in the game folder, the patch in System and
// everything else in System\ZanZarahHD. files.txt lists what was added. A file of the same name that was there before is
// kept in System\ZanZarahHD\backup and put back, and so is game.cfg: after removal the folder is as it was.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace ZanZarahHD
{
    enum Found { Nothing, OtherVersion, Game }

    sealed class Installer
    {
        public const string Launcher = "ZanZarahHD.exe", SetupName = "ZanZarahHD_Setup.exe", Own = @"System\ZanZarahHD";
        const string GameHash = "1e90cb72ab83c88c74bf3488d9c9e56dd9fd18abf6e66c4fe98f375b9f6e2cdc";      // zanthp.exe 1.010 as Steam delivers it
        // tests use an entry of their own (see Links), so they never touch a real installation
        static readonly string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ZanZarahHD" + (Links.Testing ? "_Test" : "");
        const string Ini = @"System\ZanZarahHD.ini", Cfg = @"Configs\game.cfg";
        static readonly string[] Made = { @"System\ZanZarahHD.log", @"System\ZanZarahHD_motion.csv", @"System\ZanZarahHD.ini.new", @"Configs\game.cfg.new" };    // written while playing or by the launcher

        readonly string dir; readonly Action<string, int> tell;
        public Installer(string game, Action<string, int> progress) { dir = Path.GetFullPath(game).TrimEnd('\\'); tell = progress; }

        string At(string relative) { return Path.Combine(dir, relative); }
        string ListFile { get { return At(Own + @"\files.txt"); } }
        static string S(string de, string en) { return T.S(de, en); }

        public static Found Look(string game)
        {
            try
            {
                string exe = Path.Combine(game, @"System\zanthp.exe");
                if (string.IsNullOrEmpty(game) || !File.Exists(exe)) return Found.Nothing;
                using (var sha = SHA256.Create()) using (var f = File.OpenRead(exe))
                    return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").Equals(GameHash, StringComparison.OrdinalIgnoreCase) ? Found.Game : Found.OtherVersion;
            }
            catch (Exception) { return Found.Nothing; }
        }

        // version of the installed patch, or null
        public static string Installed(string game)
        {
            if (string.IsNullOrEmpty(game) || !File.Exists(Path.Combine(game, Own, "files.txt"))) return null;
            try { var v = FileVersionInfo.GetVersionInfo(Path.Combine(game, Launcher)); return v.FileMajorPart + "." + v.FileMinorPart + "." + v.FileBuildPart; } catch (Exception) { return "?"; }
        }

        public static bool CanWrite(string game)
        {
            foreach (var d in new[] { game, Path.Combine(game, "System"), Path.Combine(game, "Configs") })
                try { string t = Path.Combine(d, "zzhd" + Process.GetCurrentProcess().Id + ".tmp"); using (File.Create(t, 1, FileOptions.DeleteOnClose)) { } }
                catch (Exception) { return false; }
            return true;
        }

        bool Runs(string exe)
        {
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
                using (p)
                    try { if (string.Equals(p.MainModule.FileName, At(exe), StringComparison.OrdinalIgnoreCase)) return true; } catch (Exception) { }
            return false;
        }

        void NothingRuns()
        {
            if (Runs(@"System\zanthp.exe")) throw new InvalidOperationException(S("ZanZarah läuft noch. Bitte beende zuerst das Spiel.", "ZanZarah is still running. Please quit the game first."));
            // after an update or "remove" the launcher closes by itself
            for (int i = 0; Runs(Launcher); i++) { if (i == 32) throw new InvalidOperationException(S("Bitte schließe zuerst den Launcher.", "Please close the launcher first.")); Thread.Sleep(250); }
        }

        // ---- files ----

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool DeleteFileW(string f);

        static void Write(string path, byte[] data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".new";
            File.WriteAllBytes(tmp, data);
            if (File.Exists(path)) { File.SetAttributes(path, FileAttributes.Normal); File.Delete(path); }
            File.Move(tmp, path);
            DeleteFileW(path + ":Zone.Identifier");
        }

        // a virus scanner or a closing program may hold a file for a moment
        static void Patiently(Action work)
        {
            for (int i = 0; ; i++)
                try { work(); return; }
                catch (IOException) { if (i == 20) throw; Thread.Sleep(200); }
                catch (UnauthorizedAccessException) { if (i == 20) throw; Thread.Sleep(200); }
        }
        static void Delete(string path) { if (File.Exists(path)) Patiently(delegate { File.SetAttributes(path, FileAttributes.Normal); File.Delete(path); }); }

        List<string> Listed()
        {
            var l = new List<string>();
            if (File.Exists(ListFile)) foreach (var s in File.ReadAllLines(ListFile, Encoding.UTF8)) if (Safe(s)) l.Add(s.Trim());
            return l;
        }
        // the list only ever names files inside the game folder
        bool Safe(string s) { s = s.Trim(); return s.Length > 0 && s[0] != ';' && !Path.IsPathRooted(s) && Path.GetFullPath(At(s)).StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase); }

        static SortedDictionary<string, byte[]> Payload()
        {
            var all = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase); var a = Assembly.GetExecutingAssembly();
            foreach (var n in a.GetManifestResourceNames())
                if (n.StartsWith("payload/"))
                    using (var g = new GZipStream(a.GetManifestResourceStream(n), CompressionMode.Decompress)) using (var m = new MemoryStream()) { g.CopyTo(m); all[n.Substring(8).Replace('/', '\\')] = m.ToArray(); }
            if (all.Count < 5) throw new InvalidDataException(S("Das Setup ist beschädigt. Bitte lade es neu herunter.", "The setup is damaged. Please download it again."));
            return all;
        }

        string Backup(string relative) { return At(Own + @"\backup\" + relative); }
        static bool Ours(string path) { try { return (FileVersionInfo.GetVersionInfo(path).ProductName ?? "").StartsWith("ZanZarah HD"); } catch (Exception) { return false; } }

        // ---- install and update ----

        public void Install(bool desktop, bool menu)
        {
            tell(S("Spiel wird geprüft …", "Checking the game …"), 2);
            var found = Look(dir);
            if (found == Found.Nothing) throw new InvalidOperationException(S("In diesem Ordner liegt kein ZanZarah.", "ZanZarah is not in this folder."));
            if (found == Found.OtherVersion) throw new InvalidOperationException(S("Diese Fassung von ZanZarah wird nicht unterstützt. Der HD-Patch ist für die Steam-Fassung 1.010.", "This version of ZanZarah is not supported. The HD patch is made for the Steam version 1.010."));
            NothingRuns();
            var files = Payload(); var before = Listed(); bool first = !File.Exists(ListFile);

            Directory.CreateDirectory(At(Own));
            if (first && File.Exists(At(Cfg)) && !File.Exists(At(Own + "\\" + Settings.Original))) File.Copy(At(Cfg), At(Own + "\\" + Settings.Original));

            // known before anything is written: an interrupted installation can still be removed
            var list = new List<string>(before); foreach (var f in files.Keys) if (!list.Exists(o => Same(o, f))) list.Add(f);
            foreach (var f in files.Keys)
                if (!before.Exists(o => Same(o, f)) && File.Exists(At(f)) && !Ours(At(f)) && !Same(f, Ini) && !f.StartsWith(Own + "\\", StringComparison.OrdinalIgnoreCase) && !File.Exists(Backup(f)))
                { Directory.CreateDirectory(Path.GetDirectoryName(Backup(f))); File.Copy(At(f), Backup(f)); }
            SaveList(list);

            int n = 0;
            foreach (var f in files)
            {
                tell(S("Dateien werden kopiert …", "Copying files …"), 10 + 70 * n++ / files.Count);
                if (Same(f.Key, Ini)) { Merge(f.Value); continue; }
                string to = At(f.Key); byte[] data = f.Value; Patiently(delegate { Write(to, data); });
            }
            // files of an older version that are no longer needed
            foreach (var f in before) if (!files.ContainsKey(f) && !Same(f, Own + "\\" + SetupName)) TakeBack(f);
            foreach (var f in Made) if (f.EndsWith(".new")) Delete(At(f));

            tell(S("Einträge werden angelegt …", "Creating entries …"), 84);
            string self = Assembly.GetExecutingAssembly().Location, copy = At(Own + "\\" + SetupName);
            if (!Same(self, copy)) Patiently(delegate { Write(copy, File.ReadAllBytes(self)); });
            list = new List<string>(files.Keys); list.Add(Own + "\\" + SetupName); SaveList(list);

            if (desktop) Links.Create(Links.Desktop, At(Launcher)); else Links.Remove(Links.Desktop, dir);
            if (menu) Links.Create(Links.Menu, At(Launcher)); else Links.Remove(Links.Menu, dir);
            long size = new FileInfo(copy).Length; foreach (var d in files.Values) size += d.Length;
            using (var k = Registry.CurrentUser.CreateSubKey(Key))
            {
                k.SetValue("DisplayName", "ZanZarah HD Patch"); k.SetValue("DisplayVersion", Program.Version); k.SetValue("Publisher", "BockwurstWilly");
                k.SetValue("InstallLocation", dir); k.SetValue("DisplayIcon", At(Launcher));
                k.SetValue("UninstallString", "\"" + copy + "\" /uninstall"); k.SetValue("QuietUninstallString", "\"" + copy + "\" /uninstall /silent");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord); k.SetValue("NoRepair", 1, RegistryValueKind.DWord); k.SetValue("EstimatedSize", (int)(size / 1024), RegistryValueKind.DWord);
                Wine.Add(k);
            }
            tell(S("Fertig.", "Done."), 100);
        }

        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        void SaveList(List<string> l) { var t = new List<string>(l); t.Insert(0, "; ZanZarah HD Patch " + Program.Version + " - files added to the game folder"); Write(ListFile, new UTF8Encoding(false).GetBytes(string.Join("\r\n", t.ToArray()) + "\r\n")); }

        // the player's settings stay, entries a new version brings along are added
        void Merge(byte[] fresh)
        {
            if (!File.Exists(At(Ini)))
            {
                Write(At(Ini), fresh);
                var i = new Ini(At(Ini)); i.Set("Display", "Language", T.German ? "de" : "en"); i.Save();
                return;
            }
            var have = new Ini(At(Ini)); string section = "";
            foreach (var raw in Encoding.Default.GetString(fresh).Split('\n'))
            {
                string l = raw.Trim(); int eq = l.IndexOf('=');
                if (l.StartsWith("[")) section = l.Trim('[', ']');
                else if (eq > 0 && l[0] != ';' && have.Get(section, l.Substring(0, eq), null) == null) have.Set(section, l.Substring(0, eq), l.Substring(eq + 1));
            }
            have.Save();
        }

        void TakeBack(string relative)
        {
            Delete(At(relative)); Delete(At(relative) + ".new");        // the second one only after an interrupted installation
            if (File.Exists(Backup(relative))) { Patiently(delegate { File.Copy(Backup(relative), At(relative)); }); Delete(Backup(relative)); }
        }

        // ---- remove ----

        public void Remove(bool keepSettings)
        {
            if (!File.Exists(ListFile)) throw new InvalidOperationException(S("Hier ist kein HD-Patch installiert.", "No HD patch is installed here."));
            tell(S("HD-Patch wird entfernt …", "Removing the HD patch …"), 5);
            NothingRuns();
            var list = Listed(); int n = 0;
            string cfg = At(Own + "\\" + Settings.Original);
            if (!keepSettings && File.Exists(cfg)) Patiently(delegate { Write(At(Cfg), File.ReadAllBytes(cfg)); });
            foreach (var f in list) { tell(S("HD-Patch wird entfernt …", "Removing the HD patch …"), 10 + 70 * n++ / list.Count); TakeBack(f); }
            foreach (var f in Made) Delete(At(f));
            Delete(cfg); Links.Remove(Links.Desktop, dir); Links.Remove(Links.Menu, dir);
            try
            {
                bool mine;
                using (var k = Registry.CurrentUser.OpenSubKey(Key))
                {
                    mine = k != null && Same((k.GetValue("InstallLocation") as string ?? "").TrimEnd('\\'), dir);
                    if (mine) Wine.Remove(k);
                }
                if (mine) Registry.CurrentUser.DeleteSubKeyTree(Key, false);
            }
            catch (Exception) { }
            Delete(ListFile); Delete(ListFile + ".new"); Empty(At(Own));
            tell(S("Entfernt.", "Removed."), 100);
        }

        // folders go only when nothing is left in them
        static void Empty(string folder)
        {
            if (!Directory.Exists(folder)) return;
            foreach (var d in Directory.GetDirectories(folder)) Empty(d);
            if (Directory.GetFileSystemEntries(folder).Length == 0) Patiently(delegate { if (Directory.Exists(folder)) Directory.Delete(folder); });
        }
    }
}
