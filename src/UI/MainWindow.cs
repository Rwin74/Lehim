using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace Lehim
{
    sealed class MainWindow : Window
    {
        enum Mode { Idle, Scanning, Searching, Running, Backup }

        readonly Engine _e;
        readonly Grid _root;
        readonly BoardView _board = new BoardView();
        readonly DispatcherTimer _stripTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        Mode _mode = Mode.Idle;
        string _page = "sGenel", _filter = "hepsi";
        RunResult _last;
        CancellationTokenSource _cancel;
        Action _main = delegate { }, _second = delegate { };
        bool _scanned;

        T F<T>(string name) where T : class
        {
            T v = _root.FindName(name) as T;
            if (v == null) throw new InvalidOperationException("Arayüz öğesi yok: " + name);
            return v;
        }
        static TextBlock Txt(string s, string style = "Metin") { return new TextBlock { Text = s, Style = Res.Get<Style>(style) }; }
        static Button Btn(string s, string style, Action a) { Button b = new Button { Content = s, Style = Res.Get<Style>(style) }; b.Click += delegate { a(); }; return b; }

        public MainWindow(Engine e, bool welcome, string openPage = "")
        {
            _e = e;
            Title = "Lehim"; Width = 1180; Height = 800; MinWidth = 1000; MinHeight = 600;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = Res.Font; UseLayoutRounding = true; Background = Res.Brush("Zemin");
            Rect area = SystemParameters.WorkArea;
            if (area.Height < 820) Height = Math.Max(MinHeight, area.Height - 20);
            if (area.Width < 1200) Width = Math.Max(MinWidth, area.Width - 20);
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 34, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });

            _root = (Grid)Res.Xaml("MainWindow.xaml");
            Content = _root;
            F<Viewbox>("KartYeri").Child = _board;

            foreach (string n in new[] { "bKucult", "bBuyut", "bKapat" }) WindowChrome.SetIsHitTestVisibleInChrome(F<Button>(n), true);
            F<Button>("bKucult").Click += delegate { WindowState = WindowState.Minimized; };
            foreach (string n in new[] { "bKucult", "bBuyut", "bKapat" }) AutomationProperties.SetName(F<Button>(n), (string)F<Button>(n).ToolTip);
            F<Button>("bBuyut").Click += delegate { WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; };
            F<Button>("bKapat").Click += delegate { Close(); };
            SizeChanged += delegate { F<Viewbox>("KartYeri").MaxHeight = ActualHeight < 700 ? ActualHeight * 0.4 : 440; };
            StateChanged += delegate { _root.Margin = new Thickness(WindowState == WindowState.Maximized ? 7 : 0); };

            Menu("mGenel", "sGenel", 0); Menu("mDonanim", "sDonanim", 1); Menu("mGuncel", "sGuncel", 2);
            Menu("mYazilim", "sYazilim", 3); Menu("mYedek", "sYedek", 4); Menu("mGecmis", "sGecmis", 5); Menu("mAyar", "sAyar", 6);
            _board.Chosen += delegate(string key) { _filter = key; F<RadioButton>("mDonanim").IsChecked = true; };
            F<Button>("bAna").Click += delegate { _main(); };
            F<Button>("bIkinci").Click += delegate { _second(); };
            F<Button>("bKur").Click += delegate { F<RadioButton>("mGenel").IsChecked = true; Run(false); };
            F<Button>("bRapor").Click += delegate { SaveReport(); };
            F<Button>("bGunluk").Click += delegate { if (File.Exists(_e.Store.LogPath)) Setup.Open(_e.Store.LogPath); else Strip(L.T("Günlük henüz boş.")); };
            TextBox search = F<TextBox>("Ara"); Button clear = F<Button>("bTemizle"); AutomationProperties.SetName(clear, (string)clear.ToolTip);
            search.TextChanged += delegate { clear.Visibility = search.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; if (_page == "sDonanim") ShowDevices(false); };
            search.PreviewKeyDown += delegate(object s, KeyEventArgs k) { if (k.Key == Key.Escape && search.Text.Length > 0) { search.Clear(); k.Handled = true; } };
            clear.Click += delegate { search.Clear(); search.Focus(); };
            _stripTimer.Tick += delegate { _stripTimer.Stop(); Anim.FadeOut(F<Border>("Serit"), 200, null); };
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs a)
            {
                if (_mode == Mode.Running || _mode == Mode.Backup) { a.Cancel = true; Strip(L.T("İşlem sürerken pencere kapanmaz. Bitince kapatabilirsiniz.")); }
            };
            PreviewKeyDown += delegate(object s, KeyEventArgs k) { if (k.Key == Key.F5 && _mode == Mode.Idle && F<Grid>("Karsilama").Visibility != Visibility.Visible) Scan(); };

            Head(L.T("Donanım taranacak"), "");
            Loaded += delegate
            {
                Anim.FadeIn(_root, 320, 0, 0);
                if (welcome) ShowWelcome();
                else if (openPage.Length > 0 && _e.Inventory != null) Resume(openPage);
                else Scan();
            };
        }

        /// <summary>Dil değişince pencere yeniden kurulur; tarama sonucu elde olduğu için yeniden taranmaz.</summary>
        void Resume(string page)
        {
            _scanned = true;
            F<TextBlock>("PcAdi").Text = _e.Inventory.Title; F<TextBlock>("PcOs").Text = _e.Inventory.Os;
            _board.SetModules(_e.Inventory.MemoryModules); LightBoard(0); ShowOverview();
            F<RadioButton>(page).IsChecked = true;
        }

        // ------------------------------------------------------------ ortak

        void Menu(string button, string page, int index)
        {
            RadioButton b = F<RadioButton>(button);
            b.Checked += delegate { Anim.To(Anim.Shift(F<Rectangle>("Isaret")), TranslateTransform.YProperty, index * 42, 240); Go(page); };
        }
        void Go(string page)
        {
            if (page == _page) { if (page == "sDonanim") ShowDevices(true); return; }
            FrameworkElement from = F<FrameworkElement>(_page), to = F<FrameworkElement>(page);
            _page = page;
            F<TextBox>("Ara").Clear(); // arama yalnızca o ziyaret için geçerlidir
            if (page == "sDonanim") ShowDevices(true);
            else if (page == "sGuncel") ShowCandidates();
            else if (page == "sYazilim") ShowSoftware();
            else if (page == "sYedek") ShowBackup();
            else if (page == "sGecmis") ShowHistory();
            else if (page == "sAyar") ShowSettings();
            foreach (FrameworkElement other in F<Grid>("Sayfalar").Children) if (other != from) other.Visibility = Visibility.Collapsed;
            Anim.FadeOut(from, 90, delegate { if (_page == page) Anim.FadeIn(to, 260, 0, 10); });
        }
        void Head(string title, string sub) { Anim.Swap(F<TextBlock>("Durum"), title); Anim.Swap(F<TextBlock>("DurumAlt"), sub); }
        void Actions(string main, Action a, string second = null, Action b = null)
        {
            Button m = F<Button>("bAna"), s = F<Button>("bIkinci");
            m.Visibility = main == null ? Visibility.Collapsed : Visibility.Visible; m.Content = main; _main = a ?? delegate { };
            s.Visibility = second == null ? Visibility.Collapsed : Visibility.Visible; s.Content = second; _second = b ?? delegate { };
        }
        public void Strip(string text)
        {
            F<TextBlock>("SeritMetin").Text = text;
            Anim.FadeIn(F<Border>("Serit"), 240, 0, 16);
            _stripTimer.Stop(); _stripTimer.Start();
        }
        
        // ------------------------------------------------------------ tarama

        async void Scan()
        {
            if (_mode != Mode.Idle) return;
            _mode = Mode.Scanning; _last = null;
            Swap(true); F<StackPanel>("Liste").Children.Clear();
            Actions(null, null);
            _board.Reset(); _board.SetBusy(true, true);
            Head(L.T("Donanım taranıyor"), L.T("Takılı bütün aygıtlar Windows'tan okunuyor."));
            try
            {
                await Task.Run(() => { _e.ReadHardware(); _e.VerifyPending(); });
                F<TextBlock>("PcAdi").Text = _e.Inventory.Title; F<TextBlock>("PcOs").Text = _e.Inventory.Os;
                Anim.FadeIn(F<TextBlock>("PcAdi"), 300, 0, 0); Anim.FadeIn(F<TextBlock>("PcOs"), 300, 80, 0);
                _board.SetModules(_e.Inventory.MemoryModules);
                LightBoard(150);
                if (_page == "sYazilim") ShowSoftware(); else if (_page == "sDonanim") ShowDevices(true);
                _mode = Mode.Searching;
                Head(L.F("{0} aygıt okundu, sürücüler aranıyor", _e.Inventory.Devices.Count), L.T("Microsoft ve NVIDIA'nın resmi kataloglarına soruluyor. İlk arama birkaç dakika sürebilir."));
                await Task.Run(() => { _e.SearchDrivers(); ToolUpdate.Check(_e.Store); });
                _scanned = true; _mode = Mode.Idle;
                _board.SetBusy(false, false);
                LightBoard(40);
                ShowOverview();
                if (_page == "sGuncel") ShowCandidates();
            }
            catch (Exception x)
            {
                _mode = Mode.Idle; _board.SetBusy(false, false);
                _e.Store.Log("Tarama hatası: " + x);
                Head(L.T("Tarama tamamlanamadı"), x is UserError ? x.Message : L.F("Beklenmeyen bir hata oluştu: {0}", x.Message));
                Actions(L.T("Yeniden tara"), Scan);
            }
        }

        void LightBoard(int stagger)
        {
            Inventory v = _e.Inventory; int i = 0;
            foreach (string key in new[] { "ses", "islemci", "ekran", "bellek", "depolama", "ag", "anakart", "usb", "diger" })
            {
                List<Device> all = v.Devices.Where(d => d.Category == key).ToList();
                int missing = all.Count(d => d.State == DeviceState.Missing), faulty = all.Count(d => d.State == DeviceState.Faulty);
                int updates = _e.Candidates.Count(c => c.Selected && Of(c) == key && !(c.Target != null && c.Target.NeedsDriver));
                Lamp lamp = missing + faulty > 0 ? Lamp.Fault : updates > 0 ? Lamp.Update : Lamp.Ok;
                if (key == "depolama" && v.Disks.Any(d => d.Health > 0)) lamp = Lamp.Fault;
                string line = missing > 0 ? L.F("{0} aygıtın sürücüsü yok", missing) : faulty > 0 ? L.F("{0} aygıt hata veriyor", faulty)
                    : lamp == Lamp.Fault ? L.T("Disk sağlık uyarısı") : updates > 0 ? L.F("{0} güncelleme hazır", updates) : About(key, v, all);
                _board.Light(key, lamp, line, stagger * i++);
            }
        }
        static string Of(Candidate c) { return c.Target != null ? c.Target.Category : Categories.Of(c.DriverClass, new string[0]); }
        static string Short(string s)
        {
            foreach (string junk in new[] { "(R)", "(TM)", "(tm)", "®", "™", " CPU", "NVIDIA ", " Processor" }) s = s.Replace(junk, "");
            int at = s.IndexOf(" @"); if (at > 0) s = s.Substring(0, at);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"^\d+(st|nd|rd|th) Gen ", ""); // model numarası kesilmesin
            return System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();
        }
        static string About(string key, Inventory v, List<Device> all)
        {
            Func<string, string> first = cls => Short(all.Where(d => d.ClassName.Equals(cls, StringComparison.OrdinalIgnoreCase)).OrderByDescending(d => d.IsPhysical).ThenByDescending(d => d.IsVendorDriver).Select(d => d.Name).FirstOrDefault() ?? "");
            string s = "";
            switch (key)
            {
                case "islemci": s = Short(v.Cpu); break;
                case "bellek": s = v.MemoryBytes > 0 ? L.F("{1}, {0} modül", v.MemoryModules, Text.Size(v.MemoryBytes)) : ""; break;
                case "ekran": s = Short(string.Join(", ", all.Where(d => d.ClassName.Equals("Display", StringComparison.OrdinalIgnoreCase)).Select(d => Short(d.Name)))); break;
                case "ag": s = first("Net"); break;
                case "ses": s = first("MEDIA"); break;
                case "depolama": s = v.Disks.Count > 0 ? v.Disks[0].Name + (v.Disks.Count > 1 ? " +" + (v.Disks.Count - 1) : "") : ""; break;
                case "anakart": s = v.Board; break;
            }
            return s.Length > 0 ? s : L.F("{0} aygıt çalışıyor", all.Count);
        }

        // ------------------------------------------------------------ genel bakış

        void Swap(bool list)
        {
            FrameworkElement a = F<ScrollViewer>("gListe"), b = F<ScrollViewer>("gAdim");
            FrameworkElement show = list ? a : b, hide = list ? b : a;
            if (show.Visibility == Visibility.Visible) return;
            Anim.FadeOut(hide, 140, delegate { Anim.FadeIn(show, 260); });
        }

        void ShowOverview()
        {
            Inventory v = _e.Inventory;
            List<Device> bad = v.Problems.ToList();
            List<Candidate> ups = _e.Candidates.Where(c => c.Selected && !(c.Target != null && c.Target.NeedsDriver)).ToList();
            bool restart = (_last != null && _last.NeedsRestart) || v.Devices.Any(d => d.State == DeviceState.Restart);
            int missing = bad.Count(d => d.State == DeviceState.Missing), faulty = bad.Count - missing;

            List<string> parts = new List<string>();
            if (missing > 0 && faulty > 0) parts.Add(L.F("{0} aygıt sorunlu", bad.Count));
            else if (missing > 0) parts.Add(L.F("{0} aygıtın sürücüsü eksik", missing));
            else if (faulty > 0) parts.Add(L.F("{0} aygıt hata veriyor", faulty));
            if (ups.Count > 0) parts.Add(L.F("{0} güncelleme hazır", ups.Count));
            string sub = L.F("{0} aygıt denetlendi, {1}.", v.Devices.Count, Text.When(_e.LastScan ?? DateTime.Now));

            if (_last != null && _last.Any)
            {
                List<string> did = new List<string>();
                if (_last.Installed.Count > 0) did.Add(L.F("{0} sürücü kuruldu", _last.Installed.Count));
                if (_last.Repaired.Count > 0) did.Add(L.F("{0} aygıt düzeldi", _last.Repaired.Count));
                if (_last.RolledBack.Count > 0) did.Add(L.F("{0} sürücü geri alındı", _last.RolledBack.Count));
                if (did.Count == 0) did.Add(L.T("Değişiklik yapılamadı"));
                Head(string.Join(", ", did), (restart ? L.T("Değişikliklerin tamamlanması için bilgisayarı yeniden başlatın.") + " " : "") + sub);
            }
            else if (parts.Count > 0) Head(string.Join(", ", parts), sub);
            else if (_e.Offline) Head(L.T("Aygıtlar çalışıyor, internet yok"), sub + " " + L.T("Güncelleme aramak için bağlanın."));
            else if (_e.SearchError != null) Head(L.T("Aygıtlar çalışıyor, güncelleme aranamadı"), sub);
            else if (_e.ResultsInDoubt) Head(L.T("Aygıtlar çalışıyor, sonuç eksik olabilir"), sub);
            else Head(L.T("Bütün aygıtlar çalışıyor, sürücüler güncel"), sub);

            if (restart) Actions(L.T("Yeniden başlat"), Restart, L.T("Yeniden tara"), Scan);
            else if (bad.Count > 0 && ups.Count > 0) Actions(L.T("Düzelt ve güncelle"), () => Run(false), L.T("Yeniden tara"), Scan);
            else if (bad.Count > 0) Actions(L.T("Sorunları düzelt"), () => Run(true), L.T("Yeniden tara"), Scan);
            else if (ups.Count > 0) Actions(L.T("Güncellemeleri kur"), () => Run(false), L.T("Yeniden tara"), Scan);
            else Actions(L.T("Yeniden tara"), Scan);

            StackPanel l = F<StackPanel>("Liste"); l.Children.Clear();
            // Hâlâ sorunlu aygıtın sonucu aşağıdaki kendi satırında yazar, iki kez gösterilmez.
            Func<string, HistoryItem> failed = name => _last == null ? null : _last.Log.LastOrDefault(h => h.Kind == "basarisiz" && h.Title == name);
            if (_last != null) foreach (HistoryItem h in _last.Log) if (h.Kind != "basarisiz" || !bad.Any(d => d.Name == h.Title)) HistoryRow(l, h, false);
            if (_e.Store.State.NewVersion.Length > 0)
            {
                string page = _e.Store.State.NewVersionUrl;
                Row(l, "Altin", L.F("Lehim {0} çıktı", _e.Store.State.NewVersion), L.F("Sizdeki sürüm {0}. Lehim kendini değiştirmez, isterseniz sayfasından indirin.", Setup.Version), null, Btn(L.T("Sayfayı aç"), "Ikinci", () => Setup.Open(page)));
            }
            if (_e.Offline)
                Row(l, "Altin", L.T("İnternet bağlantısı yok"), _e.FindBackup().Length > 0
                    ? L.T("Sürücü yedeğiniz var. Eksik sürücüler internetsiz kurulacak, bağlantı gelince arama sürecek.")
                    : L.T("Android telefonu USB ile bağlayıp \"USB ile internet paylaşımı\" açabilirsiniz. Bunun için sürücü gerekmez."), null, null);
            if (_e.SearchError != null)
            {
                bool wu = _e.SearchError.FixAction == "wuauserv";
                Row(l, "Hata", L.T("Sürücü kataloğuna ulaşılamadı"), _e.SearchError.Message, null, wu ? Btn(L.T("Hizmeti aç"), "Ikinci", FixWindowsUpdate) : null);
            }
            if (_e.ResultsInDoubt)
                Row(l, "Altin", L.T("Windows'ta sürücü güncellemesi kapatılmış"), L.T("Microsoft'un kataloğu boş döndü, nedeni bu ayar olabilir. Kaldırırsanız Windows da sürücüleri kendiliğinden güncellemeye başlar."), null, Btn(L.T("Ayarı kaldır ve tara"), "Ikinci", AllowDrivers));
            foreach (DiskInfo d in v.Disks.Where(x => x.Health > 0))
                Row(l, "Hata", L.F(d.Health == 2 ? L.T("{0} arızalı görünüyor") : L.T("{0} sağlık uyarısı veriyor"), d.Name), L.T("Bu sürücüyle çözülmez. Önemli dosyalarınızı hemen yedekleyin."), null, null);
            foreach (Device d in bad)
            {
                Candidate c = _e.Candidates.FirstOrDefault(x => x.Selected && x.Target != null && x.Target.InstanceId == d.InstanceId);
                HistoryItem f = failed(d.Name);
                string right = c != null && f == null ? L.F("{0} kurulacak", c.ShownVersion) : _last != null ? (d.State == DeviceState.Missing ? L.T("Sürücü bulunamadı") : L.T("Onarılamadı")) : d.State == DeviceState.Missing ? L.T("Sürücüsü yok") : L.T("Onarım denenecek");
                string text = d.IsBasicDisplay ? L.T("Windows'un geçici ekran sürücüsü çalışıyor. Asıl sürücü eksik.") : Text.Problem(d.ProblemCode);
                if (f != null) text = f.Detail;
                Row(l, "Hata", d.Name, text, right, _last != null && c == null ? Btn(L.T("Üreticinin sayfası"), "Ikinci", () => Setup.Open(Setup.SupportUrl(_e.Inventory))) : null);
            }
            foreach (Candidate c in ups.Where(x => failed(Engine.Name(x)) == null))
                Row(l, "Altin", Engine.Name(c), c.Reason, Versions(c), null);
            if (l.Children.Count == 0)
            {
                int offers = _e.Candidates.Count(c => c.Decision == Decision.Offer);
                TextBlock t = Txt(offers > 0 ? L.F("{0} sürücü kararınızı bekliyor. Aceleye gerek yok, Sürücüler sayfasında nedenleriyle yazıyor.", offers) : L.T("Yapılacak bir şey yok."), "Soluk");
                t.FontSize = 14.5; l.Children.Add(t);
            }
            for (int i = 0; i < l.Children.Count; i++) Anim.FadeIn(l.Children[i], 260, Math.Min(i, 10) * 45, 6);
        }

        void Row(Panel into, string lamp, string title, string sub, string right, UIElement action)
        {
            Grid g = new Grid { Margin = new Thickness(0, 0, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Rectangle led = Led(lamp); g.Children.Add(led);
            StackPanel s = new StackPanel { Margin = new Thickness(0, 10, 20, 11) };
            TextBlock t = Txt(title); t.FontWeight = FontWeights.Medium; s.Children.Add(t);
            if (!string.IsNullOrEmpty(sub)) s.Children.Add(Txt(sub, "Soluk"));
            Grid.SetColumn(s, 1); g.Children.Add(s);
            if (right != null) { TextBlock r = Txt(right, "Soluk"); r.VerticalAlignment = VerticalAlignment.Top; r.Margin = new Thickness(0, 11, 0, 0); r.MaxWidth = 330; Grid.SetColumn(r, 2); g.Children.Add(r); }
            if (action != null) { ((FrameworkElement)action).Margin = new Thickness(16, 8, 0, 8); ((FrameworkElement)action).VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(action, 3); g.Children.Add(action); }
            into.Children.Add(Lined(g));
        }
        static Rectangle Led(string brush) { return new Rectangle { Width = 11, Height = 6, RadiusX = 1.5, RadiusY = 1.5, Fill = Res.Brush(brush), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 18, 0, 0) }; }
        static Border Lined(UIElement e) { return new Border { BorderBrush = Res.Brush("Cizgi"), BorderThickness = new Thickness(0, 0, 0, 1), Child = e }; }

        async void FixWindowsUpdate()
        {
            Strip(L.T("Windows Update hizmeti açılıyor."));
            bool ok = await Task.Run(() => Setup.EnableWindowsUpdate());
            if (ok) Scan(); else Strip(L.T("Hizmet açılamadı. Bir ilke ya da başka bir program kapatmış olabilir."));
        }
        async void AllowDrivers()
        {
            if (_mode != Mode.Idle) return;
            bool ok = await Task.Run(() => _e.Platform.AllowDrivers());
            if (ok) Scan(); else Strip(L.T("Ayar kaldırılamadı. Başka bir program ya da grup ilkesi koruyor olabilir."));
        }
        void Restart() { Proc.Run(Proc.System32("shutdown.exe"), "/r /t 3", 10000); Close(); }

        // ------------------------------------------------------------ kurulum

        sealed class StepRow { public Grid Root; public Path_ Icon; public TextBlock Title, Detail; public StepState State = StepState.Waiting; }
        sealed class Path_ { public Ellipse Ring; public System.Windows.Shapes.Path Mark; public System.Windows.Shapes.Path Arc; }
        readonly Dictionary<Step, StepRow> _steps = new Dictionary<Step, StepRow>();
        ScaleTransform _bar;

        static readonly string[] StepNames = { "Geri yükleme noktası", "Şu anki sürücüleri sakla", "Eksikleri yedekten tamamla", "Sürücüleri indir", "Kur ve her birinden sonra denetle", "Hatalı aygıtları onar", "Son denetim" };

        void BuildSteps()
        {
            StackPanel p = F<StackPanel>("Adimlar"); p.Children.Clear(); _steps.Clear();
            Grid bar = new Grid { Height = 4, Margin = new Thickness(0, 0, 0, 12) };
            bar.Children.Add(new Rectangle { Fill = Res.Brush("Cizgi"), RadiusX = 2, RadiusY = 2 });
            _bar = new ScaleTransform(0, 1);
            bar.Children.Add(new Rectangle { Fill = Res.Brush("Maske"), RadiusX = 2, RadiusY = 2, RenderTransform = _bar });
            p.Children.Add(bar);
            for (int i = 0; i < StepNames.Length; i++)
            {
                StepRow r = new StepRow { Root = new Grid { Height = 36, Opacity = 0.55 }, Icon = new Path_() };
                r.Root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) }); r.Root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(285) }); r.Root.ColumnDefinitions.Add(new ColumnDefinition());
                Grid ic = new Grid { Width = 18, Height = 18, HorizontalAlignment = HorizontalAlignment.Left };
                r.Icon.Ring = new Ellipse { Stroke = Res.Brush("CizgiKoyu"), StrokeThickness = 1.6 };
                r.Icon.Arc = new System.Windows.Shapes.Path { Data = Geometry.Parse("M9,1 A8,8 0 0 1 17,9"), Stroke = Res.Brush("Maske"), StrokeThickness = 2.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransformOrigin = new Point(0, 0), Opacity = 0, RenderTransform = new RotateTransform(0, 9, 9) };
                r.Icon.Mark = new System.Windows.Shapes.Path { Stroke = Brushes.White, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Opacity = 0 };
                ic.Children.Add(r.Icon.Ring); ic.Children.Add(r.Icon.Arc); ic.Children.Add(r.Icon.Mark); r.Root.Children.Add(ic);
                r.Title = Txt(L.T(StepNames[i])); r.Title.FontWeight = FontWeights.Medium; r.Title.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(r.Title, 1); r.Root.Children.Add(r.Title);
                r.Detail = Txt("", "Soluk"); r.Detail.TextWrapping = TextWrapping.NoWrap; r.Detail.TextTrimming = TextTrimming.CharacterEllipsis; r.Detail.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(r.Detail, 2); r.Root.Children.Add(r.Detail);
                p.Children.Add(r.Root); _steps[(Step)i] = r;
            }
        }

        void OnProgress(Progress g)
        {
            StepRow r; if (!_steps.TryGetValue(g.Step, out r)) return;
            if (g.State == StepState.Running) r.Detail.Text = g.Detail; else Anim.Swap(r.Detail, g.Detail);
            double total = ((int)g.Step + (g.State == StepState.Running ? Math.Max(0, g.Fraction) : 1)) / StepNames.Length;
            if (total > _bar.ScaleX) Anim.To(_bar, ScaleTransform.ScaleXProperty, total, 320);
            _board.SetActive(g.State == StepState.Running ? g.Category : "");
            if (r.State == g.State) return;
            r.State = g.State;
            Anim.To(r.Root, OpacityProperty, g.State == StepState.Skipped ? 0.55 : 1, 220);
            RotateTransform rot = (RotateTransform)r.Icon.Arc.RenderTransform;
            if (g.State == StepState.Running)
            {
                Anim.To(r.Icon.Arc, OpacityProperty, 1, 160);
                if (Anim.On) rot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(950)) { RepeatBehavior = RepeatBehavior.Forever });
                return;
            }
            Anim.To(r.Icon.Arc, OpacityProperty, 0, 160, 0, delegate { rot.BeginAnimation(RotateTransform.AngleProperty, null); });
            if (g.State == StepState.Skipped) { r.Icon.Mark.Data = Geometry.Parse("M5.5,9 H12.5"); r.Icon.Mark.Stroke = Res.Brush("Ikincil"); }
            else
            {
                bool ok = g.State == StepState.Done;
                r.Icon.Ring.Fill = Res.Brush(ok ? "Tamam" : "AltinKoyu"); r.Icon.Ring.Stroke = r.Icon.Ring.Fill;
                r.Icon.Mark.Data = Geometry.Parse(ok ? "M5,9.4 L8,12.2 L13,6.4" : "M9,4.8 V9.8 M9,12.9 V13");
            }
            Anim.To(r.Icon.Mark, OpacityProperty, 1, 220);
        }

        async void Run(bool onlyProblems)
        {
            if (_mode != Mode.Idle || !_scanned) return;
            Mutex gate = new Mutex(false, "Global\\Lehim.Islem");
            bool mine; try { mine = gate.WaitOne(0); } catch (AbandonedMutexException) { mine = true; }
            if (!mine) { Strip(L.T("Lehim arka planda zaten çalışıyor. Bitince yeniden deneyin.")); gate.Dispose(); return; }
            try
            {
                _mode = Mode.Running; _cancel = new CancellationTokenSource();
                BuildSteps(); Swap(false); _board.SetBusy(true, false);
                Head(L.T("Sürücüler kuruluyor"), L.T("Ekran bir an kararabilir, internet kısa süre kesilebilir. Bilgisayarı kapatmayın."));
                Actions(null, null, L.T("Durdur"), delegate { _cancel.Cancel(); F<Button>("bIkinci").IsEnabled = false; Strip(L.T("Eldeki sürücü bitince duracak.")); });
                RunResult res = await Task.Run(() => _e.Run(onlyProblems, g => Dispatcher.BeginInvoke(new Action(() => OnProgress(g))), _cancel.Token));
                _last = res;
                await Task.Delay(900);
            }
            catch (UserError x) { Strip(x.Message); }
            catch (Exception x) { _e.Store.Log("Kurulum hatası: " + x); Strip(L.F("Beklenmeyen bir hata oluştu, işlem durdu: {0}", x.Message)); }
            finally
            {
                gate.ReleaseMutex(); gate.Dispose();
                _mode = Mode.Idle; F<Button>("bIkinci").IsEnabled = true;
                _board.SetActive(""); _board.SetBusy(false, false); LightBoard(40);
                Swap(true); ShowOverview();
            }
        }

        // ------------------------------------------------------------ donanım sayfası

        void ShowDevices(bool rebuildChips)
        {
            StackPanel box = F<StackPanel>("Aygitlar"); box.Children.Clear();
            Inventory v = _e.Inventory;
            if (v == null) { F<TextBlock>("DonanimOzet").Text = L.T("Tarama sürüyor."); return; }
            F<TextBlock>("DonanimOzet").Text = string.Join(", ", new[] { v.Title, v.Os, v.Bios.Length > 0 ? "BIOS " + v.Bios + (v.BiosDate.HasValue ? " (" + Text.Date(v.BiosDate.Value) + ")" : "") : "" }.Where(s => s.Length > 0));
            if (rebuildChips)
            {
                WrapPanel w = F<WrapPanel>("Cipler"); w.Children.Clear();
                Chip(w, "hepsi", L.T("Tümü")); Chip(w, "sorun", L.T("İlgi isteyenler"));
                if (_filter != "hepsi" && _filter != "sorun") Chip(w, _filter, Categories.Name(_filter));
            }
            string q = Text.Fold(F<TextBox>("Ara").Text.Trim());
            foreach (string cat in Categories.Order)
            {
                if (_filter != "hepsi" && _filter != "sorun" && _filter != cat) continue;
                List<Device> list = v.Devices.Where(d => d.Category == cat)
                    .Where(d => _filter != "sorun" || d.State != DeviceState.Ok)
                    .Where(d => q.Length == 0 || Has(d.Name, q) || Has(d.DriverProvider, q) || Has(d.InstanceId, q) || Has(d.DriverVersion, q))
                    .OrderBy(d => d.State == DeviceState.Ok ? 1 : 0).ThenBy(d => d.IsVendorDriver ? 0 : 1).ThenBy(d => d.Name, StringComparer.CurrentCulture).ToList();
                bool facts = (cat == "bellek" || cat == "depolama" || cat == "islemci") && q.Length == 0 && _filter != "sorun";
                if (list.Count == 0 && !facts) continue;
                TextBlock h = Txt(Categories.Name(cat), "AltBaslik"); h.Margin = new Thickness(0, box.Children.Count == 0 ? 6 : 26, 0, 5); box.Children.Add(Lined(h));
                if (facts && cat == "bellek") foreach (string m in v.Memory) Fact(box, m, L.T("Bellek modülü"));
                if (facts && cat == "islemci" && v.Cpu.Length > 0 && list.Count == 0) Fact(box, Short(v.Cpu), L.T("İşlemci"));
                if (facts && cat == "depolama") foreach (DiskInfo d in v.Disks) Fact(box, d.Name, d.Kind + ", " + Text.Size(d.Size) + (d.Health == 0 ? ", " + L.T("sağlıklı") : d.Health > 0 ? ", " + L.T("sağlık uyarısı") : ""));
                foreach (IGrouping<string, Device> same in list.GroupBy(d => d.State == DeviceState.Ok ? d.Name + "|" + d.DriverVersion + "|" + d.InfName : d.InstanceId))
                    box.Children.Add(DeviceRow(same.First(), same.Count()));
            }
            if (box.Children.Count == 0) box.Children.Add(Txt(_filter == "sorun" && q.Length == 0 ? L.T("İlgi isteyen aygıt yok.") : L.T("Aramayla eşleşen aygıt yok."), "Soluk"));
            Anim.FadeIn(box, 220, 0, 0);
        }
        static bool Has(string s, string q) { return Text.Fold(s).Contains(q); }
        void Chip(Panel w, string key, string text)
        {
            RadioButton b = new RadioButton { Content = text, Style = Res.Get<Style>("Cip"), GroupName = "cip", IsChecked = key == _filter };
            b.Checked += delegate { _filter = key; ShowDevices(false); };
            w.Children.Add(b);
        }
        static void Fact(Panel p, string name, string info)
        {
            Grid g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
            TextBlock a = Txt(name); a.Margin = new Thickness(0, 8, 12, 8); Grid.SetColumn(a, 1); g.Children.Add(a);
            TextBlock b = Txt(info, "Soluk"); b.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(b, 2); g.Children.Add(b);
            p.Children.Add(Lined(g));
        }

        UIElement DeviceRow(Device d, int count)
        {
            StackPanel all = new StackPanel();
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.85, GridUnitType.Star) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.55, GridUnitType.Star) });
            string lamp = d.NeedsDriver ? "Hata" : d.State == DeviceState.Ok ? "Tamam" : "Altin";
            Rectangle led = Led(lamp); led.Margin = new Thickness(0, 16, 0, 0); g.Children.Add(led);
            TextBlock n = Txt(d.Name + (count > 1 ? "  ×" + count : "")); n.Margin = new Thickness(0, 8, 12, 8); n.TextWrapping = TextWrapping.NoWrap; n.TextTrimming = TextTrimming.CharacterEllipsis; Grid.SetColumn(n, 1); g.Children.Add(n);
            TextBlock ver = Txt(d.NeedsDriver && d.DriverVersion.Length == 0 ? L.T("Sürücüsü yok") : d.State == DeviceState.Faulty ? L.T("Hata veriyor") : d.State == DeviceState.Disabled ? L.T("Devre dışı") : d.State == DeviceState.Restart ? L.T("Yeniden başlatma bekliyor") : d.DriverVersion, "Soluk");
            ver.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(ver, 2); g.Children.Add(ver);
            TextBlock dt = Txt(d.DriverDate.HasValue ? Text.Date(d.DriverDate.Value) : "", "Soluk"); dt.VerticalAlignment = VerticalAlignment.Center; dt.TextWrapping = TextWrapping.NoWrap; Grid.SetColumn(dt, 3); g.Children.Add(dt);

            StackPanel more = new StackPanel { Visibility = Visibility.Collapsed, ClipToBounds = true };
            Button b = new Button { Style = Res.Get<Style>("Satir"), Content = g }; AutomationProperties.SetName(b, d.Name);
            b.Click += delegate
            {
                bool open = more.Visibility != Visibility.Visible;
                if (open && more.Children.Count == 0) more.Children.Add(Details(d));
                Anim.Expand(more, open);
            };
            all.Children.Add(b); all.Children.Add(more);
            return Lined(all);
        }

        UIElement Details(Device d)
        {
            StackPanel s = new StackPanel { Margin = new Thickness(24, 2, 0, 16) };
            if (d.State != DeviceState.Ok) { TextBlock t = Txt((d.IsBasicDisplay ? L.T("Windows'un geçici ekran sürücüsü çalışıyor. Asıl sürücü eksik.") : Text.Problem(d.ProblemCode)) + (d.ProblemCode > 0 ? " " + L.F("Windows hata kodu {0}.", d.ProblemCode) : "")); t.Margin = new Thickness(0, 0, 0, 6); s.Children.Add(t); }
            Action<string, string> line = delegate(string k, string x) { if (!string.IsNullOrEmpty(x)) s.Children.Add(Txt(L.T(k) + ": " + x, "Soluk")); };
            line("Sağlayıcı", d.DriverProvider.Length > 0 ? d.DriverProvider + (d.InfName.Length > 0 ? " (" + d.InfName + ")" : "") : "");
            line("Donanım kimliği", d.Ids.FirstOrDefault());
            WrapPanel w = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            if (d.State == DeviceState.Faulty) w.Children.Add(Btn(L.T("Bu aygıtı onar"), "Ikinci", () => DeviceAction(d, L.T("Aygıt onarılıyor."), () => _e.Repair(d), L.T("Aygıt düzeldi."), L.T("Onarım yetmedi. Üreticinin sayfasındaki sürücüyü deneyin."))));
            if (d.State == DeviceState.Disabled) w.Children.Add(Btn(L.T("Etkinleştir"), "Ikinci", () => DeviceAction(d, L.T("Aygıt etkinleştiriliyor."), () => _e.Enable(d), L.T("Aygıt etkin."), L.T("Aygıt etkinleştirilemedi."))));
            Button copy = Btn(L.T("Donanım kimliğini kopyala"), "Ikinci", delegate { try { Clipboard.SetText(d.Ids.FirstOrDefault() ?? d.InstanceId); Strip(L.T("Donanım kimliği kopyalandı.")); } catch (Exception) { Strip(L.T("Pano kullanılamadı, yeniden deneyin.")); } });
            if (w.Children.Count > 0) copy.Margin = new Thickness(10, 0, 0, 0);
            w.Children.Add(copy); s.Children.Add(w);
            return s;
        }
        async void DeviceAction(Device d, string start, Func<bool> work, string good, string bad)
        {
            if (_mode != Mode.Idle) { Strip(L.T("Önce süren işlemin bitmesini bekleyin.")); return; }
            _mode = Mode.Running; Strip(start);
            bool ok = false;
            try { ok = await Task.Run(() => { bool r = work(); _e.ReadHardware(); return r; }); } catch (Exception x) { _e.Store.Log(x.ToString()); }
            _mode = Mode.Idle; Strip(ok ? good : bad); ShowDevices(true); LightBoard(0); ShowOverview();
        }

        void SaveReport()
        {
            if (_e.Inventory == null) return;
            Microsoft.Win32.SaveFileDialog f = new Microsoft.Win32.SaveFileDialog { FileName = L.T("Donanım listesi") + ".txt", Filter = "TXT|*.txt" };
            if (f.ShowDialog(this) != true) return;
            Inventory v = _e.Inventory; StringBuilder b = new StringBuilder();
            b.AppendLine(v.Title).AppendLine(v.Os).AppendLine(L.T("Anakart") + ": " + v.Board).AppendLine("BIOS: " + v.Bios).AppendLine(L.T("İşlemci") + ": " + v.Cpu).AppendLine(L.T("Bellek") + ": " + string.Join(", ", v.Memory)).AppendLine(L.T("Diskler") + ": " + string.Join(", ", v.Disks.Select(d => d.Name))).AppendLine();
            foreach (string cat in Categories.Order)
            {
                b.AppendLine(Categories.Name(cat));
                foreach (Device d in v.Devices.Where(x => x.Category == cat).OrderBy(x => x.Name)) b.AppendLine("  " + d.Name + " | " + (d.DriverVersion.Length > 0 ? d.DriverVersion : L.T("sürücü yok")) + " | " + d.DriverProvider + " | " + d.Ids.FirstOrDefault() + (d.ProblemCode > 0 ? " | " + d.ProblemCode : ""));
                b.AppendLine();
            }
            try { File.WriteAllText(f.FileName, b.ToString(), Encoding.UTF8); Strip("Liste kaydedildi."); } catch (Exception x) { Strip(L.F("Kaydedilemedi: {0}", x.Message)); }
        }

        // ------------------------------------------------------------ sürücüler sayfası

        void ShowCandidates()
        {
            StackPanel box = F<StackPanel>("Adaylar"); box.Children.Clear();
            List<Candidate> go = _e.Candidates.Where(c => c.Decision == Decision.Install).ToList(), ask = _e.Candidates.Where(c => c.Decision == Decision.Offer).ToList(), no = _e.Candidates.Where(c => c.Decision == Decision.Skip).ToList();
            string sum;
            if (_mode == Mode.Scanning || _mode == Mode.Searching) sum = L.T("Arama sürüyor. Bitince burada listelenecek.");
            else if (_mode == Mode.Running) sum = L.T("Kurulum sürüyor.");
            else if (_e.Offline) sum = L.T("İnternet yok, resmi kataloglara bakılamadı.");
            else if (_e.SearchError != null) sum = _e.SearchError.Message;
            else if (_e.ResultsInDoubt && _e.Candidates.Count == 0) sum = L.T("Microsoft'un kataloğu boş döndü. Windows'ta sürücü güncellemesi kapatılmış, ayrıntısı Genel bakış sayfasında.");
            else if (_e.Candidates.Count == 0) sum = L.T("Resmi kataloglarda bu bilgisayar için yeni sürücü yok.");
            else sum = L.T("Sürümler Microsoft ve NVIDIA'nın kataloglarından geldiği gibi yazılır. Kurarken üreticilerin lisans koşullarını kabul etmiş olursunuz.");
            F<TextBlock>("GuncelOzet").Text = sum;
            F<Button>("bKur").Visibility = _mode == Mode.Idle && go.Count + ask.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_mode != Mode.Idle) return;
            if (go.Count > 0) { Section(box, L.T("Kurulacaklar"), go.Count); foreach (Candidate c in go) box.Children.Add(CandidateRow(c, true)); }
            if (ask.Count > 0) { Section(box, L.T("Kararı size kalanlar"), ask.Count); foreach (Candidate c in ask) box.Children.Add(CandidateRow(c, true)); }
            if (no.Count > 0)
            {
                StackPanel inner = new StackPanel { Visibility = Visibility.Collapsed, ClipToBounds = true };
                foreach (Candidate c in no) inner.Children.Add(CandidateRow(c, false));
                Button b = null; b = Btn(L.F("Elenen {0} sürücüyü göster", no.Count), "Baglanti", delegate { bool open = inner.Visibility != Visibility.Visible; b.Content = open ? L.T("Elenenleri gizle") : L.F("Elenen {0} sürücüyü göster", no.Count); Anim.Expand(inner, open); });
                b.Margin = new Thickness(0, 26, 0, 8); box.Children.Add(b); box.Children.Add(inner);
            }
            CountSelected();
        }
        static void Section(Panel p, string s, int n) { TextBlock h = Txt(s, "AltBaslik"); h.Margin = new Thickness(0, p.Children.Count == 0 ? 4 : 26, 0, 5); p.Children.Add(Lined(h)); }
        void CountSelected()
        {
            int n = _e.Candidates.Count(c => c.Selected); Button b = F<Button>("bKur");
            b.IsEnabled = n > 0; b.Content = n == 0 ? L.T("Sürücü seçin") : L.F("{0} sürücüyü kur", n);
        }
        static string Versions(Candidate c)
        {
            return c.InstalledVersion.Length > 0 && !c.IsAddOn ? L.F("{0} yerine {1}", c.InstalledVersion, c.ShownVersion) : c.ShownVersion;
        }
        UIElement CandidateRow(Candidate c, bool pick)
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(272) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });
            if (pick)
            {
                CheckBox k = new CheckBox { Style = Res.Get<Style>("Kutu"), IsChecked = c.Selected, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 11, 0, 0) };
                AutomationProperties.SetName(k, Engine.Name(c)); k.Checked += delegate { c.Selected = true; CountSelected(); }; k.Unchecked += delegate { c.Selected = false; CountSelected(); }; g.Children.Add(k);
            }
            StackPanel s = new StackPanel { Margin = new Thickness(0, 10, 20, 11) };
            TextBlock t = Txt(Engine.Name(c)); t.FontWeight = FontWeights.Medium; s.Children.Add(t); s.Children.Add(Txt(c.Reason, "Soluk"));
            Grid.SetColumn(s, 1); g.Children.Add(s);
            StackPanel r = new StackPanel { Margin = new Thickness(0, 10, 0, 11) };
            r.Children.Add(Txt(Versions(c)));
            r.Children.Add(Txt(string.Join(", ", new[] { c.Source == Source.Nvidia ? "NVIDIA" : "Windows Update", c.DriverDate.HasValue ? Text.Date(c.DriverDate.Value) : "", Text.Size(c.Size) }.Where(x => x.Length > 0)), "Soluk"));
            Grid.SetColumn(r, 2); g.Children.Add(r);
            bool hidden = _e.Store.State.Ignored.Contains(c.Key);
            if (pick || hidden)
            {
                Button b = Btn(hidden ? L.T("Geri getir") : L.T("Gizle"), "Baglanti", delegate { _e.SetIgnored(c, !hidden); ShowCandidates(); LightBoard(0); ShowOverview(); });
                b.ToolTip = hidden ? null : L.T("Bu sürümü bir daha önerme"); b.HorizontalAlignment = HorizontalAlignment.Right; b.VerticalAlignment = VerticalAlignment.Top; b.Margin = new Thickness(0, 9, 0, 0);
                Grid.SetColumn(b, 3); g.Children.Add(b);
            }
            return Lined(g);
        }

        // ------------------------------------------------------------ üretici yazılımları

        int _softwareRun;
        async void ShowSoftware()
        {
            StackPanel p = F<StackPanel>("YazilimIcerik"); p.Children.Clear(); int run = ++_softwareRun;
            p.Children.Add(Txt(L.T("Üretici yazılımları"), "Baslik"));
            p.Children.Add(Para(L.T("Bilgisayarınızın ve monitörünüzün markasına ait resmi programlar. Lehim bunları kendisi kurmaz, Microsoft Store'u ya da üreticinin sayfasını açar."), "Soluk", 3, 20));
            Inventory v = _e.Inventory;
            if (v == null) { p.Children.Add(Txt(L.T("Tarama bitince burada listelenecek."), "Soluk")); return; }
            TextBlock wait = Txt(L.T("Monitörler ve kurulu programlar okunuyor."), "Soluk"); p.Children.Add(wait);
            List<MonitorInfo> monitors = new List<MonitorInfo>(); Dictionary<string, string> menu = new Dictionary<string, string>(); List<VendorApp> all = new List<VendorApp>();
            try { await Task.Run(() => { all = Vendors.Load(); monitors = _e.Platform.ReadMonitors(v.IsLaptop); menu = _e.Platform.ReadStartMenu(); }); }
            catch (Exception x) { _e.Store.Log("Üretici yazılımları: " + x); }
            if (run != _softwareRun || _page != "sYazilim") return; // bu arada başka sayfaya geçildi
            p.Children.Remove(wait); int first = p.Children.Count;

            Section(p, v.Title, 0);
            foreach (VendorApp a in Vendors.ForPc(all, v)) AppRow(p, a, menu);
            Row(p, "CizgiKoyu", L.T("Bilgisayarın destek sayfası"), L.T("BIOS güncellemeleri ve modelinize özel sürücüler."), null, Btn(L.T("Sayfayı aç"), "Ikinci", () => Setup.Open(Setup.SupportUrl(v))));

            foreach (MonitorInfo m in monitors.OrderBy(x => x.Internal ? 0 : 1))
            {
                Section(p, m.Title, 0);
                if (m.Hz > 1)
                {
                    string mode = m.Width + " × " + m.Height + ", " + m.Hz + " Hz";
                    if (m.CanGoFaster) Row(p, "Altin", L.F("{0} Hz'e kadar çıkabiliyor", m.MaxHz), L.F("Şu an {0}. Pil tasarrufu için bilerek düşürülmüş de olabilir.", mode), null, Btn(L.T("Ekran ayarlarını aç"), "Ikinci", () => Setup.Open("ms-settings:display-advanced")));
                    else Row(p, "Tamam", mode, L.T("Bu çözünürlükteki en yüksek yenileme hızında."), null, null);
                }
                List<VendorApp> apps = Vendors.ForMonitor(all, m);
                foreach (VendorApp a in apps) AppRow(p, a, menu);
                if (!m.Internal && apps.Count == 0) Row(p, "CizgiKoyu", L.T("Bilinen bir programı yok"), L.T("Bu marka için resmi kaynağı doğrulanmış bir program listemizde yok."), null, null);
            }

            List<VendorApp> gpu = Vendors.ForGpu(all, v);
            if (gpu.Count > 0) { Section(p, L.T("Ekran kartı"), 0); foreach (VendorApp a in gpu) AppRow(p, a, menu); }
            if (monitors.Any(x => !x.Internal)) p.Children.Add(Para(L.T("Monitörün donanım yazılımı güncellenirken monitörü kapatmayın, kablosunu çıkarmayın."), "Soluk", 18, 0));
            for (int i = first; i < p.Children.Count; i++) Anim.FadeIn(p.Children[i], 240, Math.Min(i - first, 10) * 35, 6);
        }
        void AppRow(Panel p, VendorApp a, Dictionary<string, string> menu)
        {
            string installed = a.Installed(menu);
            Button b = installed.Length > 0 ? Btn(L.T("Programı aç"), "Ikinci", () => Setup.Open("shell:AppsFolder\\" + installed))
                : Btn(a.InStore ? L.T("Store'da aç") : L.T("Resmi sayfayı aç"), "Ikinci", () => Setup.Open(a.Target));
            Row(p, installed.Length > 0 ? "Tamam" : "CizgiKoyu", a.name, L.T(a.text), installed.Length > 0 ? L.T("Kurulu") : null, b);
        }

        // ------------------------------------------------------------ yedek sayfası

        static TextBlock Para(string s, string style, double top, double bottom)
        { TextBlock t = Txt(s, style); t.Margin = new Thickness(0, top, 0, bottom); t.MaxWidth = 680; t.HorizontalAlignment = HorizontalAlignment.Left; return t; }

        void ShowBackup()
        {
            StackPanel p = F<StackPanel>("YedekIcerik"); p.Children.Clear();
            p.Children.Add(Txt(L.T("Sürücü yedeği"), "Baslik"));
            p.Children.Add(Para(L.T("Üreticilerin sürücülerini bir klasöre kopyalar. Windows'u yeniden kurarsanız ya da bir sürücü bozulursa internet olmadan geri gelir."), "Soluk", 3, 22));

            string folder = _e.Store.Settings.BackupFolder, live = _e.FindBackup();
            string info = L.T("Henüz yedek alınmadı.");
            if (live.Length > 0)
            {
                string f = Path.Combine(Path.GetDirectoryName(live), "bilgi.txt");
                string[] l = File.Exists(f) ? File.ReadAllLines(f) : new string[0];
                info = l.Length >= 3 ? L.F("Son yedek: {0}, {1}.", l[1], l[2]) : L.T("Bu klasörde sürücü yedeği var.");
            }
            TextBlock st = Txt(info, "AltBaslik"); p.Children.Add(st);
            p.Children.Add(Txt(folder.Length > 0 ? L.F("Yedek klasörü: {0}", folder) : L.T("Yedek klasörü seçilmedi."), "Soluk"));
            if (folder.Length > 0 && Setup.OnSystemDrive(folder))
            {
                Border w = new Border { Background = Res.Brush("Yuzey"), CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 12, 16, 13), Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 680 };
                StackPanel ws = new StackPanel(); TextBlock wt = Txt(L.T("Bu klasör Windows'un diskinde. Format atılırsa yedek de silinir.")); wt.FontWeight = FontWeights.SemiBold; wt.Foreground = Res.Brush("Hata"); ws.Children.Add(wt); ws.Children.Add(Txt(L.T("USB bellek ya da ikinci bir disk seçin."), "Soluk")); w.Child = ws; p.Children.Add(w);
            }
            WrapPanel b = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
            if (folder.Length > 0)
            {
                Button go = Btn(L.T("Sürücüleri yedekle"), "Birincil", Backup); go.IsEnabled = _mode == Mode.Idle; b.Children.Add(go);
                Button ch = Btn(L.T("Klasörü değiştir"), "Ikinci", PickFolder); ch.IsEnabled = _mode == Mode.Idle; ch.Margin = new Thickness(10, 0, 0, 0); ch.VerticalAlignment = VerticalAlignment.Center; b.Children.Add(ch);
            }
            else b.Children.Add(Btn(L.T("Yedek klasörü seç"), "Birincil", PickFolder));
            p.Children.Add(b);
            _backupNote = Txt("", "Soluk"); _backupNote.Margin = new Thickness(0, 10, 0, 0); p.Children.Add(_backupNote);

            p.Children.Add(Para(L.T("Windows'u yeniden kuracaksanız"), "AltBaslik", 24, 4));
            string[] steps = { L.T("Kurulumdan önce bir USB belleğe yedek alın. Lehim.exe de yedeğin yanına kopyalanır."), L.T("Kurulumdan sonra bellekteki Lehim.exe dosyasını açıp kurun."), L.T("\"Düzelt ve güncelle\" düğmesine basın. Eksikler önce yedekten, sonra internetten tamamlanır.") };
            for (int i = 0; i < steps.Length; i++)
            {
                Grid g = new Grid { Margin = new Thickness(0, 5, 0, 5), MaxWidth = 680, HorizontalAlignment = HorizontalAlignment.Left }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) }); g.ColumnDefinitions.Add(new ColumnDefinition());
                TextBlock n = Txt((i + 1) + "."); n.FontWeight = FontWeights.SemiBold; g.Children.Add(n); TextBlock t = Txt(steps[i]); Grid.SetColumn(t, 1); g.Children.Add(t); p.Children.Add(g);
            }
            p.Children.Add(Para(L.T("Yedek yoksa ve internet çalışmıyorsa"), "AltBaslik", 24, 4));
            p.Children.Add(Para(L.T("Android telefonu USB kablosuyla bağlayıp ayarlardan \"USB ile internet paylaşımı\"nı açın. Windows bunu çoğu zaman sürücü istemeden tanır, Lehim gerisini indirir."), "Metin", 0, 0));
        }
        TextBlock _backupNote;

        void PickFolder()
        {
            using (System.Windows.Forms.FolderBrowserDialog d = new System.Windows.Forms.FolderBrowserDialog { Description = L.T("Yedek klasörünü seçin"), SelectedPath = _e.Store.Settings.BackupFolder })
            {
                if (d.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                _e.Store.Settings.BackupFolder = d.SelectedPath; _e.Store.Save(); ShowBackup();
            }
        }
        async void Backup()
        {
            if (_mode != Mode.Idle) return;
            _mode = Mode.Backup; string f = _e.Store.Settings.BackupFolder; ShowBackup();
            _backupNote.Text = L.T("Sürücüler kopyalanıyor. Ekran kartı sürücüsü büyük olduğu için birkaç dakika sürebilir.");
            if (Anim.On) _backupNote.BeginAnimation(OpacityProperty, new DoubleAnimation(0.45, 1, TimeSpan.FromMilliseconds(700)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
            string msg;
            try
            {
                int n = await Task.Run(() =>
                {
                    int k = _e.Backup(f);
                    string exe = Path.Combine(f, "Lehim.exe"); // Windows yeniden kurulunca elde olsun diye programın kendisi de yanında durur
                    if (!string.Equals(exe, Setup.ThisExe, StringComparison.OrdinalIgnoreCase)) File.Copy(Setup.ThisExe, exe, true);
                    return k;
                });
                msg = L.F("{0} sürücü ve Lehim.exe yedek klasörüne kopyalandı.", n);
            }
            catch (Exception x) { _e.Store.Log("Yedek hatası: " + x); msg = L.F("Yedek alınamadı: {0}", x.Message); }
            _mode = Mode.Idle; if (_page == "sYedek") ShowBackup(); Strip(msg);
        }

        // ------------------------------------------------------------ geçmiş ve ayarlar

        void ShowHistory()
        {
            StackPanel p = F<StackPanel>("GecmisIcerik"); p.Children.Clear();
            List<HistoryItem> h = _e.Store.State.History;
            if (h.Count == 0) { p.Children.Add(Txt(L.T("Henüz bir değişiklik yapılmadı."), "Soluk")); return; }
            string day = "";
            foreach (HistoryItem i in h)
            {
                string d = i.When.Date == DateTime.Today ? L.T("Bugün") : i.When.Date == DateTime.Today.AddDays(-1) ? L.T("Dün") : Text.Date(i.When);
                if (d != day) { Section(p, d, 0); day = d; }
                HistoryRow(p, i, true);
            }
        }

        void HistoryRow(Panel p, HistoryItem i, bool time)
        {
            string lamp = i.Kind == "basarisiz" ? "Hata" : i.Kind == "gerialindi" ? "Altin" : i.Kind == "bilgi" || i.Kind == "yedek" ? "CizgiKoyu" : "Tamam";
            string what = i.Kind == "kuruldu" ? L.T("Kuruldu") : i.Kind == "onarildi" ? L.T("Düzeldi") : i.Kind == "gerialindi" ? L.T("Geri alındı") : i.Kind == "basarisiz" ? L.T("Olmadı") : "";
            string detail = i.Kind == "gerialindi" ? i.Detail + " " + L.T("Bu sürüm bir daha kendiliğinden kurulmayacak.") : i.Detail;
            Row(p, lamp, i.Title, detail, time ? (what.Length > 0 ? what + ", " : "") + Text.Time(i.When) : what, time && i.CanUndo ? UndoButton(i) : null);
        }

        /// <summary>İlk basış sorar, ikinci basış yapar; beş saniye içinde basılmazsa vazgeçilir.</summary>
        Button UndoButton(HistoryItem i)
        {
            Button b = null; bool sure = false;
            DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            b = Btn(L.T("Geri al"), "Ikinci", delegate
            {
                if (!sure) { sure = true; b.Content = L.T("Evet, önceki sürücüye dön"); t.Start(); return; }
                t.Stop(); UndoInstall(i);
            });
            t.Tick += delegate { t.Stop(); sure = false; b.Content = L.T("Geri al"); };
            return b;
        }
        async void UndoInstall(HistoryItem i)
        {
            if (_mode != Mode.Idle) { Strip(L.T("Önce süren işlemin bitmesini bekleyin.")); return; }
            _mode = Mode.Running; Strip(L.F("{0} önceki sürücüsüne döndürülüyor.", i.Title));
            string error;
            try { error = await Task.Run(() => _e.Undo(i)); } catch (Exception x) { _e.Store.Log("Geri alma: " + x); error = x.Message; }
            _mode = Mode.Idle; _last = null;
            Strip(error.Length > 0 ? error : L.F("{0} önceki sürücüsüne döndü.", i.Title));
            LightBoard(0); ShowOverview(); if (_page == "sGecmis") ShowHistory();
        }

        void ShowSettings()
        {
            StackPanel p = F<StackPanel>("AyarIcerik"); p.Children.Clear(); Settings s = _e.Store.Settings;
            TextBlock h = Txt(L.T("Ayarlar"), "Baslik"); h.Margin = new Thickness(0, 0, 0, 14); p.Children.Add(h);
            if (Setup.RunningInstalled)
            {
                Toggle(p, L.T("Her açılışta denetle"), L.T("Oturum açtıktan bir dakika sonra çalışır, işi bitince kapanır."), s.CheckAtStartup, delegate(bool v) { s.CheckAtStartup = v; try { Setup.SetStartup(v); } catch (Exception x) { Strip(x.Message); } });
                Toggle(p, L.T("Eksik ve hatalı aygıtları kendiliğinden düzelt"), L.T("Açılış denetiminde sürücüsüz ya da hata veren aygıt bulunursa sormadan onarır."), s.AutoRepair, v => s.AutoRepair = v);
                Toggle(p, L.T("Güncellemeleri de kendiliğinden kur"), L.T("Kapalıyken yalnızca haber verir. Açarsanız ekran kararması gibi kısa kesintiler iş sırasında olabilir."), s.AutoUpdate, v => s.AutoUpdate = v);
            }
            Toggle(p, L.T("İşlemden önce geri yükleme noktası oluştur"), L.T("Windows açılmaz hale gelirse bu noktaya dönebilirsiniz."), s.RestorePoint, v => s.RestorePoint = v);
            if (Repo.Path.Length > 0) Toggle(p, L.T("Yeni Lehim sürümünü haber ver"), L.T("Günde bir kez GitHub'a bakar. Lehim kendini değiştirmez."), s.ToolUpdates, delegate(bool v) { s.ToolUpdates = v; if (!v) _e.Store.State.NewVersion = ""; });

            Grid g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
            StackPanel t = new StackPanel { Margin = new Thickness(0, 13, 30, 14) }; TextBlock wt = Txt(L.T("Yeni sürümü bekletme süresi")); wt.FontWeight = FontWeights.Medium; t.Children.Add(wt); t.Children.Add(Txt(L.T("Yeni çıkan sürücü bu kadar gün geçmeden seçilmez. Böylece ilk günlerde çıkan hatalar size uğramaz. Sürücüsü eksik aygıtlar beklemez."), "Soluk")); g.Children.Add(t);
            StackPanel r = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; TextBlock val = Txt(s.WaitDays == 0 ? L.T("Bekletme") : L.F("{0} gün", s.WaitDays)); val.HorizontalAlignment = HorizontalAlignment.Right;
            Slider sl = new Slider { Style = Res.Get<Style>("Surgu"), Minimum = 0, Maximum = 60, Value = s.WaitDays, IsSnapToTickEnabled = true, TickFrequency = 1, LargeChange = 7 }; AutomationProperties.SetName(sl, L.T("Bekletme süresi, gün"));
            sl.ValueChanged += delegate { s.WaitDays = (int)sl.Value; val.Text = s.WaitDays == 0 ? L.T("Bekletme") : L.F("{0} gün", s.WaitDays); };
            sl.LostMouseCapture += delegate { _e.Store.Save(); Reevaluate(); }; sl.LostKeyboardFocus += delegate { _e.Store.Save(); Reevaluate(); };
            r.Children.Add(val); r.Children.Add(sl); Grid.SetColumn(r, 1); g.Children.Add(r); p.Children.Add(Lined(g));

            Grid lg = new Grid(); lg.ColumnDefinitions.Add(new ColumnDefinition()); lg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock lt = Txt("Dil / Language"); lt.FontWeight = FontWeights.Medium; lt.Margin = new Thickness(0, 15, 30, 15); lg.Children.Add(lt);
            StackPanel lp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (string code in L.Available)
            {
                string c = code; RadioButton rb = new RadioButton { Content = L.NativeName(c), Style = Res.Get<Style>("Cip"), GroupName = "dil", IsChecked = c == L.Code };
                rb.Margin = new Thickness(18, 0, 0, 0); rb.Checked += delegate { ChangeLanguage(c); }; lp.Children.Add(rb);
            }
            Grid.SetColumn(lp, 1); lg.Children.Add(lp); p.Children.Add(Lined(lg));

            p.Children.Add(Para(L.F("Lehim {0} hakkında", Setup.Version), "AltBaslik", 24, 4));
            p.Children.Add(Para(L.T("Ücretsizdir ve kaynak kodu herkese açıktır. Kullanabilir, değiştirebilir ve paylaşabilirsiniz, ama satamazsınız. Hiçbir garanti verilmez: sürücü değiştirmek her zaman küçük bir risk taşır."), "Soluk", 0, 6));
            p.Children.Add(Para(Repo.Path.Length > 0 ? L.T("Hakkınızda bilgi toplamaz. Yalnızca Microsoft, NVIDIA ve GitHub sunucularına bağlanır.") : L.T("Hakkınızda bilgi toplamaz. Yalnızca Microsoft ve NVIDIA sunucularına bağlanır."), "Soluk", 0, 6));
            p.Children.Add(Para(L.T("NVIDIA, Intel, AMD, Microsoft ve diğer adlar sahiplerinin markasıdır. Lehim bu şirketlerle bağlantılı değildir. Yazı tipi: Barlow, SIL Open Font License."), "Soluk", 0, 12));
            WrapPanel a = new WrapPanel();
            if (Repo.Path.Length > 0)
            {
                Link(a, L.T("Proje sayfası"), () => Setup.Open("https://github.com/" + Repo.Path));
                Link(a, L.T("Sorun bildir"), delegate { if (CopyReport()) Setup.Open("https://github.com/" + Repo.Path + "/issues/new/choose"); });
            }
            Link(a, L.T("Sorun raporunu kopyala"), delegate { CopyReport(); });
            p.Children.Add(a);
        }

        bool CopyReport()
        {
            try { Clipboard.SetText(Report.Build(_e)); Strip(L.T("Rapor kopyalandı. Seri numaraları ve kullanıcı adı çıkarıldı, yapıştırmadan önce yine de göz atın.")); return true; }
            catch (Exception x) { _e.Store.Log("Rapor: " + x); Strip(L.T("Pano kullanılamadı, yeniden deneyin.")); return false; }
        }
        void ChangeLanguage(string code)
        {
            if (code == L.Code) return;
            if (_mode != Mode.Idle) { Strip(L.T("Önce süren işlemin bitmesini bekleyin.")); return; }
            _e.Store.Settings.Language = code; _e.Store.Save(); L.Use(code);
            if (_e.Inventory != null) Policy.Evaluate(_e.Candidates, _e.Inventory, _e.Store.State, _e.Store.Settings, DateTime.Now);
            MainWindow w = new MainWindow(_e, false, "mAyar") { WindowStartupLocation = WindowStartupLocation.Manual, Left = Left, Top = Top, Width = ActualWidth, Height = ActualHeight, WindowState = WindowState };
            Application.Current.MainWindow = w; w.Show(); Close();
        }
        void Reevaluate() { if (_e.Inventory != null && _mode == Mode.Idle && _scanned) { Policy.Evaluate(_e.Candidates, _e.Inventory, _e.Store.State, _e.Store.Settings, DateTime.Now); LightBoard(0); ShowOverview(); } }
        static void Link(Panel p, string s, Action a) { Button b = Btn(s, "Baglanti", a); b.Margin = new Thickness(0, 0, 28, 8); p.Children.Add(b); }
        void Toggle(Panel p, string title, string text, bool on, Action<bool> set)
        {
            Grid g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel t = new StackPanel { Margin = new Thickness(0, 13, 30, 14) }; TextBlock a = Txt(title); a.FontWeight = FontWeights.Medium; t.Children.Add(a); t.Children.Add(Txt(text, "Soluk")); g.Children.Add(t);
            CheckBox c = new CheckBox { Style = Res.Get<Style>("Anahtar"), IsChecked = on, VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(c, title);
            c.Checked += delegate { set(true); _e.Store.Save(); }; c.Unchecked += delegate { set(false); _e.Store.Save(); };
            Grid.SetColumn(c, 1); g.Children.Add(c); p.Children.Add(Lined(g));
        }

        // ------------------------------------------------------------ karşılama

        void ShowWelcome()
        {
            Grid k = F<Grid>("Karsilama"); k.Children.Clear(); F<Grid>("Kabuk").Visibility = Visibility.Collapsed;
            bool again = Setup.IsInstalled; string folder = Path.GetDirectoryName(Setup.ThisExe);
            StackPanel p = new StackPanel { Width = 860, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            BoardView board = new BoardView { IsHitTestVisible = false };
            p.Children.Add(new Viewbox { Child = board, Stretch = Stretch.Uniform });
            p.Children.Add(Para(again ? L.T("Lehim bu bilgisayarda kurulu") : L.T("Bilgisayarınızın sürücülerine bakalım"), "Baslik", 26, 0));
            p.Children.Add(Para(again ? L.T("Kurulu sürümü açabilir ya da bu dosyadaki sürümle yenileyebilirsiniz. Ayarlarınız ve geçmişiniz korunur.")
                : L.T("Lehim eksik, hatalı ve eskimiş sürücüleri bulur. Yalnızca Windows Update'ten ve NVIDIA'nın kendi sunucusundan indirir, siz onaylamadan hiçbir şey kurmaz."), "Metin", 6, 0));
            CheckBox start = null, repair = null;
            if (!again)
            {
                start = Choice(p, L.T("Her açılışta denetle"), L.T("Sorun ya da güncelleme varsa haber verir, işi bitince kapanır."), true, 16);
                repair = Choice(p, L.T("Eksik ve hatalı aygıtları sormadan düzelt"), L.T("Açılış denetiminde kendiliğinden kurar ve onarır. Sonradan ayarlardan değiştirebilirsiniz."), false, 8);
                CheckBox a = start, b = repair; a.Unchecked += delegate { b.IsChecked = false; b.IsEnabled = false; }; a.Checked += delegate { b.IsEnabled = true; };
            }
            WrapPanel w = new WrapPanel { Margin = new Thickness(0, 20, 0, 0) };
            Button ok = Btn(again ? L.T("Kurulu sürümü aç") : L.T("Kur ve başlat"), "Birincil", delegate { if (again) Launch(); else InstallNow(folder, start.IsChecked == true, repair.IsChecked == true); }); w.Children.Add(ok);
            Button no = Btn(again ? L.T("Kurulumu yenile") : L.T("Kurmadan dene"), "Ikinci", delegate { if (again) InstallNow(folder, null, null); else { Anim.FadeOut(k, 180, delegate { Anim.FadeIn(F<Grid>("Kabuk"), 280, 0, 0); Scan(); }); } }); no.Margin = new Thickness(10, 0, 0, 0); no.VerticalAlignment = VerticalAlignment.Center; w.Children.Add(no);
            p.Children.Add(w); k.Children.Add(p); Anim.FadeIn(k, 320, 0, 0);
            string[] keys = { "ses", "islemci", "ekran", "bellek", "depolama", "ag", "anakart", "usb", "diger" };
            board.SetModules(2); for (int i = 0; i < keys.Length; i++) board.Light(keys[i], Lamp.Ok, "", 300 + i * 160);
            board.SetBusy(true, false);
            for (int i = 1; i < p.Children.Count; i++) Anim.FadeIn(p.Children[i], 320, 120 + i * 80, 8);
        }
        static CheckBox Choice(Panel p, string title, string text, bool on, double top)
        {
            Grid g = new Grid { Margin = new Thickness(0, top, 0, 0) }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            CheckBox c = new CheckBox { Style = Res.Get<Style>("Kutu"), IsChecked = on, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 1, 0, 0) }; AutomationProperties.SetName(c, title); g.Children.Add(c);
            StackPanel s = new StackPanel(); TextBlock t = Txt(title); t.FontWeight = FontWeights.Medium; s.Children.Add(t); s.Children.Add(Txt(text, "Soluk")); Grid.SetColumn(s, 1); g.Children.Add(s);
            s.Background = Brushes.Transparent; s.Cursor = Cursors.Hand; s.MouseLeftButtonUp += delegate { if (c.IsEnabled) c.IsChecked = c.IsChecked != true; };
            p.Children.Add(g); return c;
        }
        void Launch() { System.Diagnostics.Process.Start(Setup.InstalledExe); Close(); }
        async void InstallNow(string folder, bool? startup, bool? repair)
        {
            Strip(L.T("Kuruluyor."));
            try
            {
                await Task.Run(() => { Store st = new Store(Setup.DataDir); Setup.Install(st, folder, startup, repair, _e.Store.Settings.Language); });
                Launch();
            }
            catch (IOException x) { _e.Store.Log("Kurulum: " + x); Strip("Kurulu Lehim şu an açık. Penceresini kapatıp yeniden deneyin."); }
            catch (Exception x) { _e.Store.Log("Kurulum: " + x); Strip(L.F("Kurulamadı: {0}", x.Message)); }
        }
    }
}
