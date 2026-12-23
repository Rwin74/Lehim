using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Lehim
{
    public enum DeviceState { Ok, Generic, Missing, Faulty, Disabled, Restart }
    public enum Source { WindowsUpdate, Nvidia }
    public enum Decision { Install, Offer, Skip }

    /// <summary>Windows'un gördüğü tek bir aygıt. Alanların hepsi sistemden okunur, tahmin içermez.</summary>
    public sealed class Device
    {
        public string Name = "";
        public string InstanceId = "";
        public string ClassName = "";
        public string Manufacturer = "";
        public List<string> Ids = new List<string>();
        public int ProblemCode;
        public string DriverVersion = "";
        public string DriverProvider = "";
        public string InfName = "";
        public DateTime? DriverDate;
        public string Category = "diger";

        public bool IsVendorDriver { get { return InfName.StartsWith("oem", StringComparison.OrdinalIgnoreCase); } }

        public DeviceState State
        {
            get
            {
                switch (ProblemCode)
                {
                    case 0: case 21: case 45: case 47: case 53:
                        return IsBasicDisplay ? DeviceState.Missing : DeviceState.Ok;
                    case 1: case 28: return DeviceState.Missing;
                    case 22: case 29: return DeviceState.Disabled;
                    case 14: case 54: return DeviceState.Restart;
                    default: return DeviceState.Faulty;
                }
            }
        }

        /// <summary>Format sonrası Windows'un geçici ekran sürücüsü: çalışır ama asıl sürücü değildir.</summary>
        public bool IsBasicDisplay
        {
            get
            {
                return ClassName.Equals("Display", StringComparison.OrdinalIgnoreCase)
                    && InfName.Equals("basicdisplay.inf", StringComparison.OrdinalIgnoreCase)
                    && Ids.Any(i => i.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase));
            }
        }

        /// <summary>Kartın üzerinde ya da USB'de duran gerçek donanım. VPN gibi sanal bağdaştırıcılar değil.</summary>
        public bool IsPhysical
        {
            get
            {
                return InstanceId.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase) || InstanceId.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase)
                    || InstanceId.StartsWith("HDAUDIO\\", StringComparison.OrdinalIgnoreCase) || InstanceId.StartsWith("INTELAUDIO\\", StringComparison.OrdinalIgnoreCase);
            }
        }
        public bool NeedsDriver { get { return State == DeviceState.Missing || State == DeviceState.Faulty; } }
        public bool IsNvidiaGpu
        {
            get
            {
                return Category == "ekran" && Ids.Any(i => i.IndexOf("PCI\\VEN_10DE", StringComparison.OrdinalIgnoreCase) >= 0);
            }
        }
    }

    public sealed class Inventory
    {
        public string PcMaker = "", PcModel = "", Board = "", Bios = "", Cpu = "", Os = "";
        public int Build;
        public bool IsLaptop;
        public DateTime? BiosDate;
        public List<string> Memory = new List<string>();
        public int MemoryModules;
        public long MemoryBytes;
        public List<DiskInfo> Disks = new List<DiskInfo>();
        public List<Device> Devices = new List<Device>();
        public DateTime ReadAt = DateTime.Now;

        public bool IsWindows11 { get { return Build >= 22000; } }
        public string Title
        {
            get
            {
                string m = (PcMaker + " " + PcModel).Trim();
                return m.Length > 0 ? m : (Board.Length > 0 ? Board : L.T("Bu bilgisayar"));
            }
        }
        public Device Find(string instanceId)
        {
            return Devices.FirstOrDefault(d => d.InstanceId.Equals(instanceId, StringComparison.OrdinalIgnoreCase));
        }
        public IEnumerable<Device> Problems { get { return Devices.Where(d => d.NeedsDriver); } }
    }

    public sealed class DiskInfo
    {
        public string Name = "", Kind = "";
        public long Size;
        public int Health; // 0 sağlıklı, 1 uyarı, 2 arızalı, -1 bilinmiyor
    }

    /// <summary>Resmi kaynağın bu bilgisayar için sunduğu bir sürücü.</summary>
    public sealed class Candidate
    {
        public string Key = "";
        public Source Source;
        public string Title = "", DriverClass = "", Provider = "", Model = "", HardwareId = "";
        /// <summary>Kaynak sürüm numarası bildirmemişse boş kalır. Asla uydurulmaz.</summary>
        public string Version = "";
        public DateTime? DriverDate, PublishedAt;
        public long Size;
        public bool Optional, Beta;
        public string Url = "";
        public object Native;
        public Device Target;
        public string InstalledVersion = "";

        public Decision Decision;
        public string Reason = "";
        public bool Selected;

        public bool IsFirmware { get { return DriverClass.Equals("Firmware", StringComparison.OrdinalIgnoreCase); } }
        public bool IsAddOn
        {
            get
            {
                return DriverClass.Equals("Extension", StringComparison.OrdinalIgnoreCase)
                    || DriverClass.Equals("SoftwareComponent", StringComparison.OrdinalIgnoreCase);
            }
        }
        public string ShownVersion
        {
            get
            {
                if (Version.Length > 0) return Version;
                return DriverDate.HasValue ? L.F("{0} tarihli", Text.Date(DriverDate.Value)) : L.T("sürüm bildirilmemiş");
            }
        }
    }

    public sealed class NvidiaRelease
    {
        public string Version = "", Url = "", SizeText = "", Name = "";
        public DateTime? Released;
        public bool Whql, Beta;
        public List<string> Products = new List<string>();
    }

    public sealed class InstallResult
    {
        public bool Ok, NeedsRestart;
        public string Message = "";
        public static InstallResult Fail(string m) { return new InstallResult { Message = m }; }
        public static InstallResult Good(bool restart) { return new InstallResult { Ok = true, NeedsRestart = restart }; }
    }

    /// <summary>Kullanıcıya olduğu gibi gösterilebilecek, ne yapılacağını söyleyen hata.</summary>
    public sealed class UserError : Exception
    {
        public string FixAction = "";
        public UserError(string message) : base(message) { }
        public UserError(string message, string fix) : base(message) { FixAction = fix; }
    }

    public static class Text
    {
        public static string Date(DateTime d) { return d.ToString(L.T("d MMMM yyyy"), L.Culture); }
        /// <summary>
        /// Arama için sadeleştirir. Türkçede I ile i ayrı harftir, bu yüzden "intel" yazan "Intel"i bulamazdı;
        /// Türkçe harfler de karşılıklarına iner, "isik" yazan "Işık"ı bulur.
        /// </summary>
        public static string Fold(string s)
        {
            StringBuilder b = new StringBuilder((s ?? "").Length);
            foreach (char c in (s ?? "").Replace('İ', 'i').Replace('I', 'i').ToLowerInvariant().Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                b.Append(c == 'ı' ? 'i' : c);
            }
            return b.ToString();
        }
        public static string Time(DateTime d) { return d.ToString(L.T("HH.mm"), L.Culture); }
        public static string When(DateTime d)
        {
            DateTime now = DateTime.Now;
            if (d.Date == now.Date) return L.F("bugün {0}", Time(d));
            if (d.Date == now.Date.AddDays(-1)) return L.F("dün {0}", Time(d));
            return Date(d) + " " + Time(d);
        }
        public static string Size(long bytes)
        {
            if (bytes <= 0) return "";
            double v = bytes; string[] u = { "B", "KB", "MB", "GB", "TB" }; int i = 0;
            while (v >= 1024 && i < 4) { v /= 1024; i++; }
            return v.ToString(v >= 100 || i < 2 ? "0" : "0.#", L.Culture) + " " + u[i];
        }

        static readonly Dictionary<int, string> Problems = new Dictionary<int, string>
        {
            {1, "Aygıt yapılandırılmamış. Uygun sürücüsü yok."},
            {3, "Sürücü bozuk olabilir ya da bellek yetersiz."},
            {9, "Windows aygıtı tanıyamıyor. Donanım kimliği geçersiz."},
            {10, "Aygıt başlatılamıyor."},
            {12, "Aygıta yetecek boş kaynak yok."},
            {14, "Çalışması için bilgisayarın yeniden başlatılması gerekiyor."},
            {16, "Windows aygıtın kullandığı kaynakların tamamını belirleyemiyor."},
            {18, "Sürücünün yeniden kurulması gerekiyor."},
            {19, "Aygıtın kayıt defteri bilgisi bozuk ya da eksik."},
            {22, "Aygıt devre dışı bırakılmış."},
            {24, "Aygıt takılı değil, düzgün çalışmıyor ya da sürücüsü eksik."},
            {28, "Sürücüsü yüklü değil."},
            {29, "Aygıt BIOS tarafından kapatılmış."},
            {31, "Windows gereken sürücüyü yükleyemiyor."},
            {32, "Sürücünün hizmeti devre dışı."},
            {33, "Windows aygıtın hangi kaynaklara ihtiyacı olduğunu belirleyemiyor."},
            {37, "Sürücü başlatılamadı."},
            {38, "Sürücünün eski kopyası hâlâ bellekte. Yeniden başlatın."},
            {39, "Sürücü bozuk ya da dosyası eksik."},
            {40, "Sürücünün hizmet kaydı hatalı."},
            {41, "Sürücü yüklendi ama donanım bulunamadı."},
            {43, "Aygıt sorun bildirdiği için Windows onu durdurdu."},
            {48, "Sürücü uyumsuz olduğu için engellendi."},
            {49, "Kayıt defteri sınırı aşıldı."},
            {50, "Windows aygıtın ayarlarını uygulayamadı."},
            {51, "Aygıt başka bir aygıtın başlamasını bekliyor."},
            {52, "Sürücünün dijital imzası doğrulanamadı."}
        };
        public static string Problem(int code)
        {
            string s;
            return L.T(Problems.TryGetValue(code, out s) ? s : "Windows bu aygıt için sorun bildiriyor.");
        }
    }

    public static class Categories
    {
        public static readonly string[] Order = { "ekran", "islemci", "bellek", "ag", "ses", "depolama", "usb", "anakart", "diger" };
        public static string Name(string key)
        {
            switch (key)
            {
                case "ekran": return L.T("Ekran kartı");
                case "islemci": return L.T("İşlemci");
                case "bellek": return L.T("Bellek");
                case "ag": return L.T("Ağ ve Bluetooth");
                case "ses": return L.T("Ses");
                case "depolama": return L.T("Depolama");
                case "usb": return L.T("USB ve giriş");
                case "anakart": return L.T("Anakart");
                default: return L.T("Diğer aygıtlar");
            }
        }

        public static string Of(string cls, IEnumerable<string> ids)
        {
            switch ((cls ?? "").ToLowerInvariant())
            {
                case "display": case "monitor": return "ekran";
                case "processor": return "islemci";
                case "media": case "audioendpoint": case "audioprocessingobject": return "ses";
                case "net": case "bluetooth": case "netservice": case "nettrans": case "netclient": case "modem": return "ag";
                case "scsiadapter": case "hdc": case "diskdrive": case "cdrom": case "volume": case "volumesnapshot": case "mtd": case "sdhost": return "depolama";
                case "usb": case "usbdevice": case "hidclass": case "keyboard": case "mouse": case "xboxcomposite": case "xnacomposite": case "ports": case "ucm": case "wpd": return "usb";
                case "system": case "battery": case "firmware": case "securitydevices": case "computer": case "memory": case "sensor": case "proximity": return "anakart";
                case "": break;
                default: return "diger";
            }
            string cc = PciClass(ids);
            if (cc.StartsWith("02")) return "ag";
            if (cc.StartsWith("03")) return "ekran";
            if (cc.StartsWith("04")) return "ses";
            if (cc == "0C03") return "usb";
            if (cc.StartsWith("01")) return "depolama";
            if (cc.Length > 0) return "anakart";
            foreach (string id in ids)
            {
                if (id.StartsWith("HDAUDIO\\", StringComparison.OrdinalIgnoreCase) || id.StartsWith("INTELAUDIO\\", StringComparison.OrdinalIgnoreCase)) return "ses";
                if (id.StartsWith("ACPI\\", StringComparison.OrdinalIgnoreCase)) return "anakart";
                if (id.StartsWith("USB\\CLASS_E0", StringComparison.OrdinalIgnoreCase)) return "ag";
            }
            return "diger";
        }

        /// <summary>PCI sınıf kodu (CC_0280 gibi) donanımın kendi bildirdiği türdür.</summary>
        public static string PciClass(IEnumerable<string> ids)
        {
            foreach (string id in ids)
            {
                int i = id.IndexOf("&CC_", StringComparison.OrdinalIgnoreCase);
                if (i >= 0 && id.Length >= i + 8) return id.Substring(i + 4, 4).ToUpperInvariant();
            }
            return "";
        }

        static readonly Dictionary<string, string> Vendors = new Dictionary<string, string>
        {
            {"PCI\\VEN_8086","Intel"},{"PCI\\VEN_10DE","NVIDIA"},{"PCI\\VEN_1002","AMD"},{"PCI\\VEN_1022","AMD"},{"PCI\\VEN_10EC","Realtek"},
            {"PCI\\VEN_14E4","Broadcom"},{"PCI\\VEN_168C","Qualcomm Atheros"},{"PCI\\VEN_17CB","Qualcomm"},{"PCI\\VEN_14C3","MediaTek"},
            {"PCI\\VEN_1B21","ASMedia"},{"PCI\\VEN_144D","Samsung"},{"PCI\\VEN_1106","VIA"},
            {"HDAUDIO\\FUNC_01&VEN_10EC","Realtek"},{"HDAUDIO\\FUNC_01&VEN_10DE","NVIDIA"},{"HDAUDIO\\FUNC_01&VEN_8086","Intel"},{"HDAUDIO\\FUNC_01&VEN_1002","AMD"},
            {"USB\\VID_8087","Intel"},{"USB\\VID_0BDA","Realtek"},{"USB\\VID_27C6","Goodix"},{"USB\\VID_04F3","ELAN"},{"USB\\VID_06CB","Synaptics"},
            {"USB\\VID_046D","Logitech"},{"USB\\VID_045E","Microsoft"}
        };

        /// <summary>Sürücüsü olmayan aygıta donanım kimliğinden okunur bir ad verir.</summary>
        public static string DescribeUnknown(string name, IEnumerable<string> ids)
        {
            string vendor = "";
            foreach (string id in ids)
                foreach (KeyValuePair<string, string> v in Vendors)
                    if (vendor.Length == 0 && id.StartsWith(v.Key, StringComparison.OrdinalIgnoreCase)) vendor = v.Value;
            string kind = "";
            string cc = PciClass(ids);
            if (cc == "0200") kind = L.T("kablolu ağ kartı");
            else if (cc == "0280") kind = L.T("kablosuz ağ kartı");
            else if (cc.StartsWith("03")) kind = L.T("ekran kartı");
            else if (cc.StartsWith("04")) kind = L.T("ses aygıtı");
            else if (cc == "0C03") kind = L.T("USB denetleyicisi");
            else if (cc == "0C05") kind = L.T("SMBus denetleyicisi (yonga seti)");
            else if (cc == "1180") kind = L.T("sinyal işleme denetleyicisi (yonga seti)");
            else if (cc == "0780") kind = L.T("iletişim denetleyicisi (yonga seti)");
            else if (cc.StartsWith("01")) kind = L.T("depolama denetleyicisi");
            if (vendor.Length == 0 && kind.Length == 0) return string.IsNullOrEmpty(name) ? L.T("Tanınmayan aygıt") : name;
            string s = kind.Length > 0 ? (vendor + " " + kind).Trim() : L.F("{0} aygıtı", vendor);
            return char.ToUpper(s[0], L.Culture) + s.Substring(1);
        }
    }
}
