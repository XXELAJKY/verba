using System;
using System.Collections.Generic;
using System.Linq;

namespace ViaVerba.Ai;

/// <summary>Služby prepisu reči na text. Kódy sú rovnaké ako vo Via.Scripta (newton, azure, whisper, wlocal).</summary>
public enum SttService { Newton, Azure, Whisper, WhisperLocal }

/// <summary>Stav služby v Nastaveniach AI.</summary>
public enum AiServiceState { NotConfigured, Unverified, Verified }

/// <summary>Druh diktátu (rozbaľovacia ponuka tlačidla Nový diktát).</summary>
public enum DictationMode { Classic, RecordThenAi, LiveAi }

public static class SttServices
{
    public static readonly SttService[] All = { SttService.Azure, SttService.Whisper, SttService.WhisperLocal, SttService.Newton };

    public static string Code(SttService s) => s switch
    {
        SttService.Newton => "newton", SttService.Azure => "azure", SttService.Whisper => "whisper", SttService.WhisperLocal => "wlocal", _ => "azure"
    };

    public static SttService? Parse(string? code) => code?.Trim().ToLowerInvariant() switch
    {
        "newton" => SttService.Newton, "azure" => SttService.Azure, "whisper" => SttService.Whisper, "wlocal" => SttService.WhisperLocal, _ => null
    };

    public static string Title(SttService s) => s switch
    {
        SttService.Newton => "NEWTON Dictate", SttService.Azure => "Azure Speech", SttService.Whisper => "Whisper API", SttService.WhisperLocal => "Whisper v PC", _ => s.ToString()
    };

    /// <summary>Zvuk opúšťa počítač (cloud).</summary>
    public static bool IsCloud(SttService s) => s is SttService.Azure or SttService.Whisper;

    /// <summary>Služba je v tejto verzii Via.Verba naprogramovaná (NEWTON zatiaľ nie).</summary>
    public static bool IsImplemented(SttService s) => s is SttService.Azure or SttService.Whisper or SttService.WhisperLocal;

    public static string ComboCode(SttService s) => Code(s) + "+claude";

    /// <summary>"azure+claude" → (Azure, true), "azure" → (Azure, false).</summary>
    public static (SttService Stt, bool Claude)? ParseChoice(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var parts = code.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var stt = Parse(parts[0]); if (stt == null) return null;
        return (stt.Value, parts.Skip(1).Any(p => p.Equals("claude", StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Prepis bez AI: prepisovateľka píše podľa nahrávky (pedál, F9–F11).</summary>
    public const string ManualChoice = "manual";

    public static string ChoiceTitle(string code)
    {
        if (code == ManualChoice) return "Ručný prepis";
        var p = ParseChoice(code); if (p == null) return code;
        return Title(p.Value.Stt) + (p.Value.Claude ? " + Claude" : "");
    }
}

/// <summary>Modely Claude ponúkané na opravu textu.</summary>
public static class ClaudeModels
{
    public const string Opus = "claude-opus-5-5", Sonnet = "claude-sonnet-5-5", Haiku = "claude-haiku-5-5";
    public static readonly string[] All = { Opus, Sonnet, Haiku };
    public static string Title(string id) => id switch { Opus => "Claude Opus 5.5 (predvolený)", Sonnet => "Claude Sonnet 5.5", Haiku => "Claude Haiku 5.5", _ => id };
    /// <summary>Pri Haiku sa effort neposiela (rovnako ako Via.Scripta).</summary>
    public static bool UsesEffort(string id) => id != Haiku;
}

/// <summary>Druh chyby služby: podľa neho sa opakuje, pozastaví dávka alebo čaká na sieť.</summary>
public enum ServiceErrorKind { Temporary, Auth, Credit, Network, BadInput, Other }

public class AiServiceException : Exception
{
    public ServiceErrorKind Kind { get; }
    public int? Status { get; }
    public AiServiceException(ServiceErrorKind kind, string message, int? status = null, Exception? inner = null) : base(message, inner) { Kind = kind; Status = status; }

    public static ServiceErrorKind FromStatus(int status, string? body)
    {
        var b = body ?? "";
        if (status is 401 or 403) return ServiceErrorKind.Auth;
        if (status == 402 || b.Contains("credit", StringComparison.OrdinalIgnoreCase) || (b.Contains("quota", StringComparison.OrdinalIgnoreCase) && status != 429)) return ServiceErrorKind.Credit;
        if (status is 408 or 409 or 429 or 500 or 502 or 503 or 504 or 529) return ServiceErrorKind.Temporary;
        if (status is 400 or 404 or 413 or 415 or 422) return ServiceErrorKind.BadInput;
        return ServiceErrorKind.Other;
    }

    public string UserText => Kind switch
    {
        ServiceErrorKind.Auth => "Kľúč nie je platný alebo nemá oprávnenie (Nastavenia → AI).",
        ServiceErrorKind.Credit => "Služba odmietla požiadavku: chýba kredit alebo je vyčerpaná kvóta.",
        ServiceErrorKind.Network => "Bez pripojenia k internetu.",
        ServiceErrorKind.Temporary => "Služba je dočasne preťažená, skúsi sa znova.",
        _ => Message
    };
}

/// <summary>Orientačný odhad ceny (overiť pred nasadením). Lacnejšie = Claude cez Message Batches (−50 %).</summary>
public static class AiCostEstimator
{
    public static double SttPerMinute(SttService s) => s switch
    {
        SttService.Azure => 1.0 / 60, SttService.Whisper => 0.006, _ => 0
    };

    /// <summary>Claude na minútu diktátu (z odhadu Via.Scripta: 3 min Azure + Opus ≈ 0,09 $).</summary>
    public static double ClaudePerMinute(string model) => model switch
    {
        ClaudeModels.Haiku => 0.001 / 3, ClaudeModels.Sonnet => 0.0067, _ => 0.0133
    };

    public static double Estimate(IEnumerable<double> durationsSec, string choice, string model, bool cheaper)
    {
        var p = SttServices.ParseChoice(choice); if (p == null) return 0;
        double min = durationsSec.Sum() / 60.0;
        double c = p.Value.Claude ? ClaudePerMinute(model) * (cheaper ? 0.5 : 1) : 0;
        return min * (SttPerMinute(p.Value.Stt) + c);
    }
}
