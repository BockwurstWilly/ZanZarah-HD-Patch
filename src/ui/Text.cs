using System;
using System.Globalization;

namespace ZanZarahHD
{
    static class T
    {
        public static bool German = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";
        public static string S(string de, string en) { return German ? de : en; }
    }

    // /name or /name=value
    static class Args
    {
        public static string Get(string[] args, string name)
        {
            foreach (var a in args)
            {
                if (string.Equals(a, "/" + name, StringComparison.OrdinalIgnoreCase)) return "";
                if (a.StartsWith("/" + name + "=", StringComparison.OrdinalIgnoreCase)) return a.Substring(name.Length + 2).Trim('"');
            }
            return null;
        }
    }
}
