using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace ViaVerba.Ai;

/// <summary>Prepis nahrávky na text.</summary>
public interface ISttClient
{
    Task<string> TranscribeAsync(string wavPath, CancellationToken ct);
    Task TestAsync(CancellationToken ct);
}

internal static class Http
{
    public static HttpClient Create(TimeSpan timeout) => new() { Timeout = timeout };

    public static async Task<string> SendAsync(HttpClient http, HttpRequestMessage req, CancellationToken ct, string service)
    {
        HttpResponseMessage resp;
        try { resp = await http.SendAsync(req, ct).ConfigureAwait(false); }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested) { throw new AiServiceException(ServiceErrorKind.Temporary, service + ": vypršal čas odpovede.", null, ex); }
        catch (HttpRequestException ex) { throw new AiServiceException(ServiceErrorKind.Network, service + ": " + ex.Message, null, ex); }
        using (resp)
        {
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                var kind = AiServiceException.FromStatus((int)resp.StatusCode, body);
                throw new AiServiceException(kind, $"{service}: HTTP {(int)resp.StatusCode} {ErrorText(body)}".Trim(), (int)resp.StatusCode);
            }
            return body;
        }
    }

    private static string ErrorText(string body)
    {
        try
        {
            var n = JsonNode.Parse(body);
            return n?["error"]?["message"]?.GetValue<string>() ?? n?["error"]?.ToString() ?? n?["message"]?.ToString() ?? Short(body);
        }
        catch { return Short(body); }
    }

    private static string Short(string s) => s.Length > 200 ? s[..200] + "…" : s;
}

/// <summary>Azure Speech – Fast Transcription REST (api-version 2024-11-15), zvuk sa posiela priamo (bez Blob úložiska).</summary>
public class AzureSpeechClient : ISttClient
{
    private readonly string _key, _region, _locale;
    private readonly HttpClient _http;
    public AzureSpeechClient(string key, string region, string locale, HttpClient? http = null)
    { _key = key; _region = region; _locale = locale; _http = http ?? Http.Create(TimeSpan.FromMinutes(15)); }

    public string Endpoint => $"https://{_region}.api.cognitive.microsoft.com/speechtotext/transcriptions:transcribe?api-version=2024-11-15";

    public async Task<string> TranscribeAsync(string wavPath, CancellationToken ct)
    {
        using var form = new MultipartFormDataContent();
        var audio = new StreamContent(File.OpenRead(wavPath));
        audio.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        form.Add(audio, "audio", Path.GetFileName(wavPath));
        form.Add(new StringContent(JsonSerializer.Serialize(new { locales = new[] { _locale } }), Encoding.UTF8, "application/json"), "definition");
        using var req = new HttpRequestMessage(HttpMethod.Post, Endpoint) { Content = form };
        req.Headers.Add("Ocp-Apim-Subscription-Key", _key);
        return ParseTranscript(await Http.SendAsync(_http, req, ct, "Azure Speech").ConfigureAwait(false));
    }

    public static string ParseTranscript(string json)
    {
        var n = JsonNode.Parse(json);
        var phrases = n?["combinedPhrases"]?.AsArray();
        if (phrases != null && phrases.Count > 0) return string.Join("\n", phrases.Select(p => p?["text"]?.GetValue<string>() ?? "")).Trim();
        var list = n?["phrases"]?.AsArray();
        return list == null ? "" : string.Join(" ", list.Select(p => p?["text"]?.GetValue<string>() ?? "")).Trim();
    }

    /// <summary>Test kľúča a regiónu cez issueToken.</summary>
    public async Task TestAsync(CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, $"https://{_region}.api.cognitive.microsoft.com/sts/v1.0/issueToken") { Content = new StringContent("") };
        req.Headers.Add("Ocp-Apim-Subscription-Key", _key);
        await Http.SendAsync(_http, req, ct, "Azure Speech").ConfigureAwait(false);
    }
}

/// <summary>Whisper API (OpenAI) /v1/audio/transcriptions. Súbory nad 25 MB sa rozdelia a prepisy spoja.</summary>
public class WhisperApiClient : ISttClient
{
    private readonly string _key, _model, _language;
    private readonly HttpClient _http;
    public WhisperApiClient(string key, string model, string language, HttpClient? http = null)
    { _key = key; _model = model; _language = language; _http = http ?? Http.Create(TimeSpan.FromMinutes(15)); }

    public async Task<string> TranscribeAsync(string wavPath, CancellationToken ct)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "ViaVerba", "whisper-" + Guid.NewGuid().ToString("N")[..8]);
        var parts = WavSplitter.Split(wavPath, WavSplitter.WhisperLimit, tmp);
        try
        {
            var texts = new List<string>();
            foreach (var p in parts) texts.Add(await OneAsync(p, ct).ConfigureAwait(false));
            return string.Join(" ", texts.Where(t => t.Length > 0)).Trim();
        }
        finally { try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { } }
    }

    private async Task<string> OneAsync(string path, CancellationToken ct)
    {
        using var form = new MultipartFormDataContent();
        var audio = new StreamContent(File.OpenRead(path));
        audio.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        form.Add(audio, "file", Path.GetFileName(path));
        form.Add(new StringContent(_model), "model");
        form.Add(new StringContent(_language), "language");
        form.Add(new StringContent("json"), "response_format");
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/audio/transcriptions") { Content = form };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _key);
        var body = await Http.SendAsync(_http, req, ct, "Whisper API").ConfigureAwait(false);
        return JsonNode.Parse(body)?["text"]?.GetValue<string>()?.Trim() ?? "";
    }

    public async Task TestAsync(CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.openai.com/v1/models");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _key);
        await Http.SendAsync(_http, req, ct, "Whisper API").ConfigureAwait(false);
    }
}

/// <summary>Stav dávky Message Batches.</summary>
public record ClaudeBatchStatus(string Id, string ProcessingStatus, string? ResultsUrl)
{
    public bool Ended => ProcessingStatus == "ended";
}

/// <summary>
/// Oprava textu cez Claude (Messages API, priamo cez HTTP). Adaptive thinking, effort medium (pri Haiku bez effort),
/// max_tokens 32000, štruktúrovaný výstup podľa AiCorrectionPrompt.SchemaJson. Lacnejší režim cez Message Batches (−50 %).
/// </summary>
public class ClaudeClient
{
    public const string ApiVersion = "2026-10-21";
    private const string Base = "https://api.anthropic.com/v1";
    private readonly string _key, _model;
    private readonly HttpClient _http;
    public ClaudeClient(string key, string model, HttpClient? http = null)
    { _key = key; _model = model; _http = http ?? Http.Create(TimeSpan.FromMinutes(12)); }

    public string Model => _model;

    private HttpRequestMessage Req(HttpMethod m, string url, string? json = null)
    {
        var r = new HttpRequestMessage(m, url);
        r.Headers.Add("x-api-key", _key);
        r.Headers.Add("anthropic-version", ApiVersion);
        if (json != null) r.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return r;
    }

    /// <summary>Telo požiadavky na opravu (rovnaké pre priame volanie aj dávku).</summary>
    public JsonObject BuildParams(string userMessage)
    {
        var output = new JsonObject
        {
            ["format"] = new JsonObject { ["type"] = "json_schema", ["schema"] = JsonNode.Parse(AiCorrectionPrompt.SchemaJson) }
        };
        if (ClaudeModels.UsesEffort(_model)) output["effort"] = "medium";
        return new JsonObject
        {
            ["model"] = _model,
            ["max_tokens"] = 32000,
            ["system"] = AiCorrectionPrompt.System,
            ["thinking"] = new JsonObject { ["type"] = "adaptive" },
            ["output_config"] = output,
            ["messages"] = new JsonArray { new JsonObject { ["role"] = "user", ["content"] = userMessage } }
        };
    }

    public async Task<AiCorrectionResult> CorrectAsync(string userMessage, CancellationToken ct)
    {
        using var req = Req(HttpMethod.Post, Base + "/messages", BuildParams(userMessage).ToJsonString());
        var body = await Http.SendAsync(_http, req, ct, "Claude").ConfigureAwait(false);
        return ParseMessage(JsonNode.Parse(body));
    }

    /// <summary>Z odpovede Messages API vyberie textový blok s JSON výsledkom.</summary>
    public static AiCorrectionResult ParseMessage(JsonNode? msg)
    {
        var stop = msg?["stop_reason"]?.GetValue<string>();
        if (stop == "refusal") throw new AiServiceException(ServiceErrorKind.Other, "Claude požiadavku odmietol spracovať.");
        if (stop == "max_tokens") throw new AiServiceException(ServiceErrorKind.Other, "Odpoveď Claude bola príliš dlhá a nedokončila sa.");
        var text = string.Concat(msg?["content"]?.AsArray()
            .Where(b => b?["type"]?.GetValue<string>() == "text")
            .Select(b => b?["text"]?.GetValue<string>() ?? "") ?? Array.Empty<string>());
        if (string.IsNullOrWhiteSpace(text)) throw new AiServiceException(ServiceErrorKind.Other, "Claude nevrátil text.");
        return AiCorrectionPrompt.Parse(text);
    }

    public async Task TestAsync(CancellationToken ct)
    {
        using var req = Req(HttpMethod.Get, Base + "/models?limit=1");
        await Http.SendAsync(_http, req, ct, "Claude").ConfigureAwait(false);
    }

    // ----- Message Batches (režim Lacnejšie) -----
    public async Task<string> CreateBatchAsync(IEnumerable<(string CustomId, string UserMessage)> requests, CancellationToken ct)
    {
        var arr = new JsonArray();
        foreach (var (id, msg) in requests) arr.Add(new JsonObject { ["custom_id"] = id, ["params"] = BuildParams(msg) });
        using var req = Req(HttpMethod.Post, Base + "/messages/batches", new JsonObject { ["requests"] = arr }.ToJsonString());
        var body = await Http.SendAsync(_http, req, ct, "Claude").ConfigureAwait(false);
        return JsonNode.Parse(body)?["id"]?.GetValue<string>() ?? throw new AiServiceException(ServiceErrorKind.Other, "Claude: dávka nemá id.");
    }

    public async Task<ClaudeBatchStatus> GetBatchAsync(string id, CancellationToken ct)
    {
        using var req = Req(HttpMethod.Get, $"{Base}/messages/batches/{id}");
        var n = JsonNode.Parse(await Http.SendAsync(_http, req, ct, "Claude").ConfigureAwait(false));
        return new ClaudeBatchStatus(id, n?["processing_status"]?.GetValue<string>() ?? "", n?["results_url"]?.GetValue<string?>());
    }

    /// <summary>Výsledky dávky: custom_id → výsledok alebo chyba.</summary>
    public async Task<Dictionary<string, (AiCorrectionResult? Result, string? Error)>> GetBatchResultsAsync(string id, CancellationToken ct)
    {
        using var req = Req(HttpMethod.Get, $"{Base}/messages/batches/{id}/results");
        return ParseBatchResults(await Http.SendAsync(_http, req, ct, "Claude").ConfigureAwait(false));
    }

    public static Dictionary<string, (AiCorrectionResult? Result, string? Error)> ParseBatchResults(string jsonl)
    {
        var res = new Dictionary<string, (AiCorrectionResult?, string?)>();
        foreach (var line in jsonl.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var n = JsonNode.Parse(line);
            var id = n?["custom_id"]?.GetValue<string>(); if (id == null) continue;
            var type = n?["result"]?["type"]?.GetValue<string>();
            if (type == "succeeded")
            {
                try { res[id] = (ParseMessage(n?["result"]?["message"]), null); }
                catch (Exception ex) { res[id] = (null, ex.Message); }
            }
            else res[id] = (null, type == "errored" ? n?["result"]?["error"]?.ToJsonString() ?? "chyba" : type ?? "neznámy stav");
        }
        return res;
    }
}
