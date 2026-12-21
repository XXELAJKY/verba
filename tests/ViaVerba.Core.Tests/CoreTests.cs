using System.Security.Cryptography;
using ViaVerba.Crypto;
using ViaVerba.Delivery;
using ViaVerba.Hid;
using ViaVerba.Import;
using ViaVerba.Models;
using NAudio.Wave;
using NAudio.Wave;
using Xunit;

public class CryptoTests
{
    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(65536)] [InlineData(65537)] [InlineData(300000)]
    public void RoundTrip(int size)
    {
        var data = RandomNumberGenerator.GetBytes(size);
        using var enc = new MemoryStream();
        DictationCrypto.Encrypt(new MemoryStream(data), enc, "heslo-test", 2000);
        enc.Position = 0;
        using var dec = new MemoryStream();
        DictationCrypto.Decrypt(enc, dec, "heslo-test");
        Assert.Equal(data, dec.ToArray());
    }

    [Fact]
    public void WrongPasswordFails()
    {
        using var enc = new MemoryStream();
        DictationCrypto.Encrypt(new MemoryStream(new byte[100]), enc, "a", 2000);
        enc.Position = 0;
        Assert.Throws<CryptographicException>(() => DictationCrypto.Decrypt(enc, new MemoryStream(), "b"));
    }

    [Fact]
    public void TruncationDetected()
    {
        var data = RandomNumberGenerator.GetBytes(200000);
        using var enc = new MemoryStream();
        DictationCrypto.Encrypt(new MemoryStream(data), enc, "a", 2000);
        var bytes = enc.ToArray();
        // odrezanie posledneho bloku
        var cut = bytes.Take(bytes.Length - 1000).ToArray();
        Assert.ThrowsAny<Exception>(() => DictationCrypto.Decrypt(new MemoryStream(cut), new MemoryStream(), "a"));
    }

    [Fact]
    public void TamperDetected()
    {
        using var enc = new MemoryStream();
        DictationCrypto.Encrypt(new MemoryStream(new byte[500]), enc, "a", 2000);
        var b = enc.ToArray(); b[^5] ^= 1;
        Assert.Throws<CryptographicException>(() => DictationCrypto.Decrypt(new MemoryStream(b), new MemoryStream(), "a"));
    }
}

public class HidTests
{
    private static HidButtonProfile P() => new()
    {
        Name = "test",
        Bindings = { new HidButtonBinding(1, 0x01, DictationAction.Record), new HidButtonBinding(1, 0x02, DictationAction.Stop) }
    };

    [Fact]
    public void EdgeEventsOnly()
    {
        var m = new HidButtonMapper(P());
        Assert.Equal(new[] { new HidButtonEvent(DictationAction.Record, true) }, m.Process(new byte[] { 0, 0x01 }));
        Assert.Empty(m.Process(new byte[] { 0, 0x01 }));
        var e = m.Process(new byte[] { 0, 0x02 });
        Assert.Contains(new HidButtonEvent(DictationAction.Record, false), e);
        Assert.Contains(new HidButtonEvent(DictationAction.Stop, true), e);
    }

    [Fact]
    public void LearnFindsNewBits()
        => Assert.Equal(new[] { (2, (byte)0x08) }, HidButtonMapper.NewlySetBits(new byte[] { 0, 0, 0x01 }, new byte[] { 0, 0, 0x09 }));

    [Fact]
    public void BuiltInProfilesAreUnverifiedWhenTheyHaveButtons()
        => Assert.All(HidButtonProfile.BuiltIn.Where(p => p.HasButtons), p => Assert.False(p.Verified));
}

public class ImportDeliveryTests
{
    private static string Tmp() { var d = Path.Combine(Path.GetTempPath(), "vv_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return d; }

    [Fact]
    public void DetectsFormats()
    {
        var d = Tmp();
        var wav = Path.Combine(d, "a.wav"); File.WriteAllBytes(wav, "RIFF\0\0\0\0WAVEfmt "u8.ToArray());
        var dss = Path.Combine(d, "a.dss"); File.WriteAllBytes(dss, new byte[] { 2, (byte)'d', (byte)'s', (byte)'s', 0, 0, 0, 0 });
        var ds2 = Path.Combine(d, "a.ds2"); File.WriteAllBytes(ds2, new byte[] { 3, (byte)'d', (byte)'s', (byte)'2', 0, 0, 0, 0 });
        Assert.Equal(AudioContainer.Wav, DictationImport.Detect(wav));
        Assert.Equal(AudioContainer.Dss, DictationImport.Detect(dss));
        Assert.Equal(AudioContainer.Ds2, DictationImport.Detect(ds2));
        Assert.Throws<DssConverterUnavailableException>(() => DictationImport.Import(dss, Path.Combine(d, "o"), null));
        Assert.EndsWith(".wav", DictationImport.Import(wav, Path.Combine(d, "o"), null));
    }

    [Fact]
    public void PackageEncryptsAndWritesManifest()
    {
        var d = Tmp();
        var wav = Path.Combine(d, "x.wav"); File.WriteAllBytes(wav, new byte[1000]);
        var meta = new DictationMetadata { FileName = "x.wav", Author = "Autor Test", IndexMarkersSec = { 2, 4 } };
        var pkg = PackageBuilder.Build(wav, meta, Path.Combine(d, "w"), "heslo");
        Assert.True(pkg.Encrypted);
        Assert.EndsWith(".venc", pkg.AudioPath);
        var xml = File.ReadAllText(pkg.ManifestPath);
        Assert.Contains("<Mark>2</Mark>", xml);
        Assert.Contains("<Encrypted>true</Encrypted>", xml);
        // subor vlastnosti .json ide vzdy s balikom a da sa nacitat naspat
        var back = System.Text.Json.JsonSerializer.Deserialize<DictationMetadata>(File.ReadAllText(pkg.MetadataPath))!;
        Assert.Equal(meta.Id, back.Id);
        Assert.Equal(DictationMetadata.CurrentSchema, back.SchemaVersion);
        Assert.Equal(3, pkg.Files.Count());
    }

    [Fact]
    public async Task FolderSenderCopiesAllFilesAtomically()
    {
        var d = Tmp();
        var wav = Path.Combine(d, "x.wav"); File.WriteAllBytes(wav, new byte[100]);
        var pkg = PackageBuilder.Build(wav, new DictationMetadata { FileName = "x.wav" }, Path.Combine(d, "w"), null, includeXml: false);
        var target = Path.Combine(d, "cloud");
        await new FolderSender(target).SendAsync(pkg);
        Assert.True(File.Exists(Path.Combine(target, "x.wav")));
        Assert.True(File.Exists(Path.Combine(target, "x.json")));
        Assert.Empty(Directory.GetFiles(target, "*.part"));
    }

    [Fact]
    public void StorageStampsHashAndKeepsHistoryOnMove()
    {
        var root = Tmp();
        var settings = new ViaVerba.Services.SettingsService();
        var cur = settings.Current;
        cur.FolderAPath = Path.Combine(root, "A"); cur.FinishedPath = Path.Combine(root, "F");
        Directory.CreateDirectory(cur.FolderAPath); Directory.CreateDirectory(cur.FinishedPath);
        var wav = Path.Combine(cur.FolderAPath, "t.wav"); File.WriteAllBytes(wav, new byte[64]);
        var st = new ViaVerba.Services.DictationStorageService(settings);
        var item = st.LoadSingleItem(wav, "folderA");
        st.StampIntegrity(item);
        st.MoveItemToFolder(item, "finished");
        var reloaded = st.LoadSingleItem(item.FullWavPath, "finished");
        Assert.Equal(64, reloaded.Sha256.Length);
        Assert.Equal(item.Id, reloaded.Id);
        Assert.Contains(reloaded.History, h => h.Event == "Presunute");
    }
}

public class SettingsTests
{
    [Fact]
    public void SettingsRoundTripKeepsHidProfilesAndTargets()
    {
        var s = new AppSettings();
        s.HidProfiles.Add(new ViaVerba.Hid.HidButtonProfile { Name = "t", VendorId = 1, Bindings = { new ViaVerba.Hid.HidButtonBinding(2, 0x04, ViaVerba.Hid.DictationAction.Stop) } });
        s.DeliveryTargets[2].UrlOrPath = @"C:\x"; s.DeliveryTargets[2].Enabled = true;
        var json = System.Text.Json.JsonSerializer.Serialize(s);
        Assert.Contains("\"Stop\"", json);
        var back = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json)!;
        Assert.Equal(ViaVerba.Hid.DictationAction.Stop, back.HidProfiles[0].Bindings[0].Action);
        Assert.True(back.DeliveryTargets[2].IsConfigured);
        Assert.False(back.DeliveryTargets[0].IsConfigured);
        Assert.DoesNotContain("assword", json);
        s.MiniLeft = 120; var again = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(System.Text.Json.JsonSerializer.Serialize(s))!;
        Assert.Equal(120, again.MiniLeft);
    }
}

public class TempoTests
{
    private static int Count(double tempo)
    {
        var fmt = WaveFormat.CreateIeeeFloatWaveFormat(16000, 1);
        var raw = new BufferedWaveProvider(fmt) { BufferLength = 16000 * 4 * 12, ReadFully = false };
        var data = new byte[16000 * 4 * 10];
        for (int i = 0; i < 16000 * 10; i++) BitConverter.GetBytes((float)Math.Sin(2 * Math.PI * 440 * i / 16000.0) * 0.5f).CopyTo(data, i * 4);
        raw.AddSamples(data, 0, data.Length);
        var t = new ViaVerba.Services.TempoSampleProvider(raw.ToSampleProvider()) { Tempo = tempo };
        var buf = new float[4096]; int total = 0, n;
        while ((n = t.Read(buf, 0, buf.Length)) > 0) total += n;
        return total;
    }

    [Fact]
    public void TempoChangesLength()
    {
        Assert.InRange(Count(1.0), 150000, 170000);
        Assert.InRange(Count(2.0), 70000, 90000);
        Assert.InRange(Count(0.7), 200000, 250000);
    }
}

public class ExternalConverterTests
{
    [Fact]
    public void RunsToolOnCopyAndPicksUpProducedWav()
    {
        if (OperatingSystem.IsWindows()) return;
        var d = Path.Combine(Path.GetTempPath(), "vv_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d);
        var ready = Path.Combine(d, "ready.wav");
        using (var w = new WaveFileWriter(ready, new WaveFormat(16000, 16, 1))) w.Write(new byte[16000 * 2], 0, 16000 * 2);
        var tool = Path.Combine(d, "fake-dss.sh");
        File.WriteAllText(tool, $"#!/bin/sh\ncp '{ready}' ./decoded_by_tool.wav\n[ -n \"$DSS_CODEC_PASSWORD\" ] && echo pw >> ./pw.txt\nexit 0\n");
        File.SetUnixFileMode(tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var src = Path.Combine(d, "a.dss"); File.WriteAllBytes(src, new byte[] { 2, (byte)'d', (byte)'s', (byte)'s', 0, 0, 0, 0 });
        var conv = new ViaVerba.Import.ExternalDssConverter(tool, "\"{in}\"") { Password = "tajne" };
        var outDir = Path.Combine(d, "out");
        var wav = ViaVerba.Import.DictationImport.Import(src, outDir, conv);
        Assert.True(File.Exists(wav));
        Assert.Equal(src, Directory.GetFiles(d, "a.dss").Single());   // povodny subor ostal nedotknuty
    }

    [Fact]
    public void FailingToolGivesClearError()
    {
        if (OperatingSystem.IsWindows()) return;
        var d = Path.Combine(Path.GetTempPath(), "vv_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d);
        var tool = Path.Combine(d, "bad.sh"); File.WriteAllText(tool, "#!/bin/sh\necho nope >&2\nexit 3\n");
        File.SetUnixFileMode(tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var src = Path.Combine(d, "a.ds2"); File.WriteAllBytes(src, new byte[] { 3, (byte)'d', (byte)'s', (byte)'2', 0, 0, 0, 0 });
        var ex = Assert.Throws<InvalidDataException>(() => ViaVerba.Import.DictationImport.Import(src, Path.Combine(d, "o"), new ViaVerba.Import.ExternalDssConverter(tool, "\"{in}\"")));
        Assert.Contains("nope", ex.Message);
    }
}

public class OdmsScannerTests
{
    private sealed class FakeReg : ViaVerba.Odms.IRegistrySource
    {
        public IEnumerable<(string Path, string Name, string Value)> ReadAll() { yield return (@"HKCU\Software\Olympus\X", "BackupFolder", @"C:\\Dictation\\Backup"); }
    }

    [Fact]
    public void FindsFoldersSuggestsRolesAndNeverReadsSecrets()
    {
        var d = Path.Combine(Path.GetTempPath(), "vv_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d);
        var fin = Path.Combine(d, "Finished"); Directory.CreateDirectory(fin);
        File.WriteAllText(Path.Combine(d, "odms.ini"), $"[Folders]\nFinishedFolder={fin}\nSmtpServer=mail.priklad.test\nPassword=tajne123\nAuthorID=Autor Test\nFtpPassword=x\n");
        File.WriteAllText(Path.Combine(d, "odms.xml"), "<Settings><DictationFolder>D:\\Nahravky</DictationFolder><SmtpPassword>zle</SmtpPassword></Settings>");
        var r = ViaVerba.Odms.OdmsSettingsScanner.Scan(new[] { d }, new FakeReg());
        var folder = r.Findings.Single(f => f.Value == fin);
        Assert.Equal(ViaVerba.Odms.FolderRole.Finished, folder.SuggestedRole);
        Assert.True(folder.Exists);
        Assert.Contains(r.Findings, f => f.Kind == ViaVerba.Odms.FindingKind.Email && f.Value == "mail.priklad.test");
        Assert.Contains(r.Findings, f => f.Kind == ViaVerba.Odms.FindingKind.Author && f.Value == "Autor Test");
        Assert.Contains(r.Findings, f => f.Value == @"D:\Nahravky");
        Assert.Contains(r.Findings, f => f.SuggestedRole == ViaVerba.Odms.FolderRole.Archive);   // z registra (BackupFolder)
        Assert.DoesNotContain(r.Findings, f => f.Value.Contains("tajne") || f.Value == "zle" || f.Value == "x");
        var report = ViaVerba.Odms.OdmsSettingsScanner.BuildReport(r);
        Assert.DoesNotContain("mail.priklad.test", report);
        Assert.DoesNotContain("tajne123", report);
    }

    [Fact]
    public void ApplyWritesChosenFoldersAndAuthor()
    {
        var s = new AppSettings();
        var f = new ViaVerba.Odms.OdmsFinding { Kind = ViaVerba.Odms.FindingKind.Folder, Value = @"E:\Hotove" };
        var a = new ViaVerba.Odms.OdmsFinding { Kind = ViaVerba.Odms.FindingKind.Author, Value = "Autor Dva" };
        ViaVerba.Odms.OdmsSettingsScanner.Apply(s, new[] { (f, ViaVerba.Odms.FolderRole.Finished), (a, ViaVerba.Odms.FolderRole.None) });
        Assert.Equal(@"E:\Hotove", s.FinishedPath);
        Assert.Equal("Autor Dva", s.DefaultAuthor);
    }
}

public class WavSegmentTests
{
    private static string Make(int[] samples)
    {
        var p = Path.Combine(Path.GetTempPath(), "vvw_" + Guid.NewGuid().ToString("N") + ".wav");
        using var w = new NAudio.Wave.WaveFileWriter(p, new NAudio.Wave.WaveFormat(16000, 16, 1));
        foreach (var x in samples) w.Write(BitConverter.GetBytes((short)x), 0, 2);
        return p;
    }
    private static short[] Read(string p)
    {
        using var r = new NAudio.Wave.WaveFileReader(p); var b = new byte[r.Length]; r.Read(b, 0, b.Length);
        var o = new short[b.Length / 2]; Buffer.BlockCopy(b, 0, o, 0, b.Length); return o;
    }

    [Fact]
    public void OverwriteReplacesFromPositionAndKeepsRest()
    {
        var m = Make(new[] { 1, 2, 3, 4, 5, 6 }); var r = Make(new[] { 100, 200 });
        ViaVerba.Audio.WavSegmentEditor.Merge(m, r, 2 * 2, ViaVerba.Audio.RecordMode.Overwrite);
        Assert.Equal(new short[] { 1, 2, 100, 200, 5, 6 }, Read(m));
    }

    [Fact]
    public void InsertAndAppendKeepEverything()
    {
        var m = Make(new[] { 1, 2, 3 }); var r = Make(new[] { 9 });
        ViaVerba.Audio.WavSegmentEditor.Merge(m, r, 1 * 2, ViaVerba.Audio.RecordMode.Insert);
        Assert.Equal(new short[] { 1, 9, 2, 3 }, Read(m));
        var r2 = Make(new[] { 7, 8 });
        ViaVerba.Audio.WavSegmentEditor.Merge(m, r2, 0, ViaVerba.Audio.RecordMode.Append);
        Assert.Equal(new short[] { 1, 9, 2, 3, 7, 8 }, Read(m));
    }

    [Fact]
    public void RecoverMergesUnfinishedSegment()
    {
        var m = Make(new[] { 1, 2, 3, 4 }); var r = Make(new[] { 8, 9 });
        File.Move(r, m + ".rec");
        ViaVerba.Audio.WavSegmentEditor.WriteSegInfo(m, 1 * 2, ViaVerba.Audio.RecordMode.Insert);
        Assert.True(ViaVerba.Audio.WavSegmentEditor.Recover(m));
        Assert.Equal(new short[] { 1, 8, 9, 2, 3, 4 }, Read(m));
        Assert.False(File.Exists(m + ".rec")); Assert.False(File.Exists(m + ".seg"));
    }

    [Fact]
    public void OverwriteLongerThanTailExtendsFile()
    {
        var m = Make(new[] { 1, 2, 3 }); var r = Make(new[] { 5, 6, 7 });
        ViaVerba.Audio.WavSegmentEditor.Merge(m, r, 2 * 2, ViaVerba.Audio.RecordMode.Overwrite);
        Assert.Equal(new short[] { 1, 2, 5, 6, 7 }, Read(m));
    }
}

public class FolderPolicyTests
{
    private static (ViaVerba.Services.SettingsService, ViaVerba.Services.DictationStorageService, string) Setup()
    {
        var root = Path.Combine(Path.GetTempPath(), "vvf_" + Guid.NewGuid().ToString("N"));
        var settings = new ViaVerba.Services.SettingsService();
        var c = settings.Current;
        c.FolderAPath = Path.Combine(root, "A"); c.FolderBPath = Path.Combine(root, "B"); c.FinishedPath = Path.Combine(root, "F");
        c.ArchivePath = Path.Combine(root, "Arch"); c.TrashPath = Path.Combine(root, "T"); c.PrepisInputPath = Path.Combine(root, "P");
        c.FolderPolicies = FolderPolicy.Defaults(); c.FinishTarget = FinishTarget.Finished;
        foreach (var k in AppSettings.FolderKeys) Directory.CreateDirectory(c.PathOf(k));
        return (settings, new ViaVerba.Services.DictationStorageService(settings), root);
    }

    private static DictationItem Add(ViaVerba.Services.DictationStorageService st, string dir, string key, string status, DateTime since)
    {
        var wav = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".wav"); File.WriteAllBytes(wav, new byte[44]);
        var it = st.LoadSingleItem(wav, key); it.Status = status; it.InFolderSince = since; st.SaveMetadata(it); return it;
    }

    [Fact]
    public void FinishGoesToFinishedOrPrepisBySetting()
    {
        var (s, st, _) = Setup();
        var a = Add(st, s.Current.FolderAPath, "folderA", "Nové", DateTime.Now);
        Assert.Equal("finished", st.Finish(a));
        s.Current.FinishTarget = FinishTarget.Prepis;
        var b = Add(st, s.Current.FolderAPath, "folderA", "Nové", DateTime.Now);
        Assert.Equal("prepis", st.Finish(b));
        Assert.StartsWith(s.Current.PrepisInputPath, b.FullWavPath);
        Assert.Equal("Čaká na prepis", b.Status);
    }

    [Fact]
    public void FinishToFonsMovesToFonsAndKeepsBackupInArchive()
    {
        var (s, st, root) = Setup();
        Assert.Equal(@"C:\Users\Public\Documents\DSSPlayer\Message\FolderA", new AppSettings().PathOf("fons"));
        s.Current.FonsPathOverride = Path.Combine(root, "FONS");
        s.Current.FinishTarget = FinishTarget.Fons;
        s.Current.FonsEnabled = false;                       // vypnuta integracia: ide do Hotovych
        var a = Add(st, s.Current.FolderAPath, "folderA", "Nové", DateTime.Now);
        Assert.Equal("finished", st.Finish(a));
        s.Current.FonsEnabled = true;
        var b = Add(st, s.Current.FolderAPath, "folderA", "Nové", DateTime.Now);
        var name = b.FileName;
        Assert.Equal("fons", st.Finish(b));
        Assert.True(File.Exists(Path.Combine(root, "FONS", name)));
        Assert.False(File.Exists(Path.Combine(root, "FONS", Path.ChangeExtension(name, ".json"))));
        Assert.StartsWith(s.Current.ArchivePath, b.FullWavPath);
        Assert.Equal("Odoslané do FONS", st.LoadSingleItem(b.FullWavPath, "archive").Status);
        Assert.Empty(st.LoadFolderItems("folderA"));
    }

    [Fact]
    public void TrashRestoresToOriginalSubfolder()
    {
        var (s, st, _) = Setup();
        var sub = Path.Combine(s.Current.FolderBPath, "Autor X"); Directory.CreateDirectory(sub);
        var it = Add(st, sub, "folderB", "Nové", DateTime.Now);
        st.MoveToTrash(it);
        var re = st.LoadSingleItem(it.FullWavPath, "trash");
        Assert.Equal("folderB", re.TrashedFromKey);
        Assert.Equal("folderB", st.Restore(re));
        Assert.Equal(sub, Path.GetDirectoryName(re.FullWavPath));
        Assert.Null(re.TrashedFromKey);
        Assert.False(st.DeleteIsPermanent("folderA"));
        Assert.True(st.DeleteIsPermanent("trash"));
    }

    [Fact]
    public void MaintenanceArchivesOldAndProtectsPending()
    {
        var (s, st, _) = Setup();
        var old = DateTime.Now.AddDays(-40);
        Add(st, s.Current.FinishedPath, "finished", "Spracované", old);
        Add(st, s.Current.FinishedPath, "finished", "Spracované", DateTime.Now);
        s.Current.Policy("folderA").AutoArchive = true; s.Current.Policy("folderA").ArchiveAfterDays = 10;
        Add(st, s.Current.FolderAPath, "folderA", "Nové", old);          // chranene
        Add(st, s.Current.FolderAPath, "folderA", "Odoslané", old);       // archivuje sa
        var sub = Path.Combine(s.Current.FolderAPath, "Autor Test"); Directory.CreateDirectory(sub);
        Add(st, sub, "folderA", "Odoslané", old);                         // aj z podpriecinka
        s.Current.Policy("trash").EmptyTrashAfterDays = 7;
        var t1 = Add(st, s.Current.FolderBPath, "folderB", "Odoslané", old); st.MoveToTrash(t1); t1.TrashedAt = old; st.SaveMetadata(t1);
        var t2 = Add(st, s.Current.FolderBPath, "folderB", "Nové", old); st.MoveToTrash(t2); t2.TrashedAt = old; st.SaveMetadata(t2);
        var r = ViaVerba.Services.FolderMaintenance.Run(st, s.Current, DateTime.Now);
        Assert.Equal(3, r.Archived);
        Assert.Equal(1, r.TrashEmptied);
        Assert.Equal(2, r.SkippedPending);
        Assert.Single(st.LoadFolderItems("finished"));
        Assert.Single(st.LoadFolderItems("folderA"));
        Assert.Single(st.LoadFolderItems("trash"));
    }

    [Fact]
    public void ValidationFindsSharedAndOdmsFolders()
    {
        var p = new Dictionary<string, string> { ["folderA"] = @"C:\D\A", ["finished"] = @"C:\D\A", ["prepis"] = @"C:\D\P", ["trash"] = "" };
        var issues = ViaVerba.Services.FolderValidation.Check(p, new[] { @"c:\d\p\" });
        Assert.Contains(issues, i => i.Level == ViaVerba.Services.IssueLevel.Error && i.Message.Contains("Hotové"));
        Assert.Contains(issues, i => i.Level == ViaVerba.Services.IssueLevel.Error && i.Message.Contains("Kôš"));
        Assert.Contains(issues, i => i.Message.Contains("ODMS"));
    }

    [Fact]
    public void MigratesOldSaveToPrepisFlag()
    {
        var s = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{\"SaveNewToPrepisInput\":true,\"RetentionDays\":14}")!;
        s.Migrate();
        Assert.Equal("prepis", s.SaveNewTo);
        Assert.Equal(14, s.Policy("finished").ArchiveAfterDays);
        Assert.Equal(6, s.FolderPolicies.Count);
    }
}

public class FonsTests
{
    [Fact]
    public void ExportCopiesWithoutPartLeftAndKeepsOriginal()
    {
        var d = Path.Combine(Path.GetTempPath(), "vvn_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d);
        var wav = Path.Combine(d, "x.wav"); File.WriteAllBytes(wav, new byte[] { 1, 2, 3 });
        var json = Path.ChangeExtension(wav, ".json"); File.WriteAllText(json, "{}");
        var fons = Path.Combine(d, "DSSPlayer", "Message", "FolderA");
        var a = ViaVerba.Integration.FonsExport.Export(wav, fons);
        var b = ViaVerba.Integration.FonsExport.Export(wav, fons, json);
        Assert.True(File.Exists(wav));
        Assert.True(File.Exists(a)); Assert.True(File.Exists(b)); Assert.NotEqual(a, b);
        Assert.False(File.Exists(Path.ChangeExtension(a, ".json")));
        Assert.True(File.Exists(Path.ChangeExtension(b, ".json")));
        Assert.Empty(Directory.GetFiles(fons, "*.part"));
        Assert.Equal(@"C:\Users\Public\Documents\DSSPlayer\Message\FolderA", new AppSettings().PathOf("fons"));
    }
}

public class OutputDeviceTests
{
    [Fact]
    public void FindsDictaphoneByNameOrPreference()
    {
        var names = new[] { "Reproduktory (Realtek High Defin", "Slúchadlá (USB)", "Reproduktor (RecMic II)" };
        Assert.Equal(2, ViaVerba.Audio.OutputDeviceMatcher.FindDictaphone(names, null));
        Assert.Equal(1, ViaVerba.Audio.OutputDeviceMatcher.FindDictaphone(names, "Slúchadlá (USB)"));
        Assert.Equal(-1, ViaVerba.Audio.OutputDeviceMatcher.FindDictaphone(new[] { "Reproduktory (Realtek)" }, null));
        Assert.Equal(0, ViaVerba.Audio.OutputDeviceMatcher.FindDictaphone(new[] { "Speaker (Philips SpeechMike III)" }, "neexistuje"));
        Assert.True(new AppSettings().PlaybackOnDictaphone);
    }
}

public class HidOmSystemTests
{
    [Fact]
    public void OlympusProfile_AcceptsOmSystemVendor()
    {
        var p = ViaVerba.Hid.HidButtonProfile.BuiltIn[0];
        Assert.True(p.MatchesVendor(0x07B4));
        Assert.True(p.MatchesVendor(0x33A2));
        Assert.False(p.MatchesVendor(0x0911));
        Assert.False(ViaVerba.Hid.HidButtonProfile.BuiltIn[2].MatchesVendor(0));
    }

    [Fact]
    public void Mapper_KeepsStatePerInterface_AndHonoursSource()
    {
        var p = new ViaVerba.Hid.HidButtonProfile { Name = "t", VendorId = 0x33A2, Bindings = { new ViaVerba.Hid.HidButtonBinding(1, 0x01, ViaVerba.Hid.DictationAction.Record, "mi_00") } };
        var m = new ViaVerba.Hid.HidButtonMapper(p);
        Assert.Empty(m.Process("mi_07", new byte[] { 0, 1 }));          // iste rozhranie, nic
        var ev = m.Process("mi_00", new byte[] { 0, 1 });
        Assert.Single(ev); Assert.True(ev[0].Pressed);
        Assert.Empty(m.Process("mi_07", new byte[] { 0, 0 }));          // pustenie na inom rozhrani nesmie zhodit stav
        Assert.Single(m.Process("mi_00", new byte[] { 0, 0 }));
    }

    [Fact]
    public void SourceKey_FromDevicePath()
    {
        Assert.Equal("mi_07&col02", ViaVerba.Hid.HidSources.KeyOf(@"\\?\hid#vid_33a2&pid_029a&mi_07&col02#7&821a7a4&0&0001#{guid}"));
        Assert.Equal("mi_00", ViaVerba.Hid.HidSources.KeyOf(@"\\?\hid#vid_33a2&pid_029a&mi_00#6&331dc32a&0&0000#{guid}"));
        Assert.Equal("main", ViaVerba.Hid.HidSources.KeyOf(@"\\?\hid#vid_1&pid_2#x"));
    }
}

public class HidButtonLabelTests
{
    [Fact]
    public void Defaults_MatchRecMicButtons()
    {
        var d = ViaVerba.Hid.HidButtonLabel.RecMic.ToDictionary(x => x.Key, x => x.Default);
        Assert.Equal(ViaVerba.Hid.DictationAction.Record, d["REC"]);
        Assert.Equal(ViaVerba.Hid.DictationAction.Stop, d["STOP"]);
        Assert.Equal(ViaVerba.Hid.DictationAction.Play, d["PLAY"]);
        Assert.Equal(ViaVerba.Hid.DictationAction.Rewind, d["REW"]);
        Assert.Equal(ViaVerba.Hid.DictationAction.FastForward, d["FF"]);
        Assert.Equal(ViaVerba.Hid.DictationAction.NewDictation, d["NEW"]);
        Assert.Equal(ViaVerba.Hid.DictationAction.Index, d["I"]);
        Assert.Equal(ViaVerba.Hid.DictationAction.FinishDictation, d["F4"]);
        Assert.All(ViaVerba.Hid.HidButtonLabel.RecMic, l => Assert.Contains(l.Default, ViaVerba.Hid.HidButtonLabel.Offered));
    }

    [Fact]
    public void Binding_WithLabelAndFinish_RoundTripsThroughSettings()
    {
        var s = new ViaVerba.Models.AppSettings();
        s.HidProfiles.Add(new ViaVerba.Hid.HidButtonProfile { Name = "t", VendorId = 0x33A2, Bindings = { new ViaVerba.Hid.HidButtonBinding(1, 0x08, ViaVerba.Hid.DictationAction.FinishDictation, "mi_00", "F4") } });
        var json = System.Text.Json.JsonSerializer.Serialize(s);
        var back = System.Text.Json.JsonSerializer.Deserialize<ViaVerba.Models.AppSettings>(json)!;
        var b = back.HidProfiles[0].Bindings[0];
        Assert.Equal(ViaVerba.Hid.DictationAction.FinishDictation, b.Action); Assert.Equal("F4", b.Label); Assert.Equal("mi_00", b.Source);
    }
}

public class Rm4110nPresetTests
{
    [Fact]
    public void Preset_IsCopy_AndMapsRecAndFinish()
    {
        var b = ViaVerba.Hid.HidButtonProfile.BuiltIn[0];
        var p = b.WithRm4110nPreset();
        Assert.Empty(b.Bindings);                       // vstavany profil sa nemeni
        Assert.Equal(7, p.Bindings.Count);
        var m = new ViaVerba.Hid.HidButtonMapper(p);
        var ev = m.Process("mi_00", new byte[] { 0, 0x10, 0, 0 });
        Assert.Contains(ev, e => e.Action == ViaVerba.Hid.DictationAction.Record && e.Pressed);
        ev = m.Process("mi_00", new byte[] { 0, 0x10, 0, 0x40 });
        Assert.Contains(ev, e => e.Action == ViaVerba.Hid.DictationAction.FinishDictation && e.Pressed);
    }
}

public class AudioDeviceResolverTests
{
    private static readonly string[] Names = { "Microphone (Realtek)", "Headset (WH-1000XM4)", "Microphone (RM (RecMic))" };

    [Fact]
    public void Resolve_FindsByName_EvenWhenOrderChanged()
    {
        var (i, ok) = ViaVerba.Audio.AudioDeviceResolver.Resolve(Names, "Microphone (RM (RecMic))", 0);
        Assert.Equal(2, i); Assert.True(ok);
    }

    [Fact]
    public void Resolve_TruncatedWaveInName_MatchesByPrefix()
    {
        var (i, ok) = ViaVerba.Audio.AudioDeviceResolver.Resolve(Names, "Microphone (RM (RecMic)) extra dlhy nazov", 0);
        Assert.Equal(2, i); Assert.True(ok);
    }

    [Fact]
    public void Resolve_Missing_FallsBackToSavedIndex_AndReportsNotMatched()
    {
        var (i, ok) = ViaVerba.Audio.AudioDeviceResolver.Resolve(Names, "Neexistuje", 1);
        Assert.Equal(1, i); Assert.False(ok);
        Assert.Equal(0, ViaVerba.Audio.AudioDeviceResolver.Resolve(Names, null, 0).Index);
        Assert.Equal(2, ViaVerba.Audio.AudioDeviceResolver.Resolve(Names, null, 9).Index);
    }

    [Fact]
    public void NameOf_StripsIndexPrefix() => Assert.Equal("Microphone (X)", ViaVerba.Audio.AudioDeviceResolver.NameOf("3: Microphone (X)"));
}

public class UpdateInfoTests
{
    private const string Ok = "{\"version\":\"0.8.14-AI\",\"url\":\"https://github.com/XXELAJKY/verba/releases/download/v0.8.14-AI/ViaVerba-0.8.14-AI-setup.exe\",\"sha256\":\"ABC\"}";

    [Fact]
    public void Parse_Valid() { var u = ViaVerba.Updates.UpdateInfo.Parse(Ok); Assert.NotNull(u); Assert.Equal("0.8.14-AI", u!.Version); Assert.Equal("abc", u.Sha256); }

    [Theory]
    [InlineData("{\"version\":\"0.8.14\",\"url\":\"https://evil.example/ViaVerba-setup.exe\"}")]
    [InlineData("{\"version\":\"0.8.14\",\"url\":\"http://github.com/XXELAJKY/verba/releases/download/v1/a.exe\"}")]
    [InlineData("{\"version\":\"x\",\"url\":\"https://github.com/XXELAJKY/verba/releases/download/v1/a.exe\"}")]
    [InlineData("{\"version\":\"0.8.14\",\"url\":\"https://github.com/XXELAJKY/verba/releases/download/v1/a.zip\"}")]
    [InlineData("nie json")]
    public void Parse_Rejects(string json) => Assert.Null(ViaVerba.Updates.UpdateInfo.Parse(json));

    [Theory]
    [InlineData("0.8.13-AI", "0.8.12-AI", true)]
    [InlineData("0.8.12-AI", "0.8.12-AI", false)]
    [InlineData("0.8.9", "0.8.12-AI", false)]
    [InlineData("0.9.0", "0.8.12-AI", true)]
    [InlineData("1.0", "0.9.9", true)]
    [InlineData("zle", "0.8.12", false)]
    public void IsNewer_ComparesNumbers(string offered, string current, bool exp) => Assert.Equal(exp, ViaVerba.Updates.UpdateInfo.IsNewer(offered, current));

    [Fact]
    public void Sha256_Verifies()
    {
        var f = Path.GetTempFileName();
        try
        {
            File.WriteAllText(f, "abc");
            Assert.True(ViaVerba.Updates.UpdateInfo.VerifySha256(f, "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"));
            Assert.False(ViaVerba.Updates.UpdateInfo.VerifySha256(f, "00"));
            Assert.True(ViaVerba.Updates.UpdateInfo.VerifySha256(f, ""));
        }
        finally { File.Delete(f); }
    }

    [Fact]
    public void InstallerArgs_UsesScopeFromPath()
    {
        Assert.Contains("/ALLUSERS", ViaVerba.Updates.UpdateInfo.InstallerArgs(@"C:\Program Files\Via.Verba\ViaVerba.exe"));
        Assert.Contains("/CURRENTUSER", ViaVerba.Updates.UpdateInfo.InstallerArgs(@"C:\Users\x\AppData\Local\Programs\Via.Verba\ViaVerba.exe"));
        Assert.Contains("/VVRESTART=1", ViaVerba.Updates.UpdateInfo.InstallerArgs(@"C:\a\ViaVerba.exe"));
    }
}
