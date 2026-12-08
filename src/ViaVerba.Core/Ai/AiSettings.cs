using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ViaVerba.Ai;

public enum NisPasteMethod { Clipboard, Typing }

public enum AfterTranscriptMove { None, Finished, Archive }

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
    /// <summary>Staré nastavenie (0.8.0): nahradené LiveChoice.</summary>
    public bool LiveCorrectAfter { get; set; } = true;
    /// <summary>Služba živého prepisu (Diktát → AI): azure+claude, azure, wlocal+claude, wlocal.</summary>
    public string LiveChoice { get; set; } = "azure+claude";

    // Prepojenie s Diktovaním
    /// <summary>Diktáty presunuté do „Na prepis“ prepísať cez AI automaticky (zvolenou službou). Inak ostanú pre pisárku vo Via.Scripta.</summary>
    public bool AutoTranscribePrepis { get; set; }
    /// <summary>Čo urobiť s diktátom po Hotové prepise: nechať, presunúť do Hotové alebo do Archívu.</summary>
    public AfterTranscriptMove AfterDoneMove { get; set; } = AfterTranscriptMove.None;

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

    /// <summary>Služby, ktoré vedia živý prepis (Azure real-time, Whisper v PC po úsekoch).</summary>
    public static readonly SttService[] LiveServices = { SttService.Azure, SttService.WhisperLocal };

    /// <summary>Všetky voľby pre ponuku (aj neoverené, tie sa ukážu sivé): kombinácie s Claude, potom bez opravy.</summary>
    public static List<string> AllChoices(bool live)
    {
        var svc = live ? LiveServices : SttServices.All.Where(SttServices.IsImplemented).ToArray();
        return svc.Select(SttServices.ComboCode).Concat(svc.Select(SttServices.Code)).ToList();
    }

    /// <summary>Voľba je teraz použiteľná: služba overená, pri kombinácii aj Claude, a kombinácia nie je skrytá.</summary>
    public bool IsChoiceAvailable(string code)
    {
        var p = SttServices.ParseChoice(code); if (p == null) return false;
        if (!SttServices.IsImplemented(p.Value.Stt) || !IsVerified(p.Value.Stt)) return false;
        return !p.Value.Claude || (VerifiedClaude && !HiddenCombos.Contains(code));
    }

    public List<string> AvailableLiveChoices() => AllChoices(true).Where(IsChoiceAvailable).ToList();
    public bool LiveAvailable => AvailableLiveChoices().Count > 0;
    public string? EffectiveLiveChoice()
    {
        var all = AvailableLiveChoices();
        return all.Contains(LiveChoice) ? LiveChoice : all.FirstOrDefault();
    }

    /// <summary>Platná voľba: zvolená, ak je dostupná; inak prvá dostupná.</summary>
    public string? EffectiveChoice()
    {
        var all = AvailableChoices();
        return all.Contains(SelectedChoice) ? SelectedChoice : all.FirstOrDefault();
    }
}
