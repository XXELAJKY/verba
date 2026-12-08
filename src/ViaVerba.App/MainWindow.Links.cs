using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using ViaVerba.Ai;
using ViaVerba.Models;
using ViaVerba.Services;

namespace ViaVerba;

/// <summary>
/// Prepojenie Diktovania s Prepisom: stĺpec Prepis v zozname diktátov, uzol ✨ Prepisy v strome, skok z prepisu na diktát,
/// automatický prepis diktátov v „Na prepis“ a stav diktátu po hotovom prepise.
/// </summary>
public partial class MainWindow
{
    private TranscriptLinks _links = new(Array.Empty<TranscriptJob>());
    private List<TranscriptJob> _jobs = new();
    private DispatcherTimer? _linkTimer;

    private void InitLinks()
    {
        _ai.JobChanged += _ => Dispatcher.BeginInvoke(ScheduleLinks);
        Prepis.ShowDictationRequested += ShowDictation;
        Prepis.TranscriptDone += OnTranscriptDone;
        Prepis.DescribeLocation = DescribeLocation;
        Prepis.PendingDictations = LoadPrepisInbox;
        Prepis.JobSaved += ScheduleLinks;
        RefreshLinks();
    }

    private void ScheduleLinks()
    {
        _linkTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(400), DispatcherPriority.Background, (_, _) => { _linkTimer!.Stop(); RefreshLinks(); }, Dispatcher);
        _linkTimer.Stop(); _linkTimer.Start();
    }

    /// <summary>Načíta prepisy a doplní stav prepisu k diktátom v zozname a počty v strome.</summary>
    private void RefreshLinks()
    {
        if (_ai == null) return;
        try { _jobs = _ai.Store.LoadAll(); } catch { _jobs = new(); }
        _links = new TranscriptLinks(_jobs);
        ApplyLinks();
        UpdateAiNodeCounts();
    }

    /// <summary>Diktáty v „Na prepis“ (aj v podpriečinkoch): zdroj skupiny „Čaká na prepis“ v karte Prepis.</summary>
    private List<DictationItem> LoadPrepisInbox()
    {
        try { return _storage.LoadDirectoryItems(S.PathOf("prepis"), "prepis", true); }
        catch { return new(); }
    }

    /// <summary>Počet diktátov v „Na prepis“, ktoré ešte nemajú prepis.</summary>
    private int WaitingCount()
    {
        // len názvy súborov (bez čítania JSON každého diktátu): počet sa obnovuje často
        try
        {
            var dir = S.PathOf("prepis");
            if (!Directory.Exists(dir)) return 0;
            return Directory.EnumerateFiles(dir, "*.wav", SearchOption.AllDirectories).Count(f => _links.Find(null, Path.GetFileName(f)) == null);
        }
        catch { return 0; }
    }

    private void ApplyLinks()
    {
        foreach (var it in _items)
        {
            var j = _links.Find(it.Id, it.FileName);
            it.TranscriptState = j == null && _folderKey == "prepis" ? "📥 Čaká na prepis" : TranscriptLinks.StateLabel(j);
            var tip = TranscriptLinks.StateTip(j);
            it.TranscriptTip = tip.Length > 0 ? tip : (j != null ? "Otvoriť prepis v karte Prepis" : it.TranscriptState.Length > 0 ? "Otvoriť v karte Prepis a prepísať" : "");
        }
    }

    // ---------- uzol ✨ Prepisy v strome ----------
    private const string AiRoot = "ai-", AiWaiting = "ai-waiting", AiReview = "ai-review", AiDraft = "ai-draft", AiDone = "ai-done";

    /// <summary>Fázy prepisu pod uzlom „Na prepis“: jeden uzol pre diktáty na prepis aj ich prepisy.</summary>
    private void AddPrepisStages(FolderNode prepis)
    {
        var work = S.Ai.WorkTranscriptsPath;
        var stages = new[]
        {
            new FolderNode { Key = AiWaiting, Dir = S.PathOf("prepis"), Title = "Čaká na prepis", Icon = "📥", IsRoot = false },
            new FolderNode { Key = AiReview, Dir = work, Title = "Na kontrolu", Icon = "✨", IsRoot = false },
            new FolderNode { Key = AiDraft, Dir = work, Title = "Rozpracované", Icon = "✎", IsRoot = false },
            new FolderNode { Key = AiDone, Dir = S.Ai.FinishedTranscriptsPath, Title = "Hotové prepisy", Icon = "✓", IsRoot = false },
        };
        for (int i = 0; i < stages.Length; i++) prepis.Children.Insert(i, stages[i]);
    }

    private void UpdateAiNodeCounts()
    {
        var p = _tree.FirstOrDefault(r => r.Key == "prepis");
        if (p == null || _ai == null) return;
        var (review, draft, done, busy) = TranscriptLinks.Counts(_jobs);
        var waiting = WaitingCount();
        foreach (var c in p.Children)
            if (IsAiNode(c)) c.Count = c.Key switch { AiWaiting => waiting, AiReview => review, AiDraft => draft + busy, AiDone => done, _ => 0 };
    }

    private static bool IsAiNode(FolderNode? n) => n != null && n.Key.StartsWith(AiRoot, StringComparison.Ordinal);

    /// <summary>Klik na fázu pod Na prepis: prepne na kartu Prepis s daným filtrom; výber v strome sa vráti na priečinok diktátov.</summary>
    private void OpenAiNode(FolderNode n)
    {
        var back = _node;
        OpenPrepis(null);
        if (n.Key == AiWaiting) Prepis.ShowWaiting();
        else Prepis.ShowGroup(n.Key == AiDone ? TranscriptStatus.Done : n.Key == AiDraft ? TranscriptStatus.Draft : TranscriptStatus.Review);
        Dispatcher.BeginInvoke(() => { n.IsSelected = false; if (back != null) back.IsSelected = true; });
    }

    // ---------- z diktátu na prepis a späť ----------
    private void OpenTranscript_Click(object s, RoutedEventArgs e) => OpenTranscriptFor(Selected);

    private void OpenTranscriptLink_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkContentElement)?.DataContext is DictationItem it) OpenTranscriptFor(it);
        e.Handled = true;
    }

    private void OpenTranscriptFor(DictationItem? it)
    {
        if (it == null) { Msg("Najprv vyberte diktát."); return; }
        var j = _links.Find(it.Id, it.FileName);
        if (j == null)
        {
            if (TranscriptLinks.Locate(S, it.FullWavPath)?.Key == "prepis") { ShowTab(true); Prepis.ShowWaiting(it.Id); return; }
            Msg("Diktát ešte nemá prepis. Presuňte ho do Na prepis (prepíšete ho ručne v karte Prepis) alebo použite ✨ Prepis / ✨ Dávka.");
            return;
        }
        if (IsRecording && _recording == it) { Msg("Najprv ukončite diktát."); return; }
        OpenPrepis(j.Id);
    }

    /// <summary>Text „Priečinok A › Autor Test › Dict_…wav“ pre kartu Prepis.</summary>
    private string DescribeLocation(string wavPath)
    {
        var loc = TranscriptLinks.Locate(S, wavPath);
        if (loc == null) return File.Exists(wavPath) ? wavPath : "nahrávka sa nenašla";
        var t = TitleOf(loc.Value.Key);
        if (loc.Value.SubDir != null) t += " › " + Path.GetFileName(loc.Value.SubDir);
        return t + " › " + Path.GetFileName(wavPath);
    }

    /// <summary>Z prepisu na diktát: prepne do Diktovania, otvorí priečinok a označí diktát.</summary>
    private void ShowDictation(TranscriptJob j)
    {
        var path = Prepis.ResolveWavPublic(j);
        var loc = path == null ? null : TranscriptLinks.Locate(S, path);
        if (path == null || loc == null) { Msg("Diktát k tomuto prepisu sa nenašiel (mohol byť zmazaný)."); return; }
        if (IsRecording && loc.Value.Key != "work") { Msg("Najprv ukončite rozpracovaný diktát."); return; }
        ShowTab(false);
        SelectNode(loc.Value.Key, loc.Value.SubDir);
        LoadFolder(path);
        Flash(loc.Value.Key, loc.Value.SubDir);
        Msg("Diktát k prepisu: " + Path.GetFileName(path));
    }

    // ---------- automatický prepis v „Na prepis“ ----------
    /// <summary>Diktáty, ktoré prišli do „Na prepis“: ak je zapnuté, prepíšu sa cez AI (len tie, čo ešte nemajú prepis).</summary>
    private void AutoTranscribe(IEnumerable<DictationItem> items)
    {
        if (!S.Ai.AutoTranscribePrepis) return;
        var choice = S.Ai.EffectiveChoice();
        if (choice == null) { Msg("Automatický prepis v Na prepis je zapnutý, ale nie je overená žiadna služba AI."); return; }
        RefreshLinks();
        int n = 0;
        foreach (var it in items)
        {
            var existing = _links.Find(it.Id, it.FileName);
            if (existing != null && existing.Status != TranscriptStatus.Error) continue;
            it.AddHistory("Automatický prepis cez AI", SttServices.ChoiceTitle(choice));
            try { _storage.SaveMetadata(it); } catch { }
            _ai.Enqueue(NewJob(it, choice));
            n++;
        }
        if (n > 0) { Prepis.Reload(); Msg($"✨ Automatický prepis spustený: {n} ({SttServices.ChoiceTitle(choice)}) → karta Prepis"); }
    }

    // ---------- po hotovom prepise ----------
    /// <summary>Prepis je hotový: diktát dostane stav „Prepísané“ a podľa nastavenia sa presunie do Hotové alebo Archívu.</summary>
    private void OnTranscriptDone(TranscriptJob j)
    {
        try
        {
            var path = Prepis.ResolveWavPublic(j);
            var loc = path == null ? null : TranscriptLinks.Locate(S, path);
            if (path == null || loc == null) return;
            var key = loc.Value.Key;
            if (key is "work" or "trash") return;
            if (_recording != null && string.Equals(_recording.FullWavPath, path, StringComparison.OrdinalIgnoreCase)) return;
            var it = _storage.LoadSingleItem(path, key);
            it.AddHistory("Prepis hotový", Path.GetFileName(j.OutputDocx ?? ""));
            var target = S.Ai.AfterDoneMove switch { AfterTranscriptMove.Finished => "finished", AfterTranscriptMove.Archive => "archive", _ => null };
            if (target != null && key != target)
            {
                if (_audio.Mode is EngineMode.Playing or EngineMode.PausedPlaying && Selected?.FullWavPath == path) _audio.StopAll();
                _storage.MoveItemToFolder(it, target);
                j.WavPath = it.FullWavPath; _ai.Store.Save(j);
            }
            it.Status = "Prepísané";
            _storage.SaveMetadata(it);
            if (!IsRecording) LoadFolder(Selected?.FullWavPath);
            if (target != null) Flash(target);
        }
        catch (Exception ex) { Msg("Stav diktátu sa nepodarilo zmeniť: " + ex.Message); }
    }
}
