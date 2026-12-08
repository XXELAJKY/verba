using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;

namespace ViaVerba.Models;

public class DictationItem : INotifyPropertyChanged
{
    private bool _isSelected;
    private string _fileName = string.Empty;
    private string _status = "Nove";
    private string _priority = "Normalna";
    private string _author = "Autor Test";
    private string _recordType = "Diktat";
    private string _note = string.Empty;
    private double _durationSeconds;

    public string FullWavPath { get; set; } = string.Empty;
    public string FullJsonPath => Path.ChangeExtension(FullWavPath, ".json");
    public string FolderKey { get; set; } = "folderA";
    public string FormatLabel { get; set; } = "WAV 16 kHz";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public List<int> IndexMarkersSec { get; set; } = new();
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string DeviceModel { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public List<HistoryEntry> History { get; set; } = new();
    public string? TrashedFromKey { get; set; }
    public string? TrashedFromDir { get; set; }
    public DateTime? TrashedAt { get; set; }
    public DateTime? InFolderSince { get; set; }
    public bool IsPending => DictationStatus.IsPending(Status);
    public void AddHistory(string ev, string detail = "") => History.Add(new HistoryEntry { Event = ev, Detail = detail });

    public bool IsSelected { get => _isSelected; set { _isSelected = value; OnPropertyChanged(); } }
    private string _transcriptState = string.Empty;
    /// <summary>Stav prepisu tohto diktátu (stĺpec Prepis); neukladá sa, dopočíta sa z karty Prepis.</summary>
    public string TranscriptState { get => _transcriptState; set { if (_transcriptState != value) { _transcriptState = value; OnPropertyChanged(); } } }
    private string _transcriptTip = string.Empty;
    /// <summary>Text chyby alebo upozornenie k prepisu (tooltip stĺpca Prepis).</summary>
    public string TranscriptTip { get => _transcriptTip; set { if (_transcriptTip != value) { _transcriptTip = value; OnPropertyChanged(); } } }
    public string FileName { get => _fileName; set { _fileName = value; OnPropertyChanged(); } }
    public string Status { get => _status; set { _status = value; OnPropertyChanged(); } }
    public string Priority { get => _priority; set { _priority = value; OnPropertyChanged(); } }
    public string Author { get => _author; set { _author = value; OnPropertyChanged(); } }
    public string RecordType { get => _recordType; set { _recordType = value; OnPropertyChanged(); } }
    public string Note { get => _note; set { _note = value; OnPropertyChanged(); } }
    public double DurationSeconds
    {
        get => _durationSeconds;
        set { _durationSeconds = value; OnPropertyChanged(); OnPropertyChanged(nameof(DurationFormatted)); }
    }
    public string DurationFormatted
    {
        get
        {
            var ts = TimeSpan.FromSeconds(Math.Max(0, DurationSeconds));
            return $"{(int)ts.TotalHours:00}:{ts.Minutes:00}:{ts.Seconds:00}";
        }
    }
    public string CreatedFormatted => CreatedAt.ToString("dd.MM.yyyy HH:mm");

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? prop = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}
