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
using ViaVerba.Models;
using ViaVerba.Services;

namespace ViaVerba;

/// <summary>Riadok fronty prepisov.</summary>
public class JobRow
{
    public TranscriptJob Job { get; init; } = null!;
    public string Title => Job.Title;
    public string Sub => $"{Job.Author} · {Job.CreatedAt:dd.MM. HH:mm} · {SttServices.ChoiceTitle(Job.Choice.Replace("live", "azure"))}{(Job.Live ? " (živý)" : "")}";
    public string State => Job.Status == TranscriptStatus.Error || Job.Status == TranscriptStatus.Paused ? $"{Job.StatusTitle}: {Job.Error}" : Job.StatusTitle + (Job.SentToNis ? " · odovzdané do NIS" : "");
    public Brush StateBrush => Job.Status switch
    {
        TranscriptStatus.Error or TranscriptStatus.Paused => new SolidColorBrush(Color.FromRgb(0xC8, 0x36, 0x2F)),
        TranscriptStatus.Review => new SolidColorBrush(Color.FromRgb(0x6B, 0x4F, 0xBB)),
        TranscriptStatus.Done => new SolidColorBrush(Color.FromRgb(0x3D, 0x8A, 0x73)),
        _ => new SolidColorBrush(Color.FromRgb(0x5F, 0x6F, 0x7C))
    };
    public string Badge => Job.IsBusy ? "…" : Job.PendingChanges > 0 ? Job.PendingChanges.ToString() : "";
    public Visibility BadgeVisibility => Badge.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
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
    private bool _loading, _dirty, _seeking;
    private List<TranscriptJob> _all = new();
    public event Action<string>? Message;
    /// <summary>Počet prepisov na kontrolu (pre odznak karty).</summary>
    public event Action<int>? ReviewCountChanged;
    /// <summary>Žiadosť o odovzdanie do NIS (hlavné okno sa zmenší, ukáže sa pruh).</summary>
    public Func<TranscriptJob, List<(string Title, string Text)>, bool>? NisHandover;

    public PrepisView()
    {
        InitializeComponent();
        LbJobs.ItemsSource = _rows;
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
        RefreshRows(selectId ?? _job?.Id);
    }

    private void RefreshRows(string? selectId)
    {
        var f = CmbFilter.SelectedIndex;
        var list = _all.Where(j => f == 2 || (f == 1 ? j.Status == TranscriptStatus.Done : j.Status != TranscriptStatus.Done)).ToList();
        _rows.Clear();
        foreach (var j in list) _rows.Add(new JobRow { Job = j });
        if (selectId != null)
        {
            var r = _rows.FirstOrDefault(x => x.Job.Id == selectId);
            if (r != null) { _loading = true; LbJobs.SelectedItem = r; _loading = false; }
        }
        ReviewCountChanged?.Invoke(_all.Count(j => j.Status == TranscriptStatus.Review));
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
        if (j.Status == TranscriptStatus.Review && !j.History.Any(h => h.Event.StartsWith("Otvorené"))) Msg($"✨ Prepis pripravený na kontrolu: {j.Title}");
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
            ShowState();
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
        TxtWords.Text = j.Result == null ? "" : $"{TextDiff.Words(FlowDocHelper.PlainText(Rtb.Document, false)).Count} slov";
        BtnReAi.IsEnabled = !j.IsBusy && j.RawText.Length > 0 && _ai.Settings.VerifiedClaude;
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
        _job.Template = t; _ai.Store.Save(_job);
        Msg("Šablóna zmenená. Text rozdelíte podľa nej cez ✨ Opraviť znova cez AI.");
    }

    private void TxtPatient_LostFocus(object s, RoutedEventArgs e)
    {
        if (_job == null || _job.Patient == TxtPatient.Text.Trim()) return;
        _job.Patient = TxtPatient.Text.Trim(); _ai.Store.Save(_job); RefreshRows(_job.Id);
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

    private void AfterDecide() { if (_job != null) _ai.Store.Save(_job); RefreshChanges(); RefreshRows(_job?.Id); ShowState(); }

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

    private void View_PreviewKeyDown(object s, KeyEventArgs e)
    {
        if (e.Key == Key.F9) { TogglePlay(); e.Handled = true; }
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
    public void TogglePlay() { if (_player.File == null && _job != null) _player.Load(ResolveWav(_job)); _player.BackOnResume = ChkBack2.IsChecked == true; _player.Toggle(); }
    public void Seek(double sec) => _player.Seek(sec);
    public void PausePlayer() => _player.Pause();
    public void StopPlayer() => _player.Stop();
    private void PPlay_Click(object s, RoutedEventArgs e) => TogglePlay();
    private void PRew_Click(object s, RoutedEventArgs e) => _player.Seek(-3);
    private void PFw_Click(object s, RoutedEventArgs e) => _player.Seek(3);
    private void PStart_Click(object s, RoutedEventArgs e) => _player.SeekTo(0);
    private void SldP_PreviewMouseDown(object s, MouseButtonEventArgs e) => _seeking = true;
    private void SldP_PreviewMouseUp(object s, MouseButtonEventArgs e) { _seeking = false; _player.SeekTo(SldP.Value); }

    private void CmbPSpeed_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (CmbPSpeed.SelectedItem is ComboBoxItem ci && double.TryParse(ci.Tag?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) _player.SetSpeed(v);
    }

    private static string Fmt(TimeSpan t) => $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";

    private void UpdatePlayerUi()
    {
        BtnPPlay.Content = _player.Playing ? "❚❚" : "▶";
        TxtPTime.Text = $"{Fmt(_player.Position)} / {Fmt(_player.Length)}";
        if (!_seeking) { SldP.Maximum = Math.Max(1, _player.Length.TotalSeconds); SldP.Value = _player.Position.TotalSeconds; }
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
        _ai.Store.Save(_job);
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

    private void BtnDone_Click(object s, RoutedEventArgs e)
    {
        if (_job?.Result == null) { Msg("Nie je otvorený prepis s textom."); return; }
        int pending = _job.PendingChanges;
        if (pending > 0 && MessageBox.Show(Window.GetWindow(this), $"Nerozhodnuté opravy AI ({pending}) sa považujú za prijaté. Pokračovať?", "Hotové", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        foreach (var c in _job.Result.Changes.Where(c => c.Accepted == null)) Decide(c, true);
        try
        {
            var path = _ai.Store.OutputPathFor(_job);
            DocxWriter.Write(path, FlowDocHelper.ToDocx(Rtb.Document), _job.Title);
            SaveRtf(_ai.Store.RtfPath(_job));
            // samoučenie: čo lekár zmenil po AI
            int learned = 0;
            if (_job.AiText.Length > 0)
            {
                learned = _ai.Templates.Data.Learn(_job.AiText, FlowDocHelper.PlainText(Rtb.Document, false), _job.Author);
                if (learned > 0) _ai.Templates.Save();
            }
            _job.OutputDocx = path; _job.Status = TranscriptStatus.Done;
            _job.AddHistory("Hotové", Path.GetFileName(path));
            _ai.Store.Save(_job);
            _dirty = false;
            Rtb.IsReadOnly = true;
            RefreshRows(_job.Id); RefreshChanges(); ShowState();
            var sug = _ai.Templates.Data.Suggestions().Count;
            Msg($"✓ Hotové: {Path.GetFileName(path)} (02_Hotove_Prepisy)" + (sug > 0 ? $" · návrhy do slovníka: {sug} (Nastavenia → Šablóny a slovník)" : ""));
        }
        catch (Exception ex) { MessageBox.Show(Window.GetWindow(this), "Uloženie sa nepodarilo: " + ex.Message, "Hotové", MessageBoxButton.OK, MessageBoxImage.Warning); }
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

    private void BtnRetry_Click(object s, RoutedEventArgs e)
    {
        if (LbJobs.SelectedItem is not JobRow r) return;
        var j = r.Job;
        if (j.IsBusy) { Msg("Prepis práve beží."); return; }
        if (j.Status is not (TranscriptStatus.Error or TranscriptStatus.Paused)) { Msg("Opakovať sa dá prepis s chybou alebo prerušený."); return; }
        j.Error = null; j.Status = TranscriptStatus.Waiting; j.AddHistory("Opakovanie");
        if (j.RawText.Length > 0 && j.Choice.EndsWith("+claude")) _ai.EnqueueCorrection(j); else _ai.Enqueue(j);
    }

    private void BtnDeleteJob_Click(object s, RoutedEventArgs e)
    {
        if (LbJobs.SelectedItem is not JobRow r) return;
        if (r.Job.IsBusy) { Msg("Prepis práve beží."); return; }
        if (MessageBox.Show(Window.GetWindow(this), $"Odstrániť prepis {r.Job.Title} zo zoznamu? Nahrávka aj hotový Word zostávajú.", "Prepis", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        _ai.Store.Delete(r.Job);
        if (_job?.Id == r.Job.Id) { _job = null; _dirty = false; _player.Stop(); Rtb.Document = FlowDocHelper.NewDoc(); EmptyState.Visibility = Visibility.Visible; ShowState(); }
        Reload();
    }

    private void BtnNis_Click(object s, RoutedEventArgs e)
    {
        if (_job?.Result == null) { Msg("Nie je otvorený prepis s textom."); return; }
        var parts = FlowDocHelper.Parts(Rtb.Document).Where(p => p.Text.Length > 0 || p.Title.Length > 0).Select(p => (p.Title, p.Text)).ToList();
        if (parts.Count == 0) { Msg("Text je prázdny."); return; }
        _player.Pause();
        if (NisHandover?.Invoke(_job, parts) == true)
        {
            _job.SentToNis = true; _job.AddHistory("Odovzdané do NIS"); _ai.Store.Save(_job);
            RefreshRows(_job.Id); ShowState();
        }
    }
}
