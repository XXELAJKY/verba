using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ViaVerba.Odms;

namespace ViaVerba;

/// <summary>Zobrazi, co sa naslo v nastaveniach ODMS, a necha pouzivatela vybrat, co prevziat. Nic sa neprevezme bez potvrdenia.</summary>
public class OdmsAdoptWindow : Window
{
    private static readonly (string Label, FolderRole Role)[] Roles =
    {
        ("— neprevziať —", FolderRole.None), ("Priečinok A", FolderRole.A), ("Priečinok B", FolderRole.B),
        ("Hotové", FolderRole.Finished), ("Archív", FolderRole.Archive), ("Kôš", FolderRole.Trash), ("Na prepis", FolderRole.Prepis)
    };

    private readonly OdmsScanResult _scan;
    private readonly List<(OdmsFinding F, CheckBox Use, ComboBox? Role, TextBox? Path)> _rows = new();
    private readonly CheckBox _newFolders;

    /// <summary>Navrh noveho priecinka Via.Verba s rovnakym nazvom, ako mal priecinok v ODMS (aby oba programy nepracovali s tymi istymi subormi).</summary>
    private static string NewFolderFor(OdmsFinding f)
    {
        var name = System.IO.Path.GetFileName(f.Value.TrimEnd('\\', '/'));
        if (string.IsNullOrWhiteSpace(name)) name = "Priecinok";
        return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ViaVerba", "Diktaty", name);
    }

    public List<(OdmsFinding, FolderRole)> Chosen { get; } = new();

    public OdmsAdoptWindow(OdmsScanResult scan)
    {
        _scan = scan;
        Title = "Nastavenia nájdené v ODMS";
        Width = 760; Height = 560; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new DockPanel { Margin = new Thickness(14) };

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        var save = new Button { Content = "Uložiť diagnostiku…", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 0) };
        var ok = new Button { Content = "Prevziať vybrané", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new Button { Content = "Zavrieť", Padding = new Thickness(12, 5, 12, 5), IsCancel = true };
        btns.Children.Add(save); btns.Children.Add(ok); btns.Children.Add(cancel);
        DockPanel.SetDock(btns, Dock.Bottom); root.Children.Add(btns);

        var head = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
            Text = $"Prehľadaných súborov: {scan.FilesScanned}, hodnôt v registri: {scan.RegistryValuesScanned}. ODMS sa nemení a heslá sa nečítajú. " +
                   "Nič nie je predvolene vybrané: zaškrtnite, čo chcete prevziať, zvoľte rolu a skontrolujte cestu. E-mail a FTP sa nastavujú v karte Odoslanie a cloud."
        };
        DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);
        _newFolders = new CheckBox
        {
            IsChecked = true, Margin = new Thickness(0, 0, 0, 8),
            Content = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = "Vytvoriť nové priečinky Via.Verba s rovnakými názvami (odporúčané). Ak to vypnete, Via.Verba bude pracovať priamo v priečinkoch ODMS a oba programy by presúvali tie isté súbory." }
        };
        DockPanel.SetDock(_newFolders, Dock.Top); root.Children.Add(_newFolders);

        var list = new StackPanel();
        foreach (var n in scan.Notes) list.Children.Add(new TextBlock { Text = n, Foreground = Brushes.DimGray, Margin = new Thickness(0, 2, 0, 6), TextWrapping = TextWrapping.Wrap });

        foreach (var f in scan.Findings)
        {
            var row = new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(0xDD, 0xE3, 0xE8)), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 6, 0, 6) };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            bool adoptable = f.Kind is FindingKind.Folder or FindingKind.Author;
            var use = new CheckBox { IsEnabled = adoptable, IsChecked = false, Margin = new Thickness(0, 2, 8, 0), VerticalAlignment = VerticalAlignment.Top };
            var text = new StackPanel();
            var kind = f.Kind switch { FindingKind.Folder => "Priečinok", FindingKind.Author => "Autor", FindingKind.Email => "E-mail (len informácia)", FindingKind.Ftp => "FTP (len informácia)", _ => "Iné" };
            text.Children.Add(new TextBlock { Text = f.Kind is FindingKind.Email or FindingKind.Ftp ? $"{kind}: nájdené, nastavte v Odoslaní" : $"{kind}: {f.Value}", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold });
            text.Children.Add(new TextBlock { Text = $"{f.Key} · {(f.Kind == FindingKind.Folder ? (f.Exists ? "existuje" : "neexistuje na tomto PC") : "")} · {System.IO.Path.GetFileName(f.Source)}", Foreground = Brushes.Gray, FontSize = 11, TextWrapping = TextWrapping.Wrap });
            TextBox? path = null;
            if (f.Kind == FindingKind.Folder)
            {
                var dp = new DockPanel { Margin = new Thickness(0, 4, 8, 0) };
                var pick = new Button { Content = "Vybrať…", Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(4, 0, 0, 0) };
                path = new TextBox { Text = NewFolderFor(f), Padding = new Thickness(3, 2, 3, 2), ToolTip = "Cesta, ktorú bude používať Via.Verba" };
                var tb = path;
                pick.Click += (_, _) => { var d = new Microsoft.Win32.OpenFolderDialog(); if (d.ShowDialog(this) == true) tb.Text = d.FolderName; };
                DockPanel.SetDock(pick, Dock.Right); dp.Children.Add(pick); dp.Children.Add(path);
                dp.SetBinding(UIElement.IsEnabledProperty, new System.Windows.Data.Binding("IsChecked") { Source = use });
                text.Children.Add(new TextBlock { Text = "Cesta vo Via.Verba:", FontSize = 11, Margin = new Thickness(0, 4, 0, 0) });
                text.Children.Add(dp);
            }
            Grid.SetColumn(use, 0); Grid.SetColumn(text, 1);
            g.Children.Add(use); g.Children.Add(text);
            ComboBox? cmb = null;
            if (f.Kind == FindingKind.Folder)
            {
                cmb = new ComboBox { VerticalAlignment = VerticalAlignment.Top };
                foreach (var r in Roles) cmb.Items.Add(r.Label);
                cmb.SelectedIndex = Math.Max(0, Array.FindIndex(Roles, r => r.Role == f.SuggestedRole));
                Grid.SetColumn(cmb, 2); g.Children.Add(cmb);
            }
            row.Child = g; list.Children.Add(row);
            _rows.Add((f, use, cmb, path));
        }
        root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;
        _newFolders.Click += (_, _) =>
        {
            foreach (var r in _rows) if (r.Path != null) r.Path.Text = _newFolders.IsChecked == true ? NewFolderFor(r.F) : r.F.Value;
        };

        save.Click += (_, _) =>
        {
            var d = new Microsoft.Win32.SaveFileDialog { FileName = "via-verba-odms-diagnostika.txt", Filter = "Text|*.txt" };
            if (d.ShowDialog(this) == true) System.IO.File.WriteAllText(d.FileName, OdmsSettingsScanner.BuildReport(_scan));
        };
        ok.Click += (_, _) =>
        {
            foreach (var (f, use, cmb, path) in _rows)
            {
                if (use.IsChecked != true) continue;
                var role = cmb == null ? FolderRole.None : Roles[Math.Max(0, cmb.SelectedIndex)].Role;
                if (f.Kind == FindingKind.Folder && role == FolderRole.None) continue;
                var chosen = path == null ? f : new OdmsFinding { Kind = f.Kind, Key = f.Key, Source = f.Source, SuggestedRole = role, Value = path.Text.Trim(), Exists = System.IO.Directory.Exists(path.Text.Trim()) };
                Chosen.Add((chosen, role));
            }
            if (Chosen.Count == 0) { MessageBox.Show(this, "Nič nie je vybrané. Zaškrtnite riadok a pri priečinku zvoľte rolu.", "Via.Verba"); return; }
            DialogResult = true;
        };
    }
}
