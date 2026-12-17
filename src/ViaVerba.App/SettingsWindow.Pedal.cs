using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ViaVerba.Hid;
using ViaVerba.Services;

namespace ViaVerba;

/// <summary>Nastavenia → Zariadenie → Pedál: zariadenie, sprievodca v 3 krokoch, ďalšie funkcie, režim, skoky, klávesy.</summary>
public partial class SettingsWindow
{
    private void BuildPedal(StackPanel h)
    {
        var p = Result.Pedal;
        h.Children.Add(new TextBlock { Text = "Pedál (pri prepise a prehrávaní)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 22, 0, 0) });
        h.Children.Add(Note("Olympus RS-27/28 alebo iný USB pedál. Funkcie sa nastavia stlačením pedálov, netreba vedieť, čo pedál posiela. V karte Prepis ovláda prehrávanie prepisu, v Diktovaní prehrávanie diktátu."));
        Check(h, "Používať pedál", p.Enabled, v => p.Enabled = v);

        h.Children.Add(Label("Zariadenie"));
        var cmb = new ComboBox();
        List<HidDeviceInfo> devs;
        try { devs = HidDeviceListener.ListDevices().GroupBy(d => (d.VendorId, d.ProductId)).Select(g => g.First())
                .OrderByDescending(d => d.VendorId == HidButtonProfile.OlympusVendorId || d.VendorId == HidButtonProfile.OmSystemVendorId).ThenBy(d => d.Name).ToList(); }
        catch { devs = new(); }
        cmb.Items.Add("(žiadny)");
        foreach (var d in devs) cmb.Items.Add($"{d.Name}  ·  VID {d.VendorId:X4} PID {d.ProductId:X4}");
        int sel = devs.FindIndex(d => d.VendorId == p.VendorId && (p.ProductId == 0 || d.ProductId == p.ProductId));
        cmb.SelectedIndex = sel + 1;
        h.Children.Add(cmb);
        HidDeviceInfo? Dev() => cmb.SelectedIndex > 0 ? devs[cmb.SelectedIndex - 1] : null;
        h.Children.Add(Note("Ak má mikrofón aj pedál rovnakého výrobcu (Olympus), vyberte presne pedál; mikrofón potom pedál nepoužije."));

        var state = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        h.Children.Add(state);
        void Show()
        {
            state.Children.Clear();
            foreach (var a in Enum.GetValues<PedalAction>())
            {
                var b = p.Bindings.FirstOrDefault(x => x.Action == a);
                var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
                var learn = new Button { Content = "Priradiť…", Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line"), Padding = new Thickness(8, 1, 8, 1) };
                var clear = new Button { Content = "✕", Style = (Style)FindResource("ToolBtn"), ToolTip = "Zrušiť priradenie", Visibility = b == null ? Visibility.Collapsed : Visibility.Visible };
                var act = a;
                learn.Click += (_, _) => Learn(new[] { act });
                clear.Click += (_, _) => { p.Bindings.RemoveAll(x => x.Action == act); Show(); };
                DockPanel.SetDock(clear, Dock.Right); DockPanel.SetDock(learn, Dock.Right);
                row.Children.Add(clear); row.Children.Add(learn);
                row.Children.Add(new TextBlock { Text = PedalSettings.ActionTitle(a), Width = 170 });
                row.Children.Add(new TextBlock { Text = b == null ? (a is PedalAction.Done or PedalAction.SaveDraft ? "nepriradené (voliteľné)" : "nenastavené") : $"✓ nastavené (bajt {b.ByteIndex}, 0x{b.Mask:X2})",
                    Foreground = b == null ? (Brush)FindResource("Mut") : (Brush)FindResource("Ok"), FontSize = 12 });
                state.Children.Add(row);
            }
        }
        void Learn(PedalAction[] steps)
        {
            var d = Dev();
            if (d == null) { MessageBox.Show(this, "Najprv vyberte zariadenie pedála.", "Pedál"); return; }
            var w = new PedalWizardWindow(d, steps, p.Bindings) { Owner = this };
            if (w.ShowDialog() != true) return;
            p.VendorId = d.VendorId; p.ProductId = d.ProductId; p.DeviceName = d.Name;
            foreach (var (a, k) in w.Learned) p.Assign(k.Byte, k.Mask, a);
            Show();
        }
        var wiz = new Button { Content = "Nastaviť pedál (3 kroky)…", Style = (Style)FindResource("PrimaryBtn"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        wiz.Click += (_, _) => Learn(new[] { PedalAction.Play, PedalAction.Rewind, PedalAction.FastForward });
        h.Children.Add(wiz);
        Show();

        h.Children.Add(Label("Prehrávanie pedálom"));
        var hold = new RadioButton { Content = "Držanie = hrá, pustenie = pauza (odporúčané pri prepise)", IsChecked = p.HoldToPlay, GroupName = "pedalmode", Margin = new Thickness(0, 2, 0, 0) };
        var click = new RadioButton { Content = "Kliknutie = štart / pauza", IsChecked = !p.HoldToPlay, GroupName = "pedalmode", Margin = new Thickness(0, 2, 0, 0) };
        h.Children.Add(hold); h.Children.Add(click);
        _commit.Add(() => p.HoldToPlay = hold.IsChecked == true);

        var backs = new[] { 0.0, 1, 1.5, 2, 3 };
        Combo(h, "Pri pauze sa vrátiť späť", backs.Select(b => b == 0 ? "nie" : $"o {b:0.#} s").ToArray(), Array.IndexOf(backs, p.BackOnPauseSeconds), i => p.BackOnPauseSeconds = backs[Math.Max(0, i)]);
        var seeks = new[] { 2.0, 3, 5, 10 };
        Combo(h, "Skok späť / dopredu", seeks.Select(x => $"{x:0} s").ToArray(), Array.IndexOf(seeks, p.SeekSeconds), i => p.SeekSeconds = seeks[Math.Max(0, i)]);

        h.Children.Add(Label("Klávesy namiesto pedála (v okne programu; držanie klávesu = držanie pedála)"));
        var keys = new[] { "", "F6", "F7", "F8", "F9", "F10", "F11", "F12" };
        string[] titles = keys.Select(k => k.Length == 0 ? "vypnuté" : k).ToArray();
        var grid = new StackPanel { Orientation = Orientation.Horizontal };
        ComboBox KeyCombo(string label, string val, Action<string> set)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
            sp.Children.Add(new TextBlock { Text = label, FontSize = 12, Foreground = (Brush)FindResource("Mut") });
            var c = new ComboBox { Width = 90 };
            foreach (var t in titles) c.Items.Add(t);
            c.SelectedIndex = Math.Max(0, Array.IndexOf(keys, val));
            sp.Children.Add(c); grid.Children.Add(sp);
            _commit.Add(() => set(keys[Math.Max(0, c.SelectedIndex)]));
            return c;
        }
        KeyCombo("Späť", p.KeyRewind, v => p.KeyRewind = v);
        KeyCombo("Prehrať / pauza", p.KeyPlay, v => p.KeyPlay = v);
        KeyCombo("Dopredu", p.KeyForward, v => p.KeyForward = v);
        h.Children.Add(grid);
        _commit.Add(() =>
        {
            var d = Dev();
            if (d == null) { p.Enabled = false; return; }
            p.VendorId = d.VendorId; p.ProductId = d.ProductId; p.DeviceName = d.Name;
        });
    }
}
