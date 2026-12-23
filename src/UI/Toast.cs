using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Lehim
{
    /// <summary>Açılış denetiminin sağ alttaki kısa haberi. Üzerine gelinirse beklemeye alınır.</summary>
    sealed class Toast : Window
    {
        public Toast(string title, string text, Action open)
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; Width = 404; SizeToContent = SizeToContent.Height; FontFamily = Res.Font; UseLayoutRounding = true;
            Border b = new Border { Background = Res.Brush("Maske"), CornerRadius = new CornerRadius(10), Margin = new Thickness(12), Padding = new Thickness(20, 16, 20, 18), Opacity = 0 };
            StackPanel s = new StackPanel();
            TextBlock h = new TextBlock { Text = title, Style = Res.Get<Style>("AltBaslik"), Foreground = Brushes.White }; s.Children.Add(h);
            TextBlock t = new TextBlock { Text = text, Style = Res.Get<Style>("Soluk"), Foreground = new SolidColorBrush(Res.Rgb("#C9DED6")), Margin = new Thickness(0, 2, 0, 12) }; s.Children.Add(t);
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };
            Button a = new Button { Content = L.T("Lehim'i aç"), Style = Res.Get<Style>("Baglanti"), Foreground = Res.Brush("Altin") }; a.Click += delegate { open(); Leave(b); };
            Button c = new Button { Content = L.T("Kapat"), Style = Res.Get<Style>("Baglanti"), Foreground = Brushes.White, Margin = new Thickness(24, 0, 0, 0) }; c.Click += delegate { Leave(b); };
            row.Children.Add(a); row.Children.Add(c); s.Children.Add(row); b.Child = s; Content = b;
            DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(14) }; timer.Tick += delegate { timer.Stop(); Leave(b); };
            MouseEnter += delegate { timer.Stop(); }; MouseLeave += delegate { timer.Start(); };
            Loaded += delegate
            {
                Rect w = SystemParameters.WorkArea; Left = w.Right - ActualWidth - 6; Top = w.Bottom - ActualHeight - 6;
                Anim.FadeIn(b, 340, 60, 26); timer.Start();
            };
        }
        bool _leaving;
        void Leave(Border b)
        {
            if (_leaving) return; _leaving = true;
            Anim.To(Anim.Shift(b), TranslateTransform.XProperty, 40, 220);
            Anim.FadeOut(b, 220, Close);
        }
    }
}
