using System;
using System.Collections.Generic;
using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace ViaVerba.Services;

public enum EngineMode { Idle, Recording, Playing, PausedRecording, PausedPlaying }

public class AudioEngineService : IDisposable
{
    private WaveInEvent? _waveIn;
    private WaveFileWriter? _waveWriter;
    private WaveOutEvent? _waveOut;
    private AudioFileReader? _audioReader;
    private string? _activeRecordPath;
    private float _playbackSpeed = 1.0f;
    private TempoSampleProvider? _tempo;

    public EngineMode Mode { get; private set; } = EngineMode.Idle;
    public float CurrentLevel { get; private set; }
    public float PlaybackSpeed => _playbackSpeed;
    public event Action? StateChanged;
    public event Action? PlaybackCompleted;

    public static List<string> GetInputDevices()
    {
        var list = new List<string>();
        for (int i = 0; i < WaveInEvent.DeviceCount; i++)
            list.Add($"{i}: {WaveInEvent.GetCapabilities(i).ProductName}");
        if (list.Count == 0) list.Add("0: Predvoleny mikrofon Windows");
        return list;
    }

    public TimeSpan CurrentPosition
    {
        get
        {
            if (Mode is EngineMode.Recording or EngineMode.PausedRecording)
            {
                if (_waveWriter == null || _waveWriter.WaveFormat.AverageBytesPerSecond == 0) return TimeSpan.Zero;
                return TimeSpan.FromSeconds((double)_waveWriter.Length / _waveWriter.WaveFormat.AverageBytesPerSecond);
            }
            return _audioReader?.CurrentTime ?? TimeSpan.Zero;
        }
    }

    public TimeSpan TotalDuration
    {
        get
        {
            if (Mode is EngineMode.Recording or EngineMode.PausedRecording) return CurrentPosition;
            return _audioReader?.TotalTime ?? TimeSpan.Zero;
        }
    }

    public void StartRecording(string targetWavPath, int deviceIndex, int sampleRate, int channels)
    {
        if (Mode == EngineMode.PausedRecording && _waveIn != null)
        {
            _waveIn.StartRecording();
            Mode = EngineMode.Recording;
            StateChanged?.Invoke();
            return;
        }

        StopAll();
        Directory.CreateDirectory(Path.GetDirectoryName(targetWavPath)!);
        _activeRecordPath = targetWavPath;

        var format = new WaveFormat(sampleRate, 16, channels);
        _waveWriter = new WaveFileWriter(targetWavPath, format);

        _waveIn = new WaveInEvent
        {
            DeviceNumber = Math.Max(0, Math.Min(deviceIndex, Math.Max(0, WaveInEvent.DeviceCount - 1))),
            WaveFormat = format,
            BufferMilliseconds = 50
        };

        _waveIn.DataAvailable += (_, e) =>
        {
            if (Mode != EngineMode.Recording || _waveWriter == null) return;
            _waveWriter.Write(e.Buffer, 0, e.BytesRecorded);
            float max = 0f;
            for (int i = 0; i + 1 < e.BytesRecorded; i += 2)
            {
                short s = (short)(e.Buffer[i] | (e.Buffer[i + 1] << 8));
                float abs = Math.Abs(s / 32768f);
                if (abs > max) max = abs;
            }
            CurrentLevel = max;
        };

        _waveIn.StartRecording();
        Mode = EngineMode.Recording;
        StateChanged?.Invoke();
    }

    public void Pause()
    {
        if (Mode == EngineMode.Recording) { _waveIn?.StopRecording(); CurrentLevel = 0; Mode = EngineMode.PausedRecording; StateChanged?.Invoke(); }
        else if (Mode == EngineMode.Playing) { _waveOut?.Pause(); CurrentLevel = 0; Mode = EngineMode.PausedPlaying; StateChanged?.Invoke(); }
    }

    public void Play(string wavPath)
    {
        if (!File.Exists(wavPath)) return;
        if (Mode == EngineMode.PausedPlaying && _waveOut != null && string.Equals(_audioReader?.FileName, wavPath, StringComparison.OrdinalIgnoreCase))
        {
            _waveOut.Play();
            Mode = EngineMode.Playing;
            StateChanged?.Invoke();
            return;
        }

        StopAll();
        _audioReader = new AudioFileReader(wavPath);
        _tempo = new TempoSampleProvider(_audioReader) { Tempo = _playbackSpeed };
        var meter = new MeteringSampleProvider(_tempo);
        meter.StreamVolume += (_, e) => { CurrentLevel = e.MaxSampleValues.Length > 0 ? e.MaxSampleValues[0] : 0f; };

        _waveOut = new WaveOutEvent();
        _waveOut.Init(meter);
        _waveOut.PlaybackStopped += (_, _) =>
        {
            if (Mode == EngineMode.Playing)
            {
                Mode = EngineMode.Idle;
                CurrentLevel = 0;
                StateChanged?.Invoke();
                PlaybackCompleted?.Invoke();
            }
        };
        _waveOut.Play();
        Mode = EngineMode.Playing;
        StateChanged?.Invoke();
    }

    public void SeekRelative(double deltaSeconds)
    {
        if (_audioReader == null) return;
        var target = _audioReader.CurrentTime + TimeSpan.FromSeconds(deltaSeconds);
        if (target < TimeSpan.Zero) target = TimeSpan.Zero;
        if (target > _audioReader.TotalTime) target = _audioReader.TotalTime;
        _audioReader.CurrentTime = target;
        _tempo?.Reset();
        StateChanged?.Invoke();
    }

    public void SeekAbsolute(TimeSpan position)
    {
        if (_audioReader == null) return;
        if (position < TimeSpan.Zero) position = TimeSpan.Zero;
        if (position > _audioReader.TotalTime) position = _audioReader.TotalTime;
        _audioReader.CurrentTime = position;
        _tempo?.Reset();
        StateChanged?.Invoke();
    }

    public void SetPlaybackSpeed(float speed)
    {
        _playbackSpeed = speed;
        if (_tempo != null) _tempo.Tempo = speed;
    }

    public string? StopAll()
    {
        string? finished = _activeRecordPath;
        if (_waveIn != null) { try { _waveIn.StopRecording(); } catch { } _waveIn.Dispose(); _waveIn = null; }
        if (_waveWriter != null) { try { _waveWriter.Flush(); _waveWriter.Dispose(); } catch { } _waveWriter = null; }
        if (_waveOut != null) { try { _waveOut.Stop(); } catch { } _waveOut.Dispose(); _waveOut = null; }
        if (_audioReader != null) { _audioReader.Dispose(); _audioReader = null; }
        _tempo = null;
        _activeRecordPath = null;
        CurrentLevel = 0;
        Mode = EngineMode.Idle;
        StateChanged?.Invoke();
        return finished;
    }

    public void Dispose() => StopAll();
}
