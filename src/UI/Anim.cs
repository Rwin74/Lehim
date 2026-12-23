using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Lehim
{
    /// <summary>Arayüzdeki bütün geçişler buradan geçer. Windows'ta animasyonlar kapalıysa hepsi anında olur.</summary>
    static class Anim
    {
        public static bool On { get { return SystemParameters.ClientAreaAnimation; } }
        static readonly IEasingFunction Out = Freeze(new CubicEase { EasingMode = EasingMode.EaseOut });
        static IEasingFunction Freeze(CubicEase e) { e.Freeze(); return e; }

        public static void To(IAnimatable o, DependencyProperty p, double to, int ms, int delay = 0, Action done = null, double? from = null)
        {
            if (!On) ms = delay = 0;
            DoubleAnimation a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { BeginTime = TimeSpan.FromMilliseconds(delay), EasingFunction = Out };
            if (from.HasValue) a.From = from;
            if (done != null) a.Completed += delegate { done(); };
            o.BeginAnimation(p, a);
        }
        public static void Color(SolidColorBrush b, Color to, int ms, int delay = 0)
        {
            if (!On) ms = delay = 0;
            b.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(to, TimeSpan.FromMilliseconds(ms)) { BeginTime = TimeSpan.FromMilliseconds(delay) });
        }
        public static TranslateTransform Shift(UIElement e)
        {
            TranslateTransform t = e.RenderTransform as TranslateTransform;
            if (t == null || t.IsFrozen) { t = new TranslateTransform(); e.RenderTransform = t; }
            return t;
        }
        public static void FadeIn(UIElement e, int ms = 260, int delay = 0, double fromY = 8)
        {
            e.Visibility = Visibility.Visible;
            if (delay > 0) e.Opacity = 0;
            To(e, UIElement.OpacityProperty, 1, ms, delay, null, 0);
            if (fromY != 0) To(Shift(e), TranslateTransform.YProperty, 0, ms, delay, null, fromY);
        }
        public static void FadeOut(UIElement e, int ms, Action done)
        {
            To(e, UIElement.OpacityProperty, 0, ms, 0, delegate { e.Visibility = Visibility.Collapsed; if (done != null) done(); });
        }
        /// <summary>Bir metni eskisini söndürüp yenisini yakarak değiştirir.</summary>
        public static void Swap(TextBlock t, string text)
        {
            if (t.Text == text) return;
            if (t.Text.Length == 0 || !On) { t.Text = text; FadeIn(t, 260, 0, 0); return; }
            t.Tag = text;
            To(t, UIElement.OpacityProperty, 0, 110, 0, delegate { t.Text = (string)t.Tag; To(t, UIElement.OpacityProperty, 1, 240); });
        }
        /// <summary>Açılır bölüm: yüksekliği içeriğine göre yumuşakça büyür ya da kapanır.</summary>
        public static void Expand(FrameworkElement e, bool open)
        {
            if (open)
            {
                e.Visibility = Visibility.Visible;
                e.BeginAnimation(FrameworkElement.HeightProperty, null); e.Height = double.NaN;
                double w = ((FrameworkElement)e.Parent).ActualWidth;
                e.Measure(new Size(w > 0 ? w : 800, double.PositiveInfinity));
                double h = e.DesiredSize.Height;
                To(e, UIElement.OpacityProperty, 1, 240, 0, null, 0);
                To(e, FrameworkElement.HeightProperty, h, 220, 0, delegate { e.BeginAnimation(FrameworkElement.HeightProperty, null); e.Height = double.NaN; }, 0);
            }
            else
            {
                double h = e.ActualHeight;
                To(e, UIElement.OpacityProperty, 0, 140);
                To(e, FrameworkElement.HeightProperty, 0, 180, 0, delegate { e.Visibility = Visibility.Collapsed; e.BeginAnimation(FrameworkElement.HeightProperty, null); }, h);
            }
        }
    }

    static class Res
    {
        public static Stream Open(string name)
        {
            Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
            if (s == null) throw new InvalidOperationException("Kaynak yok: " + name);
            return s;
        }
        /// <summary>XAML içindeki [[metin]] parçaları seçili dile çevrilerek yüklenir.</summary>
        public static object Xaml(string name)
        {
            using (StreamReader r = new StreamReader(Open(name), System.Text.Encoding.UTF8))
                return XamlReader.Parse(System.Text.RegularExpressions.Regex.Replace(r.ReadToEnd(), @"\[\[(.+?)\]\]", m => System.Security.SecurityElement.Escape(L.T(m.Groups[1].Value))));
        }
        public static readonly FontFamily Font = new FontFamily(new Uri("pack://application:,,,/"), "./fonts/#Barlow, Segoe UI");
        public static readonly FontFamily Narrow = new FontFamily(new Uri("pack://application:,,,/"), "./fonts/#Barlow Semi Condensed, Segoe UI");
        public static T Get<T>(string key) { return (T)Application.Current.Resources[key]; }
        public static SolidColorBrush Brush(string key) { return Get<SolidColorBrush>(key); }
        public static Color Rgb(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
    }
}
