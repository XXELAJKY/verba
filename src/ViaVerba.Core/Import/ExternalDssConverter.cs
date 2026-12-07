using System.Diagnostics;
using NAudio.Wave;

namespace ViaVerba.Import;

/// <summary>
/// Prevod DSS/DS2 cez externy dekoder (napr. dss-decode alebo ffmpeg pre DSS SP). Nastroj sa spusta v docasnom priecinku na KOPII vstupu,
/// vystupny WAV sa hlada podla {out} alebo ako novy .wav v tom priecinku. Heslo sifrovaneho DS2 ide cez premennu prostredia, nie cez argumenty.
/// </summary>
public sealed class ExternalDssConverter : IDssConverter
{
    private readonly string _exe;
    private readonly string _args;
    private readonly TimeSpan _timeout;
    public string? Password { get; set; }
    public string EnvPasswordVariable { get; set; } = "DSS_CODEC_PASSWORD";

    public ExternalDssConverter(string exePath, string argsTemplate = "-r 16000 \"{in}\"", TimeSpan? timeout = null)
    {
        _exe = exePath; _args = argsTemplate; _timeout = timeout ?? TimeSpan.FromMinutes(2);
    }

    public bool IsAvailable => File.Exists(_exe);

    public void ConvertToWav(string source, string targetWav)
    {
        if (!IsAvailable) throw new DssConverterUnavailableException("Dekoder DSS/DS2 sa nenasiel: " + _exe);
        var work = Path.Combine(Path.GetTempPath(), "vv_dss_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var input = Path.Combine(work, "input" + Path.GetExtension(source));
            var output = Path.Combine(work, "output.wav");
            File.Copy(source, input);
            var psi = new ProcessStartInfo(_exe, _args.Replace("{in}", input).Replace("{out}", output))
            {
                WorkingDirectory = work, RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true
            };
            if (!string.IsNullOrEmpty(Password)) psi.Environment[EnvPasswordVariable] = Password;
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("Dekoder sa nepodarilo spustit.");
            var err = p.StandardError.ReadToEndAsync();
            p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(_timeout))
            {
                try { p.Kill(true); } catch { }
                throw new TimeoutException("Dekoder neodpovedal vcas.");
            }
            if (p.ExitCode != 0) throw new InvalidDataException($"Dekoder zlyhal ({p.ExitCode}): {Trim(err.GetAwaiter().GetResult())}");

            var produced = File.Exists(output) ? output
                : Directory.EnumerateFiles(work, "*.wav", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (produced is null) throw new InvalidDataException("Dekoder nevytvoril WAV (mozno je subor sifrovany alebo poskodeny).");
            using (var r = new WaveFileReader(produced)) if (r.TotalTime <= TimeSpan.Zero) throw new InvalidDataException("Vysledny WAV je prazdny.");
            File.Move(produced, targetWav, true);
        }
        finally { try { Directory.Delete(work, true); } catch { } }
    }

    private static string Trim(string s) => s.Length > 300 ? s[..300] + "…" : s.Trim();
}

public static class DssConverterLocator
{
    /// <summary>Hlada dekoder v priecinku tools vedla aplikacie: najprv dss-decode (DSS aj DS2), potom ffmpeg (len DSS SP). Vrati null, ak ziadny nie je.</summary>
    public static IDssConverter? Find(string appDir)
    {
        var tools = Path.Combine(appDir, "tools");
        foreach (var name in new[] { "dss-decode.exe", "dss-decode" })
        {
            var p = Path.Combine(tools, name);
            if (File.Exists(p)) return new ExternalDssConverter(p, "-r 16000 \"{in}\"");
        }
        foreach (var name in new[] { "ffmpeg.exe", "ffmpeg" })
        {
            var p = Path.Combine(tools, name);
            if (File.Exists(p)) return new ExternalDssConverter(p, "-y -i \"{in}\" -ar 16000 -ac 1 \"{out}\"");
        }
        return null;
    }
}
