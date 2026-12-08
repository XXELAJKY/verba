using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ViaVerba.Ai;
using ViaVerba.Models;

namespace ViaVerba;

/// <summary>Dávkový prepis vybraných diktátov: služba alebo kombinácia, režim Hneď / Lacnejšie, súbežnosť, odhad ceny.</summary>
public class BatchWindow : Window
{
    private readonly ComboBox _choice = new() { Margin = new Thickness(0, 4, 0, 0) };
    private readonly RadioButton _now = new() { Content = "Hneď – výsledky o pár minút", IsChecked = true, Margin = new Thickness(0, 4, 0, 0), GroupName = "m" };
    private readonly RadioButton _cheap = new() { Content = "Lacnejšie – oprava Claude cez Message Batches (−50 %), výsledok zvyčajne do 1 h", Margin = new Thickness(0, 4, 0, 0), GroupName = "m" };
    private readonly ComboBox _conc = new() { Width = 60, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBlock _estimate = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) };
    private readonly List<DictationItem> _items;
    private readonly AiSettings _s;
    public string Choice { get; private set; } = "";
    public bool Cheaper => _cheap.IsChecked == true;
    public int Concurrency => _conc.SelectedItem is int c ? c : 2;

    public BatchWindow(List<DictationItem> items, AiSettings s)
    {
        _items = items; _s = s;
        Title = "✨ Dávka: prepis cez AI"; Width = 520; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; Background = Brushes.White;
        var sp = new StackPanel { Margin = new Thickness(18) };
        double sec = items.Sum(i => i.DurationSeconds);
        sp.Children.Add(new TextBlock { Text = $"Vybrané diktáty: {items.Count} · spolu {TimeSpan.FromSeconds(sec):hh\\:mm\\:ss}", FontWeight = FontWeights.SemiBold, FontSize = 14 });
        sp.Children.Add(new TextBlock { Text = "Postup: prepis → anonymizácia → oprava Claude → kontrola v karte Prepis.", Foreground = (Brush)FindResource("Mut"), Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });

        sp.Children.Add(Lbl("Služba"));
        foreach (var c in s.AvailableChoices()) _choice.Items.Add(new ComboBoxItem { Content = SttServices.ChoiceTitle(c), Tag = c });
        _choice.SelectedItem = _choice.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == s.EffectiveChoice()) ?? _choice.Items.Cast<ComboBoxItem>().FirstOrDefault();
        sp.Children.Add(_choice);

        sp.Children.Add(Lbl("Režim"));
        sp.Children.Add(_now); sp.Children.Add(_cheap);
        if (s.BatchCheaper) _cheap.IsChecked = true;

        sp.Children.Add(Lbl("Súbežne"));
        for (int i = 1; i <= 4; i++) _conc.Items.Add(i);
        _conc.SelectedItem = Math.Clamp(s.BatchConcurrency, 1, 4);
        sp.Children.Add(_conc);

        sp.Children.Add(_estimate);
        sp.Children.Add(new TextBlock { Text = "Ceny sú orientačné (overiť pred nasadením). Zlý kľúč alebo chýbajúci kredit pozastaví celú dávku; dočasná chyba sa opakuje po 10 s, 30 s a 2 min.", FontSize = 11.5, Foreground = (Brush)FindResource("Mut"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var cancel = new Button { Content = "Zrušiť", Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line"), IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var ok = new Button { Content = "✨ Spustiť dávku", Style = (Style)FindResource("PrimaryBtn"), Background = new SolidColorBrush(Color.FromRgb(0x6B, 0x4F, 0xBB)), IsDefault = true };
        ok.Click += (_, _) =>
        {
            if (_choice.SelectedItem is not ComboBoxItem ci) return;
            Choice = (string)ci.Tag;
            s.SelectedChoice = Choice; s.BatchCheaper = Cheaper; s.BatchConcurrency = Concurrency;
            DialogResult = true;
        };
        btns.Children.Add(cancel); btns.Children.Add(ok);
        sp.Children.Add(btns);
        Content = sp;

        _choice.SelectionChanged += (_, _) => Update();
        _now.Checked += (_, _) => Update(); _cheap.Checked += (_, _) => Update();
        _conc.SelectionChanged += (_, _) => Update();
        Update();
    }

    private TextBlock Lbl(string t) => new() { Text = t, Foreground = (Brush)FindResource("Mut"), Margin = new Thickness(0, 12, 0, 0) };

    private void Update()
    {
        var code = (_choice.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        bool claude = code.EndsWith("+claude");
        _cheap.IsEnabled = claude;
        if (!claude) _now.IsChecked = true;
        double cost = AiCostEstimator.Estimate(_items.Select(i => i.DurationSeconds), code, _s.ClaudeModel, Cheaper);
        double min = _items.Sum(i => i.DurationSeconds) / 60.0;
        string time = Cheaper ? "zvyčajne do 1 h (najviac 24 h)" : $"približne {Math.Max(1, Math.Ceiling(min * 0.15 / Concurrency + _items.Count * 0.3 / Concurrency))} min";
        _estimate.Text = $"Odhad: ≈ {cost:0.00} $ · čas {time}" + (claude ? $" · model {ClaudeModels.Title(_s.ClaudeModel)}" : "");
    }
}
