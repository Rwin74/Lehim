using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("Lehim")]
[assembly: AssemblyDescription("Driver and hardware care for Windows")]
[assembly: AssemblyProduct("Lehim")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.7.2", FrameworkDisplayName = ".NET Framework 4.7.2")]

namespace Lehim
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0] : "";
            ServicePointManager.SecurityProtocol = SecurityProtocolType.SystemDefault;
            ServicePointManager.DefaultConnectionLimit = 8;
            if (mode == "--sinama") return SelfTest(args.Length > 1 ? args[1] : "sinama.txt");
            Store store = OpenStore();
            L.Use(store.Settings.Language);
            if (WindowsBuild() < 19041)
            {
                MessageBox.Show(L.T("Lehim, Windows 10 sürüm 2004 (derleme 19041) ve sonrasında çalışır."), "Lehim", MessageBoxButton.OK, MessageBoxImage.Information);
                return 1;
            }
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { store.Log("Çöktü: " + e.ExceptionObject); };

            Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += delegate(object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
            {
                store.Log("Arayüz hatası: " + e.Exception);
                MainWindow w = app.MainWindow as MainWindow;
                if (w != null) { e.Handled = true; w.Strip(L.T("Beklenmeyen bir hata oluştu, ayrıntısı günlükte.")); }
            };
            app.Resources.MergedDictionaries.Add((ResourceDictionary)Res.Xaml("Theme.xaml"));

            Engine engine = new Engine(MakePlatform(store), store);
            if (mode == "--kaldir") return Remove(app);
            if (mode == "--acilis") return Startup(app, engine);
            return Interactive(app, engine, mode);
        }

        static int WindowsBuild()
        {
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                int b; return k != null && int.TryParse(Convert.ToString(k.GetValue("CurrentBuild")), out b) ? b : 0;
            }
        }

        /// <summary>
        /// Otomatik derlemenin gerçek Windows'ta yaptığı kısa deneme: arayüz yükleniyor mu, aygıtlar okunuyor mu,
        /// Windows Update arabirimi açılıyor mu. Bilgisayarda hiçbir şeyi değiştirmez.
        /// </summary>
        static int SelfTest(string output)
        {
            List<string> log = new List<string>(); int bad = 0;
            Action<string, Func<string>> step = delegate(string name, Func<string> run)
            {
                try { log.Add("OK   " + name + ": " + run()); } catch (Exception x) { bad++; log.Add("FAIL " + name + ": " + x); }
            };
            string dir = Path.Combine(Path.GetTempPath(), "lehim-sinama-" + Guid.NewGuid().ToString("N"));
            Store st = new Store(dir); WindowsPlatform p = new WindowsPlatform(st);
            step("languages", delegate { foreach (string c in L.Available) L.Use(c); return string.Join(", ", L.Available); });
            step("interface", delegate
            {
                Application app = new Application(); app.Resources.MergedDictionaries.Add((ResourceDictionary)Res.Xaml("Theme.xaml"));
                MainWindow w = new MainWindow(new Engine(p, st), true); w.Measure(new Size(1180, 800));
                int fonts = System.Windows.Media.Fonts.GetFontFamilies(new Uri("pack://application:,,,/"), "./fonts/").Count;
                if (fonts == 0) throw new InvalidOperationException("embedded fonts not found");
                return fonts + " embedded font families";
            });
            step("devices", delegate { Inventory v = p.ReadInventory(true); return v.Devices.Count + " devices, " + v.Os; });
            step("monitors", delegate { return p.ReadMonitors(false).Count + " active"; });
            step("installed apps", delegate { return Vendors.Load().Count + " catalog entries, " + p.ReadStartMenu().Count + " start menu apps"; });
            // Derleme sunucularında Windows Update hizmeti çoğu zaman kapalıdır; sonucu yazılır ama denemeyi düşürmez.
            try { log.Add("OK   windows update: " + p.WindowsUpdateVersion()); } catch (Exception x) { log.Add("INFO windows update: " + x.Message); }
            step("signature check", delegate { if (WindowsPlatform.SignedBy(Setup.ThisExe, "NVIDIA Corporation")) throw new InvalidOperationException("unsigned file accepted"); return "unsigned file rejected"; });
            File.WriteAllLines(output, log);
            try { Directory.Delete(dir, true); } catch (IOException) { }
            return bad;
        }

        static Store OpenStore()
        {
#if DENEME
            return new Store(Path.Combine(Path.GetTempPath(), "lehim-deneme"));
#else
            if (Setup.RunningInstalled) return new Store(Setup.DataDir);
            string here = Path.GetDirectoryName(Setup.ThisExe);
            Store s = new Store(Setup.SecureFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Lehim")));
            if (Engine.HasBackup(here)) s.Settings.BackupFolder = here; // yedeğin yanından açıldı: Windows yeniden kurulmuş
            return s;
#endif
        }

        static IPlatform MakePlatform(Store store)
        {
#if DENEME
            return Demo.Create();
#else
            return new WindowsPlatform(store);
#endif
        }

        static int Interactive(Application app, Engine engine, string mode)
        {
            bool first;
            // Yedeğin yanından ya da indirildiği yerden açılan kopya ile kurulu kopya birbirini engellemez.
            string id = Setup.RunningInstalled ? "Lehim" : "Lehim.Tasinir";
            using (Mutex one = new Mutex(true, "Local\\" + id + ".Pencere", out first))
            using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\" + id + ".Goster"))
            {
                if (!first) { show.Set(); return 0; }
                bool welcome = !Setup.RunningInstalled;
#if DENEME
                welcome = mode == "--karsilama";
#endif
                MainWindow w = new MainWindow(engine, welcome);
                app.MainWindow = w; app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                RegisteredWaitHandle r = ThreadPool.RegisterWaitForSingleObject(show, delegate
                {
                    w.Dispatcher.BeginInvoke(new Action(delegate { if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal; w.Activate(); }));
                }, null, -1, false);
                app.Run(w);
                r.Unregister(null);
            }
            return 0;
        }

        /// <summary>Oturum açılışındaki denetim: penceresiz çalışır, söyleyecek sözü varsa bildirim gösterir, sonra kapanır.</summary>
        static int Startup(Application app, Engine e)
        {
            Store st = e.Store;
            if (!st.Settings.CheckAtStartup) return 0;
            string title = "", text = "";
            using (Mutex gate = new Mutex(false, "Global\\Lehim.Islem"))
            {
                bool mine; try { mine = gate.WaitOne(0); } catch (AbandonedMutexException) { mine = true; }
                if (!mine) return 0;
                try { Check(e, out title, out text); }
                catch (Exception x) { st.Log("Açılış denetimi: " + x); }
                finally { gate.ReleaseMutex(); }
            }
            if (title.Length == 0) return 0;
            Toast t = new Toast(title, text, delegate { Process.Start(Setup.ThisExe); });
            app.ShutdownMode = ShutdownMode.OnLastWindowClose;
            app.Run(t);
            return 0;
        }

        static void Check(Engine e, out string title, out string text)
        {
            title = text = "";
            Store st = e.Store;
            e.ReadHardware();
            List<string> undone = e.VerifyPending();
            // Üç açılışta düzelmeyen aygıt için her seferinde yeniden uğraşılmaz.
            Func<Device, string> key = d => "aygit:" + d.InstanceId;
            Func<Device, int> tries = d => { int n; return st.State.Failures.TryGetValue(key(d), out n) ? n : 0; };
            List<Device> bad = e.Inventory.Problems.Where(d => tries(d) < 3).ToList();
            if (e.SearchDue || bad.Count > 0) e.SearchDrivers();

            RunResult r = null;
            if (st.Settings.AutoUpdate && (bad.Count > 0 || e.Candidates.Any(c => c.Selected))) r = Try(e, false);
            else if (st.Settings.AutoRepair && bad.Count > 0) r = Try(e, true);
            if (r != null) foreach (Device d in r.Remaining) st.State.Failures[key(d)] = tries(d) + 1;

            int ready = e.Candidates.Count(c => c.Selected);
            List<string> news = new List<string>();
            if (undone.Count > 0) news.Add(L.F("{0} sorun çıkardığı için geri alındı.", string.Join(", ", undone)));
            if (r != null && r.RolledBack.Count > 0) news.Add(L.F("{0} sorun çıkardığı için geri alındı.", string.Join(", ", r.RolledBack)));
            if (r != null && r.NeedsRestart) news.Add(L.T("Tamamlanması için bilgisayarı yeniden başlatın."));
            if (r != null && r.Remaining.Count > 0) news.Add(L.F("{0} aygıt için sürücü bulunamadı.", r.Remaining.Count));
            if (r == null && bad.Count > 0) news.Add(L.F("{0} aygıtın sürücüsü eksik ya da hatalı.", bad.Count));

            string sign = string.Join("|", e.Candidates.Where(c => c.Selected).Select(c => c.Key).OrderBy(x => x));
            bool fresh = ready > 0 && st.State.LastNotice != sign; // aynı güncellemeyi her açılışta söyleme
            if (fresh) news.Add(L.F("{0} güncelleme hazır", ready) + ".");
            st.State.LastNotice = sign;
            st.Save();

            int done = r == null ? 0 : r.Installed.Count + r.Repaired.Count;
            if (done > 0) title = r.Installed.Count > 0 && r.Repaired.Count > 0 ? L.F("{0} sürücü kuruldu", r.Installed.Count) + ", " + L.F("{0} aygıt düzeldi", r.Repaired.Count) : r.Installed.Count > 0 ? L.F("{0} sürücü kuruldu", r.Installed.Count) : L.F("{0} aygıt düzeldi", r.Repaired.Count);
            else if (undone.Count > 0 || (r != null && r.RolledBack.Count > 0)) title = L.T("Sürücü geri alındı");
            else if (bad.Count > 0) title = L.T("İlgi isteyen aygıt var");
            else if (fresh) title = L.T("Sürücü güncellemesi var");
            text = news.Count > 0 ? string.Join(" ", news) : L.T("Bütün aygıtlar çalışıyor.");
        }
        static RunResult Try(Engine e, bool onlyProblems)
        {
            try { return e.Run(onlyProblems, null, CancellationToken.None); }
            catch (UserError x) { e.Store.Log("Açılışta kurulum ertelendi: " + x.Message); return null; }
        }

        static int Remove(Application app)
        {
            MessageBoxResult r = MessageBox.Show(L.T("Lehim bu bilgisayardan kaldırılsın mı?") + "\n\n" + L.T("Kurulan sürücüler ve aldığınız yedekler yerinde kalır."), "Lehim", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (r == MessageBoxResult.Yes) Setup.Uninstall();
            return 0;
        }
    }
}
