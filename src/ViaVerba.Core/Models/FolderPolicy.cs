using System.Text.Json.Serialization;

namespace ViaVerba.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DeleteMode { ToTrash, Permanent }

/// <summary>Kam ide ukonceny / hotovy diktat. Plati vzdy len jeden ciel.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FinishTarget { Finished, Prepis, Fons }

/// <summary>Nastavenia jedneho priecinka (ako v ODMS): archivacia, mazanie, kos.</summary>
public class FolderPolicy
{
    public string Key { get; set; } = "";
    public string DisplayName { get; set; } = "";
    /// <summary>Automaticky presuvat do Archivu diktaty, ktore v priecinku lezia dlhsie ako ArchiveAfterDays.</summary>
    public bool AutoArchive { get; set; }
    public int ArchiveAfterDays { get; set; } = 30;
    public DeleteMode Delete { get; set; } = DeleteMode.ToTrash;
    /// <summary>Len pre Kos: po kolkych dnoch sa diktaty natrvalo zmazu. 0 = nikdy.</summary>
    public int EmptyTrashAfterDays { get; set; }

    public static List<FolderPolicy> Defaults() => new()
    {
        new() { Key = "folderA", DisplayName = "Priečinok A" },
        new() { Key = "folderB", DisplayName = "Priečinok B" },
        new() { Key = "prepis", DisplayName = "Na prepis · Via.Scripta" },
        new() { Key = "finished", DisplayName = "Hotové", AutoArchive = true, ArchiveAfterDays = 30 },
        new() { Key = "archive", DisplayName = "Archív" },
        new() { Key = "trash", DisplayName = "Kôš", Delete = DeleteMode.Permanent },
    };
}

public static class DictationStatus
{
    /// <summary>Porovnanie stavu bez diakritiky a velkosti pismen ("Nové" == "Nove").</summary>
    public static string Norm(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var d = s.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder();
        foreach (var c in d) if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString().Trim();
    }

    /// <summary>Este nespracovany diktat: automaticky sa nikdy nearchivuje ani nemaze.</summary>
    public static bool IsPending(string? status) => Norm(status) is "nove" or "rozpracovane" or "caka na prepis" or "";
}
