using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ViaVerba.Ai;

public enum NisPasteMethod { Clipboard, Typing }

/// <summary>
/// Nastavenia AI. Názvy polí sú zladené s AiSettings vo Via.Scripta (región, jazyk, model, Anonymize, Verified*, HiddenCombos),
/// aby sa dali neskôr zlúčiť. Kľúče tu nie sú: sú v ai-keys.dat (DPAPI).
/// </summary>
public class AiSettings
{
    private static string Docs(params string[] p) => Path.Combine(new[] { Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ViaVerba" }.Concat(p).ToArray());

    // Prepis
    public string AzureRegion { get; set; } = "swedencentral";
    public string AzureLanguage { get; set; } = "sk-SK";
    public string WhisperLanguage { get; set; } = "sk";
    public string WhisperModel { get; set; } = "whisper-1";
    /// <summary>Whisper v PC: model (large-v3-turbo, large-v3-turbo-q5_0, medium, small), grafická karta, počet vlákien (0 = automaticky).</summary>
    public string WhisperLocalModel { get; set; } = "large-v3-turbo";
    public bool WhisperLocalGpu { get; set; } = true;
    public int WhisperLocalThreads { get; set; }
    /// <summary>Výsledok posledného testu rýchlosti (na zobrazenie), napr. "30 s za 12 s · CPU".</summary>
    public string? WhisperLocalBenchmark { get; set; }

    // Oprava
    public string ClaudeModel { get; set; } = ClaudeModels.Opus;
    public bool Anonymize { get; set; } = true;

    // Overenie (nastaví test v Nastaveniach; zmena kľúča ho zruší)
    public bool VerifiedAzure { get; set; }
    public bool VerifiedWhisper { get; set; }
    public bool VerifiedClaude { get; set; }
    public bool VerifiedNewton { get; set; }
    public bool VerifiedWhisperLocal { get; set; }
    public List<string> HiddenCombos { get; set; } = new();

    // Diktovanie s AI
    public DictationMode DictationMode { get; set; } = DictationMode.Classic;
    /// <summary>Zvolená služba alebo kombinácia, napr. "azure+claude".</summary>
    public string SelectedChoice { get; set; } = "azure+claude";
    /// <summary>Po ukončení živého prepisu poslať text na opravu cez Claude.</summary>
    public bool LiveCorrectAfter { get; set; } = true;

    // Dávka
    public int BatchConcurrency { get; set; } = 2;
    public bool BatchCheaper { get; set; }

    // Výstupy (rovnaké názvy adresárov ako Via.Scripta)
    public string OutputRoot { get; set; } = Docs();
    public string FinishedTranscriptsPath => Path.Combine(OutputRoot, "02_Hotove_Prepisy");
    public string WorkTranscriptsPath => Path.Combine(OutputRoot, "03_Rozpracovane");
    /// <summary>Pri kolízii názvu Priezvisko_Meno.docx pridať dátum a čas.</summary>
    public bool AddDateOnCollision { get; set; } = true;

    // Odovzdanie do NIS
    public NisPasteMethod NisMethod { get; set; } = NisPasteMethod.Clipboard;
    public bool NisPartByPart { get; set; } = true;
    public bool NisTabBetweenParts { get; set; }
    public bool NisWithHeadings { get; set; }

    public bool IsVerified(SttService s) => s switch
    {
        SttService.Azure => VerifiedAzure, SttService.Whisper => VerifiedWhisper, SttService.Newton => VerifiedNewton, SttService.WhisperLocal => VerifiedWhisperLocal, _ => false
    };

    public void SetVerified(SttService s, bool v)
    {
        switch (s)
        {
            case SttService.Azure: VerifiedAzure = v; break;
            case SttService.Whisper: VerifiedWhisper = v; break;
            case SttService.Newton: VerifiedNewton = v; break;
            case SttService.WhisperLocal: VerifiedWhisperLocal = v; break;
        }
    }

    /// <summary>Ponuka AI: len overené (a v tejto verzii naprogramované) služby a neskryté kombinácie.</summary>
    public List<string> AvailableChoices()
    {
        var list = new List<string>();
        foreach (var s in SttServices.All.Where(x => SttServices.IsImplemented(x) && IsVerified(x)))
        {
            var combo = SttServices.ComboCode(s);
            if (VerifiedClaude && !HiddenCombos.Contains(combo)) list.Add(combo);
        }
        foreach (var s in SttServices.All.Where(x => SttServices.IsImplemented(x) && IsVerified(x))) list.Add(SttServices.Code(s));
        return list;
    }

    public bool AnyAvailable => AvailableChoices().Count > 0;
    public bool LiveAvailable => VerifiedAzure;

    /// <summary>Platná voľba: zvolená, ak je dostupná; inak prvá dostupná.</summary>
    public string? EffectiveChoice()
    {
        var all = AvailableChoices();
        return all.Contains(SelectedChoice) ? SelectedChoice : all.FirstOrDefault();
    }
}
