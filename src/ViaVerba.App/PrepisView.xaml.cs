using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ViaVerba.Ai;
using ViaVerba.Hid;
using ViaVerba.Models;
using ViaVerba.Services;

namespace ViaVerba;

/// <summary>Riadok fronty prepisov.</summary>
public class JobRow
{
    public TranscriptJob Job { get; init; } = null!;
    /// <summary>Diktát z „Na prepis“, ktorý ešte nemá prepis (Job je len pripravený, neuložený).</summary>
    public DictationItem? Pending { get; init; }
    public string Title => Job.Title;
    public string Sub => Pending != null ? $"{Pending.Author} · {Pending.CreatedAt:dd.MM. HH:mm} · {TimeSpan.FromSeconds(Pending.DurationSeconds):m\\:ss}" : $"{Job.Author} · {Job.CreatedAt:dd.MM. HH:mm} · {SttServices.ChoiceTitle(Job.Choice.Replace("live", "azure"))}{(Job.Live ? " (živý)" : "")}";
    public string State => Pending != null ? "Čaká na prepis" + (Pending.Priority is { Length: > 0 } pr && pr != "Normálna" ? " · " + pr : "") + (string.IsNullOrWhiteSpace(Pending.Note) ? "" : " · " + Pending.Note) : Job.Status == TranscriptStatus.Error || Job.Status == TranscriptStatus.Paused ? $"{Job.StatusTitle}: {Job.Error}" : Job.StatusTitle + (Job.SentToNis ? " · odovzdané do NIS" : "");
    public Brush StateBrush => Job.Status switch
    {
        TranscriptStatus.Error or TranscriptStatus.Paused => new SolidColorBrush(Color.FromRgb(0xC8, 0x36, 0x2F)),
        TranscriptStatus.Review => new SolidColorBrush(Color.FromRgb(0x6B, 0x4F, 0xBB)),
        TranscriptStatus.Done => new SolidColorBrush(Color.FromRgb(0x3D, 0x8A, 0x73)),
        _ => new SolidColorBrush(Color.FromRgb(0x5F, 0x6F, 0x7C))
    };
    public string Badge => Job.IsBusy ? "…" : Job.PendingChanges > 0 ? Job.PendingChanges.ToString() : "";
    public Visibility BadgeVisibility => Badge.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>Skupina vo fronte (ako kontrola dávky vo Via.Scripta).</summary>
    public int GroupOrder => Pending != null ? 3 : Job.Status switch
    {
        TranscriptStatus.Review when Job.Choice.EndsWith("+claude") => 0,
        TranscriptStatus.Review => 1,
        TranscriptStatus.Draft => 2,
        TranscriptStatus.Error or TranscriptStatus.Paused => 5,
        TranscriptStatus.Done => 6,
        _ => 4
    };
    public string Group => GroupOrder switch
    {
        0 => "✦ OPRAVENÉ CEZ AI · NA KONTROLU", 1 => "PREPÍSANÉ BEZ AI · NA KONTROLU", 2 => "ROZPRACOVANÉ",
        3 => "📥 ČAKÁ NA PREPIS (NA PREPIS)", 4 => "SPRACÚVA SA", 5 => "CHYBY", _ => "HOTOVÉ"
    };
    public Brush BadgeBrush => Job.IsBusy ? new SolidColorBrush(Color.FromRgb(0x8A, 0x97, 0xA6)) : new SolidColorBrush(Color.FromRgb(0x6B, 0x4F, 0xBB));
}

/// <summary>Riadok panela Opravy AI.</summary>
public class ChangeRow
{
    public AiChange Change { get; init; } = null!;
    public string Kind => Change.TypeTitle;
    public string Original => Change.Original;
    public string Corrected => Change.Corrected;
    public string Decision => Change.Accepted switch { true => "prijaté", false => "zamietnuté", _ => "" };
    public double Fade => Change.Accepted == null ? 1 : 0.5;
}

public partial class PrepisView : UserControl
{
    private AiServices _ai = null!;
    private Func<AppSettings> _settings = null!;
    private readonly TranscriptPlayer _player = new();
    private readonly ObservableCollection<JobRow> _rows = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private TranscriptJob? _job;
    private bool _loading, _dirty;
    private List<TranscriptJob> _all = new();
    public event Action<string>? Message;
    /// <summary>Počet prepisov na kontrolu (pre odznak karty).</summary>
    public event Action<int>? ReviewCountChanged;
    /// <summary>Žiadosť o odovzdanie do NIS (hlavné okno sa zmenší, ukáže sa pruh).</summary>
    public Func<TranscriptJob, List<(string Title, string Text)>, bool>? NisHandover;
    /// <summary>Prepojenie s Diktovaním: skok na diktát, hlásenie hotového prepisu, popis umiestnenia nahrávky.</summary>
    public event Action<TranscriptJob>? ShowDictationRequested;
    public event Action<TranscriptJob>? TranscriptDone;
    public Func<string, string>? DescribeLocation;
    /// <summary>Prepis uložený z karty (ručný prepis, rozpracované): obnoví počty v strome a stĺpec Prepis.</summary>
    public event Action? JobSaved;
    /// <summary>Diktáty v „Na prepis“ (dodá hlavné okno); tie bez prepisu tvoria skupinu Čaká na prepis.</summary>
    public Func<List<DictationItem>>? PendingDictations;
    private List<DictationItem> _inbox = new();
    /// <summary>Otvorený je diktát z Čaká na prepis: prepis sa uloží až pri Uložiť alebo Hotové.</summary>
    private bool IsTransient => _job != null && !_all.Any(x => x.Id == _job.Id);

    public PrepisView()
    {
        InitializeComponent();
        LbJobs.ItemsSource = _rows;
        var view = System.Windows.Data.CollectionViewSource.GetDefaultView(_rows);
        view.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription(nameof(JobRow.Group)));
        view.SortDescriptions.Add(new System.ComponentModel.SortDescription(nameof(JobRow.GroupOrder), System.ComponentModel.ListSortDirection.Ascending));
        foreach (var f in new[] { "Segoe UI", "Calibri", "Arial", "Cambria", "Times New Roman", "Consolas" }) CmbFont.Items.Add(f);
        foreach (var s in new[] { 9, 10, 11, 12, 14, 16, 18, 20, 24 }) CmbSize.Items.Add(s);
        _timer.Tick += (_, _) => UpdatePlayerUi();
        _player.StateChanged += () => Dispatcher.BeginInvoke(UpdatePlayerUi);
        Rtb.Document = FlowDocHelper.NewDoc();
    }

    public void Init(AiServices ai, Func<AppSettings> settings, Func<int> outputDevice)
    {
        _ai = ai; _settings = settings;
        _player.OutputDevice = outputDevice;
        _player.BackOnPauseSeconds = settings().Pedal.BackOnPauseSeconds;
        _ai.JobChanged += j => Dispatcher.BeginInvoke(() => OnJobChanged(j));
        ReloadTemplates();
        Reload();
        _timer.Start();
    }

    private void Msg(string s) => Message?.Invoke(s);
    public bool HasOpenJob => _job != null;

    // ---------- fronta ----------
    public void Reload(string? selectId = null)
    {
        _all = _ai.Store.LoadAll();
        try { _inbox = PendingDictations?.Invoke() ?? new(); } catch { _inbox = new(); }
        RefreshRows(selectId ?? _job?.Id);
    }

    /// <summary>Diktáty z „Na prepis“, ku ktorým ešte nie je prepis.</summary>
    private IEnumerable<DictationItem> Waiting()
    {
        var links = new TranscriptLinks(_all);
        return _inbox.Where(i => links.Find(i.Id, i.FileName) == null);
    }

    /// <summary>Pripravený (zatiaľ neuložený) ručný prepis diktátu.</summary>
    private TranscriptJob ManualJob(DictationItem it)
    {
        var tpl = _ai.Templates.Data.DefaultTemplateFor(it.Author, it.RecordType);
        return new TranscriptJob
        {
            WavPath = it.FullWavPath, DictationFile = it.FileName, DictationId = it.Id, Author = it.Author, WorkType = it.RecordType,
            Choice = SttServices.ManualChoice, DurationSeconds = it.DurationSeconds, Status = TranscriptStatus.Draft, Template = tpl,
            // prázdna kostra podľa šablóny (nadpisy častí), pisárka dopíše text
            Result = AiCorrectionPrompt.FromRaw("", _ai.Templates.Data.SectionsFor(tpl))
        };
    }

    /// <summary>Uloží otvorený prepis; ručný prepis z Čaká na prepis sa tým zaradí medzi prepisy.</summary>
    private void SaveJob()
    {
        if (_job == null) return;
        _ai.Store.Save(_job);
        if (!_all.Any(x => x.Id == _job.Id)) _all.Insert(0, _job);
        JobSaved?.Invoke();
    }

    /// <summary>Karta Prepis so skupinou Čaká na prepis (uzol v strome alebo stĺpec Prepis v Diktovaní).</summary>
    public void ShowWaiting(string? dictationId = null)
    {
        CmbFilter.SelectedIndex = 0;
        Reload();
        var r = _rows.Where(x => x.Pending != null).FirstOrDefault(x => dictationId == null || x.Pending!.Id == dictationId)
                ?? _rows.FirstOrDefault(x => x.Pending != null);
        if (r == null) { if (_job == null) Msg("V Na prepis nečaká žiadny diktát."); return; }
        if (_job != null && _job.DictationId == r.Pending!.Id) return;
        if (!ConfirmLeave()) return;
        Open(r.Job); _loading = true; LbJobs.SelectedItem = r; _loading = false;
    }

    private void RefreshRows(string? selectId)
    {
        var f = CmbFilter.SelectedIndex;
        var list = _all.Where(j => f == 2 || (f == 1 ? j.Status == TranscriptStatus.Done : j.Status != TranscriptStatus.Done)).ToList();
        _rows.Clear();
        foreach (var j in list) _rows.Add(new JobRow { Job = j });
        if (f != 1)
            foreach (var it in Waiting())
                _rows.Add(new JobRow { Pending = it, Job = IsTransient && _job!.DictationId == it.Id ? _job : ManualJob(it) });
        if (selectId != null)
        {
            var r = _rows.FirstOrDefault(x => x.Job.Id == selectId);
            if (r != null) { _loading = true; LbJobs.SelectedItem = r; _loading = false; }
        }
        ReviewCountChanged?.Invoke(_all.Count(j => j.Status == TranscriptStatus.Review) + (f != 1 ? _rows.Count(x => x.Pending != null) : Waiting().Count()));
    }

    private void OnJobChanged(TranscriptJob j)
    {
        int i = _all.FindIndex(x => x.Id == j.Id);
        if (i >= 0) _all[i] = j; else _all.Insert(0, j);
        RefreshRows(_job?.Id);
        if (_job != null && _job.Id == j.Id)
        {
            bool becameReady = !j.IsBusy && !_dirty;
            _job = j;
            if (becameReady) Open(j, keepPlayer: true); else ShowState();
        }
        if (j.Status == TranscriptStatus.Review && string.IsNullOrWhiteSpace(j.RawText) && j.Choice != SttServices.ManualChoice)
            Msg($"V nahrávke {j.Title} sa nerozpoznala reč (príliš krátka alebo ticho). Text môžete napísať ručne.");
        else if (j.Status == TranscriptStatus.Review && !j.History.Any(h => h.Event.StartsWith("Otvorené"))) Msg($"✨ Prepis pripravený na kontrolu: {j.Title}");
        if (j.Status == TranscriptStatus.Error) Msg($"Prepis {j.Title}: {j.Error}");
    }

    private void CmbFilter_SelectionChanged(object s, SelectionChangedEventArgs e) { if (_ai != null) RefreshRows(_job?.Id); }

    private void LbJobs_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (_loading || LbJobs.SelectedItem is not JobRow r) return;
        if (_job != null && r.Job.Id == _job.Id) return;
        if (!ConfirmLeave()) { _loading = true; LbJobs.SelectedItem = _rows.FirstOrDefault(x => x.Job.Id == _job?.Id); _loading = false; return; }
        Open(r.Job);
    }

    /// <summary>Pri neuloženom texte: uložiť rozpracované (alebo zahodiť).</summary>
    public bool ConfirmLeave()
    {
        if (!_dirty || _job == null) return true;
        var res = MessageBox.Show(Window.GetWindow(this), $"Text prepisu {_job.Title} nie je uložený. Uložiť ako rozpracovaný?", "Prepis", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (res == MessageBoxResult.Cancel) return false;
        if (res == MessageBoxResult.Yes) SaveDraft(); else _dirty = false;
        return true;
    }

    public void SelectJob(string id)
    {
        if (CmbFilter.SelectedIndex == 1) CmbFilter.SelectedIndex = 0;
        Reload(id);
        var r = _rows.FirstOrDefault(x => x.Job.Id == id);
        if (r != null && (_job == null || _job.Id != id) && ConfirmLeave()) Open(r.Job);
    }

    // ---------- otvorenie prepisu ----------
    private void Open(TranscriptJob j, bool keepPlayer = false)
    {
        _loading = true;
        try
        {
            _job = j;
            EmptyState.Visibility = Visibility.Collapsed;
            TxtPatient.Text = j.Patient;
            SelectTemplate(j.Template);
            TxtRaw.Text = j.RawText;
            if (!keepPlayer || _player.File == null) { _player.Load(ResolveWav(j)); }
            if (j.IsBusy || j.Result == null)
            {
                Rtb.Document = FlowDocHelper.NewDoc();
                Rtb.IsReadOnly = true;
                EmptyState.Visibility = Visibility.Visible;
                TxtEmpty.Text = j.IsBusy ? $"{j.StatusTitle}… Text sa objaví po dokončení. Nahrávku si zatiaľ môžete vypočuť." : j.Status == TranscriptStatus.Error ? $"Prepis sa nepodaril: {j.Error}\n\n↻ Opakovať spustí prepis znova." : "Prepis zatiaľ nemá text.";
            }
            else
            {
                Rtb.IsReadOnly = j.Status == TranscriptStatus.Done;
                _editingVersion = false;
                var rtf = _ai.Store.RtfPath(j);
                if (File.Exists(rtf) && j.Status is TranscriptStatus.Draft or TranscriptStatus.Done)
                {
                    var doc = FlowDocHelper.NewDoc();
                    using (var fs = File.OpenRead(rtf)) new TextRange(doc.ContentStart, doc.ContentEnd).Load(fs, DataFormats.Rtf);
                    RestoreHeadingTags(doc);
                    Rtb.Document = doc;
                }
                else
                {
                    Rtb.Document = FlowDocHelper.Build(j.Result);
                    FlowDocHelper.MarkChanges(Rtb.Document, j.Result.Changes);
                }
                if (j.Status == TranscriptStatus.Review && !j.History.Any(h => h.Event.StartsWith("Otvorené"))) { j.AddHistory("Otvorené na kontrolu"); _ai.Store.Save(j); }
            }
            RefreshChanges();
            RefreshParts();
            _dirty = false;
            ShowVersionBar();
            ShowState();
            UpdateOutName();
            LoadWaveform();
            UpdateDictLink();
            RightTabs.SelectedIndex = (j.Result?.Changes.Count ?? 0) > 0 ? 0 : RightTabs.SelectedIndex;
        }
        finally { _loading = false; }
    }

    /// <summary>RTF nepamätá Tag nadpisov: obnoví ich podľa veľkosti a hrúbky písma.</summary>
    private static void RestoreHeadingTags(FlowDocument doc)
    {
        foreach (var p in doc.Blocks.OfType<Paragraph>())
        {
            var runs = p.Inlines.OfType<Run>().ToList();
            if (runs.Count == 0) continue;
            double size = runs[0].FontSize; bool bold = runs.All(r => r.FontWeight >= FontWeights.SemiBold);
            if (bold && size >= FlowDocHelper.H1Size - 0.5) p.Tag = FlowDocHelper.H1;
            else if (bold && size >= FlowDocHelper.H2Size - 0.5) p.Tag = FlowDocHelper.H2;
        }
    }

    public string? ResolveWavPublic(TranscriptJob j) => ResolveWav(j);

    private void DictLink_Click(object s, RoutedEventArgs e) { if (_job != null) ShowDictationRequested?.Invoke(_job); }

    private void UpdateDictLink()
    {
        if (_job == null) { RunDictLink.Text = ""; return; }
        var path = File.Exists(_job.WavPath) ? _job.WavPath : null;
        var where = path != null && DescribeLocation != null ? DescribeLocation(path) : (path == null ? "nahrávka sa nenašla" : Path.GetFileName(path));
        RunDictLink.Text = "📁 Diktát: " + where;
    }

    /// <summary>Otvorí kartu so skupinou podľa uzla ✨ Prepisy v strome (Na kontrolu, Rozpracované, Hotové).</summary>
    public void ShowGroup(TranscriptStatus st)
    {
        CmbFilter.SelectedIndex = st == TranscriptStatus.Done ? 1 : 0;
        Reload();
        if (_job != null && _job.Status == st) return;
        var j = _rows.Select(r => r.Job).Where(x => x.Status == st).OrderBy(x => x.CreatedAt).FirstOrDefault();
        if (j != null && ConfirmLeave()) { Open(j); _loading = true; LbJobs.SelectedItem = _rows.FirstOrDefault(r => r.Job.Id == j.Id); _loading = false; }
    }

    /// <summary>Nahrávka mohla byť medzičasom presunutá (Archív, Hotové): nájde ju podľa názvu v priečinkoch.</summary>
    private string? ResolveWav(TranscriptJob j)
    {
        if (File.Exists(j.WavPath)) return j.WavPath;
        var name = Path.GetFileName(j.WavPath);
        var s = _settings();
        foreach (var root in AppSettings.FolderKeys.Select(s.PathOf).Append(s.PathOf("work")).Distinct())
        {
            try
            {
                if (!Directory.Exists(root)) continue;
                var f = Directory.EnumerateFiles(root, name, SearchOption.AllDirectories).FirstOrDefault();
                if (f != null) { j.WavPath = f; _ai.Store.Save(j); return f; }
            }
            catch { }
        }
        return null;
    }

    private void ShowState()
    {
        if (_job == null) { TxtEdState.Text = ""; TxtWords.Text = ""; return; }
        var j = _job;
        TxtEdState.Text = $"{j.StatusTitle}{(_dirty ? " · neuložené zmeny" : "")}{(j.OutputDocx != null ? " · " + Path.GetFileName(j.OutputDocx) : "")}{(j.SentToNis ? " · odovzdané do NIS" : "")}{(j.Error != null && j.Status == TranscriptStatus.Error ? " · " + j.Error : "")}";
        if (j.Result == null) TxtWords.Text = "";
        else
        {
            var plain = FlowDocHelper.PlainText(Rtb.Document, true);
            int chars = plain.Replace("\n", "").Length;
            TxtWords.Text = $"Slov {TextDiff.Words(plain).Count} · Znakov {chars} · NS {chars / 1800.0:0.0}";
        }
        TxtHint.Visibility = j.Result != null && !Rtb.IsReadOnly && FlowDocHelper.PlainText(Rtb.Document).Trim().Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        BtnReAi.IsEnabled = !j.IsBusy && j.RawText.Length > 0 && _ai.Settings.VerifiedClaude;
        bool manual = j.Choice == SttServices.ManualChoice && j.RawText.Length == 0 && j.Status != TranscriptStatus.Done;
        bool aiOn = _ai.Settings.AnyAvailable;
        BtnAiNow.Visibility = manual && aiOn ? Visibility.Visible : Visibility.Collapsed;
        BtnReAi.Visibility = !manual && _ai.Settings.VerifiedClaude ? Visibility.Visible : Visibility.Collapsed;
        // karta Opravy AI sa ukaze, len ak je AI nastavena alebo prepis uz ma opravy z AI
        bool hasChanges = (j.Result?.Changes.Count ?? 0) > 0;
        TabChanges.Visibility = aiOn || hasChanges ? Visibility.Visible : Visibility.Collapsed;
        if (TabChanges.Visibility != Visibility.Visible && RightTabs.SelectedItem == TabChanges) RightTabs.SelectedIndex = 1;
    }

    // ---------- sablony ----------
    public void ReloadTemplates()
    {
        var cur = CmbTemplate.SelectedItem as string;
        CmbTemplate.Items.Clear();
        foreach (var t in _ai.Templates.Data.Templates) CmbTemplate.Items.Add(t.Name);
        CmbModality.Items.Clear();
        CmbModality.Items.Add("Všetky");
        foreach (var m in _ai.Templates.Data.NormalFindings.Select(n => n.Modality).Distinct()) CmbModality.Items.Add(m);
        CmbModality.SelectedIndex = 0;
        if (cur != null) SelectTemplate(cur);
    }

    private void SelectTemplate(string name)
    {
        bool was = _loading; _loading = true;
        CmbTemplate.SelectedItem = CmbTemplate.Items.Contains(name) ? name : null;
        _loading = was;
    }

    private void CmbTemplate_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (_loading || _job == null || CmbTemplate.SelectedItem is not string t) return;
        _job.Template = t;
        if (IsTransient) return;
        SaveJob();
        Msg("Šablóna zmenená. Text rozdelíte podľa nej cez ✨ Opraviť znova cez AI.");
    }

    private void TxtPatient_TextChanged(object s, TextChangedEventArgs e) => UpdateOutName();

    /// <summary>Živý náhľad názvu výsledného súboru a upozornenie na kolíziu (ako Via.Scripta).</summary>
    private void UpdateOutName()
    {
        if (_job == null || _ai == null) { TxtOutName.Text = ""; return; }
        if (_job.Status == TranscriptStatus.Done && _job.OutputDocx != null && !_editingVersion)
        {
            TxtOutName.Text = "Uložené: " + Path.GetFileName(_job.OutputDocx); TxtOutName.Foreground = (Brush)FindResource("Ok"); return;
        }
        if (_editingVersion && _job.OutputDocx != null)
        {
            TxtOutName.Text = "→ " + Path.GetFileName(TranscriptStore.NextVersionPath(_job.OutputDocx)) + " (nová verzia)"; TxtOutName.Foreground = (Brush)FindResource("Accent"); return;
        }
        var (name, exists) = _ai.Store.PreviewName(TxtPatient.Text, Path.GetFileNameWithoutExtension(_job.DictationFile));
        TxtOutName.Text = exists ? $"→ {name} existuje: uloží sa s dátumom, pôvodný sa neprepíše" : "→ " + name;
        TxtOutName.Foreground = exists ? (Brush)FindResource("Accent") : (Brush)FindResource("Mut");
        TxtOutName.ToolTip = TxtOutName.Text;
    }

    private void TxtPatient_LostFocus(object s, RoutedEventArgs e)
    {
        if (_job == null || _job.Patient == TxtPatient.Text.Trim()) return;
        _job.Patient = TxtPatient.Text.Trim();
        if (IsTransient) { _dirty = true; ShowState(); return; }
        SaveJob(); RefreshRows(_job.Id);
    }

    // ---------- opravy AI ----------
    private void RefreshChanges()
    {
        var ch = _job?.Result?.Changes ?? new List<AiChange>();
        LbChanges.ItemsSource = ch.Select(c => new ChangeRow { Change = c }).ToList();
        int pending = ch.Count(c => c.Accepted == null);
        TabChanges.Header = pending > 0 ? $"Opravy AI ({pending})" : "Opravy AI";
        TxtNoChanges.Text = ch.Count == 0 ? (_job?.Result == null ? "" : "AI nenavrhla žiadne opravy (alebo prepis bol bez opravy AI).")
            : "Zmeny od AI sú v texte zvýraznené. Každú môžete prijať alebo zamietnuť (vráti pôvodný tvar).";
    }

    private void LbChanges_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (LbChanges.SelectedItem is not ChangeRow r) return;
        var range = FlowDocHelper.Find(Rtb.Document, r.Change.Accepted == false ? r.Change.Original : r.Change.Corrected);
        if (range != null) { Rtb.Selection.Select(range.Start, range.End); range.Start.Paragraph?.BringIntoView(); }
    }

    private void Decide(AiChange c, bool accept)
    {
        if (_job == null || c.Accepted != null || Rtb.IsReadOnly) return;
        var range = FlowDocHelper.Find(Rtb.Document, c.Corrected.Trim());
        if (accept) range?.ApplyPropertyValue(TextElement.BackgroundProperty, null);
        else if (range != null)
        {
            range.Text = c.Original;
            range.ApplyPropertyValue(TextElement.BackgroundProperty, null);
        }
        c.Accepted = accept;
        _dirty = true;
    }

    private void AcceptOne_Click(object s, RoutedEventArgs e) { if ((s as Button)?.Tag is ChangeRow r) { Decide(r.Change, true); AfterDecide(); } }
    private void RejectOne_Click(object s, RoutedEventArgs e) { if ((s as Button)?.Tag is ChangeRow r) { Decide(r.Change, false); AfterDecide(); } }
    private void AcceptAll_Click(object s, RoutedEventArgs e) { foreach (var c in _job?.Result?.Changes ?? new()) Decide(c, true); AfterDecide(); }
    private void RejectAll_Click(object s, RoutedEventArgs e)
    {
        if (MessageBox.Show(Window.GetWindow(this), "Zamietnuť všetky opravy AI a vrátiť pôvodné tvary?", "Opravy AI", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        foreach (var c in _job?.Result?.Changes ?? new()) Decide(c, false);
        AfterDecide();
    }

    private void AfterDecide() { if (_job != null) SaveJob(); RefreshChanges(); RefreshRows(_job?.Id); ShowState(); }

    // ---------- casti a normalne nalezy ----------
    private void RefreshParts()
    {
        LbParts.ItemsSource = FlowDocHelper.Parts(Rtb.Document).Select(p => new ListBoxItem
        {
            Content = string.IsNullOrEmpty(p.Title) ? "(text bez nadpisu)" : p.Title + (p.Text.Length == 0 ? "  · prázdne" : ""),
            Tag = p.Heading
        }).ToList();
    }

    private void LbParts_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (LbParts.SelectedItem is ListBoxItem { Tag: Paragraph p })
        {
            p.BringIntoView();
            var next = p.NextBlock as Paragraph;
            Rtb.CaretPosition = (next ?? p).ContentEnd;
            Rtb.Focus();
        }
    }

    private void CmbModality_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (_ai == null) return;
        var m = CmbModality.SelectedItem as string;
        LbNf.ItemsSource = _ai.Templates.Data.NormalFindings.Where(n => m == null || m == "Všetky" || n.Modality == m).ToList();
    }

    private void LbNf_SelectionChanged(object s, SelectionChangedEventArgs e) => TxtNfPreview.Text = (LbNf.SelectedItem as NormalFinding)?.Text ?? "";
    private void LbNf_MouseDoubleClick(object s, MouseButtonEventArgs e) => InsertNf_Click(s, e);

    private void InsertNf_Click(object s, RoutedEventArgs e)
    {
        if (LbNf.SelectedItem is not NormalFinding nf) { Msg("Vyberte normálny nález."); return; }
        if (_job == null || Rtb.IsReadOnly) { Msg("Najprv otvorte prepis na kontrolu."); return; }
        var start = Rtb.Selection.Start.GetPositionAtOffset(0, LogicalDirection.Backward) ?? Rtb.Selection.Start;
        if (!Rtb.Selection.IsEmpty) Rtb.Selection.Text = nf.Text;
        else Rtb.CaretPosition.InsertTextInRun(nf.Text);
        if (!FlowDocHelper.SelectNextField(Rtb, start)) Rtb.Focus();
        _dirty = true;
        Msg("Normálny nález vložený" + (NormalFinding.Fields(nf.Text).Any() ? ": Tab skočí na ďalšie [pole]." : "."));
    }

    // ---------- editor ----------
    private void Rtb_TextChanged(object s, TextChangedEventArgs e)
    {
        if (_loading || _job == null) return;
        _dirty = true;
        _partsTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Background, (_, _) => { _partsTimer!.Stop(); RefreshParts(); ShowState(); }, Dispatcher);
        _partsTimer.Stop(); _partsTimer.Start();
    }
    private DispatcherTimer? _partsTimer;

    private void Rtb_SelectionChanged(object s, RoutedEventArgs e)
    {
        if (_loading) return;
        bool was = _loading; _loading = true;
        try
        {
            var p = Rtb.Selection.Start.Paragraph;
            CmbPara.SelectedIndex = p?.Tag as string == FlowDocHelper.H1 ? 1 : p?.Tag as string == FlowDocHelper.H2 ? 2 : 0;
            var ff = Rtb.Selection.GetPropertyValue(TextElement.FontFamilyProperty) as FontFamily;
            CmbFont.SelectedItem = ff?.Source;
            var fs = Rtb.Selection.GetPropertyValue(TextElement.FontSizeProperty);
            CmbSize.SelectedItem = fs is double d ? (int?)(int)Math.Round(d * 0.75) : null;
        }
        finally { _loading = was; }
    }

    private void Rtb_PreviewKeyDown(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None)
        {
            var from = Rtb.Selection.IsEmpty ? Rtb.CaretPosition : Rtb.Selection.End;
            if (FlowDocHelper.SelectNextField(Rtb, from)) e.Handled = true;
        }
    }

    /// <summary>Rýchly blok: ";skratka" + medzera vloží normálny nález (ako ;sub vo Via.Scripta).</summary>
    private void Rtb_PreviewTextInput(object s, TextCompositionEventArgs e)
    {
        if (e.Text != " " || Rtb.IsReadOnly || _ai == null || !Rtb.Selection.IsEmpty) return;
        var caret = Rtb.CaretPosition;
        var before = caret.GetTextInRun(LogicalDirection.Backward);
        int i = before.LastIndexOfAny(new[] { ' ', '\t', '\u00A0' });
        var token = before[(i + 1)..];
        if (!token.StartsWith(";") || token.Length < 2) return;
        var nf = _ai.Templates.Data.FindShortcut(token);
        if (nf == null) return;
        var start = caret.GetPositionAtOffset(-token.Length);
        if (start == null) return;
        var anchor = start.GetPositionAtOffset(0, LogicalDirection.Backward) ?? start;
        new TextRange(start, caret).Text = nf.Text;
        e.Handled = true; _dirty = true;
        if (!FlowDocHelper.SelectNextField(Rtb, anchor)) { Rtb.CaretPosition = Rtb.Selection.End; }
        Msg($"Vložený normálny nález: {nf.Name}" + (NormalFinding.Fields(nf.Text).Any() ? " · Tab = ďalšie [pole]" : ""));
    }

    private void Rtb_PreviewMouseWheel(object s, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        SldZoom.Value = Math.Clamp(SldZoom.Value + (e.Delta > 0 ? 10 : -10), SldZoom.Minimum, SldZoom.Maximum);
        e.Handled = true;
    }

    private void View_PreviewKeyDown(object s, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && (e.Key is Key.OemPlus or Key.Add)) { SldZoom.Value = Math.Min(SldZoom.Maximum, SldZoom.Value + 10); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Control && (e.Key is Key.OemMinus or Key.Subtract)) { SldZoom.Value = Math.Max(SldZoom.Minimum, SldZoom.Value - 10); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Control && (e.Key is Key.D0 or Key.NumPad0)) { SldZoom.Value = 100; e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Enter) { DoneAndNext(); e.Handled = true; }
        else if (e.Key == Key.H && Keyboard.Modifiers == ModifierKeys.Control) { Find_Click(s, e); e.Handled = true; }
        else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) { BtnSaveDraft_Click(s, e); e.Handled = true; }
        else if (e.Key == Key.Escape && FindBar.Visibility == Visibility.Visible) { FindBar.Visibility = Visibility.Collapsed; e.Handled = true; }
    }

    private void Exec(RoutedUICommand c) { c.Execute(null, Rtb); Rtb.Focus(); }
    private void Undo_Click(object s, RoutedEventArgs e) => Exec(ApplicationCommands.Undo);
    private void Redo_Click(object s, RoutedEventArgs e) => Exec(ApplicationCommands.Redo);
    private void Bold_Click(object s, RoutedEventArgs e) => Exec(EditingCommands.ToggleBold);
    private void Italic_Click(object s, RoutedEventArgs e) => Exec(EditingCommands.ToggleItalic);
    private void Underline_Click(object s, RoutedEventArgs e) => Exec(EditingCommands.ToggleUnderline);
    private void AlignLeft_Click(object s, RoutedEventArgs e) => Exec(EditingCommands.AlignLeft);
    private void AlignCenter_Click(object s, RoutedEventArgs e) => Exec(EditingCommands.AlignCenter);
    private void AlignRight_Click(object s, RoutedEventArgs e) => Exec(EditingCommands.AlignRight);
    private void AlignJustify_Click(object s, RoutedEventArgs e) => Exec(EditingCommands.AlignJustify);
    private void Bullets_Click(object s, RoutedEventArgs e) => Exec(EditingCommands.ToggleBullets);
    private void Numbering_Click(object s, RoutedEventArgs e) => Exec(EditingCommands.ToggleNumbering);
    private void Indent_Click(object s, RoutedEventArgs e) => Exec(EditingCommands.IncreaseIndentation);
    private void Outdent_Click(object s, RoutedEventArgs e) => Exec(EditingCommands.DecreaseIndentation);

    private void Strike_Click(object s, RoutedEventArgs e)
    {
        var cur = Rtb.Selection.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
        bool on = cur != null && cur.Any(d => d.Location == TextDecorationLocation.Strikethrough);
        Rtb.Selection.ApplyPropertyValue(Inline.TextDecorationsProperty, on ? new TextDecorationCollection() : TextDecorations.Strikethrough);
        Rtb.Focus();
    }

    private void Baseline(BaselineAlignment b)
    {
        var cur = Rtb.Selection.GetPropertyValue(Inline.BaselineAlignmentProperty);
        bool off = cur is BaselineAlignment c && c == b;
        Rtb.Selection.ApplyPropertyValue(Inline.BaselineAlignmentProperty, off ? BaselineAlignment.Baseline : b);
        Rtb.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, off ? FlowDocHelper.BodySize : FlowDocHelper.BodySize * 0.75);
        Rtb.Focus();
    }
    private void Sup_Click(object s, RoutedEventArgs e) => Baseline(BaselineAlignment.Superscript);
    private void Sub_Click(object s, RoutedEventArgs e) => Baseline(BaselineAlignment.Subscript);

    private void PopMenu(Button b, IEnumerable<(string Header, Action Act)> items)
    {
        var m = new ContextMenu { PlacementTarget = b, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var (h, a) in items) { var mi = new MenuItem { Header = h }; mi.Click += (_, _) => { a(); Rtb.Focus(); }; m.Items.Add(mi); }
        m.IsOpen = true;
    }

    private void Color_Click(object s, RoutedEventArgs e) => PopMenu((Button)s, new (string, Action)[]
    {
        ("Čierna", () => Rtb.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, Brushes.Black)),
        ("Červená", () => Rtb.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, new SolidColorBrush(Color.FromRgb(0xC8, 0x36, 0x2F)))),
        ("Modrá", () => Rtb.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, new SolidColorBrush(Color.FromRgb(0x2F, 0x5D, 0x8A)))),
        ("Zelená", () => Rtb.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, new SolidColorBrush(Color.FromRgb(0x2F, 0x6B, 0x4F)))),
        ("Sivá", () => Rtb.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, new SolidColorBrush(Color.FromRgb(0x5F, 0x6F, 0x7C)))),
    });

    private void Highlight_Click(object s, RoutedEventArgs e) => PopMenu((Button)s, new (string, Action)[]
    {
        ("Žltá", () => Rtb.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, Brushes.Yellow)),
        ("Zelená", () => Rtb.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, Brushes.LightGreen)),
        ("Bez zvýraznenia", () => Rtb.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, null)),
    });

    private void Symbols_Click(object s, RoutedEventArgs e) =>
        PopMenu((Button)s, new[] { "°", "±", "×", "µm", "mm²", "cm³", "≤", "≥", "→", "½", "‰", "Ø", "α", "β", "Δ" }
            .Select(sym => (sym, (Action)(() => { if (Rtb.Selection.IsEmpty) Rtb.CaretPosition.InsertTextInRun(sym); else Rtb.Selection.Text = sym; }))));

    private void ClearFormat_Click(object s, RoutedEventArgs e) { Rtb.Selection.ClearAllProperties(); Rtb.Focus(); }

    private void CmbPara_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (_loading || Rtb == null) return;
        var start = Rtb.Selection.Start.Paragraph; var end = Rtb.Selection.End.Paragraph;
        foreach (var p in FlowDocHelper.Paragraphs(Rtb.Document).SkipWhile(p => p != start))
        {
            FlowDocHelper.MakeHeading(p, CmbPara.SelectedIndex);
            if (p == end || end == null) break;
        }
        _dirty = true; RefreshParts(); Rtb.Focus();
    }

    private void CmbFont_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (_loading || CmbFont.SelectedItem is not string f) return;
        Rtb.Selection.ApplyPropertyValue(TextElement.FontFamilyProperty, new FontFamily(f)); Rtb.Focus();
    }

    private void CmbSize_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (_loading || CmbSize.SelectedItem is not int pt) return;
        Rtb.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, pt / 0.75); Rtb.Focus();
    }

    private void Table_Click(object s, RoutedEventArgs e)
    {
        if (Rtb.IsReadOnly) return;
        var t = new Table { CellSpacing = 0, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(0.5) };
        for (int c = 0; c < 3; c++) t.Columns.Add(new TableColumn());
        var g = new TableRowGroup();
        string[] head = { "Meranie", "Hodnota", "Norma" };
        for (int r = 0; r < 3; r++)
        {
            var row = new TableRow();
            for (int c = 0; c < 3; c++)
                row.Cells.Add(new TableCell(new Paragraph(new Run(r == 0 ? head[c] : "")) { Margin = new Thickness(0) }) { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(0.5), Padding = new Thickness(4, 2, 4, 2), FontWeight = r == 0 ? FontWeights.SemiBold : FontWeights.Normal });
            g.Rows.Add(row);
        }
        t.RowGroups.Add(g);
        var para = Rtb.CaretPosition.Paragraph;
        if (para != null && para.Parent is FlowDocument) Rtb.Document.Blocks.InsertAfter(para, t);
        else Rtb.Document.Blocks.Add(t);
        _dirty = true;
    }

    private void SldZoom_ValueChanged(object s, RoutedPropertyChangedEventArgs<double> e)
    {
        if (Zoom == null) return;
        Zoom.ScaleX = Zoom.ScaleY = e.NewValue / 100.0;
        if (TxtZoom != null) TxtZoom.Text = $"{e.NewValue:0} %";
    }

    // ---------- hladat a nahradit ----------
    private void Find_Click(object s, RoutedEventArgs e)
    {
        FindBar.Visibility = Visibility.Visible;
        if (!Rtb.Selection.IsEmpty && !Rtb.Selection.Text.Contains('\n')) TxtFind.Text = Rtb.Selection.Text;
        TxtFind.Focus(); TxtFind.SelectAll();
    }

    private void FindClose_Click(object s, RoutedEventArgs e) => FindBar.Visibility = Visibility.Collapsed;
    private void TxtFind_KeyDown(object s, KeyEventArgs e) { if (e.Key == Key.Enter) FindNext_Click(s, e); }

    private bool FindNext()
    {
        var r = FlowDocHelper.Find(Rtb.Document, TxtFind.Text, Rtb.Selection.End, StringComparison.CurrentCultureIgnoreCase)
                ?? FlowDocHelper.Find(Rtb.Document, TxtFind.Text, null, StringComparison.CurrentCultureIgnoreCase);
        if (r == null) { TxtFindInfo.Text = "Nenašlo sa."; return false; }
        Rtb.Selection.Select(r.Start, r.End); r.Start.Paragraph?.BringIntoView(); TxtFindInfo.Text = "";
        return true;
    }

    private void FindNext_Click(object s, RoutedEventArgs e) => FindNext();

    private void Replace_Click(object s, RoutedEventArgs e)
    {
        if (Rtb.IsReadOnly) return;
        if (string.Equals(Rtb.Selection.Text, TxtFind.Text, StringComparison.CurrentCultureIgnoreCase) && TxtFind.Text.Length > 0) Rtb.Selection.Text = TxtReplace.Text;
        FindNext();
    }

    private void ReplaceAll_Click(object s, RoutedEventArgs e)
    {
        if (Rtb.IsReadOnly || TxtFind.Text.Length == 0) return;
        int n = 0; TextPointer? from = null;
        while (FlowDocHelper.Find(Rtb.Document, TxtFind.Text, from, StringComparison.CurrentCultureIgnoreCase) is { } r && n < 1000)
        {
            r.Text = TxtReplace.Text; from = r.End; n++;
        }
        TxtFindInfo.Text = $"Nahradené: {n}";
    }

    // ---------- prehravanie ----------
    public void TogglePlay() { EnsurePlayer(); _player.Toggle(); }
    public void Seek(double sec) => _player.Seek(sec);
    public void PausePlayer() => _player.Pause();
    public void StopPlayer() => _player.Stop();

    private void EnsurePlayer()
    {
        _player.BackOnPauseSeconds = _settings().Pedal.BackOnPauseSeconds;
        if (!_player.Loaded && _job != null) _player.Load(ResolveWav(_job));
    }

    /// <summary>Príkaz z pedála alebo klávesov F9/F10/F11 (držanie = hrá, pustenie = pauza a krok späť).</summary>
    public void Pedal(PlayerCommand c)
    {
        EnsurePlayer();
        var step = _settings().Pedal.SeekSeconds;
        switch (c)
        {
            case PlayerCommand.Play: _player.Play(); break;
            case PlayerCommand.Pause: _player.Pause(); break;
            case PlayerCommand.Toggle: _player.Toggle(); break;
            case PlayerCommand.Back: _player.Seek(-step); break;
            case PlayerCommand.Forward: _player.Seek(step); break;
            case PlayerCommand.Done: DoneAndNext(); break;
            case PlayerCommand.SaveDraft: BtnSaveDraft_Click(this, new RoutedEventArgs()); break;
        }
    }

    private void PPlay_Click(object s, RoutedEventArgs e) => TogglePlay();
    private void PRew_Click(object s, RoutedEventArgs e) { EnsurePlayer(); _player.Seek(-_settings().Pedal.SeekSeconds); }
    private void PFw_Click(object s, RoutedEventArgs e) { EnsurePlayer(); _player.Seek(_settings().Pedal.SeekSeconds); }
    private void PStart_Click(object s, RoutedEventArgs e) => _player.SeekTo(0);
    private void PSpeed1_Click(object s, RoutedEventArgs e) => CmbPSpeed.SelectedIndex = 1;

    private void CmbPSpeed_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (CmbPSpeed.SelectedItem is ComboBoxItem ci && double.TryParse(ci.Tag?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) _player.SetSpeed(v);
    }

    private static string Fmt(TimeSpan t) => $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";

    private void UpdatePlayerUi()
    {
        BtnPPlay.Content = _player.Playing ? "❚❚" : "▶";
        TxtPTime.Text = $"{Fmt(_player.Position)} / {Fmt(_player.Length)}";
        TxtPState.Text = _player.Playing ? "Prehráva" : !_player.Loaded ? "" : _player.LastBack > 0.05 ? $"Pauza (−{_player.LastBack:0.#} s)" : "Pauza";
        double w = WaveHost.ActualWidth, len = _player.Length.TotalSeconds;
        double x = len > 0 ? Math.Clamp(_player.Position.TotalSeconds / len, 0, 1) * w : 0;
        WaveCursor.Margin = new Thickness(Math.Max(0, x - 1), 0, 0, 0);
        WavePlayed.Width = x;
    }

    // ---------- waveform ----------
    private float[]? _peaks;

    private void LoadWaveform()
    {
        _peaks = null; WaveCanvas.Children.Clear();
        var path = _player.File;
        if (path == null) return;
        Task.Run(() => Waveform.Peaks(path, 600)).ContinueWith(t =>
        {
            if (t.IsCompletedSuccessfully && _player.File == path) Dispatcher.BeginInvoke(() => { _peaks = t.Result; DrawWaveform(); });
        });
    }

    private void Wave_SizeChanged(object s, SizeChangedEventArgs e) { DrawWaveform(); UpdatePlayerUi(); }

    private void DrawWaveform()
    {
        WaveCanvas.Children.Clear();
        if (_peaks == null || _peaks.Length == 0 || WaveHost.ActualWidth < 10) return;
        double w = WaveHost.ActualWidth, h = WaveHost.ActualHeight, mid = h / 2;
        int bars = Math.Max(1, (int)(w / 3));
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            for (int i = 0; i < bars; i++)
            {
                int a = i * _peaks.Length / bars, b = Math.Max(a + 1, (i + 1) * _peaks.Length / bars);
                float p = 0; for (int k = a; k < b && k < _peaks.Length; k++) p = Math.Max(p, _peaks[k]);
                double bh = Math.Max(1, p * (h - 4));
                double x = i * 3 + 1;
                g.BeginFigure(new Point(x, mid - bh / 2), true, true);
                g.LineTo(new Point(x + 2, mid - bh / 2), false, false);
                g.LineTo(new Point(x + 2, mid + bh / 2), false, false);
                g.LineTo(new Point(x, mid + bh / 2), false, false);
            }
        }
        geo.Freeze();
        WaveCanvas.Children.Add(new System.Windows.Shapes.Path { Data = geo, Fill = new SolidColorBrush(Color.FromRgb(0x8F, 0xB5, 0xC2)) });
    }

    private void Wave_MouseDown(object s, MouseButtonEventArgs e)
    {
        EnsurePlayer();
        if (!_player.Loaded || WaveHost.ActualWidth <= 0) return;
        _player.SeekTo(e.GetPosition(WaveHost).X / WaveHost.ActualWidth * _player.Length.TotalSeconds);
    }

    // ---------- ulozenie, export, hotove ----------
    private void SaveRtf(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var fs = File.Create(path);
        new TextRange(Rtb.Document.ContentStart, Rtb.Document.ContentEnd).Save(fs, DataFormats.Rtf);
    }

    private void SaveDraft()
    {
        if (_job == null || _job.Result == null) return;
        SaveRtf(_ai.Store.RtfPath(_job));
        if (_job.Status != TranscriptStatus.Done) _job.Status = TranscriptStatus.Draft;
        _job.AddHistory("Uložené rozpracované");
        SaveJob();
        _dirty = false; RefreshRows(_job.Id); ShowState();
    }

    private void BtnSaveDraft_Click(object s, RoutedEventArgs e)
    {
        if (_job?.Result == null) { Msg("Nie je otvorený prepis s textom."); return; }
        SaveDraft(); Msg($"Uložené rozpracované: {_job.Title} (03_Rozpracovane)");
    }

    private void BtnExport_Click(object s, RoutedEventArgs e)
    {
        if (BtnExport.ContextMenu is { } m) { m.PlacementTarget = BtnExport; m.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; m.IsOpen = true; }
    }

    private void ExportDocx_Click(object s, RoutedEventArgs e)
    {
        if (_job?.Result == null) return;
        var d = new Microsoft.Win32.SaveFileDialog { Filter = "Word (*.docx)|*.docx", FileName = TranscriptStore.FileNameFor(_job.Patient, Path.GetFileNameWithoutExtension(_job.DictationFile)) + ".docx" };
        if (d.ShowDialog(Window.GetWindow(this)) != true) return;
        try { DocxWriter.Write(d.FileName, FlowDocHelper.ToDocx(Rtb.Document), _job.Title); Msg("Uložené: " + d.FileName); }
        catch (Exception ex) { MessageBox.Show(Window.GetWindow(this), ex.Message, "Export"); }
    }

    private void ExportRtf_Click(object s, RoutedEventArgs e)
    {
        if (_job?.Result == null) return;
        var d = new Microsoft.Win32.SaveFileDialog { Filter = "RTF (*.rtf)|*.rtf", FileName = TranscriptStore.FileNameFor(_job.Patient, Path.GetFileNameWithoutExtension(_job.DictationFile)) + ".rtf" };
        if (d.ShowDialog(Window.GetWindow(this)) != true) return;
        try { SaveRtf(d.FileName); Msg("Uložené: " + d.FileName); }
        catch (Exception ex) { MessageBox.Show(Window.GetWindow(this), ex.Message, "Export"); }
    }

    private void CopyAll_Click(object s, RoutedEventArgs e)
    {
        var r = new TextRange(Rtb.Document.ContentStart, Rtb.Document.ContentEnd);
        var data = new DataObject();
        using (var ms = new MemoryStream()) { r.Save(ms, DataFormats.Rtf); data.SetData(DataFormats.Rtf, System.Text.Encoding.UTF8.GetString(ms.ToArray())); }
        data.SetText(FlowDocHelper.PlainText(Rtb.Document));
        Clipboard.SetDataObject(data, true);
        Msg("Text skopírovaný do schránky.");
    }

    private void BtnDone_Click(object s, RoutedEventArgs e) => SaveDone();

    /// <summary>Ctrl+Enter: Hotové a otvoriť ďalší prepis na kontrolu (bez myši).</summary>
    private void DoneAndNext()
    {
        var cur = _job?.Id;
        if (_job == null || (_job.Status == TranscriptStatus.Done && !_editingVersion)) { OpenNext(cur); return; }
        if (!SaveDone()) return;
        OpenNext(cur);
    }

    private void OpenNext(string? afterId)
    {
        var next = _rows.Select(r => r.Job)
            .Where(j => j.Id != afterId && j.Status is TranscriptStatus.Review or TranscriptStatus.Draft)
            .OrderBy(j => new JobRow { Job = j }.GroupOrder).ThenBy(j => j.CreatedAt).FirstOrDefault();
        if (next == null) { Msg("Ďalší prepis na kontrolu nie je."); return; }
        Open(next);
        _loading = true; LbJobs.SelectedItem = _rows.FirstOrDefault(r => r.Job.Id == next.Id); _loading = false;
        Msg($"Otvorený ďalší prepis: {next.Title}");
    }

    private bool _editingVersion;

    private void ShowVersionBar()
    {
        bool done = _job?.Status == TranscriptStatus.Done && _job.Result != null;
        VersionBar.Visibility = done ? Visibility.Visible : Visibility.Collapsed;
        if (!done) return;
        TxtVersionBar.Text = _editingVersion
            ? "Oprava uloženého prepisu: uloží sa ako nová verzia " + Path.GetFileName(TranscriptStore.NextVersionPath(_job!.OutputDocx ?? "x.docx")) + ", pôvodný súbor ostane."
            : "Hotový prepis (len na čítanie)" + (_job!.OutputDocx != null ? ": " + Path.GetFileName(_job.OutputDocx) : "") + ".";
        BtnVersion.Content = _editingVersion ? "✕ Zrušiť opravu" : "✎ Upraviť ako novú verziu";
    }

    private void BtnVersion_Click(object s, RoutedEventArgs e)
    {
        if (_job == null) return;
        if (_editingVersion)
        {
            if (_dirty && MessageBox.Show(Window.GetWindow(this), "Zahodiť úpravy?", "Oprava prepisu", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            _dirty = false; Open(_job, keepPlayer: true); return;
        }
        _editingVersion = true; Rtb.IsReadOnly = false;
        ShowVersionBar(); UpdateOutName(); ShowState(); Rtb.Focus();
    }

    private bool SaveDone()
    {
        if (_job?.Result == null) { Msg("Nie je otvorený prepis s textom."); return false; }
        if (_job.Status == TranscriptStatus.Done && !_editingVersion) { Msg("Prepis je hotový. Na úpravu: ✎ Upraviť ako novú verziu."); return false; }
        int pending = _job.PendingChanges;
        if (pending > 0 && MessageBox.Show(Window.GetWindow(this), $"Nerozhodnuté opravy AI ({pending}) sa považujú za prijaté. Pokračovať?", "Hotové", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return false;
        if (string.IsNullOrWhiteSpace(TxtPatient.Text) && MessageBox.Show(Window.GetWindow(this), "Nie je zadané meno pacienta: súbor sa pomenuje podľa diktátu. Pokračovať?", "Hotové", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) { TxtPatient.Focus(); return false; }
        if (FlowDocHelper.PlainText(Rtb.Document).Trim().Length == 0) { Msg("Text je prázdny."); return false; }
        _job.Patient = TxtPatient.Text.Trim();
        foreach (var c in _job.Result.Changes.Where(c => c.Accepted == null)) Decide(c, true);
        try
        {
            bool newVersion = _editingVersion && _job.OutputDocx != null;
            var path = newVersion ? TranscriptStore.NextVersionPath(_job.OutputDocx!) : _ai.Store.OutputPathFor(_job);
            DocxWriter.Write(path, FlowDocHelper.ToDocx(Rtb.Document), _job.Title);
            SaveRtf(_ai.Store.RtfPath(_job));
            // samoučenie: čo lekár zmenil po AI
            int learned = 0;
            if (_job.AiText.Length > 0 && !newVersion)
            {
                learned = _ai.Templates.Data.Learn(_job.AiText, FlowDocHelper.PlainText(Rtb.Document, false), _job.Author);
                if (learned > 0) _ai.Templates.Save();
            }
            _job.OutputDocx = path; _job.Status = TranscriptStatus.Done;
            _job.AddHistory(newVersion ? "Nová verzia" : "Hotové", Path.GetFileName(path));
            SaveJob();
            _dirty = false; _editingVersion = false;
            Rtb.IsReadOnly = true;
            RefreshRows(_job.Id); RefreshChanges(); ShowVersionBar(); ShowState(); UpdateOutName();
            if (!newVersion) TranscriptDone?.Invoke(_job);
            UpdateDictLink();
            var sug = _ai.Templates.Data.Suggestions().Count;
            Msg($"✓ Hotové: {Path.GetFileName(path)} (02_Hotove_Prepisy)" + (sug > 0 ? $" · návrhy do slovníka: {sug} (Nastavenia → Šablóny a slovník)" : ""));
        }
        catch (Exception ex) { MessageBox.Show(Window.GetWindow(this), "Uloženie sa nepodarilo: " + ex.Message, "Hotové", MessageBoxButton.OK, MessageBoxImage.Warning); return false; }
        return true;
    }

    private void BtnReAi_Click(object s, RoutedEventArgs e)
    {
        if (_job == null || _job.RawText.Length == 0) return;
        if (_dirty && MessageBox.Show(Window.GetWindow(this), "Úpravy v texte sa nahradia novou opravou AI. Pokračovať?", "Opraviť znova cez AI", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        _dirty = false;
        try { File.Delete(_ai.Store.RtfPath(_job)); } catch { }
        if (CmbTemplate.SelectedItem is string t) _job.Template = t;
        _job.Patient = TxtPatient.Text.Trim();
        if (!_job.Choice.EndsWith("+claude")) _job.Choice = (_job.Live ? "azure" : _job.Choice) + "+claude";
        _ai.EnqueueCorrection(_job);
        Open(_job, keepPlayer: true);
    }

    /// <summary>✨ Prepísať cez AI ▾: ponuka spôsobov prepisu (služby AI aj ručný prepis); predvolená je voľba z pásu AI.</summary>
    private void BtnAiNow_Click(object s, RoutedEventArgs e)
    {
        if (_job == null) return;
        var m = new ContextMenu { PlacementTarget = BtnAiNow, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        m.Items.Add(new MenuItem { Header = "Spôsob prepisu", IsEnabled = false, FontWeight = FontWeights.SemiBold });
        var avail = _ai.Settings.AvailableChoices();
        var def = _ai.Settings.EffectiveChoice();
        foreach (var c in AiSettings.AllChoices(false))
        {
            bool ok = avail.Contains(c);
            var mi = new MenuItem
            {
                Header = SttServices.ChoiceTitle(c) + (ok ? "" : "  (nenastavené)"),
                IsEnabled = ok, IsCheckable = false, IsChecked = c == def,
                FontWeight = c == def ? FontWeights.SemiBold : FontWeights.Normal,
                ToolTip = ok ? (c.EndsWith("+claude") ? "Prepis a oprava textu cez Claude (podľa šablóny a slovníka)" : "Len prepis reči na text, bez opravy") : "Službu nastavíte v Nastavenia → AI"
            };
            var choice = c;
            mi.Click += (_, _) => StartAi(choice);
            m.Items.Add(mi);
        }
        m.Items.Add(new Separator());
        var manual = new MenuItem { Header = "✎ Ručne: píšem podľa nahrávky (pedál, F9–F11)" };
        manual.Click += (_, _) => { Rtb.Focus(); Msg("Ručný prepis: F10 prehrá, pedál alebo F9–F11 ovládajú prehrávanie. Ctrl+S uloží rozpracované."); };
        m.Items.Add(manual);
        if (avail.Count == 0) Msg("Nie je overená žiadna služba AI (Nastavenia → AI). Diktát môžete prepísať ručne.");
        m.IsOpen = true;
    }

    /// <summary>Pošle diktát (prepis bez textu AI) na prepis zvoleným spôsobom.</summary>
    private void StartAi(string choice)
    {
        if (_job == null) return;
        if (_dirty && FlowDocHelper.PlainText(Rtb.Document).Trim().Length > 0
            && MessageBox.Show(Window.GetWindow(this), "Napísaný text sa nahradí prepisom z AI. Pokračovať?", "Prepísať cez AI", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        _dirty = false;
        try { File.Delete(_ai.Store.RtfPath(_job)); } catch { }
        if (CmbTemplate.SelectedItem is string t) _job.Template = t;
        _job.Patient = TxtPatient.Text.Trim();
        _job.Choice = choice; _job.Result = null; _job.Status = TranscriptStatus.Waiting;
        _job.AddHistory("Prepis cez AI", SttServices.ChoiceTitle(choice));
        if (!_all.Any(x => x.Id == _job.Id)) _all.Insert(0, _job);
        _ai.Enqueue(_job);
        Open(_job, keepPlayer: true);
        RefreshRows(_job.Id);
        Msg($"✨ Prepis spustený: {SttServices.ChoiceTitle(choice)}. Text sa objaví po dokončení.");
    }

    private void BtnRetry_Click(object s, RoutedEventArgs e)
    {
        if (LbJobs.SelectedItem is not JobRow r) return;
        if (r.Pending != null) { Msg("Diktát čaká na prepis: píšte text, alebo ho prepíšte tlačidlom ✨ Prepísať cez AI."); return; }
        var j = r.Job;
        if (j.IsBusy) { Msg("Prepis práve beží."); return; }
        if (j.Status is not (TranscriptStatus.Error or TranscriptStatus.Paused)) { Msg("Opakovať sa dá prepis s chybou alebo prerušený."); return; }
        j.Error = null; j.Status = TranscriptStatus.Waiting; j.AddHistory("Opakovanie");
        if (j.RawText.Length > 0 && j.Choice.EndsWith("+claude")) _ai.EnqueueCorrection(j); else _ai.Enqueue(j);
    }

    private void LbJobs_KeyDown(object s, KeyEventArgs e) { if (e.Key == Key.Delete) { BtnDeleteJob_Click(s, e); e.Handled = true; } }

    /// <summary>Zmazanie prepisu: vždy potvrdenie s predvoleným Nie; hotový Word ide do Koša Windows, nahrávka ostáva.</summary>
    private void BtnDeleteJob_Click(object s, RoutedEventArgs e)
    {
        if (LbJobs.SelectedItem is not JobRow r) return;
        if (r.Pending != null) { Msg("Diktát v Na prepis zatiaľ nemá prepis. Diktát zmažete alebo presuniete v karte Diktovanie."); return; }
        if (r.Job.IsBusy) { Msg("Prepis práve beží."); return; }
        var docx = r.Job.OutputDocx != null && File.Exists(r.Job.OutputDocx) ? r.Job.OutputDocx : null;
        var text = $"Naozaj chcete zmazať prepis {r.Job.Title}?" + (docx != null ? $"\n\nWord {Path.GetFileName(docx)} sa presunie do Koša Windows." : "") + "\nNahrávka diktátu zostáva.";
        if (MessageBox.Show(Window.GetWindow(this), text, "Zmazať prepis", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (docx != null && !RecycleBin.Send(docx)) { Msg("Word sa nepodarilo presunúť do Koša."); return; }
        _ai.Store.Delete(r.Job);
        if (_job?.Id == r.Job.Id) { _job = null; _dirty = false; _player.Stop(); Rtb.Document = FlowDocHelper.NewDoc(); EmptyState.Visibility = Visibility.Visible; VersionBar.Visibility = Visibility.Collapsed; ShowState(); }
        Reload();
        Msg($"Prepis zmazaný: {r.Job.Title}" + (docx != null ? " (Word v Koši)" : ""));
    }

    private void BtnNis_Click(object s, RoutedEventArgs e)
    {
        if (_job?.Result == null) { Msg("Nie je otvorený prepis s textom."); return; }
        var parts = FlowDocHelper.Parts(Rtb.Document).Where(p => p.Text.Length > 0 || p.Title.Length > 0).Select(p => (p.Title, p.Text)).ToList();
        if (parts.Count == 0) { Msg("Text je prázdny."); return; }
        _player.Pause();
        if (NisHandover?.Invoke(_job, parts) == true)
        {
            _job.SentToNis = true; _job.AddHistory("Odovzdané do NIS"); SaveJob();
            RefreshRows(_job.Id); ShowState();
        }
    }
}
