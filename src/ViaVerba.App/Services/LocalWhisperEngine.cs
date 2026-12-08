using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using ViaVerba.Ai;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace ViaVerba.Services;

/// <summary>
/// Whisper v PC (Whisper.net / whisper.cpp): zvuk neopustí počítač. Procesor je súčasťou programu,
/// GPU (NVIDIA CUDA) sa stiahne na požiadanie do %LOCALAPPDATA%\ViaVerba\whisper. Model sa načíta raz a drží sa v pamäti.
/// </summary>
public sealed class LocalWhisperEngine : ISttClient
{
    private static readonly SemaphoreSlim Gate = new(1);
    private static WhisperFactory? _factory;
    private static string? _factoryKey;
    private static bool _runtimeConfigured;
    private static bool? _gpuAtStart;

    private readonly AiSettings _s;
    private readonly Func<string> _prompt;
    public LocalWhisperEngine(AiSettings s, Func<string>? prompt = null) { _s = s; _prompt = prompt ?? (() => ""); }

    /// <summary>Ktorá knižnica beží (CPU / CUDA); null = ešte sa nenačítala.</summary>
    public static string? LoadedRuntime => RuntimeOptions.LoadedLibrary?.ToString();

    /// <summary>Voľba CPU/GPU sa dá zmeniť len do prvého načítania (potom po reštarte programu).</summary>
    public static bool NeedsRestartFor(bool gpu) => _gpuAtStart != null && _gpuAtStart != gpu;

    private static void ConfigureRuntime(bool gpu)
    {
        if (_runtimeConfigured) return;
        _runtimeConfigured = true; _gpuAtStart = gpu;
        // koreň pre stiahnuté GPU knižnice (runtimes\cuda\win-x64); procesorová verzia je pri programe
        RuntimeOptions.LibraryPath = Path.Combine(LocalWhisperComponents.Root, "whisper.dll");
        RuntimeOptions.RuntimeLibraryOrder = gpu && LocalWhisperComponents.IsGpuRuntimeInstalled()
            ? new List<RuntimeLibrary> { RuntimeLibrary.Cuda, RuntimeLibrary.Cuda12, RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx }
            : new List<RuntimeLibrary> { RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx };
    }

    private WhisperFactory Factory()
    {
        var model = LocalWhisperComponents.ModelPath(_s.WhisperLocalModel);
        if (!LocalWhisperComponents.IsModelInstalled(_s.WhisperLocalModel))
            throw new AiServiceException(ServiceErrorKind.Auth, "Model Whispera nie je stiahnutý (Nastavenia → AI → Whisper v PC → Inštalovať).");
        ConfigureRuntime(_s.WhisperLocalGpu);
        var key = model + "|" + _s.WhisperLocalGpu;
        if (_factory != null && _factoryKey == key) return _factory;
        _factory?.Dispose(); _factory = null;
        try { _factory = WhisperFactory.FromPath(model, new WhisperFactoryOptions { UseGpu = _s.WhisperLocalGpu }); }
        catch (Exception ex)
        {
            throw new AiServiceException(ServiceErrorKind.Other, "Whisper v PC sa nepodarilo spustiť: " + ex.Message +
                " Ak chýba knižnica, nainštalujte Microsoft Visual C++ Redistributable (x64).", null, ex);
        }
        _factoryKey = key;
        return _factory;
    }

    /// <summary>Nahrávku prevedie na 16 kHz mono (float), ako to Whisper potrebuje.</summary>
    public static float[] LoadSamples(string wavPath, TimeSpan? maxLength = null)
    {
        using var reader = new AudioFileReader(wavPath);
        ISampleProvider sp = reader;
        if (sp.WaveFormat.Channels == 2) sp = new StereoToMonoSampleProvider(sp);
        else if (sp.WaveFormat.Channels > 2) throw new AiServiceException(ServiceErrorKind.BadInput, "Nahrávka má viac ako 2 kanály.");
        if (sp.WaveFormat.SampleRate != 16000) sp = new WdlResamplingSampleProvider(sp, 16000);
        long max = maxLength is { } m ? (long)(m.TotalSeconds * 16000) : long.MaxValue;
        var list = new List<float>((int)Math.Min(max, Math.Max(16000, reader.Length / 4)));
        var buf = new float[16000];
        int n;
        while (list.Count < max && (n = sp.Read(buf, 0, buf.Length)) > 0) list.AddRange(n == buf.Length ? buf : buf.Take(n));
        if (list.Count > max) list.RemoveRange((int)max, list.Count - (int)max);
        return list.ToArray();
    }

    public async Task<string> TranscribeAsync(string wavPath, CancellationToken ct)
    {
        var samples = await Task.Run(() => LoadSamples(wavPath), ct).ConfigureAwait(false);
        return await RunAsync(samples, ct).ConfigureAwait(false);
    }

    /// <summary>Prepis úseku (16 kHz mono) – živý prepis po úsekoch.</summary>
    public Task<string> TranscribeSamplesAsync(float[] samples, CancellationToken ct) => RunAsync(samples, ct);

    /// <summary>Načíta model vopred (prvý úsek živého prepisu by inak čakal).</summary>
    public Task WarmUpAsync() => Task.Run(async () => { await Gate.WaitAsync(); try { Factory(); } finally { Gate.Release(); } });

    private async Task<string> RunAsync(float[] samples, CancellationToken ct)
    {
        await Gate.WaitAsync(ct).ConfigureAwait(false);   // jeden prepis naraz: počítač ho zaťaží naplno
        try
        {
            var f = Factory();
            var b = f.CreateBuilder().WithLanguage(_s.WhisperLanguage.Length > 0 ? _s.WhisperLanguage : "sk");
            int threads = _s.WhisperLocalThreads > 0 ? _s.WhisperLocalThreads : Math.Max(1, Environment.ProcessorCount - 1);
            b = b.WithThreads(Math.Min(threads, 16));
            var prompt = _prompt();
            if (!string.IsNullOrWhiteSpace(prompt)) b = b.WithPrompt(prompt);
            await using var p = b.Build();
            var sb = new StringBuilder();
            await foreach (var seg in p.ProcessAsync(samples, ct).ConfigureAwait(false))
            {
                var t = seg.Text?.Trim();
                if (string.IsNullOrEmpty(t) || t.StartsWith("[") && t.EndsWith("]")) continue;   // [BLANK_AUDIO] a pod.
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(t);
            }
            return sb.ToString();
        }
        finally { Gate.Release(); }
    }

    /// <summary>Test: načíta model a prepíše 30 s (z poslednej nahrávky, inak ticho). Vráti trvanie a použitú knižnicu.</summary>
    public async Task<(TimeSpan Took, string Runtime, string Text)> BenchmarkAsync(string? sampleWav, CancellationToken ct)
    {
        float[] samples = sampleWav != null && File.Exists(sampleWav)
            ? await Task.Run(() => LoadSamples(sampleWav, TimeSpan.FromSeconds(30)), ct).ConfigureAwait(false)
            : new float[16000 * 30];
        if (samples.Length < 16000) samples = new float[16000 * 30];
        var sw = Stopwatch.StartNew();
        var text = await RunAsync(samples, ct).ConfigureAwait(false);
        sw.Stop();
        return (sw.Elapsed, LoadedRuntime ?? "?", text);
    }

    public async Task TestAsync(CancellationToken ct) => await BenchmarkAsync(null, ct).ConfigureAwait(false);

    /// <summary>Uvoľní model z pamäte (napr. po zmene modelu).</summary>
    public static void Unload() { _factory?.Dispose(); _factory = null; _factoryKey = null; }
}
