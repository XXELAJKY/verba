using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ViaVerba.Services;

public class GlobalHotkeyService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private HwndSource? _source;
    private IntPtr _handle;
    public event Action<int>? HotkeyPressed;

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public void Register(Window window)
    {
        var helper = new WindowInteropHelper(window);
        _handle = helper.Handle;
        _source = HwndSource.FromHwnd(_handle);
        _source?.AddHook(HwndHook);
        uint mods = MOD_CONTROL | MOD_ALT;
        for (uint i = 0; i < 5; i++) RegisterHotKey(_handle, (int)(i + 1), mods, 0x70 + i);
    }

    private IntPtr HwndHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY) { HotkeyPressed?.Invoke(wParam.ToInt32()); handled = true; }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_handle != IntPtr.Zero) for (int id = 1; id <= 5; id++) UnregisterHotKey(_handle, id);
        _source?.RemoveHook(HwndHook);
    }
}
