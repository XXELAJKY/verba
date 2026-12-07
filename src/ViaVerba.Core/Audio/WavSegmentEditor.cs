using NAudio.Wave;

namespace ViaVerba.Audio;

public enum RecordMode { Overwrite, Insert, Append }

/// <summary>Zlucuje novo nahraty usek do hlavneho WAV (prepisat od pozicie, vlozit, pripojit). Hlavny subor je po kazdej operacii platny WAV.</summary>
public static class WavSegmentEditor
{
    /// <returns>Dlzka vlozeneho useku v bajtoch.</returns>
    public static long Merge(string mainPath, string recPath, long startBytes, RecordMode mode)
    {
        var tmp = mainPath + ".new";
        long recLen;
        using (var main = new WaveFileReader(mainPath))
        using (var rec = new WaveFileReader(recPath))
        {
            long total = main.Length; int ba = main.WaveFormat.BlockAlign;
            recLen = rec.Length;
            long start = mode == RecordMode.Append ? total : Math.Min(Math.Max(0, startBytes), total) / ba * ba;
            long tail = mode == RecordMode.Overwrite ? Math.Min(total, start + recLen) : start;
            using var w = new WaveFileWriter(tmp, main.WaveFormat);
            Copy(main, 0, start, w); Copy(rec, 0, recLen, w); Copy(main, tail, total - tail, w);
        }
        File.Move(tmp, mainPath, true);
        return recLen;
    }

    /// <summary>Zapise, odkial a ako sa prave nahrava (kvoli obnove po pade).</summary>
    public static void WriteSegInfo(string mainPath, long startBytes, RecordMode mode) =>
        File.WriteAllText(mainPath + ".seg", $"{startBytes};{mode}");

    /// <summary>Po pade programu: zluci nedokonceny usek (.rec) do diktatu podla .seg. Vrati true, ak sa nieco obnovilo.</summary>
    public static bool Recover(string mainPath)
    {
        var rec = mainPath + ".rec"; var seg = mainPath + ".seg";
        bool done = false;
        if (File.Exists(rec))
        {
            long start = long.MaxValue; var mode = RecordMode.Append;
            try
            {
                var parts = File.ReadAllText(seg).Split(';');
                start = long.Parse(parts[0]); mode = Enum.Parse<RecordMode>(parts[1]);
            }
            catch { }
            try
            {
                long len; using (var r = new WaveFileReader(rec)) len = r.Length;
                if (len > 0) { Merge(mainPath, rec, start == long.MaxValue ? 0 : start, start == long.MaxValue ? RecordMode.Append : mode); done = true; }
            }
            catch { }
            try { File.Delete(rec); } catch { }
        }
        try { File.Delete(seg); } catch { }
        try { File.Delete(mainPath + ".new"); } catch { }
        return done;
    }

    private static void Copy(WaveFileReader r, long from, long count, WaveFileWriter w)
    {
        r.Position = from; var buf = new byte[65536];
        while (count > 0) { int n = r.Read(buf, 0, (int)Math.Min(buf.Length, count)); if (n <= 0) break; w.Write(buf, 0, n); count -= n; }
    }
}
