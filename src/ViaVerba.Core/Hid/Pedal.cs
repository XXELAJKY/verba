using System;
using System.Collections.Generic;
using System.Linq;

namespace ViaVerba.Hid;

/// <summary>Funkcie pedála (rovnaké ako vo Via.Scripta: späť, prehrať, dopredu, Hotové, Uložiť rozpracované).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
public enum PedalAction { Play, Rewind, FastForward, Done, SaveDraft }

public record PedalBinding(int ByteIndex, byte Mask, PedalAction Action);

/// <summary>Nastavenia pedála (Olympus RS-27/28 a iné HID pedále) a klávesov, ktoré ho nahrádzajú.</summary>
public class PedalSettings
{
    public bool Enabled { get; set; } = true;
    /// <summary>Zvolené zariadenie (VID/PID); 0 = prvé nájdené od Olympusu (07B4).</summary>
    public int VendorId { get; set; } = HidButtonProfile.OlympusVendorId;
    public int ProductId { get; set; }
    public string? DeviceName { get; set; }
    public List<PedalBinding> Bindings { get; set; } = new();
    /// <summary>Držanie = hrá, pustenie = pauza (predvolené). Inak kliknutie = štart / pauza.</summary>
    public bool HoldToPlay { get; set; } = true;
    /// <summary>Pri pauze sa vrátiť o N sekúnd (0 = nie).</summary>
    public double BackOnPauseSeconds { get; set; } = 2;
    /// <summary>Skok späť / dopredu v sekundách.</summary>
    public double SeekSeconds { get; set; } = 3;
    /// <summary>Klávesy namiesto pedála (názvy System.Windows.Input.Key; prázdne = vypnuté).</summary>
    public string KeyRewind { get; set; } = "F9";
    public string KeyPlay { get; set; } = "F10";
    public string KeyForward { get; set; } = "F11";

    public bool IsConfigured => Bindings.Any(b => b.Action == PedalAction.Play);

    public static string ActionTitle(PedalAction a) => a switch
    {
        PedalAction.Play => "Prehrať", PedalAction.Rewind => "Skok späť", PedalAction.FastForward => "Skok dopredu",
        PedalAction.Done => "Hotové (uložiť)", PedalAction.SaveDraft => "Uložiť rozpracované", _ => a.ToString()
    };

    /// <summary>Priradí funkciu bitu; ten istý bit nemôže mať dve funkcie. Vráti funkciu, ktorú bit mal predtým (alebo null).</summary>
    public PedalAction? Assign(int byteIndex, byte mask, PedalAction action)
    {
        var old = Bindings.FirstOrDefault(b => b.ByteIndex == byteIndex && b.Mask == mask);
        Bindings.RemoveAll(b => b.Action == action || (b.ByteIndex == byteIndex && b.Mask == mask));
        Bindings.Add(new PedalBinding(byteIndex, mask, action));
        return old != null && old.Action != action ? old.Action : null;
    }
}

public record PedalEvent(PedalAction Action, bool Pressed);

/// <summary>HID report pedála → udalosti stlačenia a pustenia.</summary>
public class PedalMapper
{
    private readonly IReadOnlyList<PedalBinding> _bindings;
    private byte[] _prev = Array.Empty<byte>();
    public PedalMapper(IReadOnlyList<PedalBinding> bindings) => _bindings = bindings;

    public IReadOnlyList<PedalEvent> Process(byte[] report)
    {
        var res = new List<PedalEvent>();
        foreach (var b in _bindings)
        {
            bool now = b.ByteIndex < report.Length && (report[b.ByteIndex] & b.Mask) != 0;
            bool before = b.ByteIndex < _prev.Length && (_prev[b.ByteIndex] & b.Mask) != 0;
            if (now != before) res.Add(new PedalEvent(b.Action, now));
        }
        _prev = (byte[])report.Clone();
        return res;
    }
}

/// <summary>
/// Logika prehrávania podľa pedála (bez UI, testovateľná): držanie = hrá / kliknutie = prepína, pauza = krok späť.
/// Výstupom sú príkazy pre prehrávač.
/// </summary>
public enum PlayerCommand { Play, Pause, Toggle, Back, Forward, Done, SaveDraft }

public static class PedalLogic
{
    public static PlayerCommand? Translate(PedalAction a, bool pressed, bool holdToPlay) => a switch
    {
        PedalAction.Play when holdToPlay => pressed ? PlayerCommand.Play : PlayerCommand.Pause,
        PedalAction.Play => pressed ? PlayerCommand.Toggle : null,
        PedalAction.Rewind => pressed ? PlayerCommand.Back : null,
        PedalAction.FastForward => pressed ? PlayerCommand.Forward : null,
        PedalAction.Done => pressed ? PlayerCommand.Done : null,
        PedalAction.SaveDraft => pressed ? PlayerCommand.SaveDraft : null,
        _ => null
    };
}
