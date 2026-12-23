using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;

namespace Lehim
{
    /// <summary>
    /// Arayüz dili. Kaynak dil Türkçedir: kodda geçen Türkçe metin aynı zamanda çeviri anahtarıdır.
    /// Yeni dil eklemek için assets/lang klasörüne "xx.json" koymak yeter, kod değişmez.
    /// </summary>
    public static class L
    {
        const string Prefix = "lang.";
        static Dictionary<string, string> _map = new Dictionary<string, string>();
        public static string Code = "tr";
        public static CultureInfo Culture = CultureInfo.GetCultureInfo("tr-TR");

        public static IEnumerable<string> Available
        {
            get
            {
                return new[] { "tr" }.Concat(Assembly.GetExecutingAssembly().GetManifestResourceNames()
                    .Where(n => n.StartsWith(Prefix) && n.EndsWith(".json")).Select(n => n.Substring(Prefix.Length, n.Length - Prefix.Length - 5)).OrderBy(n => n));
            }
        }
        public static string NativeName(string code)
        {
            string s = CultureInfo.GetCultureInfo(code).NativeName;
            return char.ToUpper(s[0], CultureInfo.GetCultureInfo(code)) + s.Substring(1);
        }

        /// <summary>Boş ayar Windows'un dilini izler; o dil yoksa İngilizce, o da yoksa Türkçe.</summary>
        public static void Use(string setting)
        {
            string want = string.IsNullOrEmpty(setting) ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : setting;
            List<string> have = Available.ToList();
            if (!have.Contains(want)) want = have.Contains("en") ? "en" : "tr";
            Dictionary<string, string> map = new Dictionary<string, string>();
            if (want != "tr")
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(Prefix + want + ".json"))
                using (StreamReader r = new StreamReader(s, Encoding.UTF8)) map = Parse(r.ReadToEnd());
            }
            _map = map; Code = want; Culture = CultureInfo.GetCultureInfo(want == "tr" ? "tr-TR" : want == "en" ? "en-US" : want);
        }
        public static Dictionary<string, string> Parse(string json) { return new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(json); }
        public static void UseMap(string code, Dictionary<string, string> map) { _map = map; Code = code; Culture = CultureInfo.GetCultureInfo(code == "tr" ? "tr-TR" : code); }

        public static string T(string turkish)
        {
            string s; return _map.TryGetValue(turkish, out s) && !string.IsNullOrEmpty(s) ? s : turkish;
        }
        /// <summary>Yer tutuculu metin. Çeviri "tekil|çoğul" yazılırsa ilk sayıya göre seçilir.</summary>
        public static string F(string turkish, params object[] a)
        {
            string s = T(turkish);
            int bar = s.IndexOf('|');
            if (bar >= 0) s = a.Length > 0 && a[0] is int && (int)a[0] == 1 ? s.Substring(0, bar) : s.Substring(bar + 1);
            return string.Format(Culture, s, a);
        }
    }
}
