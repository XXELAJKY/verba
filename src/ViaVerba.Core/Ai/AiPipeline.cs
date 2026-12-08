using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ViaVerba.Ai;

/// <summary>Opravovač textu (Claude). Rozhranie kvôli testom.</summary>
public interface ICorrector
{
    Task<AiCorrectionResult> CorrectAsync(string userMessage, CancellationToken ct);
}

public class ClaudeCorrector : ICorrector
{
    private readonly ClaudeClient _c;
    public ClaudeCorrector(ClaudeClient c) => _c = c;
    public Task<AiCorrectionResult> CorrectAsync(string userMessage, CancellationToken ct) => _c.CorrectAsync(userMessage, ct);
}

/// <summary>Čo potrebuje tok prepisu: klienti služieb, šablóny a slovník.</summary>
public interface IAiContext
{
    AiSettings Settings { get; }
    ISttClient? Stt(SttService s);
    ICorrector? Corrector();
    ClaudeClient? Claude();
    IReadOnlyList<string> TemplateSections(string templateName);
    IReadOnlyList<DictionaryEntry> Dictionary(string author);
}

/// <summary>
/// Tok jedného prepisu: prepis (služba) → anonymizácia → oprava Claude → vrátenie údajov → Na kontrolu.
/// Rovnaký ako kombo &lt;služba&gt;+claude vo Via.Scripta; opravy vždy schvaľuje človek.
/// </summary>
public class AiPipeline
{
    private readonly IAiContext _ctx;
    private readonly TranscriptStore _store;
    public event Action<TranscriptJob>? Changed;
    public static readonly TimeSpan[] RetryDelays = { TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2) };
    /// <summary>Záznam v histórii prepisu, keď služba nerozpoznala žiadnu reč.</summary>
    public const string NoSpeechNote = "Nahrávka neobsahuje rozpoznateľnú reč (príliš krátka alebo ticho)";
    public Func<TimeSpan, CancellationToken, Task> Delay { get; set; } = (t, ct) => Task.Delay(t, ct);

    public AiPipeline(IAiContext ctx, TranscriptStore store) { _ctx = ctx; _store = store; }

    private void Set(TranscriptJob j, TranscriptStatus s, string? hist = null)
    {
        j.Status = s; if (hist != null) j.AddHistory(hist);
        _store.Save(j); Changed?.Invoke(j);
    }

    /// <summary>Spustí prepis aj opravu (podľa voľby). Pri chybe zostane job v stave Chyba s textom chyby.</summary>
    public async Task RunAsync(TranscriptJob j, CancellationToken ct, bool deferCorrection = false)
    {
        var choice = SttServices.ParseChoice(j.Choice);
        try
        {
            if (string.IsNullOrWhiteSpace(j.RawText))
            {
                if (choice == null) throw new AiServiceException(ServiceErrorKind.BadInput, "Neznáma služba prepisu: " + j.Choice);
                var stt = _ctx.Stt(choice.Value.Stt) ?? throw new AiServiceException(ServiceErrorKind.Auth, $"{SttServices.Title(choice.Value.Stt)} nie je nastavená.");
                Set(j, TranscriptStatus.Transcribing, "Prepis: " + SttServices.Title(choice.Value.Stt));
                j.RawText = await Retry(() => stt.TranscribeAsync(j.WavPath, ct), j, ct).ConfigureAwait(false);
                j.AddHistory("Prepis hotový", $"{TextDiff.Words(j.RawText).Count} slov");
            }
            // Nahrávka bez rozpoznanej reči (príliš krátka, ticho): nie je to chyba. Do Claude sa prázdny text neposiela,
            // prepis sa otvorí na kontrolu s prázdnymi časťami šablóny a pisárka ho môže napísať ručne.
            if (string.IsNullOrWhiteSpace(j.RawText))
            {
                j.Result = AiCorrectionPrompt.FromRaw("", _ctx.TemplateSections(j.Template));
                j.AiText = "";
                j.Error = null; j.ErrorKind = null;
                Set(j, TranscriptStatus.Review, NoSpeechNote);
                return;
            }
            bool claude = choice?.Claude ?? j.Choice.EndsWith("+claude", StringComparison.OrdinalIgnoreCase);
            if (!claude)
            {
                j.Result = AiCorrectionPrompt.FromRaw(j.RawText, _ctx.TemplateSections(j.Template));
                j.AiText = j.Result.PlainText(false);
                j.Error = null; j.ErrorKind = null;
                Set(j, TranscriptStatus.Review, "Pripravené na kontrolu (bez opravy AI)");
                return;
            }
            if (deferCorrection) { Set(j, TranscriptStatus.WaitingBatch); return; }
            await CorrectAsync(j, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { Set(j, TranscriptStatus.Paused, "Zastavené"); }
        catch (AiServiceException ex) { Fail(j, ex.Kind, ex.UserText); if (ex.Kind is ServiceErrorKind.Auth or ServiceErrorKind.Credit) throw; }
        catch (Exception ex) { Fail(j, ServiceErrorKind.Other, ex.Message); }
    }

    private void Fail(TranscriptJob j, ServiceErrorKind kind, string msg)
    {
        j.Error = msg; j.ErrorKind = kind;
        Set(j, TranscriptStatus.Error, "Chyba: " + msg);
    }

    /// <summary>Pripraví anonymizovanú správu pre Claude.</summary>
    public (string Message, Anonymizer An) BuildMessage(TranscriptJob j)
    {
        var an = new Anonymizer();
        var text = _ctx.Settings.Anonymize ? an.Anonymize(j.RawText, j.Patient) : j.RawText;
        var msg = AiCorrectionPrompt.BuildUserMessage(text, _ctx.TemplateSections(j.Template), _ctx.Dictionary(j.Author), j.WorkType);
        return (msg, an);
    }

    public void ApplyResult(TranscriptJob j, AiCorrectionResult r, Anonymizer an)
    {
        if (_ctx.Settings.Anonymize) AiCorrectionPrompt.Restore(r, an, j.Patient);
        j.Result = r;
        j.AiText = r.PlainText(false);
        j.Error = null; j.ErrorKind = null;
        Set(j, TranscriptStatus.Review, $"Oprava AI: {r.Changes.Count} návrhov");
    }

    public async Task CorrectAsync(TranscriptJob j, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(j.RawText)) throw new AiServiceException(ServiceErrorKind.BadInput, "Prepis je prázdny, nie je čo opravovať.");
        var cor = _ctx.Corrector() ?? throw new AiServiceException(ServiceErrorKind.Auth, "Claude nie je nastavený.");
        Set(j, TranscriptStatus.Correcting, "Oprava cez Claude");
        var (msg, an) = BuildMessage(j);
        var r = await Retry(() => cor.CorrectAsync(msg, ct), j, ct).ConfigureAwait(false);
        ApplyResult(j, r, an);
    }

    private async Task<T> Retry<T>(Func<Task<T>> f, TranscriptJob j, CancellationToken ct)
    {
        for (int i = 0; ; i++)
        {
            try { j.Attempts++; return await f().ConfigureAwait(false); }
            catch (AiServiceException ex) when (ex.Kind is ServiceErrorKind.Temporary && i < RetryDelays.Length)
            {
                j.AddHistory("Opakovanie", $"o {RetryDelays[i].TotalSeconds:0} s: {ex.Message}");
                _store.Save(j); Changed?.Invoke(j);
                await Delay(RetryDelays[i], ct).ConfigureAwait(false);
            }
        }
    }
}

/// <summary>
/// Dávka: viac nahrávok naraz so súbežnosťou. Zlý kľúč alebo kredit pozastaví celú dávku.
/// Režim Lacnejšie: prepisy bežia hneď, opravy Claude idú spolu cez Message Batches (výsledok zvyčajne do 1 h).
/// </summary>
public class BatchRunner
{
    private readonly AiPipeline _pipe;
    private readonly IAiContext _ctx;
    private readonly TranscriptStore _store;
    public event Action<string>? Status;
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMinutes(1);

    public BatchRunner(AiPipeline pipe, IAiContext ctx, TranscriptStore store) { _pipe = pipe; _ctx = ctx; _store = store; }

    public async Task RunAsync(IReadOnlyList<TranscriptJob> jobs, int concurrency, bool cheaper, CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var sem = new SemaphoreSlim(Math.Clamp(concurrency, 1, 8));
        int done = 0; string? stopReason = null;
        var tasks = jobs.Select(async j =>
        {
            await sem.WaitAsync(linked.Token).ConfigureAwait(false);
            try
            {
                await _pipe.RunAsync(j, linked.Token, deferCorrection: cheaper).ConfigureAwait(false);
                Status?.Invoke($"Dávka: {Interlocked.Increment(ref done)}/{jobs.Count}");
            }
            catch (AiServiceException ex) when (ex.Kind is ServiceErrorKind.Auth or ServiceErrorKind.Credit)
            {
                stopReason = ex.UserText; linked.Cancel();
            }
            finally { sem.Release(); }
        }).ToList();
        try { await Task.WhenAll(tasks).ConfigureAwait(false); } catch (OperationCanceledException) { }
        if (stopReason != null)
        {
            foreach (var j in jobs.Where(x => x.Status is TranscriptStatus.Waiting or TranscriptStatus.Paused)) { j.Status = TranscriptStatus.Paused; j.Error = stopReason; _store.Save(j); }
            Status?.Invoke("Dávka pozastavená: " + stopReason);
            return;
        }
        if (cheaper) await RunClaudeBatchAsync(jobs.Where(j => j.Status == TranscriptStatus.WaitingBatch).ToList(), ct).ConfigureAwait(false);
        else Status?.Invoke($"Dávka hotová: {jobs.Count(j => j.Status == TranscriptStatus.Review)} na kontrolu, chyby {jobs.Count(j => j.Status == TranscriptStatus.Error)}");
    }

    /// <summary>Odošle opravy ako jednu dávku Message Batches a čaká na výsledok (dá sa obnoviť podľa ClaudeBatchId).</summary>
    public async Task RunClaudeBatchAsync(List<TranscriptJob> jobs, CancellationToken ct)
    {
        if (jobs.Count == 0) return;
        var claude = _ctx.Claude() ?? throw new AiServiceException(ServiceErrorKind.Auth, "Claude nie je nastavený.");
        var anon = new Dictionary<string, Anonymizer>();
        string batchId;
        if (jobs.All(j => j.ClaudeBatchId != null && j.ClaudeBatchId == jobs[0].ClaudeBatchId)) batchId = jobs[0].ClaudeBatchId!;
        else
        {
            var reqs = new List<(string, string)>();
            foreach (var j in jobs) { var (m, an) = _pipe.BuildMessage(j); anon[j.Id] = an; reqs.Add((j.Id, m)); }
            batchId = await claude.CreateBatchAsync(reqs, ct).ConfigureAwait(false);
            foreach (var j in jobs) { j.ClaudeBatchId = batchId; j.AddHistory("Odoslané do dávky Claude", batchId); _store.Save(j); }
        }
        Status?.Invoke($"Dávka Claude odoslaná ({jobs.Count}), výsledok zvyčajne do 1 h.");
        while (true)
        {
            var st = await claude.GetBatchAsync(batchId, ct).ConfigureAwait(false);
            if (st.Ended) break;
            await Task.Delay(PollInterval, ct).ConfigureAwait(false);
        }
        var results = await claude.GetBatchResultsAsync(batchId, ct).ConfigureAwait(false);
        foreach (var j in jobs)
        {
            if (!anon.TryGetValue(j.Id, out var an)) { an = _pipe.BuildMessage(j).An; }
            if (results.TryGetValue(j.Id, out var r) && r.Result != null) { j.ClaudeBatchId = null; _pipe.ApplyResult(j, r.Result, an); }
            else { j.ClaudeBatchId = null; j.Status = TranscriptStatus.Error; j.Error = r.Error ?? "Výsledok chýba."; j.AddHistory("Chyba dávky Claude", j.Error); _store.Save(j); }
        }
        Status?.Invoke($"Dávka Claude hotová: {jobs.Count(j => j.Status == TranscriptStatus.Review)} na kontrolu");
    }
}
