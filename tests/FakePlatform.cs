using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Lehim
{
    /// <summary>Yalnızca geliştirme ve test için uydurma bilgisayar. Dağıtılan programda bulunmaz.</summary>
    public sealed class FakePlatform : IPlatform
    {
        public List<Device> Devices = new List<Device>();
        public List<Candidate> Updates = new List<Candidate>();
        public List<NvidiaRelease> Nvidia = new List<NvidiaRelease>();
        public Dictionary<string, HashSet<string>> BackupMap = new Dictionary<string, HashSet<string>>();
        public Dictionary<string, Action<Device>> OnAdd = new Dictionary<string, Action<Device>>();
        public HashSet<string> BreaksDevice = new HashSet<string>(), FailsInstall = new HashSet<string>(), WantsRestart = new HashSet<string>(), CuredByRestart = new HashSet<string>(), CuredByReinstall = new HashSet<string>();
        public List<string> Calls = new List<string>();
        public bool Internet = true; public string Power = ""; public UserError SearchFails; public int Speed = 0; public bool RestoreOk = true;
        int _oem = 100;

        public static Device Dev(string id, string name, string cls, int code, string ver, string prov, string inf, DateTime? date, params string[] ids)
        {
            Device d = new Device { InstanceId = id, Name = name, ClassName = cls, ProblemCode = code, DriverVersion = ver, DriverProvider = prov, InfName = inf, DriverDate = date };
            d.Ids.AddRange(ids.Select(x => x.ToUpperInvariant())); d.Category = Categories.Of(cls, d.Ids); return d;
        }
        static Device Copy(Device d)
        {
            Device n = new Device { InstanceId = d.InstanceId, Name = d.Name, ClassName = d.ClassName, ProblemCode = d.ProblemCode, DriverVersion = d.DriverVersion, DriverProvider = d.DriverProvider, InfName = d.InfName, DriverDate = d.DriverDate, Category = d.Category, Manufacturer = d.Manufacturer };
            n.Ids.AddRange(d.Ids); return n;
        }
        Device Real(string id) { return Devices.First(d => d.InstanceId == id); }

        public Inventory ReadInventory(bool full)
        {
            Thread.Sleep(Speed / 4);
            Inventory v = new Inventory { PcMaker = Maker, PcModel = Model, Board = "Demo Board X1", Bios = "1.07", BiosDate = new DateTime(2025, 3, 4), Cpu = "Demo CPU 8-Core", Os = "Windows 11 25H2 (26200.1)", Build = 26200, IsLaptop = true, MemoryModules = 2, MemoryBytes = 17179869184 };
            v.Memory.Add("8 GB 3200 MT/s"); v.Memory.Add("8 GB 3200 MT/s");
            v.Disks.Add(new DiskInfo { Name = "Demo NVMe 512 GB", Kind = "NVMe SSD", Size = 512110190592, Health = 0 });
            v.Devices.AddRange(Devices.Select(Copy)); return v;
        }
        public bool HasInternet() { return Internet; }
        public string PowerWarning() { return Power; }
        public List<Candidate> SearchWindowsUpdate() { Thread.Sleep(Speed * 4); if (SearchFails != null) throw SearchFails; return Updates.ToList(); }
        public bool Excluded, ExcludedStays;
        public bool DriversExcluded() { return Excluded; }
        public bool AllowDrivers() { Calls.Add("ayar"); Thread.Sleep(Speed / 2); if (!ExcludedStays) { Excluded = false; Updates = Hidden; } return !Excluded; }
        public List<Candidate> Hidden = new List<Candidate>();
        public List<NvidiaRelease> SearchNvidia(string g, bool l, bool w) { return Nvidia; }
        public void Download(Candidate c, Action<double> p) { Calls.Add("indir " + c.Key); for (int i = 0; i <= 10; i++) { p(i / 10.0); Thread.Sleep(Speed / 10); } }
        public InstallResult Install(Candidate c)
        {
            Calls.Add("kur " + c.Key); Thread.Sleep(Speed);
            if (FailsInstall.Contains(c.Key)) return InstallResult.Fail(L.F("Windows kurulumu tamamlayamadı (0x{0}).", "800F0246"));
            if (c.Target != null)
            {
                Device d = Real(c.Target.InstanceId);
                d.InfName = "oem" + (_oem++) + ".inf"; d.DriverVersion = c.Version; d.DriverProvider = c.Provider; d.DriverDate = c.DriverDate;
                d.ProblemCode = BreaksDevice.Contains(c.Key) ? 43 : 0;
            }
            return InstallResult.Good(WantsRestart.Contains(c.Key));
        }
        public bool CreateRestorePoint(string n) { Calls.Add("nokta"); Thread.Sleep(Speed); return RestoreOk; }
        public string ExportDriver(string inf, string folder) { Calls.Add("sakla " + inf); Directory.CreateDirectory(folder); string f = Path.Combine(folder, inf); File.WriteAllText(f, "x"); return f; }
        public InstallResult AddDriver(string p)
        {
            Calls.Add("ekle " + p); Thread.Sleep(Speed / 2);
            foreach (Device d in Devices) { HashSet<string> ids; if (BackupMap.TryGetValue(p, out ids) && d.Ids.Any(ids.Contains)) { d.ProblemCode = 0; d.InfName = Path.GetFileName(p.Replace('\\', '/')); d.DriverVersion = "1.0.0.1"; if (d.Category == "ag") Internet = true; } }
            Action<Device> a; if (OnAdd.TryGetValue(Path.GetFileName(p.Replace('\\', '/')), out a)) foreach (Device d in Devices) a(d);
            return InstallResult.Good(false);
        }
        public InstallResult RemoveDriver(string inf) { Calls.Add("sil " + inf); foreach (Device d in Devices) if (d.InfName == inf) { d.InfName = ""; d.DriverVersion = ""; d.ProblemCode = 28; } return InstallResult.Good(false); }
        public InstallResult RestartDevice(string id) { Calls.Add("yeniden " + id); Thread.Sleep(Speed); if (CuredByRestart.Contains(id)) Real(id).ProblemCode = 0; return InstallResult.Good(false); }
        public InstallResult ReinstallDevice(string id) { Calls.Add("tanit " + id); if (CuredByReinstall.Contains(id)) Real(id).ProblemCode = 0; return InstallResult.Good(false); }
        public InstallResult EnableDevice(string id) { Real(id).ProblemCode = 0; return InstallResult.Good(false); }
        public void RescanDevices() { }
        public List<MonitorInfo> Monitors = new List<MonitorInfo>(); public Dictionary<string, string> StartMenu = new Dictionary<string, string>(); public string Maker = "Demo", Model = "Laptop 15";
        public List<MonitorInfo> ReadMonitors(bool laptop) { return Monitors; }
        public Dictionary<string, string> ReadStartMenu() { Thread.Sleep(Speed / 2); return StartMenu; }
        public int ExportAll(string f) { Directory.CreateDirectory(f); File.WriteAllText(Path.Combine(f, "a.inf"), "x"); Thread.Sleep(Speed * 3); return 1; }
        public Dictionary<string, HashSet<string>> ReadBackup(string f) { return BackupMap; }
        public void Wait(int ms) { Thread.Sleep(Speed == 0 ? 0 : Math.Min(ms, Speed) / 4); }
    }
}
