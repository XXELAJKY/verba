using ViaVerba.Models;

namespace ViaVerba.Services;

public enum IssueLevel { Warning, Error }
public record FolderIssue(IssueLevel Level, string Message);

/// <summary>Kontrola nastavenych priecinkov pred ulozenim (najma po prevzati z ODMS).</summary>
public static class FolderValidation
{
    private static readonly Dictionary<string, string> Names = new()
    {
        ["folderA"] = "Priečinok A", ["folderB"] = "Priečinok B", ["prepis"] = "Na prepis",
        ["finished"] = "Hotové", ["archive"] = "Archív", ["trash"] = "Kôš", ["fons"] = "NIS FONS Enterprise"
    };

    public static string Norm(string p)
    {
        if (string.IsNullOrWhiteSpace(p)) return "";
        try { p = Path.GetFullPath(p.Trim()); } catch { }
        return p.TrimEnd('\\', '/').ToLowerInvariant();
    }

    private static bool Inside(string child, string parent) => child.Length > parent.Length && child.StartsWith(parent) && (child[parent.Length] == '\\' || child[parent.Length] == '/');

    /// <param name="paths">kluc priecinka → cesta</param>
    /// <param name="odmsPaths">priecinky, ktore pouziva ODMS (z vyhladania nastaveni)</param>
    public static List<FolderIssue> Check(IReadOnlyDictionary<string, string> paths, IEnumerable<string>? odmsPaths = null)
    {
        var res = new List<FolderIssue>();
        var n = paths.ToDictionary(k => k.Key, v => Norm(v.Value));
        foreach (var (k, v) in n)
            if (v.Length == 0) res.Add(new(IssueLevel.Error, $"{Names.GetValueOrDefault(k, k)}: cesta nie je zadaná."));

        var keys = n.Keys.ToList();
        for (int i = 0; i < keys.Count; i++)
            for (int j = i + 1; j < keys.Count; j++)
            {
                string a = keys[i], b = keys[j];
                if (n[a].Length == 0 || n[b].Length == 0) continue;
                if (n[a] == n[b]) res.Add(new(IssueLevel.Error, $"{Names.GetValueOrDefault(a, a)} a {Names.GetValueOrDefault(b, b)} majú ten istý priečinok. Každá rola musí mať vlastný."));
            }

        foreach (var special in new[] { "archive", "trash" })
            foreach (var work in new[] { "folderA", "folderB", "prepis", "finished" })
                if (n.TryGetValue(special, out var sp) && n.TryGetValue(work, out var wk) && sp.Length > 0 && wk.Length > 0 && Inside(sp, wk))
                    res.Add(new(IssueLevel.Warning, $"{Names[special]} je vnútri priečinka {Names[work]}. Zobrazí sa ako jeho podpriečinok."));

        foreach (var (k, v) in n)
            if (v.Length > 0 && !Directory.Exists(v))
                res.Add(new(IssueLevel.Warning, $"{Names.GetValueOrDefault(k, k)}: priečinok zatiaľ neexistuje, vytvorí sa ({paths[k]})."));

        if (odmsPaths != null)
        {
            var od = odmsPaths.Select(Norm).Where(x => x.Length > 0).ToHashSet();
            foreach (var (k, v) in n)
                if (od.Contains(v))
                    res.Add(new(IssueLevel.Warning, $"{Names.GetValueOrDefault(k, k)} je ten istý priečinok, ktorý používa ODMS. Ak budú bežať oba programy, budú presúvať tie isté súbory. Odporúčame nový priečinok."));
        }
        return res;
    }

    public static Dictionary<string, string> FromSettings(AppSettings s)
    {
        var d = AppSettings.FolderKeys.ToDictionary(k => k, s.PathOf);
        if (s.FonsEnabled) d["fons"] = s.PathOf("fons");
        return d;
    }
}
