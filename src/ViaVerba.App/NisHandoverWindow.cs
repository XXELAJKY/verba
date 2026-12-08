using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ViaVerba.Ai;

namespace ViaVerba;

/// <summary>
/// Odovzdanie textu do NIS: pruh vždy navrchu. Používateľ klikne do poľa v NIS (alebo inom programe) a stlačí Ctrl+Alt+V;
/// text sa vloží tam, kde je kurzor. Po častiach (každé stlačenie ďalšia časť) alebo celý naraz, voliteľne Tab medzi časťami.
/// Spôsob: schránka + Ctrl+V (pôvodná schránka sa obnoví) alebo písanie znak po znaku (SendInput Unicode).
/// </summary>
public class NisHandoverWindow : Window
{
    private const int HotkeyId = 0x5649;   // "VI"
    private readonly List<(string Title, string Text)> _parts;
    private readonly AiSettings _s;
    private int _index;
    private bool _whole;
    private readonly TextBlock _state = new() { Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _next = new() { Foreground = new SolidColorBrush(Color.FromRgb(0xC9, 0xD6, 0xE3)), FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly CheckBox _chkWhole = new() { Content = "Celý text naraz", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
    private HwndSource? _src;
    private bool _busy;
    public bool Delivered { get; private set; }

    public NisHandoverWindow(List<(string Title, string Text)> parts, AiSettings s)
    {
        _parts = parts; _s = s; _whole = !s.NisPartByPart || parts.Count == 1;
        Title = "Via.Verba · odovzdanie do NIS";
        Topmost = true; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = true;
        SizeToContent = SizeToContent.WidthAndHeight; AllowsTransparency = true; Background = Brushes.Transparent;
        ShowActivated = false;

        var root = new Border { Background = new SolidColorBrush(Color.FromRgb(0x15, 0x23, 0x3B)), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(8) };
        root.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 2, Opacity = 0.35 };
        var sp = new StackPanel { Width = 720 };
        var row = new DockPanel();
        Button Btn(string t, string tip, Action a, Brush? bg = null)
        {
            var b = new Button { Content = t, ToolTip = tip, Style = (Style)FindResource("NavBtn"), Margin = new Thickness(4, 0, 0, 0) };
            if (bg != null) b.Background = bg;
            b.Click += (_, _) => a(); DockPanel.SetDock(b, Dock.Right); row.Children.Add(b); return b;
        }
        Btn("✕ Zrušiť", "Zavrieť bez označenia", () => { Delivered = false; Close(); });
        Btn("✓ Hotovo", "Text je v NIS: zapíše sa do histórie prepisu", () => { Delivered = true; Close(); }, new SolidColorBrush(Color.FromRgb(0x3D, 0x8A, 0x73)));
        Btn("↶ Späť", "Ďalšie vloženie vloží znova predchádzajúcu časť", () => { if (_index > 0) _index--; Show2(); });
        Btn("Preskočiť ›", "Preskočiť túto časť (nevložiť)", () => { if (_index < _parts.Count) _index++; Show2(); });
        Btn("⇥ Vložiť", "Kliknite do poľa v NIS a potom sem: vloží text tam, kde je kurzor (rovnako ako Ctrl+Alt+V)", () => _ = DeliverAsync(),
            new SolidColorBrush(Color.FromRgb(0x2F, 0x5D, 0x8A)));
        _chkWhole.IsChecked = _whole;
        _chkWhole.Click += (_, _) => { _whole = _chkWhole.IsChecked == true; _index = 0; Show2(); };
        DockPanel.SetDock(_chkWhole, Dock.Right); row.Children.Add(_chkWhole);
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(new TextBlock { Text = "⇥ NIS", Foreground = new SolidColorBrush(Color.FromRgb(0x8F, 0xD3, 0xB0)), FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(_state);
        row.Children.Add(head);
        sp.Children.Add(row);
        sp.Children.Add(_next);
        sp.Children.Add(new TextBlock
        {
            Text = $"Kliknite do poľa v NIS a potom na ⇥ Vložiť (alebo Ctrl+Alt+V) · {(s.NisMethod == NisPasteMethod.Clipboard ? "vkladá cez schránku" : "píše znak po znaku")}{(s.NisTabBetweenParts ? " · Tab medzi časťami" : "")} · ťahajte za pruh",
            Foreground = new SolidColorBrush(Color.FromRgb(0x8A, 0x9B, 0xAE)), FontSize = 11, Margin = new Thickness(0, 3, 0, 0)
        });
        root.Child = sp;
        Content = root;
        root.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        Loaded += (_, _) =>
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Left + (wa.Width - ActualWidth) / 2; Top = wa.Top + 12;
        };
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            _src = HwndSource.FromHwnd(h); _src.AddHook(Hook);
            if (!RegisterHotKey(h, HotkeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, 0x56))
                _state.Text = "Skratka Ctrl+Alt+V je obsadená iným programom.";
            // pruh nekradne fokus NIS
            SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_NOACTIVATE);
        };
        Closed += (_, _) => { var h = new WindowInteropHelper(this).Handle; UnregisterHotKey(h, HotkeyId); _src?.RemoveHook(Hook); };
        Show2();
    }

    private void Show2()
    {
        if (_whole) { _state.Text = $"Celý text ({_parts.Count} {(_parts.Count == 1 ? "časť" : _parts.Count < 5 ? "časti" : "častí")}) · Ctrl+Alt+V"; _next.Text = Preview(string.Join(" · ", _parts.Select(p => p.Text))); return; }
        if (_index >= _parts.Count) { _state.Text = "Všetky časti sú vložené. ✓ Hotovo"; _next.Text = ""; return; }
        var p = _parts[_index];
        _state.Text = $"{_index + 1}/{_parts.Count}  {(string.IsNullOrEmpty(p.Title) ? "text" : p.Title)}";
        _next.Text = Preview(p.Text);
    }

    private static string Preview(string t) { t = t.Replace('\n', ' '); return t.Length > 110 ? t[..110] + "…" : t; }

    private string PartText((string Title, string Text) p) => _s.NisWithHeadings && p.Title.Length > 0 ? p.Title + "\n" + p.Text : p.Text;

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0312 && wParam.ToInt32() == HotkeyId) { handled = true; _ = DeliverAsync(); }
        return IntPtr.Zero;
    }

    private async Task DeliverAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            await Task.Run(WaitModifiersUp);
            if (_whole)
            {
                for (int i = 0; i < _parts.Count; i++)
                {
                    if (i > 0)
                    {
                        if (_s.NisTabBetweenParts) KeyTap(VK_TAB);
                        else await Insert("\n\n");
                    }
                    await Insert(PartText(_parts[i]));
                }
                _state.Text = "Celý text vložený. ✓ Hotovo, alebo Ctrl+Alt+V znova.";
                _index = 0;
            }
            else if (_index < _parts.Count)
            {
                await Insert(PartText(_parts[_index]));
                _index++;
                if (_s.NisTabBetweenParts && _index < _parts.Count) KeyTap(VK_TAB);
                Show2();
            }
        }
        catch (Exception ex) { _state.Text = "Vloženie sa nepodarilo: " + ex.Message; }
        finally { _busy = false; }
    }

    private async Task Insert(string text)
    {
        text = text.Replace("\r\n", "\n");
        if (_s.NisMethod == NisPasteMethod.Typing) { await Task.Run(() => TypeText(text)); return; }
        IDataObject? old = null;
        try { old = Clipboard.GetDataObject(); } catch { }
        Clipboard.SetDataObject(text.Replace("\n", "\r\n"), true);
        await Task.Delay(60);
        KeyChord(VK_CONTROL, 0x56);
        await Task.Delay(350);   // aplikácia si schránku prečíta
        try { if (old != null) Clipboard.SetDataObject(old, true); } catch { }
    }

    // ----- Win32 -----
    private const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_NOREPEAT = 0x4000;
    private const int GWL_EXSTYLE = -20, WS_EX_NOACTIVATE = 0x08000000;
    private const ushort VK_TAB = 0x09, VK_RETURN = 0x0D, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_SHIFT = 0x10;
    private const uint INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 0x2, KEYEVENTF_UNICODE = 0x4;

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public InputUnion u; }
    [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)] public KEYBDINPUT ki; [FieldOffset(0)] public MOUSEINPUT mi; }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

    private static INPUT Key(ushort vk, ushort scan, uint flags) => new() { type = INPUT_KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags } } };
    private static void Send(params INPUT[] i) => SendInput((uint)i.Length, i, Marshal.SizeOf<INPUT>());

    /// <summary>Počká, kým používateľ pustí Ctrl, Alt a V (inak by sa vložil text s modifikátormi).</summary>
    private static void WaitModifiersUp()
    {
        for (int i = 0; i < 100; i++)
        {
            if ((GetAsyncKeyState(VK_CONTROL) & 0x8000) == 0 && (GetAsyncKeyState(VK_MENU) & 0x8000) == 0 && (GetAsyncKeyState(0x56) & 0x8000) == 0 && (GetAsyncKeyState(VK_SHIFT) & 0x8000) == 0) break;
            Thread.Sleep(20);
        }
        Thread.Sleep(40);
    }

    private static void KeyTap(ushort vk) => Send(Key(vk, 0, 0), Key(vk, 0, KEYEVENTF_KEYUP));
    private static void KeyChord(ushort mod, ushort vk) => Send(Key(mod, 0, 0), Key(vk, 0, 0), Key(vk, 0, KEYEVENTF_KEYUP), Key(mod, 0, KEYEVENTF_KEYUP));

    private static void TypeText(string text)
    {
        foreach (var ch in text)
        {
            if (ch == '\n') KeyTap(VK_RETURN);
            else if (ch == '\t') KeyTap(VK_TAB);
            else Send(Key(0, ch, KEYEVENTF_UNICODE), Key(0, ch, KEYEVENTF_UNICODE | KEYEVENTF_KEYUP));
            Thread.Sleep(4);
        }
    }
}
