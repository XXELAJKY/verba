using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ViaVerba.Ai;

/// <summary>
/// Anonymizácia pred odoslaním do cloudu: meno pacienta (aj vyskloňované tvary) → [PACIENT],
/// rodné čísla → [RČ_1], [RČ_2]… Po návrate sa značky vrátia späť (Restore).
/// </summary>
public class Anonymizer
{
    public const string PatientTag = "[PACIENT]";
    private readonly List<(string Tag, string Original)> _map = new();

    public IReadOnlyList<(string Tag, string Original)> Map => _map;

    // 6 číslic, voliteľne lomka alebo medzera, 3-4 číslice (aj nadiktované s medzerami: "800101 1234")
    private static readonly Regex Rc = new(@"(?<!\d)(\d{2})\s?(\d{2})\s?(\d{2})\s?[/ ]?\s?(\d{3,4})(?!\d)", RegexOptions.Compiled);

    public string Anonymize(string text, string? patientName)
    {
        _map.Clear();
        if (string.IsNullOrEmpty(text)) return text;
        int n = 0;
        var result = Rc.Replace(text, m =>
        {
            var tag = $"[RČ_{++n}]";
            _map.Add((tag, m.Value));
            return tag;
        });

        foreach (var part in NameParts(patientName))
        {
            var rx = new Regex(@"(?<![\p{L}])" + StemPattern(part) + @"\p{L}{0,4}(?![\p{L}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            result = rx.Replace(result, m => { _map.Add((PatientTag, m.Value)); return PatientTag; });
        }
        // susediace značky mena (Ján Novák) spojiť do jednej
        result = Regex.Replace(result, Regex.Escape(PatientTag) + @"(\s+" + Regex.Escape(PatientTag) + ")+", PatientTag);
        return result;
    }

    /// <summary>Vráti pôvodné údaje na miesto značiek. [PACIENT] dostane celé meno tak, ako bolo zadané.</summary>
    public string Restore(string text, string? patientName)
    {
        if (string.IsNullOrEmpty(text)) return text;
        foreach (var (tag, orig) in _map.Where(x => x.Tag != PatientTag)) text = text.Replace(tag, orig);
        if (!string.IsNullOrWhiteSpace(patientName)) text = text.Replace(PatientTag, patientName.Trim());
        else if (_map.FirstOrDefault(x => x.Tag == PatientTag) is { Original: { } o }) text = text.Replace(PatientTag, o);
        return text;
    }

    private static IEnumerable<string> NameParts(string? name) =>
        string.IsNullOrWhiteSpace(name) ? Enumerable.Empty<string>()
        : name.Split(new[] { ' ', ',', '.' }, StringSplitOptions.RemoveEmptyEntries)
              .Where(p => p.Length >= 3 && !IsTitle(p)).Distinct(StringComparer.OrdinalIgnoreCase);

    private static bool IsTitle(string p) => new[] { "mudr", "mgr", "ing", "bc", "phd", "prof", "doc", "rndr", "judr", "phdr", "mph", "csc", "pan", "pani" }
        .Contains(RemoveDiacritics(p).ToLowerInvariant());

    /// <summary>Kmeň mena bez poslednej hlásky, bez ohľadu na diakritiku: Novák → Nováka, Nováková; Peter → Petra; Jana → Jany.</summary>
    private static string StemPattern(string part)
    {
        var w = part.Length >= 4 ? part[..^1] : part;
        var sb = new StringBuilder();
        for (int i = 0; i < w.Length; i++)
        {
            var ch = w[i].ToString();
            var b = RemoveDiacritics(ch);
            var cls = b == ch ? Regex.Escape(ch) : $"[{Regex.Escape(ch)}{Regex.Escape(b)}]";
            // Peter/Petra: e na konci kmeňa môže pri skloňovaní vypadnúť
            if (i == w.Length - 1 && i >= 2 && b.Equals("e", StringComparison.OrdinalIgnoreCase)) cls += "?";
            sb.Append(cls);
        }
        return sb.ToString();
    }

    public static string RemoveDiacritics(string s)
    {
        var norm = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(norm.Length);
        foreach (var c in norm) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
