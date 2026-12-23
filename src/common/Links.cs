// Shortcuts on the desktop and in the start menu. Only those that point into the given game folder are ever touched.
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace ZanZarahHD
{
    static class Links
    {
        const string Name = "ZanZarah HD.lnk";

        // ZANZARAHHD_LINKS=<folder> redirects both places for tests
        public static bool Testing { get { return !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ZANZARAHHD_LINKS")); } }
        static string Place(Environment.SpecialFolder f, string test)
        {
            var env = Environment.GetEnvironmentVariable("ZANZARAHHD_LINKS");
            if (string.IsNullOrEmpty(env)) return Environment.GetFolderPath(f);
            return Directory.CreateDirectory(Path.Combine(env, test)).FullName;
        }
        public static string Desktop { get { return Place(Environment.SpecialFolder.DesktopDirectory, "desktop"); } }
        public static string Menu { get { return Place(Environment.SpecialFolder.Programs, "menu"); } }

        static T1 With<T1>(string link, Func<dynamic, T1> work)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            try { dynamic l = shell.CreateShortcut(link); try { return work(l); } finally { Marshal.FinalReleaseComObject(l); } }
            finally { Marshal.FinalReleaseComObject(shell); }
        }

        public static bool Has(string folder, string game)
        {
            string link = Path.Combine(folder, Name);
            try
            {
                if (!File.Exists(link)) return false;
                string target = With<string>(link, l => l.TargetPath);
                return !string.IsNullOrEmpty(target) && Path.GetFullPath(target).StartsWith(Path.GetFullPath(game).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        public static void Create(string folder, string target)
        {
            With<bool>(Path.Combine(folder, Name), l => { l.TargetPath = target; l.WorkingDirectory = Path.GetDirectoryName(target); l.Description = "ZanZarah HD"; l.Save(); return true; });
        }

        public static void Remove(string folder, string game) { if (Has(folder, game)) File.Delete(Path.Combine(folder, Name)); }
    }
}
