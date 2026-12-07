using System;
using System.Collections.Generic;

namespace ViaVerba.Models;

public class HistoryEntry
{
    public DateTime At { get; set; } = DateTime.Now;
    public string Event { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
}

/// <summary>Subor vlastnosti (.json) vedla WAV. Cita ho Via.Verba, Via.Scripta (prepis, davka) aj cloudovy tok. Pole sa len pridavaju, SchemaVersion sa zvysuje pri zmene vyznamu.</summary>
public class DictationMetadata
{
    public const int CurrentSchema = 1;
    public int SchemaVersion { get; set; } = CurrentSchema;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string DeviceModel { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public List<HistoryEntry> History { get; set; } = new();
    public string FileName { get; set; } = string.Empty;
    public string FolderKey { get; set; } = "folderA";
    public string Status { get; set; } = "Nove";
    public string Priority { get; set; } = "Normalna";
    public string Author { get; set; } = "Autor Test";
    public string RecordType { get; set; } = "Diktat";
    public string Note { get; set; } = string.Empty;
    public int SampleRate { get; set; } = 16000;
    public int Channels { get; set; } = 1;
    public double DurationSeconds { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public List<int> IndexMarkersSec { get; set; } = new();
    /// <summary>Odkial bol diktat presunuty do Kosa (kvoli obnoveniu).</summary>
    public string? TrashedFromKey { get; set; }
    public string? TrashedFromDir { get; set; }
    public DateTime? TrashedAt { get; set; }
    /// <summary>Kedy sa diktat dostal do aktualneho priecinka (pre archivaciu).</summary>
    public DateTime? InFolderSince { get; set; }
}
