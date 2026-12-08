using System;
using System.Text;
using System.Threading.Tasks;
using Microsoft.CognitiveServices.Speech;
using Microsoft.CognitiveServices.Speech.Audio;

namespace ViaVerba.Services;

/// <summary>
/// Živý prepis počas diktovania: Azure Speech real-time (sk-SK, región v EÚ). Zvuk sa posiela z toho istého nahrávania,
/// ktoré ide do WAV (PushAudioInputStream, PCM 16 bit). Text sa skladá z hotových viet a rozpracovaného úseku.
/// </summary>
public interface ILiveTranscriber : IDisposable
{
    event Action<string, string>? TextChanged;
    event Action<string>? Error;
    Task StartAsync();
    void Push(byte[] buffer, int count);
    Task<string> StopAsync();
}

public sealed class LiveTranscriber : ILiveTranscriber
{
    private readonly SpeechRecognizer _rec;
    private readonly PushAudioInputStream _push;
    private readonly StringBuilder _final = new();
    private string _partial = "";
    private readonly object _lock = new();
    public event Action<string, string>? TextChanged;   // (hotový text, rozpracovaný úsek)
    public event Action<string>? Error;
    public bool Running { get; private set; }

    public LiveTranscriber(string key, string region, string language, int sampleRate, int channels)
    {
        var cfg = SpeechConfig.FromSubscription(key, region);
        cfg.SpeechRecognitionLanguage = language;
        cfg.SetProperty(PropertyId.SpeechServiceResponse_PostProcessingOption, "TrueText");
        cfg.OutputFormat = OutputFormat.Simple;
        _push = AudioInputStream.CreatePushStream(AudioStreamFormat.GetWaveFormatPCM((uint)sampleRate, 16, (byte)channels));
        _rec = new SpeechRecognizer(cfg, AudioConfig.FromStreamInput(_push));
        _rec.Recognizing += (_, e) => { lock (_lock) _partial = e.Result.Text; Raise(); };
        _rec.Recognized += (_, e) =>
        {
            if (e.Result.Reason != ResultReason.RecognizedSpeech || string.IsNullOrWhiteSpace(e.Result.Text)) return;
            lock (_lock) { if (_final.Length > 0) _final.Append(' '); _final.Append(e.Result.Text.Trim()); _partial = ""; }
            Raise();
        };
        _rec.Canceled += (_, e) => { if (e.Reason == CancellationReason.Error) Error?.Invoke($"Živý prepis: {e.ErrorCode} {e.ErrorDetails}"); };
    }

    private void Raise() { string f, p; lock (_lock) { f = _final.ToString(); p = _partial; } TextChanged?.Invoke(f, p); }

    public async Task StartAsync() { await _rec.StartContinuousRecognitionAsync().ConfigureAwait(false); Running = true; }

    public void Push(byte[] buffer, int count)
    {
        if (!Running || count <= 0) return;
        if (count == buffer.Length) _push.Write(buffer); else { var b = new byte[count]; Buffer.BlockCopy(buffer, 0, b, 0, count); _push.Write(b); }
    }

    /// <summary>Ukončí prepis a vráti celý text (vrátane posledného rozpracovaného úseku).</summary>
    public async Task<string> StopAsync()
    {
        if (Running)
        {
            Running = false;
            _push.Close();
            try { await _rec.StopContinuousRecognitionAsync().ConfigureAwait(false); } catch { }
        }
        lock (_lock)
        {
            var t = _final.ToString();
            if (_partial.Length > 0) t = (t + " " + _partial).Trim();
            return t;
        }
    }

    public string CurrentText { get { lock (_lock) return (_final + " " + _partial).Trim(); } }

    public void Dispose() { try { _rec.Dispose(); } catch { } try { _push.Dispose(); } catch { } }
}
