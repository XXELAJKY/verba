using System;
using System.Collections.Generic;

namespace ViaVerba.Ai;

/// <summary>
/// Delí nahrávaný zvuk (PCM 16 bit) na úseky podľa páuz v reči, na živý prepis cez Whisper v PC.
/// Výstup je 16 kHz mono float, ako ho potrebuje Whisper. Úsek sa uzavrie po pauze (predvolene 0,7 s ticha
/// po aspoň 1 s reči) alebo po dosiahnutí maximálnej dĺžky (predvolene 20 s).
/// </summary>
public class SpeechChunker
{
    private readonly int _srcRate, _channels;
    private readonly List<float> _buf = new();
    private double _resamplePos;          // poloha vo vstupe pri prevzorkovaní
    private float _lastSample;
    private int _silentSamples, _speechSamples;
    public float SilenceThreshold { get; set; } = 0.012f;
    public double PauseSeconds { get; set; } = 0.7;
    public double MinSpeechSeconds { get; set; } = 1.0;
    public double MaxChunkSeconds { get; set; } = 20;
    public const int Rate = 16000;

    public SpeechChunker(int sampleRate, int channels) { _srcRate = sampleRate; _channels = Math.Max(1, channels); }

    /// <summary>Pridá PCM dáta; vráti hotové úseky (môže byť prázdne).</summary>
    public List<float[]> Add(byte[] pcm, int count)
    {
        var res = new List<float[]>();
        int frame = 2 * _channels;
        double step = (double)_srcRate / Rate;
        for (int i = 0; i + frame <= count; i += frame)
        {
            float sum = 0;
            for (int c = 0; c < _channels; c++) sum += (short)(pcm[i + 2 * c] | (pcm[i + 2 * c + 1] << 8)) / 32768f;
            float s = sum / _channels;
            if (_srcRate == Rate) Push(s, res);
            else
            {
                // jednoduché lineárne prevzorkovanie na 16 kHz
                while (_resamplePos <= 1.0)
                {
                    Push(_lastSample + (s - _lastSample) * (float)_resamplePos, res);
                    _resamplePos += step;
                }
                _resamplePos -= 1.0;
            }
            _lastSample = s;
        }
        return res;
    }

    private void Push(float s, List<float[]> res)
    {
        _buf.Add(s);
        if (Math.Abs(s) >= SilenceThreshold) { _speechSamples += _silentSamples + 1; _silentSamples = 0; }
        else _silentSamples++;
        bool pause = _speechSamples >= MinSpeechSeconds * Rate && _silentSamples >= PauseSeconds * Rate;
        bool full = _buf.Count >= MaxChunkSeconds * Rate;
        if (pause || full)
        {
            if (_speechSamples > 0) res.Add(_buf.ToArray());
            _buf.Clear(); _speechSamples = 0; _silentSamples = 0;
        }
        else if (_speechSamples == 0 && _buf.Count > PauseSeconds * Rate * 2)
        {
            // dlhé ticho bez reči: neuchovávať
            _buf.RemoveRange(0, _buf.Count - (int)(PauseSeconds * Rate));
        }
    }

    /// <summary>Zvyšok po ukončení nahrávania (null = žiadna reč).</summary>
    public float[]? Flush()
    {
        var r = _speechSamples > 0 ? _buf.ToArray() : null;
        _buf.Clear(); _speechSamples = 0; _silentSamples = 0;
        return r;
    }
}
