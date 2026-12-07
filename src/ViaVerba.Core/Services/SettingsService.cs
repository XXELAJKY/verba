using System;
using System.IO;
using System.Text.Json;
using ViaVerba.Models;

namespace ViaVerba.Services;

public class SettingsService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private readonly string _settingsFilePath;
    public AppSettings Current { get; private set; }

    public SettingsService()
    {
        var appDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ViaVerba");
        Directory.CreateDirectory(appDir);
        _settingsFilePath = Path.Combine(appDir, "settings.json");
        Current = Load();
        EnsureDirectories();
    }

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(_settingsFilePath))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_settingsFilePath));
                if (loaded != null) return loaded;
            }
        }
        catch { }
        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        Current = settings;
        EnsureDirectories();
        File.WriteAllText(_settingsFilePath, JsonSerializer.Serialize(Current, JsonOpts));
    }

    public void EnsureDirectories()
    {
        Directory.CreateDirectory(Current.MainDictationPath);
        Directory.CreateDirectory(Current.FolderAPath);
        Directory.CreateDirectory(Current.FolderBPath);
        Directory.CreateDirectory(Current.FinishedPath);
        Directory.CreateDirectory(Current.ArchivePath);
        Directory.CreateDirectory(Current.TrashPath);
        Directory.CreateDirectory(Current.PrepisInputPath);
    }

    public string GetFolderPathByKey(string key) => key switch
    {
        "folderA" => Current.FolderAPath,
        "folderB" => Current.FolderBPath,
        "finished" => Current.FinishedPath,
        "archive" => Current.ArchivePath,
        "trash" => Current.TrashPath,
        "prepis" => Current.PrepisInputPath,
        _ => Current.FolderAPath
    };
}
