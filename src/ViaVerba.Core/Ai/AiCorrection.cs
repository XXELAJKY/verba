using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ViaVerba.Ai;

/// <summary>Časť výstupu podľa šablóny (napr. Klinické údaje, Nález, Záver).</summary>
public class AiSection
{
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("text")] public string Text { get; set; } = "";
}

/// <summary>Jedna navrhnutá oprava. Lekár (alebo pisárka) ju prijme alebo zamietne.</summary>
public class AiChange
{
    [JsonPropertyName("type")] public string Type { get; set; } = "ine";
    [JsonPropertyName("original")] public string Original { get; set; } = "";
    [JsonPropertyName("corrected")] public string Corrected { get; set; } = "";
    /// <summary>null = čaká na rozhodnutie, true = prijatá, false = zamietnutá.</summary>
    [JsonPropertyName("accepted")] public bool? Accepted { get; set; }

    public string TypeTitle => Type switch
    {
        "gramatika" => "Gramatika", "termin" => "Lekársky termín", "interpunkcia" => "Interpunkcia",
        "formatovanie" => "Formátovanie", "sablona" => "Šablóna", "cislo" => "Číslo / jednotka", _ => "Iné"
    };
}

public class AiCorrectionResult
{
    [JsonPropertyName("sections")] public List<AiSection> Sections { get; set; } = new();
    [JsonPropertyName("changes")] public List<AiChange> Changes { get; set; } = new();

    public string PlainText(bool withHeadings = true) => string.Join("\n\n", Sections.Select(s =>
        withHeadings && !string.IsNullOrWhiteSpace(s.Title) ? s.Title.Trim() + "\n" + s.Text.Trim() : s.Text.Trim()));
}

/// <summary>Položka slovníka pre Claude: výraz → správny tvar, prípadne vysvetlenie.</summary>
public class DictionaryEntry
{
    public string Term { get; set; } = "";
    public string Correct { get; set; } = "";
    public string Note { get; set; } = "";
}

/// <summary>
/// Prompt a štruktúrovaný výstup opravy cez Claude. Tvar je rovnaký ako vo Via.Scripta (AiCorrectionPrompt):
/// šablóna v &lt;sablona&gt;, text v &lt;prepis&gt;, výstup sections[title,text] a changes[type,original,corrected].
/// Pri zlúčení s Via.Scripta prevziať jej System prompt.
/// </summary>
public static class AiCorrectionPrompt
{
    public const string System =
        "Si skúsený lekársky redaktor. Opravuješ strojový prepis nadiktovanej lekárskej správy v slovenčine (najčastejšie rádiologický nález).\n" +
        "Pravidlá:\n" +
        "1. Zachovaj význam a všetky medicínske údaje: nič nepridávaj, nevynechávaj, nedomýšľaj nálezy, čísla ani strany (vpravo/vľavo).\n" +
        "2. Oprav gramatiku, skloňovanie, diakritiku, interpunkciu a veľké písmená.\n" +
        "3. Oprav nesprávne rozpoznané lekárske termíny a skratky na spisovný tvar (napr. „cé té“ → CT, „em er“ → MR). Ak si nie si istý, ponechaj pôvodný tvar.\n" +
        "4. Nadiktované pokyny ako „bodka“, „čiarka“, „nový riadok“, „odsek“ vykonaj, nevypisuj ich.\n" +
        "5. Čísla a jednotky píš štandardne (12 mm, 3,5 cm, 37,2 °C).\n" +
        "6. Ak je zadaná šablóna, rozdeľ text do jej častí v danom poradí; časť, o ktorej sa nediktovalo, nechaj prázdnu. Bez šablóny vráť jednu časť bez nadpisu.\n" +
        "7. Značky ako [PACIENT] alebo [RČ_1] sú anonymizované údaje: ponechaj ich presne tak, ako sú.\n" +
        "8. Použi slovník autora, ak je zadaný: má prednosť pred tvojím tvarom.\n" +
        "9. Do changes zapíš každú zmenu okrem samotného rozdelenia do častí: type (gramatika, termin, interpunkcia, formatovanie, sablona, cislo, ine), original (pôvodný úsek) a corrected (opravený úsek presne tak, ako je v texte).";

    public const string SchemaJson = """
    {
      "type": "object",
      "properties": {
        "sections": {
          "type": "array",
          "items": {
            "type": "object",
            "properties": { "title": { "type": "string" }, "text": { "type": "string" } },
            "required": ["title", "text"],
            "additionalProperties": false
          }
        },
        "changes": {
          "type": "array",
          "items": {
            "type": "object",
            "properties": {
              "type": { "type": "string", "enum": ["gramatika", "termin", "interpunkcia", "formatovanie", "sablona", "cislo", "ine"] },
              "original": { "type": "string" },
              "corrected": { "type": "string" }
            },
            "required": ["type", "original", "corrected"],
            "additionalProperties": false
          }
        }
      },
      "required": ["sections", "changes"],
      "additionalProperties": false
    }
    """;

    public static string BuildUserMessage(string transcript, IEnumerable<string>? templateSections, IEnumerable<DictionaryEntry>? dictionary, string? workType = null)
    {
        var sb = new StringBuilder();
        var secs = templateSections?.Where(s => !string.IsNullOrWhiteSpace(s)).ToList() ?? new();
        if (secs.Count > 0)
        {
            sb.AppendLine("<sablona>");
            foreach (var s in secs) sb.AppendLine(s.Trim());
            sb.AppendLine("</sablona>");
        }
        if (!string.IsNullOrWhiteSpace(workType)) sb.AppendLine($"<typ_prace>{workType.Trim()}</typ_prace>");
        var dict = dictionary?.Where(d => !string.IsNullOrWhiteSpace(d.Term)).ToList() ?? new();
        if (dict.Count > 0)
        {
            sb.AppendLine("<slovnik>");
            foreach (var d in dict)
                sb.AppendLine($"{d.Term.Trim()} → {(string.IsNullOrWhiteSpace(d.Correct) ? d.Term.Trim() : d.Correct.Trim())}" + (string.IsNullOrWhiteSpace(d.Note) ? "" : $" ({d.Note.Trim()})"));
            sb.AppendLine("</slovnik>");
        }
        sb.AppendLine("<prepis>");
        sb.AppendLine(transcript.Trim());
        sb.AppendLine("</prepis>");
        return sb.ToString();
    }

    private static readonly JsonSerializerOptions Opts = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Načíta JSON z odpovede (aj keby bol obalený v ```json).</summary>
    public static AiCorrectionResult Parse(string json)
    {
        var t = json.Trim();
        if (t.StartsWith("```"))
        {
            int a = t.IndexOf('\n'); int b = t.LastIndexOf("```", StringComparison.Ordinal);
            if (a > 0 && b > a) t = t[(a + 1)..b].Trim();
        }
        int i = t.IndexOf('{'), j = t.LastIndexOf('}');
        if (i < 0 || j <= i) throw new AiServiceException(ServiceErrorKind.Other, "Odpoveď Claude nie je platný JSON.");
        var r = JsonSerializer.Deserialize<AiCorrectionResult>(t[i..(j + 1)], Opts) ?? new AiCorrectionResult();
        r.Sections ??= new(); r.Changes ??= new();
        r.Changes.RemoveAll(c => (string.IsNullOrEmpty(c.Corrected) && string.IsNullOrEmpty(c.Original)) || c.Original == c.Corrected);
        if (r.Sections.Count == 0) r.Sections.Add(new AiSection());
        return r;
    }

    /// <summary>Vráti anonymizované značky v opravenom výsledku na pôvodné údaje.</summary>
    public static void Restore(AiCorrectionResult r, Anonymizer an, string? patient)
    {
        foreach (var s in r.Sections) { s.Title = an.Restore(s.Title, patient); s.Text = an.Restore(s.Text, patient); }
        foreach (var c in r.Changes) { c.Original = an.Restore(c.Original, patient); c.Corrected = an.Restore(c.Corrected, patient); }
    }

    /// <summary>Výsledok bez opravy (len prepis) ako jedna časť alebo rozdelený podľa šablóny do prvej časti.</summary>
    public static AiCorrectionResult FromRaw(string text, IEnumerable<string>? templateSections)
    {
        var secs = templateSections?.Where(s => !string.IsNullOrWhiteSpace(s)).ToList() ?? new();
        var r = new AiCorrectionResult();
        if (secs.Count == 0) r.Sections.Add(new AiSection { Text = text.Trim() });
        else
        {
            r.Sections.Add(new AiSection { Title = secs[0], Text = text.Trim() });
            foreach (var s in secs.Skip(1)) r.Sections.Add(new AiSection { Title = s });
        }
        return r;
    }
}
