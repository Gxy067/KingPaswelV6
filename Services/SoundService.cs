using System.IO;
using System.Media;

namespace KingPaswel.Services;

/// <summary>
/// Generates a soft, subtle UI click sound completely in memory (zero external audio files).
/// </summary>
public sealed class SoundService : IDisposable
{
    private readonly byte[] _clickWav;
    private readonly byte[] _toggleWav;
    private bool _muted;

    public bool IsMuted
    {
        get => _muted;
        set => _muted = value;
    }

    public SoundService()
    {
        _clickWav = BuildSoftToneWav(freqStart: 640, freqEnd: 420, durationMs: 20, volume: 0.08);
        _toggleWav = BuildSoftToneWav(freqStart: 520, freqEnd: 880, durationMs: 28, volume: 0.09);
    }

    public void PlayClick()
    {
        if (_muted) return;
        PlayAsync(_clickWav);
    }

    public void PlayToggle(bool on)
    {
        if (_muted) return;
        PlayAsync(on ? _toggleWav : _clickWav);
    }

    private static void PlayAsync(byte[] wav)
    {
        _ = Task.Run(() =>
        {
            try
            {
                using var ms = new MemoryStream(wav, writable: false);
                using var sp = new SoundPlayer(ms);
                sp.PlaySync();
            }
            catch { }
        });
    }

    private static byte[] BuildSoftToneWav(double freqStart, double freqEnd, int durationMs, double volume)
    {
        const int sampleRate = 22050;
        int samples = (int)(sampleRate * (durationMs / 1000.0));
        int dataSize = samples * 2;

        using var ms = new MemoryStream(44 + dataSize);
        using var bw = new BinaryWriter(ms);

        bw.Write("RIFF"u8);
        bw.Write(36 + dataSize);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)1); // Mono
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(dataSize);

        double phase = 0;
        for (int i = 0; i < samples; i++)
        {
            double t = (double)i / samples;
            double freq = freqStart + (freqEnd - freqStart) * t;
            double env = Math.Sin(Math.PI * t); // smooth fade in/out, no pop
            phase += 2.0 * Math.PI * freq / sampleRate;
            short sample = (short)(Math.Sin(phase) * env * volume * short.MaxValue);
            bw.Write(sample);
        }

        return ms.ToArray();
    }

    public void Dispose() { }
}
