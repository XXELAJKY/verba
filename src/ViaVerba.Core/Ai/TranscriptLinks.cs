using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ViaVerba.Models;

namespace ViaVerba.Ai;

/// <summary>Prepojenie diktátov (priečinky Diktovania) s prepismi (karta Prepis): podľa Id diktátu, inak podľa názvu súboru.</summary>
public class TranscriptLinks
{
    private readonly Dictionary<string, TranscriptJob> _byId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TranscriptJob> _byFile = new(StringComparer.OrdinalIgnoreCase);

    public TranscriptLinks(IEnumerable<TranscriptJob> jobs)
    {
        // Víťaz pre diktát: aktívny alebo rozpracovaný prepis > hotový > chybný/prerušený; v rámci toho novší. Neúspešný pokus tak neprekryje hotový prepis.
        foreach (var j in jobs.OrderBy(Rank).ThenBy(j => j.CreatedAt))
        {
            if (j.DictationId.Length > 0) _byId[j.DictationId] = j;
            var f = Path.GetFileName(j.WavPath);
            if (f.Length > 0) _byFile[f] = j;
            if (j.DictationFile.Length > 0) _byFile[j.DictationFile] = j;
        }
    }

    private static int Rank(TranscriptJob j) => j.Status switch
    {
        TranscriptStatus.Error or TranscriptStatus.Paused => 0,
        TranscriptStatus.Done => 1,
        _ => 2
    };

    public TranscriptJob? Find(string? dictationId, string? fileName)
    {
        if (!string.IsNullOrEmpty(dictationId) && _byId.TryGetValue(dictationId, out var a)) return a;
        if (!string.IsNullOrEmpty(fileName) && _byFile.TryGetValue(fileName, out var b) && (b.DictationId.Length == 0 || string.IsNullOrEmpty(dictationId))) return b;
        return null;
    }

    /// <summary>Text pre stĺpec Prepis v zozname diktátov.</summary>
    public static string StateLabel(TranscriptJob? j) => j == null ? "" : j.Status switch
    {
        TranscriptStatus.Review => j.PendingChanges > 0 ? $"✨ Na kontrolu ({j.PendingChanges})" : "✨ Na kontrolu",
        TranscriptStatus.Draft => "✎ Rozpracovaný",
        TranscriptStatus.Done => "✓ Hotový" + (j.SentToNis ? " · NIS" : ""),
        TranscriptStatus.Error => "⚠ Chyba prepisu",
        TranscriptStatus.Paused => "⏸ Prerušený",
        _ => "… prepisuje sa"
    };

    /// <summary>Podrobnosť pre tooltip stĺpca Prepis: text chyby alebo poznámka, že v nahrávke nebola reč.</summary>
    public static string StateTip(TranscriptJob? j)
    {
        if (j == null) return "";
        if (j.Status is TranscriptStatus.Error or TranscriptStatus.Paused) return string.IsNullOrWhiteSpace(j.Error) ? "Prepis sa nepodaril. Podrobnosti sú v karte Prepis." : j.Error!;
        if (j.Status == TranscriptStatus.Review && string.IsNullOrWhiteSpace(j.RawText)) return AiPipeline.NoSpeechNote + ". Text môžete napísať ručne.";
        return "";
    }

    /// <summary>Počty pre uzol Prepisy v strome: na kontrolu, rozpracované, hotové.</summary>
    public static (int Review, int Draft, int Done, int Busy) Counts(IEnumerable<TranscriptJob> jobs)
    {
        int r = 0, d = 0, h = 0, b = 0;
        foreach (var j in jobs)
            switch (j.Status)
            {
                case TranscriptStatus.Review: r++; break;
                case TranscriptStatus.Draft: d++; break;
                case TranscriptStatus.Done: h++; break;
                case TranscriptStatus.Error or TranscriptStatus.Paused: break;
                default: b++; break;
            }
        return (r, d, h, b);
    }

    /// <summary>V ktorom priečinku Diktovania je nahrávka: kľúč priečinka (work, folderA…) a jeho podpriečinok (alebo null).</summary>
    public static (string Key, string? SubDir)? Locate(AppSettings s, string wavPath)
    {
        if (string.IsNullOrEmpty(wavPath)) return null;
        var dir = Norm(Path.GetDirectoryName(Path.GetFullPath(wavPath)) ?? "");
        // najdlhšia zhoda (priečinky môžu byť vnorené, napr. Rozpracované v Diktaty)
        foreach (var key in new[] { "work", "folderA", "folderB", "prepis", "finished", "archive", "trash" }
                     .OrderByDescending(k => Norm(s.PathOf(k)).Length))
        {
            var root = Norm(s.PathOf(key));
            if (root.Length == 0) continue;
            if (dir == root) return (key, null);
            if (dir.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return (key, key == "archive" ? null : Path.GetDirectoryName(Path.GetFullPath(wavPath)));
        }
        return null;
    }

    private static string Norm(string p)
    {
        try { return Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); } catch { return p; }
    }
}
