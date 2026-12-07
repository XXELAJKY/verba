using System;
using System.Collections.Generic;

namespace ViaVerba.Models;

public class DictationMetadata
{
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
}
