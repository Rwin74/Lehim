using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Lehim
{
    /// <summary>
    /// Hangi sürücünün kurulacağına karar veren kurallar.
    /// Girdi yalnızca resmi kaynaktan gelen kayıtlar ve sistemden okunan aygıtlardır.
    /// </summary>
    public static class Policy
    {
        /// <summary>
        /// Windows Update'te arama yapılmasına engel var mı: "" yok, "sunucu" kurumun kendi güncelleme sunucusu, "kurum" kurumun ilkesi.
        /// "Sürücüleri Windows güncellemelerine katma" ayarı Windows'un kendi otomatik güncellemesi içindir. Kişisel bilgisayarda
        /// kullanıcının elle başlattığı aramayı durdurmaz; bilgisayarı bir kurum yönetiyorsa kurumun kararı sayılır.
        /// </summary>
        public static string SearchBlock(bool managed, bool ownServer, bool driversExcluded, bool internetForbidden)
        {
            if (ownServer) return "sunucu";
            return managed && (driversExcluded || internetForbidden) ? "kurum" : "";
        }

        public static readonly Regex VersionPattern = new Regex(@"(?<![\d.])(\d{1,5}(?:\.\d{1,5}){2,3})(?![\d.])");

        public static string VersionFromTitle(string title)
        {
            MatchCollection m = VersionPattern.Matches(title ?? "");
            return m.Count == 0 ? "" : m[m.Count - 1].Groups[1].Value;
        }

        public static int? CompareVersions(string a, string b)
        {
            Version x, y;
            if (!Version.TryParse(a ?? "", out x) || !Version.TryParse(b ?? "", out y)) return null;
            return Normalize(x).CompareTo(Normalize(y));
        }
        static Version Normalize(Version v)
        {
            return new Version(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));
        }

        /// <summary>32.0.15.6636 biçimindeki Windows sürümünü NVIDIA'nın 566.36 sürümüne çevirir.</summary>
        public static string NvidiaPublicVersion(string v)
        {
            if (Regex.IsMatch(v ?? "", @"^\d{3}\.\d{2}$")) return v;
            string[] p = (v ?? "").Split('.');
            if (p.Length != 4) return "";
            string digits = p[2] + p[3].PadLeft(4, '0');
            if (digits.Length < 5 || !digits.All(char.IsDigit)) return "";
            digits = digits.Substring(digits.Length - 5);
            return digits.Substring(0, 3) + "." + digits.Substring(3);
        }

        static int? Compare(Candidate c, string other, bool nvidia)
        {
            if (nvidia)
            {
                string a = NvidiaPublicVersion(c.Version), b = NvidiaPublicVersion(other);
                if (a.Length > 0 && b.Length > 0) return string.CompareOrdinal(a, b);
            }
            return CompareVersions(c.Version, other);
        }

        /// <summary>Kurulum sırası: önce yonga seti ve depolama, sonra ağ, ekran, ses; ekler en sonda.</summary>
        public static int Priority(Candidate c)
        {
            switch (c.DriverClass.ToLowerInvariant())
            {
                case "system": return 10;
                case "scsiadapter": case "hdc": return 15;
                case "usb": return 18;
                case "net": return 20;
                case "bluetooth": return 25;
                case "display": return c.Source == Source.Nvidia ? 32 : 30; // tümleşik ekran önce
                case "media": return 40;
                case "extension": return 60;
                case "softwarecomponent": return 65;
                case "firmware": return 99;
                default: return 45;
            }
        }

        public static Device MatchDevice(Candidate c, Inventory inv)
        {
            string id = c.HardwareId ?? "";
            if (id.Length == 0) return null;
            IEnumerable<Device> hits = inv.Devices.Where(d => d.Ids.Any(i => i.Equals(id, StringComparison.OrdinalIgnoreCase)));
            return hits.OrderByDescending(d => d.NeedsDriver).FirstOrDefault();
        }

        /// <summary>NVIDIA'nın listesinden bekleme süresini doldurmuş en yeni WHQL sürümü seçer.</summary>
        public static NvidiaRelease PickNvidia(IEnumerable<NvidiaRelease> list, string gpuName, int waitDays, DateTime now)
        {
            string want = CleanGpu(gpuName);
            return list
                .Where(r => r.Whql && !r.Beta && r.Released.HasValue && Regex.IsMatch(r.Version, @"^\d{3}\.\d{2}$"))
                .Where(r => r.Products.Any(p => CleanGpu(p) == want))
                .Where(r => (now - r.Released.Value).TotalDays >= waitDays)
                .OrderByDescending(r => r.Version, StringComparer.Ordinal)
                .FirstOrDefault();
        }

        public static string CleanGpu(string s)
        {
            s = Regex.Replace(s ?? "", @"\s+", " ").Trim();
            if (s.StartsWith("NVIDIA ", StringComparison.OrdinalIgnoreCase)) s = s.Substring(7);
            return s.ToUpperInvariant();
        }

        public static void Evaluate(List<Candidate> list, Inventory inv, State state, Settings set, DateTime now)
        {
            foreach (Candidate c in list)
            {
                if (c.Target == null) c.Target = MatchDevice(c, inv);
                else c.Target = inv.Find(c.Target.InstanceId) ?? c.Target;
                Decide(c, state, set, now);
            }

            // Aynı aygıta birden çok sürücü geldiyse tek kaynak, tek sürüm: en yenisi kalır.
            foreach (IGrouping<string, Candidate> g in list
                .Where(c => c.Decision != Decision.Skip && c.Target != null && !c.IsAddOn && !c.IsFirmware)
                .GroupBy(c => c.Target.InstanceId.ToUpperInvariant()))
            {
                if (g.Count() < 2) continue;
                bool nv = g.First().Target.IsNvidiaGpu;
                Candidate best = null;
                foreach (Candidate c in g.OrderBy(x => x.Decision == Decision.Install ? 0 : 1))
                {
                    if (best == null) { best = c; continue; }
                    if (best.Decision == Decision.Install && c.Decision != Decision.Install) continue;
                    int? cmp = Compare(c, best.Version, nv);
                    bool newer = cmp.HasValue ? cmp.Value > 0
                        : (c.DriverDate ?? DateTime.MinValue) > (best.DriverDate ?? DateTime.MinValue);
                    if (newer) best = c;
                }
                foreach (Candidate c in g)
                    if (c != best) Set(c, Decision.Skip, L.F("Aynı aygıt için {0} seçildi.", best.ShownVersion));
            }
            foreach (Candidate c in list) c.Selected = c.Decision == Decision.Install;
            list.Sort((a, b) =>
            {
                int p = Priority(a).CompareTo(Priority(b));
                return p != 0 ? p : string.Compare(a.Title, b.Title, StringComparison.CurrentCulture);
            });
        }

        static void Set(Candidate c, Decision d, string reason) { c.Decision = d; c.Reason = reason; }

        static void Decide(Candidate c, State state, Settings set, DateTime now)
        {
            Device t = c.Target;
            c.InstalledVersion = t == null ? "" : t.DriverVersion;
            bool needs = t != null && t.NeedsDriver && !c.IsAddOn;
            bool nv = t != null && t.IsNvidiaGpu;
            if (nv && c.Source == Source.Nvidia && NvidiaPublicVersion(c.InstalledVersion).Length > 0) c.InstalledVersion = NvidiaPublicVersion(c.InstalledVersion);

            if (state.Ignored.Contains(c.Key)) { Set(c, Decision.Skip, L.T("Siz gizlediniz.")); return; }
            if (c.Beta) { Set(c, Decision.Skip, L.T("Beta sürüm. Kararlı değil.")); return; }
            if (state.Installed.Contains(c.Key)) { Set(c, Decision.Skip, L.T("Bu sürücü zaten kuruldu.")); return; }
            if (c.IsFirmware) { Set(c, Decision.Offer, L.T("Donanım yazılımı. Yarıda kesilirse aygıta zarar verebilir, bu yüzden kararı siz verin.")); return; }
            if (state.RolledBack.Contains(c.Key)) { Set(c, Decision.Offer, L.T("Daha önce geri alındı.")); return; }
            int fails; state.Failures.TryGetValue(c.Key, out fails);
            if (fails >= 2) { Set(c, Decision.Offer, L.T("İki kez kurulamadı. Kendiliğinden yeniden denenmeyecek.")); return; }

            if (needs)
            {
                // Bozuk aygıtta aynı ya da daha eski sürüm de çare olabilir; ama aynı sürümü yeniden kurmak onarımın işi.
                int? same = Compare(c, c.InstalledVersion, nv);
                if (t.State == DeviceState.Faulty && same.HasValue && same.Value == 0)
                { Set(c, Decision.Skip, L.T("Aynı sürüm kurulu. Onarım adımı yeniden başlatmayı dener.")); return; }
                Set(c, Decision.Install, t.State == DeviceState.Missing ? L.T("Aygıtın sürücüsü eksik.") : L.T("Aygıt hata veriyor."));
                return;
            }

            if (t != null && !c.IsAddOn)
            {
                int? cmp = Compare(c, c.InstalledVersion, nv);
                if (cmp.HasValue && cmp.Value == 0) { Set(c, Decision.Skip, L.T("Aynı sürüm kurulu.")); return; }
                bool fromMicrosoft = !t.IsVendorDriver || t.DriverProvider.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!fromMicrosoft)
                {
                    if (!SameVendor(c.Provider, t.DriverProvider))
                    { Set(c, Decision.Offer, L.F("Kurulu sürücünün üreticisi {0}. Çalışan aygıtta üretici değiştirmek riskli.", t.DriverProvider)); return; }
                    if (cmp.HasValue && cmp.Value < 0) { Set(c, Decision.Skip, L.F("Kurulu sürüm ({0}) daha yeni.", c.InstalledVersion)); return; }
                    if (!cmp.HasValue)
                    {
                        if (!c.DriverDate.HasValue || !t.DriverDate.HasValue)
                        { Set(c, Decision.Offer, L.T("Kaynak karşılaştırılabilir sürüm bildirmedi.")); return; }
                        if (c.DriverDate.Value.Date <= t.DriverDate.Value.Date)
                        { Set(c, Decision.Skip, L.F("Kurulu sürücü ({0}) daha yeni ya da aynı.", Text.Date(t.DriverDate.Value))); return; }
                    }
                }
            }

            string cls = c.DriverClass.ToLowerInvariant();
            if (t != null && (cls == "scsiadapter" || cls == "hdc"))
            { Set(c, Decision.Offer, L.T("Diskinizin denetleyicisi şu an sorunsuz. Hatalı bir sürücü Windows'un açılışını etkileyebilir, kararı siz verin.")); return; }

            DateTime? pub = c.PublishedAt ?? c.DriverDate;
            if (pub.HasValue)
            {
                int age = (int)Math.Floor((now - pub.Value).TotalDays);
                if (age < set.WaitDays)
                {
                    Set(c, Decision.Offer, age <= 0 ? L.F("Bugün yayımlandı. {0} günü doldurunca kendiliğinden seçilir.", set.WaitDays)
                        : L.F("{0} gün önce yayımlandı. {1} günü doldurunca kendiliğinden seçilir.", age, set.WaitDays));
                    return;
                }
            }
            string why = c.IsAddOn ? L.T("Ana sürücüyü tamamlayan paket. Windows Update bu bilgisayar için uygun buldu.")
                : t == null ? L.T("Windows Update bu bilgisayar için uygun buldu.")
                : (!t.IsVendorDriver ? L.T("Genel Windows sürücüsünün yerine üreticinin sürücüsü.") : L.T("Kurulu sürümden yeni."));
            Set(c, Decision.Install, why);
        }

        static bool SameVendor(string a, string b)
        {
            string x = VendorKey(a), y = VendorKey(b);
            if (x.Length == 0 || y.Length == 0) return true; // sağlayıcı bildirilmemişse engelleme
            return x == y || x.StartsWith(y) || y.StartsWith(x);
        }
        static string VendorKey(string s)
        {
            s = (s ?? "").ToUpperInvariant();
            if (s.StartsWith("ADVANCED MICRO DEVICES") || s.StartsWith("ATI ")) return "AMD";
            Match m = Regex.Match(s, @"[A-Z0-9]+");
            return m.Success ? m.Value : "";
        }
    }

    /// <summary>INF dosyalarından donanım kimliği okur; yedekten yalnızca bu PC'ye uyan sürücüyü seçmek için.</summary>
    public static class Inf
    {
        static readonly Regex IdPattern = new Regex(
            @"(?:PCI|USB|HDAUDIO|INTELAUDIO|ACPI|HID|BTHENUM|BTH|SCSI|SDIO|SWC|DISPLAY|MONITOR|UEFI|ROOT|PCIIDE)\\[A-Z0-9_&{}\-.\\*]+",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        public static HashSet<string> HardwareIds(string text)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string line = raw;
                int cut = line.IndexOf(';');
                if (cut >= 0) line = line.Substring(0, cut);
                if (line.IndexOf('\\') < 0) continue;
                foreach (Match m in IdPattern.Matches(line)) set.Add(m.Value.TrimEnd('.', '\\').ToUpperInvariant());
                // ACPI kimlikleri bazen *PNP0C02 biçiminde yazılır.
            }
            return set;
        }

        public static string ReadText(string path)
        {
            byte[] b = System.IO.File.ReadAllBytes(path);
            if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
            if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
            return Encoding.UTF8.GetString(b);
        }
    }
}
