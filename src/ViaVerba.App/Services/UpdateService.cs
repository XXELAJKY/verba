using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Threading;
using ViaVerba.Updates;

namespace ViaVerba.Services;

public enum UpdateState { None, Checking, Downloading, Ready, Error }

/// <summary>
/// Automaticke aktualizacie z GitHubu: po starte (s oneskorenim) a potom kazde 4 hodiny stiahne latest.json z posledneho vydania,
/// porovna verziu, na pozadi stiahne instalator, overi SHA-256 a ponukne Nainstalovat. Instalacia je tichá a program sa spusti znova.
/// Chyby idu len do stavu a spravy, program nikdy nezhodia. Prenosna verzia (ZIP bez odinstalovaca) sa neaktualizuje sama, len upozorni.
/// </summary>
public sealed class UpdateService
{
    private static readonly HttpClient Http = CreateHttp();
    private readonly Func<bool> _enabled;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromHours(4) };
    private DispatcherTimer? _first;
    private bool _busy;

    public UpdateState State { get; private set; } = UpdateState.None;
    public string? Version { get; private set; }
    public string Message { get; private set; } = "";
    public string? InstallerPath { get; private set; }
    public UpdateInfo? Info { get; private set; }
    /// <summary>Zmena stavu (vzdy vo vlakne okna).</summary>
    public event Action? Changed;

    /// <summary>Program je nainstalovany instalatorom (je vedla neho unins000.exe), teda sa da aktualizovat ticho.</summary>
    public static bool IsInstalled => File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    public UpdateService(Func<bool> enabled) { _enabled = enabled; }

    private static HttpClient CreateHttp()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("ViaVerba/" + AppVersion.Version);
        return h;
    }

    /// <summary>Prva kontrola po 60 s (Windows este dokoncuje spustenie), dalsie kazde 4 h.</summary>
    public void Start()
    {
#if DEBUG
        return;
#else
        _first = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        _first.Tick += async (_, _) => { _first!.Stop(); if (_enabled()) await CheckAsync(false); };
        _first.Start();
        _timer.Tick += async (_, _) => { if (_enabled()) await CheckAsync(false); };
        _timer.Start();
#endif
    }

    /// <summary>Rucna kontrola (tlacidlo v okne Autor); vrati text vysledku.</summary>
    public async Task<string> CheckAsync(bool manual)
    {
        if (_busy) return Message;
        if (State == UpdateState.Ready && InstallerPath != null && File.Exists(InstallerPath)) return Message;
        _busy = true; Set(UpdateState.Checking, null, "Kontrolujem aktualizácie…");
        try
        {
            var json = await Http.GetStringAsync(UpdateInfo.FeedUrl);
            var info = UpdateInfo.Parse(json);
            if (info == null) { Set(UpdateState.None, null, "Súbor verzie na GitHube je neplatný."); return Message; }
            if (!UpdateInfo.IsNewer(info.Version, AppVersion.Version)) { Set(UpdateState.None, null, $"Máte najnovšiu verziu ({AppVersion.Pretty})."); return Message; }
            Info = info;
            if (!IsInstalled)
            {
                Set(UpdateState.Ready, info.Version, $"Je nová verzia {PrettyOf(info.Version)}. Táto kópia je prenosná (ZIP), stiahnite ju zo stránky vydaní.");
                return Message;
            }
            Set(UpdateState.Downloading, info.Version, $"Sťahujem verziu {PrettyOf(info.Version)}…");
            var dir = Path.Combine(Path.GetTempPath(), "ViaVerba-update");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, Path.GetFileName(new Uri(info.Url).LocalPath));
            var part = file + ".part";
            using (var resp = await Http.GetAsync(info.Url, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                await using var src = await resp.Content.ReadAsStreamAsync();
                await using var dst = File.Create(part);
                await src.CopyToAsync(dst);
            }
            if (!UpdateInfo.VerifySha256(part, info.Sha256)) { try { File.Delete(part); } catch { } Set(UpdateState.Error, info.Version, "Sťahovanie je poškodené (nesedí kontrolný súčet), skúsim neskôr."); return Message; }
            if (File.Exists(file)) File.Delete(file);
            File.Move(part, file);
            InstallerPath = file;
            Set(UpdateState.Ready, info.Version, $"Nová verzia {PrettyOf(info.Version)} je pripravená.");
        }
        catch (Exception ex)
        {
            Set(UpdateState.Error, null, manual ? "Kontrola zlyhala: " + ex.Message : "Aktualizácie: nedostupné.");
        }
        finally { _busy = false; }
        return Message;
    }

    /// <summary>Spusti ticho instalator a vrati true; volajuci ma program hned ukoncit.</summary>
    public bool InstallNow()
    {
        if (State != UpdateState.Ready || InstallerPath == null || !File.Exists(InstallerPath)) return false;
        try
        {
            var psi = new ProcessStartInfo(InstallerPath) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(InstallerPath)! };
            foreach (var a in UpdateInfo.InstallerArgs(Environment.ProcessPath ?? AppContext.BaseDirectory)) psi.ArgumentList.Add(a);
            Process.Start(psi);
            return true;
        }
        catch (Exception ex) { Set(UpdateState.Error, Version, "Inštalácia sa nespustila: " + ex.Message); return false; }
    }

    public void OpenReleasesPage()
    {
        try { Process.Start(new ProcessStartInfo(UpdateInfo.ReleasesPage) { UseShellExecute = true }); } catch { }
    }

    private static string PrettyOf(string v) => v.Replace("-", " ");

    private void Set(UpdateState s, string? version, string msg)
    {
        State = s; if (version != null) Version = version; Message = msg;
        Changed?.Invoke();
    }
}
