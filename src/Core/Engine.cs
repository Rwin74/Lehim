using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace Lehim
{
    public enum Step { RestorePoint, Backup, Offline, Download, Install, Repair, Verify }
    public enum StepState { Waiting, Running, Done, Warning, Skipped }

    public sealed class Progress
    {
        public Step Step; public StepState State; public string Detail = ""; public double Fraction = -1; public string Category = "";
    }

    public sealed class RunResult
    {
        public List<string> Installed = new List<string>();
        public List<string> Repaired = new List<string>();
        public List<string> RolledBack = new List<string>();
        public List<string> Failed = new List<string>();
        public List<Device> Remaining = new List<Device>();
        /// <summary>Bu işlemde geçmişe yazılanlar, olduğu sırayla.</summary>
        public List<HistoryItem> Log = new List<HistoryItem>();
        public bool NeedsRestart, Cancelled;
        public bool Any { get { return Installed.Count + Repaired.Count + RolledBack.Count + Failed.Count > 0; } }
    }

    /// <summary>Tarama, kurulum, doğrulama ve geri alma akışı.</summary>
    public sealed class Engine
    {
        readonly IPlatform _p;
        readonly Store _s;
        public Inventory Inventory;
        public List<Candidate> Candidates = new List<Candidate>();
        /// <summary>Katalog araması başarısızsa nedeni. Boşsa arama tamamlandı.</summary>
        public UserError SearchError;
        /// <summary>Katalog boş döndü ama Windows'ta sürücüleri dışarıda bırakan ayar açık: "güncel" denemez.</summary>
        public bool ResultsInDoubt;
        public bool Offline;
        public DateTime? LastScan;

        public Engine(IPlatform p, Store s) { _p = p; _s = s; }
        public IPlatform Platform { get { return _p; } }
        public Store Store { get { return _s; } }

        // ------------------------------------------------------------ tarama

        public Inventory ReadHardware()
        {
            Inventory = _p.ReadInventory(true);
            LastScan = DateTime.Now;
            _s.Log("Tarama: " + Inventory.Title + ", " + Inventory.Os + ", " + Inventory.Devices.Count + " aygıt");
            foreach (Device d in Inventory.Problems) _s.Log("Sorunlu aygıt: " + d.Name + " kod " + d.ProblemCode + " " + d.InstanceId);
            return Inventory;
        }

        public void SearchDrivers()
        {
            SearchError = null; Offline = false; ResultsInDoubt = false; Candidates = new List<Candidate>();
            if (!_p.HasInternet()) { Offline = true; return; }
            List<Candidate> found = new List<Candidate>();
            try { found.AddRange(_p.SearchWindowsUpdate()); ResultsInDoubt = found.Count == 0 && _p.DriversExcluded(); }
            catch (UserError x) { SearchError = x; _s.Log("Arama hatası: " + x.Message); }

            foreach (Device gpu in Inventory.Devices.Where(d => d.IsNvidiaGpu && d.ClassName.Equals("Display", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                try
                {
                    // Windows'un geçici sürücüsünde kartın adı bilinmez; o zaman ad Windows Update kaydından alınır.
                    string name = gpu.IsBasicDisplay || gpu.State == DeviceState.Missing
                        ? found.Where(c => c.DriverClass.Equals("Display", StringComparison.OrdinalIgnoreCase) && gpu.Ids.Contains(c.HardwareId.ToUpperInvariant())).Select(c => c.Model).FirstOrDefault() ?? ""
                        : gpu.Name;
                    if (name.Length == 0) continue;
                    NvidiaRelease r = Policy.PickNvidia(_p.SearchNvidia(name, Inventory.IsLaptop, Inventory.IsWindows11), name, _s.Settings.WaitDays, DateTime.Now);
                    if (r == null) continue;
                    found.Add(new Candidate
                    {
                        Key = "nv:" + r.Version, Source = Source.Nvidia, Title = r.Name + " " + r.Version, DriverClass = "Display", Provider = "NVIDIA",
                        Model = name, Version = r.Version, DriverDate = r.Released, PublishedAt = r.Released, Url = r.Url, Size = NvidiaParser.ParseSize(r.SizeText), Target = gpu
                    });
                }
                catch (Exception x) { _s.Log("NVIDIA sorgusu başarısız: " + x.Message); }
            }
            Policy.Evaluate(found, Inventory, _s.State, _s.Settings, DateTime.Now);
            Candidates = found;
            if (SearchError == null) { _s.State.LastSearch = DateTime.Now.ToString("o"); _s.Save(); }
            foreach (Candidate c in found) _s.Log("Karar " + c.Decision + ": " + c.Title + " | " + c.Reason);
        }

        // ------------------------------------------------------------ yedek klasörü

        /// <summary>Yedek klasörünün adı dile göre değişir; ararken ikisine de bakılır.</summary>
        public static readonly string[] BackupNames = { "Lehim Yedek", "Lehim Backup" };
        static string BackupIn(string folder)
        {
            return BackupNames.Select(n => Path.Combine(folder, n, "suruculer")).FirstOrDefault(Directory.Exists) ?? "";
        }
        public static bool HasBackup(string folder) { return BackupIn(folder).Length > 0; }

        /// <summary>USB bellek başka sürücü harfiyle takılsa da yedeği bulur.</summary>
        public string FindBackup()
        {
            string f = _s.Settings.BackupFolder;
            if (string.IsNullOrEmpty(f)) return "";
            string direct = BackupIn(f);
            if (direct.Length > 0) return direct;
            string root = Path.GetPathRoot(f) ?? "";
            if (root.Length == 0 || root.StartsWith(@"\\")) return "";
            string rest = f.Substring(root.Length);
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    string p = BackupIn(Path.Combine(d.RootDirectory.FullName, rest));
                    if (p.Length > 0) return p;
                }
                catch (IOException) { }
            }
            return "";
        }

        public int Backup(string folder)
        {
            string found = BackupIn(folder);
            string home = found.Length > 0 ? Path.GetDirectoryName(found) : Path.Combine(folder, BackupNames[L.Code == "tr" ? 0 : 1]);
            string fresh = Path.Combine(home, "suruculer.yeni"), live = Path.Combine(home, "suruculer"), old = Path.Combine(home, "suruculer.eski");
            if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
            Directory.CreateDirectory(fresh);
            int n = _p.ExportAll(fresh);
            // Yeni yedek tamamlanmadan eskisi silinmez.
            if (Directory.Exists(old)) Directory.Delete(old, true);
            if (Directory.Exists(live)) Directory.Move(live, old);
            Directory.Move(fresh, live);
            if (Directory.Exists(old)) Directory.Delete(old, true);
            if (Inventory == null) ReadHardware();
            File.WriteAllText(Path.Combine(home, "bilgi.txt"),
                Inventory.Title + Environment.NewLine + Text.Date(DateTime.Now) + Environment.NewLine + L.F("{0} sürücü", n) + Environment.NewLine + Inventory.Os + Environment.NewLine);
            _s.AddHistory("yedek", L.F("{0} sürücü yedeklendi", n), live);
            _s.Save();
            return n;
        }

        // ------------------------------------------------------------ kurulum ve onarım

        static readonly HashSet<string> SafeToReinstall = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "Net", "MEDIA", "Bluetooth", "Camera", "Image", "Biometric", "Sensor", "MTD", "SmartCardReader", "WPD" };

        /// <summary>Sistem diskini ya da kartın omurgasını durdurmak Windows'u düşürebilir; bunlara dokunulmaz.</summary>
        static readonly HashSet<string> NeverRestart = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "SCSIAdapter", "HDC", "DiskDrive", "Volume", "VolumeSnapshot", "System", "Computer", "Processor", "Firmware" };

        /// <summary>Windows'un üzerinde durduğu diskin sürücüsü buradan geri alınmaz; geri yükleme noktası bunun içindir.</summary>
        static readonly HashSet<string> NeverUndo = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "SCSIAdapter", "HDC", "DiskDrive", "Volume", "Firmware" };

        static bool Broken(Device d) { return d != null && (d.State == DeviceState.Faulty || d.State == DeviceState.Missing); }

        public RunResult Run(bool onlyProblems, Action<Progress> report, CancellationToken cancel)
        {
            RunResult res = new RunResult();
            string power = _p.PowerWarning();
            if (power.Length > 0) throw new UserError(power);
            if (Inventory == null) ReadHardware();

            Action<Step, StepState, string, double, string> say = delegate(Step st, StepState ss, string detail, double frac, string cat)
            { if (report != null) report(new Progress { Step = st, State = ss, Detail = detail, Fraction = frac, Category = cat }); };

            List<Candidate> chosen = Candidates.Where(c => c.Selected && c.Decision != Decision.Skip && (!onlyProblems || (c.Target != null && c.Target.NeedsDriver))).ToList();
            List<Device> problems = Inventory.Problems.ToList();
            if (chosen.Count == 0 && problems.Count == 0) return res;

            PruneOldCopies();
            HistoryItem top = _s.State.History.FirstOrDefault();

            // 1. Geri yükleme noktası
            if (_s.Settings.RestorePoint)
            {
                say(Step.RestorePoint, StepState.Running, L.T("Windows geri yükleme noktası oluşturuluyor"), -1, "");
                bool ok = _p.CreateRestorePoint(L.T("Lehim: sürücü işlemi öncesi"));
                say(Step.RestorePoint, ok ? StepState.Done : StepState.Warning, ok ? L.T("Geri yükleme noktası hazır") : L.T("Windows geri yükleme noktası oluşturmadı. Sürücüler yine de tek tek yedeklenecek"), 1, "");
            }
            else say(Step.RestorePoint, StepState.Skipped, L.T("Ayarlardan kapatılmış"), 1, "");

            // 2. Değişecek sürücülerin kopyası
            Dictionary<string, string> oldInf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            List<Device> touched = chosen.Where(c => c.Target != null).Select(c => c.Target).Concat(problems)
                .Where(d => d.IsVendorDriver).GroupBy(d => d.InfName, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
            string keep = Path.Combine(_s.Folder, "onceki", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            for (int i = 0; i < touched.Count; i++)
            {
                say(Step.Backup, StepState.Running, touched[i].Name, (double)i / touched.Count, touched[i].Category);
                string p = _p.ExportDriver(touched[i].InfName, keep);
                if (p.Length > 0) oldInf[touched[i].InfName] = p;
            }
            say(Step.Backup, touched.Count == 0 ? StepState.Skipped : StepState.Done, touched.Count == 0 ? L.T("Değişecek üretici sürücüsü yok") : L.F("{0} sürücünün şu anki hali saklandı", oldInf.Count), 1, "");

            // 3. Eksikleri önce yedekten tamamla: internet yokken de çalışır.
            string backup = FindBackup();
            if (problems.Count > 0 && backup.Length > 0)
            {
                say(Step.Offline, StepState.Running, L.T("Sürücü yedeği okunuyor"), -1, "");
                Dictionary<string, HashSet<string>> map = _p.ReadBackup(backup);
                HashSet<string> done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                List<Device> targets = problems.Where(d => d.State == DeviceState.Missing || d.IsBasicDisplay).OrderBy(d => d.Category == "ag" ? 0 : 1).ToList();
                int fixedCount = 0;
                foreach (Device d in targets)
                {
                    if (cancel.IsCancellationRequested) break;
                    foreach (string inf in map.Where(kv => d.Ids.Any(kv.Value.Contains)).Select(kv => kv.Key).ToList())
                    {
                        if (!done.Add(inf)) continue;
                        say(Step.Offline, StepState.Running, d.Name, -1, d.Category);
                        InstallResult r = _p.AddDriver(inf);
                        res.NeedsRestart |= r.NeedsRestart;
                    }
                }
                Inventory now = _p.ReadInventory(false);
                foreach (Device d in targets)
                {
                    Device n = now.Find(d.InstanceId);
                    if (n == null || Broken(n)) continue;
                    fixedCount++; res.Repaired.Add(n.Name);
                    _s.AddHistory("onarildi", n.Name, L.T("Yedekten kuruldu"));
                }
                Inventory = now;
                say(Step.Offline, StepState.Done, fixedCount == 0 ? L.T("Yedekte uygun sürücü bulunamadı") : L.F("{0} aygıt yedekten kuruldu", fixedCount), 1, "");

                if (Offline && fixedCount > 0 && WaitForInternet())
                {
                    say(Step.Offline, StepState.Done, L.F("{0} aygıt yedekten kuruldu, internet geldi", fixedCount), 1, "");
                    SearchDrivers();
                    chosen = Candidates.Where(c => c.Selected && (!onlyProblems || (c.Target != null && c.Target.NeedsDriver))).ToList();
                }
                else
                {
                    HashSet<string> manual = new HashSet<string>(chosen.Where(c => c.Decision == Decision.Offer).Select(c => c.Key));
                    HashSet<string> wanted = new HashSet<string>(chosen.Select(c => c.Key));
                    Policy.Evaluate(Candidates, Inventory, _s.State, _s.Settings, DateTime.Now);
                    foreach (Candidate c in Candidates) c.Selected = wanted.Contains(c.Key) && (c.Decision == Decision.Install || (c.Decision == Decision.Offer && manual.Contains(c.Key)));
                    chosen = Candidates.Where(c => c.Selected && (!onlyProblems || (c.Target != null && c.Target.NeedsDriver))).ToList();
                }
            }
            else say(Step.Offline, StepState.Skipped, problems.Count == 0 ? L.T("Eksik sürücü yok") : L.T("Yedek yok"), 1, "");

            // 4. Önce hepsi iner: ağ sürücüsü değişirken bağlantı kopsa da kurulum sürer.
            List<Candidate> ready = new List<Candidate>();
            for (int i = 0; i < chosen.Count && !cancel.IsCancellationRequested; i++)
            {
                Candidate c = chosen[i]; int index = i;
                string cat = c.Target == null ? "" : c.Target.Category;
                string label = Name(c) + (c.Size > 0 ? ", " + Text.Size(c.Size) : "");
                say(Step.Download, StepState.Running, label, (double)i / chosen.Count, cat);
                try
                {
                    _p.Download(c, f => say(Step.Download, StepState.Running, label, f < 0 ? (double)index / chosen.Count : (index + f) / chosen.Count, cat));
                    ready.Add(c);
                }
                catch (Exception x) { Fail(res, c, x.Message, false); }
            }
            say(Step.Download, chosen.Count == 0 ? StepState.Skipped : ready.Count == chosen.Count ? StepState.Done : StepState.Warning,
                chosen.Count == 0 ? L.T("İndirilecek sürücü yok") : L.F("{0} / {1} sürücü indi", ready.Count, chosen.Count), 1, "");

            // 5. Sırayla kur, her birinden sonra bütün aygıtları denetle.
            int good = 0;
            for (int i = 0; i < ready.Count && !cancel.IsCancellationRequested; i++)
            {
                Candidate c = ready[i];
                string cat = c.Target == null ? "" : c.Target.Category;
                say(Step.Install, StepState.Running, Name(c), (double)i / ready.Count, cat);
                Dictionary<string, Device> before = _p.ReadInventory(false).Devices.GroupBy(d => d.InstanceId, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
                InstallResult r = _p.Install(c);
                if (!r.Ok) { Fail(res, c, r.Message, true); continue; }

                List<Device> hurt = Settle(before);
                Inventory = _p.ReadInventory(false);
                if (hurt.Count > 0 && !r.NeedsRestart)
                {
                    say(Step.Install, StepState.Running, L.F("{0} sorun çıkardı, geri alınıyor", Name(c)), (double)i / ready.Count, cat);
                    foreach (Device broken in hurt) RollBack(broken, before[broken.InstanceId], oldInf);
                    Inventory = _p.ReadInventory(false);
                    bool still = hurt.Any(d => Broken(Inventory.Find(d.InstanceId)));
                    _s.State.RolledBack.Add(c.Key);
                    res.RolledBack.Add(Name(c));
                    _s.AddHistory("gerialindi", Name(c), (hurt[0].Name == Name(c) ? "" : hurt[0].Name + ": ") + Text.Problem(hurt[0].ProblemCode) + (still ? " " + L.T("Önceki sürücü de aygıtı düzeltmedi.") : ""));
                    _s.Save();
                    continue;
                }
                good++;
                _s.State.Installed.Add(c.Key); _s.State.Failures.Remove(c.Key);
                Device after = c.Target == null ? null : Inventory.Find(c.Target.InstanceId);
                string to = !c.IsAddOn && after != null && after.DriverVersion.Length > 0 && after.DriverVersion != c.InstalledVersion ? after.DriverVersion : c.ShownVersion;
                res.Installed.Add(Name(c));
                res.NeedsRestart |= r.NeedsRestart;
                HistoryItem h = _s.AddHistory("kuruldu", Name(c), c.InstalledVersion.Length > 0 && !c.IsAddOn ? L.F("{0} yerine {1}", c.InstalledVersion, to) : to);
                string p = null; Device was = null;
                if (c.Target != null)
                {
                    before.TryGetValue(c.Target.InstanceId, out was);
                    oldInf.TryGetValue(was == null ? "" : was.InfName, out p);
                }
                if (c.Target != null && !c.IsAddOn && !NeverUndo.Contains(c.Target.ClassName))
                {
                    h.DeviceId = c.Target.InstanceId; h.Key = c.Key; h.OldInfPath = p ?? ""; h.OldInfName = was == null ? "" : was.InfName;
                    h.NewInfName = after != null && after.InfName != h.OldInfName ? after.InfName : "";
                }
                if (r.NeedsRestart && c.Target != null)
                {
                    _s.State.Pending.Add(new PendingCheck { DeviceId = c.Target.InstanceId, DeviceName = c.Target.Name, Key = c.Key, Title = Name(c), OldInfPath = p ?? "", OldInfName = was == null ? "" : was.InfName });
                }
                _s.Save();
            }
            say(Step.Install, ready.Count == 0 ? StepState.Skipped : good == ready.Count ? StepState.Done : StepState.Warning,
                ready.Count == 0 ? L.T("Kurulacak sürücü yok") : L.F("{0} / {1} sürücü kuruldu", good, ready.Count), 1, "");

            // 6. Hâlâ hata veren aygıtları yeniden başlat; gerekirse kaldırıp yeniden tanıt.
            Inventory = _p.ReadInventory(false);
            List<Device> faulty = Inventory.Devices.Where(d => d.State == DeviceState.Faulty).ToList();
            int cured = 0;
            foreach (Device d in faulty)
            {
                if (cancel.IsCancellationRequested) break;
                say(Step.Repair, StepState.Running, d.Name, -1, d.Category);
                if (Repair(d)) { cured++; res.Repaired.Add(d.Name); }
            }
            say(Step.Repair, faulty.Count == 0 ? StepState.Skipped : cured == faulty.Count ? StepState.Done : StepState.Warning,
                faulty.Count == 0 ? L.T("Hata veren aygıt yok") : L.F("{0} / {1} aygıt düzeldi", cured, faulty.Count), 1, "");

            // 7. Son durum
            say(Step.Verify, StepState.Running, L.T("Bütün aygıtlar yeniden okunuyor"), -1, "");
            Inventory = _p.ReadInventory(false); LastScan = DateTime.Now;
            res.Remaining = Inventory.Problems.ToList();
            res.NeedsRestart |= Inventory.Devices.Any(d => d.State == DeviceState.Restart);
            res.Cancelled = cancel.IsCancellationRequested;
            Policy.Evaluate(Candidates, Inventory, _s.State, _s.Settings, DateTime.Now);
            res.Log = _s.State.History.TakeWhile(h => h != top).Reverse().ToList();
            say(Step.Verify, res.Remaining.Count == 0 ? StepState.Done : StepState.Warning,
                res.Remaining.Count == 0 ? L.F("{0} aygıtın hepsi çalışıyor", Inventory.Devices.Count) : L.F("{0} aygıt hâlâ ilgi istiyor", res.Remaining.Count), 1, "");
            _s.Save();
            return res;
        }

        /// <summary>Son beş işlemin sürücü kopyaları yeter; bekleyen denetimin ihtiyaç duyduğu silinmez.</summary>
        void PruneOldCopies()
        {
            try
            {
                string root = Path.Combine(_s.Folder, "onceki");
                if (!Directory.Exists(root)) return;
                foreach (string d in Directory.GetDirectories(root).OrderByDescending(x => x).Skip(5))
                    if (!_s.State.Pending.Any(p => p.OldInfPath.StartsWith(d, StringComparison.OrdinalIgnoreCase))) Directory.Delete(d, true);
            }
            catch (Exception x) { _s.Log("Eski kopyalar silinemedi: " + x.Message); }
        }

        bool WaitForInternet()
        {
            for (int i = 0; i < 6; i++) { if (_p.HasInternet()) return true; _p.Wait(5000); }
            return false;
        }

        /// <summary>Kurulumdan sonra aygıtların oturmasını bekler; önce sağlam olup şimdi bozuk olanları döner.</summary>
        List<Device> Settle(Dictionary<string, Device> before)
        {
            List<Device> hurt = new List<Device>();
            for (int i = 0; i < 5; i++)
            {
                _p.Wait(i == 0 ? 2000 : 4000);
                hurt = _p.ReadInventory(false).Devices.Where(d => Broken(d) && before.ContainsKey(d.InstanceId) && !Broken(before[d.InstanceId])).ToList();
                if (hurt.Count == 0) break;
            }
            return hurt;
        }

        void RollBack(Device now, Device was, Dictionary<string, string> oldInf)
        {
            if (now.IsVendorDriver && (was == null || !now.InfName.Equals(was.InfName, StringComparison.OrdinalIgnoreCase))) _p.RemoveDriver(now.InfName);
            string p;
            if (was != null && oldInf.TryGetValue(was.InfName, out p)) _p.AddDriver(p);
            _p.RescanDevices();
            _p.Wait(3000);
        }

        void Fail(RunResult res, Candidate c, string why, bool count)
        {
            res.Failed.Add(Name(c) + ": " + why);
            if (count) { int n; _s.State.Failures.TryGetValue(c.Key, out n); _s.State.Failures[c.Key] = n + 1; }
            _s.AddHistory("basarisiz", Name(c), why);
            _s.Save();
        }

        public static string Name(Candidate c)
        {
            if (c.Target != null && c.Target.Name.Length > 0 && !c.IsAddOn) return c.Target.Name;
            string n = c.Model.Length > 0 ? c.Model : c.Title;
            return c.IsAddOn ? L.F("{0} (ek paket)", n) : n;
        }

        /// <summary>Tek aygıt onarımı: yeniden başlat, olmazsa güvenli sınıflarda kaldırıp yeniden tanıt.</summary>
        public bool Repair(Device d)
        {
            if (NeverRestart.Contains(d.ClassName))
            {
                _s.AddHistory("basarisiz", d.Name, Text.Problem(d.ProblemCode) + " " + L.T("Çalışan Windows'ta durdurmak riskli olduğu için dokunulmadı."));
                _s.Save();
                return false;
            }
            Func<bool> healthy = delegate { _p.Wait(2500); Device n = _p.ReadInventory(false).Find(d.InstanceId); return n != null && !Broken(n); };
            _p.RestartDevice(d.InstanceId);
            string how = L.T("Aygıt yeniden başlatıldı");
            bool ok = healthy();
            if (!ok && SafeToReinstall.Contains(d.ClassName))
            {
                _p.ReinstallDevice(d.InstanceId);
                how = L.T("Aygıt kaldırılıp yeniden tanıtıldı");
                ok = healthy();
            }
            if (ok) _s.AddHistory("onarildi", d.Name, how);
            else _s.AddHistory("basarisiz", d.Name, Text.Problem(d.ProblemCode) + " " + L.T("Yeniden başlatma ve yeniden tanıtma çözmedi."));
            _s.Save();
            return ok;
        }

        public bool Enable(Device d)
        {
            _p.EnableDevice(d.InstanceId); _p.Wait(1500);
            Device n = _p.ReadInventory(false).Find(d.InstanceId);
            bool ok = n != null && n.State != DeviceState.Disabled;
            _s.AddHistory(ok ? "onarildi" : "basarisiz", d.Name, ok ? L.T("Aygıt etkinleştirildi") : L.T("Aygıt etkinleştirilemedi"));
            _s.Save();
            return ok;
        }

        /// <summary>Kullanıcının isteğiyle, Lehim'in kurduğu bir sürücüyü önceki haline döndürür. Hata metni ya da boş döner.</summary>
        public string Undo(HistoryItem h)
        {
            if (!h.CanUndo) return L.T("Bu kurulumun önceki sürücüsü artık saklı değil.");
            Device d = _p.ReadInventory(false).Find(h.DeviceId);
            if (d == null) return L.T("Aygıt şu an takılı değil.");
            if (h.NewInfName.Length > 0 && !d.InfName.Equals(h.NewInfName, StringComparison.OrdinalIgnoreCase))
                return L.T("Bu aygıtın sürücüsü o günden sonra yine değişmiş. Yanlış sürücüyü kaldırmamak için dokunulmadı.");
            Dictionary<string, string> old = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (h.OldInfPath.Length > 0) old[h.OldInfName] = h.OldInfPath;
            RollBack(d, new Device { InfName = h.OldInfName }, old);
            ReadHardware();
            Device now = Inventory.Find(h.DeviceId);
            if (now != null && now.InfName.Equals(d.InfName, StringComparison.OrdinalIgnoreCase)) return L.T("Windows önceki sürücüye dönmedi. Ayrıntısı günlükte.");
            h.Undone = true;
            _s.State.Installed.Remove(h.Key);
            // Önceden çalışan aygıt şimdi sürücüsüzse "döndü" denmez ve yeni sürüm yasaklanmaz: düzeltmek için gerekebilir.
            if (Broken(now) && h.OldInfName.Length > 0)
            {
                string bad = L.T("Yeni sürücü kaldırıldı ama önceki geri gelmedi. Genel bakış sayfasındaki \"Sorunları düzelt\" ile yeniden kurabilirsiniz.");
                _s.AddHistory("basarisiz", h.Title, bad); _s.Save();
                Policy.Evaluate(Candidates, Inventory, _s.State, _s.Settings, DateTime.Now);
                return bad;
            }
            if (!_s.State.RolledBack.Contains(h.Key)) _s.State.RolledBack.Add(h.Key);
            _s.AddHistory("gerialindi", h.Title, now != null && now.DriverVersion.Length > 0 ? L.F("Siz istediniz. Kurulu sürüm şimdi {0}.", now.DriverVersion) : L.T("Siz istediniz."));
            _s.Save();
            Policy.Evaluate(Candidates, Inventory, _s.State, _s.Settings, DateTime.Now);
            return "";
        }

        public void SetIgnored(Candidate c, bool on)
        {
            if (on) { if (!_s.State.Ignored.Contains(c.Key)) _s.State.Ignored.Add(c.Key); }
            else _s.State.Ignored.Remove(c.Key);
            _s.Save();
            Policy.Evaluate(Candidates, Inventory, _s.State, _s.Settings, DateTime.Now);
        }

        /// <summary>Yeniden başlatma bekleyen kurulumların açılıştaki denetimi.</summary>
        public List<string> VerifyPending()
        {
            List<string> undone = new List<string>();
            if (_s.State.Pending.Count == 0) return undone;
            if (Inventory == null) ReadHardware();
            foreach (PendingCheck p in _s.State.Pending.ToList())
            {
                Device d = Inventory.Find(p.DeviceId);
                if (Broken(d))
                {
                    Dictionary<string, string> old = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (p.OldInfPath.Length > 0 && File.Exists(p.OldInfPath)) old[p.OldInfName] = p.OldInfPath;
                    RollBack(d, new Device { InfName = p.OldInfName }, old);
                    _s.State.Installed.Remove(p.Key); _s.State.RolledBack.Add(p.Key);
                    _s.AddHistory("gerialindi", p.Title, L.F("Yeniden başlatmadan sonra: {0}", Text.Problem(d.ProblemCode)));
                    undone.Add(p.Title);
                }
                _s.State.Pending.Remove(p);
            }
            _s.Save();
            if (undone.Count > 0) ReadHardware();
            return undone;
        }

        public bool SearchDue
        {
            get
            {
                DateTime t;
                return !DateTime.TryParse(_s.State.LastSearch, null, System.Globalization.DateTimeStyles.RoundtripKind, out t) || (DateTime.Now - t).TotalHours >= 20;
            }
        }
    }
}
