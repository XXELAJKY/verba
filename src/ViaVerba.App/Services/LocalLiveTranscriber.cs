using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using ViaVerba.Ai;

namespace ViaVerba.Services;

/// <summary>
/// Živý prepis cez Whisper v PC: zvuk sa delí na úseky podľa páuz v reči a každý úsek sa prepíše lokálne.
/// Text sa objaví s oneskorením niekoľkých sekúnd; zvuk neopustí počítač.
/// </summary>
public sealed class LocalLiveTranscriber : ILiveTranscriber
{
    private readonly LocalWhisperEngine _engine;
    private readonly SpeechChunker _chunker;
    private readonly Channel<float[]> _queue = Channel.CreateUnbounded<float[]>();
    private readonly StringBuilder _text = new();
    private readonly object _lock = new();
    private readonly CancellationTokenSource _cts = new();
    private Task? _worker;
    private int _pending;
    public event Action<string, string>? TextChanged;
    public event Action<string>? Error;

    public LocalLiveTranscriber(LocalWhisperEngine engine, int sampleRate, int channels)
    {
        _engine = engine;
        _chunker = new SpeechChunker(sampleRate, channels);
    }

    public Task StartAsync()
    {
        _worker = Task.Run(WorkAsync);
        return _engine.WarmUpAsync();
    }

    public void Push(byte[] buffer, int count)
    {
        List<float[]> chunks;
        lock (_lock) chunks = _chunker.Add(buffer, count);
        foreach (var c in chunks) Enqueue(c);
    }

    private void Enqueue(float[] chunk)
    {
        Interlocked.Increment(ref _pending);
        _queue.Writer.TryWrite(chunk);
        Raise();
    }

    private void Raise()
    {
        string t; lock (_lock) t = _text.ToString();
        TextChanged?.Invoke(t, Volatile.Read(ref _pending) > 0 ? "…" : "");
    }

    private async Task WorkAsync()
    {
        await foreach (var chunk in _queue.Reader.ReadAllAsync(_cts.Token))
        {
            try
            {
                var t = (await _engine.TranscribeSamplesAsync(chunk, _cts.Token)).Trim();
                if (t.Length > 0) lock (_lock) { if (_text.Length > 0) _text.Append(' '); _text.Append(t); }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { Error?.Invoke("Whisper v PC: " + (ex is AiServiceException a ? a.UserText : ex.Message)); }
            finally { Interlocked.Decrement(ref _pending); Raise(); }
        }
    }

    public async Task<string> StopAsync()
    {
        float[]? last; lock (_lock) last = _chunker.Flush();
        if (last != null) Enqueue(last);
        _queue.Writer.TryComplete();
        if (_worker != null)
        {
            // počkať na prepis posledných úsekov (najviac 3 min)
            var done = await Task.WhenAny(_worker, Task.Delay(TimeSpan.FromMinutes(3)));
            if (done != _worker) _cts.Cancel();
        }
        lock (_lock) return _text.ToString();
    }

    public void Dispose() { _queue.Writer.TryComplete(); _cts.Cancel(); }
}
