using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Lehim
{
    static class Tests
    {
        static int _ok, _bad;
        static void Eq<T>(string name, T got, T want) { if (EqualityComparer<T>.Default.Equals(got, want)) _ok++; else { _bad++; Console.WriteLine("HATA  " + name + ": beklenen <" + want + ">, gelen <" + got + ">"); } }
        static readonly DateTime Now = new DateTime(2026, 12, 23, 12, 0, 0);

        static Store NewStore() { string d = Path.Combine(Path.GetTempPath(), "lehim-test-" + Guid.NewGuid().ToString("N")); return new Store(d); }
        static Candidate Wu(string key, string cls, string prov, string hw, string ver, DateTime? date, DateTime? pub)
        { return new Candidate { Key = key, DriverClass = cls, Provider = prov, HardwareId = hw, Version = ver, DriverDate = date, PublishedAt = pub, Title = prov + " - " + cls + " - " + ver, Model = key }; }
        static readonly DateTime Old = new DateTime(2024, 1, 10), Mid = new DateTime(2025, 5, 1);

        static Inventory Inv(params Device[] d) { Inventory v = new Inventory(); v.Devices.AddRange(d); return v; }
        static Candidate Judge(Candidate c, Device d, State st = null, Settings se = null)
        { List<Candidate> l = new List<Candidate> { c }; Policy.Evaluate(l, Inv(d), st ?? new State(), se ?? new Settings(), Now); return c; }
        static Device Audio(int code, string ver, string prov, string inf) { return FakePlatform.Dev("A1", "Ses", "MEDIA", code, ver, prov, inf, new DateTime(2024, 6, 1), "HDAUDIO\\FUNC_01&VEN_10EC&DEV_0256"); }
        const string Hda = "hdaudio\\func_01&ven_10ec&dev_0256";

        static void Rules()
        {
            Eq("başlıktan sürüm", Policy.VersionFromTitle("Realtek Semiconductor Corp. - MEDIA - 6.0.9549.1"), "6.0.9549.1");
            Eq("başlıkta sürüm yok", Policy.VersionFromTitle("Intel - Bluetooth - 3/2/2024 12:00:00 AM"), "");
            Eq("başlıkta model rakamı", Policy.VersionFromTitle("Intel(R) Wi-Fi 6 AX201 160MHz"), "");
            Eq("nvidia sürüm", Policy.NvidiaPublicVersion("32.0.15.6636"), "566.36");
            Eq("nvidia sürüm 621", Policy.NvidiaPublicVersion("32.0.16.2147"), "621.47");
            Eq("nvidia zaten kısa", Policy.NvidiaPublicVersion("621.40"), "621.40");
            Eq("sürüm karşılaştırma", Policy.CompareVersions("10.0.2", "10.0.2.0"), (int?)0);
            Eq("sürüm karşılaştırma 9<10", Policy.CompareVersions("6.0.9.1", "6.0.10.1") < 0, true);
            Eq("geçersiz sürüm", Policy.CompareVersions("yok", "1.2.3"), (int?)null);

            Candidate c = Judge(Wu("u1", "MEDIA", "Realtek", Hda, "6.0.9600.1", Mid, Mid), Audio(0, "6.0.9000.1", "Realtek Semiconductor Corp.", "oem5.inf"));
            Eq("yeni sürüm kurulur", c.Decision, Decision.Install); Eq("kurulu sürüm yazılır", c.InstalledVersion, "6.0.9000.1");
            Eq("aynı sürüm elenir", Judge(Wu("u", "MEDIA", "Realtek", Hda, "6.0.9000.1", Mid, Mid), Audio(0, "6.0.9000.1", "Realtek", "oem5.inf")).Decision, Decision.Skip);
            Eq("eski sürüm elenir", Judge(Wu("u", "MEDIA", "Realtek", Hda, "6.0.8000.1", Mid, Mid), Audio(0, "6.0.9000.1", "Realtek", "oem5.inf")).Decision, Decision.Skip);
            Eq("başka üretici seçilmez", Judge(Wu("u", "MEDIA", "Conexant", Hda, "9.0.8000.1", Mid, Mid), Audio(0, "6.0.9000.1", "Realtek", "oem5.inf")).Decision, Decision.Offer);
            Eq("genel sürücü üreticininkiyle değişir", Judge(Wu("u", "MEDIA", "Realtek", Hda, "6.0.9000.1", Mid, Mid), Audio(0, "10.0.26100.1", "Microsoft", "hdaudio.inf")).Decision, Decision.Install);
            Eq("sürümsüz ve eski tarihli elenir", Judge(Wu("u", "MEDIA", "Realtek", Hda, "", Old, Mid), Audio(0, "6.0.9000.1", "Realtek", "oem5.inf")).Decision, Decision.Skip);
            Eq("sürümsüz ama yeni tarihli kurulur", Judge(Wu("u", "MEDIA", "Realtek", Hda, "", Mid, Mid), Audio(0, "6.0.9000.1", "Realtek", "oem5.inf")).Decision, Decision.Install);
            Eq("taze sürüm bekletilir", Judge(Wu("u", "MEDIA", "Realtek", Hda, "6.0.9600.1", Now.AddDays(-3), Now.AddDays(-3)), Audio(0, "6.0.9000.1", "Realtek", "oem5.inf")).Decision, Decision.Offer);
            Eq("eksik aygıtta bekletilmez", Judge(Wu("u", "MEDIA", "Realtek", Hda, "6.0.9600.1", Now.AddDays(-3), Now.AddDays(-3)), Audio(28, "", "", "")).Decision, Decision.Install);
            Candidate beta = Wu("u", "MEDIA", "Realtek", Hda, "6.0.9600.1", Mid, Mid); beta.Beta = true;
            Eq("beta eksik aygıtta bile elenir", Judge(beta, Audio(28, "", "", "")).Decision, Decision.Skip);
            Eq("firmware kendiliğinden kurulmaz", Judge(Wu("u", "Firmware", "X", Hda, "1.2.3.4", Mid, Mid), Audio(0, "1.0.0.0", "X", "oem1.inf")).Decision, Decision.Offer);
            State st = new State(); st.RolledBack.Add("u");
            Eq("geri alınan seçilmez", Judge(Wu("u", "MEDIA", "Realtek", Hda, "6.0.9600.1", Mid, Mid), Audio(0, "6.0.9000.1", "Realtek", "oem5.inf"), st).Decision, Decision.Offer);
            st = new State(); st.Failures["u"] = 2;
            Eq("iki kez başarısız seçilmez", Judge(Wu("u", "MEDIA", "Realtek", Hda, "6.0.9600.1", Mid, Mid), Audio(28, "", "", ""), st).Decision, Decision.Offer);
            st = new State(); st.Installed.Add("u");
            Eq("kurulmuş olan döngüye girmez", Judge(Wu("u", "Extension", "Intel", "yok", "1.2.3.4", Mid, Mid), Audio(0, "1.0.0.0", "X", "oem1.inf"), st).Decision, Decision.Skip);
            Device disk = FakePlatform.Dev("D1", "NVMe", "SCSIAdapter", 0, "10.0.1.1", "Microsoft", "stornvme.inf", Old, "PCI\\VEN_8086&DEV_1111");
            Eq("çalışan disk denetleyicisi kullanıcıya bırakılır", Judge(Wu("u", "SCSIAdapter", "Intel", "PCI\\VEN_8086&DEV_1111", "19.5.1.1", Mid, Mid), disk).Decision, Decision.Offer);

            List<Candidate> two = new List<Candidate> { Wu("a", "MEDIA", "Realtek", Hda, "6.0.9500.1", Mid, Mid), Wu("b", "MEDIA", "Realtek", Hda, "6.0.9600.1", Mid, Mid), Wu("s", "System", "Intel", "yok", "10.1.2.3", Mid, Mid) };
            Policy.Evaluate(two, Inv(Audio(0, "6.0.9000.1", "Realtek", "oem5.inf")), new State(), new Settings(), Now);
            Eq("tek aygıta tek sürücü", two.Count(x => x.Selected && x.DriverClass == "MEDIA"), 1);
            Eq("en yenisi kalır", two.First(x => x.Selected && x.DriverClass == "MEDIA").Key, "b");
            Eq("yonga seti önce", two[0].Key, "s");

            Candidate ext = Judge(Wu("ek", "Extension", "Intel", Hda, "1.2.3.4", Mid, Mid), Audio(0, "6.0.9000.1", "Realtek", "oem5.inf"));
            Eq("ek paket ana sürücüyle karışmaz", Engine.Name(ext), "ek (ek paket)");
            Eq("sanal bağdaştırıcı gerçek sayılmaz", FakePlatform.Dev("ROOT\\NET\\0000", "Örnek VPN", "Net", 0, "1.0", "X", "oem1.inf", Old, "ornekvpn").IsPhysical, false);

            Device basic = FakePlatform.Dev("G", "Microsoft Basic Display Adapter", "Display", 0, "10.0.1.1", "Microsoft", "basicdisplay.inf", Old, "PCI\\VEN_10DE&DEV_28E0");
            Eq("geçici ekran sürücüsü eksik sayılır", basic.State, DeviceState.Missing);
            Eq("SMBus adı", Categories.DescribeUnknown("SM Bus Controller", new[] { "PCI\\VEN_8086&DEV_1234&CC_0C05" }), "Intel SMBus denetleyicisi (yonga seti)");
            Eq("bilinmeyen kategori", Categories.Of("", new[] { "PCI\\VEN_8086&DEV_1&CC_0280" }), "ag");

            Eq("arama: intel", Text.Fold("Intel(R) Wi-Fi").Contains(Text.Fold("intel")), true); Eq("arama: INTEL", Text.Fold("Intel(R)").Contains(Text.Fold("INTEL")), true);
            Eq("arama: Türkçe harf", Text.Fold("Aygıt İşlemcisi").Contains(Text.Fold("ISLEMCI")), true); Eq("arama: ilgisiz", Text.Fold("Realtek Audio").Contains(Text.Fold("intel")), false);
            Eq("küçük harfli INF", Inf.HardwareIds("%a%=b, pci\\ven_8086&dev_51f0\r\n%c%=d, hdaudio\\func_01&ven_10ec").Count, 2);
            HashSet<string> ids = Inf.HardwareIds("[X]\r\n%a%=b, PCI\\VEN_10EC&DEV_8168&SUBSYS_00011849 ; PCI\\VEN_FFFF&DEV_0000\r\n%c% = d, USB\\VID_0BDA&PID_B00A\r\n");
            Eq("INF kimlik sayısı", ids.Count, 2); Eq("INF yorum satırı atlanır", ids.Contains("PCI\\VEN_FFFF&DEV_0000"), false);
        }

        static void NvidiaRules()
        {
            // Yapısı ve değerleri NVIDIA'nın 23.12.2026 tarihli gerçek yanıtından.
            string prod = "<LookupValueSearch><LookupValues><LookupValue ParentID=\"129\"><Name>GeForce RTX 4060 Laptop GPU</Name><Value>1007</Value></LookupValue><LookupValue ParentID=\"112\"><Name>GeForce GTX 1650</Name><Value>897</Value></LookupValue><LookupValue ParentID=\"115\"><Name>GeForce GTX 1650</Name><Value>898</Value></LookupValue></LookupValues></LookupValueSearch>";
            string ser = "<LookupValueSearch><LookupValues><LookupValue><Name>GeForce 16 Series</Name><Value>112</Value></LookupValue><LookupValue><Name>GeForce GTX 16 Series (Notebooks)</Name><Value>115</Value></LookupValue><LookupValue><Name>GeForce RTX 40 Series (Notebooks)</Name><Value>129</Value></LookupValue></LookupValues></LookupValueSearch>";
            Eq("masaüstü 1650", NvidiaParser.FindProduct(prod, ser, "NVIDIA GeForce GTX 1650", false), "897");
            Eq("dizüstü 1650", NvidiaParser.FindProduct(prod, ser, "NVIDIA GeForce GTX 1650", true), "898");
            Eq("laptop gpu", NvidiaParser.FindProduct(prod, ser, "NVIDIA GeForce RTX 4060 Laptop GPU", true), "1007");
            Eq("olmayan kart", NvidiaParser.FindProduct(prod, ser, "NVIDIA GeForce RTX 9999", false), "");
            Func<string, string, string> rel = (v, d) => "{\"downloadInfo\":{\"Version\":\"" + v + "\",\"IsWHQL\":\"1\",\"IsBeta\":\"0\",\"Name\":\"GeForce%20Game%20Ready%20Driver\",\"ReleaseDateTime\":\"" + Uri.EscapeDataString(d) + "\",\"DownloadURL\":\"https%3A%2F%2Fus.download.nvidia.com%2Fx.exe\",\"DownloadURLFileSize\":\"1.04%20GB\",\"series\":[{\"seriesname\":\"s\",\"products\":[{\"productName\":\"GeForce%20RTX%204060%20Laptop%20GPU\"}]}]}}";
            string json = "{\"Success\":\"3\",\"IDS\":[" + rel("621.47", "Tue Dec 01, 2026") + "," + rel("621.40", "Tue Nov 24, 2026") + "," + rel("621.14", "Wed Nov 04, 2026") + "]}";
            List<NvidiaRelease> l = NvidiaParser.Releases(json);
            Eq("nvidia kayıt sayısı", l.Count, 3); Eq("nvidia tarih", l[0].Released, (DateTime?)new DateTime(2026, 12, 1)); Eq("nvidia adres", l[0].Url, "https://us.download.nvidia.com/x.exe");
            Eq("14 gün: en yeni", Policy.PickNvidia(l, "NVIDIA GeForce RTX 4060 Laptop GPU", 14, Now).Version, "621.47");
            Eq("25 gün: bir önceki", Policy.PickNvidia(l, "NVIDIA GeForce RTX 4060 Laptop GPU", 25, Now).Version, "621.40");
            Eq("listede olmayan karta verilmez", Policy.PickNvidia(l, "NVIDIA GeForce RTX 3060", 14, Now) == null, true);
            Eq("boş yanıt", NvidiaParser.Releases("{\"Success\":\"0\"}").Count, 0);
            Eq("boyut", NvidiaParser.ParseSize("1.04 GB") > 1100000000L, true);
        }

        static FakePlatform Pc(out Store st)
        {
            st = NewStore(); FakePlatform p = new FakePlatform();
            p.Devices.Add(Audio(0, "6.0.9000.1", "Realtek", "oem5.inf"));
            p.Devices.Add(FakePlatform.Dev("N1", "Ağ", "Net", 0, "1.0.0.0", "Intel", "oem6.inf", Old, "PCI\\VEN_8086&DEV_2222"));
            p.Devices.Add(FakePlatform.Dev("X1", "PCI Device", "", 28, "", "", "", null, "PCI\\VEN_8086&DEV_3333", "PCI\\VEN_8086&CC_0C05"));
            p.Updates.Add(Wu("ses", "MEDIA", "Realtek", Hda, "6.0.9600.1", Mid, Mid));
            p.Updates.Add(Wu("ag", "Net", "Intel", "PCI\\VEN_8086&DEV_2222", "2.0.0.0", Mid, Mid));
            p.Updates.Add(Wu("yonga", "System", "Intel", "PCI\\VEN_8086&DEV_3333", "10.1.0.1", Mid, Mid));
            return p;
        }

        static void Flows()
        {
            Store st; FakePlatform p = Pc(out st); Engine e = new Engine(p, st);
            e.ReadHardware(); e.SearchDrivers();
            RunResult r = e.Run(false, null, CancellationToken.None);
            Eq("üç sürücü kurulur", r.Installed.Count, 3); Eq("sorun kalmaz", r.Remaining.Count, 0);
            Eq("önce hepsi iner", string.Join(",", p.Calls.Where(c => c.StartsWith("indir") || c.StartsWith("kur ")).Select(c => c.Split(' ')[0])), "indir,indir,indir,kur,kur,kur");
            Eq("yonga seti ilk kurulur", p.Calls.First(c => c.StartsWith("kur ")), "kur yonga");
            Eq("değişen sürücüler önce saklanır", p.Calls.IndexOf("sakla oem5.inf") < p.Calls.IndexOf("kur ses") && p.Calls.Contains("sakla oem6.inf"), true);
            e.SearchDrivers(); Eq("ikinci taramada iş kalmaz", e.Candidates.Count(c => c.Selected), 0);

            p = Pc(out st); e = new Engine(p, st); e.ReadHardware(); e.SearchDrivers(); p.BreaksDevice.Add("ses");
            p.OnAdd["oem5.inf"] = d => { if (d.InstanceId == "A1") { d.ProblemCode = 0; d.InfName = "oem5.inf"; d.DriverVersion = "6.0.9000.1"; } };
            r = e.Run(false, null, CancellationToken.None);
            Eq("bozan sürücü geri alınır", r.RolledBack.Count, 1); Eq("diğerleri kurulur", r.Installed.Count, 2);
            Eq("yeni paket silinir", p.Calls.Any(c => c.StartsWith("sil oem10")), true); Eq("eskisi geri gelir", p.Devices[0].DriverVersion, "6.0.9000.1"); Eq("ses çalışır", p.Devices[0].ProblemCode, 0);
            e.SearchDrivers(); Eq("bozan bir daha seçilmez", e.Candidates.First(c => c.Key == "ses").Selected, false);

            p = Pc(out st); e = new Engine(p, st); e.ReadHardware(); e.SearchDrivers(); p.FailsInstall.Add("ag");
            r = e.Run(false, null, CancellationToken.None); Eq("biri olmazsa diğerleri sürer", r.Installed.Count + "/" + r.Failed.Count, "2/1");

            p = Pc(out st); e = new Engine(p, st); e.ReadHardware(); e.SearchDrivers();
            r = e.Run(true, null, CancellationToken.None); Eq("yalnız sorunlular", string.Join(",", p.Calls.Where(c => c.StartsWith("kur "))), "kur yonga");

            // Format sonrası: internet yok, ağ sürücüsü yedekten gelir, ardından arama yapılır.
            p = Pc(out st); p.Internet = false; p.Devices[1].ProblemCode = 28; p.Devices[1].InfName = "";
            string fmt = Path.Combine(st.Folder, "format"); Directory.CreateDirectory(Path.Combine(fmt, Engine.BackupNames[0], "suruculer")); st.Settings.BackupFolder = fmt;
            p.BackupMap["C:\\y\\net.inf"] = new HashSet<string> { "PCI\\VEN_8086&DEV_2222" }; p.BackupMap["C:\\y\\baska.inf"] = new HashSet<string> { "PCI\\VEN_9999&DEV_0001" };
            e = new Engine(p, st); e.ReadHardware(); e.SearchDrivers(); Eq("çevrimdışı algılanır", e.Offline, true);
            r = e.Run(false, null, CancellationToken.None);
            Eq("ağ yedekten düzelir", r.Repaired.Count, 1); Eq("uymayan INF kurulmaz", p.Calls.Contains("ekle C:\\y\\baska.inf"), false);
            Eq("internet gelince gerisi iner", r.Installed.Count >= 2 && r.Remaining.Count == 0, true);

            p = Pc(out st); p.Updates.Clear(); p.Devices.RemoveAt(2); p.Devices[0].ProblemCode = 10; p.Devices[1].ProblemCode = 43; p.CuredByRestart.Add("A1"); p.CuredByReinstall.Add("N1");
            e = new Engine(p, st); e.ReadHardware(); e.SearchDrivers(); r = e.Run(false, null, CancellationToken.None);
            Eq("hatalı aygıtlar onarılır", r.Repaired.Count, 2); Eq("yeniden tanıtma son çare", p.Calls.Contains("tanit A1"), false);
            p.Devices.Add(FakePlatform.Dev("K1", "Klavye", "Keyboard", 10, "1.0.0.0", "X", "oem9.inf", Old, "HID\\X")); e.ReadHardware(); e.Run(false, null, CancellationToken.None);
            Eq("klavye asla kaldırılmaz", p.Calls.Contains("tanit K1"), false);

            p.Devices.Add(FakePlatform.Dev("Z1", "NVMe", "SCSIAdapter", 10, "1.0.0.0", "X", "oem9.inf", Old, "PCI\\Z")); e.ReadHardware(); e.Run(false, null, CancellationToken.None);
            Eq("disk denetleyicisi durdurulmaz", p.Calls.Contains("yeniden Z1"), false);

            p = Pc(out st); p.WantsRestart.Add("ses"); e = new Engine(p, st); e.ReadHardware(); e.SearchDrivers(); r = e.Run(false, null, CancellationToken.None);
            Eq("yeniden başlatma istenir", r.NeedsRestart && st.State.Pending.Count == 1, true);
            p.Devices[0].ProblemCode = 43; Engine e2 = new Engine(p, new Store(st.Folder)); e2.ReadHardware();
            Eq("açılışta bozuksa geri alınır", e2.VerifyPending().Count, 1); Eq("bekleyen kalmaz", new Store(st.Folder).State.Pending.Count, 0);

            p = Pc(out st); p.Power = "Pil yüzde 12."; e = new Engine(p, st); e.ReadHardware(); e.SearchDrivers(); bool stopped = false;
            try { e.Run(false, null, CancellationToken.None); } catch (UserError) { stopped = true; } Eq("düşük pilde başlamaz", stopped && !p.Calls.Any(c => c.StartsWith("kur ")), true);

            p = Pc(out st); p.SearchFails = new UserError("kapalı", "wuauserv"); e = new Engine(p, st); e.ReadHardware(); e.SearchDrivers();
            Eq("arama hatası saklanır", e.SearchError.FixAction, "wuauserv"); Eq("hatalı arama başarı sayılmaz", e.SearchDue, true);

            Eq("kişisel PC, sürücüler dışarıda: aranır", Policy.SearchBlock(false, false, true, false), ""); Eq("kişisel PC, internet yasağı sunucusuz etkisiz", Policy.SearchBlock(false, false, false, true), "");
            Eq("kurum, sürücüler dışarıda: durur", Policy.SearchBlock(true, false, true, false), "kurum"); Eq("kurum, internet yasağı: durur", Policy.SearchBlock(true, false, false, true), "kurum");
            Eq("kurum, kısıt yok: aranır", Policy.SearchBlock(true, false, false, false), ""); Eq("kendi sunucusu: durur", Policy.SearchBlock(false, true, false, false), "sunucu");
            p = Pc(out st); p.Excluded = true; e = new Engine(p, st); e.ReadHardware(); e.SearchDrivers(); Eq("ayar açık ama sonuç geldi", e.SearchError == null && !e.ResultsInDoubt && e.Candidates.Count > 0, true);
            p.Hidden = p.Updates; p.Updates = new List<Candidate>(); e.SearchDrivers(); Eq("ayar açık, katalog boş: güncel denmez", e.ResultsInDoubt, true); Eq("ayara kendiliğinden dokunulmaz", p.Calls.Contains("ayar"), false);
            Eq("ayar kalkınca bulunur", p.AllowDrivers(), true); e.SearchDrivers(); Eq("kuşku kalkar", !e.ResultsInDoubt && e.Candidates.Count > 0, true);
            p.Updates = new List<Candidate>(); e.SearchDrivers(); Eq("ayar yok, katalog boş: güncel", e.ResultsInDoubt, false);

            p = Pc(out st); p.RestoreOk = false; e = new Engine(p, st); e.ReadHardware(); e.SearchDrivers(); r = e.Run(false, null, CancellationToken.None); Eq("nokta olmasa da sürer", r.Installed.Count, 3);
            CancellationTokenSource cts = new CancellationTokenSource(); p = Pc(out st); e = new Engine(p, st); e.ReadHardware(); e.SearchDrivers();
            r = e.Run(false, g => { if (g.Step == Step.Install) cts.Cancel(); }, cts.Token); Eq("durdur: eldeki biter, gerisi kurulmaz", r.Installed.Count + "/" + r.Cancelled, "1/True");
            // Elle geri alma
            p = Pc(out st); p.OnAdd["oem5.inf"] = d => { if (d.InstanceId == "A1") { d.ProblemCode = 0; d.InfName = "oem5.inf"; d.DriverVersion = "6.0.9000.1"; } };
            e = new Engine(p, st); e.ReadHardware(); e.SearchDrivers(); e.Run(false, null, CancellationToken.None);
            HistoryItem done = new Store(st.Folder).State.History.First(h => h.Title == "Ses" && h.Kind == "kuruldu"); Eq("geri alma bilgisi diske yazılır", done.CanUndo, true);
            done = st.State.History.First(h => h.Title == "Ses" && h.Kind == "kuruldu");
            Eq("elle geri alma", e.Undo(done), ""); Eq("eski sürüm döner", p.Devices[0].DriverVersion, "6.0.9000.1"); Eq("ikinci kez geri alınamaz", done.CanUndo, false);
            e.SearchDrivers(); Eq("geri alınan yeniden seçilmez", e.Candidates.First(c => c.Key == "ses").Selected, false);
            HistoryItem net = st.State.History.First(h => h.Key == "ag"); p.Devices[1].InfName = "oem999.inf";
            Eq("sonradan değişen sürücüye dokunulmaz", e.Undo(net).Length > 0 && !p.Calls.Contains("sil oem999.inf"), true);
            HistoryItem yonga = st.State.History.First(h => h.Key == "yonga"); Eq("eskisi olmayan da geri alınabilir", yonga.CanUndo, true);

            // Eskisi geri gelmezse başarı denmez
            p = Pc(out st); e = new Engine(p, st); e.ReadHardware(); e.SearchDrivers(); e.Run(false, null, CancellationToken.None);
            HistoryItem lost = st.State.History.First(h => h.Key == "ses");
            Eq("geri gelmeyen sürücü bildirilir", e.Undo(lost).Length > 0 && p.Devices[0].ProblemCode == 28, true); Eq("o sürüm yeniden kurulabilir", e.Candidates.First(c => c.Key == "ses").Selected, true);

            // Gizleme
            p = Pc(out st); e = new Engine(p, st); e.ReadHardware(); e.SearchDrivers(); e.SetIgnored(e.Candidates.First(c => c.Key == "ses"), true);
            Eq("gizlenen kurulmaz", e.Run(false, null, CancellationToken.None).Installed.Count, 2); e.SearchDrivers(); Eq("gizleme kalıcı", e.Candidates.First(c => c.Key == "ses").Decision, Decision.Skip);
            e.SetIgnored(e.Candidates.First(c => c.Key == "ses"), false); Eq("geri getirilen seçilir", e.Candidates.First(c => c.Key == "ses").Selected, true);

            Eq("yedek alınır", new Engine(Pc(out st), st).Backup(Path.Combine(st.Folder, "f")), 1);
            System.Xml.XmlDocument x = new System.Xml.XmlDocument(); x.LoadXml(Setup.TaskXml("C:\\Program Files\\Lehim\\Lehim.exe", "S-1-5-21-1").Substring(40)); Eq("görev xml", x.DocumentElement.Name, "Task");
        }

        static void Privacy()
        {
            Eq("küçük harfli rapor", Report.Clean("intelaudio\\func_01&ven_8086\\4&1f0e&0&0001"), "intelaudio\\func_01&ven_8086\\***");
            Eq("USB seri numarası", Report.Clean("pnputil /restart-device \"USB\\VID_0BDA&PID_B00A\\00E04C000001\" -> 0"), "pnputil /restart-device \"USB\\VID_0BDA&PID_B00A\\***\" -> 0");
            Eq("PCI örneği", Report.Clean("PCI\\VEN_8086&DEV_51F0\\3&11583659&0&A3"), "PCI\\VEN_8086&DEV_51F0\\***");
            Eq("donanım kimliği kalır", Report.Clean("* Install | PCI\\VEN_8086&DEV_51F0 | Net"), "* Install | PCI\\VEN_8086&DEV_51F0 | Net");
            Eq("kullanıcı klasörü", Report.Clean("C:\\Users\\Ayşe\\Downloads\\Lehim.exe"), "C:\\Users\\***\\Downloads\\Lehim.exe");
            Eq("ağ adresi", Report.Clean("00:1A:2B:3C:4D:5E"), "**:**"); Eq("sürüm bozulmaz", Report.Clean("32.0.101.7088 20:14:55"), "32.0.101.7088 20:14:55");
            Eq("güvenlik kimliği", Report.Clean("S-1-5-21-1004336348-1177238915-682003330-1001"), "S-1-5-21-***");
        }

        static void ToolVersion()
        {
            string v, u; Func<string, string, bool, string> j = (tag, page, pre) => "{\"tag_name\":\"" + tag + "\",\"html_url\":\"" + page + "\",\"prerelease\":" + (pre ? "true" : "false") + "}";
            Eq("yeni sürüm", ToolUpdate.Parse(j("v1.2.0", "https://github.com/a/lehim/releases/tag/v1.2.0", false), "1.1.0", "a/lehim", out v, out u) && v == "1.2.0", true);
            Eq("aynı sürüm", ToolUpdate.Parse(j("v1.1.0", "https://github.com/a/lehim/releases/tag/v1.1.0", false), "1.1.0", "a/lehim", out v, out u), false);
            Eq("deneme sürümü", ToolUpdate.Parse(j("v2.0.0", "https://github.com/a/lehim/releases/tag/v2.0.0", true), "1.1.0", "a/lehim", out v, out u), false);
            Eq("yabancı adres", ToolUpdate.Parse(j("v2.0.0", "https://ornek.com/lehim", false), "1.1.0", "a/lehim", out v, out u), false);
        }

        /// <summary>Üretici listesi: adresler resmi ve güvenli mi, marka eşleşmesi doğru mu?</summary>
        static void VendorRules(string root)
        {
            List<VendorApp> all = Vendors.Parse(File.ReadAllText(Path.Combine(root, "assets", "vendors.json")));
            string[] official = { "hp.com", "dell.com", "acer.com", "gigabyte.com", "lg.com", "samsung.com", "asus.com", "aoc.com", "benq.com", "nvidia.com", "amd.com", "intel.com" };
            foreach (VendorApp a in all)
            {
                Eq(a.name + ": tek adres", (a.store.Length > 0) != (a.url.Length > 0), true);
                Eq(a.name + ": alanlar dolu", a.name.Length > 0 && a.text.Length > 0 && a.match.Length > 0 && a.apps.Length > 0 && (a.scope == "pc" || a.scope == "monitor" || a.scope == "gpu"), true);
                if (a.InStore) Eq(a.name + ": Store kimliği", System.Text.RegularExpressions.Regex.IsMatch(a.store, "^[A-Z0-9]{12,14}$"), true);
                else { Uri u = new Uri(a.url); Eq(a.name + ": resmi adres", u.Scheme == "https" && official.Any(o => u.Host == o || u.Host.EndsWith("." + o)), true); }
                if (a.scope == "monitor") foreach (string c in a.match) Eq(a.name + ": kod tanınıyor", new MonitorInfo { Code = c }.Brand.Length > 0, true);
            }
            Func<string, string, string, string> pc = (maker, model, board) => string.Join("+", Vendors.ForPc(all, new Inventory { PcMaker = maker, PcModel = model, Board = board }).Select(a => a.name));
            Eq("Lenovo", pc("LENOVO", "83LK", ""), "Lenovo Vantage");
            Eq("HP iş", pc("HP", "HP EliteBook 840", ""), "HP Support Assistant");
            Eq("HP oyun", pc("HP", "Victus by HP Gaming Laptop 16", ""), "HP Support Assistant+OMEN Gaming Hub");
            Eq("MSI", pc("Micro-Star International Co., Ltd.", "Katana", ""), "MSI Center");
            Eq("Alienware", pc("Alienware", "m16", ""), "Dell SupportAssist");
            Eq("ASUS dizüstü", pc("ASUSTeK COMPUTER INC.", "ASUS TUF Gaming A15", ""), "MyASUS"); Eq("toplama, ASUS anakart", pc("", "", "ASUSTeK COMPUTER INC. PRIME B650"), "MyASUS"); Eq("Dell", pc("Dell Inc.", "XPS 15", ""), "Dell SupportAssist"); Eq("Acer", pc("Acer", "Nitro", ""), "AcerSense");
            Eq("toplama anakart, kısa ad", pc("", "", "Gigabyte Technology Co., Ltd. B550M"), "GIGABYTE Control Center");
            Eq("harf benzerliği yetmez", pc("Chp Systems", "X", ""), "");
            Eq("bilinmeyen", pc("Casper", "Excalibur", ""), "");
            Func<string, bool, string> mon = (code, inside) => string.Join("+", Vendors.ForMonitor(all, new MonitorInfo { Code = code, Internal = inside }).Select(a => a.name));
            Eq("LG kodu", mon("GSM", false), "LG OnScreen Control"); Eq("eski ASUS kodu", mon("ACI", false), "ASUS DisplayWidget Center");
            Eq("dizüstü ekranına program önerilmez", mon("LEN", true), ""); Eq("tanınmayan monitör", mon("XYZ", false), "");
            Inventory v = new Inventory(); v.Devices.Add(FakePlatform.Dev("G", "GeForce", "Display", 0, "1", "NVIDIA", "a.inf", Old, "PCI\\VEN_10DE&DEV_28E0")); v.Devices.Add(FakePlatform.Dev("A", "Ağ", "Net", 0, "1", "Intel", "b.inf", Old, "PCI\\VEN_8086&DEV_1"));
            Eq("yalnızca ekran kartına bakılır", string.Join("+", Vendors.ForGpu(all, v).Select(a => a.name)), "NVIDIA App");

            VendorApp intel = all.First(a => a.name.StartsWith("Intel")), vantage = all.First(a => a.name == "Lenovo Vantage");
            Dictionary<string, string> menu = new Dictionary<string, string> { { "Intel® Driver & Support Assistant", "i!App" }, { "LENOVO VANTAGE", "l!App" } };
            Eq("kurulu, simgeli ad", intel.Installed(menu), "i!App"); Eq("kurulu, büyük harf", vantage.Installed(menu), "l!App"); Eq("kurulu değil", vantage.Installed(new Dictionary<string, string> { { "Not Defteri", "n" } }), "");

            Eq("monitör kimliği iki kaynakta aynı", MonitorInfo.FromPath(@"\\?\DISPLAY#GSM5BBF#5&2c03a83e&0&UID4357#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}"), MonitorInfo.FromWmi(@"DISPLAY\GSM5BBF\5&2c03a83e&0&UID4357_0"));
            Eq("bozuk yol", MonitorInfo.FromPath("") + MonitorInfo.FromPath(null) + MonitorInfo.FromPath("DISPLAY"), "");
            Eq("adı markayı içeriyor", new MonitorInfo { Code = "GSM", Name = "LG ULTRAGEAR" }.Title, "LG ULTRAGEAR"); Eq("marka eklenir", new MonitorInfo { Code = "DEL", Name = "S2721DGF" }.Title, "Dell S2721DGF");
            Eq("adsız", new MonitorInfo { Code = "SAM" }.Title, "Samsung monitör"); Eq("dahili", new MonitorInfo { Code = "BOE", Name = "NE156", Internal = true }.Title, "Dahili ekran");
            Eq("daha hızlı olabilir", new MonitorInfo { Hz = 60, MaxHz = 144 }.CanGoFaster, true); Eq("yuvarlama farkı", new MonitorInfo { Hz = 143, MaxHz = 144 }.CanGoFaster, false); Eq("hız bilinmiyor", new MonitorInfo { Hz = 1, MaxHz = 60 }.CanGoFaster, false);
        }

        /// <summary>Kaynakta geçen her metnin her dil dosyasında karşılığı var mı, yer tutucular aynı mı?</summary>
        static void Translations(string root)
        {
            HashSet<string> keys = new HashSet<string>(); Func<string, string> un = x => System.Text.RegularExpressions.Regex.Unescape(x);
            foreach (string f in Directory.GetFiles(Path.Combine(root, "src"), "*.*", SearchOption.AllDirectories))
            {
                string t = File.ReadAllText(f);
                if (f.EndsWith(".xaml")) foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(t, @"\[\[(.+?)\]\]")) keys.Add(m.Groups[1].Value);
                if (!f.EndsWith(".cs")) continue;
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(t, "L\\.[TF]\\(\"((?:[^\"\\\\]|\\\\.)*)\"")) keys.Add(un(m.Groups[1].Value));
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(t, "(?m)^\\s*\\{\\d+, \"([^\"]+)\"\\}")) keys.Add(m.Groups[1].Value);
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(t, "StepNames = \\{([^}]+)\\}")) foreach (System.Text.RegularExpressions.Match n in System.Text.RegularExpressions.Regex.Matches(m.Groups[1].Value, "\"([^\"]+)\"")) keys.Add(n.Groups[1].Value);
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(t, "line\\(\"([^\"]+)\"")) keys.Add(m.Groups[1].Value);
            }
            foreach (VendorApp a in Vendors.Parse(File.ReadAllText(Path.Combine(root, "assets", "vendors.json")))) keys.Add(a.text);
            Eq("çevrilecek metin bulundu", keys.Count > 200, true);
            Func<string, string> slots = x => string.Join(",", System.Text.RegularExpressions.Regex.Matches(x, @"\{\d\}").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value).Distinct().OrderBy(m => m));
            foreach (string f in Directory.GetFiles(Path.Combine(root, "assets", "lang"), "*.json"))
            {
                string name = Path.GetFileName(f); Dictionary<string, string> map = L.Parse(File.ReadAllText(f));
                foreach (string k in keys) { string v; if (!map.TryGetValue(k, out v)) { _bad++; Console.WriteLine("EKSİK " + name + ": " + k); } else foreach (string part in v.Split('|')) if (slots(part) != slots(k) && !(slots(k) == "{0}" && slots(part) == "")) { _bad++; Console.WriteLine("YER TUTUCU " + name + ": " + k); } else _ok++; }
                foreach (string k in map.Keys) if (!keys.Contains(k)) { _bad++; Console.WriteLine("KULLANILMIYOR " + name + ": " + k); }
                L.UseMap("en", map); Eq("tekil", L.F("{0} güncelleme hazır", 1).Contains("1"), true); if (name == "en.json") { Eq("tekil biçim", L.F("{0} güncelleme hazır", 1), "1 update ready"); Eq("çoğul biçim", L.F("{0} güncelleme hazır", 3), "3 updates ready"); }
                L.UseMap("tr", new Dictionary<string, string>());
            }
        }

        static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            // Harf kuralı en zor dilde sınanır: Türkçede I ile i ayrı harftir.
            Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
            try { Rules(); NvidiaRules(); Flows(); Privacy(); ToolVersion(); if (args.Length > 0) { VendorRules(args[0]); Translations(args[0]); } } catch (Exception x) { _bad++; Console.WriteLine(x); }
            Console.WriteLine(_ok + " geçti, " + _bad + " hata"); return _bad;
        }
    }
}
