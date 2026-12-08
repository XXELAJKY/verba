using System;
using NAudio.Wave;

namespace ViaVerba.Services;

/// <summary>Priebeh zvuku pre prehrávač: maximum hlasitosti v N úsekoch (0–1), normalizované.</summary>
public static class Waveform
{
    public static float[] Peaks(string path, int buckets)
    {
        using var r = new AudioFileReader(path);
        long total = r.Length / (r.WaveFormat.BitsPerSample / 8);
        if (total <= 0) return Array.Empty<float>();
        var peaks = new float[buckets];
        long per = Math.Max(1, total / buckets);
        var buf = new float[8192];
        long idx = 0; int n;
        while ((n = r.Read(buf, 0, buf.Length)) > 0)
        {
            for (int i = 0; i < n; i++, idx++)
            {
                int b = (int)Math.Min(buckets - 1, idx / per);
                float v = Math.Abs(buf[i]);
                if (v > peaks[b]) peaks[b] = v;
            }
        }
        float max = 0; foreach (var p in peaks) max = Math.Max(max, p);
        if (max > 0) for (int i = 0; i < peaks.Length; i++) peaks[i] = Math.Min(1f, peaks[i] / max);
        return peaks;
    }
}
