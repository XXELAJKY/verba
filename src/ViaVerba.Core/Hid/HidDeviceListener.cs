using HidSharp;

namespace ViaVerba.Hid;

public record HidDeviceInfo(int VendorId, int ProductId, string Name, string Path);

/// <summary>Cita HID reporty z mikrofonu na pozadi. Vsetko, co vyrobca neposkytuje, sa uci (HidButtonMapper.NewlySetBits).</summary>
public sealed class HidDeviceListener : IDisposable
{
    private CancellationTokenSource? _cts;
    private HidStream? _stream;

    public event Action<byte[]>? ReportReceived;
    public event Action<string>? Error;
    public bool IsRunning => _cts is { IsCancellationRequested: false };

    public static IReadOnlyList<HidDeviceInfo> ListDevices(int vendorId = 0)
    {
        var list = new List<HidDeviceInfo>();
        foreach (var d in vendorId == 0 ? DeviceList.Local.GetHidDevices() : DeviceList.Local.GetHidDevices(vendorId))
        {
            string name;
            try { name = d.GetProductName(); } catch { name = "HID zariadenie"; }
            list.Add(new HidDeviceInfo(d.VendorID, d.ProductID, name, d.DevicePath));
        }
        return list;
    }

    public bool Start(string devicePath)
    {
        Stop();
        var dev = DeviceList.Local.GetHidDevices().FirstOrDefault(d => d.DevicePath == devicePath);
        if (dev is null || !dev.TryOpen(out var stream)) { Error?.Invoke("Zariadenie sa nepodarilo otvorit (mozno ho drzi iny program, napr. ODMS)."); return false; }
        _stream = stream;
        stream.ReadTimeout = Timeout.Infinite;
        var cts = _cts = new CancellationTokenSource();
        var len = Math.Max(1, dev.GetMaxInputReportLength());
        Task.Run(() =>
        {
            var buf = new byte[len];
            try
            {
                while (!cts.IsCancellationRequested)
                {
                    int n = stream.Read(buf, 0, buf.Length);
                    if (n > 0) ReportReceived?.Invoke(buf.AsSpan(0, n).ToArray());
                }
            }
            catch (Exception ex) when (!cts.IsCancellationRequested) { Error?.Invoke("Spojenie s mikrofonom sa prerusilo: " + ex.Message); }
        });
        return true;
    }

    public void Stop()
    {
        _cts?.Cancel(); _cts = null;
        try { _stream?.Dispose(); } catch { }
        _stream = null;
    }

    public void Dispose() => Stop();
}
