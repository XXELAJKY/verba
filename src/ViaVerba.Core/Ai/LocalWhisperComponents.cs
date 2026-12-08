using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace ViaVerba.Ai;

/// <summary>Model Whisper (ggml) na stiahnutie.</summary>
public record WhisperModelInfo(string Id, string FileName, long SizeMb, string Title);

/// <summary>
/// Súčasti Whispera v PC: modely ggml a voliteľné GPU súčasti (CUDA). Sťahujú sa na požiadanie do %LOCALAPPDATA%\ViaVerba\whisper,
/// aby inštalátor zostal malý. Názvy a modely sú rovnaké ako vo Via.Scripta (LocalWhisperComponents).
/// </summary>
public static class LocalWhisperComponents
{
    public const string WhisperNetVersion = "1.9.1";
    public const string ModelBaseUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/";

    public static readonly WhisperModelInfo[] Models =
    {
        new("large-v3-turbo", "ggml-large-v3-turbo.bin", 1624, "large-v3-turbo · 1,6 GB · predvolený, najpresnejší"),
        new("large-v3-turbo-q5_0", "ggml-large-v3-turbo-q5_0.bin", 574, "large-v3-turbo (komprimovaný) · 0,6 GB · rýchlejší na procesore"),
        new("medium", "ggml-medium.bin", 1533, "medium · 1,5 GB"),
        new("small", "ggml-small.bin", 488, "small · 0,5 GB · najrýchlejší, menej presný"),
    };

    public static string Root { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViaVerba", "whisper");
    public static string ModelsDir => Path.Combine(Root, "models");

    public static WhisperModelInfo Model(string id) => Models.FirstOrDefault(m => m.Id == id) ?? Models[0];
    public static string ModelPath(string id) => Path.Combine(ModelsDir, Model(id).FileName);

    public static bool IsModelInstalled(string id)
    {
        var f = new FileInfo(ModelPath(id));
        return f.Exists && f.Length > Model(id).SizeMb * 1024L * 1024 * 9 / 10;
    }

    /// <summary>GPU balík podľa verzie CUDA (13 → Cuda, 12 → Cuda12).</summary>
    public static string CudaPackage(int cudaMajor) => cudaMajor >= 13 ? "Whisper.net.Runtime.Cuda.Windows" : "Whisper.net.Runtime.Cuda12.Windows";

    /// <summary>GPU súčasti sú stiahnuté (aspoň jedna verzia CUDA).</summary>
    public static bool IsGpuRuntimeInstalled()
    {
        var r = Path.Combine(Root, "runtimes");
        return Directory.Exists(r) && Directory.EnumerateDirectories(r, "cuda*").Any(d => File.Exists(Path.Combine(d, "win-x64", "whisper.dll")));
    }

    /// <summary>Nainštalovaná verzia CUDA (12, 13…) podľa knižnice cudart; null = CUDA nie je.</summary>
    public static int? DetectCudaMajor()
    {
        var dirs = new List<string>();
        foreach (System.Collections.DictionaryEntry e in Environment.GetEnvironmentVariables())
            if (e.Key is string k && k.StartsWith("CUDA_PATH", StringComparison.OrdinalIgnoreCase) && e.Value is string v) dirs.Add(Path.Combine(v, "bin"));
        dirs.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        int? best = null;
        foreach (var d in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (!Directory.Exists(d)) continue;
                foreach (var f in Directory.EnumerateFiles(d, "cudart64_*.dll"))
                {
                    var tail = Path.GetFileNameWithoutExtension(f)["cudart64_".Length..];
                    var digits = new string(tail.TakeWhile(char.IsDigit).ToArray());
                    if (digits.Length >= 2 && int.TryParse(digits[..2], out var major) && major >= 11) best = Math.Max(best ?? 0, major);
                }
            }
            catch { }
        }
        return best;
    }

    /// <summary>Je v PC grafická karta NVIDIA (ovládač nvcuda.dll)?</summary>
    public static bool HasNvidiaDriver() =>
        OperatingSystem.IsWindows() && File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "nvcuda.dll"));

    /// <summary>Stiahne súbor cez .part (pri prerušení sa nič nepokazí) s priebehom (stiahnuté bajty, celkom).</summary>
    public static async Task DownloadAsync(string url, string dest, IProgress<(long Done, long? Total)>? progress, CancellationToken ct, HttpClient? http = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        var part = dest + ".part";
        var client = http ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        try
        {
            using var resp = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            long? total = resp.Content.Headers.ContentLength;
            await using (var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var dst = File.Create(part))
            {
                var buf = new byte[1 << 16]; long done = 0; int n; var last = DateTime.MinValue;
                while ((n = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                    done += n;
                    if ((DateTime.Now - last).TotalMilliseconds > 200) { progress?.Report((done, total)); last = DateTime.Now; }
                }
                progress?.Report((done, total));
            }
            File.Move(part, dest, true);
        }
        catch { try { File.Delete(part); } catch { } throw; }
        finally { if (http == null) client.Dispose(); }
    }

    public static Task DownloadModelAsync(string id, IProgress<(long, long?)>? progress, CancellationToken ct) =>
        DownloadAsync(ModelBaseUrl + Model(id).FileName, ModelPath(id), progress, ct);

    /// <summary>Stiahne GPU balík Whisper.net z nuget.org a rozbalí jeho knižnice do Root\runtimes\… (podľa .targets balíka).</summary>
    public static async Task InstallGpuRuntimeAsync(int cudaMajor, IProgress<(long, long?)>? progress, CancellationToken ct)
    {
        var id = CudaPackage(cudaMajor).ToLowerInvariant();
        var url = $"https://api.nuget.org/v3-flatcontainer/{id}/{WhisperNetVersion}/{id}.{WhisperNetVersion}.nupkg";
        var tmp = Path.Combine(Path.GetTempPath(), "ViaVerba", id + ".nupkg");
        await DownloadAsync(url, tmp, progress, ct).ConfigureAwait(false);
        try { ExtractRuntime(tmp, Root); }
        finally { try { File.Delete(tmp); } catch { } }
    }

    /// <summary>Rozbalí z balíka súbory pre win-x64 na miesta podľa TargetPath v build/*.targets.</summary>
    public static int ExtractRuntime(string nupkg, string root)
    {
        using var zip = ZipFile.OpenRead(nupkg);
        var targets = zip.Entries.FirstOrDefault(e => e.FullName.StartsWith("build/", StringComparison.OrdinalIgnoreCase) && e.FullName.EndsWith(".targets", StringComparison.OrdinalIgnoreCase))
                      ?? throw new InvalidDataException("Balík neobsahuje build/*.targets.");
        string xml; using (var r = new StreamReader(targets.Open())) xml = r.ReadToEnd();
        int n = 0;
        foreach (var (entry, target) in ParseTargets(xml).Where(t => t.Target.Contains("win-x64", StringComparison.OrdinalIgnoreCase)))
        {
            var e = zip.GetEntry(entry) ?? throw new InvalidDataException("V balíku chýba " + entry);
            var dest = Path.GetFullPath(Path.Combine(root, target));
            if (!dest.StartsWith(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase)) continue;   // nič mimo koreňa
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            e.ExtractToFile(dest, true); n++;
        }
        if (n == 0) throw new InvalidDataException("Balík neobsahuje knižnice pre Windows x64.");
        return n;
    }

    /// <summary>Z .targets vyberie dvojice (súbor v balíku, cieľová cesta): Include="$(MSBuildThisFileDirectory)win-x64\x.dll" + TargetPath.</summary>
    public static List<(string Entry, string Target)> ParseTargets(string xml)
    {
        var res = new List<(string, string)>();
        var doc = XDocument.Parse(xml);
        foreach (var el in doc.Descendants().Where(e => e.Name.LocalName == "None"))
        {
            var inc = el.Attribute("Include")?.Value;
            var target = el.Elements().FirstOrDefault(x => x.Name.LocalName == "TargetPath")?.Value;
            if (inc == null || target == null || !inc.Contains("$(MSBuildThisFileDirectory)")) continue;
            var rel = inc.Replace("$(MSBuildThisFileDirectory)", "").Replace('\\', '/');
            res.Add(("build/" + rel, target.Replace('\\', '/')));
        }
        return res;
    }

    /// <summary>Úvodná výzva pre Whisper: pomôže s lekárskymi výrazmi zo slovníka (obmedzená dĺžka).</summary>
    public static string BuildPrompt(IEnumerable<DictionaryEntry> dict)
    {
        var words = dict.Select(d => string.IsNullOrWhiteSpace(d.Correct) ? d.Term : d.Correct).Where(w => !string.IsNullOrWhiteSpace(w)).Distinct().Take(60);
        var p = "Lekárska správa, rádiologický nález. " + string.Join(", ", words);
        return p.Length > 600 ? p[..600] : p;
    }
}
