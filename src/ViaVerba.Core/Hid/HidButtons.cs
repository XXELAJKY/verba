namespace ViaVerba.Hid;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
public enum DictationAction { None, Record, Stop, Play, Pause, Rewind, FastForward, InsertMode, NewDictation, Index, Send, F1, F2, F3, F4, FinishDictation }

/// <summary>Jedno tlacidlo = bit v HID reporte (index bajtu + maska).</summary>
/// <summary>Source = rozhranie zariadenia (napr. mi_00), z ktoreho tlacidlo prislo; null = lubovolne (stare nastavenia).</summary>
public record HidButtonBinding(int ByteIndex, byte Mask, DictationAction Action, string? Source = null, string? Label = null);

/// <summary>Fyzicke tlacidlo na mikrofone (nazov podla RecMic II) a jeho predvolena funkcia.</summary>
public record HidButtonLabel(string Key, string Title, DictationAction Default)
{
    public static IReadOnlyList<HidButtonLabel> RecMic { get; } = new[]
    {
        new HidButtonLabel("REC", "REC (nahrávanie)", DictationAction.Record),
        new HidButtonLabel("STOP", "STOP", DictationAction.Stop),
        new HidButtonLabel("PLAY", "PLAY (prehrať)", DictationAction.Play),
        new HidButtonLabel("REW", "REW ◀◀ (späť)", DictationAction.Rewind),
        new HidButtonLabel("FF", "FF ▶▶ (dopredu)", DictationAction.FastForward),
        new HidButtonLabel("NEW", "NEW (nový diktát)", DictationAction.NewDictation),
        new HidButtonLabel("I", "I (index, značka)", DictationAction.Index),
        new HidButtonLabel("F1", "F1", DictationAction.None),
        new HidButtonLabel("F2", "F2", DictationAction.None),
        new HidButtonLabel("F3", "F3", DictationAction.None),
        new HidButtonLabel("F4", "F4 (ukončiť diktát)", DictationAction.FinishDictation),
    };

    public static string ActionTitle(DictationAction a) => a switch
    {
        DictationAction.None => "— nepriradené —",
        DictationAction.Record => "Nahrávať",
        DictationAction.Stop => "Stop",
        DictationAction.Play => "Prehrať",
        DictationAction.Pause => "Pauza",
        DictationAction.Rewind => "Pretočiť späť",
        DictationAction.FastForward => "Pretočiť dopredu",
        DictationAction.NewDictation => "Nový diktát",
        DictationAction.Index => "Index (značka)",
        DictationAction.Send => "Odoslať",
        DictationAction.FinishDictation => "Ukončiť diktát",
        DictationAction.InsertMode => "Vkladanie",
        _ => a.ToString(),
    };

    /// <summary>Funkcie ponukane v zozname (ako kategorie v ODMS, no v jednom zozname).</summary>
    public static IReadOnlyList<DictationAction> Offered { get; } = new[]
    {
        DictationAction.None, DictationAction.Record, DictationAction.Stop, DictationAction.Play, DictationAction.Pause,
        DictationAction.Rewind, DictationAction.FastForward, DictationAction.NewDictation, DictationAction.FinishDictation,
        DictationAction.Index, DictationAction.Send,
    };
}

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
    public const int Rm4110nProductId = 0x029A;

    /// <summary>Predvolene mapovanie pre OM System RecMic II RM-4110N (VID 33A2, PID 029A). Bity zistene na realnom zariadeniu (rozhranie mi_00); I a F1-F3 nie su zname, nastavia sa uceni.</summary>
    public static IReadOnlyList<HidButtonBinding> Rm4110nPreset { get; } = new[]
    {
        new HidButtonBinding(1, 0x10, DictationAction.Record, "mi_00", "REC"),
        new HidButtonBinding(1, 0x01, DictationAction.Stop, "mi_00", "STOP"),
        new HidButtonBinding(1, 0x02, DictationAction.Play, "mi_00", "PLAY"),
        new HidButtonBinding(1, 0x40, DictationAction.Rewind, "mi_00", "REW"),
        new HidButtonBinding(1, 0x08, DictationAction.FastForward, "mi_00", "FF"),
        new HidButtonBinding(2, 0x04, DictationAction.NewDictation, "mi_00", "NEW"),
        new HidButtonBinding(3, 0x40, DictationAction.FinishDictation, "mi_00", "F4"),
    };

    /// <summary>Kopia profilu s predvolenym mapovanim RM-4110N (povodny objekt sa nemeni).</summary>
    public HidButtonProfile WithRm4110nPreset() => new()
    {
        Name = Name, VendorId = VendorId, ProductIds = ProductIds.ToList(), HasButtons = HasButtons, Verified = true,
        Bindings = Rm4110nPreset.ToList(),
    };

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
