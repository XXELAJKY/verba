using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Shapes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ViaVerba.Models;

namespace ViaVerba;

/// <summary>Mini prehravac pocas diktovania: maly pruh vzdy navrchu. Ovladanie posiela do hlavneho okna.</summary>
public class MiniPlayerWindow : Window
{
    public event Action? Rew, Play, Fw, Rec, StopB, Finish, Expand, Output;
    public string? MicName { get; set; }
    public event Action<double>? SeekTo;   // klik na pas polohy (sekundy)
    private readonly Button _out;
    public event Action<FinishTarget>? TargetChanged;

    private readonly TextBlock _author = new() { Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF5)), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _state = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
    private readonly TextBlock _time = new() { FontFamily = new FontFamily("Consolas"), FontWeight = FontWeights.SemiBold, FontSize = 15, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly TextBlock _len = new() { FontSize = 11, Foreground = Brushes.Gray, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly ProgressBar _level = new() { Height = 10, Maximum = 100, BorderThickness = new Thickness(0), Margin = new Thickness(10, 0, 10, 6) };
    private readonly Button _play, _rec, _fin;
    private readonly TextBlock _finTo = new() { FontSize = 10.5, Opacity = 0.85, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Button _segFons, _segPrepis, _segDone;
    private const double TrackW = 640;
    private readonly Canvas _track = new() { Width = TrackW, Height = 22, Margin = new Thickness(10, 0, 10, 4), HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.Transparent, Cursor = Cursors.Hand };
    private readonly Rectangle _trkBg, _trkFill, _trkPos;
    private double _trackScale;

    /// <summary>Zatvorit smie len hlavne okno; inak (Alt+F4, panel uloh) sa mini len rozbali do celeho okna.</summary>
    public bool AllowClose { get; set; }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!AllowClose) { e.Cancel = true; Expand?.Invoke(); return; }
        base.OnClosing(e);
    }

    public MiniPlayerWindow()
    {
        Title = "Via.Verba · diktovanie";
        Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/ViaVerba.ico"));
        Topmost = true; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = true;
        SizeToContent = SizeToContent.WidthAndHeight; Background = Brushes.Transparent; AllowsTransparency = true;

        var root = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(10), BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1), Margin = new Thickness(10) };
        root.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.3 };
        var sp = new StackPanel { Width = 660 };

        // lista (tahanie)
        var head = new DockPanel { Background = (Brush)FindResource("Navy"), Height = 30, LastChildFill = false };
        var headBorder = new Border { CornerRadius = new CornerRadius(10, 10, 0, 0), Background = (Brush)FindResource("Navy"), Child = head };
        var logo = new System.Windows.Controls.Image { Width = 18, Height = 18, Margin = new Thickness(8, 0, 6, 0), Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/ViaVerba-64.png")) };
        head.Children.Add(logo);
        head.Children.Add(new TextBlock { Text = "Via.Verba", Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(_author);
        var expand = new Button { Content = "⤢ Celé okno", ToolTip = "Prepnúť do hlavného okna (diktát zostáva otvorený). Späť: ⤡ Mini prehrávač v hlavičke okna.", Style = (Style)FindResource("NavBtn"), Margin = new Thickness(0, 0, 6, 0) };
        expand.Click += (_, _) => Expand?.Invoke();
        DockPanel.SetDock(expand, Dock.Right); DockPanel.SetDock(_state, Dock.Right);
        head.Children.Add(expand); head.Children.Add(_state);
        headBorder.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        sp.Children.Add(headBorder);

        // tlacidla
        var row = new DockPanel { Margin = new Thickness(10, 8, 10, 8) };
        var times = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        times.Children.Add(_time); times.Children.Add(_len);
        DockPanel.SetDock(times, Dock.Right); row.Children.Add(times);
        var btns = new StackPanel { Orientation = Orientation.Horizontal };
        Button Round(string t, string tip, Action a, Brush? bg = null)
        {
            var b = new Button { Content = t, ToolTip = tip, Style = (Style)FindResource("RoundBtn"), Margin = new Thickness(0, 0, 4, 0) };
            if (bg != null) { b.Background = bg; b.Foreground = Brushes.White; }
            b.Click += (_, _) => a(); btns.Children.Add(b); return b;
        }
        Round("◀◀", "Pretočiť späť", () => Rew?.Invoke());
        _play = Round("▶", "Prehrať / pauza", () => Play?.Invoke(), (Brush)FindResource("Brand"));
        Round("▶▶", "Pretočiť vpred", () => Fw?.Invoke());
        _rec = Round("●", "Nahrávať od pozície", () => Rec?.Invoke(), (Brush)FindResource("Rec"));
        Round("■", "Stop: diktát zostáva otvorený", () => StopB?.Invoke());
        var fin = _fin = Pill("Ukončiť diktát", _finTo, new SolidColorBrush(Color.FromRgb(0x1F, 0x23, 0x28)), "Ukončiť diktát: uloží diktát do zvoleného cieľa a prepne na veľké okno (Ctrl+Alt+F3)");
        fin.Margin = new Thickness(8, 0, 0, 0); fin.Click += (_, _) => Finish?.Invoke(); btns.Children.Add(fin);
        row.Children.Add(btns);
        sp.Children.Add(row);

        // ulozit do
        var seg = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 10, 8) };
        seg.Children.Add(new TextBlock { Text = "Uložiť do", Foreground = (Brush)FindResource("Mut"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        var segBox = new StackPanel { Orientation = Orientation.Horizontal };
        _segFons = Seg("NIS FONS", FinishTarget.Fons, segBox); _segPrepis = Seg("Na prepis", FinishTarget.Prepis, segBox); _segDone = Seg("Hotové", FinishTarget.Finished, segBox);
        seg.Children.Add(new Border { BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(2), Child = segBox });
        _out = new Button { Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line"), Margin = new Thickness(14, 0, 0, 0), ToolTip = "Kde sa prehráva zvuk: diktafón alebo reproduktory počítača" };
        _out.Click += (_, _) => Output?.Invoke();
        seg.Children.Add(_out);
        sp.Children.Add(seg);

        _live = new Border { Background = new SolidColorBrush(Color.FromRgb(0xF4, 0xF0, 0xFD)), BorderBrush = new SolidColorBrush(Color.FromRgb(0xD9, 0xCF, 0xF6)), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Margin = new Thickness(10, 0, 10, 8), Padding = new Thickness(8, 5, 8, 5), Visibility = Visibility.Collapsed, Child = _liveText };
        _liveText.TextWrapping = TextWrapping.Wrap; _liveText.MaxHeight = 60; _liveText.FontSize = 12;
        sp.Children.Add(_live);

        // pas polohy v nahravke: zelena = uz nahrane, cerveny kurzor = kde som, oranzove ciarky = znacky; klik = skok (mimo nahravania)
        _trkBg = new Rectangle { Width = TrackW, Height = 16, Fill = (Brush)FindResource("BrandSoft"), RadiusX = 3, RadiusY = 3 };
        _trkFill = new Rectangle { Width = 0, Height = 16, Fill = new SolidColorBrush(Color.FromRgb(0xBF, 0xE3, 0xCE)), RadiusX = 3, RadiusY = 3 };
        _trkPos = new Rectangle { Width = 3, Height = 20, Fill = (Brush)FindResource("Rec"), RadiusX = 1, RadiusY = 1 };
        _track.Children.Add(_trkBg); _track.Children.Add(_trkFill); _track.Children.Add(_trkPos);
        Canvas.SetTop(_trkBg, 2); Canvas.SetTop(_trkFill, 2); Canvas.SetTop(_trkPos, 0);
        _track.MouseLeftButtonDown += (_, e) => { if (_trackScale > 0) SeekTo?.Invoke(Math.Clamp(e.GetPosition(_track).X / TrackW, 0, 1) * _trackScale); };
        sp.Children.Add(_track);
        _level.Foreground = (Brush)FindResource("Ok"); _level.Background = (Brush)FindResource("BrandSoft");
        sp.Children.Add(_level);
        sp.Children.Add(new TextBlock { Text = "Vždy navrchu · tlačidlá mikrofónu a Ctrl+Alt+F1–F5 fungujú aj tu · ťahajte za lištu", FontSize = 11, Foreground = (Brush)FindResource("Mut"), Margin = new Thickness(10, 0, 10, 8) });

        root.Child = sp;
        Content = root;
    }

    private Button Pill(string title, TextBlock sub, Brush bg, string tip)
    {
        var st = new StackPanel();
        st.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
        st.Children.Add(sub);
        return new Button { Content = st, Style = (Style)FindResource("PillBtn"), Background = bg, ToolTip = tip };
    }

    private Button Seg(string text, FinishTarget t, Panel host)
    {
        var b = new Button { Content = text, Style = (Style)FindResource("SegBtn"), Tag = t };
        b.Click += (_, _) => TargetChanged?.Invoke(t);
        host.Children.Add(b); return b;
    }

    private readonly Border _live;
    private readonly TextBlock _liveText = new();

    /// <summary>Živý prepis v mini prehrávači (null = skryť). Ukazuje koniec textu.</summary>
    public void SetLive(string? finalText, string? partial)
    {
        if (finalText == null && partial == null) { _live.Visibility = Visibility.Collapsed; return; }
        _live.Visibility = Visibility.Visible;
        var f = finalText ?? ""; if (f.Length > 180) f = "…" + f[^180..];
        _liveText.Inlines.Clear();
        _liveText.Inlines.Add(new System.Windows.Documents.Run("✨ ") { Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x4F, 0xBB)) });
        _liveText.Inlines.Add(new System.Windows.Documents.Run(f));
        if (!string.IsNullOrEmpty(partial)) _liveText.Inlines.Add(new System.Windows.Documents.Run(" " + partial) { Foreground = (Brush)FindResource("Mut") });
    }

    private string? _note; private DateTime _noteUntil;
    /// <summary>Kratka sprava v liste (napr. kam sa diktat ulozil).</summary>
    public void Note(string text) { _note = text; _noteUntil = DateTime.Now.AddSeconds(4); }

    public void Sync(string author, TimeSpan pos, TimeSpan len, double level, bool recording, bool playing, FinishTarget target, bool fonsEnabled, string targetLabel,
        bool hasSession, bool canDone, string? selected, bool dictaphone, IReadOnlyList<int> marks)
    {
        _out.Content = dictaphone ? "🎙 Diktafón" : "🔈 Reproduktory";
        _author.Text = "· " + author + (!hasSession && selected != null ? "  ·  " + selected : "") + (hasSession && !string.IsNullOrEmpty(MicName) ? "  ·  🎙 " + MicName : "");
        _state.Text = recording ? "● Nahrávam" : playing ? "▶ Prehrávam" : hasSession ? (len <= TimeSpan.Zero ? "Pripravené: stlačte ●" : "■ Zastavené") : "Pripravené";
        _state.Foreground = new SolidColorBrush(recording ? Color.FromRgb(0xFF, 0x9B, 0x94) : Color.FromRgb(0x8F, 0xD3, 0xB0));
        if (_note != null && DateTime.Now < _noteUntil && !hasSession) _state.Text = _note;
        _time.Text = Fmt(pos); _len.Text = "dĺžka " + Fmt(len);
        _level.Value = Math.Min(100, level * 120.0);
        // pas polohy: mierka aspon 60 s, potom podla dlzky; kurzor = aktualna pozicia
        double lenS = Math.Max(0, len.TotalSeconds), posS = Math.Clamp(pos.TotalSeconds, 0, Math.Max(lenS, 0));
        _trackScale = Math.Max(60, lenS);
        _trkFill.Width = Math.Clamp(lenS / _trackScale * TrackW, 0, TrackW);
        Canvas.SetLeft(_trkPos, Math.Clamp(posS / _trackScale * TrackW - 1.5, 0, TrackW - 3));
        _trkPos.Visibility = hasSession || playing || lenS > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var o in _track.Children.OfType<Rectangle>().Where(r => (string?)r.Tag == "mark").ToList()) _track.Children.Remove(o);
        foreach (var m in marks)
        {
            var r = new Rectangle { Tag = "mark", Width = 2, Height = 16, Fill = new SolidColorBrush(Color.FromRgb(0xE0, 0x8A, 0x1E)), IsHitTestVisible = false };
            Canvas.SetLeft(r, Math.Clamp(m / _trackScale * TrackW - 1, 0, TrackW - 2)); Canvas.SetTop(r, 2); _track.Children.Add(r);
        }
        _play.Content = playing ? "❚❚" : "▶";
        _rec.IsEnabled = !recording;
        _rec.ToolTip = hasSession ? "Nahrávať od pozície" : "Nový diktát";
        _fin.IsEnabled = hasSession;
        _fin.ToolTip = "Ukončiť diktát: uloží diktát a prepne na veľké okno (Ctrl+Alt+F3)";
        _finTo.Text = targetLabel;
        _segFons.Visibility = fonsEnabled ? Visibility.Visible : Visibility.Collapsed;
        foreach (var b in new[] { _segFons, _segPrepis, _segDone })
        {
            bool sel = (FinishTarget)b.Tag == target;
            b.Background = sel ? (b == _segFons ? new SolidColorBrush(Color.FromRgb(0x2F, 0x5D, 0x8A)) : (Brush)FindResource("Brand")) : Brushes.Transparent;
            b.Foreground = sel ? Brushes.White : (Brush)FindResource("Mut");
        }
    }

    private static string Fmt(TimeSpan ts) { if (ts < TimeSpan.Zero) ts = TimeSpan.Zero; return $"{(int)ts.TotalHours:00}:{ts.Minutes:00}:{ts.Seconds:00}"; }
}
