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

public class FolderCard : INotifyPropertyChanged
{
    private int _count;
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public string Path { get; set; } = "";
    public bool IsPrepis { get; init; }
    public Visibility PrepisVisibility => IsPrepis ? Visibility.Visible : Visibility.Collapsed;
    public int Count { get => _count; set { _count = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class MainWindow : Window
{
    private readonly SettingsService _settingsService = new();
    private readonly DictationStorageService _storage;
    private readonly AudioEngineService _audio = new();
    private readonly GlobalHotkeyService _hotkeys = new();
    private readonly HidDeviceListener _hid = new();
    private HidButtonMapper? _mapper;
    private readonly DispatcherTimer _timer = new();
    private readonly ObservableCollection<DictationItem> _items = new();
    private readonly List<FolderCard> _cards = new();
    private string _folderKey = "folderA";
    private DictationItem? _recording;
    private bool _ready, _binding, _dragging;
    private readonly IDssConverter? _dss = DssConverterLocator.Find(AppContext.BaseDirectory);

    private AppSettings S => _settingsService.Current;

    public MainWindow()
    {
        _storage = new DictationStorageService(_settingsService);
        InitializeComponent();
        DgList.ItemsSource = _items;

        _cards.AddRange(new[]
        {
            new FolderCard { Key = "folderA", Title = "Priečinok A" },
            new FolderCard { Key = "folderB", Title = "Priečinok B" },
            new FolderCard { Key = "prepis", Title = "Na prepis · Via.Scripta", IsPrepis = true },
            new FolderCard { Key = "finished", Title = "Hotové" },
            new FolderCard { Key = "archive", Title = "Archív" },
            new FolderCard { Key = "trash", Title = "Kôš" },
        });
        LstFolders.ItemsSource = _cards;

        _audio.StateChanged += () => Dispatcher.Invoke(UpdateTransportUi);
        _audio.PlaybackCompleted += () => Dispatcher.Invoke(() => { SldTimeline.Value = 0; Msg("Prehrávanie dokončené."); });

        _timer.Interval = TimeSpan.FromMilliseconds(100);
        _timer.Tick += Timer_Tick;
        _timer.Start();

        SourceInitialized += (_, _) => { _hotkeys.Register(this); _hotkeys.HotkeyPressed += id => Dispatcher.Invoke(() => HandleHotkey(id)); };
        Closing += (_, _) => { _timer.Stop(); _hotkeys.Dispose(); _hid.Dispose(); _audio.Dispose(); };

        _ready = true;
        TxtAuthor.Text = S.DefaultAuthor;
        LstFolders.SelectedIndex = 0;
        RefreshFolderPaths();
        StartHid();
        UpdateTransportUi();
    }

    // ---------- pomocne ----------
    private static string Fmt(TimeSpan ts) { if (ts < TimeSpan.Zero) ts = TimeSpan.Zero; return $"{(int)ts.TotalHours:00}:{ts.Minutes:00}:{ts.Seconds:00}"; }
    private void Msg(string text) => TxtStMsg.Text = text;
    private DictationItem? Selected => DgList.SelectedItem as DictationItem;
    private List<DictationItem> SelectedMany() => DgList.SelectedItems.Cast<DictationItem>().ToList();
    private bool IsRecording => _audio.HasSession;

    private void RefreshFolderPaths()
    {
        foreach (var c in _cards)
        {
            c.Path = _settingsService.GetFolderPathByKey(c.Key);
            try { c.Count = Directory.Exists(c.Path) ? Directory.EnumerateFiles(c.Path, "*.wav", c.Key == "archive" ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly).Count() : 0; }
            catch { c.Count = 0; }
        }
        LstFolders.Items.Refresh();
        TxtStAuthor.Text = "Autor: " + S.DefaultAuthor;
    }

    private void LoadFolder(string? keepPath = null)
    {
        if (!_ready) return;
        var q = TxtFilter.Text.Trim();
        _items.Clear();
        foreach (var it in _storage.LoadFolderItems(_folderKey))
        {
            if (q.Length > 0 && !(it.FileName + it.Author + it.RecordType + it.Note).Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
            _items.Add(it);
        }
        TxtCurrentFolder.Text = _cards.FirstOrDefault(c => c.Key == _folderKey)?.Title ?? "";
        TxtStCount.Text = "Diktátov: " + _items.Count;
        RefreshFolderPaths();
        var keep = keepPath == null ? null : _items.FirstOrDefault(i => string.Equals(i.FullWavPath, keepPath, StringComparison.OrdinalIgnoreCase));
        if (keep != null) DgList.SelectedItem = keep; else BindDetail(null);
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
        BtnStopRec.Visibility = rec ? Visibility.Visible : Visibility.Collapsed;
        BtnPlayBtn.Content = _audio.Mode is EngineMode.Playing ? "❚❚" : "▶";
        BtnRecBtn.Visibility = rec ? Visibility.Visible : Visibility.Collapsed;
        BtnRecBtn.Content = _audio.Mode == EngineMode.Recording ? "❚❚" : "●";
        BtnRecBtn.ToolTip = _audio.Mode == EngineMode.Recording ? "Pozastaviť nahrávanie" : "Nahrávať od tejto pozície";
        CmbRecMode.Visibility = rec ? Visibility.Visible : Visibility.Collapsed;
        BtnNewBig.IsEnabled = !rec;
        TxtStMode.Text = _audio.Mode switch
        {
            EngineMode.Recording => "● Nahrávam", EngineMode.Playing => "Prehrávam",
            EngineMode.PausedRecording => "Diktát: pozastavené", EngineMode.PausedPlaying => "Pozastavené", _ => "Pripravené"
        };
    }

    // ---------- nahravanie a prehravanie ----------
    private void BtnNew_Click(object sender, RoutedEventArgs e)
    {
        if (IsRecording) return;
        _audio.StopAll();
        var key = S.SaveNewToPrepisInput ? "prepis" : (_folderKey is "folderA" or "folderB" ? _folderKey : "folderA");
        var name = $"Dict_{DateTime.Now:yyyy-MM-dd_HHmmss}.wav";
        var path = System.IO.Path.Combine(_settingsService.GetFolderPathByKey(key), name);
        _recording = new DictationItem
        {
            FullWavPath = path, FileName = name, FolderKey = key, Status = "Rozpracované", Priority = CmbPriority.SelectedIndex == 1 ? "Statim (!)" : "Normálna",
            Author = S.DefaultAuthor, RecordType = "Diktát", Note = TxtComment.Text, FormatLabel = $"WAV {S.SampleRate / 1000.0:0.#} kHz",
            CreatedAt = DateTime.Now, DeviceModel = S.SelectedMicModel
        };
        try { _audio.BeginSession(path, S.AudioDeviceIndex, S.SampleRate, S.Channels); }
        catch (Exception ex) { _recording = null; MessageBox.Show(this, "Nahrávanie sa nepodarilo spustiť: " + ex.Message, "Via.Verba", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        if (_folderKey != key) { _folderKey = key; LstFolders.SelectedItem = _cards.First(c => c.Key == key); }
        _items.Insert(0, _recording);
        Msg("Nahrávanie: " + name);
    }

    private void BtnStop_Click(object sender, RoutedEventArgs e)
    {
        if (!IsRecording) { _audio.StopAll(); return; }
        _audio.StopAll();
        var it = _recording; _recording = null;
        if (it == null) return;
        it.Status = "Nové";
        it.AddHistory("Nahraté", S.SelectedMicModel);
        try { _storage.StampIntegrity(it); } catch (Exception ex) { Msg("Kontrolný súčet sa nepodarilo vypočítať: " + ex.Message); _storage.SaveMetadata(it); }
        LoadFolder(it.FullWavPath);
        Msg("Uložené: " + it.FileName);
    }

    private void BtnPlay_Click(object sender, RoutedEventArgs e)
    {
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
        else { try { _audio.RecordHere(); } catch (Exception ex) { Msg("Nahrávanie sa nepodarilo: " + ex.Message); } }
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
    private void LstFolders_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (!_ready || LstFolders.SelectedItem is not FolderCard c) return;
        if (!IsRecording) _audio.StopAll();
        _folderKey = c.Key; LoadFolder();
    }

    private void DgList_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (!_ready || IsRecording) return;
        _audio.StopAll();
        BindDetail(Selected);
    }

    private void DgList_MouseDoubleClick(object s, MouseButtonEventArgs e) { if (Selected != null) BtnPlay_Click(s, e); }
    private void TxtFilter_TextChanged(object s, TextChangedEventArgs e) => LoadFolder();
    private void BtnRefresh_Click(object s, RoutedEventArgs e) => LoadFolder(Selected?.FullWavPath);

    private void BtnToPrepis_Click(object s, RoutedEventArgs e)
    {
        var list = SelectedMany(); if (list.Count == 0) { Msg("Najprv vyberte diktát."); return; }
        if (_folderKey == "prepis") { Msg("Diktát už je v priečinku na prepis."); return; }
        _audio.StopAll();
        foreach (var it in list) { it.AddHistory("Odovzdané do prepisu", "Via.Scripta"); _storage.MoveItemToFolder(it, "prepis"); }
        LoadFolder(); Msg($"Odovzdané Via.Scripta: {list.Count}");
    }

    private void BtnFinished_Click(object s, RoutedEventArgs e)
    {
        var list = SelectedMany(); if (list.Count == 0) { Msg("Najprv vyberte diktát."); return; }
        _audio.StopAll();
        foreach (var it in list) _storage.MoveItemToFolder(it, "finished");
        LoadFolder();
    }

    private void BtnDelete_Click(object s, RoutedEventArgs e)
    {
        var list = SelectedMany(); if (list.Count == 0 || IsRecording) return;
        _audio.StopAll();
        if (_folderKey == "trash")
        {
            if (MessageBox.Show(this, $"Natrvalo zmazať {list.Count} diktátov? Nedá sa to vrátiť.", "Via.Verba", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            foreach (var it in list) _storage.DeletePermanently(it);
        }
        else foreach (var it in list) _storage.MoveItemToFolder(it, "trash");
        LoadFolder();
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

    private void OpenOptions(int tab)
    {
        var dlg = new SettingsWindow(S, tab) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        _settingsService.Save(dlg.Result);
        TxtAuthor.Text = S.DefaultAuthor;
        StartHid(); LoadFolder(Selected?.FullWavPath);
    }

    private void MenuFolders_Click(object s, RoutedEventArgs e) => OpenOptions(0);
    private void MenuDevice_Click(object s, RoutedEventArgs e) => OpenOptions(1);
    private void MenuOptions_Click(object s, RoutedEventArgs e) => OpenOptions(2);
    private void MenuExit_Click(object s, RoutedEventArgs e) => Close();
    private void MenuAbout_Click(object s, RoutedEventArgs e) => MessageBox.Show(this, "Via.Verba\nNáhrada za ODMS Dictation. Neskôr karta Diktovanie vo Via.Scripta.", "O programe");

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
        _mapper = new HidButtonMapper(profile);
        _hid.ReportReceived -= OnHidReport; _hid.ReportReceived += OnHidReport;
        _hid.Error -= OnHidError; _hid.Error += OnHidError;
        var dev = HidDeviceListener.ListDevices(profile.VendorId).FirstOrDefault();
        if (dev == null) { Msg("Mikrofón s tlačidlami sa nenašiel."); return; }
        if (_hid.Start(dev.Path)) { DotMic.Fill = (Brush)FindResource("Ok"); TxtHeaderMic.Text = dev.Name + ": pripravený"; }
        if (profile.Bindings.Count == 0) Msg("Tlačidlá nie sú naučené: Možnosti → Zariadenie.");
    }

    private void OnHidError(string m) => Dispatcher.Invoke(() => { DotMic.Fill = (Brush)FindResource("Rec"); Msg(m); });

    private void OnHidReport(byte[] report)
    {
        var events = _mapper?.Process(report); if (events == null) return;
        foreach (var ev in events.Where(x => x.Pressed)) Dispatcher.Invoke(() => HandleAction(ev.Action));
    }

    private void HandleAction(DictationAction a)
    {
        var rs = new RoutedEventArgs();
        switch (a)
        {
            case DictationAction.Record: BtnRec_Click(this, rs); break;
            case DictationAction.NewDictation: BtnNew_Click(this, rs); break;
            case DictationAction.Stop: BtnStop_Click(this, rs); break;
            case DictationAction.Play: if (_audio.Mode != EngineMode.Playing) BtnPlay_Click(this, rs); break;
            case DictationAction.Pause: _audio.Pause(); break;
            case DictationAction.Rewind: BtnRew_Click(this, rs); break;
            case DictationAction.FastForward: BtnFw_Click(this, rs); break;
            case DictationAction.Index: BtnMarker_Click(this, rs); break;
            case DictationAction.Send: BtnSend_Click(this, rs); break;
        }
    }

    private void HandleHotkey(int id)
    {
        var rs = new RoutedEventArgs();
        switch (id)
        {
            case 1: HandleAction(DictationAction.Record); break;
            case 2: _audio.Pause(); break;
            case 3: BtnStop_Click(this, rs); break;
            case 4: BtnMarker_Click(this, rs); break;
            case 5: BtnSend_Click(this, rs); break;
        }
    }
}
