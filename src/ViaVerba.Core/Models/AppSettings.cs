using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ViaVerba.Hid;

namespace ViaVerba.Models;

public enum DeliveryKind { Email, Ftp, Folder }

/// <summary>Cieľ odoslania. Heslá sa tu NIKDY neukladajú (v aplikácii ich chráni DPAPI). Cloud (OneDrive, Google Drive, Dropbox, Nextcloud) = Folder so synchronizovaným priečinkom.</summary>
public class DeliveryTarget
{
    public string Name { get; set; } = "";
    public DeliveryKind Kind { get; set; }
    public bool Enabled { get; set; }
    // Email
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public bool UseSsl { get; set; } = true;
    public string User { get; set; } = "";
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    // Ftp: adresa; Folder: cesta
    public string UrlOrPath { get; set; } = "";
    public bool IsConfigured => Enabled && Kind switch
    {
        DeliveryKind.Email => Host.Length > 0 && From.Length > 0 && To.Length > 0,
        _ => UrlOrPath.Length > 0
    };
}

public class AppSettings
{
    private static string Docs(params string[] p) => Path.Combine(new[] { Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ViaVerba" }.Concat(p).ToArray());

    public string MainDictationPath { get; set; } = Docs("Diktaty");
    public string FolderAPath { get; set; } = Docs("Diktaty", "A");
    public string FolderBPath { get; set; } = Docs("Diktaty", "B");
    public string FinishedPath { get; set; } = Docs("Diktaty", "Hotove");
    public string ArchivePath { get; set; } = Docs("Diktaty", "Archiv");
    public string TrashPath { get; set; } = Docs("Diktaty", "Kos");

    /// <summary>Vstup Prepisu: priečinok, z ktorého Via.Scripta berie zvukové záznamy na prepis (preberá sa z jej nastavení).</summary>
    public string PrepisInputPath { get; set; } = Docs("01_Nahravky_WAV");
    /// <summary>Stare nastavenie (verzia 0.1): nahradene SaveNewTo. Pri nacitani sa prevedie.</summary>
    public bool SaveNewToPrepisInput { get; set; }
    /// <summary>Kam sa ulozi diktat po Ukoncit diktat: folderA, folderB alebo prepis.</summary>
    public string SaveNewTo { get; set; } = "folderA";
    /// <summary>Ciel pre Ukoncit diktat aj tlacidlo Hotove: NIS FONS, Na prepis alebo Hotove (posledna volba sa pamata).</summary>
    public FinishTarget FinishTarget { get; set; } = FinishTarget.Finished;
    /// <summary>Platny ciel: NIS FONS len ked je integracia zapnuta.</summary>
    public FinishTarget EffectiveFinishTarget => FinishTarget == FinishTarget.Fons && !FonsEnabled ? FinishTarget.Finished : FinishTarget;
    public List<FolderPolicy> FolderPolicies { get; set; } = FolderPolicy.Defaults();

    /// <summary>Prehravat cez reproduktor diktafonu (mikrofonu); inak cez predvoleny vystup Windows. Predvolene diktafon (ako ODMS).</summary>
    public bool PlaybackOnDictaphone { get; set; } = true;
    /// <summary>Rucne zvolene vystupne zariadenie diktafonu (nazov z Windows); null = najst automaticky.</summary>
    public string? DictaphoneOutputName { get; set; }

    /// <summary>Pri novom diktate zbalit okno do mini prehravaca (vzdy navrchu); po Ukoncit diktat sa otvori cele okno.</summary>
    public bool MiniPlayerOnNew { get; set; } = true;
    /// <summary>Posledna poloha mini prehravaca (null = stred hore).</summary>
    public double? MiniLeft { get; set; }
    public double? MiniTop { get; set; }

    /// <summary>Integracia s NIS STAPRO FONS Enterprise (vystup do pevneho priecinka DSS Playera).</summary>
    public bool FonsEnabled { get; set; }
    /// <summary>Novy diktat ma predvolene zapnute "Do NIS FONS".</summary>
    public bool FonsSendByDefault { get; set; } = true;
    /// <summary>Kopirovat do FONS aj subor vlastnosti (.json). Predvolene nie: FONS ho nepotrebuje.</summary>
    public bool FonsIncludeJson { get; set; }
    /// <summary>Len pre testy: cesta FONS je inak pevna.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string? FonsPathOverride { get; set; }

    /// <summary>Nastavenia priecinka; chybajuce doplni z predvolenych.</summary>
    public FolderPolicy Policy(string key)
    {
        var p = FolderPolicies.FirstOrDefault(x => x.Key == key);
        if (p != null) return p;
        p = FolderPolicy.Defaults().FirstOrDefault(x => x.Key == key) ?? new FolderPolicy { Key = key, DisplayName = key };
        FolderPolicies.Add(p);
        return p;
    }

    public string PathOf(string key) => key switch
    {
        "folderA" => FolderAPath, "folderB" => FolderBPath, "finished" => FinishedPath,
        "archive" => ArchivePath, "trash" => TrashPath, "prepis" => PrepisInputPath,
        "work" => Path.Combine(MainDictationPath, "Rozpracovane"),
        "fons" => FonsPathOverride ?? ViaVerba.Integration.FonsExport.FixedPath, _ => FolderAPath
    };

    public static readonly string[] FolderKeys = { "folderA", "folderB", "prepis", "finished", "archive", "trash" };

    /// <summary>Prevedie nastavenia zo starsej verzie.</summary>
    public void Migrate()
    {
        if (SaveNewToPrepisInput) { SaveNewTo = "prepis"; SaveNewToPrepisInput = false; }
        if (SaveNewTo is not ("folderA" or "folderB" or "prepis")) SaveNewTo = "folderA";
        foreach (var k in FolderKeys) Policy(k);
        if (RetentionDays > 0 && RetentionDays != 30) Policy("finished").ArchiveAfterDays = RetentionDays;
    }

    /// <summary>Nastavenia AI (prepis, oprava cez Claude, dávka, odovzdanie do NIS). Kľúče sú v ai-keys.dat (DPAPI).</summary>
    public ViaVerba.Ai.AiSettings Ai { get; set; } = new();

    public int RetentionDays { get; set; } = 30;
    public int SeekStepSeconds { get; set; } = 3;
    public string SelectedMicModel { get; set; } = "Olympus/OM System RecMic II (RM-4xxx)";
    public string DefaultAuthor { get; set; } = "Autor Test";
    /// <summary>Docasne licencovanie: organizacia zapisana v Nastaveniach (zobrazi sa v uvodnom banneri a v okne Autor).</summary>
    public string? LicensedTo { get; set; }
    public int SampleRate { get; set; } = 16000;
    public int AudioDeviceIndex { get; set; }
    /// <summary>Nazov vstupneho zariadenia (spolahlivejsie nez poradie, ktore sa vo Windows meni).</summary>
    public string? AudioDeviceName { get; set; }
    /// <summary>Automaticka kontrola novej verzie na GitHube (po starte a kazde 4 hodiny). Posiela sa len stiahnutie verejneho suboru.</summary>
    public bool CheckUpdates { get; set; } = true;
    public int Channels { get; set; } = 1;

    public bool EncryptOnSend { get; set; } = true;
    public bool IncludeXmlManifest { get; set; } = true;
    public List<DeliveryTarget> DeliveryTargets { get; set; } = DefaultTargets();

    /// <summary>Pedál (Olympus RS-27/28 a iné) a klávesy F9/F10/F11: funkcie, režim držania, skoky.</summary>
    public PedalSettings Pedal { get; set; } = new();

    /// <summary>Používateľom naučené mapovania tlačidiel (podľa názvu profilu).</summary>
    public List<HidButtonProfile> HidProfiles { get; set; } = new();

    public static List<DeliveryTarget> DefaultTargets() => new()
    {
        new() { Name = "E-mail", Kind = DeliveryKind.Email },
        new() { Name = "FTP", Kind = DeliveryKind.Ftp },
        new() { Name = "OneDrive", Kind = DeliveryKind.Folder },
        new() { Name = "Google Drive", Kind = DeliveryKind.Folder },
        new() { Name = "Dropbox", Kind = DeliveryKind.Folder },
        new() { Name = "Nextcloud", Kind = DeliveryKind.Folder },
    };
}
