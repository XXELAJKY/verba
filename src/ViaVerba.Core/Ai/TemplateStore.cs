using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ViaVerba.Ai;

/// <summary>Šablóna výstupu: časti v poradí, platnosť pre autora a typ práce (prázdne = pre všetkých).</summary>
public class ReportTemplate
{
    public string Name { get; set; } = "";
    public List<string> Sections { get; set; } = new();
    public string Author { get; set; } = "";
    public string WorkType { get; set; } = "";
}

/// <summary>Normálny nález: predvolený text podľa modality s [poľami] na doplnenie.</summary>
public class NormalFinding
{
    public string Modality { get; set; } = "RTG";
    public string Name { get; set; } = "";
    public string Text { get; set; } = "";
    /// <summary>Rýchly blok: skratka bez bodkočiarky; v editore ";skratka" + medzera vloží text.</summary>
    public string Shortcut { get; set; } = "";
    public override string ToString() => $"{Modality} · {Name}";
    public string ListTitle => Shortcut.Length > 0 ? $"{Name}   ;{Shortcut}" : Name;

    public static IEnumerable<Match> Fields(string text) => Regex.Matches(text ?? "", @"\[[^\[\]\r\n]{1,60}\]");
}

/// <summary>Zaznamenaná oprava po AI (samoučenie). Opakovaná sa navrhne do slovníka, nič sa nepridá bez schválenia.</summary>
public class LearnedCorrection
{
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public int Count { get; set; }
    public string Author { get; set; } = "";
    public bool Dismissed { get; set; }
    public DateTime LastAt { get; set; } = DateTime.Now;
}

public class TemplateData
{
    public List<ReportTemplate> Templates { get; set; } = new();
    public List<NormalFinding> NormalFindings { get; set; } = new();
    public List<DictionaryEntry> Dictionary { get; set; } = new();
    public List<LearnedCorrection> Learned { get; set; } = new();

    /// <summary>Ukážkové (fiktívne) šablóny a nálezy pre prvé spustenie.</summary>
    public static TemplateData Defaults() => new()
    {
        Templates =
        {
            new() { Name = "Rádiologický nález", Sections = { "Klinické údaje", "Technika vyšetrenia", "Nález", "Záver" } },
            new() { Name = "USG nález", Sections = { "Indikácia", "Nález", "Záver" }, WorkType = "USG" },
            new() { Name = "Bez šablóny", Sections = { } },
        },
        NormalFindings =
        {
            new() { Modality = "RTG", Name = "Hrudník PA – normálny", Shortcut = "hrud", Text = "Pľúcny parenchým bez ložiskových a infiltratívnych zmien. Hily nerozšírené. Bránica hladká, kostofrenické uhly voľné. Srdce primeranej veľkosti a tvaru. [Doplnok]" },
            new() { Modality = "CT", Name = "Mozog natívne – normálny", Shortcut = "ctmozog", Text = "Mozgový parenchým primeranej denzity bez ložiskových zmien. Komorový systém nerozšírený, uložený v strednej čiare. Bez známok krvácania. [Doplnok]" },
            new() { Modality = "MR", Name = "Koleno – normálne", Shortcut = "koleno", Text = "Menisky bez známok lézie. Skrížené a kolaterálne väzy intaktné. Chrupka bez defektov. Bez výpotku. Strana: [vpravo/vľavo]." },
            new() { Modality = "USG", Name = "Brucho – normálne", Shortcut = "brucho", Text = "Pečeň nezväčšená, homogénnej echoštruktúry, [veľkosť] mm. Žlčník bez konkrementov. Pankreas a slezina bez patologického nálezu. Obličky primeranej veľkosti, bez dilatácie KPS." },
        },
        Dictionary =
        {
            new() { Term = "cé té", Correct = "CT" },
            new() { Term = "em er", Correct = "MR" },
        }
    };

    /// <summary>Rýchly blok podľa skratky (bez ohľadu na veľkosť písmen, s bodkočiarkou aj bez).</summary>
    public NormalFinding? FindShortcut(string token)
    {
        var t = token.TrimStart(';').Trim();
        return t.Length == 0 ? null : NormalFindings.FirstOrDefault(n => n.Shortcut.Length > 0 && string.Equals(n.Shortcut.TrimStart(';'), t, StringComparison.OrdinalIgnoreCase));
    }

    public IReadOnlyList<string> SectionsFor(string templateName) =>
        Templates.FirstOrDefault(t => t.Name == templateName)?.Sections ?? (IReadOnlyList<string>)Array.Empty<string>();

    /// <summary>Predvolená šablóna pre autora a typ práce (najkonkrétnejšia zhoda).</summary>
    public string DefaultTemplateFor(string author, string workType) =>
        Templates.OrderByDescending(t => (Match(t.Author, author) ? 2 : 0) + (Match(t.WorkType, workType) ? 1 : 0))
                 .FirstOrDefault(t => (t.Author.Length == 0 || Match(t.Author, author)) && (t.WorkType.Length == 0 || Match(t.WorkType, workType)))?.Name ?? "";

    private static bool Match(string rule, string value) => rule.Length > 0 && value.Contains(rule, StringComparison.OrdinalIgnoreCase);

    /// <summary>Zaznamená opravy, ktoré urobil lekár po AI. Len nahradenia s rovnakým počtom slov (aby sa neučili presuny textu).</summary>
    public int Learn(string aiText, string finalText, string author)
    {
        int n = 0;
        foreach (var (from, to) in TextDiff.Replacements(aiText, finalText))
        {
            var f = from.Trim(' ', ',', '.', ';', ':'); var t = to.Trim(' ', ',', '.', ';', ':');
            if (f.Length == 0 || t.Length == 0 || f == t) continue;
            if (TextDiff.Words(f).Count != TextDiff.Words(t).Count || TextDiff.Words(f).Count > 4) continue;
            if (string.Equals(f, t, StringComparison.OrdinalIgnoreCase)) continue;
            var e = Learned.FirstOrDefault(x => x.From == f && x.To == t);
            if (e == null) Learned.Add(e = new LearnedCorrection { From = f, To = t, Author = author });
            e.Count++; e.LastAt = DateTime.Now; n++;
        }
        return n;
    }

    /// <summary>Návrhy do slovníka: opravy, ktoré sa zopakovali aspoň 2-krát a v slovníku ešte nie sú.</summary>
    public List<LearnedCorrection> Suggestions() => Learned
        .Where(l => l.Count >= 2 && !l.Dismissed && !Dictionary.Any(d => string.Equals(d.Term, l.From, StringComparison.OrdinalIgnoreCase)))
        .OrderByDescending(l => l.Count).ToList();
}

/// <summary>Šablóny, normálne nálezy, slovník a samoučenie v %APPDATA%\ViaVerba\ai-sablony.json.</summary>
public class TemplateStore
{
    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = true };
    private readonly string _path;
    public TemplateData Data { get; private set; }

    public TemplateStore(string? path = null)
    {
        _path = path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ViaVerba", "ai-sablony.json");
        Data = Load();
    }

    public TemplateData Load()
    {
        try { if (File.Exists(_path) && JsonSerializer.Deserialize<TemplateData>(File.ReadAllText(_path)) is { } d) return d; } catch { }
        return TemplateData.Defaults();
    }

    public void Save(TemplateData? d = null)
    {
        if (d != null) Data = d;
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(Data, Opts));
    }

    public TemplateData Clone() => JsonSerializer.Deserialize<TemplateData>(JsonSerializer.Serialize(Data))!;
}
