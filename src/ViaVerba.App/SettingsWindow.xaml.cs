using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NAudio.Wave;
using ViaVerba.Audio;
using ViaVerba.Hid;
using ViaVerba.Models;
using ViaVerba.Odms;
using ViaVerba.Services;

namespace ViaVerba;

public partial class SettingsWindow : Window
{
    public AppSettings Result { get; }
    private readonly Dictionary<string, TextBox> _paths = new();
    private TextBox? _authorBox;
    private readonly List<Action> _commit = new();
    private ComboBox _cmbModel = null!, _cmbAudio = null!;
        private readonly HidMultiListener _learn = new();
    private HidButtonProfile? _workProfile;
    private readonly Dictionary<string, byte[]> _prevReports = new();
    private TextBlock _hidStatus = null!;

    private readonly string? _focusFolder;
    private static readonly Dictionary<string, string> PathKey = new()
    {
        ["folderA"] = "a", ["folderB"] = "b", ["prepis"] = "prepis", ["finished"] = "fin", ["archive"] = "arch", ["trash"] = "trash"
    };

    public SettingsWindow(AppSettings current, int tab, string? focusFolder = null, bool micOnly = false, ViaVerba.Ai.TemplateStore? templates = null)
    {
        _templates = templates;
        Result = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(current)) ?? new AppSettings();
        Result.Migrate();
        _focusFolder = focusFolder;
        InitializeComponent();
        BuildFolders(); BuildDevice(); BuildUser(); BuildSend(); BuildIntegrations(); BuildAi(); BuildTemplates();
        Tabs.SelectedIndex = Math.Clamp(tab, 0, Tabs.Items.Count - 1);
        if (micOnly)
        {
            Title = "Nastavenia mikrofónu";
            for (int i = 0; i < Tabs.Items.Count; i++) if (Tabs.Items[i] is TabItem ti && i != 1) ti.Visibility = Visibility.Collapsed;
            Tabs.SelectedIndex = 1;
        }
        Closed += (_, _) => _learn.Dispose();
    }

    // ----- pomocne -----
    private static TextBlock Label(string t) => new() { Text = t, Foreground = new SolidColorBrush(Color.FromRgb(0x5F, 0x6F, 0x7C)), Margin = new Thickness(0, 8, 0, 3) };
    private static TextBlock Note(string t) => new() { Text = t, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0x5F, 0x6F, 0x7C)), Margin = new Thickness(0, 6, 0, 6), FontSize = 12 };

    private DockPanel PathRow(string label, string key, string value, StackPanel host)
    {
        host.Children.Add(Label(label));
        var dp = new DockPanel();
        var btn = new Button { Content = "Vybrať…", Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line"), Margin = new Thickness(6, 0, 0, 0) };
        var tb = new TextBox { Text = value, Padding = new Thickness(5, 4, 5, 4) };
        btn.Click += (_, _) => { var d = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = tb.Text }; if (d.ShowDialog(this) == true) tb.Text = d.FolderName; };
        DockPanel.SetDock(btn, Dock.Right);
        dp.Children.Add(btn); dp.Children.Add(tb);
        host.Children.Add(dp);
        _paths[key] = tb;
        return dp;
    }

    private TextBox Field(StackPanel host, string label, string value, Action<string> set)
    {
        host.Children.Add(Label(label));
        var tb = new TextBox { Text = value, Padding = new Thickness(5, 4, 5, 4) };
        host.Children.Add(tb);
        _commit.Add(() => set(tb.Text.Trim()));
        return tb;
    }

    private CheckBox Check(StackPanel host, string text, bool value, Action<bool> set)
    {
        var cb = new CheckBox { Content = text, IsChecked = value, Margin = new Thickness(0, 8, 0, 0) };
        host.Children.Add(cb);
        _commit.Add(() => set(cb.IsChecked == true));
        return cb;
    }

    // ----- Priecinky -----
    private ComboBox Combo(StackPanel host, string label, string[] items, int selected, Action<int> set)
    {
        host.Children.Add(Label(label));
        var c = new ComboBox();
        foreach (var i in items) c.Items.Add(i);
        c.SelectedIndex = Math.Max(0, selected);
        host.Children.Add(c);
        _commit.Add(() => set(c.SelectedIndex));
        return c;
    }

    private static string FolderTitle(string k) => k switch
    {
        "folderA" => "Priečinok A", "folderB" => "Priečinok B", "prepis" => "Na prepis",
        "finished" => "Hotové", "archive" => "Archív", "trash" => "Kôš", _ => k
    };

    private void BuildFolders()
    {
        var h = PnlFolders;
        h.Children.Add(Note("Na prepis (Via.Scripta) je priečinok, z ktorého Via.Scripta berie zvukové záznamy na prepis. Cestu zadajte rovnakú, akú má Via.Scripta v Nastaveniach ako vstupný priečinok."));
        PathRow("Na prepis (vstup Prepisu)", "prepis", Result.PrepisInputPath, h);

        h.Children.Add(new TextBlock { Text = "Postup", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 18, 0, 0) });
        var targets = new[] { FinishTarget.Finished, FinishTarget.Prepis, FinishTarget.Fons };
        Combo(h, "Ukončiť diktát a Hotové ukladajú do (dá sa prepnúť aj priamo pri nahrávaní)", new[] { "Hotové", "Na prepis", "NIS FONS (len so zapnutou integráciou)" }, Array.IndexOf(targets, Result.FinishTarget), i => Result.FinishTarget = targets[Math.Max(0, i)]);

        h.Children.Add(new TextBlock { Text = "Priečinky", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 18, 0, 0) });
        PathRow("Priečinok A", "a", Result.FolderAPath, h);
        PathRow("Priečinok B", "b", Result.FolderBPath, h);
        PathRow("Hotové", "fin", Result.FinishedPath, h);
        PathRow("Archív", "arch", Result.ArchivePath, h);
        PathRow("Kôš", "trash", Result.TrashPath, h);

        h.Children.Add(new TextBlock { Text = "Archivácia a mazanie (pre každý priečinok)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 18, 0, 0) });
        h.Children.Add(Note("Nespracované diktáty (Nové, Rozpracované, Čaká na prepis) sa automaticky nikdy nearchivujú ani nemažú. Zmazané diktáty sa dajú z koša obnoviť do pôvodného priečinka."));
        foreach (var key in AppSettings.FolderKeys)
        {
            var pol = Result.Policy(key);
            var exp = new Expander { Header = FolderTitle(key), Margin = new Thickness(0, 6, 0, 0), IsExpanded = key == _focusFolder };
            var sp = new StackPanel { Margin = new Thickness(18, 4, 0, 6) };
            if (key is "folderA" or "folderB" or "prepis" or "finished")
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
                var cb = new CheckBox { Content = "Automaticky archivovať diktáty staršie ako", IsChecked = pol.AutoArchive, VerticalAlignment = VerticalAlignment.Center };
                var days = new TextBox { Text = pol.ArchiveAfterDays.ToString(), Width = 50, Margin = new Thickness(6, 0, 6, 0), Padding = new Thickness(3, 2, 3, 2) };
                row.Children.Add(cb); row.Children.Add(days); row.Children.Add(new TextBlock { Text = "dní", VerticalAlignment = VerticalAlignment.Center });
                sp.Children.Add(row);
                _commit.Add(() => { pol.AutoArchive = cb.IsChecked == true; if (int.TryParse(days.Text, out var d) && d > 0) pol.ArchiveAfterDays = d; });
            }
            if (key != "trash")
            {
                sp.Children.Add(Label("Zmazať"));
                var del = new ComboBox();
                del.Items.Add("Do koša (dá sa obnoviť)"); del.Items.Add("Natrvalo (vždy s potvrdením)");
                del.SelectedIndex = pol.Delete == DeleteMode.Permanent ? 1 : 0;
                sp.Children.Add(del);
                _commit.Add(() => pol.Delete = del.SelectedIndex == 1 ? DeleteMode.Permanent : DeleteMode.ToTrash);
            }
            else
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
                var days = new TextBox { Text = pol.EmptyTrashAfterDays.ToString(), Width = 50, Margin = new Thickness(6, 0, 6, 0), Padding = new Thickness(3, 2, 3, 2) };
                row.Children.Add(new TextBlock { Text = "Automaticky natrvalo zmazať z koša po", VerticalAlignment = VerticalAlignment.Center });
                row.Children.Add(days); row.Children.Add(new TextBlock { Text = "dňoch (0 = nikdy)", VerticalAlignment = VerticalAlignment.Center });
                sp.Children.Add(row);
                _commit.Add(() => { if (int.TryParse(days.Text, out var d) && d >= 0) pol.EmptyTrashAfterDays = d; });
            }
            exp.Content = sp;
            h.Children.Add(exp);
            if (key == _focusFolder) exp.Loaded += (_, _) => exp.BringIntoView();
        }

        h.Children.Add(new TextBlock { Text = "Prechod z ODMS", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 18, 0, 0) });
        h.Children.Add(Note("Via.Verba vie v ODMS vyhľadať nastavené priečinky a autora a ponúknuť ich na prevzatie. ODMS sa nemení, heslá sa nečítajú a nič sa neprevezme bez vášho potvrdenia."));
        var odms = new Button { Content = "Zistiť nastavenia ODMS…", Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line"), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 5, 10, 5) };
        odms.Click += async (_, _) => await DiscoverOdmsAsync(odms);
        h.Children.Add(odms);
    }

    private async System.Threading.Tasks.Task DiscoverOdmsAsync(Button btn)
    {
        btn.IsEnabled = false; var old = btn.Content; btn.Content = "Hľadám…";
        try
        {
            var scan = await System.Threading.Tasks.Task.Run(() => OdmsSettingsScanner.Scan(OdmsSettingsScanner.DefaultFileRoots(), new WindowsRegistrySource()));
            var w = new OdmsAdoptWindow(scan) { Owner = this };
            if (w.ShowDialog() != true || w.Chosen.Count == 0) return;
            var proposed = AppSettings.FolderKeys.ToDictionary(k => k, k => _paths[PathKey[k]].Text.Trim());
            var changes = new List<string>();
            string? author = null;
            foreach (var (f, role) in w.Chosen)
            {
                if (f.Kind == FindingKind.Author) { author = f.Value; changes.Add($"Autor: {_authorBox?.Text} → {f.Value}"); continue; }
                var key = role switch { FolderRole.A => "folderA", FolderRole.B => "folderB", FolderRole.Finished => "finished", FolderRole.Archive => "archive", FolderRole.Trash => "trash", FolderRole.Prepis => "prepis", _ => null };
                if (key == null) continue;
                changes.Add($"{FolderTitle(key)}: {proposed[key]} → {f.Value}");
                proposed[key] = f.Value;
            }
            var odmsFolders = scan.Findings.Where(x => x.Kind == FindingKind.Folder).Select(x => x.Value);
            var issues = FolderValidation.Check(proposed, odmsFolders);
            var errors = issues.Where(i => i.Level == IssueLevel.Error).ToList();
            if (errors.Count > 0)
            {
                MessageBox.Show(this, "Takto sa to prevziať nedá:\n\n• " + string.Join("\n• ", errors.Select(x => x.Message)) + "\n\nNič sa nezmenilo. Upravte roly alebo cesty a skúste znova.", "Prevzatie z ODMS", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var warn = issues.Where(i => i.Level == IssueLevel.Warning).Select(x => "• " + x.Message).ToList();
            var text = "Zmeny:\n" + string.Join("\n", changes) + (warn.Count > 0 ? "\n\nUpozornenia:\n" + string.Join("\n", warn) : "") + "\n\nVyplniť tieto hodnoty? Uložia sa až tlačidlom OK.";
            if (MessageBox.Show(this, text, "Prevzatie z ODMS", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            foreach (var k in AppSettings.FolderKeys) _paths[PathKey[k]].Text = proposed[k];
            if (author != null && _authorBox != null) _authorBox.Text = author;
            MessageBox.Show(this, "Vybrané nastavenia sú vyplnené. Platia po stlačení OK.", "Via.Verba", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { MessageBox.Show(this, "Zisťovanie zlyhalo: " + ex.Message, "Via.Verba"); }
        finally { btn.Content = old; btn.IsEnabled = true; }
    }

    // ----- Zariadenie -----
    private void BuildDevice()
    {
        var h = PnlDevice;
        h.Children.Add(Label("Mikrofón (profil tlačidiel)"));
        _cmbModel = new ComboBox();
        foreach (var p in HidButtonProfile.BuiltIn) _cmbModel.Items.Add(p.Name);
        _cmbModel.SelectedItem = Result.SelectedMicModel;
        if (_cmbModel.SelectedIndex < 0) _cmbModel.SelectedIndex = 0;
        _cmbModel.SelectionChanged += (_, _) => RebuildBindings();
        h.Children.Add(_cmbModel);

        h.Children.Add(Label("Vstup zvuku (Windows)"));
        _cmbAudio = new ComboBox();
        var devs = AudioEngineService.GetInputDevices();
        foreach (var d in devs) _cmbAudio.Items.Add(d);
        _cmbAudio.SelectedIndex = AudioDeviceResolver.Resolve(devs.Select(AudioDeviceResolver.NameOf).ToList(), Result.AudioDeviceName, Result.AudioDeviceIndex).Index;
        h.Children.Add(_cmbAudio);

        h.Children.Add(Label("Výstup „Diktafón“ (reproduktor v mikrofóne)"));
        var cmbOut = new ComboBox();
        cmbOut.Items.Add("Automaticky: nájsť mikrofón (RecMic, Olympus, OM System, SpeechMike, Philips)");
        List<string> outs; try { outs = AudioEngineService.GetOutputDevices(); } catch { outs = new(); }
        foreach (var o in outs) cmbOut.Items.Add(o);
        cmbOut.SelectedIndex = Result.DictaphoneOutputName is { } dn && outs.IndexOf(dn) is var oi and >= 0 ? oi + 1 : 0;
        h.Children.Add(cmbOut);
        var autoIdx = ViaVerba.Audio.OutputDeviceMatcher.FindDictaphone(outs, null);
        h.Children.Add(Note(autoIdx >= 0 ? $"Automaticky nájdené: {outs[autoIdx]}" : "Automaticky sa reproduktor mikrofónu teraz nenašiel. Pripojte mikrofón alebo ho vyberte zo zoznamu; inak sa prehráva cez reproduktory počítača."));
        Check(h, "Prehrávať v diktafóne (predvolené). Prepína sa aj tlačidlom 🎙 Diktafón / 🔈 Reproduktory pri prehrávači.", Result.PlaybackOnDictaphone, v => Result.PlaybackOnDictaphone = v);
        _commit.Add(() => Result.DictaphoneOutputName = cmbOut.SelectedIndex > 0 ? (string)cmbOut.SelectedItem : null);

        var testRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        var btn = new Button { Content = "Otestovať", Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line") };
        var pb = new ProgressBar { Width = 160, Height = 10, Maximum = 100, Margin = new Thickness(10, 0, 10, 0) };
        var res = new TextBlock { Text = "Neotestované" };
        btn.Click += (_, _) => RunMicTest(pb, res);
        testRow.Children.Add(btn); testRow.Children.Add(pb); testRow.Children.Add(res);
        h.Children.Add(testRow);

        h.Children.Add(new TextBlock { Text = "Tlačidlá mikrofónu", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 18, 0, 0) });
        h.Children.Add(Note("Pri každom tlačidle vyberte funkciu. Tlačidlo sa rozpozná stlačením: stlačte ho na mikrofóne a riadok sa rozsvieti; ak sa nerozsvieti, kliknite pri ňom na „Zistiť“ a stlačte ho. „Predvolené funkcie“ nastaví REC, STOP, PLAY, REW, FF, NEW, I a F4."));
        _hidStatus = new TextBlock { Margin = new Thickness(0, 0, 0, 6), Foreground = (Brush)FindResource("Mut") };
        h.Children.Add(_hidStatus);
        _bindPanel = new StackPanel();
        h.Children.Add(_bindPanel);
        RebuildBindings();
        var diag = new Expander { Header = "Zoznam HID zariadení (diagnostika)", Margin = new Thickness(0, 8, 0, 0) };
        var diagBox = new TextBox { IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FontSize = 11, MaxHeight = 160, TextWrapping = TextWrapping.NoWrap, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        diag.Expanded += (_, _) =>
        {
            try { diagBox.Text = string.Join("\n", HidDeviceListener.ListDevices().OrderBy(d => d.VendorId).Select(d => $"VID {d.VendorId:X4}  PID {d.ProductId:X4}  {HidSources.KeyOf(d.Path)}  {d.Name}")); }
            catch (Exception ex) { diagBox.Text = "Nepodarilo sa načítať: " + ex.Message; }
        };
        var diagPanel = new StackPanel();
        var dumpBtn = new Button { Content = "Zobraziť popis správ mikrofónu (LED, tlačidlá)", Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line"), Margin = new Thickness(0, 4, 0, 4), HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "Len číta popis HID správ každého rozhrania vybraného mikrofónu; do zariadenia nič nezapisuje." };
        dumpBtn.Click += (_, _) =>
        {
            try
            {
                var found = HidMultiListener.ListFor(CurrentProfile());
                diagBox.Text = found.Count == 0 ? "Mikrofón sa nenašiel." : string.Join("\n", found.Select(HidDescriptorDump.Describe));
                diagBox.MaxHeight = 320;
            }
            catch (Exception ex) { diagBox.Text = "Nepodarilo sa načítať: " + ex.Message; }
        };
        diagPanel.Children.Add(dumpBtn); diagPanel.Children.Add(diagBox);
        diag.Content = diagPanel; h.Children.Add(diag);
        _commit.Add(() => { Result.SelectedMicModel = (string)_cmbModel.SelectedItem; Result.AudioDeviceIndex = Math.Max(0, _cmbAudio.SelectedIndex); Result.AudioDeviceName = _cmbAudio.SelectedItem is string se ? AudioDeviceResolver.NameOf(se) : null; });
        BuildPedal(h);
    }

    private StackPanel _bindPanel = null!;

    private sealed class BtnRow
    {
        public HidButtonLabel Label = null!;
        public DictationAction Action;
        public int Idx = -1; public byte Mask; public string? Source;
        public bool Learned => Idx >= 0;
        public Border Box = null!; public TextBlock Info = null!; public Button Learn = null!; public ComboBox Combo = null!;
    }
    private readonly List<BtnRow> _rows = new();
    private BtnRow? _learningRow;

    private HidButtonProfile CurrentProfile()
    {
        var name = (string)_cmbModel.SelectedItem;
        var p = Result.HidProfiles.FirstOrDefault(x => x.Name == name);
        if (p != null) return p;
        var b = HidButtonProfile.BuiltIn.First(x => x.Name == name);
        return new HidButtonProfile { Name = b.Name, VendorId = b.VendorId, ProductIds = b.ProductIds.ToList(), HasButtons = b.HasButtons, Verified = b.Verified, Bindings = b.Bindings.ToList() };
    }

    private void RebuildBindings()
    {
        _learn.Stop(); _learningRow = null; _prevReports.Clear();
        _bindPanel.Children.Clear(); _rows.Clear();
        _workProfile = CurrentProfile();
        if (!_workProfile.HasButtons) { _hidStatus.Text = "Tento mikrofón nemá ovládacie tlačidlá. Ovláda sa myšou a skratkami Ctrl+Alt+F1 až F5."; return; }
        var devs = HidMultiListener.ListFor(_workProfile);
        var dev = devs.FirstOrDefault();
        _hidStatus.Text = dev == null ? "Zariadenie sa nenašlo. Pripojte mikrofón a otvorte okno znova, alebo pozrite Zoznam HID nižšie." : $"Nájdené: {dev.Name} (VID {dev.VendorId:X4}, PID {dev.ProductId:X4}, rozhraní: {devs.Count})";

        // riadky = fyzicke tlacidla mikrofonu; funkcia sa vyberie zo zoznamu, tlacidlo sa rozpozna stlacenim
        foreach (var lab in HidButtonLabel.RecMic)
        {
            var old = _workProfile.Bindings.FirstOrDefault(x => x.Label == lab.Key);
            var r = new BtnRow { Label = lab, Action = old?.Action ?? (_workProfile.Bindings.Count == 0 ? lab.Default : DictationAction.None) };
            if (old != null) { r.Idx = old.ByteIndex; r.Mask = old.Mask; r.Source = old.Source; }
            var dock = new DockPanel { Margin = new Thickness(6, 3, 6, 3) };
            r.Learn = new Button { Content = "Zistiť", Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line"), IsEnabled = devs.Count > 0, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Kliknite a stlačte toto tlačidlo na mikrofóne" };
            DockPanel.SetDock(r.Learn, Dock.Right);
            r.Info = new TextBlock { Foreground = (Brush)FindResource("Mut"), FontFamily = new FontFamily("Consolas"), Width = 190, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(r.Info, Dock.Right);
            r.Combo = new ComboBox { Width = 170, Margin = new Thickness(0, 0, 8, 0) };
            foreach (var act in HidButtonLabel.Offered) r.Combo.Items.Add(HidButtonLabel.ActionTitle(act));
            r.Combo.SelectedIndex = Math.Max(0, HidButtonLabel.Offered.ToList().IndexOf(r.Action));
            var rr = r;
            r.Combo.SelectionChanged += (_, _) => { rr.Action = HidButtonLabel.Offered[Math.Max(0, rr.Combo.SelectedIndex)]; };
            DockPanel.SetDock(r.Combo, Dock.Right);
            r.Learn.Click += (_, _) => StartLearn(rr, devs);
            dock.Children.Add(r.Learn); dock.Children.Add(r.Info); dock.Children.Add(r.Combo);
            dock.Children.Add(new TextBlock { Text = lab.Title, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            r.Box = new Border { Child = dock, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent };
            _rows.Add(r); ShowRow(r);
            _bindPanel.Children.Add(r.Box);
        }
        if (_workProfile.Bindings.Count == 0 && devs.Any(d => d.ProductId == HidButtonProfile.Rm4110nProductId)) ApplyRm4110nPreset();   // prvé otvorenie s RM-4110N: rovno predvyplnené
        var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        var def = new Button { Content = "Predvolené funkcie", Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line"), ToolTip = "Nastaví funkcie podľa tlačidiel RecMic (REC, STOP, PLAY, REW, FF, NEW, I, F4). Rozpoznané tlačidlá ostanú." };
        def.Click += (_, _) => { foreach (var r in _rows) { r.Action = r.Label.Default; r.Combo.SelectedIndex = Math.Max(0, HidButtonLabel.Offered.ToList().IndexOf(r.Action)); } };
        var rm = new Button { Content = "Predvolené pre RM-4110N", Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line"), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Rozpoznané tlačidlá a funkcie pre OM System RecMic II RM-4110N (REC, STOP, PLAY, REW, FF, NEW, F4). Tlačidlo I a F1 až F3 sa naučia pomocou „Zistiť“." };
        rm.Click += (_, _) => ApplyRm4110nPreset();
        btns.Children.Add(def); btns.Children.Add(rm); _bindPanel.Children.Add(btns);
        // zivy odpoc: tlacidlo, ktore stlacite, sa v zozname rozsvieti
        if (devs.Count > 0)
        {
            _learn.ReportReceived -= OnLearnReport; _learn.ReportReceived += OnLearnReport;
            _learn.Error -= OnLearnError; _learn.Error += OnLearnError;
            int ok = _learn.Start(devs);
            _hidStatus.Text += ok > 0 ? $" · počúvam {ok} z {_learn.Total}. Stlačte tlačidlo na mikrofóne, riadok sa rozsvieti." : " · rozhrania sa nepodarilo otvoriť.";
        }
    }

    private void ApplyRm4110nPreset()
    {
        foreach (var b in HidButtonProfile.Rm4110nPreset)
        {
            var r = _rows.FirstOrDefault(x => x.Label.Key == b.Label); if (r == null) continue;
            r.Idx = b.ByteIndex; r.Mask = b.Mask; r.Source = b.Source; r.Action = b.Action;
            r.Combo.SelectedIndex = Math.Max(0, HidButtonLabel.Offered.ToList().IndexOf(r.Action)); ShowRow(r);
        }
    }

    private void ShowRow(BtnRow r) => r.Info.Text = r.Learned ? $"{r.Source ?? "?"} · bajt {r.Idx} · 0x{r.Mask:X2}" : "nerozpoznané";

    private void StartLearn(BtnRow r, IReadOnlyList<HidDeviceInfo> devs)
    {
        if (_learningRow != null) ShowRow(_learningRow);
        _learningRow = r; r.Info.Text = "stlačte tlačidlo…";
        if (!_learn.IsOpen) { _learn.ReportReceived -= OnLearnReport; _learn.ReportReceived += OnLearnReport; _learn.Start(devs); }
    }

    private void OnLearnError(string m) => Dispatcher.Invoke(() => _hidStatus.Text = m);

    private void Flash(BtnRow r)
    {
        r.Box.Background = new SolidColorBrush(Color.FromRgb(0xD8, 0xF0, 0xE0)); r.Box.BorderBrush = (Brush)FindResource("Ok");
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        t.Tick += (_, _) => { t.Stop(); r.Box.Background = null; r.Box.BorderBrush = Brushes.Transparent; };
        t.Start();
    }

    private void OnLearnReport(string source, byte[] report)
    {
        var prev = _prevReports.TryGetValue(source, out var pv) ? pv : Array.Empty<byte>(); _prevReports[source] = report;
        var bits = HidButtonMapper.NewlySetBits(prev, report);
        if (bits.Count == 0) return;
        var (idx, mask) = bits[0];
        Dispatcher.Invoke(() =>
        {
            if (_learningRow is { } lr)
            {
                foreach (var o in _rows.Where(x => x != lr && x.Learned && x.Idx == idx && x.Mask == mask && x.Source == source)) { o.Idx = -1; ShowRow(o); }
                lr.Idx = idx; lr.Mask = mask; lr.Source = source; ShowRow(lr); Flash(lr);
                _learningRow = null; _workProfile!.Verified = true;
                return;
            }
            var hit = _rows.FirstOrDefault(x => x.Learned && x.Idx == idx && x.Mask == mask && x.Source == source);
            if (hit != null) Flash(hit);
            else _hidStatus.Text = $"Stlačené nerozpoznané tlačidlo ({source} · bajt {idx} · 0x{mask:X2}). Kliknite pri jeho riadku na „Zistiť“ a stlačte ho znova.";
        });
    }

    /// <summary>Pri OK: riadky -> mapovanie tlacidiel.</summary>
    private void ApplyRowsToProfile()
    {
        if (_workProfile == null || _rows.Count == 0) return;
        _workProfile.Bindings = _rows.Where(r => r.Learned && r.Action != DictationAction.None)
            .Select(r => new HidButtonBinding(r.Idx, r.Mask, r.Action, r.Source, r.Label.Key)).ToList();
    }

    private void RunMicTest(ProgressBar pb, TextBlock res)
    {
        try
        {
            float peak = 0;
            var wi = new WaveInEvent { DeviceNumber = Math.Max(0, _cmbAudio.SelectedIndex), WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 50 };
            wi.DataAvailable += (_, e) =>
            {
                float m = 0;
                for (int i = 0; i + 1 < e.BytesRecorded; i += 2) m = Math.Max(m, Math.Abs((short)(e.Buffer[i] | (e.Buffer[i + 1] << 8)) / 32768f));
                peak = Math.Max(peak, m);
                Dispatcher.Invoke(() => pb.Value = Math.Min(100, m * 150));
            };
            res.Text = "Hovorte…";
            wi.StartRecording();
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            t.Tick += (_, _) => { t.Stop(); wi.StopRecording(); wi.Dispose(); pb.Value = 0; res.Text = peak > 0.02f ? "Funguje" : "Bez signálu"; };
            t.Start();
        }
        catch (Exception ex) { res.Text = "Chyba: " + ex.Message; }
    }

    // ----- Pouzivatel -----
    private void BuildUser()
    {
        var h = PnlUser;
        Field(h, "Licencované pre (organizácia)", Result.LicensedTo ?? "", v => Result.LicensedTo = v.Length > 0 ? v : null);
        h.Children.Add(Note("Dočasné licencovanie: názov organizácie sa zobrazí v úvodnom banneri a v okne Autor."));
        _authorBox = Field(h, "Predvolený autor", Result.DefaultAuthor, v => { if (v.Length > 0) Result.DefaultAuthor = v; });
        h.Children.Add(Label("Formát nahrávky"));
        var rate = new ComboBox();
        foreach (var r in new[] { 16000, 22050, 44100 }) rate.Items.Add(new ComboBoxItem { Content = $"WAV {r / 1000.0:0.#} kHz mono" + (r == 16000 ? " (odporúčané pre prepis)" : ""), Tag = r });
        rate.SelectedIndex = Math.Max(0, new[] { 16000, 22050, 44100 }.ToList().IndexOf(Result.SampleRate));
        h.Children.Add(rate);
        _commit.Add(() => { if (rate.SelectedItem is ComboBoxItem ci && ci.Tag is int r) Result.SampleRate = r; });
        Field(h, "Krok pretáčania (s)", Result.SeekStepSeconds.ToString(), v => { if (int.TryParse(v, out var n) && n > 0) Result.SeekStepSeconds = n; });
        h.Children.Add(Note("Skratky (aj mimo okna): Ctrl+Alt+F1 nový diktát / nahrávať, F2 stop, F3 ukončiť diktát, F4 značka, F5 odoslať."));
        Check(h, "Pri novom diktáte prepnúť do mini prehrávača (vždy navrchu; po Ukončiť diktát sa otvorí celé okno)", Result.MiniPlayerOnNew, v => Result.MiniPlayerOnNew = v);
    }

    // ----- Odoslanie a cloud -----
    private void BuildSend()
    {
        var h = PnlSend;
        h.Children.Add(Note("Rozbaľte len to, čo používate. Cloud (OneDrive, Google Drive, Dropbox, Nextcloud) nepotrebuje prihlásenie vo Via.Verba: stačí cesta k priečinku, ktorý už synchronizuje Windows. Heslá k e-mailu a FTP chráni Windows (DPAPI) a nie sú v nastaveniach."));
        foreach (var t in Result.DeliveryTargets)
        {
            var body = new StackPanel { Margin = new Thickness(8, 4, 8, 8) };
            var tt = t;
            Check(body, "Zapnuté", t.Enabled, v => tt.Enabled = v);
            switch (t.Kind)
            {
                case DeliveryKind.Email:
                    Field(body, "Server SMTP", t.Host, v => tt.Host = v);
                    Field(body, "Port", t.Port.ToString(), v => { if (int.TryParse(v, out var n)) tt.Port = n; });
                    Check(body, "Šifrované spojenie (SSL/TLS)", t.UseSsl, v => tt.UseSsl = v);
                    Field(body, "Používateľ", t.User, v => tt.User = v);
                    Field(body, "Od", t.From, v => tt.From = v);
                    Field(body, "Komu", t.To, v => tt.To = v);
                    AddPassword(body, t);
                    break;
                case DeliveryKind.Ftp:
                    Field(body, "Adresa FTP (ftp://server/priecinok)", t.UrlOrPath, v => tt.UrlOrPath = v);
                    Field(body, "Používateľ", t.User, v => tt.User = v);
                    AddPassword(body, t);
                    break;
                default:
                    var key = "send:" + t.Name;
                    PathRow("Synchronizovaný priečinok", key, t.UrlOrPath, body);
                    _commit.Add(() => tt.UrlOrPath = _paths[key].Text.Trim());
                    break;
            }
            h.Children.Add(new Expander { Header = t.Name + (t.IsConfigured ? "  (nastavené)" : "  (nenastavené)"), Content = body, Margin = new Thickness(0, 6, 0, 0) });
        }
        Check(h, "Šifrovať AES-256 pred odoslaním (.venc)", Result.EncryptOnSend, v => Result.EncryptOnSend = v);
        Check(h, "Pribaliť aj XML pre ODMS (JSON s vlastnosťami ide vždy)", Result.IncludeXmlManifest, v => Result.IncludeXmlManifest = v);
        h.Children.Add(Note("Diktáty sú zdravotné dáta. Pri odoslaní mimo pracovisko odporúčame šifrovanie. Heslo súboru sa neposiela spolu s ním."));
    }

    // ----- Integracie -----
    private void BuildIntegrations()
    {
        var h = PnlIntegr;
        h.Children.Add(new TextBlock { Text = "NIS STAPRO FONS Enterprise", FontWeight = FontWeights.SemiBold, FontSize = 14 });
        h.Children.Add(Note("FONS preberá diktáty z priečinka správ DSS Playera. Keď je pri nahrávaní zvolené „Uložiť do: NIS FONS“, Ukončiť diktát aj Hotové pošlú nahrávku do FONS a záloha s históriou zostane vo Via.Verba v Archíve. V strome pribudne priečinok NIS FONS Enterprise so súbormi, ktoré ešte čakajú na prevzatie."));
        Check(h, "Zapnúť integráciu s NIS STAPRO FONS Enterprise", Result.FonsEnabled, v => Result.FonsEnabled = v);
        h.Children.Add(Label("Výstupný priečinok (pevne daný, ak neexistuje, vytvorí sa)"));
        var dp = new DockPanel();
        var open = new Button { Content = "Otvoriť", Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line"), Margin = new Thickness(6, 0, 0, 0) };
        open.Click += (_, _) =>
        {
            try { System.IO.Directory.CreateDirectory(ViaVerba.Integration.FonsExport.FixedPath); System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + ViaVerba.Integration.FonsExport.FixedPath + "\"") { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "NIS FONS"); }
        };
        DockPanel.SetDock(open, Dock.Right);
        dp.Children.Add(open);
        dp.Children.Add(new TextBox { Text = ViaVerba.Integration.FonsExport.FixedPath, IsReadOnly = true, Padding = new Thickness(5, 4, 5, 4), Background = (Brush)FindResource("Bar") });
        h.Children.Add(dp);
        Check(h, "Kopírovať do FONS aj súbor vlastností (.json)", Result.FonsIncludeJson, v => Result.FonsIncludeJson = v);
        h.Children.Add(Note("FONS preberá WAV, na názve súboru nezáleží. Po prevzatí FONS súbor z priečinka zmaže, preto priečinok NIS FONS Enterprise v strome ukazuje len diktáty, ktoré ešte čakajú na prevzatie. Zmazaním v ňom diktát z FONS stiahnete späť, kým ho FONS neprevezme."));
        BuildNisHandover(h);
    }

    private void AddPassword(StackPanel host, DeliveryTarget t)
    {
        host.Children.Add(Label("Heslo (nechajte prázdne, ak sa nemení)"));
        var pb = new PasswordBox { Padding = new Thickness(5, 4, 5, 4) };
        host.Children.Add(pb);
        _commit.Add(() => { if (pb.Password.Length > 0) SecretStore.Set("target:" + t.Name, pb.Password); });
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        Result.PrepisInputPath = _paths["prepis"].Text.Trim();
        Result.FolderAPath = _paths["a"].Text.Trim(); Result.FolderBPath = _paths["b"].Text.Trim();
        Result.FinishedPath = _paths["fin"].Text.Trim(); Result.ArchivePath = _paths["arch"].Text.Trim(); Result.TrashPath = _paths["trash"].Text.Trim();
        foreach (var c in _commit) c();
        var issues = FolderValidation.Check(FolderValidation.FromSettings(Result));
        var errors = issues.Where(i => i.Level == IssueLevel.Error).ToList();
        if (errors.Count > 0)
        {
            Tabs.SelectedIndex = 0;
            MessageBox.Show(this, "Nastavenia priečinkov nie sú v poriadku:\n\n• " + string.Join("\n• ", errors.Select(x => x.Message)), "Možnosti", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (_workProfile is { HasButtons: true })
        {
            ApplyRowsToProfile();
            Result.HidProfiles.RemoveAll(p => p.Name == _workProfile.Name);
            if (_workProfile.Bindings.Count > 0) Result.HidProfiles.Add(_workProfile);
        }
        foreach (var a in _afterOk) a();
        DialogResult = true;
    }
}
