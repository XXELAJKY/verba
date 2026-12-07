using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using ViaVerba.Models;

namespace ViaVerba.Odms;

public enum FindingKind { Folder, Email, Ftp, Author, Other }
public enum FolderRole { None, A, B, Finished, Archive, Trash, Prepis }

public class OdmsFinding
{
    public string Source { get; set; } = "";
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public FindingKind Kind { get; set; }
    public FolderRole SuggestedRole { get; set; }
    public bool Exists { get; set; }
}

public class OdmsScanResult
{
    public List<OdmsFinding> Findings { get; } = new();
    public List<string> Notes { get; } = new();
    public int FilesScanned { get; set; }
    public int RegistryValuesScanned { get; set; }
}

public interface IRegistrySource { IEnumerable<(string Path, string Name, string Value)> ReadAll(); }

[SupportedOSPlatform("windows")]
public sealed class WindowsRegistrySource : IRegistrySource
{
    private static readonly string[] Roots = { @"Software\Olympus", @"Software\OM Digital Solutions", @"Software\OM SYSTEM", @"Software\WOW6432Node\Olympus", @"Software\WOW6432Node\OM Digital Solutions" };

    public IEnumerable<(string Path, string Name, string Value)> ReadAll()
    {
        foreach (var hive in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
            foreach (var root in Roots)
            {
                Microsoft.Win32.RegistryKey? k = null;
                try { k = hive.OpenSubKey(root); } catch { }
                if (k == null) continue;
                foreach (var r in Walk(k, hive.Name + "\\" + root, 0)) yield return r;
                k.Dispose();
            }
    }

    private static IEnumerable<(string, string, string)> Walk(Microsoft.Win32.RegistryKey key, string path, int depth)
    {
        string[] names; string[] subs;
        try { names = key.GetValueNames(); subs = key.GetSubKeyNames(); } catch { yield break; }
        foreach (var n in names)
        {
            string? v = null;
            try { if (key.GetValueKind(n) is Microsoft.Win32.RegistryValueKind.String or Microsoft.Win32.RegistryValueKind.ExpandString) v = key.GetValue(n)?.ToString(); } catch { }
            if (!string.IsNullOrWhiteSpace(v)) yield return (path, n, v!);
        }
        if (depth >= 6) yield break;
        foreach (var s in subs)
        {
            Microsoft.Win32.RegistryKey? sub = null;
            try { sub = key.OpenSubKey(s); } catch { }
            if (sub == null) continue;
            foreach (var r in Walk(sub, path + "\\" + s, depth + 1)) yield return r;
            sub.Dispose();
        }
    }
}

/// <summary>
/// Hlada nastavenia ODMS v obvyklych suboroch a registri a vybera z nich cesty k priecinkom a cielom odoslania. Len cita, ODMS nemeni.
/// Hodnoty, ktorych nazov vyzera ako heslo, sa NIKDY neprecitaju ani nezobrazia.
/// </summary>
public static class OdmsSettingsScanner
{
    private static readonly Regex Secret = new(@"pass|pwd|secret|token|credential|license|serial|key$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex IniLine = new(@"^\s*([^=;#\[\]]+?)\s*=\s*(.*?)\s*$", RegexOptions.Compiled);
    private static readonly Regex XmlElem = new(@"<([A-Za-z0-9_.\-]+)[^>/]*>([^<]+)</\1>", RegexOptions.Compiled);
    private static readonly Regex XmlAttr = new(@"([A-Za-z0-9_.\-]+)\s*=\s*""([^""]*)""", RegexOptions.Compiled);
    private static readonly Regex WinPath = new(@"^(?:[A-Za-z]:\\|\\\\)[^<>|""?*\r\n]+$", RegexOptions.Compiled);
    private static readonly string[] Extensions = { ".ini", ".xml", ".config", ".json", ".txt", ".cfg" };

    public static IEnumerable<string> DefaultFileRoots()
    {
        var names = new[] { "Olympus", "OM Digital Solutions", "OM SYSTEM", "ODMS" };
        foreach (var sf in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.CommonApplicationData })
            foreach (var n in names) yield return Path.Combine(Environment.GetFolderPath(sf), n);
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ODMS");
    }

    public static OdmsScanResult Scan(IEnumerable<string> fileRoots, IRegistrySource? registry, CancellationToken ct = default)
    {
        var res = new OdmsScanResult();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string source, string key, string value)
        {
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(value) || Secret.IsMatch(key)) return;
            value = Environment.ExpandEnvironmentVariables(value.Trim().Trim('"'));
            var kind = Classify(key, value);
            if (kind == FindingKind.Other) return;
            if (!seen.Add(kind + "|" + value)) return;
            bool exists = kind == FindingKind.Folder && Directory.Exists(value);
            res.Findings.Add(new OdmsFinding { Source = source, Key = key, Value = value, Kind = kind, Exists = exists, SuggestedRole = kind == FindingKind.Folder ? SuggestRole(key, source, value) : FolderRole.None });
        }

        int files = 0;
        foreach (var root in fileRoots.Where(Directory.Exists))
        {
            IEnumerable<string> list;
            try { list = Directory.EnumerateFiles(root, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true }); }
            catch { continue; }
            foreach (var f in list)
            {
                ct.ThrowIfCancellationRequested();
                if (files >= 300) { res.Notes.Add("Prehladanych je len prvych 300 suborov."); break; }
                if (!Extensions.Contains(Path.GetExtension(f).ToLowerInvariant())) continue;
                try { if (new FileInfo(f).Length > 2_000_000) continue; } catch { continue; }
                string text; try { text = File.ReadAllText(f); } catch { continue; }
                files++;
                foreach (var line in text.Split('\n'))
                {
                    var m = IniLine.Match(line);
                    if (m.Success && !line.TrimStart().StartsWith('<')) Add(f, m.Groups[1].Value, m.Groups[2].Value);
                    foreach (Match x in XmlElem.Matches(line)) Add(f, x.Groups[1].Value, x.Groups[2].Value);
                    foreach (Match x in XmlAttr.Matches(line)) Add(f, x.Groups[1].Value, x.Groups[2].Value);
                }
            }
        }
        res.FilesScanned = files;

        if (registry != null)
            foreach (var (path, name, value) in registry.ReadAll())
            {
                ct.ThrowIfCancellationRequested();
                res.RegistryValuesScanned++;
                Add(path, name, value);
            }

        if (res.Findings.Count == 0) res.Notes.Add("Nenasli sa ziadne nastavenia ODMS. Ak ODMS pouzivate, nastavenia moze drzat na inom mieste (napr. na serveri).");
        return res;
    }

    public static FindingKind Classify(string key, string value)
    {
        if (!Secret.IsMatch(key) && (WinPath.IsMatch(value) || (value.StartsWith('/') && Directory.Exists(value)))) return FindingKind.Folder;
        if (Regex.IsMatch(key, "ftp", RegexOptions.IgnoreCase) && Regex.IsMatch(value, @"^(ftp|ftps|sftp)://|^[\w.\-]+\.[A-Za-z]{2,}", RegexOptions.IgnoreCase)) return FindingKind.Ftp;
        if (Regex.IsMatch(key, "smtp|mailserver|mail_server|mailhost", RegexOptions.IgnoreCase) && Regex.IsMatch(value, @"^[\w.\-]+\.[A-Za-z]{2,}$")) return FindingKind.Email;
        if (Regex.IsMatch(key, @"^(author|authorid|author_id|authorname|user_?name)$", RegexOptions.IgnoreCase) && value.Length is > 0 and < 60) return FindingKind.Author;
        return FindingKind.Other;
    }

    public static FolderRole SuggestRole(string key, string source, string value)
    {
        var s = (key + " " + Path.GetFileName(value.TrimEnd('\\', '/')) + " " + source).ToLowerInvariant();
        if (s.Contains("finish")) return FolderRole.Finished;
        if (s.Contains("archiv") || s.Contains("backup")) return FolderRole.Archive;
        if (s.Contains("trash") || s.Contains("recycle") || s.Contains("delete")) return FolderRole.Trash;
        if (s.Contains("foldera") || s.Contains("folder a") || s.Contains("folder_a")) return FolderRole.A;
        if (s.Contains("folderb") || s.Contains("folder b") || s.Contains("folder_b")) return FolderRole.B;
        return FolderRole.None;
    }

    /// <summary>Prevezme vybrane nalezy do nastaveni (priecinky a autor). E-mail a FTP sa len zobrazia, nastavuju sa v Odoslani.</summary>
    public static void Apply(AppSettings s, IEnumerable<(OdmsFinding Finding, FolderRole Role)> chosen)
    {
        foreach (var (f, role) in chosen)
        {
            if (f.Kind == FindingKind.Author) { s.DefaultAuthor = f.Value; continue; }
            if (f.Kind != FindingKind.Folder) continue;
            switch (role)
            {
                case FolderRole.A: s.FolderAPath = f.Value; break;
                case FolderRole.B: s.FolderBPath = f.Value; break;
                case FolderRole.Finished: s.FinishedPath = f.Value; break;
                case FolderRole.Archive: s.ArchivePath = f.Value; break;
                case FolderRole.Trash: s.TrashPath = f.Value; break;
                case FolderRole.Prepis: s.PrepisInputPath = f.Value; break;
            }
        }
    }

    /// <summary>Diagnosticky vypis na poslanie vyvojarovi: bez mena pouzivatela, e-mailov, adries serverov a hesiel.</summary>
    public static string BuildReport(OdmsScanResult r)
    {
        var user = Environment.UserName;
        string Mask(string v) => string.IsNullOrEmpty(user) ? v : Regex.Replace(v, Regex.Escape(user), "<USER>", RegexOptions.IgnoreCase);
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Via.Verba: diagnostika nastaveni ODMS, {DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"Prehladane subory: {r.FilesScanned}, hodnoty registra: {r.RegistryValuesScanned}");
        foreach (var n in r.Notes) sb.AppendLine("Poznamka: " + n);
        sb.AppendLine();
        foreach (var f in r.Findings)
        {
            var value = f.Kind is FindingKind.Folder ? Mask(f.Value) : "(skryte)";
            sb.AppendLine($"[{f.Kind}] {f.Key} = {value}  | rola: {f.SuggestedRole} | existuje: {f.Exists}");
            sb.AppendLine($"    zdroj: {Mask(f.Source)}");
        }
        return sb.ToString();
    }
}
