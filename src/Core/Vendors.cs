using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Lehim
{
    public sealed class MonitorInfo
    {
        public string Name = "", InstanceId = "";
        /// <summary>Monitörün kendi bildirdiği üç harfli üretici kodu (EDID), örneğin GSM = LG.</summary>
        public string Code = "";
        public bool Internal;
        public int Width, Height, Hz, MaxHz;

        static readonly Dictionary<string, string> Brands = new Dictionary<string, string>
        {
            {"LEN","Lenovo"},{"DEL","Dell"},{"GSM","LG"},{"SAM","Samsung"},{"AUS","ASUS"},{"ACI","ASUS"},{"ACR","Acer"},{"GBT","GIGABYTE"},{"AOC","AOC"},
            {"BNQ","BenQ"},{"HWP","HP"},{"HPN","HP"},{"MSI","MSI"},{"PHL","Philips"},{"VSC","ViewSonic"}
        };
        public string Brand { get { string b; return Brands.TryGetValue(Code, out b) ? b : ""; } }
        public string Title
        {
            get
            {
                if (Internal) return L.T("Dahili ekran");
                if (Name.Length == 0) return Brand.Length > 0 ? L.F("{0} monitör", Brand) : L.T("Monitör");
                return Brand.Length == 0 || Text.Fold(Name).Contains(Text.Fold(Brand)) ? Name : Brand + " " + Name;
            }
        }
        /// <summary>WMI'nin verdiği ad: DISPLAY\GSM5BBF\5&amp;1a2b&amp;0&amp;UID4353_0, sondaki sıra numarası atılır.</summary>
        public static string FromWmi(string instanceName) { return Regex.Replace(instanceName ?? "", @"_\d+$", ""); }
        /// <summary>Ekran arabiriminin verdiği yol: \\?\DISPLAY#GSM5BBF#5&amp;1a2b&amp;0&amp;UID4353#{...}, WMI'deki biçime çevrilir.</summary>
        public static string FromPath(string path)
        {
            string[] part = (path ?? "").Split('#');
            return part.Length >= 3 ? "DISPLAY\\" + part[1] + "\\" + part[2] : "";
        }

        /// <summary>Kesirli hızlar yuvarlanır (143,9 Hz, 144 sayılır); bir iki Hz fark için uyarı verilmez.</summary>
        public bool CanGoFaster { get { return Hz > 1 && MaxHz > Hz + 2; } }
    }

    /// <summary>Üreticinin kendi programı. Lehim bunları kurmaz, resmi sayfasını ya da Microsoft Store'u açar.</summary>
    public sealed class VendorApp
    {
        public string scope = "", name = "", store = "", url = "", text = "";
        public string[] match = new string[0], model = new string[0], apps = new string[0];

        public bool InStore { get { return store.Length > 0; } }
        public string Target { get { return InStore ? "ms-windows-store://pdp/?ProductId=" + store : url; } }

        /// <summary>Başlat menüsündeki programlar arasında arar; bulursa açma adresini, yoksa boş döner.</summary>
        public string Installed(IDictionary<string, string> startMenu)
        {
            foreach (string a in apps)
                foreach (KeyValuePair<string, string> k in startMenu)
                    if (Plain(k.Key).Contains(Plain(a))) return k.Value;
            return "";
        }
        static string Plain(string s) { return Regex.Replace(Text.Fold(s), @"[®™]|\((r|tm)\)", ""); }
    }

    public static class Vendors
    {
        public static List<VendorApp> Parse(string json) { return new JavaScriptSerializer().Deserialize<List<VendorApp>>(json); }
        public static List<VendorApp> Load()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("vendors.json"))
            using (StreamReader r = new StreamReader(s, Encoding.UTF8)) return Parse(r.ReadToEnd());
        }

        static bool Word(string text, string word) { return Regex.IsMatch(Text.Fold(text), @"(?<![a-z0-9])" + Regex.Escape(Text.Fold(word)) + @"(?![a-z0-9])"); }

        public static List<VendorApp> ForPc(IEnumerable<VendorApp> all, Inventory v)
        {
            // Toplama bilgisayarda marka boş gelir, o zaman anakartın üreticisine bakılır.
            string maker = v.PcMaker.Length > 0 ? v.PcMaker : v.Board;
            return all.Where(a => a.scope == "pc" && a.match.Any(m => Word(maker, m)) && (a.model.Length == 0 || a.model.Any(m => Word(v.PcModel, m)))).ToList();
        }
        public static List<VendorApp> ForMonitor(IEnumerable<VendorApp> all, MonitorInfo m)
        {
            return m.Internal ? new List<VendorApp>() : all.Where(a => a.scope == "monitor" && a.match.Contains(m.Code)).ToList();
        }
        public static List<VendorApp> ForGpu(IEnumerable<VendorApp> all, Inventory v)
        {
            return all.Where(a => a.scope == "gpu" && a.match.Any(code => v.Devices.Any(d => d.Category == "ekran" && d.Ids.Any(i => i.IndexOf("PCI\\VEN_" + code, StringComparison.OrdinalIgnoreCase) >= 0)))).ToList();
        }
    }
}
