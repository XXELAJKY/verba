using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ViaVerba.Ai;
using ViaVerba.Models;
using ViaVerba.Services;

namespace ViaVerba;

/// <summary>AI v hlavnom okne: druh diktátu (delené tlačidlo), živý prepis, prepis po ukončení, pás AI, karta Prepis, odovzdanie do NIS.</summary>
public partial class MainWindow
{
    private AiServices _ai = null!;
    private ILiveTranscriber? _live;
    private string? _liveError;
    private DictationMode _sessionMode = DictationMode.Classic;
    private bool _prepisTab;
    private static readonly Brush AiBrush = new SolidColorBrush(Color.FromRgb(0x6B, 0x4F, 0xBB));

    private void InitAi()
    {
        _ai = new AiServices(() => S);
        _ai.StatusText += t => Dispatcher.BeginInvoke(() => Msg(t));
        Prepis.Init(_ai, () => S, () => ResolveOutput(false));
        Prepis.Message += t => Msg(t);
        Prepis.ReviewCountChanged += n =>
        {
            BdPrepisBadge.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
            TxtPrepisBadge.Text = n.ToString();
        };
        Prepis.NisHandover = DoNisHandover;
        _ai.ResumeAfterStart();
        Prepis.Reload();
        InitLinks();
        BuildTree();
        UpdateAiUi();
        UpdateNewButton();
        ShowTab(false);
    }

    // ---------- karty ----------
    private void BtnTabDict_Click(object s, RoutedEventArgs e) => ShowTab(false);
    private void BtnTabPrepis_Click(object s, RoutedEventArgs e) => ShowTab(true);

    private void ShowTab(bool prepis)
    {
        _prepisTab = prepis;
        var dv = prepis ? Visibility.Collapsed : Visibility.Visible;
        BdToolbar.Visibility = dv; BdTransport.Visibility = dv; GrBody.Visibility = dv; BdInfo.Visibility = dv;
        Prepis.Visibility = prepis ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (b, on) in new[] { (BtnTabDict, !prepis), (BtnTabPrepis, prepis) })
        {
            b.Background = on ? (Brush)FindResource("Brand") : Brushes.Transparent;
            b.Foreground = on ? Brushes.White : new SolidColorBrush(Color.FromRgb(0xC9, 0xD6, 0xE3));
        }
        if (prepis && !IsRecording && _audio.Mode is EngineMode.Playing) _audio.Pause();
        if (prepis && _ai != null) Prepis.Reload();
        if (!prepis) Prepis.PausePlayer();
    }

    /// <summary>Otvorí kartu Prepis s daným prepisom.</summary>
    private void OpenPrepis(string? jobId)
    {
        ShowTab(true);
        if (jobId != null) Prepis.SelectJob(jobId); else Prepis.Reload();
    }

    // ---------- pás AI ----------
    private bool _aiUi;
    private void UpdateAiUi()
    {
        _aiUi = true;
        try
        {
            var choices = S.Ai.AvailableChoices();
            CmbAi.Items.Clear();
            foreach (var c in choices) CmbAi.Items.Add(new ComboBoxItem { Content = SttServices.ChoiceTitle(c), Tag = c });
            var eff = S.Ai.EffectiveChoice();
            CmbAi.SelectedItem = CmbAi.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == eff);
            AiBar.Visibility = choices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            // AI nenastavena: nikde v ponukach sa o AI nehovori (nastavenia AI ostavaju v Nastaveniach)
            BtnAiSetup.Visibility = Visibility.Collapsed;
            bool ai = S.Ai.AnyAvailable || S.Ai.LiveAvailable;
            BtnNewArrow.Visibility = ai ? Visibility.Visible : Visibility.Collapsed;
            MiAiPrepis.Visibility = ai ? Visibility.Visible : Visibility.Collapsed;
        }
        finally { _aiUi = false; }
        UpdateNewButton();
    }

    private void CmbAi_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (_aiUi || CmbAi.SelectedItem is not ComboBoxItem ci) return;
        S.Ai.SelectedChoice = (string)ci.Tag; _settingsService.Save(S);
        UpdateNewButton();
    }

    private void BtnAiSetup_Click(object s, RoutedEventArgs e) => OpenOptions(5);

    private TranscriptJob NewJob(DictationItem it, string choice)
    {
        DropStaleFailures(it);
        return new TranscriptJob
        {
            WavPath = it.FullWavPath, DictationFile = it.FileName, DictationId = it.Id, Author = it.Author, WorkType = it.RecordType,
            Choice = choice, DurationSeconds = it.DurationSeconds,
            Template = _ai.Templates.Data.DefaultTemplateFor(it.Author, it.RecordType)
        };
    }

    /// <summary>Nový pokus o prepis diktátu nahradí jeho staré neúspešné (chyba, prerušené) prepisy, aby v zozname nezostávali duplicity.</summary>
    private void DropStaleFailures(DictationItem it)
    {
        try
        {
            foreach (var j in _ai.Store.LoadAll().Where(x => x.Status is TranscriptStatus.Error or TranscriptStatus.Paused
                         && ((x.DictationId.Length > 0 && x.DictationId == it.Id) || string.Equals(x.WavPath, it.FullWavPath, StringComparison.OrdinalIgnoreCase))))
                _ai.Store.Delete(j);
        }
        catch { }
    }

    /// <summary>Diktáty, ktoré už majú bežiaci alebo nespracovaný prepis.</summary>
    private HashSet<string> OpenJobWavs() => _ai.Store.LoadAll()
        .Where(j => j.Status is not (TranscriptStatus.Done or TranscriptStatus.Error))
        .Select(j => j.WavPath).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private List<DictationItem>? ItemsForAi()
    {
        var list = SelectedMany();
        if (list.Count == 0) { Msg("Najprv vyberte (označte) diktáty."); return null; }
        if (IsRecording || _folderKey is "work" or "trash" or "fons") { Msg("Prepis cez AI sa spúšťa pre uložené diktáty (nie z Rozpracovaných, koša ani NIS FONS)."); return null; }
        var open = OpenJobWavs();
        var res = list.Where(i => !open.Contains(i.FullWavPath)).ToList();
        if (res.Count < list.Count) Msg($"Preskočené: {list.Count - res.Count} (prepis už je v karte Prepis).");
        // diktát s hotovým prepisom: nový prepis nič nenahradí (Word ostáva), ale pýtame sa, aby nevznikali duplicity
        RefreshLinks();
        var done = res.Where(i => _links.Find(i.Id, i.FileName)?.Status == TranscriptStatus.Done).ToList();
        if (done.Count > 0)
        {
            var q = done.Count == 1 ? $"Diktát {done[0].FileName} už má hotový prepis." : $"{done.Count} z vybraných diktátov už má hotový prepis.";
            if (MessageBox.Show(this, q + "\n\nPrepísať znova? Pôvodný Word ostane, vznikne nový prepis na kontrolu.", "Prepísať cez AI", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                res = res.Except(done).ToList();
        }
        return res.Count == 0 ? null : res;
    }

    private void BtnAiPrepis_Click(object s, RoutedEventArgs e)
    {
        var choice = S.Ai.EffectiveChoice(); if (choice == null) { OpenOptions(5); return; }
        var items = ItemsForAi(); if (items == null) return;
        _audio.StopAll();
        string? first = null;
        foreach (var it in items)
        {
            var j = NewJob(it, choice); first ??= j.Id;
            it.AddHistory("Prepis cez AI", SttServices.ChoiceTitle(choice)); _storage.SaveMetadata(it);
            _ai.Enqueue(j);
        }
        Prepis.Reload(first);
        Msg($"✨ Prepis cez AI spustený: {items.Count} ({SttServices.ChoiceTitle(choice)}). Výsledok bude v karte Prepis.");
    }

    private void BtnAiBatch_Click(object s, RoutedEventArgs e)
    {
        if (!S.Ai.AnyAvailable) { OpenOptions(5); return; }
        var items = ItemsForAi(); if (items == null) return;
        var w = new BatchWindow(items, S.Ai) { Owner = this };
        if (w.ShowDialog() != true) return;
        _settingsService.Save(S); UpdateAiUi();
        _audio.StopAll();
        var jobs = items.Select(it => NewJob(it, w.Choice)).ToList();
        foreach (var it in items) { it.AddHistory("Dávka AI", SttServices.ChoiceTitle(w.Choice)); _storage.SaveMetadata(it); }
        _ = _ai.RunBatchAsync(jobs, w.Concurrency, w.Cheaper);
        OpenPrepis(jobs[0].Id);
        Msg($"✨ Dávka spustená: {jobs.Count} diktátov{(w.Cheaper ? " · režim Lacnejšie (výsledok zvyčajne do 1 h)" : "")}");
    }

    // ---------- delené tlačidlo Nový diktát ----------
    /// <summary>Ponuka: druh diktátu a pri AI aj služba (synchronizované s pásom AI). Neoverené služby sú sivé.</summary>
    private void BtnNewArrow_Click(object s, RoutedEventArgs e)
    {
        if (!S.Ai.AnyAvailable && !S.Ai.LiveAvailable) return;
        var m = new ContextMenu { PlacementTarget = BdNewSplit, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        var mode = EffectiveMode;

        MenuItem Item(string title, string sub, bool isChecked, bool enabled, Brush fg, Action click, double indent = 0, bool bold = true)
        {
            var hd = new StackPanel { Margin = new Thickness(indent, 0, 0, 0) };
            hd.Children.Add(new TextBlock { Text = title, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = enabled ? fg : (Brush)FindResource("Mut") });
            if (sub.Length > 0) hd.Children.Add(new TextBlock { Text = sub, FontSize = 11.5, Foreground = (Brush)FindResource("Mut") });
            var mi = new MenuItem { Header = hd, IsCheckable = true, IsChecked = isChecked, IsEnabled = enabled, StaysOpenOnClick = false };
            mi.Click += (_, _) => click();
            m.Items.Add(mi);
            return mi;
        }
        void Section(string title, string sub)
        {
            var hd = new StackPanel();
            hd.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Foreground = AiBrush });
            hd.Children.Add(new TextBlock { Text = sub, FontSize = 11.5, Foreground = (Brush)FindResource("Mut") });
            m.Items.Add(new MenuItem { Header = hd, IsEnabled = false });
        }
        string Note(string code, bool live)
        {
            var p = SttServices.ParseChoice(code)!.Value;
            if (!S.Ai.IsChoiceAvailable(code))
                return !S.Ai.IsVerified(p.Stt) ? "nastaviť a overiť v Nastaveniach AI" : p.Claude && !S.Ai.VerifiedClaude ? "nastaviť a overiť Claude v Nastaveniach AI" : "skryté v Nastaveniach AI";
            var parts = new List<string>();
            if (!p.Claude) parts.Add("bez opravy Claude");
            if (p.Stt == SttService.WhisperLocal) parts.Add(live ? "po úsekoch, zvuk neopustí počítač" : "zvuk neopustí počítač");
            if (p.Stt == SttService.Whisper) parts.Add("cloud OpenAI");
            return string.Join(" · ", parts);
        }

        Item("● Nový diktát", "klasicky, ako doteraz", mode == DictationMode.Classic, true, (Brush)FindResource("Ink"), () => SetMode(DictationMode.Classic, null));

        m.Items.Add(new Separator());
        Section("● Diktát + AI", "prepis po Ukončiť diktát, oprava Claude, kontrola v karte Prepis");
        var cur = S.Ai.EffectiveChoice();
        foreach (var code in AiSettings.AllChoices(false))
            Item(SttServices.ChoiceTitle(code), Note(code, false), mode == DictationMode.RecordThenAi && code == cur, S.Ai.IsChoiceAvailable(code), AiBrush,
                () => SetMode(DictationMode.RecordThenAi, code), 14, false);

        m.Items.Add(new Separator());
        Section("● Diktát → AI", "živý prepis počas diktovania, po ukončení oprava Claude");
        var curLive = S.Ai.EffectiveLiveChoice();
        foreach (var code in AiSettings.AllChoices(true))
            Item(SttServices.ChoiceTitle(code), Note(code, true), mode == DictationMode.LiveAi && code == curLive, S.Ai.IsChoiceAvailable(code), AiBrush,
                () => SetMode(DictationMode.LiveAi, code), 14, false);

        m.Items.Add(new Separator());
        var set = new MenuItem { Header = "Nastavenia AI…" }; set.Click += (_, _) => OpenOptions(5); m.Items.Add(set);
        m.IsOpen = true;
    }

    private void SetMode(DictationMode mode, string? choice)
    {
        S.Ai.DictationMode = mode;
        if (mode == DictationMode.RecordThenAi && choice != null) S.Ai.SelectedChoice = choice;
        if (mode == DictationMode.LiveAi && choice != null) S.Ai.LiveChoice = choice;
        _settingsService.Save(S);
        UpdateAiUi();   // zosynchronizuje aj pás AI
        Msg(mode switch
        {
            DictationMode.RecordThenAi => "Druh diktátu: Diktát + AI · " + SttServices.ChoiceTitle(S.Ai.EffectiveChoice() ?? ""),
            DictationMode.LiveAi => "Druh diktátu: Diktát → AI (živý prepis) · " + SttServices.ChoiceTitle(S.Ai.EffectiveLiveChoice() ?? ""),
            _ => "Druh diktátu: klasický"
        });
    }

    private DictationMode EffectiveMode => S.Ai.DictationMode switch
    {
        DictationMode.RecordThenAi when S.Ai.AnyAvailable => DictationMode.RecordThenAi,
        DictationMode.LiveAi when S.Ai.LiveAvailable => DictationMode.LiveAi,
        _ => DictationMode.Classic
    };

    private void UpdateNewButton()
    {
        var m = EffectiveMode;
        TxtNewBig.Text = m switch { DictationMode.RecordThenAi => "● Diktát + AI", DictationMode.LiveAi => "● Diktát → AI", _ => "● Nový diktát" };
        TxtNewSub.Visibility = m == DictationMode.Classic ? Visibility.Collapsed : Visibility.Visible;
        TxtNewSub.Text = m == DictationMode.LiveAi ? "živo · " + SttServices.ChoiceTitle(S.Ai.EffectiveLiveChoice() ?? "") : SttServices.ChoiceTitle(S.Ai.EffectiveChoice() ?? "");
        BdNewSplit.Background = m == DictationMode.Classic ? (Brush)FindResource("Rec") : AiBrush;
        BtnNewBig.ToolTip = m switch
        {
            DictationMode.RecordThenAi => "Diktát + AI: po Ukončiť diktát sa nahrávka prepíše a opraví cez AI (Ctrl+Alt+F1)",
            DictationMode.LiveAi => "Diktát → AI: text sa prepisuje už počas diktovania (Ctrl+Alt+F1)",
            _ => "Nový diktát (Ctrl+Alt+F1)"
        };
    }

    // ---------- zivy prepis ----------
    private string? _liveChoice;

    private void StartLiveIfNeeded()
    {
        _sessionMode = EffectiveMode;
        _liveError = null; _liveChoice = null;
        LivePane.Visibility = Visibility.Collapsed; TxtLive.Text = "";
        if (_sessionMode != DictationMode.LiveAi) return;
        var choice = S.Ai.EffectiveLiveChoice();
        var stt = SttServices.ParseChoice(choice)?.Stt;
        if (choice == null || stt == null) { _sessionMode = DictationMode.RecordThenAi; return; }
        _liveChoice = choice;
        try
        {
            var fmt = _audio.SessionFormat;
            int rate = fmt?.SampleRate ?? S.SampleRate, ch = fmt?.Channels ?? S.Channels;
            if (stt == SttService.WhisperLocal)
            {
                _live = new LocalLiveTranscriber(new LocalWhisperEngine(S.Ai, () => LocalWhisperComponents.BuildPrompt(_ai.Templates.Data.Dictionary)), rate, ch);
                TxtLiveHead.Text = "● Živý prepis · Whisper v PC (po úsekoch, zvuk neopustí počítač)";
            }
            else
            {
                var key = AiKeyStore.Get(AiKeyStore.Azure);
                if (key == null) { _liveError = "chýba kľúč Azure"; return; }
                _live = new LiveTranscriber(key, S.Ai.AzureRegion, S.Ai.AzureLanguage, rate, ch);
                TxtLiveHead.Text = $"● Živý prepis · Azure Speech ({S.Ai.AzureLanguage}, {S.Ai.AzureRegion})";
            }
            _live.TextChanged += (f, p) => Dispatcher.BeginInvoke(() => ShowLive(f, p));
            _live.Error += err => Dispatcher.BeginInvoke(() => { _liveError = err; TxtLiveHead.Text = "● Živý prepis prerušený: " + err; Msg(err + " · po ukončení sa nahrávka prepíše zo súboru."); });
            _audio.AudioCaptured += PushLive;
            LivePane.Visibility = Visibility.Visible;
            _ = _live.StartAsync().ContinueWith(t => { if (t.IsFaulted) Dispatcher.BeginInvoke(() => { _liveError = t.Exception?.GetBaseException().Message; TxtLiveHead.Text = "● Živý prepis sa nespustil: " + _liveError; }); });
            _mini?.SetLive("", "");
        }
        catch (Exception ex) { _liveError = ex.Message; Msg("Živý prepis sa nespustil: " + ex.Message); }
    }

    private void PushLive(byte[] buf, int n) => _live?.Push(buf, n);

    private void ShowLive(string final, string partial)
    {
        TxtLive.Inlines.Clear();
        TxtLive.Inlines.Add(new Run(final));
        if (partial.Length > 0) TxtLive.Inlines.Add(new Run((final.Length > 0 ? " " : "") + partial) { Foreground = (Brush)FindResource("Mut") });
        SvLive.ScrollToEnd();
        _mini?.SetLive(final, partial);
    }

    /// <summary>Zastaví živý prepis a vráti text (null = nebol).</summary>
    private Task<string?> StopLive()
    {
        var l = _live; _live = null;
        _audio.AudioCaptured -= PushLive;
        _mini?.SetLive(null, null);
        if (l == null) return Task.FromResult<string?>(null);
        return l.StopAsync().ContinueWith(t => { l.Dispose(); return t.IsCompletedSuccessfully ? t.Result : null; });
    }

    /// <summary>Po Ukončiť diktát v režime AI: vytvorí prepis a spustí ho na pozadí.</summary>
    private async void StartAiAfterFinish(DictationItem it, DictationMode mode, Task<string?> liveText, bool editedInside)
    {
        if (mode == DictationMode.Classic) { await liveText; return; }
        var liveChoice = _liveChoice;
        var choice = mode == DictationMode.LiveAi && liveChoice != null ? liveChoice : S.Ai.EffectiveChoice();
        if (choice == null) { Msg("AI nie je nastavené: diktát je uložený bez prepisu."); return; }
        var j = NewJob(it, choice);
        if (mode == DictationMode.LiveAi)
        {
            if (S.Ai.LiveAvailable) Msg("Dokončujem živý prepis…");
            var text = await liveText;
            if (!editedInside && _liveError == null && !string.IsNullOrWhiteSpace(text))
            {
                j.Live = true; j.RawText = text.Trim();
                j.AddHistory("Živý prepis", SttServices.Title(SttServices.ParseChoice(choice)!.Value.Stt));
            }
            // inak (nahrávka sa upravovala alebo živý prepis zlyhal): prepis zo súboru tou istou službou
            LivePane.Visibility = Visibility.Collapsed;
        }
        it.AddHistory(j.Live ? "Živý prepis AI" : "Prepis cez AI", SttServices.ChoiceTitle(j.Choice));
        try { _storage.SaveMetadata(it); } catch { }
        _ai.Enqueue(j);
        Prepis.Reload();
        Msg($"✨ Prepis AI beží: {it.FileName} → karta Prepis");
        _mini?.Note("✨ Prepis AI beží");
    }

    // ---------- odovzdanie do NIS ----------
    private bool DoNisHandover(TranscriptJob job, List<(string Title, string Text)> parts)
    {
        var w = new NisHandoverWindow(parts, S.Ai);
        var prev = WindowState;
        WindowState = WindowState.Minimized;
        try { w.ShowDialog(); }
        finally
        {
            WindowState = prev == WindowState.Minimized ? WindowState.Normal : prev;
            Activate();
        }
        if (w.Delivered) Msg($"⇥ Odovzdané do NIS: {job.Title}");
        return w.Delivered;
    }
}
