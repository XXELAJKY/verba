using System;
using System.Collections.Generic;
using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using ViaVerba.Audio;

namespace ViaVerba.Services;

public enum EngineMode { Idle, Recording, Playing, PausedRecording, PausedPlaying }

public class AudioEngineService : IDisposable
{
    private WaveInEvent? _waveIn;
    private WaveFileWriter? _tempWriter;
    private readonly object _lock = new();
    private string? _sessionPath, _recTemp;
    private WaveFormat? _fmt;
    private int _deviceIndex;
    private long _recStartBytes, _mainTotalBytes;
    private RecordMode _segMode;
    private long _sinceFlush;
    private WaveOutEvent? _waveOut;
    private AudioFileReader? _audioReader;
    private float _playbackSpeed = 1.0f;
    private TempoSampleProvider? _tempo;

    public EngineMode Mode { get; private set; } = EngineMode.Idle;
    public float CurrentLevel { get; private set; }
    public float PlaybackSpeed => _playbackSpeed;
    public event Action? StateChanged;
    public event Action? PlaybackCompleted;
    /// <summary>Nahraté PCM dáta (pre živý prepis). Volá sa z vlákna nahrávania.</summary>
    public event Action<byte[], int>? AudioCaptured;
    /// <summary>V relácii sa nahrávalo inde ako na koniec (prepísanie alebo vloženie): živý prepis už nezodpovedá nahrávke.</summary>
    public bool SessionEditedInside { get; private set; }
    public WaveFormat? SessionFormat => _fmt;

    /// <summary>Vystupne zariadenie: -1 = predvoleny vystup Windows.</summary>
    public int OutputDevice { get; private set; } = -1;

    public static List<string> GetOutputDevices()
    {
        var list = new List<string>();
        for (int i = 0; i < WaveOut.DeviceCount; i++) list.Add(WaveOut.GetCapabilities(i).ProductName);
        return list;
    }

    /// <summary>Prepne vystup; pri prehravani pokracuje z tej istej pozicie na novom zariadeni.</summary>
    public void SetOutputDevice(int device)
    {
        if (device == OutputDevice) return;
        OutputDevice = device;
        if (_audioReader == null || _waveOut == null) return;
        if (Mode == EngineMode.Playing) StartPlayback();
        else if (Mode == EngineMode.PausedPlaying) { StartPlayback(play: false); }
    }

    public static List<string> GetInputDevices()
    {
        var list = new List<string>();
        for (int i = 0; i < WaveInEvent.DeviceCount; i++)
            list.Add($"{i}: {WaveInEvent.GetCapabilities(i).ProductName}");
        if (list.Count == 0) list.Add("0: Predvoleny mikrofon Windows");
        return list;
    }

    public bool HasSession => _sessionPath != null;
    public RecordMode RecMode { get; set; } = RecordMode.Overwrite;

    public TimeSpan CurrentPosition
    {
        get
        {
            if (Mode == EngineMode.Recording)
                return Bytes((_recStartBytes + (_tempWriter?.Length ?? 0)));
            return _audioReader?.CurrentTime ?? TimeSpan.Zero;
        }
    }

    public TimeSpan TotalDuration
    {
        get
        {
            if (Mode == EngineMode.Recording)
            {
                long w = _tempWriter?.Length ?? 0;
                return Bytes(_segMode == RecordMode.Overwrite ? Math.Max(_mainTotalBytes, _recStartBytes + w) : _mainTotalBytes + w);
            }
            return _audioReader?.TotalTime ?? TimeSpan.Zero;
        }
    }

    private TimeSpan Bytes(long b) => _fmt == null || _fmt.AverageBytesPerSecond == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds((double)b / _fmt.AverageBytesPerSecond);
    private long ToBytes(TimeSpan t) { if (_fmt == null) return 0; long b = (long)(t.TotalSeconds * _fmt.AverageBytesPerSecond); return b / _fmt.BlockAlign * _fmt.BlockAlign; }

    /// <summary>Zacne novu relaciu diktatu: prazdny WAV a nahravanie. Relacia trva az do StopAll (Ukoncit diktat).</summary>
    public void BeginSession(string targetWavPath, int deviceIndex, int sampleRate, int channels)
    {
        StopAll();
        Directory.CreateDirectory(Path.GetDirectoryName(targetWavPath)!);
        _fmt = new WaveFormat(sampleRate, 16, channels);
        using (new WaveFileWriter(targetWavPath, _fmt)) { }
        _sessionPath = targetWavPath; _deviceIndex = deviceIndex; SessionEditedInside = false;
        try { RecordHere(); }
        catch { _sessionPath = null; throw; }
    }

    /// <summary>Zalozi novy prazdny diktat BEZ nahravania: relacia je pozastavena na zaciatku, nahravanie zacne az RecordHere (REC).</summary>
    public void BeginSessionPaused(string targetWavPath, int deviceIndex, int sampleRate, int channels)
    {
        StopAll();
        Directory.CreateDirectory(Path.GetDirectoryName(targetWavPath)!);
        _fmt = new WaveFormat(sampleRate, 16, channels);
        using (new WaveFileWriter(targetWavPath, _fmt)) { }
        _sessionPath = targetWavPath; _deviceIndex = deviceIndex; SessionEditedInside = false;
        try { _audioReader = new AudioFileReader(targetWavPath); } catch { _audioReader = null; }
        Mode = EngineMode.PausedRecording;
        StateChanged?.Invoke();
    }

    /// <summary>Otvori existujuci rozpracovany diktat (napr. po pade programu) ako pozastavenu relaciu.</summary>
    public void OpenSession(string wavPath, int deviceIndex)
    {
        StopAll();
        WavSegmentEditor.Recover(wavPath);
        using (var r = new WaveFileReader(wavPath)) _fmt = r.WaveFormat;
        _sessionPath = wavPath; _deviceIndex = deviceIndex; SessionEditedInside = true;
        _audioReader = new AudioFileReader(wavPath);
        _audioReader.CurrentTime = _audioReader.TotalTime;
        Mode = EngineMode.PausedRecording;
        StateChanged?.Invoke();
    }

    /// <summary>Nahrava od aktualnej pozicie (podla RecMode: prepisat, vlozit, pripojit na koniec).</summary>
    public void RecordHere()
    {
        if (_sessionPath == null || _fmt == null || Mode == EngineMode.Recording) return;
        long pos = 0;
        if (_audioReader != null) pos = ToBytes(_audioReader.CurrentTime);
        StopPlaybackOnly();
        long total; using (var r = new WaveFileReader(_sessionPath)) total = r.Length;
        _mainTotalBytes = total;
        _segMode = RecMode;
        _recStartBytes = _segMode == RecordMode.Append ? total : Math.Min(pos, total);
        if (_recStartBytes < total - (_fmt.AverageBytesPerSecond / 4)) SessionEditedInside = true;

        _recTemp = _sessionPath + ".rec";
        WavSegmentEditor.WriteSegInfo(_sessionPath, _recStartBytes, _segMode);
        _tempWriter = new WaveFileWriter(_recTemp, _fmt);
        _sinceFlush = 0;
        _waveIn = new WaveInEvent
        {
            DeviceNumber = Math.Max(0, Math.Min(_deviceIndex, Math.Max(0, WaveInEvent.DeviceCount - 1))),
            WaveFormat = _fmt,
            BufferMilliseconds = 50
        };
        _waveIn.DataAvailable += (_, e) =>
        {
            lock (_lock)
            {
                if (_tempWriter == null) return;
                _tempWriter.Write(e.Buffer, 0, e.BytesRecorded);
                _sinceFlush += e.BytesRecorded;
                if (_sinceFlush >= _fmt!.AverageBytesPerSecond) { _tempWriter.Flush(); _sinceFlush = 0; }   // hlavicka WAV aktualna aj pri pade
            }
            try { AudioCaptured?.Invoke(e.Buffer, e.BytesRecorded); } catch { }
            float max = 0f;
            for (int i = 0; i + 1 < e.BytesRecorded; i += 2)
            {
                short s = (short)(e.Buffer[i] | (e.Buffer[i + 1] << 8));
                float abs = Math.Abs(s / 32768f);
                if (abs > max) max = abs;
            }
            CurrentLevel = max;
        };
        Mode = EngineMode.Recording;
        _waveIn.StartRecording();
        StateChanged?.Invoke();
    }

    private void StopPlaybackOnly()
    {
        var wo = _waveOut; _waveOut = null;
        if (Mode is EngineMode.Playing or EngineMode.PausedPlaying) Mode = EngineMode.Idle;
        if (wo != null) { try { wo.Stop(); } catch { } wo.Dispose(); }
        _audioReader?.Dispose(); _audioReader = null; _tempo = null;
    }

    /// <summary>Ukonci aktualny usek nahravania, zlucit ho do hlavneho WAV a otvori prehravac na pozicii za nahratym usekom.</summary>
    private void FinishSegment()
    {
        if (_waveIn != null) { try { _waveIn.StopRecording(); } catch { } _waveIn.Dispose(); _waveIn = null; }
        long recLen;
        lock (_lock) { recLen = _tempWriter?.Length ?? 0; _tempWriter?.Dispose(); _tempWriter = null; }
        CurrentLevel = 0;
        if (_sessionPath == null || _recTemp == null) return;
        WavSegmentEditor.Merge(_sessionPath, _recTemp, _recStartBytes, _segMode);
        try { File.Delete(_recTemp); } catch { }
        try { File.Delete(_sessionPath + ".seg"); } catch { }
        _recTemp = null;
        _audioReader = new AudioFileReader(_sessionPath);
        _audioReader.CurrentTime = Bytes(_recStartBytes + recLen) > _audioReader.TotalTime ? _audioReader.TotalTime : Bytes(_recStartBytes + recLen);
    }

    public void Pause()
    {
        if (Mode == EngineMode.Recording) { FinishSegment(); Mode = EngineMode.PausedRecording; StateChanged?.Invoke(); }
        else if (Mode == EngineMode.Playing) { _waveOut?.Pause(); CurrentLevel = 0; Mode = EngineMode.PausedPlaying; StateChanged?.Invoke(); }
    }

    /// <summary>Prehra rozpracovany diktat od aktualnej pozicie.</summary>
    public void PlaySession()
    {
        if (_sessionPath == null || _audioReader == null || Mode == EngineMode.Recording) return;
        if (Mode == EngineMode.PausedPlaying && _waveOut != null) { _waveOut.Play(); Mode = EngineMode.Playing; StateChanged?.Invoke(); return; }
        if (_audioReader.CurrentTime >= _audioReader.TotalTime - TimeSpan.FromMilliseconds(100)) _audioReader.CurrentTime = TimeSpan.Zero;
        StartPlayback();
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
        StartPlayback();
    }

    private void StartPlayback(bool play = true)
    {
        var old = _waveOut; _waveOut = null;
        if (old != null) { Mode = EngineMode.Idle; try { old.Stop(); } catch { } old.Dispose(); }
        _tempo = new TempoSampleProvider(_audioReader!) { Tempo = _playbackSpeed };
        var meter = new MeteringSampleProvider(_tempo);
        meter.StreamVolume += (_, e) => { CurrentLevel = e.MaxSampleValues.Length > 0 ? e.MaxSampleValues[0] : 0f; };

        var wo = new WaveOutEvent { DeviceNumber = OutputDevice };
        _waveOut = wo;
        _waveOut.Init(meter);
        _waveOut.PlaybackStopped += (_, _) =>
        {
            if (!ReferenceEquals(wo, _waveOut)) return;   // stary vystup po prepnuti
            if (Mode == EngineMode.Playing)
            {
                Mode = HasSession ? EngineMode.PausedRecording : EngineMode.Idle;
                CurrentLevel = 0;
                StateChanged?.Invoke();
                PlaybackCompleted?.Invoke();
            }
        };
        if (!play) { Mode = EngineMode.PausedPlaying; StateChanged?.Invoke(); return; }
        _waveOut.Play();
        Mode = EngineMode.Playing;
        StateChanged?.Invoke();
    }

    public void SeekRelative(double deltaSeconds)
    {
        if (_audioReader == null || Mode == EngineMode.Recording) return;
        var target = _audioReader.CurrentTime + TimeSpan.FromSeconds(deltaSeconds);
        if (target < TimeSpan.Zero) target = TimeSpan.Zero;
        if (target > _audioReader.TotalTime) target = _audioReader.TotalTime;
        _audioReader.CurrentTime = target;
        _tempo?.Reset();
        StateChanged?.Invoke();
    }

    public void SeekAbsolute(TimeSpan position)
    {
        if (_audioReader == null || Mode == EngineMode.Recording) return;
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
        if (Mode == EngineMode.Recording) { try { FinishSegment(); } catch { } }
        string? finished = _sessionPath;
        if (_waveIn != null) { try { _waveIn.StopRecording(); } catch { } _waveIn.Dispose(); _waveIn = null; }
        lock (_lock) { try { _tempWriter?.Dispose(); } catch { } _tempWriter = null; }
        if (_recTemp != null) { try { File.Delete(_recTemp); } catch { } _recTemp = null; }
        if (_waveOut != null) { try { _waveOut.Stop(); } catch { } _waveOut.Dispose(); _waveOut = null; }
        if (_audioReader != null) { _audioReader.Dispose(); _audioReader = null; }
        _tempo = null; _sessionPath = null;
        CurrentLevel = 0;
        Mode = EngineMode.Idle;
        StateChanged?.Invoke();
        return finished;
    }

    public void Dispose() => StopAll();
}
