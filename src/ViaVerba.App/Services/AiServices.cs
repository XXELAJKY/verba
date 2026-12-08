using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ViaVerba.Ai;
using ViaVerba.Models;

namespace ViaVerba.Services;

/// <summary>
/// Kľúče AI služieb chránené DPAPI (len aktuálny používateľ Windows) v %LOCALAPPDATA%\ViaVerba\ai-keys.dat.
/// Nikdy nie v settings.json. (Via.Scripta má rovnaký princíp v %LOCALAPPDATA%\ViaScripta\ai-keys.dat; pri zlúčení sa zjednotí.)
/// </summary>
public static class AiKeyStore
{
    public const string Azure = "azure", Whisper = "whisper", Claude = "claude";
    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViaVerba", "ai-keys.dat");
    private static readonly object Lock = new();

    private static Dictionary<string, string> Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new();
            var json = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(FilePath), null, DataProtectionScope.CurrentUser));
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new();
        }
        catch { return new(); }
    }

    public static string? Get(string name) { lock (Lock) return Load().TryGetValue(name, out var v) && v.Length > 0 ? v : null; }

    public static void Set(string name, string? value)
    {
        lock (Lock)
        {
            var d = Load();
            if (string.IsNullOrWhiteSpace(value)) d.Remove(name); else d[name] = value.Trim();
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllBytes(FilePath, ProtectedData.Protect(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(d)), null, DataProtectionScope.CurrentUser));
        }
    }

    public static bool Has(string name) => Get(name) != null;
}

/// <summary>Prepojenie AI jadra s aplikáciou: klienti podľa nastavení a kľúčov, šablóny, fronta prepisov na pozadí.</summary>
public class AiServices : IAiContext
{
    private readonly Func<AppSettings> _settings;
    public TemplateStore Templates { get; } = new();
    public TranscriptStore Store { get; }
    public AiPipeline Pipeline { get; }
    public BatchRunner Batch { get; }
    /// <summary>Zmena prepisu (volá sa z vlákna na pozadí).</summary>
    public event Action<TranscriptJob>? JobChanged;
    public event Action<string>? StatusText;
    private readonly SemaphoreSlim _single = new(2);
    private readonly CancellationTokenSource _cts = new();

    public AiServices(Func<AppSettings> settings)
    {
        _settings = settings;
        Store = new TranscriptStore(() => _settings().Ai);
        Pipeline = new AiPipeline(this, Store);
        Pipeline.Changed += j => JobChanged?.Invoke(j);
        Batch = new BatchRunner(Pipeline, this, Store);
        Batch.Status += s => StatusText?.Invoke(s);
    }

    public AiSettings Settings => _settings().Ai;

    public ISttClient? Stt(SttService s) => s switch
    {
        SttService.Azure when AiKeyStore.Get(AiKeyStore.Azure) is { } k => new AzureSpeechClient(k, Settings.AzureRegion, Settings.AzureLanguage),
        SttService.Whisper when AiKeyStore.Get(AiKeyStore.Whisper) is { } k => new WhisperApiClient(k, Settings.WhisperModel, Settings.WhisperLanguage),
        SttService.WhisperLocal when LocalWhisperComponents.IsModelInstalled(Settings.WhisperLocalModel) => new LocalWhisperEngine(Settings, () => LocalWhisperComponents.BuildPrompt(Templates.Data.Dictionary)),
        _ => null
    };

    public ClaudeClient? Claude() => AiKeyStore.Get(AiKeyStore.Claude) is { } k ? new ClaudeClient(k, Settings.ClaudeModel) : null;
    public ICorrector? Corrector() => Claude() is { } c ? new ClaudeCorrector(c) : null;
    public IReadOnlyList<string> TemplateSections(string templateName) => Templates.Data.SectionsFor(templateName);

    public IReadOnlyList<DictionaryEntry> Dictionary(string author) => Templates.Data.Dictionary;

    /// <summary>Spustí prepis jedného diktátu na pozadí (najviac 2 naraz).</summary>
    public void Enqueue(TranscriptJob j)
    {
        Store.Save(j); JobChanged?.Invoke(j);
        _ = Task.Run(async () =>
        {
            await _single.WaitAsync(_cts.Token);
            try { await Pipeline.RunAsync(j, _cts.Token); }
            catch (AiServiceException ex) { StatusText?.Invoke("AI: " + ex.UserText); }
            catch (OperationCanceledException) { }
            finally { _single.Release(); }
        });
    }

    /// <summary>Len oprava cez Claude (napr. po živom prepise alebo Opraviť znova cez AI).</summary>
    public void EnqueueCorrection(TranscriptJob j)
    {
        Store.Save(j); JobChanged?.Invoke(j);
        _ = Task.Run(async () =>
        {
            await _single.WaitAsync(_cts.Token);
            try { await Pipeline.CorrectAsync(j, _cts.Token); }
            catch (AiServiceException ex) { j.Status = TranscriptStatus.Error; j.Error = ex.UserText; j.ErrorKind = ex.Kind; Store.Save(j); JobChanged?.Invoke(j); }
            catch (Exception ex) when (ex is not OperationCanceledException) { j.Status = TranscriptStatus.Error; j.Error = ex.Message; Store.Save(j); JobChanged?.Invoke(j); }
            finally { _single.Release(); }
        });
    }

    public Task RunBatchAsync(IReadOnlyList<TranscriptJob> jobs, int concurrency, bool cheaper)
    {
        foreach (var j in jobs) { Store.Save(j); JobChanged?.Invoke(j); }
        return Task.Run(() => Batch.RunAsync(jobs, concurrency, cheaper, _cts.Token));
    }

    /// <summary>Po štarte: obnoví čakanie na dávky Claude a zastavené prepisy označí.</summary>
    public void ResumeAfterStart()
    {
        var all = Store.LoadAll();
        foreach (var j in all.Where(x => x.Status is TranscriptStatus.Transcribing or TranscriptStatus.Correcting or TranscriptStatus.Waiting))
        {
            j.Status = TranscriptStatus.Paused; j.AddHistory("Prerušené zatvorením programu"); Store.Save(j);
        }
        foreach (var g in all.Where(x => x.Status == TranscriptStatus.WaitingBatch && x.ClaudeBatchId != null).GroupBy(x => x.ClaudeBatchId))
        {
            var list = g.ToList();
            _ = Task.Run(async () => { try { await Batch.RunClaudeBatchAsync(list, _cts.Token); } catch (Exception ex) { StatusText?.Invoke("Dávka Claude: " + ex.Message); } });
        }
    }

    public void Stop() => _cts.Cancel();

    /// <summary>Test služby; pri úspechu ju označí ako overenú.</summary>
    public static async Task<string?> TestAsync(AiSettings s, string service, string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return "Chýba kľúč.";
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            switch (service)
            {
                case AiKeyStore.Azure: await new AzureSpeechClient(key, s.AzureRegion, s.AzureLanguage).TestAsync(cts.Token); break;
                case AiKeyStore.Whisper: await new WhisperApiClient(key, s.WhisperModel, s.WhisperLanguage).TestAsync(cts.Token); break;
                case AiKeyStore.Claude: await new ClaudeClient(key, s.ClaudeModel).TestAsync(cts.Token); break;
            }
            return null;
        }
        catch (AiServiceException ex) { return ex.UserText; }
        catch (Exception ex) { return ex.Message; }
    }
}
