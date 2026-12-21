using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using ViaVerba.Audio;
using ViaVerba.Hid;
using ViaVerba.Import;
using ViaVerba.Models;
using ViaVerba.Services;

namespace ViaVerba;

public class FolderNode : INotifyPropertyChanged
{
    private int _count; private bool _expanded, _selected, _highlight, _visible = true;
    public string Key { get; init; } = "";
    public string Dir { get; init; } = "";
    public string Title { get; init; } = "";
    public string Icon { get; init; } = "📁";
    public bool IsRoot { get; init; } = true;
    public ObservableCollection<FolderNode> Children { get; } = new();
    public FontWeight Weight => IsRoot ? FontWeights.SemiBold : FontWeights.Normal;
    public Brush TitleBrush => Key == "work" ? new SolidColorBrush(Color.FromRgb(0xC6, 0x28, 0x28)) : new SolidColorBrush(Color.FromRgb(0x1F, 0x2D, 0x3A));
    public int Count { get => _count; set { _count = value; On(nameof(Count)); } }
    public bool IsExpanded { get => _expanded; set { _expanded = value; On(nameof(IsExpanded)); } }
    public bool IsSelected { get => _selected; set { _selected = value; On(nameof(IsSelected)); } }
    public bool Highlight { get => _highlight; set { _highlight = value; On(nameof(Highlight)); } }
    public bool Visible { get => _visible; set { _visible = value; On(nameof(Visible)); On(nameof(Visibility)); } }
    public Visibility Visibility => _visible ? Visibility.Visible : Visibility.Collapsed;
    public event PropertyChangedEventHandler? PropertyChanged;
    private void On(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

public partial class MainWindow : Window
{
    private readonly SettingsService _settingsService = new();
    private readonly DictationStorageService _storage;
    private readonly AudioEngineService _audio = new();
    private readonly GlobalHotkeyService _hotkeys = new();
    private readonly HidMultiListener _hid = new();
    private HidButtonMapper? _mapper;
    private readonly DispatcherTimer _timer = new();
    private readonly ObservableCollection<DictationItem> _items = new();
    private readonly ObservableCollection<FolderNode> _tree = new();
    private FolderNode? _node;
    private string _folderKey => _node?.Key ?? "folderA";
    private readonly DispatcherTimer _maintTimer = new() { Interval = TimeSpan.FromHours(1) };
    private Point? _dragStart;
    private DictationItem? _recording;
    private bool _ready, _binding, _dragging;
    private readonly IDssConverter? _dss = DssConverterLocator.Find(AppContext.BaseDirectory);

    private AppSettings S => _settingsService.Current;

    public MainWindow()
    {
        _storage = new DictationStorageService(_settingsService);
        InitializeComponent();
        DgList.ItemsSource = _items;

        TvFolders.ItemsSource = _tree;
        _audio.StateChanged += () => Dispatcher.Invoke(UpdateTransportUi);
        _audio.PlaybackCompleted += () => Dispatcher.Invoke(() => { SldTimeline.Value = 0; Msg("Prehrávanie dokončené."); });

        _timer.Interval = TimeSpan.FromMilliseconds(100);
        _timer.Tick += Timer_Tick;
        _timer.Start();

        SourceInitialized += (_, _) => { _hotkeys.Register(this); _hotkeys.HotkeyPressed += id => Dispatcher.Invoke(() => HandleHotkey(id)); };
        Closing += MainWindow_Closing;
        _maintTimer.Tick += (_, _) => RunMaintenance(false);
        _maintTimer.Start();

        _ready = true;
        InitUpdates();
        TxtAuthor.Text = S.DefaultAuthor;
        TxtVersion.Text = AppVersion.Display;
        Title = $"Via.Verba {AppVersion.Pretty}";
        UpdateOutButton();
        BuildTree();
        bool recovered = RecoverUnfinished();
        SelectNode(recovered ? "work" : "folderA");
        RunMaintenance(true);
        StartHid();
        StartPedal();
        InitAi();
        UpdateTransportUi();
    }

    // ---------- pomocne ----------
    private static string Fmt(TimeSpan ts) { if (ts < TimeSpan.Zero) ts = TimeSpan.Zero; return $"{(int)ts.TotalHours:00}:{ts.Minutes:00}:{ts.Seconds:00}"; }
    private void Msg(string text) => TxtStMsg.Text = text;
    private DictationItem? Selected => DgList.SelectedItem as DictationItem;
    /// <summary>Oznacene (zaskrtnute) diktaty; ak nie je zaskrtnute nic, vybrane riadky.</summary>
    private List<DictationItem> SelectedMany()
    {
        var chk = _items.Where(i => i.IsSelected).ToList();
        return chk.Count > 0 ? chk : DgList.SelectedItems.Cast<DictationItem>().ToList();
    }

    private void ChkAll_Click(object s, RoutedEventArgs e)
    {
        bool on = ChkAll.IsChecked == true;
        foreach (var it in _items) it.IsSelected = on;
        UpdateCheckInfo();
    }

    private void ChkRow_Click(object s, RoutedEventArgs e) => UpdateCheckInfo();

    private void UpdateCheckInfo()
    {
        int n = _items.Count(i => i.IsSelected);
        ChkAll.IsChecked = _items.Count > 0 && n == _items.Count ? true : n == 0 ? false : null;
        TxtStCount.Text = "Diktátov: " + _items.Count + (n > 0 ? $" · označených: {n}" : "");
    }
    private bool IsRecording => _audio.HasSession;

    // ---------- strom priecinkov ----------
    private static readonly (string Key, string Title, string Icon)[] Roots =
    {
        ("work", "Rozpracované", "●"), ("folderA", "Priečinok A", "📁"), ("folderB", "Priečinok B", "📁"),
        ("prepis", "Na prepis", "📁"), ("finished", "Hotové", "✓"), ("archive", "Archív", "🗄"), ("trash", "Kôš", "🗑"), ("fons", "NIS FONS Enterprise", "🏥")
    };

    private void BuildTree()
    {
        var expanded = _tree.SelectMany(r => new[] { r }.Concat(r.Children)).Where(n => n.IsExpanded).Select(n => n.Key).ToHashSet();
        var selKey = _node?.Key; var selDir = _node?.Dir;
        _tree.Clear();
        var rolePaths = AppSettings.FolderKeys.Select(k => FolderValidation.Norm(S.PathOf(k))).ToHashSet();
        foreach (var (key, title, icon) in Roots)
        {
            var dir = S.PathOf(key);
            var n = new FolderNode { Key = key, Dir = dir, Title = title, Icon = icon, IsExpanded = expanded.Contains(key) };
            if (key is not ("work" or "trash" or "fons"))
            {
                try
                {
                    if (Directory.Exists(dir))
                        foreach (var sub in Directory.GetDirectories(dir).OrderBy(x => x))
                        {
                            var name = System.IO.Path.GetFileName(sub);
                            if (name.StartsWith('_') || name.StartsWith('.') || rolePaths.Contains(FolderValidation.Norm(sub))) continue;
                            n.Children.Add(new FolderNode { Key = key, Dir = sub, Title = name, Icon = "", IsRoot = false });
                        }
                }
                catch { }
            }
            if (key == "prepis" && _ai != null) { AddPrepisStages(n); n.IsExpanded = expanded.Contains(key) || expanded.Count == 0; }
            _tree.Add(n);
        }
        RefreshCounts();
        if (selKey != null) SelectNode(selKey, selDir);
    }

    private void RefreshCounts()
    {
        foreach (var r in _tree)
        {
            if (IsAiNode(r)) continue;
            r.Count = _storage.Count(r.Dir, r.Key == "archive");
            foreach (var c in r.Children) if (!IsAiNode(c)) c.Count = _storage.Count(c.Dir, r.Key == "archive");
            if (r.Key == "work") r.Visible = IsRecording || r.Count > 0;
            if (r.Key == "fons") r.Visible = S.FonsEnabled;
        }
        var fv = S.FonsEnabled ? Visibility.Visible : Visibility.Collapsed;
        SegFons.Visibility = fv; MiFons.Visibility = fv;
        UpdateFinishButton();
        TxtStAuthor.Text = "Autor: " + S.DefaultAuthor;
        UpdateAiNodeCounts();

    }

    private string FinishKey => S.EffectiveFinishTarget switch { FinishTarget.Fons => "fons", FinishTarget.Prepis => "prepis", _ => "finished" };

    private void UpdateFinishButton()
    {
        var t = S.EffectiveFinishTarget;
        var label = t switch { FinishTarget.Fons => "→ NIS FONS", FinishTarget.Prepis => "→ Na prepis", _ => "→ Hotové" };
        TxtFinishTo.Text = label;
        var on = (Brush)FindResource("Brand");
        foreach (var b in new[] { SegFons, SegPrepis, SegDone })
        {
            bool sel = (string)b.Tag == t.ToString();
            b.Background = sel ? (b == SegFons ? new SolidColorBrush(Color.FromRgb(0x2F, 0x5D, 0x8A)) : on) : Brushes.Transparent;
            b.Foreground = sel ? Brushes.White : (Brush)FindResource("Mut");
        }
    }

    private void Seg_Click(object s, RoutedEventArgs e)
    {
        if (s is not Button b || !Enum.TryParse<FinishTarget>((string)b.Tag, out var t)) return;
        SetTarget(t);
    }

    private void SetTarget(FinishTarget t)
    {
        S.FinishTarget = t; _settingsService.Save(S); UpdateFinishButton(); SyncMini();
        Msg(t switch { FinishTarget.Fons => "Ukončený diktát pôjde do NIS FONS (záloha do Archívu).", FinishTarget.Prepis => "Ukončený diktát pôjde Na prepis.", _ => "Ukončený diktát pôjde do Hotových." });
    }

    private void TreeMore_Click(object s, RoutedEventArgs e)
    {
        if (TvFolders.ContextMenu is { } m && s is Button b) { m.PlacementTarget = b; m.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; m.IsOpen = true; }
    }

    private void MenuOptions0_Click(object s, RoutedEventArgs e) => OpenOptions(0);
    // ---------- mini prehravac ----------
    private MiniPlayerWindow? _mini;
    private bool _closing;

    private void ShowMini()
    {
        if (_mini == null)
        {
            _mini = new MiniPlayerWindow();
            var rs = new RoutedEventArgs();
            _mini.Rew += () => BtnRew_Click(this, rs);
            _mini.Fw += () => BtnFw_Click(this, rs);
            _mini.Play += () => BtnPlay_Click(this, rs);
            _mini.Rec += () => BtnRec_Click(this, rs);
            _mini.StopB += () => BtnStopB_Click(this, rs);
            _mini.Finish += () => FinishDictation(openMain: true);
            _mini.Expand += () => HideMini();
            _mini.SeekTo += sec => { if (_audio.Mode != EngineMode.Recording) _audio.SeekAbsolute(TimeSpan.FromSeconds(sec)); };
            _mini.TargetChanged += t => SetTarget(t);
            _mini.Output += () => ToggleOutput();
            _mini.Loaded += (_, _) =>
            {
                var wa = SystemParameters.WorkArea;
                _mini.Left = S.MiniLeft is double l ? Math.Clamp(l, wa.Left, wa.Right - 120) : wa.Left + (wa.Width - _mini.ActualWidth) / 2;
                _mini.Top = S.MiniTop is double t ? Math.Clamp(t, wa.Top, wa.Bottom - 60) : wa.Top + 20;
            };
            SyncMini();
            _mini.Show();
        }
        Hide();
        _mini.Activate();
    }

    /// <summary>Zavrie mini prehravac a ukaze cele okno.</summary>
    private void HideMini()
    {
        if (_mini != null)
        {
            if (!double.IsNaN(_mini.Left) && !double.IsNaN(_mini.Top)) { S.MiniLeft = _mini.Left; S.MiniTop = _mini.Top; try { _settingsService.Save(S); } catch { } }
            _mini.AllowClose = true; _mini.Close(); _mini = null;
        }
        if (_closing) return;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void SyncMini()
    {
        if (_mini == null) return;
        var len = IsRecording ? _audio.TotalDuration : _audio.Mode is EngineMode.Playing or EngineMode.PausedPlaying ? _audio.TotalDuration : TimeSpan.FromSeconds(Selected?.DurationSeconds ?? 0);
        _mini.MicName = _micInUse;
        _mini.Sync(S.DefaultAuthor, _audio.CurrentPosition, len, _audio.CurrentLevel,
            _audio.Mode == EngineMode.Recording, _audio.Mode == EngineMode.Playing, S.EffectiveFinishTarget, S.FonsEnabled, TxtFinishTo.Text,
            IsRecording, !IsRecording && Selected != null && _folderKey is not ("work" or "archive" or "trash" or "fons"), Selected?.FileName, S.PlaybackOnDictaphone,
            (IsRecording ? _recording?.IndexMarkersSec : Selected?.IndexMarkersSec) ?? new List<int>());
    }

    private void BtnMini_Click(object s, RoutedEventArgs e) => ShowMini();

    private void Window_PreviewKeyDown(object s, KeyEventArgs e)
    {
        if (PedalKey(e, true)) return;
        if (Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.F5 && !_prepisTab) { LoadFolder(Selected?.FullWavPath); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.Delete && DgList.IsKeyboardFocusWithin) { BtnDelete_Click(this, new RoutedEventArgs()); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.I && !_prepisTab) { MenuImport_Click(this, new RoutedEventArgs()); e.Handled = true; }
    }

    private void Window_PreviewKeyUp(object s, KeyEventArgs e) => PedalKey(e, false);

    /// <summary>Klávesy namiesto pedála (predvolene F9 späť, F10 prehrať, F11 dopredu); držanie klávesu = držanie pedála.</summary>
    private bool PedalKey(KeyEventArgs e, bool down)
    {
        if (Keyboard.Modifiers != ModifierKeys.None) return false;
        var name = (e.Key == Key.System ? e.SystemKey : e.Key).ToString();
        var p = S.Pedal;
        PedalAction? a = name == p.KeyPlay ? PedalAction.Play : name == p.KeyRewind ? PedalAction.Rewind : name == p.KeyForward ? PedalAction.FastForward : null;
        if (a == null || name.Length == 0) return false;
        e.Handled = true;
        if (down && e.IsRepeat) return true;   // automatické opakovanie klávesu sa ignoruje
        OnPedal(a.Value, down);
        return true;
    }

    // ---------- pedal ----------
    private readonly PedalService _pedal = new();

    private void StartPedal()
    {
        _pedal.Pedal -= OnPedalHid; _pedal.Pedal += OnPedalHid;
        _pedal.Error -= OnPedalError; _pedal.Error += OnPedalError;
        if (_pedal.Start(S.Pedal)) Msg("Pedál pripojený: " + _pedal.Device?.Name);
        else if (S.Pedal.Enabled && S.Pedal.IsConfigured) Msg("Pedál sa nenašiel (Nastavenia → Zariadenie → Pedál).");
    }

    private void OnPedalHid(PedalAction a, bool pressed) => Dispatcher.BeginInvoke(() => OnPedal(a, pressed));
    private void OnPedalError(string m) => Dispatcher.BeginInvoke(() => Msg("Pedál: " + m));

    /// <summary>Pedál v karte Prepis ovláda prehrávanie prepisu, v Diktovaní prehrávanie diktátu.</summary>
    private void OnPedal(PedalAction a, bool pressed)
    {
        var cmd = PedalLogic.Translate(a, pressed, S.Pedal.HoldToPlay);
        if (cmd == null) return;
        if (_prepisTab) { Prepis.Pedal(cmd.Value); return; }
        if (_audio.Mode == EngineMode.Recording) return;   // počas nahrávania pedál nič nerobí
        var rs = new RoutedEventArgs();
        switch (cmd.Value)
        {
            case PlayerCommand.Play: if (_audio.Mode != EngineMode.Playing) BtnPlay_Click(this, rs); break;
            case PlayerCommand.Pause:
                if (_audio.Mode == EngineMode.Playing) { _audio.Pause(); if (S.Pedal.BackOnPauseSeconds > 0) _audio.SeekRelative(-S.Pedal.BackOnPauseSeconds); }
                break;
            case PlayerCommand.Toggle: BtnPlay_Click(this, rs); break;
            case PlayerCommand.Back: _audio.SeekRelative(-S.Pedal.SeekSeconds); break;
            case PlayerCommand.Forward: _audio.SeekRelative(S.Pedal.SeekSeconds); break;
        }
    }

    // ---------- NIS STAPRO FONS Enterprise ----------
    private void BtnFons_Click(object s, RoutedEventArgs e)
    {
        if (!S.FonsEnabled) { Msg("Integrácia s NIS FONS je vypnutá: Nastavenia → Integrácie."); return; }
        var list = SelectedMany(); if (list.Count == 0) { Msg("Najprv vyberte diktát."); return; }
        if (IsRecording || _folderKey is "work" or "fons") { Msg(_folderKey == "fons" ? "Diktát už je v NIS FONS." : "Najprv ukončite diktát."); return; }
        SendToFons(list);
    }

    private void SendToFons(List<DictationItem> list)
    {
        _audio.StopAll();
        int ok = 0; var errs = new List<string>();
        foreach (var it in list)
        {
            try { _storage.SendToFons(it); ok++; }
            catch (Exception ex) { errs.Add($"{it.FileName}: {ex.Message}"); }
        }
        LoadFolder(); Flash("fons");
        Msg($"Odoslané do NIS FONS: {ok} (záloha v Archíve)");
        if (errs.Count > 0) MessageBox.Show(this, "Do NIS FONS sa nepodarilo poslať:\n" + string.Join("\n", errs), "NIS FONS", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private FolderNode? FindNode(string key, string? dir = null)
    {
        foreach (var r in _tree)
        {
            if (r.Key != key) continue;
            if (dir == null || FolderValidation.Norm(dir) == FolderValidation.Norm(r.Dir)) return r;
            var c = r.Children.FirstOrDefault(x => FolderValidation.Norm(x.Dir) == FolderValidation.Norm(dir));
            if (c != null) { r.IsExpanded = true; return c; }
            return r;
        }
        return null;
    }

    private void SelectNode(string key, string? dir = null)
    {
        var n = FindNode(key, dir); if (n == null) return;
        if (n.Key == "work") n.Visible = true;
        if (_node == n) { LoadFolder(); return; }
        n.IsSelected = true;   // vyvola TvFolders_SelectedItemChanged
        if (_node != n) { _node = n; LoadFolder(); }
    }

    private void Flash(string key, string? dir = null)
    {
        var n = FindNode(key, dir); if (n == null) return;
        n.Highlight = true;
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.8) };
        t.Tick += (_, _) => { n.Highlight = false; t.Stop(); };
        t.Start();
    }

    private string TitleOf(string key) => Roots.FirstOrDefault(r => r.Key == key).Title?.Replace(" ↗", "") ?? key;

    private void TvFolders_SelectedItemChanged(object s, RoutedPropertyChangedEventArgs<object> e)
    {
        if (!_ready || e.NewValue is not FolderNode n || n == _node) return;
        if (IsAiNode(n)) { OpenAiNode(n); return; }
        if (IsRecording && n.Key != "work")
        {
            Msg("Najprv ukončite diktát (■ Ukončiť diktát) alebo ho pozastavte a ukončite.");
            var w = FindNode("work");
            Dispatcher.BeginInvoke(() => { if (w != null) w.IsSelected = true; });
            return;
        }
        if (!IsRecording) _audio.StopAll();
        _node = n; LoadFolder();
    }

    private void TvFolders_PreviewMouseRightButtonDown(object s, MouseButtonEventArgs e)
    {
        if (NodeFrom(e.OriginalSource) is { } n && !IsRecording && !IsAiNode(n)) n.IsSelected = true;
    }

    private static FolderNode? NodeFrom(object src)
    {
        var d = src as DependencyObject;
        while (d != null && d is not TreeViewItem) d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return (d as TreeViewItem)?.DataContext as FolderNode;
    }

    private void TreeOpen_Click(object s, RoutedEventArgs e)
    {
        var dir = _node?.Dir; if (dir == null) return;
        Directory.CreateDirectory(dir);
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true }); } catch (Exception ex) { Msg(ex.Message); }
    }

    private void ItemOpenLocation_Click(object s, RoutedEventArgs e)
    {
        if (Selected is not { } it) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "/select,\"" + it.FullWavPath + "\"") { UseShellExecute = true }); } catch (Exception ex) { Msg(ex.Message); }
    }

    private void TreeNewSub_Click(object s, RoutedEventArgs e)
    {
        if (_node == null || _node.Key is "work" or "trash" or "archive" or "fons" || IsAiNode(_node)) { Msg("Podpriečinok sa dá vytvoriť v A, B, Na prepis a Hotové."); return; }
        var name = Prompt("Nový podpriečinok", $"Názov podpriečinka v {TitleOf(_node.Key)} (napr. meno autora):");
        if (string.IsNullOrWhiteSpace(name)) return;
        if (name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0) { Msg("Názov obsahuje nepovolené znaky."); return; }
        var dir = System.IO.Path.Combine(_node.Dir, name.Trim());
        Directory.CreateDirectory(dir);
        var key = _node.Key;
        BuildTree(); SelectNode(key, dir);
    }

    private string? Prompt(string title, string text)
    {
        var w = new Window { Title = title, Width = 380, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = this, ResizeMode = ResizeMode.NoResize };
        var sp = new StackPanel { Margin = new Thickness(14) };
        var tb = new TextBox { Padding = new Thickness(4, 3, 4, 3), Margin = new Thickness(0, 6, 0, 10) };
        var ok = new Button { Content = "OK", IsDefault = true, Width = 80, HorizontalAlignment = HorizontalAlignment.Right };
        ok.Click += (_, _) => w.DialogResult = true;
        sp.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }); sp.Children.Add(tb); sp.Children.Add(ok);
        w.Content = sp; w.Loaded += (_, _) => tb.Focus();
        return w.ShowDialog() == true ? tb.Text : null;
    }

    private void TreeSettings_Click(object s, RoutedEventArgs e) => OpenOptions(0, _node?.Key);

    private void TreeEmptyTrash_Click(object s, RoutedEventArgs e)
    {
        if (IsRecording) return;
        var items = _storage.LoadFolderItems("trash");
        if (items.Count == 0) { Msg("Kôš je prázdny."); return; }
        if (MessageBox.Show(this, $"Natrvalo zmazať všetky diktáty v koši ({items.Count})? Nedá sa to vrátiť.", "Vysypať kôš", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        _audio.StopAll();
        foreach (var it in items) _storage.DeletePermanently(it);
        LoadFolder(); Msg($"Kôš vysypaný: {items.Count}");
    }

    // ---------- presun myšou ----------
    private void DgList_PreviewMouseLeftButtonDown(object s, MouseButtonEventArgs e)
    {
        _dragStart = FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject) != null ? e.GetPosition(null) : null;
    }

    private void DgList_PreviewMouseMove(object s, MouseEventArgs e)
    {
        if (_dragStart is not { } st || e.LeftButton != MouseButtonState.Pressed || IsRecording) return;
        var p = e.GetPosition(null);
        if (Math.Abs(p.X - st.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(p.Y - st.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _dragStart = null;
        var list = SelectedMany(); if (list.Count == 0 || _folderKey is "work" or "fons") return;
        DragDrop.DoDragDrop(DgList, new DataObject("ViaVerbaItems", list), DragDropEffects.Move);
    }

    private static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null && d is not T) d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return d as T;
    }

    private void TvFolders_DragOver(object s, DragEventArgs e)
    {
        var n = NodeFrom(e.OriginalSource);
        e.Effects = n != null && n.Key != "work" && !IsAiNode(n) && e.Data.GetDataPresent("ViaVerbaItems") ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void TvFolders_Drop(object s, DragEventArgs e)
    {
        if (NodeFrom(e.OriginalSource) is not { } n || n.Key == "work" || IsAiNode(n) || e.Data.GetData("ViaVerbaItems") is not List<DictationItem> list) return;
        MoveItemsTo(n, list);
    }

    /// <summary>Kontextové menu diktátu: podmenu Presunúť do so všetkými priečinkami a podpriečinkami.</summary>
    private void ItemMenu_Opened(object s, RoutedEventArgs e)
    {
        MiMoveTo.Items.Clear();
        foreach (var r in _tree.Where(r => r.Visible && r.Key != "work" && !IsAiNode(r)))
        {
            MiMoveTo.Items.Add(MoveItem(r, $"{r.Icon} {r.Title}".Trim()));
            foreach (var c in r.Children.Where(c => !IsAiNode(c)))
                MiMoveTo.Items.Add(MoveItem(c, "      " + c.Title));
        }
        MiMoveTo.IsEnabled = !IsRecording && _folderKey != "work" && SelectedMany().Count > 0;
    }

    private MenuItem MoveItem(FolderNode n, string header)
    {
        bool here = n.Key == _folderKey && string.Equals(FolderValidation.Norm(n.Dir), FolderValidation.Norm(_node?.Dir ?? ""), StringComparison.OrdinalIgnoreCase);
        var mi = new MenuItem { Header = header, IsEnabled = !here && !(n.Key == "fons" && !S.FonsEnabled), FontWeight = n.IsRoot ? FontWeights.SemiBold : FontWeights.Normal };
        mi.Click += (_, _) => MoveItemsTo(n, SelectedMany());
        return mi;
    }

    /// <summary>Presun diktátov do priečinka (ťahaním myšou na strom aj z kontextového menu Presunúť do).</summary>
    private void MoveItemsTo(FolderNode n, List<DictationItem> list)
    {
        if (list.Count == 0) return;
        if (IsRecording && list.Any(i => i == _recording)) { Msg("Najprv ukončite diktát."); return; }
        _audio.StopAll();
        if (n.Key == "fons") { if (S.FonsEnabled) SendToFons(list); return; }
        int ok = 0;
        foreach (var it in list)
        {
            try
            {
                if (n.Key == "trash") _storage.MoveToTrash(it);
                else _storage.MoveItemToFolder(it, n.Key, n.IsRoot || n.Key == "archive" ? null : n.Dir);
                ok++;
            }
            catch (Exception ex) { Msg(ex.Message); }
        }
        LoadFolder(); Flash(n.Key, n.Dir);
        if (n.Key == "prepis") AutoTranscribe(list);
        Msg($"Presunuté do {(n.IsRoot ? TitleOf(n.Key) : TitleOf(n.Key) + " › " + n.Title)}: {ok}");
    }

    // ---------- udrzba a obnova ----------
    private bool RecoverUnfinished()
    {
        var dir = S.PathOf("work");
        Directory.CreateDirectory(dir);
        var wavs = Directory.EnumerateFiles(dir, "*.wav").Where(f => f.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var w in wavs) { try { WavSegmentEditor.Recover(w); } catch { } }
        if (wavs.Count == 0) return false;
        int n = wavs.Count;
        void Ask(object? _, EventArgs __)
        {
            ContentRendered -= Ask;   // az ked je okno zobrazene (po uvodnom banneri)
            MessageBox.Show(this, $"V priečinku Rozpracované sú neukončené diktáty ({n}), napríklad po výpadku programu.\n\nVyberte diktát v Rozpracovaných: môžete ho dopočúvať, pokračovať v nahrávaní a potom stlačiť ■ Ukončiť diktát.",
                "Via.Verba: neukončené diktáty", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        ContentRendered += Ask;
        return true;
    }

    private void RunMaintenance(bool startup)
    {
        if (IsRecording) return;
        try
        {
            var r = FolderMaintenance.Run(_storage, S, DateTime.Now);
            if (r.Archived + r.TrashEmptied > 0) { Msg($"Údržba priečinkov: archivované {r.Archived}, z koša zmazané {r.TrashEmptied}."); if (!startup) LoadFolder(Selected?.FullWavPath); }
        }
        catch (Exception ex) { Msg("Údržba priečinkov zlyhala: " + ex.Message); }
    }

    private void MainWindow_Closing(object? s, CancelEventArgs e)
    {
        if (!Prepis.ConfirmLeave()) { e.Cancel = true; return; }
        if (IsRecording)
        {
            var r = MessageBox.Show(this, "Diktát nie je ukončený.\n\nÁno: ukončiť a uložiť diktát.\nNie: nechať ho v Rozpracovaných a pokračovať pri ďalšom spustení.\nZrušiť: nezatvárať.",
                "Via.Verba", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) { e.Cancel = true; return; }
            _closing = true;
            if (r == MessageBoxResult.Yes) BtnStop_Click(this, new RoutedEventArgs());
        }
        _closing = true;
        if (_mini != null) { _mini.AllowClose = true; _mini.Close(); _mini = null; }
        _ = StopLive(); _ai.Stop(); Prepis.StopPlayer();
        _timer.Stop(); _maintTimer.Stop(); _hotkeys.Dispose(); _hid.Dispose(); _pedal.Dispose(); _audio.Dispose();
    }

    private void LoadFolder(string? keepPath = null)
    {
        if (!_ready || _node == null) return;
        var q = TxtFilter.Text.Trim();
        _items.Clear();
        var list = _node.IsRoot ? _storage.LoadFolderItems(_node.Key) : _storage.LoadDirectoryItems(_node.Dir, _node.Key, _node.Key == "archive");
        foreach (var raw in list)
        {
            var it = _recording != null && string.Equals(raw.FullWavPath, _recording.FullWavPath, StringComparison.OrdinalIgnoreCase) ? _recording : raw;
            if (q.Length > 0 && !(it.FileName + it.Author + it.RecordType + it.Note).Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
            _items.Add(it);
        }
        TxtCurrentFolder.Text = _node.IsRoot ? TitleOf(_node.Key) : TitleOf(_node.Key) + " › " + _node.Title;
        TxtTreePath.Text = _node.Dir;
        TxtStCount.Text = "Diktátov: " + _items.Count;
        ChkAll.IsChecked = false;
        BtnRestore.Visibility = _node.Key == "trash" ? Visibility.Visible : Visibility.Collapsed;
        RefreshCounts();
        ApplyLinks();
        var keep = keepPath == null ? null : _items.FirstOrDefault(i => string.Equals(i.FullWavPath, keepPath, StringComparison.OrdinalIgnoreCase));
        if (keep != null) { DgList.SelectedItem = keep; DgList.ScrollIntoView(keep); BindDetail(keep); } else BindDetail(null);
    }

    private void BindDetail(DictationItem? it)
    {
        _binding = true;
        try
        {
            if (it == null)
            {
                TxtProps.Text = "Nič nie je vybrané."; TxtJson.Text = ""; TxtInfo.Text = "Informácie: vyberte diktát v zozname.";
                TxtTime.Text = "00:00:00 / 00:00:00"; SldTimeline.Maximum = 1; SldTimeline.Value = 0; DrawMarks(null);
                return;
            }
            TxtProps.Text = $"Súbor: {it.FileName}\nAutor: {it.Author}\nTyp práce: {it.RecordType}\nPriorita: {it.Priority}\nStav: {it.Status}\nDĺžka: {it.DurationFormatted}\nFormát: {it.FormatLabel}\nZnačky: {(it.IndexMarkersSec.Count == 0 ? "žiadne" : string.Join(", ", it.IndexMarkersSec.Select(m => Fmt(TimeSpan.FromSeconds(m)))))}\n\nHistória:\n{string.Join("\n", it.History.Select(h => $"{h.At:dd.MM. HH:mm} {h.Event} {h.Detail}"))}";
            TxtJson.Text = _storage.BuildJsonPreview(it);
            TxtInfo.Text = "Komentár: " + (string.IsNullOrWhiteSpace(it.Note) ? "(bez komentára)" : it.Note);
            TxtComment.Text = it.Note;
            CmbPriority.SelectedIndex = it.Priority.StartsWith("Statim") ? 1 : 0;
            SldTimeline.Maximum = Math.Max(1, it.DurationSeconds);
            SldTimeline.Value = 0;
            TxtTime.Text = $"00:00:00 / {it.DurationFormatted}";
            DrawMarks(it);
        }
        finally { _binding = false; }
    }

    private void DrawMarks(DictationItem? it)
    {
        MarkCanvas.Children.Clear();
        if (it == null || it.DurationSeconds <= 0 || MarkCanvas.ActualWidth <= 0) return;
        foreach (var m in it.IndexMarkersSec)
        {
            var r = new Rectangle { Width = 2, Height = 8, Fill = (Brush)FindResource("Accent") };
            Canvas.SetLeft(r, Math.Min(MarkCanvas.ActualWidth - 2, m / it.DurationSeconds * MarkCanvas.ActualWidth));
            MarkCanvas.Children.Add(r);
        }
    }

    private void Save(DictationItem it, string historyEvent, string detail = "")
    {
        it.AddHistory(historyEvent, detail);
        _storage.SaveMetadata(it);
        BindDetail(it);
    }

    // ---------- casovac a stav ----------
    private void Timer_Tick(object? s, EventArgs e)
    {
        if (!_ready) return;
        PbLevel.Value = Math.Min(100, _audio.CurrentLevel * 120.0);
        SyncMini();
        if (_audio.HasSession && _recording != null)
        {
            var pos = _audio.CurrentPosition; var tot = _audio.TotalDuration;
            _recording.DurationSeconds = tot.TotalSeconds;
            TxtTime.Text = $"{Fmt(pos)} / {Fmt(tot)}" + (_audio.Mode == EngineMode.Recording ? " ●" : "");
            if (!_dragging) { SldTimeline.Maximum = Math.Max(1, tot.TotalSeconds); SldTimeline.Value = Math.Min(pos.TotalSeconds, SldTimeline.Maximum); }
        }
        else if (_audio.Mode == EngineMode.Playing && Selected != null)
        {
            var pos = _audio.CurrentPosition; var tot = _audio.TotalDuration;
            TxtTime.Text = $"{Fmt(pos)} / {Fmt(tot)}";
            if (!_dragging && tot.TotalSeconds > 0) { SldTimeline.Maximum = tot.TotalSeconds; SldTimeline.Value = pos.TotalSeconds; }
        }
    }

    private void UpdateTransportUi()
    {
        if (!_ready) return;
        bool rec = IsRecording;
        BtnStopRec.IsEnabled = rec;
        BtnPlayBtn.Content = _audio.Mode is EngineMode.Playing ? "❚❚" : "▶";
        BtnRecBtn.IsEnabled = rec && _audio.Mode != EngineMode.Recording;
        BtnNewBig.IsEnabled = !rec; BtnNewArrow.IsEnabled = !rec;
        TxtStMode.Text = _audio.Mode switch
        {
            EngineMode.Recording => "● Nahrávam", EngineMode.Playing => "Prehrávam",
            EngineMode.PausedRecording => "Diktát: pozastavené", EngineMode.PausedPlaying => "Pozastavené", _ => "Pripravené"
        };
    }

    // ---------- nahravanie a prehravanie ----------
    private void BtnStopB_Click(object s, RoutedEventArgs e)
    {
        if (_audio.Mode is EngineMode.Recording or EngineMode.Playing) _audio.Pause();
    }

    private string? _micWarned;
    /// <summary>Vstupny mikrofon podla ulozeneho nazvu; ak sa nenajde, upozorni a pouzije ulozene cislo.</summary>
    private int InputDeviceIndex()
    {
        var names = AudioEngineService.GetInputDevices().Select(AudioDeviceResolver.NameOf).ToList();
        var (idx, ok) = AudioDeviceResolver.Resolve(names, S.AudioDeviceName, S.AudioDeviceIndex);
        _micInUse = names.Count > idx ? names[idx] : null;
        if (!ok && _micWarned != S.AudioDeviceName) { _micWarned = S.AudioDeviceName; Msg($"Mikrofón „{S.AudioDeviceName}“ sa nenašiel, nahráva sa z: {_micInUse}. Skontrolujte Nastavenia → Zvuk."); }
        return idx;
    }
    private string? _micInUse;

    private bool _livePending;   // novy diktat zalozeny bez nahravania: zivy prepis sa spusti az pri prvom REC

    private void BtnNew_Click(object sender, RoutedEventArgs e) => NewDictation(startRecording: true);

    /// <summary>Novy diktat. startRecording=false (tlacidlo NEW na mikrofone): otvori mini prehravac na zaciatku prazdneho diktatu, nahrava az REC.</summary>
    private void NewDictation(bool startRecording)
    {
        if (IsRecording) return;
        if (_prepisTab) ShowTab(false);
        _audio.StopAll();
        var name = $"Dict_{DateTime.Now:yyyy-MM-dd_HHmmss}.wav";
        var dir = S.PathOf("work"); Directory.CreateDirectory(dir);
        var path = System.IO.Path.Combine(dir, name);
        _recording = new DictationItem
        {
            FullWavPath = path, FileName = name, FolderKey = "work", Status = "Rozpracované", Priority = CmbPriority.SelectedIndex == 1 ? "Statim (!)" : "Normálna",
            Author = S.DefaultAuthor, RecordType = "Diktát", Note = TxtComment.Text, FormatLabel = $"WAV {S.SampleRate / 1000.0:0.#} kHz",
            CreatedAt = DateTime.Now, DeviceModel = S.SelectedMicModel, InFolderSince = DateTime.Now
        };
        _recording.AddHistory(startRecording ? "Nahrávanie spustené" : "Diktát založený", S.SelectedMicModel);
        try
        {
            if (startRecording) _audio.BeginSession(path, InputDeviceIndex(), S.SampleRate, S.Channels);
            else _audio.BeginSessionPaused(path, InputDeviceIndex(), S.SampleRate, S.Channels);
            _storage.SaveMetadata(_recording);
        }
        catch (Exception ex) { _recording = null; MessageBox.Show(this, "Nahrávanie sa nepodarilo spustiť: " + ex.Message, "Via.Verba", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        _livePending = !startRecording;
        if (startRecording) StartLiveIfNeeded();
        SelectNode("work");
        LoadFolder(path);
        Msg(startRecording ? "Nahrávam: " + name + "  ·  ■ Stop, návrat a prehranie, ● pokračovať, na konci Ukončiť diktát"
                           : "Nový diktát pripravený: " + name + "  ·  REC začne nahrávať");
        if (S.MiniPlayerOnNew || !startRecording) ShowMini();
    }

    /// <summary>Ukoncit diktat (Finish dictation): presun z Rozpracovanych do zvoleneho priecinka a jeho zobrazenie.</summary>
    /// <summary>Jedno tlacidlo Ukoncit diktat: pocas nahravania ulozi diktat, inak vybrane diktaty presunie do zvoleneho ciela (byvale Hotove).</summary>
    private void BtnStop_Click(object sender, RoutedEventArgs e)
    {
        if (IsRecording) FinishDictation(openMain: true);
        else BtnFinished_Click(sender, e);
    }

    /// <summary>Ukoncit diktat. Z mini prehravaca zostava mini otvoreny (dalsi diktat), z hlavneho okna sa ukaze hlavne okno.</summary>
    private void FinishDictation(bool openMain)
    {
        if (!IsRecording) { _audio.StopAll(); return; }
        if (openMain) HideMini();
        var it = _recording;
        var dur = _audio.TotalDuration;
        var mode = _sessionMode; _sessionMode = Ai.DictationMode.Classic;
        bool editedInside = _audio.SessionEditedInside;
        var liveText = StopLive();
        _audio.StopAll();
        _recording = null; _livePending = false;
        if (it == null) { LoadFolder(); return; }
        if (dur.TotalSeconds < 0.3)   // nic sa nenahralo (len NEW a Ukoncit): prazdny diktat sa zahodi
        {
            try { _storage.DeletePermanently(it); } catch { }
            LoadFolder(); Msg("Prázdny diktát sa zahodil."); _mini?.Note("Prázdny diktát zahodený");
            return;
        }
        string target;
        try
        {
            it.DurationSeconds = dur.TotalSeconds;
            it.Status = "Nové";
            it.AddHistory("Diktát ukončený", Fmt(dur));
            _storage.StampIntegrity(it);
            target = _storage.Finish(it);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Diktát sa nepodarilo uložiť do cieľa, zostáva v Rozpracovaných: " + ex.Message, "Via.Verba", MessageBoxButton.OK, MessageBoxImage.Warning);
            SelectNode("work"); return;
        }
        SelectNode(target);
        LoadFolder(target == "fons" ? null : it.FullWavPath);
        Flash(target);
        Msg(target == "fons" ? $"Odoslané do NIS FONS: {it.FileName} (záloha v Archíve)" : $"Uložené do {TitleOf(target)}: {it.FileName}");
        _mini?.Note(target == "fons" ? "✓ Odoslané do NIS FONS" : $"✓ Uložené: {TitleOf(target)}");
        StartAiAfterFinish(it, mode, liveText, editedInside);
        if (target == "prepis" && mode == Ai.DictationMode.Classic) AutoTranscribe(new[] { it });
    }

    private void BtnPlay_Click(object sender, RoutedEventArgs e)
    {
        if (_audio.Mode != EngineMode.Playing) _audio.SetOutputDevice(ResolveOutput(true));
        switch (_audio.Mode)
        {
            case EngineMode.Recording: _audio.Pause(); return;
            case EngineMode.Playing: _audio.Pause(); return;
        }
        if (_audio.HasSession) { _audio.PlaySession(); return; }
        var it = Selected; if (it == null) { Msg("Najprv vyberte diktát."); return; }
        _audio.Play(it.FullWavPath);
        Msg("Prehráva sa: " + it.FileName);
    }

    private void BtnRec_Click(object sender, RoutedEventArgs e)
    {
        if (!_audio.HasSession) { BtnNew_Click(sender, e); return; }
        if (_audio.Mode == EngineMode.Recording) _audio.Pause();
        else { if (_livePending) { _livePending = false; StartLiveIfNeeded(); } try { _audio.RecordHere(); } catch (Exception ex) { Msg("Nahrávanie sa nepodarilo: " + ex.Message); } }
    }

    private void CmbRecMode_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        _audio.RecMode = CmbRecMode.SelectedIndex switch { 1 => RecordMode.Insert, 2 => RecordMode.Append, _ => RecordMode.Overwrite };
    }

    private void BtnStart_Click(object s, RoutedEventArgs e) => _audio.SeekAbsolute(TimeSpan.Zero);
    private void BtnEnd_Click(object s, RoutedEventArgs e) => _audio.SeekAbsolute(_audio.TotalDuration);
    private void BtnRew_Click(object s, RoutedEventArgs e) => _audio.SeekRelative(-S.SeekStepSeconds);
    private void BtnFw_Click(object s, RoutedEventArgs e) => _audio.SeekRelative(S.SeekStepSeconds);

    private void BtnPrevMark_Click(object s, RoutedEventArgs e)
    {
        var it = Selected; if (it == null) return;
        var cur = _audio.CurrentPosition.TotalSeconds - 1;
        var p = it.IndexMarkersSec.Where(m => m < cur).ToList();
        _audio.SeekAbsolute(TimeSpan.FromSeconds(p.Count > 0 ? p.Max() : 0));
    }

    private void BtnNextMark_Click(object s, RoutedEventArgs e)
    {
        var it = Selected; if (it == null) return;
        var cur = _audio.CurrentPosition.TotalSeconds + 1;
        var n = it.IndexMarkersSec.Where(m => m > cur).ToList();
        _audio.SeekAbsolute(TimeSpan.FromSeconds(n.Count > 0 ? n.Min() : _audio.TotalDuration.TotalSeconds));
    }

    private void BtnMarker_Click(object s, RoutedEventArgs e)
    {
        var it = _recording ?? Selected; if (it == null) return;
        int sec = (int)Math.Floor(_audio.CurrentPosition.TotalSeconds);
        int near = it.IndexMarkersSec.FindIndex(m => Math.Abs(m - sec) < 2);
        if (near >= 0) it.IndexMarkersSec.RemoveAt(near); else { it.IndexMarkersSec.Add(sec); it.IndexMarkersSec.Sort(); }
        if (_recording == null) Save(it, "Značka", Fmt(TimeSpan.FromSeconds(sec))); else Msg("Značka na " + Fmt(TimeSpan.FromSeconds(sec)));
        DrawMarks(it);
    }

    private void Sld_PreviewMouseDown(object s, MouseButtonEventArgs e) => _dragging = true;
    private void Sld_PreviewMouseUp(object s, MouseButtonEventArgs e) { _dragging = false; if (_audio.Mode != EngineMode.Recording) _audio.SeekAbsolute(TimeSpan.FromSeconds(SldTimeline.Value)); }
    private void Sld_SizeChanged(object s, SizeChangedEventArgs e) => DrawMarks(Selected);

    private void CmbSpeed_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        if (CmbSpeed.SelectedItem is ComboBoxItem ci && float.TryParse(ci.Tag?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) _audio.SetPlaybackSpeed(v);
    }

    // ---------- zoznam, priecinky, akcie ----------
    private void DgList_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (!_ready || IsRecording) return;
        _audio.StopAll();
        BindDetail(Selected);
        if (_folderKey == "work" && Selected is { } it)
        {
            try
            {
                _audio.OpenSession(it.FullWavPath, InputDeviceIndex());
                _recording = it;
                _sessionMode = Ai.DictationMode.Classic;
                if (_recording.Status != "Rozpracované") _recording.Status = "Rozpracované";
                RefreshCounts();
                Msg("Neukončený diktát otvorený: ▶ prehrať, ● pokračovať v nahrávaní, ■ Ukončiť diktát.");
            }
            catch (Exception ex) { Msg("Diktát sa nedá otvoriť: " + ex.Message); }
        }
    }

    private void DgList_MouseDoubleClick(object s, MouseButtonEventArgs e) { if (Selected != null) BtnPlay_Click(s, e); }
    private void TxtFilter_TextChanged(object s, TextChangedEventArgs e) => LoadFolder();
    private void BtnRefresh_Click(object s, RoutedEventArgs e) => LoadFolder(Selected?.FullWavPath);

    private void BtnToPrepis_Click(object s, RoutedEventArgs e)
    {
        var list = SelectedMany(); if (list.Count == 0) { Msg("Najprv vyberte diktát."); return; }
        if (_folderKey == "prepis") { Msg("Diktát už je v priečinku na prepis."); return; }
        _audio.StopAll();
        if (IsRecording || _folderKey == "work") { Msg("Najprv ukončite diktát."); return; }
        foreach (var it in list) { it.AddHistory("Odovzdané do prepisu", S.Ai.AutoTranscribePrepis ? "prepis cez AI" : "Via.Scripta"); _storage.MoveItemToFolder(it, "prepis"); }
        LoadFolder(); Flash("prepis"); Msg($"Odovzdané Na prepis: {list.Count}");
        AutoTranscribe(list);
    }

    private void BtnFinished_Click(object s, RoutedEventArgs e)
    {
        var list = SelectedMany(); if (list.Count == 0) { Msg("Najprv vyberte diktát."); return; }
        if (IsRecording || _folderKey == "work") { Msg("Najprv ukončite diktát."); return; }
        if (_folderKey is "archive" or "trash" or "fons") { Msg("Tlačidlo Hotové sa používa v priečinkoch A, B, Na prepis a Hotové."); return; }
        if (_folderKey == FinishKey) { Msg($"Diktát už je v cieli {TitleOf(FinishKey)}."); return; }
        _audio.StopAll();
        string target = "finished";
        foreach (var it in list) target = _storage.Finish(it);
        LoadFolder(); Flash(target);
        if (target == "prepis") AutoTranscribe(list);
        Msg(target switch { "fons" => $"Odoslané do NIS FONS: {list.Count} (záloha v Archíve)", "prepis" => $"Odovzdané Na prepis: {list.Count}", _ => $"Presunuté do Hotových: {list.Count}" });
    }

    private void BtnDelete_Click(object s, RoutedEventArgs e)
    {
        var list = SelectedMany(); if (list.Count == 0 || IsRecording) return;
        if (_folderKey == "work") return;
        _audio.StopAll();
        if (_storage.DeleteIsPermanent(_folderKey))
        {
            var where = _folderKey == "trash" ? "z koša" : _folderKey == "fons" ? "z NIS FONS (zmaže sa len kópia čakajúca na FONS, diktát vo Via.Verba zostáva)" : $"z priečinka {TitleOf(_folderKey)} (nastavené: mazať natrvalo)";
            if (MessageBox.Show(this, $"Natrvalo zmazať {list.Count} diktátov {where}? Nedá sa to vrátiť.", "Via.Verba", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            foreach (var it in list) _storage.DeletePermanently(it);
            Msg($"Natrvalo zmazané: {list.Count}");
        }
        else
        {
            foreach (var it in list) _storage.MoveToTrash(it);
            Flash("trash"); Msg($"Presunuté do koša: {list.Count} (dá sa obnoviť)");
        }
        LoadFolder();
    }

    private void BtnRestore_Click(object s, RoutedEventArgs e)
    {
        if (_folderKey != "trash") { Msg("Obnoviť sa dá len z koša."); return; }
        var list = SelectedMany(); if (list.Count == 0) { Msg("Najprv vyberte diktát."); return; }
        _audio.StopAll();
        var keys = new HashSet<string>();
        foreach (var it in list) keys.Add(_storage.Restore(it));
        LoadFolder();
        foreach (var k in keys) Flash(k);
        Msg($"Obnovené: {list.Count} → {string.Join(", ", keys.Select(TitleOf))}");
    }

    private void BtnSend_Click(object s, RoutedEventArgs e)
    {
        var list = SelectedMany(); if (list.Count == 0) { Msg("Najprv vyberte diktát."); return; }
        new SendWindow(S, _storage, list) { Owner = this }.ShowDialog();
        LoadFolder(Selected?.FullWavPath);
    }

    private void CmbPriority_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (_binding || !_ready || Selected is not { } it) return;
        var p = CmbPriority.SelectedIndex == 1 ? "Statim (!)" : "Normálna";
        if (it.Priority != p) { it.Priority = p; Save(it, "Priorita", p); LoadFolder(it.FullWavPath); }
    }

    private void TxtComment_LostFocus(object s, RoutedEventArgs e)
    {
        if (_binding || Selected is not { } it || it.Note == TxtComment.Text) return;
        it.Note = TxtComment.Text; Save(it, "Komentár zmenený");
    }

    private void TxtAuthor_LostFocus(object s, RoutedEventArgs e)
    {
        var a = TxtAuthor.Text.Trim(); if (a.Length == 0 || a == S.DefaultAuthor) return;
        S.DefaultAuthor = a; _settingsService.Save(S); TxtStAuthor.Text = "Autor: " + a;
    }

    // ---------- menu a dialogy ----------
    private void MenuImport_Click(object s, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Filter = "Zvukové súbory (*.wav;*.dss;*.ds2)|*.wav;*.dss;*.ds2" };
        if (dlg.ShowDialog(this) != true) return;
        int ok = 0; var errs = new List<string>();
        foreach (var f in dlg.FileNames)
        {
            try { var wav = DictationImport.Import(f, S.FolderAPath, _dss); var it = _storage.LoadSingleItem(wav, "folderA"); it.AddHistory("Import", System.IO.Path.GetFileName(f)); _storage.StampIntegrity(it); ok++; }
            catch (Exception ex) { errs.Add($"{System.IO.Path.GetFileName(f)}: {ex.Message}"); }
        }
        LoadFolder();
        Msg($"Importované: {ok}");
        if (errs.Count > 0) MessageBox.Show(this, string.Join("\n", errs), "Import", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ---------- vystup zvuku: diktafon / reproduktory ----------
    private int ResolveOutput(bool announce)
    {
        if (!S.PlaybackOnDictaphone) return -1;
        int idx = -1;
        try { idx = OutputDeviceMatcher.FindDictaphone(AudioEngineService.GetOutputDevices(), S.DictaphoneOutputName); } catch { }
        if (idx < 0 && announce) Msg("Reproduktor diktafónu sa nenašiel, prehráva sa cez reproduktory počítača (Nastavenia mikrofónu → Výstup).");
        return idx;
    }

    private void UpdateOutButton()
    {
        BtnOut.Content = S.PlaybackOnDictaphone ? "🎙 Diktafón" : "🔈 Reproduktory";
        SyncMini();
    }

    private void ToggleOutput()
    {
        S.PlaybackOnDictaphone = !S.PlaybackOnDictaphone; _settingsService.Save(S);
        _audio.SetOutputDevice(ResolveOutput(true));
        UpdateOutButton();
        Msg(S.PlaybackOnDictaphone ? "Prehrávanie v diktafóne." : "Prehrávanie v reproduktoroch počítača.");
    }

    private void BtnOut_Click(object s, RoutedEventArgs e) => ToggleOutput();

    private void MicSettings_Click(object s, RoutedEventArgs e) => OpenOptions(1, null, micOnly: true);

    private void OpenOptions(int tab, string? folderKey = null, bool micOnly = false)
    {
        var dlg = new SettingsWindow(S, tab, folderKey, micOnly, _ai.Templates) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        _settingsService.Save(dlg.Result);
        Prepis.ReloadTemplates(); UpdateAiUi();
        TxtAuthor.Text = S.DefaultAuthor;
        StartHid(); StartPedal(); BuildTree(); LoadFolder(Selected?.FullWavPath); UpdateOutButton();
    }

    private void MenuFolders_Click(object s, RoutedEventArgs e) => OpenOptions(0);
    private void MenuDevice_Click(object s, RoutedEventArgs e) => OpenOptions(1);
    private void MenuOptions_Click(object s, RoutedEventArgs e) => OpenOptions(2);
    private void MenuExit_Click(object s, RoutedEventArgs e) => Close();
    private void TxtVersion_Click(object s, MouseButtonEventArgs e) => MenuAuthor_Click(s, e);

    private void MenuAuthor_Click(object s, RoutedEventArgs e) => new AboutWindow(S.LicensedTo, _updates, S, () => _settingsService.Save(S)) { Owner = this }.ShowDialog();

    private void MenuAbout_Click(object s, RoutedEventArgs e) => MessageBox.Show(this,
        "Via.Verba: náhrada za ODMS Dictation. Neskôr karta Diktovanie vo Via.Scripta.\n\n" +
        "Skratky (fungujú aj mimo okna):\nCtrl+Alt+F1 nahrať · F2 pauza · F3 ukončiť diktát · F4 značka · F5 odoslať\n\n" +
        "V okne: F5 obnoviť zoznam · Del zmazať · Ctrl+I import\nPriečinky: pravý klik alebo ⋯ v strome · diktát sa dá potiahnuť na priečinok.", "O programe");

    // ---------- tlacidla mikrofonu ----------
    private HidButtonProfile ResolveProfile()
    {
        var mine = S.HidProfiles.FirstOrDefault(p => p.Name == S.SelectedMicModel);
        return mine ?? HidButtonProfile.BuiltIn.FirstOrDefault(p => p.Name == S.SelectedMicModel) ?? HidButtonProfile.BuiltIn[0];
    }

    private void StartHid()
    {
        _hid.Stop();
        var profile = ResolveProfile();
        TxtDeviceName.Text = profile.Name;
        TxtHeaderMic.Text = profile.Name;
        DotMic.Fill = Brushes.Gray;
        if (!profile.HasButtons || profile.VendorId == 0) return;
        _hid.ReportReceived -= OnHidReport; _hid.ReportReceived += OnHidReport;
        _hid.Error -= OnHidError; _hid.Error += OnHidError;
        var pd = S.Pedal;   // mikrofón nesmie zobrať pedál (Olympus má rovnakého výrobcu)
        var devs = HidMultiListener.ListFor(profile)
            .Where(d => !(pd.Enabled && pd.IsConfigured && pd.VendorId == d.VendorId && pd.ProductId != 0 && pd.ProductId == d.ProductId)).ToList();
        if (devs.Count == 0) { Msg("Mikrofón s tlačidlami sa nenašiel (Možnosti → Zariadenie → Zoznam HID)."); return; }
        if (profile.Bindings.Count == 0 && devs.Any(d => d.ProductId == HidButtonProfile.Rm4110nProductId)) profile = profile.WithRm4110nPreset();   // RM-4110N funguje hneď, bez ručného učenia
        _mapper = new HidButtonMapper(profile);
        if (_hid.Start(devs) > 0) { DotMic.Fill = (Brush)FindResource("Ok"); TxtHeaderMic.Text = devs[0].Name + ": pripravený"; }
        if (profile.Bindings.Count == 0) Msg("Tlačidlá nie sú naučené: Možnosti → Zariadenie.");
    }

    private void OnHidError(string m) => Dispatcher.Invoke(() => { DotMic.Fill = (Brush)FindResource("Rec"); Msg(m); });

    private void OnHidReport(string source, byte[] report)
    {
        var events = _mapper?.Process(source, report); if (events == null) return;
        foreach (var ev in events.Where(x => x.Pressed)) Dispatcher.Invoke(() => HandleAction(ev.Action));
    }

    private void HandleAction(DictationAction a)
    {
        var rs = new RoutedEventArgs();
        if (_prepisTab && !IsRecording)
        {
            switch (a)   // v karte Prepis ovládajú tlačidlá mikrofónu a pedál prehrávanie prepisu
            {
                case DictationAction.Play: Prepis.TogglePlay(); return;
                case DictationAction.Rewind: Prepis.Seek(-3); return;
                case DictationAction.FastForward: Prepis.Seek(3); return;
                case DictationAction.Stop: case DictationAction.Pause: Prepis.PausePlayer(); return;
            }
        }
        switch (a)
        {
            case DictationAction.Record: BtnRec_Click(this, rs); break;
            case DictationAction.NewDictation: NewDictation(startRecording: false); break;   // NEW na mikrofone: mini prehravac, nahrava az REC
            case DictationAction.Stop: if (_audio.Mode is EngineMode.Recording or EngineMode.Playing) _audio.Pause(); break;   // ako STOP na mikrofone v ODMS; ukoncenie diktatu: F3 alebo tlacidlo
            case DictationAction.Play: if (_audio.Mode != EngineMode.Playing) BtnPlay_Click(this, rs); break;
            case DictationAction.Pause: _audio.Pause(); break;
            case DictationAction.Rewind: BtnRew_Click(this, rs); break;
            case DictationAction.FastForward: BtnFw_Click(this, rs); break;
            case DictationAction.Index: BtnMarker_Click(this, rs); break;
            case DictationAction.Send: BtnSend_Click(this, rs); break;
            case DictationAction.FinishDictation: FinishDictation(openMain: true); break;   // ako F3 / Ukončiť diktát
        }
    }

    private void HandleHotkey(int id)
    {
        var rs = new RoutedEventArgs();
        switch (id)
        {
            case 1: HandleAction(DictationAction.Record); break;
            case 2: _audio.Pause(); break;
            case 3: FinishDictation(openMain: true); break;
            case 4: BtnMarker_Click(this, rs); break;
            case 5: BtnSend_Click(this, rs); break;
        }
    }
}
