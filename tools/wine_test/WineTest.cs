// Checks src\common\Wine.cs on Windows with a registry key of its own (see Links.Testing). Exit code = number of problems.
using System;
using Microsoft.Win32;
using ZanZarahHD;

static class WineTest
{
    const string Root = @"Software\Wine_ZanZarahHD_Test", Over = Root + @"\AppDefaults\zanthp.exe\DllOverrides", Entry = @"Software\ZanZarahHD_WineTest";
    static int bad;
    static void Ok(string what, bool good) { if (!good) bad++; Console.WriteLine((good ? "ok    " : "FAIL  ") + what); }
    static string Now()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(Over))
        {
            if (k == null) return "-";
            var n = k.GetValueNames(); Array.Sort(n, StringComparer.Ordinal); return string.Join(";", Array.ConvertAll(n, x => x + "=" + k.GetValue(x)));
        }
    }
    static void With(Action<RegistryKey> work) { using (var k = Registry.CurrentUser.CreateSubKey(Entry)) work(k); }
    static void Set(string n, string v) { using (var k = Registry.CurrentUser.CreateSubKey(Over)) k.SetValue(n, v); }
    static void Clean() { Registry.CurrentUser.DeleteSubKeyTree(Root, false); Registry.CurrentUser.DeleteSubKeyTree(Entry, false); }

    static int Main()
    {
        Ok("Windows is not taken for Wine", !Wine.Here);                       // the real check, before the test mode is on
        Environment.SetEnvironmentVariable("ZANZARAHHD_LINKS", System.IO.Path.GetTempPath());
        return Run();
    }
    static int Run()
    {
        const string both = "dsound=native,builtin;version=native,builtin";
        Clean();
        try
        {
            With(Wine.Add); Ok("Windows: nothing written", Now() == "-");
            Environment.SetEnvironmentVariable("ZANZARAHHD_WINE", "1");
            With(Wine.Add); Ok("both entries", Now() == both);
            With(Wine.Add); Ok("update changes nothing", Now() == both);
            With(Wine.Remove); Ok("removed with the empty keys", Now() == "-" && Registry.CurrentUser.OpenSubKey(Root + @"\AppDefaults\zanthp.exe") == null);
            Clean(); Set("version", "native"); Set("ddraw", "native,builtin");
            With(Wine.Add); Ok("entries of the player left alone", Now() == "ddraw=native,builtin;dsound=native,builtin;version=native");
            With(Wine.Add); With(Wine.Remove); Ok("and still there after removal", Now() == "ddraw=native,builtin;version=native");
            Clean(); With(Wine.Add); Set("dsound", "builtin"); With(Wine.Remove); Ok("entry changed later by the player stays", Now() == "dsound=builtin");
            Clean(); With(Wine.Remove); Ok("remove without entries", Now() == "-");
        }
        finally { Clean(); }
        Console.WriteLine(bad + " problems"); return bad;
    }
}
