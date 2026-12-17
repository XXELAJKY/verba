namespace ViaVerba.Hid;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
public enum DictationAction { None, Record, Stop, Play, Pause, Rewind, FastForward, InsertMode, NewDictation, Index, Send, F1, F2, F3, F4 }

/// <summary>Jedno tlacidlo = bit v HID reporte (index bajtu + maska).</summary>
/// <summary>Source = rozhranie zariadenia (napr. mi_00), z ktoreho tlacidlo prislo; null = lubovolne (stare nastavenia).</summary>
public record HidButtonBinding(int ByteIndex, byte Mask, DictationAction Action, string? Source = null);

public record HidButtonEvent(DictationAction Action, bool Pressed);

/// <summary>Profil mikrofonu. Mapovanie tlacidiel je konfigurovatelne; vyrobne profily su NEOVERENE, kym sa nenauci na realnom zariadeni.</summary>
public class HidButtonProfile
{
    public string Name { get; set; } = "";
    public int VendorId { get; set; }
    public List<int> ProductIds { get; set; } = new();
    public bool HasButtons { get; set; } = true;
    public bool Verified { get; set; }
    public List<HidButtonBinding> Bindings { get; set; } = new();

    public const int OlympusVendorId = 0x07B4;
    public const int OmSystemVendorId = 0x33A2;   // OM Digital Solutions: RM-4110N (PID 029A) a novsie
    public const int PhilipsVendorId = 0x0911;

    /// <summary>Olympus profil berie aj novy kod vyrobcu OM System.</summary>
    public bool MatchesVendor(int vid) => VendorId != 0 && (vid == VendorId || (VendorId == OlympusVendorId && vid == OmSystemVendorId));

    public static IReadOnlyList<HidButtonProfile> BuiltIn { get; } = new[]
    {
        new HidButtonProfile { Name = "Olympus/OM System RecMic II (RM-4xxx)", VendorId = OlympusVendorId },
        new HidButtonProfile { Name = "Philips SpeechMike", VendorId = PhilipsVendorId },
        new HidButtonProfile { Name = "Lubovolny mikrofon Windows (bez tlacidiel)", VendorId = 0, HasButtons = false, Verified = true },
    };
}

/// <summary>Prevadza HID reporty na udalosti stlacenia/pustenia podla mapovania. Reaguje len na zmenu stavu.</summary>
public class HidButtonMapper
{
    private readonly HidButtonProfile _profile;
    private readonly Dictionary<string, byte[]> _prevBySource = new();

    public HidButtonMapper(HidButtonProfile profile) => _profile = profile;

    public IReadOnlyList<HidButtonEvent> Process(byte[] report) => Process("", report);

    public IReadOnlyList<HidButtonEvent> Process(string source, byte[] report)
    {
        var events = new List<HidButtonEvent>();
        var _prev = _prevBySource.TryGetValue(source, out var pv) ? pv : Array.Empty<byte>();
        foreach (var b in _profile.Bindings)
        {
            if (b.Source != null && source != "" && b.Source != source) continue;
            bool now = b.ByteIndex < report.Length && (report[b.ByteIndex] & b.Mask) != 0;
            bool before = b.ByteIndex < _prev.Length && (_prev[b.ByteIndex] & b.Mask) != 0;
            if (now != before) events.Add(new HidButtonEvent(b.Action, now));
        }
        _prevBySource[source] = (byte[])report.Clone();
        return events;
    }

    /// <summary>Rezim ucenia: vrati bity, ktore sa v novom reporte nastavili oproti predoslemu.</summary>
    public static IReadOnlyList<(int ByteIndex, byte Mask)> NewlySetBits(byte[] previous, byte[] current)
    {
        var res = new List<(int, byte)>();
        for (int i = 0; i < current.Length; i++)
        {
            byte before = i < previous.Length ? previous[i] : (byte)0;
            byte added = (byte)(current[i] & ~before);
            for (int bit = 0; bit < 8; bit++)
                if ((added & (1 << bit)) != 0) res.Add((i, (byte)(1 << bit)));
        }
        return res;
    }
}
