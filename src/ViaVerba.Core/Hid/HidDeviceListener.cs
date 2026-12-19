using HidSharp;

namespace ViaVerba.Hid;

public record HidDeviceInfo(int VendorId, int ProductId, string Name, string Path)
{
    /// <summary>Kratky kluc rozhrania z cesty zariadenia (mi_00, mi_07&amp;col02 ...); sluzi na rozlisenie viacerych HID rozhrani jedneho mikrofonu.</summary>
    public string Source => HidSources.KeyOf(Path);
}

/// <summary>Len cita: vypis popisu HID sprav (report descriptor) zariadenia. Z neho sa vidi, ci ma mikrofon vystupnu spravu pre LED.</summary>
public static class HidDescriptorDump
{
    public static string Describe(HidDeviceInfo info)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"== VID {info.VendorId:X4} PID {info.ProductId:X4}  {info.Source}  {info.Name}");
        try
        {
            var dev = DeviceList.Local.GetHidDevices().FirstOrDefault(d => d.DevicePath == info.Path);
            if (dev == null) { sb.AppendLine("  zariadenie sa uz nenaslo"); return sb.ToString(); }
            sb.AppendLine($"  max dlzka sprav: vstup {dev.GetMaxInputReportLength()} B, vystup {dev.GetMaxOutputReportLength()} B, feature {dev.GetMaxFeatureReportLength()} B");
            var rd = dev.GetReportDescriptor();
            void Dump(string kind, System.Collections.Generic.IEnumerable<HidSharp.Reports.Report> reps)
            {
                foreach (var r in reps)
                {
                    sb.AppendLine($"  {kind} id={r.ReportID} dlzka={r.Length} B");
                    foreach (var di in r.DataItems)
                    {
                        var us = string.Join(" ", di.Usages.GetAllValues().Take(12).Select(u => $"{(u >> 16):X4}:{(u & 0xFFFF):X4}"));
                        sb.AppendLine($"      {(di.IsConstant ? "const" : di.IsVariable ? "var" : "arr")} {di.ElementCount}x{di.ElementBits}b  usage {us}");
                    }
                }
            }
            Dump("VSTUP", rd.InputReports); Dump("VYSTUP", rd.OutputReports); Dump("FEATURE", rd.FeatureReports);
            if (!rd.OutputReports.Any()) sb.AppendLine("  (ziadna vystupna sprava: LED sa cez toto rozhranie nastavit neda)");
        }
        catch (Exception ex) { sb.AppendLine("  popis sa nepodarilo nacitat: " + ex.Message); }
        return sb.ToString();
    }
}

public static class HidSources
{
    public static string KeyOf(string path)
    {
        var m = System.Text.RegularExpressions.Regex.Match(path ?? "", @"(mi_[0-9a-f]+)(&col[0-9a-f]+)?", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return m.Success ? m.Value.ToLowerInvariant() : "main";
    }
}

/// <summary>Pocuva naraz vsetky otvoritelne HID rozhrania jedneho mikrofonu (tlacidla byvaju na inom rozhrani nez klavesnica/mys).</summary>
public sealed class HidMultiListener : IDisposable
{
    private readonly List<(HidDeviceListener L, string Src)> _ls = new();
    public event Action<string, byte[]>? ReportReceived;
    public event Action<string>? Error;
    /// <summary>Kolko rozhrani sa podarilo otvorit / kolko ich bolo.</summary>
    public int Opened { get; private set; }
    public bool IsOpen => _ls.Count > 0;
    public int Total { get; private set; }

    public static IReadOnlyList<HidDeviceInfo> ListFor(HidButtonProfile p) =>
        HidDeviceListener.ListDevices().Where(d => p.MatchesVendor(d.VendorId)).ToList();

    public int Start(IEnumerable<HidDeviceInfo> devs)
    {
        Stop(); Opened = 0; Total = 0;
        foreach (var d in devs)
        {
            Total++;
            var l = new HidDeviceListener(); var src = d.Source;
            l.ReportReceived += r => ReportReceived?.Invoke(src, r);
            if (l.Start(d.Path)) { _ls.Add((l, src)); Opened++; } else l.Dispose();
        }
        if (Opened == 0 && Total > 0) Error?.Invoke("Ziadne rozhranie mikrofonu sa nepodarilo otvorit (drzi ho iny program?).");
        return Opened;
    }

    public void Stop() { foreach (var (l, _) in _ls) l.Dispose(); _ls.Clear(); }
    public void Dispose() => Stop();
}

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
