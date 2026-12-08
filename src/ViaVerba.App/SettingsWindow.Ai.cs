using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ViaVerba.Ai;
using ViaVerba.Services;

namespace ViaVerba;

/// <summary>Nastavenia → AI (služby, kľúče, testy, kombinácie, GDPR) a Šablóny a slovník.</summary>
public partial class SettingsWindow
{
    private readonly TemplateStore? _templates;
    private TemplateData? _tpl;
    private readonly List<Action> _afterOk = new();
    private readonly Dictionary<string, PasswordBox> _keys = new();
    private readonly Dictionary<string, TextBlock> _keyState = new();
    /// <summary>Výsledok testu v tomto okne: true = overené s aktuálne zadaným kľúčom.</summary>
    private readonly Dictionary<string, bool> _tested = new();
    private static readonly Brush OkBrush = new SolidColorBrush(Color.FromRgb(0x3D, 0x8A, 0x73));
    private static readonly Brush BadBrush = new SolidColorBrush(Color.FromRgb(0xC8, 0x36, 0x2F));
    private static readonly Brush AiBrush = new SolidColorBrush(Color.FromRgb(0x6B, 0x4F, 0xBB));

    private static TextBlock Head(string t) => new() { Text = t, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 16, 0, 0) };

    private string? KeyFor(string svc) => _keys.TryGetValue(svc, out var pb) && pb.Password.Length > 0 ? pb.Password : AiKeyStore.Get(svc);

    private bool IsVerified(string svc) => svc switch
    {
        AiKeyStore.Azure => Result.Ai.VerifiedAzure, AiKeyStore.Whisper => Result.Ai.VerifiedWhisper, AiKeyStore.Claude => Result.Ai.VerifiedClaude, _ => false
    };

    private void SetVerified(string svc, bool v)
    {
        switch (svc)
        {
            case AiKeyStore.Azure: Result.Ai.VerifiedAzure = v; break;
            case AiKeyStore.Whisper: Result.Ai.VerifiedWhisper = v; break;
            case AiKeyStore.Claude: Result.Ai.VerifiedClaude = v; break;
        }
    }

    private void ShowKeyState(string svc)
    {
        var tb = _keyState[svc];
        bool has = KeyFor(svc) != null;
        if (_tested.TryGetValue(svc, out var ok)) { tb.Text = ok ? "✓ Overené" : tb.Text; tb.Foreground = ok ? OkBrush : BadBrush; return; }
        bool typed = _keys[svc].Password.Length > 0;
        tb.Text = !has ? "Nenastavené" : typed || !IsVerified(svc) ? "Neoverené: stlačte Otestovať" : "✓ Overené";
        tb.Foreground = !has ? (Brush)FindResource("Mut") : typed || !IsVerified(svc) ? (Brush)FindResource("Accent") : OkBrush;
    }

    private void KeyRow(StackPanel h, string svc, string label)
    {
        h.Children.Add(Label(label + (AiKeyStore.Has(svc) ? " (uložený; nový zadajte len pri zmene)" : "")));
        var dp = new DockPanel();
        var test = new Button { Content = "Otestovať", Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line"), Margin = new Thickness(6, 0, 0, 0) };
        var pb = new PasswordBox { Padding = new Thickness(5, 4, 5, 4) };
        var st = new TextBlock { Margin = new Thickness(0, 3, 0, 0), FontSize = 12, TextWrapping = TextWrapping.Wrap };
        _keys[svc] = pb; _keyState[svc] = st;
        pb.PasswordChanged += (_, _) => { _tested.Remove(svc); ShowKeyState(svc); };
        test.Click += async (_, _) => await TestOne(svc);
        DockPanel.SetDock(test, Dock.Right);
        dp.Children.Add(test); dp.Children.Add(pb);
        h.Children.Add(dp); h.Children.Add(st);
        ShowKeyState(svc);
    }

    private async Task TestOne(string svc)
    {
        var st = _keyState[svc];
        st.Text = "Testujem…"; st.Foreground = (Brush)FindResource("Mut");
        foreach (var c in _commit) c();   // región, model… z formulára
        var err = await AiServices.TestAsync(Result.Ai, svc, KeyFor(svc));
        _tested[svc] = err == null;
        if (err != null) { st.Text = "✗ " + err; st.Foreground = BadBrush; } else ShowKeyState(svc);
    }

    private void BuildAi()
    {
        var h = PnlAi; var ai = Result.Ai;
        h.Children.Add(Note("V programe sa ponúkajú len overené služby. Kľúče sú chránené Windows DPAPI (len pre vás na tomto počítači) a nie sú v settings.json. Návod na získanie kľúčov Azure a Claude dostanete od správcu."));
        var all = new Button { Content = "Otestovať všetko", Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
        all.Click += async (_, _) => { foreach (var s in _keys.Keys.ToList()) if (KeyFor(s) != null) await TestOne(s); };
        h.Children.Add(all);

        // --- prepis ---
        h.Children.Add(Head("Prepis reči na text"));
        h.Children.Add(new TextBlock { Text = "Azure Speech (odporúčané; aj živý prepis počas diktovania)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0) });
        KeyRow(h, AiKeyStore.Azure, "Kľúč Azure Speech");
        var regions = new[] { "swedencentral", "westeurope", "northeurope", "germanywestcentral", "francecentral", "switzerlandnorth" };
        var reg = Combo(h, "Región (v EÚ)", regions, Array.IndexOf(regions, ai.AzureRegion), i => { var r = regions[Math.Max(0, i)]; if (r != ai.AzureRegion) { ai.AzureRegion = r; if (!_tested.ContainsKey(AiKeyStore.Azure)) ai.VerifiedAzure = false; } });
        Field(h, "Jazyk", ai.AzureLanguage, v => ai.AzureLanguage = v.Length == 0 ? "sk-SK" : v);
        h.Children.Add(Note("Orientačne ≈ 1 $ za hodinu zvuku. Zvuk sa posiela priamo službe (bez úložiska) do zvoleného regiónu."));

        h.Children.Add(new TextBlock { Text = "Whisper API (OpenAI)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 0) });
        KeyRow(h, AiKeyStore.Whisper, "Kľúč OpenAI");
        h.Children.Add(Note("≈ 0,006 $ za minútu. GDPR treba pred nasadením overiť (zmluva DPA, spracovanie v EÚ). Súbory nad 25 MB sa rozdelia."));

        BuildLocalWhisper(h);
        h.Children.Add(new TextBlock { Text = "NEWTON Dictate", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 0) });
        h.Children.Add(Note("Vo Via.Scripta je cez most NewtonDictateBridge; do Via.Verba sa doplní po overení rozhrania NEWTON."));

        // --- oprava ---
        h.Children.Add(Head("Oprava textu (Claude)"));
        KeyRow(h, AiKeyStore.Claude, "Kľúč Claude (Anthropic API)");
        Combo(h, "Model", ClaudeModels.All.Select(ClaudeModels.Title).ToArray(), Array.IndexOf(ClaudeModels.All, ai.ClaudeModel), i => ai.ClaudeModel = ClaudeModels.All[Math.Max(0, i)]);
        h.Children.Add(Note("Opus 5.5 je najpresnejší (≈ 0,04 $ za 3-minútový diktát), Sonnet približne polovica, Haiku ≈ 0,001 $. Opravy vždy schvaľuje človek v karte Prepis."));

        // --- kombinacie ---
        h.Children.Add(Head("Kombinácie (prepis + oprava jedným krokom)"));
        h.Children.Add(Note("Kombinácia sa ponúka, keď je overený prepis aj Claude. Odškrtnutím ju v ponuke skryjete."));
        foreach (var s in SttServices.All.Where(SttServices.IsImplemented))
        {
            var code = SttServices.ComboCode(s);
            Check(h, SttServices.ChoiceTitle(code), !ai.HiddenCombos.Contains(code), v => { ai.HiddenCombos.Remove(code); if (!v) ai.HiddenCombos.Add(code); });
        }

        // --- diktovanie ---
        h.Children.Add(Head("Diktovanie s AI"));
        h.Children.Add(Note("Druh diktátu aj službu volíte šípkou ▾ pri tlačidle Nový diktát: Diktát + AI (prepis po ukončení: Azure, Whisper API alebo Whisper v PC, s opravou Claude alebo bez) a Diktát → AI (živý prepis: Azure Speech v reálnom čase alebo Whisper v PC po úsekoch). Ak sa v nahrávke prepisovalo alebo vkladalo, po ukončení sa prepis urobí znova zo súboru."));

        // --- prepojenie ---
        h.Children.Add(Head("Prepojenie Diktovania a Prepisu"));
        h.Children.Add(Note("Každý prepis je spojený so svojím diktátom: v zozname diktátov je stĺpec Prepis (kliknutím otvoríte prepis), v karte Prepis odkaz 📁 Diktát (kliknutím ukážete diktát), v strome uzol ✨ Prepisy s počtami."));
        Check(h, "Diktáty v „Na prepis“ prepísať cez AI automaticky (zvolenou službou z pásu AI)", ai.AutoTranscribePrepis, v => ai.AutoTranscribePrepis = v);
        h.Children.Add(Note("Vypnuté: diktáty v Na prepis ostanú pre pisárku vo Via.Scripta. Zapnuté: Via.Verba ich prepíše sama (pri Ukončiť diktát, Hotové aj pri presune do Na prepis) a výsledok čaká v karte Prepis."));
        var moves = new[] { AfterTranscriptMove.None, AfterTranscriptMove.Finished, AfterTranscriptMove.Archive };
        Combo(h, "Po Hotové prepise diktát", new[] { "nechať v jeho priečinku (stav Prepísané)", "presunúť do Hotové", "presunúť do Archívu" },
            Array.IndexOf(moves, ai.AfterDoneMove), i => ai.AfterDoneMove = moves[Math.Max(0, i)]);

        // --- GDPR ---
        h.Children.Add(Head("GDPR"));
        Check(h, "Anonymizovať pred odoslaním do cloudu (meno pacienta, rodné čísla)", ai.Anonymize, v => ai.Anonymize = v);
        h.Children.Add(Note("Meno pacienta (aj vyskloňované tvary) sa nahradí značkou [PACIENT], rodné čísla [RČ_1]… Po návrate sa údaje vrátia. Cloudové služby používajte len v regióne EÚ."));

        // --- vystupy ---
        h.Children.Add(Head("Výstupy prepisov"));
        PathRow("Koreňový priečinok (02_Hotove_Prepisy, 03_Rozpracovane)", "airoot", ai.OutputRoot, h);
        _commit.Add(() => { var v = _paths["airoot"].Text.Trim(); if (v.Length > 0) ai.OutputRoot = v; });
        Check(h, "Pri rovnakom mene pacienta pridať k názvu dátum a čas", ai.AddDateOnCollision, v => ai.AddDateOnCollision = v);

        // kľúče sa uložia až po OK
        _afterOk.Add(() =>
        {
            foreach (var (svc, pb) in _keys)
            {
                bool typed = pb.Password.Length > 0;
                if (typed) AiKeyStore.Set(svc, pb.Password);
                if (_tested.TryGetValue(svc, out var ok)) SetVerified(svc, ok);
                else if (typed) SetVerified(svc, false);
                if (!AiKeyStore.Has(svc)) SetVerified(svc, false);
            }
            if (_localTested) ai.VerifiedWhisperLocal = true;
            if (!LocalWhisperComponents.IsModelInstalled(ai.WhisperLocalModel)) ai.VerifiedWhisperLocal = false;
            if (!ai.AvailableChoices().Contains(ai.SelectedChoice) && ai.EffectiveChoice() is { } c) ai.SelectedChoice = c;
        });
    }

    private void BuildNisHandover(StackPanel h)
    {
        var ai = Result.Ai;
        h.Children.Add(new TextBlock { Text = "Odovzdanie textu do NIS (Ctrl+Alt+V)", FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 22, 0, 0) });
        h.Children.Add(Note("V karte Prepis tlačidlo ⇥ Do NIS skryje okno a ukáže pruh vždy navrchu. Kliknite do poľa v NIS a stlačte Ctrl+Alt+V: text sa vloží tam, kde je kurzor."));
        Combo(h, "Spôsob vloženia", new[] { "Schránka + Ctrl+V (rýchle, pôvodná schránka sa obnoví)", "Písanie znak po znaku (pre polia, ktoré vkladanie blokujú)" },
            ai.NisMethod == NisPasteMethod.Typing ? 1 : 0, i => ai.NisMethod = i == 1 ? NisPasteMethod.Typing : NisPasteMethod.Clipboard);
        Check(h, "Po častiach šablóny (každé Ctrl+Alt+V vloží ďalšiu časť)", ai.NisPartByPart, v => ai.NisPartByPart = v);
        Check(h, "Tab medzi časťami (vyplní celý formulár, ak poradie polí sedí)", ai.NisTabBetweenParts, v => ai.NisTabBetweenParts = v);
        Check(h, "Vkladať aj nadpisy častí", ai.NisWithHeadings, v => ai.NisWithHeadings = v);
    }

    // ---------- Sablony, normalne nalezy, slovnik, samoucenie ----------
    private void BuildTemplates()
    {
        var h = PnlTpl;
        if (_templates == null) { h.Children.Add(Note("Šablóny sú dostupné z hlavného okna.")); return; }
        _tpl = _templates.Clone();
        _afterOk.Add(() => _templates.Save(_tpl));

        // sablony
        h.Children.Add(Head("Šablóny výstupu"));
        h.Children.Add(Note("Časti v poradí (jedna na riadok). Platí pre autora alebo typ práce (prázdne = pre všetkých); najkonkrétnejšia sa predvolí pri novom prepise."));
        BuildEditor(h, _tpl.Templates, t => t.Name, () => new ReportTemplate { Name = "Nová šablóna", Sections = { "Nález", "Záver" } }, (t, host) =>
        {
            Bind(host, "Názov", t.Name, v => t.Name = v);
            var secs = BindMulti(host, "Časti (jedna na riadok)", string.Join("\n", t.Sections), v => t.Sections = v.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList(), 90);
            Bind(host, "Autor (časť mena)", t.Author, v => t.Author = v);
            Bind(host, "Typ práce (napr. CT, USG)", t.WorkType, v => t.WorkType = v);
        });

        // normalne nalezy
        h.Children.Add(Head("Normálne nálezy"));
        h.Children.Add(Note("Predvolené texty podľa modality. [Polia] v hranatých zátvorkách sa v editore dopĺňajú klávesom Tab. So skratkou fungujú aj ako rýchly blok: ;hrud + medzera."));
        BuildEditor(h, _tpl.NormalFindings, n => $"{n.Modality} · {n.Name}" + (n.Shortcut.Length > 0 ? $"  ;{n.Shortcut}" : ""), () => new NormalFinding { Modality = "RTG", Name = "Nový nález", Text = "" }, (n, host) =>
        {
            host.Children.Add(Label("Modalita"));
            var mod = new ComboBox { IsEditable = true, Text = n.Modality };
            foreach (var m in new[] { "RTG", "CT", "MR", "USG", "MG", "Iné" }) mod.Items.Add(m);
            mod.Text = n.Modality;
            mod.LostFocus += (_, _) => n.Modality = mod.Text.Trim();
            mod.SelectionChanged += (_, _) => { if (mod.SelectedItem is string s) n.Modality = s; };
            host.Children.Add(mod);
            Bind(host, "Názov", n.Name, v => n.Name = v);
            Bind(host, "Skratka (v texte ;skratka + medzera vloží nález)", n.Shortcut, v => n.Shortcut = v.TrimStart(';').Replace(" ", ""));
            BindMulti(host, "Text", n.Text, v => n.Text = v, 110);
        });

        // slovnik
        h.Children.Add(Head("Slovník pre Claude"));
        h.Children.Add(Note("Výraz → správny tvar (napr. „cé té“ → CT), voliteľne vysvetlenie. Pribalí sa k oprave cez Claude."));
        var dict = new ObservableCollection<DictionaryEntry>(_tpl.Dictionary);
        var dg = new DataGrid { ItemsSource = dict, AutoGenerateColumns = false, CanUserAddRows = true, CanUserDeleteRows = true, HeadersVisibility = DataGridHeadersVisibility.Column, Height = 170, Margin = new Thickness(0, 6, 0, 0), GridLinesVisibility = DataGridGridLinesVisibility.Horizontal };
        dg.Columns.Add(new DataGridTextColumn { Header = "Výraz", Binding = new System.Windows.Data.Binding(nameof(DictionaryEntry.Term)), Width = 160 });
        dg.Columns.Add(new DataGridTextColumn { Header = "Správne", Binding = new System.Windows.Data.Binding(nameof(DictionaryEntry.Correct)), Width = 160 });
        dg.Columns.Add(new DataGridTextColumn { Header = "Poznámka", Binding = new System.Windows.Data.Binding(nameof(DictionaryEntry.Note)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        h.Children.Add(dg);
        _afterOk.Insert(0, () => { dg.CommitEdit(); _tpl.Dictionary = dict.Where(d => !string.IsNullOrWhiteSpace(d.Term)).ToList(); });

        // samoucenie
        h.Children.Add(Head("Samoučenie"));
        h.Children.Add(Note("Opravy, ktoré po AI opakovane robíte, sa tu ponúknu do slovníka. Nič sa nepridá bez vášho schválenia."));
        var sug = new StackPanel();
        h.Children.Add(sug);
        void FillSug()
        {
            sug.Children.Clear();
            var list = _tpl.Suggestions();
            if (list.Count == 0) { sug.Children.Add(Note("Zatiaľ žiadne návrhy.")); return; }
            foreach (var l in list)
            {
                var row = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
                var add = new Button { Content = "Pridať do slovníka", Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line"), Margin = new Thickness(6, 0, 0, 0) };
                var no = new Button { Content = "Zamietnuť", Style = (Style)FindResource("ToolBtn"), Margin = new Thickness(4, 0, 0, 0) };
                add.Click += (_, _) => { dict.Add(new DictionaryEntry { Term = l.From, Correct = l.To, Note = "zo samoučenia" }); l.Dismissed = true; FillSug(); };
                no.Click += (_, _) => { l.Dismissed = true; FillSug(); };
                DockPanel.SetDock(no, Dock.Right); DockPanel.SetDock(add, Dock.Right);
                row.Children.Add(no); row.Children.Add(add);
                row.Children.Add(new TextBlock { Text = $"„{l.From}“ → „{l.To}“  ({l.Count}×)", VerticalAlignment = VerticalAlignment.Center });
                sug.Children.Add(row);
            }
        }
        FillSug();
    }

    /// <summary>Zoznam položiek vľavo, editor vpravo, tlačidlá Pridať / Odstrániť.</summary>
    private void BuildEditor<T>(StackPanel h, List<T> items, Func<T, string> title, Func<T> create, Action<T, StackPanel> edit) where T : class
    {
        var grid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var left = new DockPanel();
        var lb = new ListBox { Height = 210 };
        var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        var add = new Button { Content = "+ Pridať", Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line") };
        var del = new Button { Content = "Odstrániť", Style = (Style)FindResource("ToolBtn"), Margin = new Thickness(4, 0, 0, 0) };
        btns.Children.Add(add); btns.Children.Add(del);
        DockPanel.SetDock(btns, Dock.Bottom);
        left.Children.Add(btns); left.Children.Add(lb);
        var editor = new StackPanel { Margin = new Thickness(12, -8, 0, 0) };
        Grid.SetColumn(editor, 1);
        grid.Children.Add(left); grid.Children.Add(editor);
        h.Children.Add(grid);

        void Refill(T? select)
        {
            lb.Items.Clear();
            foreach (var it in items) lb.Items.Add(new ListBoxItem { Content = title(it), Tag = it });
            lb.SelectedItem = lb.Items.Cast<ListBoxItem>().FirstOrDefault(i => i.Tag == select) ?? (lb.Items.Count > 0 ? lb.Items[0] : null);
        }
        lb.SelectionChanged += (_, _) =>
        {
            editor.Children.Clear();
            if (lb.SelectedItem is ListBoxItem { Tag: T t })
            {
                edit(t, editor);
                // názov v zozname sa obnoví pri opustení poľa
                foreach (var tb in editor.Children.OfType<TextBox>()) tb.LostFocus += (_, _) => { if (lb.SelectedItem is ListBoxItem li) li.Content = title(t); };
            }
        };
        add.Click += (_, _) => { var n = create(); items.Add(n); Refill(n); };
        del.Click += (_, _) =>
        {
            if (lb.SelectedItem is not ListBoxItem { Tag: T t }) return;
            if (MessageBox.Show(this, $"Odstrániť „{title(t)}“?", "Šablóny", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            items.Remove(t); Refill(null);
        };
        Refill(null);
    }

    private TextBox Bind(StackPanel host, string label, string value, Action<string> set)
    {
        host.Children.Add(Label(label));
        var tb = new TextBox { Text = value, Padding = new Thickness(5, 4, 5, 4) };
        tb.TextChanged += (_, _) => set(tb.Text.Trim());
        host.Children.Add(tb);
        return tb;
    }

    private TextBox BindMulti(StackPanel host, string label, string value, Action<string> set, double height)
    {
        host.Children.Add(Label(label));
        var tb = new TextBox { Text = value, Padding = new Thickness(5, 4, 5, 4), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = height, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        tb.TextChanged += (_, _) => set(tb.Text.Replace("\r\n", "\n"));
        host.Children.Add(tb);
        return tb;
    }
}
