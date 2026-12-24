// Linux: Wine and Proton prefer their own version.dll and dsound.dll to the ones of a program, so the patch would never be
// loaded. The setup asks for ours, for zanthp.exe only: HKCU\Software\Wine\AppDefaults\zanthp.exe\DllOverrides.
// Entries that were there before are left alone and stay after removal. On Windows nothing is written.
using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ZanZarahHD
{
    static class Wine
    {
        static readonly string[] Dlls = { "version", "dsound" };
        const string Ours = "native,builtin", Mark = "WineOverrides";
        // tests on Windows (see Links) use a key of their own
        static string Apps { get { return @"Software\Wine" + (Links.Testing ? "_ZanZarahHD_Test" : "") + @"\AppDefaults"; } }
        static string App { get { return Apps + @"\zanthp.exe"; } }
        static string Key { get { return App + @"\DllOverrides"; } }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)] static extern IntPtr GetProcAddress(IntPtr module, string name);

        // ZANZARAHHD_WINE=1 pretends in tests
        public static bool Here
        {
            get
            {
                if (Links.Testing) return Environment.GetEnvironmentVariable("ZANZARAHHD_WINE") == "1";
                try { return GetProcAddress(GetModuleHandleW("ntdll.dll"), "wine_get_version") != IntPtr.Zero; } catch (Exception) { return false; }
            }
        }

        // entry: the patch's own registry entry, which remembers what was added
        public static void Add(RegistryKey entry)
        {
            if (!Here) return;
            string added = entry.GetValue(Mark) as string ?? "";
            using (var k = Registry.CurrentUser.CreateSubKey(Key))
                foreach (var d in Dlls)
                    if (k.GetValue(d) == null) { k.SetValue(d, Ours); if (!Listed(added, d)) added += (added == "" ? "" : ",") + d; }
            if (added != "") entry.SetValue(Mark, added);
        }

        public static void Remove(RegistryKey entry)
        {
            string added = entry.GetValue(Mark) as string;
            if (string.IsNullOrEmpty(added)) return;
            using (var k = Registry.CurrentUser.OpenSubKey(Key, true))
                if (k != null) foreach (var d in Dlls) if (Listed(added, d) && (k.GetValue(d) as string) == Ours) k.DeleteValue(d, false);
            foreach (var key in new[] { Key, App }) DropEmpty(key);
        }

        static bool Listed(string list, string name) { return Array.IndexOf(list.Split(','), name) >= 0; }
        static void DropEmpty(string key)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(key)) if (k == null || k.ValueCount + k.SubKeyCount > 0) return;
            Registry.CurrentUser.DeleteSubKey(key, false);
        }
    }
}
