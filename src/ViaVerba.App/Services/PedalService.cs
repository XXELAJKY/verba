using System;
using System.Linq;
using ViaVerba.Hid;

namespace ViaVerba.Services;

/// <summary>Číta zvolený pedál (HID) a hlási stlačenia a pustenia funkcií podľa nastavenia.</summary>
public sealed class PedalService : IDisposable
{
    private readonly HidDeviceListener _listener = new();
    private PedalMapper? _mapper;
    public event Action<PedalAction, bool>? Pedal;
    public event Action<string>? Error;
    public HidDeviceInfo? Device { get; private set; }

    public PedalService()
    {
        _listener.ReportReceived += r => { var m = _mapper; if (m == null) return; foreach (var e in m.Process(r)) Pedal?.Invoke(e.Action, e.Pressed); };
        _listener.Error += m => Error?.Invoke(m);
    }

    /// <summary>Zariadenie pedála podľa nastavenia (VID, PID; PID 0 = prvé zariadenie výrobcu).</summary>
    public static HidDeviceInfo? Find(PedalSettings p)
    {
        try { return HidDeviceListener.ListDevices(p.VendorId).FirstOrDefault(d => p.ProductId == 0 || d.ProductId == p.ProductId); }
        catch { return null; }
    }

    public bool Start(PedalSettings p)
    {
        Stop();
        if (!p.Enabled || !p.IsConfigured) return false;
        Device = Find(p);
        if (Device == null) return false;
        _mapper = new PedalMapper(p.Bindings.ToList());
        return _listener.Start(Device.Path);
    }

    public void Stop() { _listener.Stop(); _mapper = null; Device = null; }
    public void Dispose() => Stop();
}
