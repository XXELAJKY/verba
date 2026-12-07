using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace ViaVerba;

/// <summary>Uvodny banner pri spusteni (styl Via.Scripta): ikona, nazov, zvukova vlna, priebeh nacitania, verzia.</summary>
public class SplashWindow : Window
{
    private static readonly Brush Teal = new SolidColorBrush(Color.FromRgb(0x5B, 0xA9, 0xB7));
    private static readonly Brush Dim = new SolidColorBrush(Color.FromRgb(0x33, 0x47, 0x6A));
    private readonly TextBlock _status = new() { Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF5)), FontSize = 13 };
    private readonly TextBlock _pct = new() { Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF5)), FontSize = 13, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Border _fill = new() { Background = Teal, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
    private const double BarWidth = 380;

    public SplashWindow(string? licensedTo = null)
    {
        Width = 740; Height = 424; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen; ShowInTaskbar = true; Topmost = false;
        Title = "Via.Verba";
        Icon = new BitmapImage(new Uri("pack://application:,,,/Assets/ViaVerba.ico"));

        var card = new Border { Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x2A, 0x44)), CornerRadius = new CornerRadius(12), Margin = new Thickness(10), ClipToBounds = true };
        card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.35 };
        var root = new Canvas();

        // ikona a nazov
        var icon = new Image { Width = 84, Height = 84, Source = new BitmapImage(new Uri("pack://application:,,,/Assets/ViaVerba-256.png")) };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        Canvas.SetLeft(icon, 50); Canvas.SetTop(icon, 64); root.Children.Add(icon);
        var name = new TextBlock { FontSize = 46, FontWeight = FontWeights.Bold };
        name.Inlines.Add(new System.Windows.Documents.Run("Via") { Foreground = Brushes.White });
        name.Inlines.Add(new System.Windows.Documents.Run(".Verba") { Foreground = Teal });
        Canvas.SetLeft(name, 150); Canvas.SetTop(name, 66); root.Children.Add(name);
        var sub = new TextBlock { Text = "Diktovanie zvukových nahrávok", FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0xDC, 0xE4, 0xEE)) };
        Canvas.SetLeft(sub, 152); Canvas.SetTop(sub, 128); root.Children.Add(sub);

        // zvukova vlna s vetvami (NIS FONS, Na prepis, Hotove)
        var wave = new Canvas { Width = 380, Height = 240 };
        wave.Children.Add(Dot(18, 120, 11, Dim));
        wave.Children.Add(new Line { X1 = 29, Y1 = 120, X2 = 58, Y2 = 120, Stroke = Dim, StrokeThickness = 3 });
        int[] h = { 22, 34, 48, 30, 62, 44, 78, 56, 90, 40, 70, 52, 84, 36, 60, 28, 44, 20 };
        for (int i = 0; i < h.Length; i++)
        {
            var r = new Rectangle { Width = 6, Height = h[i], RadiusX = 3, RadiusY = 3, Fill = Teal, Opacity = 0.55 + 0.45 * h[i] / 90.0 };
            Canvas.SetLeft(r, 66 + i * 12); Canvas.SetTop(r, 120 - h[i] / 2.0); wave.Children.Add(r);
        }
        double ex = 66 + 17 * 12 + 6;
        wave.Children.Add(new Line { X1 = ex + 4, Y1 = 120, X2 = ex + 18, Y2 = 120, Stroke = Dim, StrokeThickness = 3 });
        wave.Children.Add(Dot(ex + 26, 120, 9, Teal));
        foreach (var y in new[] { 70.0, 120.0, 170.0 })
            wave.Children.Add(new Path { Stroke = Dim, StrokeThickness = 3, Data = Geometry.Parse(FormattableString.Invariant($"M{ex + 35},120 C{ex + 55},120 {ex + 50},{y} {ex + 72},{y}")) });
        var pills = new[] { Color.FromRgb(0x2F, 0x5D, 0x8A), Color.FromRgb(0x5B, 0xA9, 0xB7), Color.FromRgb(0x33, 0x47, 0x6A) };
        for (int i = 0; i < 3; i++)
        {
            var p = new Rectangle { Width = 60, Height = 16, RadiusX = 8, RadiusY = 8, Fill = new SolidColorBrush(pills[i]) };
            Canvas.SetLeft(p, ex + 76); Canvas.SetTop(p, 62 + i * 50); wave.Children.Add(p);
        }
        Canvas.SetLeft(wave, 720 - 380 + 28 - 20); Canvas.SetTop(wave, 84); root.Children.Add(wave);

        // priebeh
        var st = new Grid { Width = BarWidth };
        st.Children.Add(_status); st.Children.Add(_pct);
        Canvas.SetLeft(st, 50); Canvas.SetTop(st, 304); root.Children.Add(st);
        var bar = new Border { Width = BarWidth, Height = 4, Background = Dim, CornerRadius = new CornerRadius(2), Child = _fill };
        Canvas.SetLeft(bar, 50); Canvas.SetTop(bar, 326); root.Children.Add(bar);

        // pata
        var foot = new Grid { Width = 720 - 50 - 36 };
        foot.Children.Add(new TextBlock { Text = $"© 2026 VIAIMAGIA.COM, Claude & Gemini · Licencované pre: {(string.IsNullOrWhiteSpace(licensedTo) ? "[ORGANIZÁCIA]" : licensedTo)}", FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x9F, 0xB0, 0xC3)) });
        foot.Children.Add(new TextBlock { Text = "verzia " + AppVersion.Version, FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x9F, 0xB0, 0xC3)), HorizontalAlignment = HorizontalAlignment.Right });
        Canvas.SetLeft(foot, 50); Canvas.SetTop(foot, 368); root.Children.Add(foot);

        card.Child = root;
        Content = card;
        Report("Spúšťam…", 0);
    }

    private static Ellipse Dot(double cx, double cy, double r, Brush fill)
    {
        var e = new Ellipse { Width = r * 2, Height = r * 2, Fill = fill };
        Canvas.SetLeft(e, cx - r); Canvas.SetTop(e, cy - r);
        return e;
    }

    public void Report(string text, int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        _status.Text = text; _pct.Text = percent + " %";
        _fill.Width = BarWidth * percent / 100.0;
    }
}
