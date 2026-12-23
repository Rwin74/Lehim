using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Xml;
using Microsoft.Win32;

namespace Lehim
{
    public sealed class ProcResult { public int Code; public string Output = ""; }

    public static class Proc
    {
        public static ProcResult Run(string file, string args, int timeoutMs)
        {
            ProcessStartInfo i = new ProcessStartInfo(file, args)
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            try { i.StandardOutputEncoding = i.StandardErrorEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage); }
            catch (Exception) { }
            StringBuilder sb = new StringBuilder();
            using (Process p = new Process { StartInfo = i })
            {
                DataReceivedEventHandler h = delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.OutputDataReceived += h; p.ErrorDataReceived += h;
                p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch (Exception) { }
                    return new ProcResult { Code = -1, Output = "Zaman aşımı" };
                }
                p.WaitForExit();
                lock (sb) return new ProcResult { Code = p.ExitCode, Output = sb.ToString() };
            }
        }
        public static string System32(string exe) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), exe); }
    }

    /// <summary>COM nesnelerine geç bağlama: Windows Update arayüzü için ek kitaplık gerektirmez.</summary>
    static class Com
    {
        public static object Create(string progId)
        {
            Type t = Type.GetTypeFromProgID(progId);
            if (t == null) throw new UserError(L.F("Windows Update bileşeni bulunamadı ({0}).", progId));
            return Activator.CreateInstance(t);
        }
        static object Invoke(object o, string name, BindingFlags f, object[] a)
        {
            try { return o.GetType().InvokeMember(name, f, null, o, a); }
            catch (TargetInvocationException x) { if (x.InnerException != null) throw x.InnerException; throw; }
        }
        public static object Get(object o, string name, params object[] a) { return Invoke(o, name, BindingFlags.GetProperty, a); }
        public static void Set(object o, string name, object v) { Invoke(o, name, BindingFlags.SetProperty, new[] { v }); }
        public static object Call(object o, string name, params object[] a) { return Invoke(o, name, BindingFlags.InvokeMethod, a); }
        public static T Try<T>(object o, string name, T fallback)
        {
            try
            {
                object v = Get(o, name);
                if (v == null) return fallback;
                if (v is T) return (T)v;
                return (T)Convert.ChangeType(v, typeof(T), CultureInfo.InvariantCulture);
            }
            catch (Exception) { return fallback; }
        }
    }

    public sealed class WindowsPlatform : IPlatform
    {
        readonly Store _store;
        readonly string _downloads;
        public WindowsPlatform(Store store)
        {
            _store = store;
            _downloads = Path.Combine(store.Folder, "indirilen");
        }
        void Log(string s) { _store.Log(s); }

        // ---------------------------------------------------------------- donanım envanteri

        static IEnumerable<ManagementObject> Query(string scope, string wql)
        {
            using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, wql))
                foreach (ManagementBaseObject o in s.Get())
                    using (o) yield return (ManagementObject)o;
        }
        static string Str(ManagementBaseObject o, string p)
        {
            try { object v = o[p]; return v == null ? "" : Regex.Replace(Convert.ToString(v, CultureInfo.InvariantCulture), @"\s+", " ").Trim(); }
            catch (ManagementException) { return ""; }
        }
        static long Num(ManagementBaseObject o, string p)
        {
            long n; return long.TryParse(Str(o, p), NumberStyles.Any, CultureInfo.InvariantCulture, out n) ? n : 0;
        }
        void Part(string what, Action a)
        {
            try { a(); } catch (Exception x) { Log("Okunamadı, " + what + ": " + x.Message); }
        }
        static string Known(string s)
        {
            string[] junk = { "to be filled by o.e.m.", "system manufacturer", "system product name", "default string", "o.e.m.", "not applicable", "none" };
            return junk.Contains(s.ToLowerInvariant()) ? "" : s;
        }

        Inventory _facts;

        public Inventory ReadInventory(bool full)
        {
            Inventory v;
            if (full || _facts == null) { v = new Inventory(); ReadFacts(v); _facts = v; }
            else
            {
                Inventory f = _facts;
                v = new Inventory { PcMaker = f.PcMaker, PcModel = f.PcModel, Board = f.Board, Bios = f.Bios, BiosDate = f.BiosDate, Cpu = f.Cpu, Os = f.Os, Build = f.Build, IsLaptop = f.IsLaptop, Memory = f.Memory, MemoryModules = f.MemoryModules, MemoryBytes = f.MemoryBytes, Disks = f.Disks };
            }

            // Liste boş gelirse "sorun yok" denmez: kurulum sırasında WMI bir an yanıt vermeyebilir, yeniden denenir.
            Exception last = null;
            for (int attempt = 0; attempt < 4 && v.Devices.Count == 0; attempt++)
            {
                if (attempt > 0) Thread.Sleep(2500);
                try { ReadDevices(v); } catch (Exception x) { last = x; v.Devices.Clear(); Log("Aygıt listesi okunamadı: " + x.Message); }
            }
            if (v.Devices.Count == 0)
                throw new UserError(L.T("Windows aygıt listesini vermedi. Bilgisayarı yeniden başlatıp tekrar deneyin.") + (last != null ? " (" + last.Message.Trim() + ")" : ""));
            v.ReadAt = DateTime.Now;
            return v;
        }

        void ReadFacts(Inventory v)
        {
            const string cim = @"root\cimv2";
            Part("bilgisayar", delegate
            {
                foreach (ManagementObject o in Query(cim, "SELECT Manufacturer, Model, PCSystemType FROM Win32_ComputerSystem"))
                {
                    v.PcMaker = Known(Str(o, "Manufacturer")); v.PcModel = Known(Str(o, "Model"));
                    v.IsLaptop = Num(o, "PCSystemType") == 2;
                }
            });
            Part("anakart", delegate
            {
                foreach (ManagementObject o in Query(cim, "SELECT Manufacturer, Product FROM Win32_BaseBoard"))
                    v.Board = (Known(Str(o, "Manufacturer")) + " " + Known(Str(o, "Product"))).Trim();
            });
            Part("BIOS", delegate
            {
                foreach (ManagementObject o in Query(cim, "SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS"))
                {
                    v.Bios = Str(o, "SMBIOSBIOSVersion");
                    string d = Str(o, "ReleaseDate");
                    if (d.Length >= 8) { DateTime t; if (DateTime.TryParseExact(d.Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) v.BiosDate = t; }
                }
            });
            Part("işlemci", delegate
            {
                foreach (ManagementObject o in Query(cim, "SELECT Name FROM Win32_Processor")) if (v.Cpu.Length == 0) v.Cpu = Str(o, "Name");
            });
            Part("bellek", delegate
            {
                foreach (ManagementObject o in Query(cim, "SELECT Capacity, Speed, ConfiguredClockSpeed, Manufacturer FROM Win32_PhysicalMemory"))
                {
                    long cap = Num(o, "Capacity"); long mhz = Math.Max(Num(o, "ConfiguredClockSpeed"), 0); if (mhz == 0) mhz = Num(o, "Speed");
                    v.MemoryModules++; v.MemoryBytes += cap;
                    v.Memory.Add((Text.Size(cap) + " " + Known(Str(o, "Manufacturer")) + (mhz > 0 ? " " + mhz + " MT/s" : "")).Trim());
                }
            });
            Part("diskler", delegate
            {
                foreach (ManagementObject o in Query(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName, MediaType, BusType, Size, HealthStatus FROM MSFT_PhysicalDisk"))
                {
                    long bus = Num(o, "BusType"), media = Num(o, "MediaType");
                    v.Disks.Add(new DiskInfo
                    {
                        Name = Str(o, "FriendlyName"), Size = Num(o, "Size"),
                        Kind = bus == 17 ? "NVMe SSD" : bus == 7 ? "USB" : media == 4 ? "SSD" : media == 3 ? "HDD" : "Disk",
                        Health = Str(o, "HealthStatus").Length == 0 ? -1 : (int)Num(o, "HealthStatus")
                    });
                }
            });
            Part("Windows", delegate
            {
                using (RegistryKey k = Open(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    int b; int.TryParse(Convert.ToString(k.GetValue("CurrentBuild")), out b); v.Build = b;
                    v.Os = (b >= 22000 ? "Windows 11" : "Windows 10") + " " + Convert.ToString(k.GetValue("DisplayVersion")) + " (" + b + "." + Convert.ToString(k.GetValue("UBR")) + ")";
                }
            });
        }

        void ReadDevices(Inventory v)
        {
            // Aygıtların tamamı: WMI listesi + kayıt defterindeki sürücü bilgisi.
            foreach (ManagementObject o in Query(@"root\cimv2", "SELECT Name, PNPDeviceID, PNPClass, Manufacturer, ConfigManagerErrorCode, HardwareID, CompatibleID FROM Win32_PnPEntity"))
            {
                Device d = new Device
                {
                    Name = Str(o, "Name"), InstanceId = Str(o, "PNPDeviceID"), ClassName = Str(o, "PNPClass"),
                    Manufacturer = Str(o, "Manufacturer"), ProblemCode = (int)Num(o, "ConfigManagerErrorCode")
                };
                foreach (string prop in new[] { "HardwareID", "CompatibleID" })
                {
                    string[] ids = null;
                    try { ids = o[prop] as string[]; } catch (ManagementException) { }
                    if (ids != null) foreach (string id in ids) if (!string.IsNullOrEmpty(id)) d.Ids.Add(id.Trim().ToUpperInvariant());
                }
                ReadDriver(d);
                d.Category = Categories.Of(d.ClassName, d.Ids);
                if (d.State == DeviceState.Missing && !d.IsBasicDisplay) d.Name = Categories.DescribeUnknown(d.Name, d.Ids);
                else if (d.IsBasicDisplay) d.Name = Categories.DescribeUnknown(d.Name, d.Ids);
                if (d.InstanceId.Length > 0) v.Devices.Add(d);
            }
        }

        static RegistryKey Open(string path)
        {
            RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            RegistryKey k = root.OpenSubKey(path);
            if (k == null) throw new IOException("Kayıt anahtarı yok: " + path);
            return k;
        }

        static void ReadDriver(Device d)
        {
            try
            {
                string link;
                using (RegistryKey k = Open(@"SYSTEM\CurrentControlSet\Enum\" + d.InstanceId)) link = Convert.ToString(k.GetValue("Driver"));
                if (string.IsNullOrEmpty(link)) return;
                using (RegistryKey k = Open(@"SYSTEM\CurrentControlSet\Control\Class\" + link))
                {
                    d.DriverVersion = Convert.ToString(k.GetValue("DriverVersion"));
                    d.DriverProvider = Convert.ToString(k.GetValue("ProviderName"));
                    d.InfName = Convert.ToString(k.GetValue("InfPath"));
                    DateTime t;
                    if (DateTime.TryParseExact(Convert.ToString(k.GetValue("DriverDate")), new[] { "M-d-yyyy", "MM-dd-yyyy", "M/d/yyyy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) d.DriverDate = t;
                }
            }
            catch (Exception) { } // sürücüsüz aygıtta bu anahtar olmaz
        }

        // ---------------------------------------------------------------- ortam

        [StructLayout(LayoutKind.Sequential)]
        struct PowerStatus { public byte Ac, Flag, Percent, Saver; public int Left, Full; }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus s);

        public string PowerWarning()
        {
            PowerStatus s;
            if (!GetSystemPowerStatus(out s)) return "";
            if (s.Ac == 0 && s.Percent <= 30) return L.F("Pil yüzde {0}. Kurulum yarıda kalmasın diye önce şarj aletini takın.", (int)s.Percent);
            return "";
        }

        public bool HasInternet()
        {
            try
            {
                if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable()) return false;
                HttpWebRequest r = (HttpWebRequest)WebRequest.Create("http://www.msftconnecttest.com/connecttest.txt");
                r.Timeout = 8000; r.AllowAutoRedirect = false; r.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                using (WebResponse w = r.GetResponse())
                using (StreamReader sr = new StreamReader(w.GetResponseStream()))
                    return sr.ReadToEnd().StartsWith("Microsoft Connect Test", StringComparison.Ordinal);
            }
            catch (Exception) { return false; }
        }

        public void Wait(int ms) { Thread.Sleep(ms); }

        // ---------------------------------------------------------------- monitörler ve kurulu programlar

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DisplayDevice
        {
            public int Size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
            public int State; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DisplayMode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName; public ushort SpecVersion, DriverVersion, Size, DriverExtra; public uint Fields;
            public int X, Y; public uint Orientation, FixedOutput; public short Color, Duplex, YResolution, TTOption, Collate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName; public ushort LogPixels;
            public uint BitsPerPel, Width, Height, Flags, Frequency, IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevicesW(string device, uint index, ref DisplayDevice d, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string device, int mode, ref DisplayMode m);

        static string Chars(ManagementBaseObject o, string p)
        {
            ushort[] a = o[p] as ushort[];
            return a == null ? "" : new string(a.TakeWhile(c => c != 0).Select(c => (char)c).ToArray()).Trim();
        }

        public List<MonitorInfo> ReadMonitors(bool laptop)
        {
            List<MonitorInfo> list = new List<MonitorInfo>();
            Part("monitör adları", delegate
            {
                foreach (ManagementObject o in Query(@"root\wmi", "SELECT InstanceName, ManufacturerName, UserFriendlyName FROM WmiMonitorID WHERE Active = TRUE"))
                    list.Add(new MonitorInfo { InstanceId = MonitorInfo.FromWmi(Str(o, "InstanceName")), Code = Chars(o, "ManufacturerName").ToUpperInvariant(), Name = Chars(o, "UserFriendlyName") });
            });
            bool known = false;
            Part("monitör bağlantıları", delegate
            {
                foreach (ManagementObject o in Query(@"root\wmi", "SELECT InstanceName, VideoOutputTechnology FROM WmiMonitorConnectionParams WHERE Active = TRUE"))
                {
                    string id = MonitorInfo.FromWmi(Str(o, "InstanceName")); long kind = Num(o, "VideoOutputTechnology"); known = true;
                    foreach (MonitorInfo m in list) if (m.InstanceId.Equals(id, StringComparison.OrdinalIgnoreCase)) m.Internal = kind == 0x80000000 || kind == 11 || kind == 6 || kind == 13; // dahili, eDP, LVDS, gömülü UDI
                }
            });
            if (!known && laptop && list.Count == 1) list[0].Internal = true;
            Part("ekran modları", delegate
            {
                DisplayDevice card = new DisplayDevice(); card.Size = Marshal.SizeOf(typeof(DisplayDevice));
                for (uint i = 0; EnumDisplayDevicesW(null, i, ref card, 0); i++)
                {
                    if ((card.State & 1) != 0)
                    {
                        DisplayMode now = new DisplayMode(); now.Size = (ushort)Marshal.SizeOf(typeof(DisplayMode));
                        if (EnumDisplaySettingsW(card.Name, -1, ref now))
                        {
                            uint best = now.Frequency; DisplayMode m = new DisplayMode(); m.Size = now.Size;
                            for (int k = 0; EnumDisplaySettingsW(card.Name, k, ref m); k++) if (m.Width == now.Width && m.Height == now.Height && m.Frequency > best) best = m.Frequency;
                            DisplayDevice screen = new DisplayDevice(); screen.Size = card.Size;
                            for (uint j = 0; EnumDisplayDevicesW(card.Name, j, ref screen, 1); j++)
                            {
                                string id = MonitorInfo.FromPath(screen.Id);
                                MonitorInfo hit = list.FirstOrDefault(x => x.InstanceId.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? (list.Count == 1 ? list[0] : null);
                                if (hit != null) { hit.Width = (int)now.Width; hit.Height = (int)now.Height; hit.Hz = (int)now.Frequency; hit.MaxHz = (int)best; }
                                screen.Size = card.Size;
                            }
                        }
                    }
                    card.Size = Marshal.SizeOf(typeof(DisplayDevice));
                }
            });
            foreach (MonitorInfo m in list) Log("Monitör: " + m.Code + " " + m.Name + (m.Internal ? " (dahili)" : "") + " " + m.Width + "x" + m.Height + " " + m.Hz + "/" + m.MaxHz + " Hz");
            return list;
        }

        public Dictionary<string, string> ReadStartMenu()
        {
            Dictionary<string, string> map = new Dictionary<string, string>();
            // Kabuk nesneleri tek iş parçacıklı daire ister.
            Thread t = new Thread(delegate()
            {
                Part("kurulu programlar", delegate
                {
                    object items = Com.Call(Com.Call(Com.Create("Shell.Application"), "NameSpace", "shell:AppsFolder"), "Items");
                    int n = Convert.ToInt32(Com.Get(items, "Count"));
                    for (int i = 0; i < n; i++)
                    {
                        object item = Com.Call(items, "Item", i);
                        string name = Com.Try(item, "Name", ""), path = Com.Try(item, "Path", "");
                        if (name.Length > 0 && path.Length > 0) map[name] = path;
                    }
                });
            });
            t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start();
            return t.Join(20000) ? map : new Dictionary<string, string>();
        }

        // ---------------------------------------------------------------- Windows Update

        object _session;
        object Session
        {
            get
            {
                if (_session == null) { _session = Com.Create("Microsoft.Update.Session"); Com.Set(_session, "ClientApplicationID", "Lehim"); }
                return _session;
            }
        }

        public List<Candidate> SearchWindowsUpdate()
        {
            RespectPolicy();
            List<Candidate> list = new List<Candidate>();
            HashSet<string> seen = new HashSet<string>();
            // İkinci sorgu yalnızca isteğe bağlı sunulan sürücüleri getirir; eski sürümler tanımazsa atlanır.
            string[] queries = { "IsInstalled=0 and IsHidden=0 and Type='Driver'", "IsInstalled=0 and IsHidden=0 and Type='Driver' and DeploymentAction='OptionalInstallation'" };
            for (int q = 0; q < queries.Length; q++)
            {
                object updates;
                try
                {
                    object searcher = Com.Call(Session, "CreateUpdateSearcher");
                    Com.Set(searcher, "ServerSelection", 2); // yalnızca Microsoft'un Windows Update sunucusu
                    Com.Set(searcher, "Online", true);
                    object result = Com.Call(searcher, "Search", queries[q]);
                    updates = Com.Get(result, "Updates");
                }
                catch (Exception x)
                {
                    if (q > 0) { Log("İsteğe bağlı sürücü sorgusu atlandı: " + x.Message); break; }
                    throw Explain(x);
                }
                int n = Convert.ToInt32(Com.Get(updates, "Count"));
                for (int i = 0; i < n; i++)
                {
                    object u = Com.Get(updates, "Item", i);
                    object identity = Com.Get(u, "Identity");
                    string key = "wu:" + Com.Try(identity, "UpdateID", "") + ":" + Com.Try(identity, "RevisionNumber", 0);
                    if (!seen.Add(key)) continue;
                    Candidate c = new Candidate
                    {
                        Key = key, Source = Source.WindowsUpdate, Native = u,
                        Title = Com.Try(u, "Title", ""),
                        DriverClass = Com.Try(u, "DriverClass", ""),
                        Provider = Com.Try(u, "DriverProvider", ""),
                        Model = Com.Try(u, "DriverModel", ""),
                        HardwareId = Com.Try(u, "DriverHardwareID", ""),
                        Optional = Com.Try(u, "BrowseOnly", false),
                        Beta = Com.Try(u, "IsBeta", false),
                        Size = (long)Com.Try(u, "MaxDownloadSize", 0m)
                    };
                    c.Version = Policy.VersionFromTitle(c.Title);
                    DateTime d = Com.Try(u, "DriverVerDate", DateTime.MinValue); if (d.Year > 1995) c.DriverDate = d;
                    d = Com.Try(u, "LastDeploymentChangeTime", DateTime.MinValue); if (d.Year > 1995) c.PublishedAt = d;
                    list.Add(c);
                    Log("Aday: " + c.Title + " | " + c.HardwareId + " | " + c.DriverClass + " | sürücü tarihi " + (c.DriverDate.HasValue ? c.DriverDate.Value.ToString("yyyy-MM-dd") : "-"));
                }
            }
            return list;
        }

        /// <summary>Otomatik deneme için: arama arabirimine geç bağlamayla ulaşılabildiğini gösterir.</summary>
        public string WindowsUpdateVersion()
        {
            object searcher = Com.Call(Session, "CreateUpdateSearcher");
            Com.Set(searcher, "ServerSelection", 2);
            return "searcher ready, history " + Com.Call(searcher, "GetTotalHistoryCount") + " entries";
        }

        const string WuPolicy = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", ExcludeDrivers = "ExcludeWUDriversInQualityUpdate";

        /// <summary>Güncellemeleri bir kurum yönetiyorsa Lehim bunun etrafından dolaşmaz.</summary>
        void RespectPolicy()
        {
            bool managed = Managed(), server = PolicyValue(WuPolicy + @"\AU", "UseWUServer") == 1, exclude = PolicyValue(WuPolicy, ExcludeDrivers) == 1;
            bool forbidden = PolicyValue(WuPolicy, "DoNotConnectToWindowsUpdateInternetLocations") == 1;
            if (managed || server || exclude || forbidden) Log("Güncelleme ayarları: kurum " + managed + ", kendi sunucusu " + server + ", sürücüler dışarıda " + exclude + ", internet yasak " + forbidden);
            string block = Policy.SearchBlock(managed, server, exclude, forbidden);
            if (block == "sunucu") throw new UserError(L.T("Bu bilgisayarın güncellemelerini kurumunuz yönetiyor. Lehim onların sunucusunu atlamaz, sürücüler için bilgi işlem birimine başvurun."));
            if (block == "kurum") throw new UserError(L.T("Kurumunuz bu bilgisayarda Windows Update'ten sürücü alınmasını kapatmış. Sürücüler için bilgi işlem birimine başvurun."));
        }
        public bool DriversExcluded() { return !Managed() && PolicyValue(WuPolicy, ExcludeDrivers) == 1; }
        public bool AllowDrivers()
        {
            if (Managed()) return false;
            try
            {
                using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = root.OpenSubKey(WuPolicy, true)) if (k != null) k.DeleteValue(ExcludeDrivers, false);
                Log("Kullanıcı kaldırdı: " + ExcludeDrivers);
            }
            catch (Exception x) { Log("Ayar kaldırılamadı: " + x.Message); }
            return PolicyValue(WuPolicy, ExcludeDrivers) != 1;
        }

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetGetJoinInformation(string server, out IntPtr name, out int status);
        [DllImport("netapi32.dll")] static extern int NetApiBufferFree(IntPtr buffer);
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetGetAadJoinInformation(string tenant, out IntPtr info);
        [DllImport("netapi32.dll")] static extern void NetFreeAadJoinInformation(IntPtr info);
        [DllImport("mdmregistration.dll", CharSet = CharSet.Unicode)] static extern int IsDeviceRegisteredWithManagement(out bool registered, uint length, StringBuilder user);

        bool? _managed;
        /// <summary>
        /// Bilgisayar bir kurumun mu: etki alanına ya da kurumun bulut dizinine (Entra ID) katılmış veya uzaktan yönetime kaydedilmiş.
        /// Kişisel bilgisayara eklenen iş ya da okul hesabı tek başına yetmez.
        /// </summary>
        bool Managed()
        {
            if (_managed.HasValue) return _managed.Value;
            bool yes = false;
            Part("etki alanı", delegate { IntPtr name; int status; if (NetGetJoinInformation(null, out name, out status) == 0) { NetApiBufferFree(name); yes |= status == 3; } });
            Part("bulut dizini", delegate { IntPtr info; if (NetGetAadJoinInformation(null, out info) == 0 && info != IntPtr.Zero) { yes |= Marshal.ReadInt32(info) == 1; NetFreeAadJoinInformation(info); } });
            Part("uzaktan yönetim", delegate { bool on; if (IsDeviceRegisteredWithManagement(out on, 512, new StringBuilder(512)) == 0) yes |= on; });
            _managed = yes; return yes;
        }
        static int PolicyValue(string path, string name)
        {
            using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (RegistryKey k = root.OpenSubKey(path))
            {
                object v = k == null ? null : k.GetValue(name);
                return v is int ? (int)v : 0;
            }
        }

        static Exception Explain(Exception x)
        {
            int hr = Marshal.GetHRForException(x);
            string code = " (0x" + hr.ToString("X8") + ")";
            switch ((uint)hr)
            {
                case 0x80070422:
                    return new UserError(L.T("Windows Update hizmeti kapalı, bu yüzden Microsoft'un sürücü kataloğuna ulaşılamıyor.") + code, "wuauserv");
                case 0x8024402C: case 0x80072EE7: case 0x80072EFD: case 0x80072EE2: case 0x80240438: case 0x8024401C: case 0x80072F8F: case 0x80072EFE:
                    return new UserError(L.T("Windows Update sunucusuna ulaşılamadı. İnternet bağlantısını, tarih ve saati denetleyip yeniden deneyin.") + code);
                case 0x80240016:
                    return new UserError(L.T("Windows şu an başka bir güncelleme kuruyor. Bitince yeniden deneyin.") + code);
                case 0x8024002E:
                    return new UserError(L.T("Windows Update bu bilgisayarda bir ilkeyle kapatılmış.") + code);
                default:
                    return new UserError(L.F("Windows Update yanıt vermedi: {0}", x.Message.Trim()) + code);
            }
        }

        object Collection(Candidate c)
        {
            object coll = Com.Create("Microsoft.Update.UpdateColl");
            Com.Call(coll, "Add", c.Native);
            return coll;
        }

        // ---------------------------------------------------------------- indirme ve kurma

        public void Download(Candidate c, Action<double> progress)
        {
            if (c.Source == Source.Nvidia) { DownloadNvidia(c, progress); return; }
            progress(-1);
            try
            {
                if (!Com.Try(c.Native, "EulaAccepted", true)) Com.Call(c.Native, "AcceptEula");
                if (Com.Try(c.Native, "IsDownloaded", false)) return;
                object dl = Com.Call(Session, "CreateUpdateDownloader");
                Com.Set(dl, "Updates", Collection(c));
                object r = Com.Call(dl, "Download");
                int code = Convert.ToInt32(Com.Get(r, "ResultCode"));
                if (code != 2 && code != 3) throw new UserError(L.F("İndirme tamamlanmadı ({0}, 0x{1}).", code, Com.Try(r, "HResult", 0).ToString("X8")));
            }
            catch (UserError) { throw; }
            catch (Exception x) { throw Explain(x); }
        }

        public InstallResult Install(Candidate c)
        {
            if (c.Source == Source.Nvidia) return InstallNvidia(c);
            // Windows'un kurucusu nadiren takılır; sınır olmazsa program da sonsuza kadar bekler.
            System.Threading.Tasks.Task<InstallResult> t = System.Threading.Tasks.Task.Run(() => InstallFromUpdate(c));
            if (t.Wait(TimeSpan.FromMinutes(45))) return t.Result;
            return InstallResult.Fail(L.T("Windows 45 dakikada kurulumu bitiremedi. Bilgisayarı yeniden başlatıp yeniden deneyin."));
        }

        InstallResult InstallFromUpdate(Candidate c)
        {
            try
            {
                object ins = Com.Call(Session, "CreateUpdateInstaller");
                Com.Set(ins, "Updates", Collection(c));
                try { Com.Set(ins, "ForceQuiet", true); } catch (Exception) { } // eski sürümlerde yok
                object r = Com.Call(ins, "Install");
                int code = Convert.ToInt32(Com.Get(r, "ResultCode"));
                bool restart = Com.Try(r, "RebootRequired", false);
                Log("Windows Update sonucu " + code + ", 0x" + Com.Try(r, "HResult", 0).ToString("X8") + ", yeniden başlatma " + restart + ": " + c.Title);
                if (code == 2 || code == 3) return InstallResult.Good(restart);
                return InstallResult.Fail(L.F("Windows kurulumu tamamlayamadı (0x{0}).", Com.Try(r, "HResult", 0).ToString("X8")));
            }
            catch (Exception x) { return InstallResult.Fail(Explain(x).Message); }
        }

        // ---------------------------------------------------------------- NVIDIA

        const string NvLookup = "https://www.nvidia.com/Download/API/lookupValueSearch.aspx?TypeID=";
        const string NvDrivers = "https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php";

        static string HttpText(string url)
        {
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
            r.Timeout = 30000; r.UserAgent = Setup.UserAgent; r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (WebResponse w = r.GetResponse())
            using (StreamReader s = new StreamReader(w.GetResponseStream(), Encoding.UTF8)) return s.ReadToEnd();
        }

        public List<NvidiaRelease> SearchNvidia(string gpuName, bool laptop, bool windows11)
        {
            string id = NvidiaParser.FindProduct(HttpText(NvLookup + "3"), HttpText(NvLookup + "2"), gpuName, laptop);
            if (id.Length == 0) { Log("NVIDIA listesinde bulunamadı: " + gpuName); return new List<NvidiaRelease>(); }
            string json = HttpText(NvDrivers + "?func=DriverManualLookup&pfid=" + id + "&osID=" + (windows11 ? "135" : "57")
                + "&languageCode=1033&beta=0&isWHQL=1&dltype=-1&dch=1&upCRD=0&qnf=0&sort1=0&numberOfResults=10");
            return NvidiaParser.Releases(json);
        }

        string NvidiaFile(Candidate c) { return Path.Combine(_downloads, "nvidia-" + c.Version + ".exe"); }

        void DownloadNvidia(Candidate c, Action<double> progress)
        {
            Uri u = new Uri(c.Url);
            if (u.Scheme != "https" || !u.Host.EndsWith(".download.nvidia.com", StringComparison.OrdinalIgnoreCase))
                throw new UserError(L.F("İndirme adresi NVIDIA'ya ait değil: {0}", u.Host));
            Directory.CreateDirectory(_downloads);
            string file = NvidiaFile(c), part = file + ".indiriliyor";
            if (File.Exists(file) && SignedBy(file, "NVIDIA Corporation")) return;
            long total;
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(u);
            r.Timeout = 30000; r.ReadWriteTimeout = 60000; r.UserAgent = Setup.UserAgent; r.AllowAutoRedirect = false;
            using (HttpWebResponse w = (HttpWebResponse)r.GetResponse())
            {
                if (w.StatusCode != HttpStatusCode.OK) throw new UserError(L.F("NVIDIA sunucusu dosyayı vermedi ({0}).", (int)w.StatusCode));
                total = w.ContentLength;
                DriveInfo drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(part)));
                if (total > 0 && drive.AvailableFreeSpace < total * 4) throw new UserError(L.F("Diskte yer yetersiz. Ekran kartı sürücüsü için en az {0} boş alan açın.", Text.Size(total * 4)));
                using (Stream s = w.GetResponseStream())
                using (FileStream f = File.Create(part))
                {
                    byte[] buf = new byte[262144]; long done = 0; int n; DateTime last = DateTime.MinValue;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        f.Write(buf, 0, n); done += n;
                        if ((DateTime.Now - last).TotalMilliseconds > 120) { last = DateTime.Now; progress(total > 0 ? (double)done / total : -1); }
                    }
                    if (total > 0 && done != total) throw new UserError(L.T("İndirme yarıda kesildi. Yeniden deneyin."));
                }
            }
            if (!SignedBy(part, "NVIDIA Corporation"))
            {
                File.Delete(part);
                throw new UserError(L.T("İndirilen dosyanın NVIDIA imzası doğrulanamadı. Dosya silindi, kurulmadı."));
            }
            if (File.Exists(file)) File.Delete(file);
            File.Move(part, file);
        }

        InstallResult InstallNvidia(Candidate c)
        {
            string file = NvidiaFile(c);
            if (!File.Exists(file) || !SignedBy(file, "NVIDIA Corporation")) return InstallResult.Fail(L.T("İndirilen dosya bulunamadı ya da imzası geçersiz."));
            // NVIDIA'nın belgelediği sessiz kurulum: yalnızca ekran sürücüsü, yeniden başlatma yok.
            ProcResult r = Proc.Run(file, "-s -n Display.Driver", 30 * 60 * 1000);
            Log("NVIDIA kurulum çıkış kodu " + r.Code);
            // Çıkış koduna değil, aygıtın gerçekten bildirdiği sürüme bakılır.
            for (int i = 0; i < 6; i++)
            {
                Device d = c.Target == null ? null : ReadInventory(false).Find(c.Target.InstanceId);
                if (d != null && Policy.NvidiaPublicVersion(d.DriverVersion) == c.Version)
                {
                    try { File.Delete(file); } catch (IOException) { }
                    return InstallResult.Good(r.Code != 0 || d.State == DeviceState.Restart);
                }
                Thread.Sleep(5000);
            }
            return InstallResult.Fail(L.F("NVIDIA kurulumu bitti ama yeni sürüm etkin görünmüyor (kod {0}).", r.Code));
        }

        // ---------------------------------------------------------------- imza doğrulama

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct TrustFile { public uint Size; [MarshalAs(UnmanagedType.LPWStr)] public string Path; public IntPtr Handle; public IntPtr Subject; }
        [StructLayout(LayoutKind.Sequential)]
        struct TrustData
        {
            public uint Size; public IntPtr Policy, Sip; public uint Ui, Revocation, Choice; public IntPtr File;
            public uint Action; public IntPtr State; public IntPtr Url; public uint Flags, Context; public IntPtr Signature;
        }
        [DllImport("wintrust.dll", ExactSpelling = true)]
        static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref TrustData data);

        public static bool SignedBy(string path, string company)
        {
            try
            {
                TrustFile f = new TrustFile { Path = path }; f.Size = (uint)Marshal.SizeOf(typeof(TrustFile));
                IntPtr pf = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(TrustFile)));
                try
                {
                    Marshal.StructureToPtr(f, pf, false);
                    TrustData d = new TrustData { Ui = 2, Revocation = 0, Choice = 1, File = pf, Action = 0, Flags = 0x10 };
                    d.Size = (uint)Marshal.SizeOf(typeof(TrustData));
                    Guid g = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
                    if (WinVerifyTrust(new IntPtr(-1), ref g, ref d) != 0) return false;
                }
                finally { Marshal.DestroyStructure(pf, typeof(TrustFile)); Marshal.FreeHGlobal(pf); }
                using (X509Certificate2 c = new X509Certificate2(X509Certificate.CreateFromSignedFile(path)))
                    return c.GetNameInfo(X509NameType.SimpleName, false).Equals(company, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        // ---------------------------------------------------------------- pnputil

        InstallResult Pnp(string args, int timeout)
        {
            ProcResult r = Proc.Run(Proc.System32("pnputil.exe"), args, timeout);
            Log("pnputil " + args + " -> " + r.Code + " " + Regex.Replace(r.Output, @"\s+", " ").Trim());
            if (r.Code == 0 || r.Code == 259) return InstallResult.Good(false);
            if (r.Code == 3010 || r.Code == 1641) return InstallResult.Good(true);
            return InstallResult.Fail(L.F("Windows işlemi tamamlayamadı (kod {0}).", r.Code));
        }
        static string Q(string s)
        {
            if (s.IndexOf('"') >= 0) throw new ArgumentException("Geçersiz karakter: " + s);
            return "\"" + s.TrimEnd('\\') + "\"";
        }

        public string ExportDriver(string inf, string folder)
        {
            if (!Regex.IsMatch(inf, @"^oem\d+\.inf$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return "";
            string dir = Path.Combine(folder, Path.GetFileNameWithoutExtension(inf));
            Directory.CreateDirectory(dir);
            if (!Pnp("/export-driver " + inf + " " + Q(dir), 300000).Ok) return "";
            return Directory.GetFiles(dir, "*.inf", SearchOption.AllDirectories).FirstOrDefault() ?? "";
        }
        public InstallResult AddDriver(string infPath) { return Pnp("/add-driver " + Q(infPath) + " /install", 600000); }
        public InstallResult RemoveDriver(string inf)
        {
            if (!Regex.IsMatch(inf, @"^oem\d+\.inf$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return InstallResult.Fail(L.T("Windows'un kendi sürücüsü kaldırılmaz."));
            return Pnp("/delete-driver " + inf + " /uninstall /force", 300000);
        }
        public InstallResult RestartDevice(string id) { return Pnp("/restart-device " + Q(id), 120000); }
        public InstallResult EnableDevice(string id) { return Pnp("/enable-device " + Q(id), 120000); }
        public InstallResult ReinstallDevice(string id)
        {
            InstallResult r = Pnp("/remove-device " + Q(id), 120000);
            RescanDevices();
            return r;
        }
        public void RescanDevices() { Pnp("/scan-devices", 180000); }

        public int ExportAll(string folder)
        {
            Directory.CreateDirectory(folder);
            InstallResult r = Pnp("/export-driver * " + Q(folder), 40 * 60 * 1000);
            int n = Directory.GetFiles(folder, "*.inf", SearchOption.AllDirectories).Length;
            if (n == 0 && !r.Ok) throw new UserError(L.T("Sürücüler dışa aktarılamadı.") + " " + r.Message);
            return n;
        }

        public Dictionary<string, HashSet<string>> ReadBackup(string folder)
        {
            Dictionary<string, HashSet<string>> map = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            if (!Directory.Exists(folder)) return map;
            foreach (string inf in Directory.GetFiles(folder, "*.inf", SearchOption.AllDirectories))
            {
                try { map[inf] = Inf.HardwareIds(Inf.ReadText(inf)); }
                catch (Exception x) { Log("INF okunamadı " + inf + ": " + x.Message); }
            }
            return map;
        }

        // ---------------------------------------------------------------- geri yükleme noktası

        public bool CreateRestorePoint(string name)
        {
            try
            {
                using (ManagementClass c = new ManagementClass(new ManagementScope(@"\\.\root\default"), new ManagementPath("SystemRestore"), null))
                {
                    string sys = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.System));
                    ManagementBaseObject en = c.GetMethodParameters("Enable"); en["Drive"] = sys;
                    c.InvokeMethod("Enable", en, null); // format sonrası sistem koruması çoğu zaman kapalı gelir
                    ManagementBaseObject p = c.GetMethodParameters("CreateRestorePoint");
                    p["Description"] = name; p["RestorePointType"] = 10; p["EventType"] = 100;
                    ManagementBaseObject r = c.InvokeMethod("CreateRestorePoint", p, null);
                    uint code = Convert.ToUInt32(r["ReturnValue"]);
                    Log("Geri yükleme noktası sonucu: " + code);
                    return code == 0;
                }
            }
            catch (Exception x) { Log("Geri yükleme noktası oluşturulamadı: " + x.Message); return false; }
        }
    }

    /// <summary>NVIDIA'nın resmi sorgu servisinin yanıtlarını okur.</summary>
    public static class NvidiaParser
    {
        public static string FindProduct(string productXml, string seriesXml, string gpuName, bool laptop)
        {
            HashSet<string> notebook = new HashSet<string>();
            foreach (XmlElement e in Load(seriesXml).GetElementsByTagName("LookupValue"))
                if (Child(e, "Name").IndexOf("Notebook", StringComparison.OrdinalIgnoreCase) >= 0) notebook.Add(Child(e, "Value"));
            string want = Policy.CleanGpu(gpuName);
            List<XmlElement> hits = Load(productXml).GetElementsByTagName("LookupValue").Cast<XmlElement>()
                .Where(e => Policy.CleanGpu(Child(e, "Name")) == want).ToList();
            bool mobile = laptop || want.Contains("LAPTOP GPU");
            XmlElement hit = hits.FirstOrDefault(e => notebook.Contains(e.GetAttribute("ParentID")) == mobile);
            return hit == null ? "" : Child(hit, "Value");
        }
        static XmlDocument Load(string xml)
        {
            XmlDocument d = new XmlDocument { XmlResolver = null };
            using (XmlReader r = XmlReader.Create(new StringReader(xml.TrimStart('\uFEFF', ' ', '\r', '\n')), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null })) d.Load(r);
            return d;
        }
        static string Child(XmlElement e, string name)
        {
            XmlElement c = e[name]; return c == null ? "" : c.InnerText.Trim();
        }

        public static List<NvidiaRelease> Releases(string json)
        {
            List<NvidiaRelease> list = new List<NvidiaRelease>();
            IDictionary<string, object> root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json) as IDictionary<string, object>;
            object ids;
            if (root == null || !root.TryGetValue("IDS", out ids) || !(ids is object[])) return list;
            foreach (object item in (object[])ids)
            {
                IDictionary<string, object> outer = item as IDictionary<string, object>;
                object io;
                if (outer == null || !outer.TryGetValue("downloadInfo", out io)) continue;
                IDictionary<string, object> d = io as IDictionary<string, object>;
                if (d == null) continue;
                NvidiaRelease r = new NvidiaRelease
                {
                    Version = S(d, "Version"), Url = S(d, "DownloadURL"), SizeText = S(d, "DownloadURLFileSize"), Name = S(d, "Name"),
                    Whql = S(d, "IsWHQL") == "1", Beta = S(d, "IsBeta") == "1"
                };
                DateTime t;
                if (DateTime.TryParseExact(S(d, "ReleaseDateTime"), "ddd MMM dd, yyyy", CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out t)) r.Released = t;
                object series;
                if (d.TryGetValue("series", out series) && series is object[])
                    foreach (object so in (object[])series)
                    {
                        IDictionary<string, object> sd = so as IDictionary<string, object>; object pr;
                        if (sd == null || !sd.TryGetValue("products", out pr) || !(pr is object[])) continue;
                        foreach (object po in (object[])pr)
                        {
                            IDictionary<string, object> pd = po as IDictionary<string, object>;
                            if (pd != null) r.Products.Add(S(pd, "productName"));
                        }
                    }
                list.Add(r);
            }
            return list;
        }
        static string S(IDictionary<string, object> d, string k)
        {
            object v; return d.TryGetValue(k, out v) && v != null ? Uri.UnescapeDataString(Convert.ToString(v, CultureInfo.InvariantCulture)).Trim() : "";
        }
        public static long ParseSize(string s)
        {
            Match m = Regex.Match(s ?? "", @"([\d.]+)\s*(KB|MB|GB)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!m.Success) return 0;
            double v = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            string u = m.Groups[2].Value.ToUpperInvariant();
            return (long)(v * (u == "GB" ? 1073741824.0 : u == "MB" ? 1048576.0 : 1024.0));
        }
    }
}
