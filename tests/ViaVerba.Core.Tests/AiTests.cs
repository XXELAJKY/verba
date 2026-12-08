using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using ViaVerba.Ai;
using Xunit;

namespace ViaVerba.Core.Tests;

// Všetky údaje v testoch sú fiktívne.
public class AiTests
{
    [Fact]
    public void Choices_OnlyVerifiedAndNotHidden()
    {
        var s = new AiSettings();
        Assert.Empty(s.AvailableChoices());
        s.VerifiedAzure = true;
        Assert.Equal(new[] { "azure" }, s.AvailableChoices());
        s.VerifiedClaude = true;
        Assert.Equal(new[] { "azure+claude", "azure" }, s.AvailableChoices());
        s.HiddenCombos.Add("azure+claude");
        Assert.Equal(new[] { "azure" }, s.AvailableChoices());
        s.VerifiedNewton = true;   // NEWTON zatiaľ nie je naprogramovaný
        Assert.DoesNotContain("newton", s.AvailableChoices());
        Assert.Equal("azure", s.EffectiveChoice());
    }

    [Theory]
    [InlineData("azure+claude", SttService.Azure, true)]
    [InlineData("whisper", SttService.Whisper, false)]
    [InlineData("wlocal+claude", SttService.WhisperLocal, true)]
    public void ParseChoice(string code, SttService s, bool claude)
    {
        var p = SttServices.ParseChoice(code)!.Value;
        Assert.Equal(s, p.Stt); Assert.Equal(claude, p.Claude);
    }

    [Fact]
    public void Anonymizer_ReplacesNameFormsAndBirthNumbers_AndRestores()
    {
        var an = new Anonymizer();
        var text = "Pacient Ján Ukážka, rodné číslo 800101/1234, kontrola u pána Ukážku. Druhé RČ 750505 123. Nálezy u Jána bez zmeny.";
        var a = an.Anonymize(text, "MUDr. Ján Ukážka");
        Assert.DoesNotContain("Ukážk", a);
        Assert.DoesNotContain("800101", a);
        Assert.DoesNotContain("Jána", a);
        Assert.Contains("[RČ_1]", a); Assert.Contains("[RČ_2]", a);
        Assert.Contains("Pacient [PACIENT],", a);
        var back = an.Restore(a, "Ján Ukážka");
        Assert.Contains("800101/1234", back);
        Assert.Contains("750505 123", back);
        Assert.Contains("Ján Ukážka", back);
    }

    [Fact]
    public void Anonymizer_SpokenBirthNumberWithSpace()
    {
        var an = new Anonymizer();
        var a = an.Anonymize("rodne cislo 800101 1234 prichadza", null);
        Assert.Equal("rodne cislo [RČ_1] prichadza", a);
    }

    [Fact]
    public void Prompt_ContainsTemplateDictionaryAndTranscript()
    {
        var m = AiCorrectionPrompt.BuildUserMessage("text prepisu", new[] { "Nález", "Záver" }, new[] { new DictionaryEntry { Term = "cé té", Correct = "CT" } }, "CT");
        Assert.Contains("<sablona>\nNález\nZáver\n</sablona>", m.Replace("\r\n", "\n"));
        Assert.Contains("cé té → CT", m);
        Assert.Contains("<prepis>\ntext prepisu\n</prepis>", m.Replace("\r\n", "\n"));
        Assert.NotNull(JsonNode.Parse(AiCorrectionPrompt.SchemaJson));
    }

    [Fact]
    public void Claude_ParamsUseAdaptiveThinkingEffortAndSchema()
    {
        var p = new ClaudeClient("k", ClaudeModels.Opus).BuildParams("x");
        Assert.Equal("adaptive", p["thinking"]!["type"]!.GetValue<string>());
        Assert.Equal("medium", p["output_config"]!["effort"]!.GetValue<string>());
        Assert.Equal("json_schema", p["output_config"]!["format"]!["type"]!.GetValue<string>());
        Assert.Equal(32000, p["max_tokens"]!.GetValue<int>());
        var h = new ClaudeClient("k", ClaudeModels.Haiku).BuildParams("x");
        Assert.Null(h["output_config"]!["effort"]);
    }

    [Fact]
    public void Claude_ParseMessageAndBatchResults()
    {
        var msg = """{"stop_reason":"end_turn","content":[{"type":"thinking","thinking":""},{"type":"text","text":"{\"sections\":[{\"title\":\"Nález\",\"text\":\"CT bez zmien.\"}],\"changes\":[{\"type\":\"termin\",\"original\":\"cé té\",\"corrected\":\"CT\"},{\"type\":\"ine\",\"original\":\"a\",\"corrected\":\"a\"}]}"}]}""";
        var r = ClaudeClient.ParseMessage(JsonNode.Parse(msg));
        Assert.Single(r.Sections); Assert.Equal("CT bez zmien.", r.Sections[0].Text);
        Assert.Single(r.Changes);   // zmena bez rozdielu sa vyhodí
        var jsonl = "{\"custom_id\":\"a1\",\"result\":{\"type\":\"succeeded\",\"message\":" + msg + "}}\n{\"custom_id\":\"b2\",\"result\":{\"type\":\"expired\"}}";
        var b = ClaudeClient.ParseBatchResults(jsonl);
        Assert.NotNull(b["a1"].Result); Assert.Null(b["b2"].Result); Assert.Equal("expired", b["b2"].Error);
    }

    [Fact]
    public void Claude_RefusalIsError()
    {
        Assert.Throws<AiServiceException>(() => ClaudeClient.ParseMessage(JsonNode.Parse("""{"stop_reason":"refusal","content":[]}""")));
    }

    [Fact]
    public void Azure_ParseTranscript()
    {
        Assert.Equal("Dobrý deň.", AzureSpeechClient.ParseTranscript("""{"durationMilliseconds":1000,"combinedPhrases":[{"text":"Dobrý deň."}],"phrases":[]}"""));
    }

    [Fact]
    public void ErrorKinds()
    {
        Assert.Equal(ServiceErrorKind.Auth, AiServiceException.FromStatus(401, ""));
        Assert.Equal(ServiceErrorKind.Temporary, AiServiceException.FromStatus(529, ""));
        Assert.Equal(ServiceErrorKind.Temporary, AiServiceException.FromStatus(429, "rate limit quota"));
        Assert.Equal(ServiceErrorKind.Credit, AiServiceException.FromStatus(400, "Your credit balance is too low"));
    }

    [Fact]
    public void Diff_AndLearning()
    {
        var d = TextDiff.Diff("pečeň je nezväčšená a slezina normálna", "pečeň je nezväčšená, slezina bez nálezu");
        Assert.Contains(d, x => x.Op == DiffOp.Added);
        var data = new TemplateData();
        data.Learn("nález na pľúcach je hilus bez zmien", "nález na pľúcach je hílus bez zmien", "A");
        Assert.Empty(data.Suggestions());
        data.Learn("hilus vpravo", "hílus vpravo", "A");
        var s = data.Suggestions();
        Assert.Single(s); Assert.Equal("hilus", s[0].From); Assert.Equal("hílus", s[0].To);
        data.Learn("text a ďalší text", "text", "A");   // vymazanie sa neučí
        Assert.Single(data.Suggestions());
    }

    [Fact]
    public void Template_DefaultForAuthorAndWorkType()
    {
        var d = TemplateData.Defaults();
        Assert.Equal("USG nález", d.DefaultTemplateFor("Autor Test", "USG brucha"));
        Assert.Equal("Rádiologický nález", d.DefaultTemplateFor("Autor Test", "CT"));
        Assert.Equal(2, NormalFinding.Fields("Strana: [vpravo/vľavo], veľkosť [mm]").Count());
    }

    [Fact]
    public void OutputFileName()
    {
        Assert.Equal("Ukazka_Jan", TranscriptStore.FileNameFor("MUDr. Jan Ukazka", "x"));
        Assert.Equal("Dict_1", TranscriptStore.FileNameFor("", "Dict_1"));
    }

    [Fact]
    public void Docx_IsValidZipWithDocument()
    {
        var path = Path.Combine(Path.GetTempPath(), "vv-test-" + Guid.NewGuid().ToString("N") + ".docx");
        try
        {
            DocxWriter.Write(path, new[]
            {
                DocParagraph.Plain("Nález", 1),
                new DocParagraph { Runs = { new DocRun { Text = "Tučné & <iné>", Bold = true }, new DocRun { Text = " 37,2 °C" } } },
                new DocParagraph { Bullet = true, Runs = { new DocRun { Text = "bod" } } },
                new DocParagraph { Table = new() { new() { "a", "b" }, new() { "1" } } }
            }, "Test");
            using var z = ZipFile.OpenRead(path);
            var doc = new StreamReader(z.GetEntry("word/document.xml")!.Open()).ReadToEnd();
            Assert.Contains("Tučné &amp; &lt;iné&gt;", doc);
            Assert.Contains("Heading1", doc);
            Assert.NotNull(System.Xml.Linq.XDocument.Parse(doc));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void WavSplitter_SplitsBySize()
    {
        var dir = Path.Combine(Path.GetTempPath(), "vv-split-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var wav = Path.Combine(dir, "a.wav");
            using (var w = new WaveFileWriter(wav, new WaveFormat(16000, 16, 1))) w.Write(new byte[64000], 0, 64000);
            var parts = WavSplitter.Split(wav, 30000, Path.Combine(dir, "parts"));
            Assert.True(parts.Count >= 3);
            long total = parts.Sum(p => { using var r = new WaveFileReader(p); return r.Length; });
            Assert.Equal(64000, total);
        }
        finally { Directory.Delete(dir, true); }
    }

    // ----- tok prepisu s falošnými službami -----
    private class FakeStt : ISttClient
    {
        public int Fails;
        public Task<string> TranscribeAsync(string wav, CancellationToken ct)
        {
            if (Fails-- > 0) throw new AiServiceException(ServiceErrorKind.Temporary, "preťažené");
            return Task.FromResult("pacient jan ukazka rc 800101 1234 nalez cé té bez zmien");
        }
        public Task TestAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private class FakeCorrector : ICorrector
    {
        public string? LastMessage;
        public Task<AiCorrectionResult> CorrectAsync(string m, CancellationToken ct)
        {
            LastMessage = m;
            return Task.FromResult(new AiCorrectionResult
            {
                Sections = { new AiSection { Title = "Nález", Text = "Pacient [PACIENT], RČ [RČ_1]. CT bez zmien." } },
                Changes = { new AiChange { Type = "termin", Original = "cé té", Corrected = "CT" } }
            });
        }
    }

    private class Ctx : IAiContext
    {
        public AiSettings Settings { get; } = new();
        public FakeStt SttC = new(); public FakeCorrector Cor = new();
        public ISttClient? Stt(SttService s) => SttC;
        public ICorrector? Corrector() => Cor;
        public ClaudeClient? Claude() => null;
        public IReadOnlyList<string> TemplateSections(string t) => new[] { "Nález", "Záver" };
        public IReadOnlyList<DictionaryEntry> Dictionary(string a) => Array.Empty<DictionaryEntry>();
    }

    [Fact]
    public async Task Pipeline_TranscribesAnonymizesCorrectsAndRestores_WithRetry()
    {
        var dir = Path.Combine(Path.GetTempPath(), "vv-ai-" + Guid.NewGuid().ToString("N"));
        try
        {
            var ctx = new Ctx(); ctx.Settings.OutputRoot = dir; ctx.SttC.Fails = 1;
            var store = new TranscriptStore(() => ctx.Settings);
            var pipe = new AiPipeline(ctx, store) { Delay = (_, _) => Task.CompletedTask };
            var job = new TranscriptJob { WavPath = "x.wav", Choice = "azure+claude", Patient = "Jan Ukazka" };
            await pipe.RunAsync(job, CancellationToken.None);
            Assert.Equal(TranscriptStatus.Review, job.Status);
            Assert.DoesNotContain("800101", ctx.Cor.LastMessage);
            Assert.DoesNotContain("ukazka", ctx.Cor.LastMessage!, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Jan Ukazka", job.Result!.Sections[0].Text);
            Assert.Contains("800101 1234", job.Result.Sections[0].Text);
            Assert.Single(store.LoadAll());
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    private class SilentStt : ISttClient
    {
        public Task<string> TranscribeAsync(string wav, CancellationToken ct) => Task.FromResult("");
        public Task TestAsync(CancellationToken ct) => Task.CompletedTask;
    }

    [Theory]
    [InlineData("azure+claude")]
    [InlineData("azure")]
    public async Task Pipeline_EmptyTranscript_IsReviewNotError_AndClaudeIsNotCalled(string choice)
    {
        var dir = Path.Combine(Path.GetTempPath(), "vv-ai-" + Guid.NewGuid().ToString("N"));
        try
        {
            var ctx = new SilentCtx(); ctx.Settings.OutputRoot = dir;
            var pipe = new AiPipeline(ctx, new TranscriptStore(() => ctx.Settings));
            var job = new TranscriptJob { WavPath = "x.wav", Choice = choice };
            await pipe.RunAsync(job, CancellationToken.None);
            Assert.Equal(TranscriptStatus.Review, job.Status);
            Assert.Null(job.Error);
            Assert.Null(ctx.Cor.LastMessage);                       // prázdny text sa do Claude neposiela
            Assert.Equal(2, job.Result!.Sections.Count);            // prázdna kostra podľa šablóny
            Assert.Contains(job.History, h => h.Event == AiPipeline.NoSpeechNote);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    private class SilentCtx : IAiContext
    {
        public AiSettings Settings { get; } = new();
        public FakeCorrector Cor = new();
        public ISttClient? Stt(SttService s) => new SilentStt();
        public ICorrector? Corrector() => Cor;
        public ClaudeClient? Claude() => null;
        public IReadOnlyList<string> TemplateSections(string t) => new[] { "Nález", "Záver" };
        public IReadOnlyList<DictionaryEntry> Dictionary(string a) => Array.Empty<DictionaryEntry>();
    }

    [Fact]
    public async Task Pipeline_SttOnly_SplitsIntoTemplate()
    {
        var dir = Path.Combine(Path.GetTempPath(), "vv-ai-" + Guid.NewGuid().ToString("N"));
        try
        {
            var ctx = new Ctx(); ctx.Settings.OutputRoot = dir;
            var pipe = new AiPipeline(ctx, new TranscriptStore(() => ctx.Settings));
            var job = new TranscriptJob { WavPath = "x.wav", Choice = "azure" };
            await pipe.RunAsync(job, CancellationToken.None);
            Assert.Equal(TranscriptStatus.Review, job.Status);
            Assert.Equal(2, job.Result!.Sections.Count);
            Assert.Null(ctx.Cor.LastMessage);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}

public class LocalWhisperTests
{
    private const string Targets = """
    <Project ToolsVersion="4.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
      <ItemGroup>
        <None Visible="false" Include="$(MSBuildThisFileDirectory)win-x64\whisper.dll"><TargetPath>runtimes/cuda/win-x64/whisper.dll</TargetPath></None>
        <None Visible="false" Include="$(MSBuildThisFileDirectory)win-x64\ggml-cuda-whisper.dll"><TargetPath>runtimes/cuda/win-x64/ggml-cuda-whisper.dll</TargetPath></None>
        <None Visible="false" Include="$(MSBuildThisFileDirectory)linux-x64\libwhisper.so"><TargetPath>runtimes/cuda/linux-x64/libwhisper.so</TargetPath></None>
      </ItemGroup>
    </Project>
    """;

    [Fact]
    public void ParseTargets_MapsEntriesToRuntimeFolders()
    {
        var t = LocalWhisperComponents.ParseTargets(Targets);
        Assert.Equal(3, t.Count);
        Assert.Contains(("build/win-x64/whisper.dll", "runtimes/cuda/win-x64/whisper.dll"), t);
    }

    [Fact]
    public void ExtractRuntime_OnlyWindowsFilesIntoRoot()
    {
        var dir = Path.Combine(Path.GetTempPath(), "vv-wl-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var pkg = Path.Combine(dir, "p.nupkg");
            using (var z = ZipFile.Open(pkg, ZipArchiveMode.Create))
            {
                void Add(string n, string c) { using var w = new StreamWriter(z.CreateEntry(n).Open()); w.Write(c); }
                Add("build/Whisper.net.Runtime.Cuda.Windows.targets", Targets);
                Add("build/win-x64/whisper.dll", "a"); Add("build/win-x64/ggml-cuda-whisper.dll", "b"); Add("build/linux-x64/libwhisper.so", "c");
            }
            var root = Path.Combine(dir, "root");
            Assert.Equal(2, LocalWhisperComponents.ExtractRuntime(pkg, root));
            Assert.True(File.Exists(Path.Combine(root, "runtimes", "cuda", "win-x64", "whisper.dll")));
            Assert.False(Directory.Exists(Path.Combine(root, "runtimes", "cuda", "linux-x64")));
            var old = LocalWhisperComponents.Root;
            try { LocalWhisperComponents.Root = root; Assert.True(LocalWhisperComponents.IsGpuRuntimeInstalled()); Assert.False(LocalWhisperComponents.IsModelInstalled("small")); }
            finally { LocalWhisperComponents.Root = old; }
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ModelsAndPrompt()
    {
        Assert.Equal("ggml-large-v3-turbo.bin", LocalWhisperComponents.Model("neznamy").FileName);
        Assert.Equal("Whisper.net.Runtime.Cuda12.Windows", LocalWhisperComponents.CudaPackage(12));
        var p = LocalWhisperComponents.BuildPrompt(new[] { new DictionaryEntry { Term = "cé té", Correct = "CT" }, new DictionaryEntry { Term = "hílus" } });
        Assert.Contains("CT", p); Assert.Contains("hílus", p);
        var s = new AiSettings { VerifiedWhisperLocal = true, VerifiedClaude = true };
        Assert.Equal(new[] { "wlocal+claude", "wlocal" }, s.AvailableChoices());
    }
}

public class LiveChoiceTests
{
    private static byte[] Pcm(double seconds, short amp, int rate = 16000)
    {
        int n = (int)(seconds * rate); var b = new byte[n * 2];
        for (int i = 0; i < n; i++) { short v = (short)(i % 2 == 0 ? amp : -amp); b[2 * i] = (byte)v; b[2 * i + 1] = (byte)(v >> 8); }
        return b;
    }

    [Fact]
    public void Chunker_SplitsOnPause_AndFlushes()
    {
        var c = new SpeechChunker(16000, 1);
        var res = new List<float[]>();
        var speech = Pcm(2, 3000); var silence = Pcm(1, 0);
        res.AddRange(c.Add(speech, speech.Length));
        Assert.Empty(res);
        res.AddRange(c.Add(silence, silence.Length));
        Assert.Single(res);
        Assert.InRange(res[0].Length, 16000 * 2, 16000 * 3);
        res.AddRange(c.Add(speech, speech.Length));
        var last = c.Flush();
        Assert.NotNull(last); Assert.Single(res);
        Assert.Null(c.Flush());
    }

    [Fact]
    public void Chunker_ResamplesTo16k_AndCapsLength()
    {
        var c = new SpeechChunker(48000, 1) { MaxChunkSeconds = 5 };
        var speech = Pcm(12, 3000, 48000);
        var res = c.Add(speech, speech.Length);
        Assert.Equal(2, res.Count);
        Assert.All(res, r => Assert.InRange(r.Length, 16000 * 5 - 10, 16000 * 5 + 10));
    }

    [Fact]
    public void Chunker_IgnoresLongSilence()
    {
        var c = new SpeechChunker(16000, 1);
        var silence = Pcm(30, 0);
        Assert.Empty(c.Add(silence, silence.Length));
        Assert.Null(c.Flush());
    }

    [Fact]
    public void LiveChoices_AzureAndLocalWhisper()
    {
        Assert.Equal(new[] { "azure+claude", "wlocal+claude", "azure", "wlocal" }, AiSettings.AllChoices(true));
        Assert.Contains("whisper+claude", AiSettings.AllChoices(false));
        var s = new AiSettings { VerifiedWhisperLocal = true, LiveChoice = "azure+claude" };
        Assert.Equal(new[] { "wlocal" }, s.AvailableLiveChoices());
        Assert.Equal("wlocal", s.EffectiveLiveChoice());
        Assert.False(s.IsChoiceAvailable("wlocal+claude"));
        s.VerifiedClaude = true;
        Assert.True(s.IsChoiceAvailable("wlocal+claude"));
        s.HiddenCombos.Add("wlocal+claude");
        Assert.False(s.IsChoiceAvailable("wlocal+claude"));
    }
}

public class PedalAndVersionTests
{
    [Fact]
    public void Pedal_AssignAndMap_HoldMode()
    {
        var p = new ViaVerba.Hid.PedalSettings();
        Assert.Null(p.Assign(1, 0x02, ViaVerba.Hid.PedalAction.Play));
        Assert.Null(p.Assign(1, 0x01, ViaVerba.Hid.PedalAction.Rewind));
        Assert.Equal(ViaVerba.Hid.PedalAction.Rewind, p.Assign(1, 0x01, ViaVerba.Hid.PedalAction.FastForward));   // ten istý pedál dostal novú funkciu
        Assert.Equal(2, p.Bindings.Count);
        Assert.True(p.IsConfigured);
        var m = new ViaVerba.Hid.PedalMapper(p.Bindings);
        Assert.Empty(m.Process(new byte[] { 0, 0 }));
        var down = m.Process(new byte[] { 0, 0x02 });
        Assert.Equal(new ViaVerba.Hid.PedalEvent(ViaVerba.Hid.PedalAction.Play, true), Assert.Single(down));
        var up = m.Process(new byte[] { 0, 0x00 });
        Assert.False(Assert.Single(up).Pressed);
        Assert.Equal(ViaVerba.Hid.PlayerCommand.Play, ViaVerba.Hid.PedalLogic.Translate(ViaVerba.Hid.PedalAction.Play, true, true));
        Assert.Equal(ViaVerba.Hid.PlayerCommand.Pause, ViaVerba.Hid.PedalLogic.Translate(ViaVerba.Hid.PedalAction.Play, false, true));
        Assert.Equal(ViaVerba.Hid.PlayerCommand.Toggle, ViaVerba.Hid.PedalLogic.Translate(ViaVerba.Hid.PedalAction.Play, true, false));
        Assert.Null(ViaVerba.Hid.PedalLogic.Translate(ViaVerba.Hid.PedalAction.Play, false, false));
    }

    [Fact]
    public void Versions_NeverOverwrite()
    {
        var dir = Path.Combine(Path.GetTempPath(), "vv-ver-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var a = Path.Combine(dir, "Novak_Jan.docx"); File.WriteAllText(a, "x");
            var v2 = TranscriptStore.NextVersionPath(a);
            Assert.EndsWith("Novak_Jan_v2.docx", v2);
            File.WriteAllText(v2, "x");
            Assert.EndsWith("Novak_Jan_v3.docx", TranscriptStore.NextVersionPath(a));
            Assert.EndsWith("Novak_Jan_v3.docx", TranscriptStore.NextVersionPath(v2));
        }
        finally { Directory.Delete(dir, true); }
        Assert.Equal("Novak_Jan", TranscriptStore.FileNameFor("MUDr. Ján Novák", "x"));
    }

    [Fact]
    public void Shortcuts()
    {
        var d = TemplateData.Defaults();
        Assert.Equal("Hrudník PA – normálny", d.FindShortcut(";HRUD")!.Name);
        Assert.Null(d.FindShortcut(";nic"));
        Assert.Null(d.FindShortcut(";"));
    }
}

public class TranscriptLinkTests
{
    [Fact]
    public void Find_FailedRerunDoesNotHideDoneTranscript_ButActiveOneWins()
    {
        var done = new TranscriptJob { DictationId = "d1", WavPath = "/x/a.wav", Status = TranscriptStatus.Done, CreatedAt = DateTime.Now.AddMinutes(-10) };
        var err = new TranscriptJob { DictationId = "d1", WavPath = "/x/a.wav", Status = TranscriptStatus.Error, Error = "HTTP 400", CreatedAt = DateTime.Now };
        Assert.Same(done, new TranscriptLinks(new[] { done, err }).Find("d1", "a.wav"));
        var busy = new TranscriptJob { DictationId = "d1", WavPath = "/x/a.wav", Status = TranscriptStatus.Transcribing, CreatedAt = DateTime.Now.AddMinutes(-1) };
        Assert.Same(busy, new TranscriptLinks(new[] { done, err, busy }).Find("d1", "a.wav"));
        Assert.Same(err, new TranscriptLinks(new[] { err }).Find("d1", "a.wav"));
        Assert.Equal("HTTP 400", TranscriptLinks.StateTip(err));
        Assert.Equal("", TranscriptLinks.StateTip(done));
    }

    [Fact]
    public void StateTip_EmptyTranscriptExplainsNoSpeech()
    {
        var j = new TranscriptJob { Status = TranscriptStatus.Review, RawText = "" };
        Assert.Contains("rozpoznateľnú reč", TranscriptLinks.StateTip(j));
    }

    [Fact]
    public void Find_ByIdThenFile_AndLabels()
    {
        var a = new TranscriptJob { DictationId = "d1", WavPath = "/x/Dict_1.wav", DictationFile = "Dict_1.wav", Status = TranscriptStatus.Review, CreatedAt = DateTime.Now.AddMinutes(-5),
            Result = new AiCorrectionResult { Changes = { new AiChange { Original = "a", Corrected = "b" } } } };
        var b = new TranscriptJob { WavPath = "/y/Old.wav", DictationFile = "Old.wav", Status = TranscriptStatus.Done };
        var l = new TranscriptLinks(new[] { a, b });
        Assert.Same(a, l.Find("d1", "iny.wav"));
        Assert.Same(a, l.Find(null, "Dict_1.wav"));
        Assert.Same(b, l.Find("nove-id", "Old.wav"));
        Assert.Null(l.Find("zz", "nic.wav"));
        Assert.Equal("✨ Na kontrolu (1)", TranscriptLinks.StateLabel(a));
        Assert.Equal("✓ Hotový", TranscriptLinks.StateLabel(b));
        Assert.Equal((1, 0, 1, 0), TranscriptLinks.Counts(new[] { a, b }));
    }

    [Fact]
    public void Locate_FolderAndSubfolder()
    {
        var root = Path.Combine(Path.GetTempPath(), "vv-loc");
        var s = new ViaVerba.Models.AppSettings { MainDictationPath = root, FolderAPath = Path.Combine(root, "A"), ArchivePath = Path.Combine(root, "Archiv") };
        Assert.Equal(("folderA", (string?)null), TranscriptLinks.Locate(s, Path.Combine(root, "A", "x.wav"))!.Value);
        var sub = TranscriptLinks.Locate(s, Path.Combine(root, "A", "Autor Test", "x.wav"))!.Value;
        Assert.Equal("folderA", sub.Key); Assert.EndsWith("Autor Test", sub.SubDir);
        Assert.Equal("archive", TranscriptLinks.Locate(s, Path.Combine(root, "Archiv", "2026-12", "x.wav"))!.Value.Key);
        Assert.Equal("work", TranscriptLinks.Locate(s, Path.Combine(root, "Rozpracovane", "x.wav"))!.Value.Key);
        Assert.Null(TranscriptLinks.Locate(s, "/inde/x.wav"));
    }
}
