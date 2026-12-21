using System.Security.Cryptography;
using System.Text.Json;

namespace ViaVerba.Updates;

/// <summary>Obsah suboru latest.json zo zverejneneho vydania na GitHube (verzia, instalator, SHA-256).</summary>
public sealed class UpdateInfo
{
    /// <summary>Povolena adresa instalatora: len vydania tohto repozitara cez HTTPS.</summary>
    public const string ReleasePrefix = "https://github.com/XXELAJKY/verba/releases/download/";
    /// <summary>Stranka vydani (pre ZIP/prenosnu verziu, ktora sa neaktualizuje sama).</summary>
    public const string ReleasesPage = "https://github.com/XXELAJKY/verba/releases/latest";
    /// <summary>Stala adresa suboru verzie: GitHub presmeruje na posledne vydanie.</summary>
    public const string FeedUrl = ReleasesPage + "/download/latest.json";

    public string Version { get; init; } = "";
    public string Url { get; init; } = "";
    public string Sha256 { get; init; } = "";
    public string Notes { get; init; } = "";

    /// <summary>Nacita latest.json. Vrati null, ak je neplatny alebo ukazuje mimo povoleneho repozitara.</summary>
    public static UpdateInfo? Parse(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            var r = d.RootElement;
            string Get(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            var u = new UpdateInfo { Version = Get("version"), Url = Get("url"), Sha256 = Get("sha256").Trim().ToLowerInvariant(), Notes = Get("notes") };
            if (u.Version.Length == 0 || u.NumericVersion() == null) return null;
            if (!u.Url.StartsWith(ReleasePrefix, StringComparison.OrdinalIgnoreCase) || !u.Url.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
            return u;
        }
        catch { return null; }
    }

    /// <summary>Cisla verzie bez pripony ("0.8.13-AI" -> 0.8.13) alebo null.</summary>
    public Version? NumericVersion() => ParseVersion(Version);

    public static Version? ParseVersion(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return null;
        var core = v.Trim().TrimStart('v', 'V').Split('-', '+')[0];
        var parts = core.Split('.');
        if (parts.Length is < 2 or > 4 || parts.Any(p => !int.TryParse(p, out var n) || n < 0)) return null;
        var n2 = parts.Select(int.Parse).ToList();
        while (n2.Count < 3) n2.Add(0);
        return new Version(n2[0], n2[1], n2[2], n2.Count > 3 ? n2[3] : 0);
    }

    /// <summary>True, ak je ponukana verzia vyssia ako aktualna (porovnavaju sa cisla, nie datumy).</summary>
    public static bool IsNewer(string? offered, string? current)
    {
        var a = ParseVersion(offered); var b = ParseVersion(current);
        return a != null && b != null && a > b;
    }

    /// <summary>Over SHA-256 stiahnuteho suboru. Prazdny odtlacok v latest.json = nekontroluje sa.</summary>
    public static bool VerifySha256(string path, string expectedHex)
    {
        if (string.IsNullOrWhiteSpace(expectedHex)) return true;
        using var fs = File.OpenRead(path);
        var hex = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
        return string.Equals(hex, expectedHex.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Parametre tichej instalacie Inno Setup; vsetkym pouzivatelom (Program Files) alebo len aktualnemu.</summary>
    public static string[] InstallerArgs(string exePath)
    {
        bool allUsers = exePath.Contains(@"\Program Files", StringComparison.OrdinalIgnoreCase);
        return new[] { "/SILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/CLOSEAPPLICATIONS", "/VVRESTART=1", allUsers ? "/ALLUSERS" : "/CURRENTUSER" };
    }
}
