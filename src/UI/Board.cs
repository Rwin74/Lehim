using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Lehim
{
    public enum Lamp { Off, Ok, Update, Fault }

    /// <summary>
    /// Bilgisayarın parçalarını devre kartı üzerinde gösterir. Parçaların uçları okundukça yanar,
    /// yollar üzerinde arama sırasında akım gezer. Bir parçaya basınca o parçanın aygıtları açılır.
    /// </summary>
    sealed class BoardView : Border
    {
        const double W = 1000, H = 336;
        static readonly Color Dull = Res.Rgb("#4A6A52"), Gold = Res.Rgb("#E0B35A"), Red = Res.Rgb("#F0705C"), Mint = Res.Rgb("#8FE0BC"), Silk = Res.Rgb("#F1F6F3");

        sealed class Part
        {
            public string Key; public Rect Box; public SolidColorBrush Pads = new SolidColorBrush(Dull), Led = new SolidColorBrush(Res.Rgb("#0A3029")), Ring = new SolidColorBrush(Colors.Transparent);
            public TextBlock Name, Line1; public StackPanel Label; public Button Hit; public Rectangle RingShape; public Lamp Lamp;
        }

        readonly Canvas _c = new Canvas { Width = W, Height = H, ClipToBounds = true };
        readonly Dictionary<string, Part> _parts = new Dictionary<string, Part>();
        readonly List<Path> _pulses = new List<Path>();
        readonly Rectangle _sweep;
        readonly List<UIElement> _memory = new List<UIElement>();
        bool _busy; string _active = "";
        public event Action<string> Chosen;

        public BoardView()
        {
            Width = W; Height = H; CornerRadius = new CornerRadius(12); Background = new SolidColorBrush(Res.Rgb("#0F4A3E"));
            Child = _c;
            Traces();
            Holes();
            Add("ses", 44, 50, 58, 58, 44, 170, Audio);
            Add("islemci", 236, 32, 116, 116, 236, 150, Cpu);
            Add("bellek", 430, 32, 94, 116, 430, 170, Ram);
            Add("ag", 640, 50, 104, 58, 640, 157, Net);
            Add("usb", 820, 40, 74, 100, 820, 165, Usb);
            Add("ekran", 44, 212, 330, 56, 44, 340, Gpu);
            Add("depolama", 430, 220, 160, 40, 430, 195, Ssd);
            Add("anakart", 640, 208, 62, 62, 640, 165, Chipset);
            Add("diger", 820, 214, 90, 52, 820, 165, Other);

            LinearGradientBrush g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 236, 190), 0));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(46, 255, 236, 190), 0.82));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 236, 190), 1));
            _sweep = new Rectangle { Width = 230, Height = H, Fill = g, IsHitTestVisible = false, Opacity = 0, RenderTransform = new TranslateTransform(-240, 0) };
            _c.Children.Add(_sweep);
        }

        // ------------------------------------------------------------ çizim

        static SolidColorBrush B(string hex) { SolidColorBrush b = new SolidColorBrush(Res.Rgb(hex)); b.Freeze(); return b; }
        void R(double x, double y, double w, double h, Brush fill, double r = 0, Brush stroke = null, double t = 1)
        {
            Rectangle s = new Rectangle { Width = w, Height = h, Fill = fill, RadiusX = r, RadiusY = r, Stroke = stroke, StrokeThickness = stroke == null ? 0 : t, IsHitTestVisible = false };
            Canvas.SetLeft(s, x); Canvas.SetTop(s, y); _c.Children.Add(s);
        }
        void O(double cx, double cy, double r, Brush fill, Brush stroke = null, double t = 1)
        {
            Ellipse s = new Ellipse { Width = 2 * r, Height = 2 * r, Fill = fill, Stroke = stroke, StrokeThickness = stroke == null ? 0 : t, IsHitTestVisible = false };
            Canvas.SetLeft(s, cx - r); Canvas.SetTop(s, cy - r); _c.Children.Add(s);
        }
        static string N(double d) { return d.ToString(System.Globalization.CultureInfo.InvariantCulture); }

        void Bundle(int count, double dx, double dy, bool pulse, params double[] p)
        {
            for (int k = 0; k < count; k++)
            {
                string d = "";
                for (int i = 0; i < p.Length; i += 2) d += (i == 0 ? "M" : " L") + N(p[i] + dx * k) + "," + N(p[i + 1] + dy * k);
                Geometry g = Geometry.Parse(d); g.Freeze();
                _c.Children.Add(new Path { Data = g, Stroke = B("#1B6252"), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false });
                if (pulse && k == count / 2)
                {
                    Path q = new Path { Data = g, Stroke = B("#FFD98A"), StrokeThickness = 2.4, StrokeDashCap = PenLineCap.Round, StrokeDashArray = new DoubleCollection { 9, 400 }, StrokeDashOffset = 12, Opacity = 0, IsHitTestVisible = false };
                    _c.Children.Add(q); _pulses.Add(q);
                }
            }
        }
        void Via(double x, double y) { O(x, y, 3.4, B("#1B6252")); O(x, y, 1.4, B("#0A3029")); }

        void Traces()
        {
            Bundle(6, 0, 12, true, 352, 58, 430, 58);                                               // işlemci - bellek
            Bundle(4, 0, 8, true, 236, 66, 102, 66);                                                // işlemci - ses
            Bundle(5, -7, 0, true, 236, 122, 224, 134, 224, 190, 212, 202, 212, 214);               // işlemci - ekran kartı
            Bundle(3, -6, 4, true, 352, 134, 392, 134, 404, 146, 404, 186, 416, 198, 612, 198, 634, 220, 664, 220); // işlemci - yonga seti
            Bundle(4, 0, 7, true, 650, 236, 586, 236);                                              // yonga seti - depolama
            Bundle(3, 5, 0, true, 650, 212, 640, 212, 614, 186, 614, 84, 634, 64, 650, 64);         // yonga seti - ağ
            Bundle(3, 6, 0, true, 702, 226, 777, 226, 801, 202, 801, 78, 817, 62, 822, 62);         // yonga seti - usb
            Bundle(3, 0, 8, true, 702, 238, 820, 238);                                              // yonga seti - diğer
            Bundle(3, 6, 0, false, 540, 0, 540, 20, 560, 40, 560, 150);
            Bundle(3, 0, 6, false, 1000, 170, 960, 170, 940, 190, 940, 300);
            foreach (double[] v in new[] { new double[] { 560, 158 }, new double[] { 566, 158 }, new double[] { 572, 158 }, new double[] { 398, 40 }, new double[] { 398, 134 }, new double[] { 604, 288 }, new double[] { 616, 300 }, new double[] { 776, 300 }, new double[] { 188, 34 }, new double[] { 188, 120 }, new double[] { 940, 30 }, new double[] { 954, 30 }, new double[] { 968, 30 } }) Via(v[0], v[1]);
        }
        void Holes()
        {
            foreach (double[] p in new[] { new double[] { 18, 18 }, new double[] { W - 18, 18 }, new double[] { 18, H - 18 }, new double[] { W - 18, H - 18 } })
            { O(p[0], p[1], 8.5, B("#C49A4C")); O(p[0], p[1], 4.6, B("#E9EFED")); }
        }

        void Pins(Part p, double x, double y, double w, double h, int nx, int ny, double len, double thick)
        {
            for (int i = 0; i < nx; i++) { double a = x + (i + 0.5) * w / nx - thick / 2; R(a, y - len, thick, len, p.Pads); R(a, y + h, thick, len, p.Pads); }
            for (int i = 0; i < ny; i++) { double a = y + (i + 0.5) * h / ny - thick / 2; R(x - len, a, len, thick, p.Pads); R(x + w, a, len, thick, p.Pads); }
        }
        void Audio(Part p, double x, double y) { Pins(p, x + 7, y + 7, 44, 44, 9, 9, 7, 2.6); R(x + 7, y + 7, 44, 44, B("#17201E"), 2); O(x + 15, y + 15, 2.2, B("#5E6F69")); }
        void Cpu(Part p, double x, double y)
        {
            Pins(p, x + 8, y + 8, 100, 100, 17, 17, 8, 3);
            R(x + 8, y + 8, 100, 100, B("#0B3831"), 3); R(x + 20, y + 20, 76, 76, B("#B7C1BD"), 7); R(x + 26, y + 26, 64, 64, B("#CDD5D2"), 4);
        }
        void Ram(Part p, double x, double y)
        {
            for (int i = 0; i < 4; i++)
            {
                double a = x + i * 25;
                R(a, y, 18, 116, B("#0A3029"), 2); R(a + 7.5, y + 5, 3, 106, p.Pads);
                Canvas m = new Canvas { IsHitTestVisible = false, Opacity = 0 };
                Rectangle b = new Rectangle { Width = 12, Height = 112, RadiusX = 1.5, RadiusY = 1.5, Fill = B("#1D3B34"), Stroke = p.Pads, StrokeThickness = 1.4 };
                Canvas.SetLeft(b, a + 3); Canvas.SetTop(b, y + 2); m.Children.Add(b);
                for (int k = 0; k < 6; k++) { Rectangle c = new Rectangle { Width = 6, Height = 13, Fill = B("#101816") }; Canvas.SetLeft(c, a + 6); Canvas.SetTop(c, y + 8 + k * 17); m.Children.Add(c); }
                _c.Children.Add(m); _memory.Add(m);
            }
        }
        void Net(Part p, double x, double y)
        {
            R(x, y, 104, 58, B("#0B3831"), 3); R(x + 6, y + 6, 72, 46, B("#B7C1BD"), 3); R(x + 10, y + 10, 64, 38, B("#C6CFCB"), 2);
            O(x + 91, y + 16, 5.5, p.Pads); O(x + 91, y + 16, 2, B("#0B3831")); O(x + 91, y + 41, 5.5, p.Pads); O(x + 91, y + 41, 2, B("#0B3831"));
        }
        void Usb(Part p, double x, double y)
        {
            for (int i = 0; i < 3; i++) { double b = y + i * 35; R(x - 5, b + 4, 5, 3, p.Pads); R(x - 5, b + 12, 5, 3, p.Pads); R(x - 5, b + 20, 5, 3, p.Pads); R(x, b, 74, 28, B("#B7C1BD"), 3); R(x + 6, b + 5, 62, 18, B("#17201E"), 1); R(x + 10, b + 8, 54, 6, p.Pads); }
        }
        void Gpu(Part p, double x, double y)
        {
            R(x, y, 330, 46, B("#0B2B25"), 3, B("#2B6E5E"), 1);
            for (int i = 0; i < 34; i++) if (i != 8) R(x + 40 + i * 6.4, y + 46, 4, 9, p.Pads);
            R(x + 132, y + 6, 34, 34, B("#C6CFCB"), 2); R(x + 138, y + 12, 22, 22, B("#7F8F89"), 1);
            foreach (double d in new double[] { 84, 106, 176, 198 }) { R(x + d, y + 6, 15, 14, B("#101816"), 1); R(x + d, y + 26, 15, 14, B("#101816"), 1); }
            for (int i = 0; i < 5; i++) { R(x + 232 + i * 17, y + 9, 12, 12, B("#33504A"), 1); O(x + 238 + i * 17, y + 33, 5, B("#B7C1BD")); }
            R(x + 10, y + 8, 56, 30, B("#17201E"), 2);
        }
        void Ssd(Part p, double x, double y)
        {
            for (int i = 0; i < 9; i++) if (i != 2) R(x - 1, y + 3 + i * 3.9, 11, 2.6, p.Pads);
            R(x + 8, y, 152, 40, B("#0B2B25"), 2, B("#2B6E5E"), 1); R(x + 18, y + 8, 24, 24, B("#101816"), 1); R(x + 50, y + 6, 42, 28, B("#101816"), 1); R(x + 98, y + 6, 42, 28, B("#101816"), 1);
            O(x + 159, y + 20, 6, p.Pads); O(x + 159, y + 20, 3, B("#0B3831"));
        }
        void Chipset(Part p, double x, double y) { Pins(p, x + 6, y + 6, 50, 50, 10, 10, 6, 2.6); R(x + 6, y + 6, 50, 50, B("#17201E"), 2); R(x + 15, y + 15, 32, 32, B("#2C3A36"), 2); O(x + 12, y + 12, 1.8, B("#5E6F69")); }
        void Other(Part p, double x, double y)
        {
            Pins(p, x + 5, y + 10, 32, 32, 6, 6, 5, 2.4); R(x + 5, y + 10, 32, 32, B("#17201E"), 2);
            for (int i = 0; i < 3; i++) for (int k = 0; k < 2; k++) { double a = x + 52 + k * 20, b = y + 8 + i * 14; R(a, b, 4, 8, p.Pads); R(a + 4, b, 7, 8, B("#B9A788")); R(a + 11, b, 4, 8, p.Pads); }
        }

        void Add(string key, double x, double y, double w, double h, double labelX, double labelW, Action<Part, double, double> draw)
        {
            Part p = new Part { Key = key, Box = new Rect(x, y, w, h) };
            _parts[key] = p;
            draw(p, x, y);
            double ly = y < 160 ? 158 : 280;
            p.RingShape = new Rectangle { Width = w + 22, Height = h + 22, RadiusX = 7, RadiusY = 7, Stroke = p.Ring, StrokeThickness = 2.5, IsHitTestVisible = false };
            Canvas.SetLeft(p.RingShape, x - 11); Canvas.SetTop(p.RingShape, y - 11); _c.Children.Add(p.RingShape);

            p.Name = Silkscreen(Categories.Name(key), 15.5, FontWeights.SemiBold, new SolidColorBrush(Silk));
            p.Line1 = Silkscreen("", 13.5, FontWeights.Medium, B("#A9CBBF"));
            Rectangle led = new Rectangle { Width = 11, Height = 6, RadiusX = 1.5, RadiusY = 1.5, Fill = p.Led, Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            StackPanel head = new StackPanel { Orientation = Orientation.Horizontal }; head.Children.Add(led); head.Children.Add(p.Name);
            p.Line1.MaxWidth = labelW; p.Line1.HorizontalAlignment = HorizontalAlignment.Left;
            p.Label = new StackPanel { Opacity = 0.62 }; p.Label.Children.Add(head); p.Label.Children.Add(p.Line1);
            Canvas.SetLeft(p.Label, labelX); Canvas.SetTop(p.Label, ly); p.Label.IsHitTestVisible = false; _c.Children.Add(p.Label);

            p.Hit = new Button { Width = Math.Max(w, labelW) + 14, Height = ly + 40 - y + 10, Cursor = Cursors.Hand, FocusVisualStyle = null, Opacity = 1 };
            p.Hit.Template = HitTemplate; p.Hit.ToolTip = L.F("{0}: aygıtları göster", Categories.Name(key));
            AutomationProperties.SetName(p.Hit, Categories.Name(key));
            Canvas.SetLeft(p.Hit, x - 8); Canvas.SetTop(p.Hit, y - 6); _c.Children.Add(p.Hit);
            p.Hit.Click += delegate { if (Chosen != null) Chosen(key); };
        }
        static readonly ControlTemplate HitTemplate = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
            "<ControlTemplate TargetType=\"Button\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><Border x:Name=\"b\" CornerRadius=\"8\" Background=\"#00FFFFFF\" BorderThickness=\"2\" BorderBrush=\"Transparent\"/><ControlTemplate.Triggers><Trigger Property=\"IsMouseOver\" Value=\"True\"><Setter TargetName=\"b\" Property=\"Background\" Value=\"#12FFFFFF\"/></Trigger><Trigger Property=\"IsKeyboardFocused\" Value=\"True\"><Setter TargetName=\"b\" Property=\"BorderBrush\" Value=\"#FFE0B35A\"/></Trigger></ControlTemplate.Triggers></ControlTemplate>");

        static TextBlock Silkscreen(string s, double size, FontWeight w, Brush b)
        { return new TextBlock { Text = s, FontFamily = Res.Narrow, FontSize = size, FontWeight = w, Foreground = b, TextTrimming = TextTrimming.CharacterEllipsis }; }

        // ------------------------------------------------------------ durum

        public void Reset()
        {
            foreach (Part p in _parts.Values)
            {
                p.Lamp = Lamp.Off; Anim.Color(p.Pads, Dull, 300); Anim.Color(p.Led, Res.Rgb("#0A3029"), 300);
                Anim.To(p.Label, OpacityProperty, 0.62, 300); Anim.Color(p.Ring, Colors.Transparent, 200);
            }
        }
        public void SetModules(int n)
        {
            for (int i = 0; i < _memory.Count; i++) Anim.To(_memory[i], OpacityProperty, i < n ? 1 : 0, 300, i * 60);
        }
        public void Light(string key, Lamp lamp, string line, int delay)
        {
            Part p; if (!_parts.TryGetValue(key, out p)) return;
            p.Lamp = lamp; p.Line1.Text = line;
            Color c = lamp == Lamp.Fault ? Red : lamp == Lamp.Update ? Gold : lamp == Lamp.Ok ? Mint : Res.Rgb("#0A3029");
            Anim.Color(p.Pads, lamp == Lamp.Off ? Dull : Gold, 420, delay);
            Anim.Color(p.Led, c, 260, delay + 120);
            Anim.To(p.Label, OpacityProperty, lamp == Lamp.Off ? 0.62 : 1, 420, delay);
            Anim.Color(p.Ring, lamp == Lamp.Fault ? Red : Colors.Transparent, 300, delay + 160);
        }
        /// <summary>Üzerinde çalışılan parça altın çerçeveyle nefes alır.</summary>
        public void SetActive(string key)
        {
            if (key == _active) return;
            Part old; if (_parts.TryGetValue(_active, out old)) { old.RingShape.BeginAnimation(OpacityProperty, null); Anim.Color(old.Ring, old.Lamp == Lamp.Fault ? Red : Colors.Transparent, 200); }
            _active = key ?? "";
            Part p; if (!_parts.TryGetValue(_active, out p)) return;
            Anim.Color(p.Ring, Gold, 180);
            if (Anim.On) p.RingShape.BeginAnimation(OpacityProperty, new DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(620)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() });
        }
        public void SetBusy(bool on, bool sweep)
        {
            if (Anim.On && on && sweep)
            {
                _sweep.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(250)));
                _sweep.RenderTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-240, W + 10, TimeSpan.FromMilliseconds(1900)) { RepeatBehavior = RepeatBehavior.Forever });
            }
            else if (_sweep.Opacity > 0) Anim.To(_sweep, OpacityProperty, 0, 300, 0, delegate { _sweep.RenderTransform.BeginAnimation(TranslateTransform.XProperty, null); });
            if (on == _busy) return;
            _busy = on;
            for (int i = 0; i < _pulses.Count; i++)
            {
                Path q = _pulses[i];
                if (on && Anim.On)
                {
                    double len = 60; Rect b = q.Data.Bounds; len += (b.Width + b.Height) * 1.15;
                    q.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(300)));
                    q.BeginAnimation(Shape.StrokeDashOffsetProperty, new DoubleAnimation(12, -len / 2.4, TimeSpan.FromMilliseconds(900 + len * 2.2)) { RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(i * 170) });
                }
                else Anim.To(q, OpacityProperty, 0, 300, 0, delegate { q.BeginAnimation(Shape.StrokeDashOffsetProperty, null); });
            }
        }
    }
}
