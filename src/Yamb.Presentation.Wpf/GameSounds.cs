using System.IO;
using System.Media;

namespace Yamb.Presentation.Wpf;

/// <summary>
/// The short sound cues used by the game. Everything is synthesised at runtime so the
/// installer does not have to ship audio files.
/// </summary>
public enum GameSound
{
    Roll,
    Hold,
    Score,
    Yamb,
    Win,
    Lose
}

/// <summary>
/// Generates small 16-bit mono WAV files in memory. The waveforms are deliberately
/// simple: noise bursts for the wooden dice clatter and additive sines for the chimes.
/// </summary>
public static class SoundSynth
{
    public const int SampleRate = 44100;

    private const float MasterGain = 0.34f;

    public static byte[] CreateWave(GameSound sound)
    {
        float[] samples = sound switch
        {
            GameSound.Roll => BuildRoll(),
            GameSound.Hold => BuildHold(),
            GameSound.Score => BuildScore(),
            GameSound.Yamb => BuildYamb(),
            GameSound.Win => BuildWin(),
            GameSound.Lose => BuildLose(),
            _ => []
        };

        ApplyGain(samples);
        ApplyFadeOut(samples);
        return Encode(samples);
    }

    private static float[] BuildRoll()
    {
        var random = new Random(1947);
        var buffer = new float[Samples(0.55)];

        // Calm, low wooden settle: no sharp clicks and no bright noise, just a few
        // muted taps that fade into each other. The filtered noise is a soft breath
        // of the dice meeting the table rather than a rattle.
        AddSoftThump(buffer, 0.00, 0.20, 150, 0.17, random);
        AddSoftThump(buffer, 0.10, 0.15, 128, 0.18, random);
        AddSoftThump(buffer, 0.19, 0.12, 168, 0.16, random);
        AddSoftThump(buffer, 0.27, 0.09, 140, 0.14, random);
        AddSoftThump(buffer, 0.34, 0.07, 120, 0.12, random);
        AddSoftThump(buffer, 0.40, 0.05, 150, 0.10, random);

        AddBreathNoise(buffer, 0.02, 0.32, 0.30, random);
        return buffer;
    }

    private static float[] BuildHold()
    {
        var random = new Random(77);
        var buffer = new float[Samples(0.16)];

        AddSoftThump(buffer, 0.0, 0.30, 190, 0.05, random);
        return buffer;
    }

    private static float[] BuildScore()
    {
        var buffer = new float[Samples(0.75)];
        AddSoftNote(buffer, 0.00, 392.00, 0.20, 0.42);
        AddSoftNote(buffer, 0.03, 587.33, 0.32, 0.38);
        return buffer;
    }

    private static float[] BuildYamb()
    {
        var buffer = new float[Samples(1.30)];
        AddSoftNote(buffer, 0.00, 523.25, 0.18, 0.40);
        AddSoftNote(buffer, 0.12, 659.25, 0.17, 0.42);
        AddSoftNote(buffer, 0.24, 783.99, 0.16, 0.44);
        AddSoftNote(buffer, 0.36, 1046.50, 0.14, 0.48);

        foreach (double frequency in new[] { 523.25, 659.25, 783.99 })
            AddSoftNote(buffer, 0.54, frequency, 0.09, 0.62);

        AddSparkle(buffer, 0.50, 0.05);
        return buffer;
    }

    private static float[] BuildWin()
    {
        var buffer = new float[Samples(1.60)];
        AddSoftNote(buffer, 0.00, 523.25, 0.17, 0.42);
        AddSoftNote(buffer, 0.14, 659.25, 0.16, 0.44);
        AddSoftNote(buffer, 0.28, 783.99, 0.15, 0.46);
        AddSoftNote(buffer, 0.42, 1046.50, 0.13, 0.50);

        foreach (double frequency in new[] { 523.25, 659.25, 783.99, 1046.50 })
            AddSoftNote(buffer, 0.60, frequency, 0.08, 0.85);

        AddSparkle(buffer, 0.62, 0.06);
        return buffer;
    }

    private static float[] BuildLose()
    {
        var buffer = new float[Samples(1.10)];
        AddSoftNote(buffer, 0.00, 440.00, 0.16, 0.42);
        AddSoftNote(buffer, 0.22, 349.23, 0.16, 0.46);
        AddSoftNote(buffer, 0.44, 293.66, 0.15, 0.55);
        return buffer;
    }

    private static void AddSoftThump(
        float[] buffer,
        double at,
        double amplitude,
        double frequency,
        double decaySeconds,
        Random random)
    {
        int start = (int)(at * SampleRate);
        int count = Math.Min(buffer.Length - start, (int)(decaySeconds * 6 * SampleRate));
        double filteredNoise = 0;
        for (int i = 0; i < count; i++)
        {
            double time = i / (double)SampleRate;
            double attack = Math.Min(1, time / 0.025);
            double envelope = attack * Math.Exp(-time / decaySeconds);
            double sweep = frequency * (1 - 0.15 * Math.Min(1, time / decaySeconds));
            double tone = Math.Sin(2 * Math.PI * sweep * time);
            filteredNoise = filteredNoise * 0.92 + (random.NextDouble() * 2 - 1) * 0.08;
            buffer[start + i] += (float)((tone * 0.9 + filteredNoise * 0.25) * envelope * amplitude);
        }
    }

    private static void AddBreathNoise(
        float[] buffer,
        double at,
        double duration,
        double amplitude,
        Random random)
    {
        int start = (int)(at * SampleRate);
        int count = Math.Min(buffer.Length - start, (int)(duration * SampleRate));
        double filteredNoise = 0;
        for (int i = 0; i < count; i++)
        {
            double time = i / (double)SampleRate;
            double envelope = Math.Sin(Math.PI * Math.Min(1, time / duration));
            filteredNoise = filteredNoise * 0.97 + (random.NextDouble() * 2 - 1) * 0.03;
            buffer[start + i] += (float)(filteredNoise * envelope * amplitude);
        }
    }

    private static void AddSoftNote(float[] buffer, double at, double frequency, double amplitude, double decaySeconds)
    {
        int start = (int)(at * SampleRate);
        int count = Math.Min(buffer.Length - start, (int)(decaySeconds * 6 * SampleRate));
        for (int i = 0; i < count; i++)
        {
            double time = i / (double)SampleRate;
            double attack = Math.Min(1, time / 0.025);
            double envelope = attack * Math.Exp(-time / decaySeconds);
            double tone = Math.Sin(2 * Math.PI * frequency * time)
                + 0.12 * Math.Sin(4 * Math.PI * frequency * time);
            buffer[start + i] += (float)(tone * envelope * amplitude * 0.5);
        }
    }

    private static void AddSparkle(float[] buffer, double at, double amplitude)
    {
        var random = new Random(314);
        int start = (int)(at * SampleRate);
        int count = Math.Min(buffer.Length - start, Samples(0.55));
        double filteredNoise = 0;
        for (int i = 0; i < count; i++)
        {
            double time = i / (double)SampleRate;
            double attack = Math.Min(1, time / 0.03);
            double envelope = attack * Math.Exp(-time / 0.22);
            double tone = Math.Sin(2 * Math.PI * (1568 + 160 * Math.Sin(time * 40)) * time);
            filteredNoise = filteredNoise * 0.9 + (random.NextDouble() * 2 - 1) * 0.1;
            buffer[start + i] += (float)((tone * 0.7 + filteredNoise * 0.3) * envelope * amplitude);
        }
    }

    private static void ApplyGain(float[] samples)
    {
        for (int i = 0; i < samples.Length; i++)
            samples[i] *= MasterGain;
    }

    private static void ApplyFadeOut(float[] samples)
    {
        int length = Math.Min(samples.Length, (int)(0.015 * SampleRate));
        for (int i = 0; i < length; i++)
            samples[samples.Length - 1 - i] *= i / (float)length;
    }

    private static int Samples(double seconds) => (int)(seconds * SampleRate);

    private static byte[] Encode(float[] samples)
    {
        int dataSize = samples.Length * sizeof(short);
        using var stream = new MemoryStream(44 + dataSize);
        using var writer = new BinaryWriter(stream);

        writer.Write("RIFF"u8);
        writer.Write(36 + dataSize);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(SampleRate);
        writer.Write(SampleRate * sizeof(short));
        writer.Write((short)sizeof(short));
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(dataSize);

        foreach (float sample in samples)
            writer.Write((short)(Math.Clamp(sample, -1f, 1f) * short.MaxValue));

        writer.Flush();
        return stream.ToArray();
    }
}

/// <summary>
/// Plays the generated cues. Playback is best-effort: a machine without an audio
/// device must never break the game.
/// </summary>
public static class GameSounds
{
    private static readonly Dictionary<GameSound, SoundPlayer> Players = new();
    private static readonly object Gate = new();
    private static int _preloaded;

    public static void Preload()
    {
        if (!WpfSettings.SoundEnabled) return;
        if (Interlocked.Exchange(ref _preloaded, 1) == 1) return;

        _ = Task.Run(() =>
        {
            foreach (var sound in Enum.GetValues<GameSound>())
            {
                try
                {
                    lock (Gate)
                    {
                        GetPlayer(sound).Load();
                    }
                }
                catch (Exception ex) when (IsPlaybackUnavailable(ex))
                {
                }
            }
        });
    }

    public static void Play(GameSound sound)
    {
        if (!WpfSettings.SoundEnabled) return;

        try
        {
            lock (Gate)
            {
                GetPlayer(sound).Play();
            }
        }
        catch (Exception ex) when (IsPlaybackUnavailable(ex))
        {
        }
    }

    private static SoundPlayer GetPlayer(GameSound sound)
    {
        if (Players.TryGetValue(sound, out var existing)) return existing;

        var stream = new MemoryStream(SoundSynth.CreateWave(sound), writable: false);
        var player = new SoundPlayer(stream);
        Players[sound] = player;
        return player;
    }

    private static bool IsPlaybackUnavailable(Exception ex) =>
        ex is InvalidOperationException or PlatformNotSupportedException or IOException or UnauthorizedAccessException;
}
