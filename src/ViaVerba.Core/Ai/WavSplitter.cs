using System;
using System.Collections.Generic;
using System.IO;
using NAudio.Wave;

namespace ViaVerba.Ai;

/// <summary>Rozdelí WAV na časti do zadanej veľkosti (Whisper API má limit 25 MB). Časti sú dočasné súbory.</summary>
public static class WavSplitter
{
    public const long WhisperLimit = 24L * 1024 * 1024;

    public static List<string> Split(string wavPath, long maxBytes, string tempDir)
    {
        var res = new List<string>();
        if (new FileInfo(wavPath).Length <= maxBytes) { res.Add(wavPath); return res; }
        Directory.CreateDirectory(tempDir);
        using var r = new WaveFileReader(wavPath);
        long chunk = Math.Max(r.WaveFormat.BlockAlign, (maxBytes - 1024) / r.WaveFormat.BlockAlign * r.WaveFormat.BlockAlign);
        var buf = new byte[Math.Min(chunk, 1 << 20)];
        int idx = 0;
        while (r.Position < r.Length)
        {
            var path = Path.Combine(tempDir, $"{Path.GetFileNameWithoutExtension(wavPath)}_{++idx:00}.wav");
            using (var w = new WaveFileWriter(path, r.WaveFormat))
            {
                long left = chunk;
                while (left > 0)
                {
                    int got = r.Read(buf, 0, (int)Math.Min(buf.Length, left));
                    if (got <= 0) break;
                    w.Write(buf, 0, got); left -= got;
                }
            }
            res.Add(path);
        }
        return res;
    }
}
