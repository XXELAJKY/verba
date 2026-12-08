using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using ViaVerba.Models;

namespace ViaVerba.Ai;

public enum TranscriptStatus { Waiting, Transcribing, Correcting, WaitingBatch, Review, Draft, Done, Error, Paused }

/// <summary>
/// Prepis jedného diktátu: zdrojová nahrávka, surový prepis, výsledok opravy (časti a zmeny) a stav.
/// Ukladá sa ako JSON do 03_Rozpracovane (rozpracovaný text ako RTF vedľa neho).
/// </summary>
public class TranscriptJob
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string WavPath { get; set; } = "";
    public string DictationFile { get; set; } = "";
    /// <summary>Id diktátu (z jeho .json): prepojenie prepisu s diktátom aj po presune súboru.</summary>
    public string DictationId { get; set; } = "";
    public string Author { get; set; } = "";
    public string WorkType { get; set; } = "";
    public string Patient { get; set; } = "";
    public string Template { get; set; } = "";
    /// <summary>Služba alebo kombinácia (azure+claude, whisper, live+claude…).</summary>
    public string Choice { get; set; } = "";
    public bool Live { get; set; }
    public TranscriptStatus Status { get; set; } = TranscriptStatus.Waiting;
    public string? Error { get; set; }
    public ServiceErrorKind? ErrorKind { get; set; }
    public int Attempts { get; set; }
    public string RawText { get; set; } = "";
    public AiCorrectionResult? Result { get; set; }
    /// <summary>Text po oprave AI (na samoučenie: porovná sa s textom, ktorý lekár uložil).</summary>
    public string AiText { get; set; } = "";
    public string? ClaudeBatchId { get; set; }
    public string? OutputDocx { get; set; }
    public bool SentToNis { get; set; }
    public double DurationSeconds { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public List<HistoryEntry> History { get; set; } = new();

    public void AddHistory(string ev, string detail = "") { History.Add(new HistoryEntry { Event = ev, Detail = detail }); UpdatedAt = DateTime.Now; }

    [JsonIgnore] public string StatusTitle => Status switch
    {
        TranscriptStatus.Waiting => "Čaká", TranscriptStatus.Transcribing => "Prepisuje sa", TranscriptStatus.Correcting => "Opravuje sa AI",
        TranscriptStatus.WaitingBatch => "Čaká na dávku Claude", TranscriptStatus.Review => "Na kontrolu", TranscriptStatus.Draft => "Rozpracované",
        TranscriptStatus.Done => "Hotové", TranscriptStatus.Error => "Chyba", TranscriptStatus.Paused => "Pozastavené", _ => Status.ToString()
    };

    [JsonIgnore] public string Title => string.IsNullOrWhiteSpace(Patient) ? Path.GetFileNameWithoutExtension(DictationFile) : Patient;
    [JsonIgnore] public bool IsBusy => Status is TranscriptStatus.Waiting or TranscriptStatus.Transcribing or TranscriptStatus.Correcting or TranscriptStatus.WaitingBatch;
    [JsonIgnore] public int PendingChanges => Result?.Changes.Count(c => c.Accepted == null) ?? 0;
}

/// <summary>Úložisko prepisov v 03_Rozpracovane (JSON + RTF) a výstup .docx do 02_Hotove_Prepisy.</summary>
public class TranscriptStore
{
    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    private readonly Func<AiSettings> _settings;
    private readonly object _lock = new();
    public TranscriptStore(Func<AiSettings> settings) => _settings = settings;

    public string WorkDir { get { var d = _settings().WorkTranscriptsPath; Directory.CreateDirectory(d); return d; } }
    public string DoneDir { get { var d = _settings().FinishedTranscriptsPath; Directory.CreateDirectory(d); return d; } }
    public string JsonPath(TranscriptJob j) => Path.Combine(WorkDir, j.Id + ".prepis.json");
    public string RtfPath(TranscriptJob j) => Path.Combine(WorkDir, j.Id + ".rtf");

    public List<TranscriptJob> LoadAll()
    {
        var list = new List<TranscriptJob>();
        foreach (var f in Directory.EnumerateFiles(WorkDir, "*.prepis.json"))
        {
            try { if (JsonSerializer.Deserialize<TranscriptJob>(File.ReadAllText(f), Opts) is { } j) list.Add(j); } catch { }
        }
        return list.OrderByDescending(j => j.CreatedAt).ToList();
    }

    public void Save(TranscriptJob j)
    {
        lock (_lock)
        {
            j.UpdatedAt = DateTime.Now;
            var path = JsonPath(j); var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(j, Opts));
            File.Move(tmp, path, true);
        }
    }

    public void Delete(TranscriptJob j)
    {
        try { File.Delete(JsonPath(j)); } catch { }
        try { File.Delete(RtfPath(j)); } catch { }
    }

    /// <summary>Názov výstupu: Priezvisko_Meno.docx (bez titulov a diakritiky v názve sa nemení), pri kolízii s dátumom.</summary>
    public string OutputPathFor(TranscriptJob j, string ext = ".docx")
    {
        var name = FileNameFor(j.Patient, Path.GetFileNameWithoutExtension(j.DictationFile));
        var path = Path.Combine(DoneDir, name + ext);
        if (File.Exists(path) && !string.Equals(path, j.OutputDocx, StringComparison.OrdinalIgnoreCase))
        {
            path = _settings().AddDateOnCollision ? Path.Combine(DoneDir, $"{name}_{DateTime.Now:yyyy-MM-dd_HHmm}{ext}") : path;
            int k = 2; var basePath = path;
            while (File.Exists(path) && !string.Equals(path, j.OutputDocx, StringComparison.OrdinalIgnoreCase))
                path = Path.Combine(DoneDir, Path.GetFileNameWithoutExtension(basePath) + $"_{k++}{ext}");
        }
        return path;
    }

    /// <summary>Oprava hotového prepisu: nová verzia vedľa pôvodnej (Novak_Jan.docx → Novak_Jan_v2.docx, _v3…), pôvodná sa nikdy neprepíše.</summary>
    public static string NextVersionPath(string path)
    {
        var dir = Path.GetDirectoryName(path) ?? ""; var ext = Path.GetExtension(path);
        var stem = Path.GetFileNameWithoutExtension(path);
        var m = System.Text.RegularExpressions.Regex.Match(stem, @"^(.*)_v(\d+)$");
        var baseName = m.Success ? m.Groups[1].Value : stem;
        int v = m.Success ? int.Parse(m.Groups[2].Value) + 1 : 2;
        string p;
        while (File.Exists(p = Path.Combine(dir, $"{baseName}_v{v}{ext}"))) v++;
        return p;
    }

    /// <summary>Náhľad názvu výstupu pre UI a či už taký súbor existuje.</summary>
    public (string Name, bool Exists) PreviewName(string? patient, string fallback)
    {
        var name = FileNameFor(patient, fallback) + ".docx";
        return (name, File.Exists(Path.Combine(DoneDir, name)));
    }

    public static string FileNameFor(string? patient, string fallback)
    {
        var parts = (patient ?? "").Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !p.Contains('.') && p.Length > 1).ToList();
        string name = parts.Count >= 2 ? parts[^1] + "_" + string.Join("_", parts.Take(parts.Count - 1)) : parts.Count == 1 ? parts[0] : fallback;
        name = Anonymizer.RemoveDiacritics(name);   // Novák Ján → Novak_Jan.docx (ako Via.Scripta)
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "Prepis" : name;
    }
}
