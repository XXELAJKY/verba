using System;
using NAudio.Wave;
using SoundTouch;

namespace ViaVerba.Services;

/// <summary>Zmena rychlosti prehravania bez zmeny vysky tonu (SoundTouch). Tempo 1.0 = povodna rychlost.</summary>
public sealed class TempoSampleProvider : ISampleProvider
{
    private readonly ISampleProvider _src;
    private readonly SoundTouchProcessor _st;
    private readonly float[] _buf;
    private bool _flushed;

    public TempoSampleProvider(ISampleProvider source)
    {
        _src = source;
        _st = new SoundTouchProcessor { SampleRate = source.WaveFormat.SampleRate, Channels = source.WaveFormat.Channels, Tempo = 1.0 };
        _buf = new float[source.WaveFormat.SampleRate * source.WaveFormat.Channels / 5];
    }

    public WaveFormat WaveFormat => _src.WaveFormat;
    public double Tempo { get => _st.Tempo; set => _st.Tempo = Math.Clamp(value, 0.5, 3.0); }

    /// <summary>Po preskoceni v zazname treba zahodit rozpracovane vzorky.</summary>
    public void Reset() { _st.Clear(); _flushed = false; }

    public int Read(float[] buffer, int offset, int count)
    {
        int ch = WaveFormat.Channels, got = 0;
        while (got < count)
        {
            int frames = _st.ReceiveSamples(buffer.AsSpan(offset + got, count - got), (count - got) / ch);
            got += frames * ch;
            if (got >= count) break;
            if (frames > 0) continue;
            if (_flushed) break;
            int read = _src.Read(_buf, 0, _buf.Length);
            if (read == 0) { _st.Flush(); _flushed = true; continue; }
            _st.PutSamples(_buf.AsSpan(0, read), read / ch);
        }
        return got;
    }
}
