using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ViaVerba.Models;
using ViaVerba.Services;

namespace ViaVerba;

public partial class MainWindow : Window
{
    private readonly SettingsService _settingsService = new();
    private readonly DictationStorageService _storage;
    private readonly AudioEngineService _audio = new();
    private readonly GlobalHotkeyService _hotkeys = new();
    private readonly DispatcherTimer _uiTimer = new();
    private readonly ObservableCollection<DictationItem> _items = new();
    private string _currentFolderKey = "folderA";
    private DictationItem? _activeRecordingItem;
    private bool _isDraggingSlider;
    private bool _isInitialized;

    public MainWindow()
    {
        _storage = new DictationStorageService(_settingsService);
        _storage.EnsureSampleDictationIfEmpty();

        InitializeComponent();
        _isInitialized = true;

        CmbAudioDevice.ItemsSource = AudioEngineService.GetInputDevices();
        if (CmbAudioDevice.Items.Count > 0) CmbAudioDevice.SelectedIndex = 0;
        DgDictations.ItemsSource = _items;

        _audio.StateChanged += () => Dispatcher.Invoke(UpdateTransportUi);
        _audio.PlaybackCompleted += () => Dispatcher.Invoke(() => { SldTimeline.Value = 0; TxtFooterStatus.Text = "Prehravanie dokoncene."; });

        _uiTimer.Interval = TimeSpan.FromMilliseconds(100);
        _uiTimer.Tick += UiTimer_Tick;
        _uiTimer.Start();

        SourceInitialized += (_, _) => { _hotkeys.Register(this); _hotkeys.HotkeyPressed += HandleGlobalHotkey; };
        Closing += (_, _) => { _uiTimer.Stop(); _hotkeys.Dispose(); _audio.Dispose(); };

        LoadCurrentFolder();
        UpdateTransportUi();
    }

    private static string FmtSpan(TimeSpan ts)
    {
        if (ts < TimeSpan.Zero) ts = TimeSpan.Zero;
        return $"{(int)ts.TotalHours:00}:{ts.Minutes:00}:{ts.Seconds:00}";
    }

    private void HandleGlobalHotkey(int id)
    {
        switch (id)
        {
            case 1: BtnRec_Click(this, new RoutedEventArgs()); break;
            case 2: BtnStop_Click(this, new RoutedEventArgs()); break;
            case 3: BtnRew_Click(this, new RoutedEventArgs()); break;
            case 4: BtnFw_Click(this, new RoutedEventArgs()); break;
            case 5: BtnMarker_Click(this, new RoutedEventArgs()); break;
        }
    }

    private void UiTimer_Tick(object? sender, EventArgs e)
    {
        if (!_isInitialized) return;
        PbVuMeter.Value = Math.Min(100, _audio.CurrentLevel * 120.0);
        if (_audio.Mode == EngineMode.Recording && _activeRecordingItem != null)
        {
            var pos = _audio.CurrentPosition;
            _activeRecordingItem.DurationSeconds = pos.TotalSeconds;
            TxtLcdTime.Text = $"{FmtSpan(pos)} / {FmtSpan(pos)}";
            SldTimeline.Maximum = Math.Max(1, pos.TotalSeconds);
            SldTimeline.Value = pos.TotalSeconds;
        }
        else if (_audio.Mode == EngineMode.Playing)
        {
            var pos = _audio.CurrentPosition;
            var tot = _audio.TotalDuration;
            TxtLcdTime.Text = $"{FmtSpan(pos)} / {FmtSpan(tot)}";
            if (!_isDraggingSlider && tot.TotalSeconds > 0) { SldTimeline.Maximum = tot.TotalSeconds; SldTimeline.Value = pos.TotalSeconds; }
        }
    }

    private void UpdateTransportUi()
    {
        if (!_isInitialized) return;
        switch (_audio.Mode)
        {
            case EngineMode.Recording: BadgeState.Background = Brushes.Crimson; TxtStateBadge.Text = "NAHRÁVA SA"; break;
            case EngineMode.Playing: BadgeState.Background = Brushes.SeaGreen; TxtStateBadge.Text = "PREHRÁVA SA"; break;
            case EngineMode.PausedRecording:
            case EngineMode.PausedPlaying: BadgeState.Background = Brushes.DarkOrange; TxtStateBadge.Text = "POZASTAVENÉ"; break;
            default: BadgeState.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#23496B")); TxtStateBadge.Text = "PRIPRAVENÉ"; break;
        }
    }

    private void LoadCurrentFolder()
    {
        if (!_isInitialized || _storage == null) return;
        if (TxtCurrentFolderPath != null)
            TxtCurrentFolderPath.Text = _settingsService.GetFolderPathByKey(_currentFolderKey);

        var loaded = _storage.LoadFolderItems(_currentFolderKey);
        var query = TxtSearch?.Text?.Trim() ?? string.Empty;
        _items.Clear();
        foreach (var item in loaded)
        {
            if (!string.IsNullOrEmpty(query) &&
                !(item.FileName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                  item.Author.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                  item.Note.Contains(query, StringComparison.OrdinalIgnoreCase))) continue;
            _items.Add(item);
        }

        if (TxtWorklistStats != null)
            TxtWorklistStats.Text = $"Zaznamov: {_items.Count}";

        if (DgDictations != null && _items.Count > 0 && DgDictations.SelectedItem == null)
            DgDictations.SelectedIndex = 0;
    }

    private DictationItem? SelectedItem => DgDictations?.SelectedItem as DictationItem;

    private void BindDetail(DictationItem? item)
    {
        if (!_isInitialized) return;
        if (item == null) { TxtLcdFile.Text = "-"; TxtLcdTime.Text = "00:00:00 / 00:00:00"; TxtJsonPreview.Text = "{}"; return; }
        TxtLcdFile.Text = item.FileName;
        TxtActiveRecordTitle.Text = $"Aktivny zaznam: {item.FileName}";
        TxtLcdTime.Text = $"00:00:00 / {item.DurationFormatted}";
        SldTimeline.Maximum = Math.Max(1, item.DurationSeconds);
        SldTimeline.Value = 0;
        TxtMetaFileName.Text = item.FileName;
        TxtMetaAuthor.Text = item.Author;
        TxtMetaType.Text = item.RecordType;
        TxtMetaNote.Text = item.Note;
        foreach (ComboBoxItem ci in CmbMetaStatus.Items) if ((string)ci.Content == item.Status) CmbMetaStatus.SelectedItem = ci;
        foreach (ComboBoxItem ci in CmbMetaPriority.Items) if ((string)ci.Content == item.Priority) CmbMetaPriority.SelectedItem = ci;
        TxtJsonPreview.Text = _storage.BuildJsonPreview(item);
    }

    private void BtnRec_Click(object sender, RoutedEventArgs e)
    {
        if (_audio.Mode == EngineMode.Recording) { _audio.Pause(); return; }
        if (_audio.Mode == EngineMode.PausedRecording) { _audio.StartRecording(_activeRecordingItem!.FullWavPath, CmbAudioDevice.SelectedIndex, _settingsService.Current.SampleRate, 1); return; }

        int sampleRate = 16000;
        if (CmbWavFormat.SelectedItem is ComboBoxItem fmtItem && int.TryParse(fmtItem.Tag?.ToString(), out int parsed)) sampleRate = parsed;
        _settingsService.Current.SampleRate = sampleRate;

        var folderKey = _currentFolderKey == "trash" ? "folderA" : _currentFolderKey;
        var fileName = $"Dict_{DateTime.Now:yyyy-MM-dd_HHmmss}.wav";
        var fullPath = Path.Combine(_settingsService.GetFolderPathByKey(folderKey), fileName);

        _activeRecordingItem = new DictationItem
        {
            FullWavPath = fullPath, FileName = fileName, FolderKey = folderKey,
            Status = "Rozpracovane", Priority = "Normalna", Author = _settingsService.Current.DefaultAuthor,
            RecordType = "Novy diktat", FormatLabel = $"WAV {sampleRate / 1000.0:0.#} kHz", CreatedAt = DateTime.Now
        };
        _items.Insert(0, _activeRecordingItem);
        DgDictations.SelectedItem = _activeRecordingItem;
        _audio.StartRecording(fullPath, CmbAudioDevice.SelectedIndex, sampleRate, 1);
        TxtFooterStatus.Text = $"Nahravanie spustene: {fileName}";
    }

    private void BtnPause_Click(object sender, RoutedEventArgs e) => _audio.Pause();

    private void BtnStop_Click(object sender, RoutedEventArgs e)
    {
        bool wasRec = _audio.Mode is EngineMode.Recording or EngineMode.PausedRecording;
        _audio.StopAll();
        if (wasRec && _activeRecordingItem != null)
        {
            _activeRecordingItem.Status = "Nove";
            _storage.SaveMetadata(_activeRecordingItem);
            BindDetail(_activeRecordingItem);
            TxtFooterStatus.Text = $"Ulozene: {_activeRecordingItem.FileName}";
            _activeRecordingItem = null;
        }
    }

    private void BtnPlay_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedItem == null) return;
        if (_audio.Mode is EngineMode.Recording or EngineMode.PausedRecording) BtnStop_Click(sender, e);
        _audio.Play(SelectedItem.FullWavPath);
        TxtFooterStatus.Text = $"Prehrava sa: {SelectedItem.FileName}";
    }

    private void BtnRew_Click(object sender, RoutedEventArgs e) => _audio.SeekRelative(-_settingsService.Current.SeekStepSeconds);
    private void BtnFw_Click(object sender, RoutedEventArgs e) => _audio.SeekRelative(_settingsService.Current.SeekStepSeconds);

    private void BtnMarker_Click(object sender, RoutedEventArgs e)
    {
        var item = _activeRecordingItem ?? SelectedItem;
        if (item == null) return;
        int sec = (int)Math.Floor(_audio.CurrentPosition.TotalSeconds);
        if (!item.IndexMarkersSec.Contains(sec))
        {
            item.IndexMarkersSec.Add(sec);
            item.IndexMarkersSec.Sort();
            _storage.SaveMetadata(item);
            BindDetail(item);
            TxtFooterStatus.Text = $"Znacka v case {FmtSpan(TimeSpan.FromSeconds(sec))}";
        }
    }

    private void SldTimeline_PreviewMouseUp(object sender, MouseButtonEventArgs e) { _isDraggingSlider = false; _audio.SeekAbsolute(TimeSpan.FromSeconds(SldTimeline.Value)); }
    private void CmbSpeed_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (!_isInitialized) return; if (CmbSpeed.SelectedItem is ComboBoxItem ci && float.TryParse(ci.Tag?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float spd)) _audio.SetPlaybackSpeed(spd); }
    private void CmbMicModel_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (!_isInitialized) return; if (CmbMicModel.SelectedItem is ComboBoxItem ci && TxtTopHwStatus != null) TxtTopHwStatus.Text = $"{ci.Content} - F2 HID online"; }
    private void LstFolders_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (!_isInitialized) return; if (LstFolders.SelectedItem is ListBoxItem lbi && lbi.Tag is string k) { _currentFolderKey = k; if (TxtWorklistTitle != null) TxtWorklistTitle.Text = $"Zoznam diktatov - {lbi.Content}"; LoadCurrentFolder(); } }
    private void DgDictations_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (!_isInitialized) return; if (_audio.Mode is EngineMode.Recording or EngineMode.PausedRecording) return; _audio.StopAll(); BindDetail(SelectedItem); }
    private void DgDictations_MouseDoubleClick(object sender, MouseButtonEventArgs e) => BtnPlay_Click(sender, e);
    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e) { if (!_isInitialized) return; LoadCurrentFolder(); }

    private void BtnSaveMeta_Click(object sender, RoutedEventArgs e)
    {
        var item = SelectedItem;
        if (item == null) return;
        item.Author = TxtMetaAuthor.Text.Trim();
        item.RecordType = TxtMetaType.Text.Trim();
        item.Note = TxtMetaNote.Text;
        if (CmbMetaStatus.SelectedItem is ComboBoxItem st) item.Status = st.Content.ToString() ?? item.Status;
        if (CmbMetaPriority.SelectedItem is ComboBoxItem pr) item.Priority = pr.Content.ToString() ?? item.Priority;
        _storage.SaveMetadata(item);
        BindDetail(item);
        TxtFooterStatus.Text = "Metadata ulozene.";
    }

    private List<DictationItem> GetTargets() => _items.Where(x => x.IsSelected).ToList().Count > 0 ? _items.Where(x => x.IsSelected).ToList() : (SelectedItem != null ? new List<DictationItem> { SelectedItem } : new List<DictationItem>());
    private void BtnMoveFinished_Click(object sender, RoutedEventArgs e) { _audio.StopAll(); foreach (var t in GetTargets()) _storage.MoveItemToFolder(t, "finished"); LoadCurrentFolder(); }
    private void BtnMoveArchive_Click(object sender, RoutedEventArgs e) { _audio.StopAll(); foreach (var t in GetTargets()) _storage.MoveItemToFolder(t, "archive"); LoadCurrentFolder(); }
    private void BtnDeleteSelected_Click(object sender, RoutedEventArgs e)
    {
        _audio.StopAll();
        var targets = GetTargets();
        if (targets.Count == 0) return;
        if (_currentFolderKey == "trash") { foreach (var t in targets) _storage.DeletePermanently(t); }
        else { foreach (var t in targets) _storage.MoveItemToFolder(t, "trash"); }
        LoadCurrentFolder();
    }
    private void BtnCleanupOld_Click(object sender, RoutedEventArgs e) { _audio.StopAll(); _storage.ArchiveOldFinishedItems(); LoadCurrentFolder(); }
    private void BtnOpenFolders_Click(object sender, RoutedEventArgs e) { var dlg = new FolderSettingsWindow(_settingsService.Current) { Owner = this }; if (dlg.ShowDialog() == true) { _settingsService.Save(dlg.ResultSettings); LoadCurrentFolder(); } }
    private void BtnRefresh_Click(object sender, RoutedEventArgs e) => LoadCurrentFolder();
}
