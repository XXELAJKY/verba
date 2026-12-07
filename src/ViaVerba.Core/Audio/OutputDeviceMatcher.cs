namespace ViaVerba.Audio;

/// <summary>Najde vo vystupnych zvukovych zariadeniach Windows reproduktor diktafonu (mikrofonu).</summary>
public static class OutputDeviceMatcher
{
    public static readonly string[] Keywords = { "RecMic", "Olympus", "OM System", "OM Digital", "SpeechMike", "Philips", "DPM" };

    /// <param name="names">nazvy vystupnych zariadeni v poradi Windows</param>
    /// <param name="preferred">rucne zvolene zariadenie (nazov); null = automaticky</param>
    /// <returns>index zariadenia alebo -1, ak sa nenaslo</returns>
    public static int FindDictaphone(IReadOnlyList<string> names, string? preferred)
    {
        if (!string.IsNullOrWhiteSpace(preferred))
        {
            for (int i = 0; i < names.Count; i++) if (string.Equals(names[i], preferred, StringComparison.OrdinalIgnoreCase)) return i;
            for (int i = 0; i < names.Count; i++) if (names[i].StartsWith(preferred, StringComparison.OrdinalIgnoreCase) || preferred.StartsWith(names[i], StringComparison.OrdinalIgnoreCase)) return i;
        }
        foreach (var k in Keywords)
            for (int i = 0; i < names.Count; i++) if (names[i].Contains(k, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }
}
