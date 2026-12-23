// Update from the releases on GitHub: look, download to %TEMP%, compare the SHA-256, start the setup.
// Expected from the setup: ZanZarahHD_Setup.exe and files.txt in System\ZanZarahHD, and the switches
// /install /silent /restart /waitpid=<launcher> /dir="<game>" [/nodesktop] [/nostartmenu] [/lang=de|en].
// ZANZARAHHD_UPDATE_URL replaces the address for tests (JSON as GitHub's API returns it).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace ZanZarahHD
{
    sealed class UpdateInfo
    {
        public Version Version;
        public string Tag, PageUrl, SetupUrl, ShaUrl, Sha256;
    }

    static class Updater
    {
        public const string Repo = "BockwurstWilly/ZanZarah-HD-Patch";
        public const string SetupAsset = "ZanZarahHD_Setup.exe";
        public static string ReleasesPage { get { return "https://github.com/" + Repo + "/releases"; } }

        static string ApiUrl
        {
            get { var env = Environment.GetEnvironmentVariable("ZANZARAHHD_UPDATE_URL"); return string.IsNullOrEmpty(env) ? "https://api.github.com/repos/" + Repo + "/releases/latest" : env; }
        }

        static Version Current { get { return Parse(Program.Version); } }

        static Version Parse(string s)
        {
            Version v;
            return Version.TryParse((s ?? "").Trim().TrimStart('v', 'V'), out v) ? new Version(v.Major, v.Minor, Math.Max(v.Build, 0)) : null;
        }

        public static string SetupCopy(Settings s) { return Path.Combine(s.PatchFolder, SetupAsset); }
        // only an installed patch can update itself
        public static bool CanInstall(Settings s) { return File.Exists(SetupCopy(s)) && File.Exists(Path.Combine(s.PatchFolder, "files.txt")); }

        static WebClient Client()
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;     // TLS 1.2
            var c = new WebClient();
            c.Headers[HttpRequestHeader.UserAgent] = "ZanZarahHD-Launcher/" + Program.Version;      // nothing about the player
            c.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
            return c;
        }

        /// <summary>The latest release if it is newer than this launcher, otherwise null. Throws on network errors.</summary>
        public static UpdateInfo Check()
        {
            string json;
            using (var c = Client())
                json = c.DownloadString(ApiUrl);
            var root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (root == null)
                throw new InvalidDataException("no release information");
            if (Str(root, "draft") == "True" || Str(root, "prerelease") == "True")
                return null;
            var tag = Str(root, "tag_name");
            var v = Parse(tag);
            if (v == null || v <= Current)
                return null;
            var info = new UpdateInfo { Version = v, Tag = tag, PageUrl = Str(root, "html_url") ?? ReleasesPage };
            var assets = root.ContainsKey("assets") ? root["assets"] as IEnumerable : null;
            if (assets != null)
                foreach (var o in assets)
                {
                    var a = o as Dictionary<string, object>;
                    if (a == null)
                        continue;
                    var name = Str(a, "name");
                    if (string.Equals(name, SetupAsset, StringComparison.OrdinalIgnoreCase))
                        info.SetupUrl = Str(a, "browser_download_url");
                    if (string.Equals(name, SetupAsset + ".sha256", StringComparison.OrdinalIgnoreCase))
                        info.ShaUrl = Str(a, "browser_download_url");
                }
            // the release notes name the checksum: "SHA-256 of `ZanZarahHD_Setup.exe`: `2BC4...`"
            var m = Regex.Match(Str(root, "body") ?? "", @"SHA-?256[^\n]*?\b([0-9A-Fa-f]{64})\b");
            if (m.Success)
                info.Sha256 = m.Groups[1].Value.ToUpperInvariant();
            return info;
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            object o;
            return d.TryGetValue(key, out o) && o != null ? Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture) : null;
        }

        /// <summary>Downloads and checks the setup; returns its path in %TEMP%. progress gets 0..100.</summary>
        public static string Download(UpdateInfo info, Action<int> progress)
        {
            if (string.IsNullOrEmpty(info.SetupUrl))
                throw new InvalidDataException(T.S("Dieser Version fehlt das Setup.", "This release has no setup."));
            var folder = Path.Combine(Path.GetTempPath(), "ZanZarahHD_Update");
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, SetupAsset);
            if (File.Exists(path))
                File.Delete(path);
            string expected = null;
            using (var c = Client())
            {
                if (!string.IsNullOrEmpty(info.ShaUrl))
                {
                    var m = Regex.Match(c.DownloadString(info.ShaUrl), @"\b([0-9A-Fa-f]{64})\b");
                    if (m.Success)
                        expected = m.Groups[1].Value.ToUpperInvariant();
                }
                if (expected == null)
                    expected = info.Sha256;
                if (expected == null)
                    throw new InvalidDataException(T.S("Dieser Version fehlt die Prüfsumme.", "This release has no checksum."));
                var done = new System.Threading.ManualResetEvent(false);
                Exception error = null;
                c.DownloadProgressChanged += (o, e) => { if (progress != null) progress(e.ProgressPercentage); };
                c.DownloadFileCompleted += (o, e) => { error = e.Error; done.Set(); };
                c.DownloadFileAsync(new Uri(info.SetupUrl), path);
                done.WaitOne();
                if (error != null)
                    throw error;
            }
            string actual;
            using (var sha = SHA256.Create())
            using (var f = File.OpenRead(path))
                actual = BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "");
            if (actual != expected)
            {
                File.Delete(path);
                throw new InvalidDataException(T.S("Die Prüfsumme stimmt nicht. Es wurde nichts installiert.", "The checksum does not match. Nothing was installed."));
            }
            return path;
        }

        // The caller closes the launcher right after. Shortcuts the player deleted stay away.
        public static void StartSetup(string setup, Settings s, string lang)
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), menu = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            var args = "/install /silent /restart /waitpid=" + Process.GetCurrentProcess().Id + " /dir=\"" + s.Game.TrimEnd('\\') + "\" /lang=" + lang;
            if (!AnyLink(desktop, s.Game)) args += " /nodesktop";
            if (!AnyLink(menu, s.Game)) args += " /nostartmenu";
            Process.Start(new ProcessStartInfo(setup, args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(setup) });
        }

        public static int Silent(Settings s)
        {
            string log = Path.Combine(Path.GetTempPath(), "ZanZarahHD_Update.log");
            try
            {
                var u = Check();
                if (u == null) { File.WriteAllText(log, "no newer release"); return 2; }
                if (!CanInstall(s)) throw new InvalidOperationException("not installed by the setup");
                if (s.Running) throw new InvalidOperationException("the game is running");
                StartSetup(Download(u, null), s, T.German ? "de" : "en");
                File.WriteAllText(log, "setup started: " + u.Tag); return 0;
            }
            catch (Exception e) { try { File.WriteAllText(log, "error: " + e.Message); } catch (Exception) { } return 1; }
        }

        static bool AnyLink(string folder, string dir)
        {
            try { foreach (var f in Directory.GetFiles(folder, "*ZanZarah*.lnk", SearchOption.AllDirectories)) if (PointsInto(f, dir)) return true; }
            catch (Exception) { }
            return false;
        }

        static bool PointsInto(string lnk, string dir)
        {
            if (!File.Exists(lnk))
                return false;
            dynamic shell = null;
            try
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic sc = shell.CreateShortcut(lnk);
                string target = sc.TargetPath;
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(sc);
                var root = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
                return !string.IsNullOrEmpty(target) && Path.GetFullPath(target).StartsWith(root, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return false;
            }
            finally
            {
                if (shell != null)
                    System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
            }
        }
    }
}
