using System;
using System.IO;
using NAudio.Wave;

namespace ViaVerba.Services;

/// <summary>Prehrávanie nahrávky v karte Prepis (nezávislé od diktovania). Po pauze voliteľne späť o 2 s.</summary>
public sealed class TranscriptPlayer : IDisposable
{
    private WaveOutEvent? _out;
    private AudioFileReader? _reader;
    private TempoSampleProvider? _tempo;
    private double _speed = 1.0;
    public string? File { get; private set; }
    public bool Playing => _out?.PlaybackState == PlaybackState.Playing;
    /// <summary>Pri pauze krok späť (s), aby bolo počuť posledné slovo znova (ako vo Via.Scripta).</summary>
    public double BackOnPauseSeconds { get; set; } = 2;
    /// <summary>O koľko sa posledná pauza vrátila (na zobrazenie „Pauza (−2 s)“).</summary>
    public double LastBack { get; private set; }
    public Func<int> OutputDevice { get; set; } = () => -1;
    public event Action? StateChanged;

    public TimeSpan Position => _reader?.CurrentTime ?? TimeSpan.Zero;
    public TimeSpan Length => _reader?.TotalTime ?? TimeSpan.Zero;

    public bool Load(string? path)
    {
        Stop();
        if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) { File = null; StateChanged?.Invoke(); return false; }
        _reader = new AudioFileReader(path); File = path;
        StateChanged?.Invoke();
        return true;
    }

    public void Toggle()
    {
        if (_reader == null) return;
        if (Playing) { Pause(); return; }
        Play();
    }

    public void Play()
    {
        if (_reader == null || Playing) return;
        LastBack = 0;
        if (_reader.CurrentTime >= _reader.TotalTime - TimeSpan.FromMilliseconds(100)) _reader.CurrentTime = TimeSpan.Zero;
        if (_out == null)
        {
            _tempo = new TempoSampleProvider(_reader) { Tempo = _speed };
            _out = new WaveOutEvent { DeviceNumber = OutputDevice() };
            _out.Init(_tempo);
            _out.PlaybackStopped += (_, _) => StateChanged?.Invoke();
        }
        _out.Play();
        StateChanged?.Invoke();
    }

    public void Pause()
    {
        if (!Playing) return;
        _out!.Pause();
        LastBack = 0;
        if (BackOnPauseSeconds > 0 && _reader != null && _reader.CurrentTime > TimeSpan.Zero)
        {
            LastBack = Math.Min(BackOnPauseSeconds, _reader.CurrentTime.TotalSeconds);
            SeekTo(_reader.CurrentTime.TotalSeconds - BackOnPauseSeconds);
        }
        StateChanged?.Invoke();
    }

    public bool Loaded => _reader != null;

    public void Seek(double deltaSec) => SeekTo((_reader?.CurrentTime ?? TimeSpan.Zero).TotalSeconds + deltaSec);

    public void SeekTo(double sec)
    {
        if (_reader == null) return;
        _reader.CurrentTime = TimeSpan.FromSeconds(Math.Clamp(sec, 0, _reader.TotalTime.TotalSeconds));
        _tempo?.Reset();
        StateChanged?.Invoke();
    }

    public void SetSpeed(double s) { _speed = s; if (_tempo != null) _tempo.Tempo = s; }

    public void Stop()
    {
        if (_out != null) { try { _out.Stop(); } catch { } _out.Dispose(); _out = null; }
        _reader?.Dispose(); _reader = null; _tempo = null;
    }

    public void Dispose() => Stop();
}
