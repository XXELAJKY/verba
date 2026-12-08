using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ViaVerba.Hid;

namespace ViaVerba;

/// <summary>
/// Sprievodca pedálom (ako Via.Scripta): „Stlačte pedál, ktorým chcete PREHRÁVAŤ“ → „…SKOK SPÄŤ“ → „…SKOK DOPREDU“.
/// Netreba vedieť, ktorý bajt pedál posiela. Ak pedál už má inú funkciu, upozorní.
/// </summary>
public class PedalWizardWindow : Window
{
    private readonly HidDeviceListener _listener = new();
    private readonly PedalAction[] _steps;
    private readonly Dictionary<PedalAction, (int Byte, byte Mask)> _learned = new();
    private readonly Dictionary<(int, byte), PedalAction> _existing;
    private readonly TextBlock _title = new() { FontSize = 20, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) };
    private readonly TextBlock _info = new() { TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0x5F, 0x6F, 0x7C)) };
    private readonly TextBlock _stepNo = new() { Foreground = new SolidColorBrush(Color.FromRgb(0x2C, 0x74, 0x89)), FontWeight = FontWeights.SemiBold };
    private byte[] _prev = Array.Empty<byte>();
    private int _step;
    public IReadOnlyDictionary<PedalAction, (int Byte, byte Mask)> Learned => _learned;

    public PedalWizardWindow(HidDeviceInfo device, PedalAction[] steps, IEnumerable<PedalBinding> existing)
    {
        _steps = steps;
        _existing = existing.Where(b => !steps.Contains(b.Action)).ToDictionary(b => (b.ByteIndex, b.Mask), b => b.Action);
        Title = "Nastavenie pedála"; Width = 460; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; Background = Brushes.White;
        var sp = new StackPanel { Margin = new Thickness(20) };
        sp.Children.Add(_stepNo); sp.Children.Add(_title); sp.Children.Add(_info);
        sp.Children.Add(new TextBlock { Text = "Zariadenie: " + device.Name + $" (VID {device.VendorId:X4}, PID {device.ProductId:X4})", FontSize = 11.5, Foreground = Brushes.Gray, Margin = new Thickness(0, 12, 0, 0) });
        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var skip = new Button { Content = "Preskočiť krok", Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line"), Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Zrušiť", Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line"), IsCancel = true };
        skip.Click += (_, _) => Next();
        btns.Children.Add(skip); btns.Children.Add(cancel);
        sp.Children.Add(btns);
        Content = sp;
        _listener.ReportReceived += r => Dispatcher.BeginInvoke(() => OnReport(r));
        _listener.Error += m => Dispatcher.BeginInvoke(() => _info.Text = m);
        Loaded += (_, _) => { if (!_listener.Start(device.Path)) _info.Text = "Pedál sa nepodarilo otvoriť. Zatvorte iné programy, ktoré ho používajú (napr. ODMS, DSS Player)."; };
        Closed += (_, _) => _listener.Dispose();
        ShowStep();
    }

    private static string Verb(PedalAction a) => a switch
    {
        PedalAction.Play => "PREHRÁVAŤ", PedalAction.Rewind => "SKOK SPÄŤ", PedalAction.FastForward => "SKOK DOPREDU",
        PedalAction.Done => "HOTOVÉ (uložiť)", PedalAction.SaveDraft => "ULOŽIŤ ROZPRACOVANÉ", _ => a.ToString()
    };

    private void ShowStep()
    {
        if (_step >= _steps.Length) { DialogResult = _learned.Count > 0; return; }
        _stepNo.Text = _steps.Length > 1 ? $"Krok {_step + 1} z {_steps.Length}" : "Priradiť funkciu";
        _title.Text = $"Stlačte pedál, ktorým chcete {Verb(_steps[_step])}";
        _info.Text = "Stlačte a pustite pedál.";
    }

    private void Next() { _step++; ShowStep(); }

    private void OnReport(byte[] report)
    {
        var prev = _prev; _prev = report;
        if (_step >= _steps.Length) return;
        var bits = HidButtonMapper.NewlySetBits(prev, report);
        if (bits.Count == 0) return;
        var key = bits[0];
        var inWizard = _learned.FirstOrDefault(x => x.Value == key);
        if (inWizard.Value == key && _learned.ContainsKey(inWizard.Key))
        {
            _info.Text = $"Tento pedál už má funkciu {PedalSettings.ActionTitle(inWizard.Key)}. Stlačte iný pedál.";
            return;
        }
        if (_existing.TryGetValue(key, out var other))
            _info.Text = $"Pozor: pedál mal funkciu {PedalSettings.ActionTitle(other)}, nahradí sa.";
        _learned[_steps[_step]] = key;
        Next();
    }
}
