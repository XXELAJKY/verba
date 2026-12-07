namespace ViaVerba.Import;

public enum AudioContainer { Unknown, Wav, Dss, Ds2 }

public class DssConverterUnavailableException : Exception
{
    public DssConverterUnavailableException(string msg) : base(msg) { }
}

/// <summary>Prevod DSS/DS2 na WAV. Format je uzavrety, implementacia ma vyuzit kodek nainstalovany s ODMS/DSS Player (iba Windows).</summary>
public interface IDssConverter
{
    bool IsAvailable { get; }
    void ConvertToWav(string source, string targetWav);
}

public static class DictationImport
{
    /// <summary>Rozpozna format podla hlavicky: WAV = "RIFF....WAVE", DSS = 0x02 "dss", DS2 = 0x03 "ds2".</summary>
    public static AudioContainer Detect(string path)
    {
        var h = new byte[12];
        int n;
        using (var f = File.OpenRead(path)) n = f.Read(h, 0, h.Length);
        if (n >= 12 && h[0] == 'R' && h[1] == 'I' && h[2] == 'F' && h[3] == 'F' && h[8] == 'W' && h[9] == 'A' && h[10] == 'V' && h[11] == 'E') return AudioContainer.Wav;
        if (n >= 4 && h[0] == 0x02 && h[1] == 'd' && h[2] == 's' && h[3] == 's') return AudioContainer.Dss;
        if (n >= 4 && h[0] == 0x03 && h[1] == 'd' && h[2] == 's' && h[3] == '2') return AudioContainer.Ds2;
        return AudioContainer.Unknown;
    }

    /// <summary>Vrati cestu k WAV v cielovom priecinku. WAV skopiruje, DSS/DS2 prevedie cez konvertor.</summary>
    public static string Import(string source, string targetDir, IDssConverter? converter)
    {
        Directory.CreateDirectory(targetDir);
        var kind = Detect(source);
        var name = Path.GetFileNameWithoutExtension(source);
        var target = Path.Combine(targetDir, name + ".wav");
        if (File.Exists(target)) target = Path.Combine(targetDir, $"{name}_{DateTime.Now:HHmmss}.wav");
        switch (kind)
        {
            case AudioContainer.Wav:
                File.Copy(source, target);
                return target;
            case AudioContainer.Dss:
            case AudioContainer.Ds2:
                if (converter is null || !converter.IsAvailable)
                    throw new DssConverterUnavailableException($"Format {kind} vyzaduje kodek z ODMS/DSS Player. Nainstalujte ho alebo subor najprv exportujte na WAV.");
                converter.ConvertToWav(source, target);
                return target;
            default:
                throw new InvalidDataException("Nerozpoznany zvukovy format.");
        }
    }
}
