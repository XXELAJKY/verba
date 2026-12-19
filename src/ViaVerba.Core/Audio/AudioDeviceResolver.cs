namespace ViaVerba.Audio;

/// <summary>Vyber vstupneho zariadenia podla nazvu (cislo zariadenia sa vo Windows meni po pripojeni dalsich zariadeni).</summary>
public static class AudioDeviceResolver
{
    /// <summary>Zo zoznamu "i: Nazov" vrati nazvy bez cisla.</summary>
    public static string NameOf(string listEntry)
    {
        int i = listEntry.IndexOf(": ", StringComparison.Ordinal);
        return i >= 0 && i <= 3 ? listEntry[(i + 2)..] : listEntry;
    }

    /// <summary>Najde index podla ulozeneho nazvu (presne, potom zaciatok: WaveIn skracuje nazvy na 31 znakov). Bez nazvu alebo bez zhody pouzije ulozene cislo.</summary>
    public static (int Index, bool Matched) Resolve(IReadOnlyList<string> names, string? savedName, int savedIndex)
    {
        int fallback = names.Count == 0 ? 0 : Math.Clamp(savedIndex, 0, names.Count - 1);
        if (string.IsNullOrWhiteSpace(savedName)) return (fallback, true);
        for (int i = 0; i < names.Count; i++)
            if (string.Equals(names[i], savedName, StringComparison.OrdinalIgnoreCase)) return (i, true);
        for (int i = 0; i < names.Count; i++)
            if (names[i].StartsWith(savedName, StringComparison.OrdinalIgnoreCase) || savedName.StartsWith(names[i], StringComparison.OrdinalIgnoreCase)) return (i, true);
        return (fallback, false);
    }
}
