using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using NAudio.Wave;
using ViaVerba.Models;

namespace ViaVerba.Services;

public class DictationStorageService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private readonly SettingsService _settings;

    public DictationStorageService(SettingsService settings) => _settings = settings;

    public List<DictationItem> LoadFolderItems(string folderKey)
    {
        var dir = _settings.GetFolderPathByKey(folderKey);
        Directory.CreateDirectory(dir);
        var opt = folderKey == "archive" ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        return Directory.EnumerateFiles(dir, "*.wav", opt)
            .OrderByDescending(File.GetCreationTime)
            .Select(w => LoadSingleItem(w, folderKey))
            .ToList();
    }

    public DictationItem LoadSingleItem(string wavPath, string folderKey)
    {
        var jsonPath = Path.ChangeExtension(wavPath, ".json");
        DictationMetadata? meta = null;
        if (File.Exists(jsonPath))
        {
            try { meta = JsonSerializer.Deserialize<DictationMetadata>(File.ReadAllText(jsonPath)); } catch { }
        }

        double durationSec = meta?.DurationSeconds ?? 0;
        string fmtLabel = meta != null ? $"WAV {meta.SampleRate / 1000.0:0.#} kHz" : "WAV";

        if (durationSec <= 0 && File.Exists(wavPath))
        {
            try
            {
                using var reader = new WaveFileReader(wavPath);
                durationSec = reader.TotalTime.TotalSeconds;
                fmtLabel = $"WAV {reader.WaveFormat.SampleRate / 1000.0:0.#} kHz";
            }
            catch { durationSec = 0; }
        }

        return new DictationItem
        {
            FullWavPath = wavPath,
            FolderKey = folderKey,
            FileName = Path.GetFileName(wavPath),
            Status = meta?.Status ?? (folderKey == "finished" ? "Spracovane" : folderKey == "archive" ? "Archivovane" : "Nove"),
            Priority = meta?.Priority ?? "Normalna",
            Author = meta?.Author ?? _settings.Current.DefaultAuthor,
            RecordType = meta?.RecordType ?? "Diktat",
            Note = meta?.Note ?? string.Empty,
            DurationSeconds = durationSec,
            FormatLabel = fmtLabel,
            CreatedAt = meta?.CreatedAt ?? File.GetCreationTime(wavPath),
            IndexMarkersSec = meta?.IndexMarkersSec ?? new List<int>(),
            Id = meta?.Id ?? Guid.NewGuid().ToString("N"),
            DeviceModel = meta?.DeviceModel ?? string.Empty,
            Sha256 = meta?.Sha256 ?? string.Empty,
            History = meta?.History ?? new List<HistoryEntry>()
        };
    }

    /// <summary>Spocita SHA-256 WAV a ulozi ho do vlastnosti (kontrola nezmenenosti pri prenose do prepisu a cloudu).</summary>
    public void StampIntegrity(DictationItem item)
    {
        using var f = File.OpenRead(item.FullWavPath);
        item.Sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(f)).ToLowerInvariant();
        SaveMetadata(item);
    }

    public void SaveMetadata(DictationItem item)
    {
        File.WriteAllText(item.FullJsonPath, BuildJsonPreview(item));
    }

    public string BuildJsonPreview(DictationItem item)
    {
        var meta = new DictationMetadata
        {
            FileName = item.FileName,
            FolderKey = item.FolderKey,
            Status = item.Status,
            Priority = item.Priority,
            Author = item.Author,
            RecordType = item.RecordType,
            Note = item.Note,
            SampleRate = _settings.Current.SampleRate,
            Channels = _settings.Current.Channels,
            DurationSeconds = Math.Round(item.DurationSeconds, 2),
            CreatedAt = item.CreatedAt,
            IndexMarkersSec = item.IndexMarkersSec,
            Id = item.Id,
            DeviceModel = item.DeviceModel,
            Sha256 = item.Sha256,
            History = item.History
        };
        return JsonSerializer.Serialize(meta, JsonOpts);
    }

    public void MoveItemToFolder(DictationItem item, string targetFolderKey)
    {
        string targetDir = _settings.GetFolderPathByKey(targetFolderKey);
        if (targetFolderKey == "archive") targetDir = Path.Combine(targetDir, item.CreatedAt.ToString("yyyy-MM"));
        Directory.CreateDirectory(targetDir);

        var destWav = Path.Combine(targetDir, Path.GetFileName(item.FullWavPath));
        if (string.Equals(item.FullWavPath, destWav, StringComparison.OrdinalIgnoreCase)) return;

        if (File.Exists(destWav))
        {
            destWav = Path.Combine(targetDir, $"{Path.GetFileNameWithoutExtension(destWav)}_{DateTime.Now:HHmmss}.wav");
        }

        var oldJson = item.FullJsonPath;
        File.Move(item.FullWavPath, destWav);
        item.FullWavPath = destWav;
        item.FileName = Path.GetFileName(destWav);
        item.FolderKey = targetFolderKey;
        item.AddHistory("Presunute", targetFolderKey);

        if (targetFolderKey == "finished") item.Status = "Spracovane";
        if (targetFolderKey == "prepis") item.Status = "Caka na prepis";
        if (targetFolderKey == "archive") item.Status = "Archivovane";

        if (File.Exists(oldJson))
        {
            var destJson = Path.ChangeExtension(destWav, ".json");
            if (File.Exists(destJson)) File.Delete(destJson);
            File.Move(oldJson, destJson);
        }
        SaveMetadata(item);
    }

    public void DeletePermanently(DictationItem item)
    {
        if (File.Exists(item.FullWavPath)) File.Delete(item.FullWavPath);
        if (File.Exists(item.FullJsonPath)) File.Delete(item.FullJsonPath);
    }

    public int ArchiveOldFinishedItems()
    {
        var finishedItems = LoadFolderItems("finished");
        var cutoff = DateTime.Now.AddDays(-Math.Max(1, _settings.Current.RetentionDays));
        int count = 0;
        foreach (var item in finishedItems)
        {
            if (item.CreatedAt <= cutoff || item.Status == "Spracovane")
            {
                MoveItemToFolder(item, "archive");
                count++;
            }
        }
        return count;
    }

    public void EnsureSampleDictationIfEmpty()
    {
        var folderA = _settings.Current.FolderAPath;
        Directory.CreateDirectory(folderA);
        if (Directory.EnumerateFiles(folderA, "*.wav").Any()) return;

        var samplePath = Path.Combine(folderA, $"Dict_{DateTime.Now:yyyy-MM-dd_HHmm}_Ukazka.wav");
        var format = new WaveFormat(16000, 16, 1);
        using (var writer = new WaveFileWriter(samplePath, format))
        {
            var buffer = new byte[format.AverageBytesPerSecond * 6];
            writer.Write(buffer, 0, buffer.Length);
        }

        var item = new DictationItem
        {
            FullWavPath = samplePath,
            FileName = Path.GetFileName(samplePath),
            FolderKey = "folderA",
            Status = "Nove",
            Priority = "Statim (!)",
            Author = _settings.Current.DefaultAuthor,
            RecordType = "MR Mozog (ukazka)",
            Note = "Ukazkovy WAV zaznam na otestovanie prehravania, REW/FW a znaciek.",
            DurationSeconds = 6,
            FormatLabel = "WAV 16 kHz",
            CreatedAt = DateTime.Now,
            IndexMarkersSec = new List<int> { 2, 4 }
        };
        SaveMetadata(item);
    }
}
