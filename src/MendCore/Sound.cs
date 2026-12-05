using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace MendCore;

/// <summary>
/// Embedded, offline, best-effort UI audio. Missing/invalid assets, missing
/// codecs, unavailable devices, and unsupported systems are silently ignored.
/// Playback never downloads assets and never writes temporary audio files.
/// </summary>
public static class Sound
{
    private static readonly ConcurrentDictionary<Playback, byte> Active = new();
    private static long lastHover;

    /// <param name="name">Click, Hover, Success, or Error (optional .mp3 suffix).</param>
    public static void Play(string name)
    {
        try
        {
            if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(name)) return;
            if (name.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase))
                name = name[..^4];
            name = name.ToLowerInvariant() switch
            {
                "click" => "Click",
                "hover" => "Hover",
                "success" => "Success",
                "error" => "Error",
                _ => ""
            };
            if (name.Length == 0 || Active.Count >= 8) return;
            if (name == "Hover")
            {
                long now = Environment.TickCount64;
                long previous = Interlocked.Read(ref lastHover);
                if (now - previous < 100) return;
                if (Interlocked.CompareExchange(ref lastHover, now, previous) != previous) return;
            }
            string assetName = name;
            _ = Task.Run(() => Start(assetName));
        }
        catch
        {
            // Audio must never prevent interaction with the installer or app.
        }
    }

    private static void Start(string name)
    {
        Playback? playback = null;
        try
        {
            if (Active.Count >= 8) return;
            // Avalonia resource streams are not guaranteed seekable. Decode an
            // in-memory copy so Mp3FileReader can seek without filesystem writes.
            using var resource = AssetLoader.Open(
                new Uri($"avares://MendCore/Assets/Sfx/{name}.mp3"));
            var bytes = new MemoryStream();
            try
            {
                resource.CopyTo(bytes);
                bytes.Position = 0;
                playback = new Playback(bytes, 0.95 + Random.Shared.NextDouble() * 0.20);
            }
            catch
            {
                bytes.Dispose();
                throw;
            }
            Active.TryAdd(playback, 0); // Root resources until PlaybackStopped.
            playback.Play();
        }
        catch
        {
            playback?.Dispose();
        }
    }

    private sealed class Playback : IDisposable
    {
        private readonly MemoryStream bytes;
        private Mp3FileReader? reader;
        private WaveOutEvent? output;
        private int disposed;

        public Playback(MemoryStream bytes, double pitch)
        {
            this.bytes = bytes;
            try
            {
                reader = new Mp3FileReader(bytes);
                output = new WaveOutEvent { DesiredLatency = 100 };
                var samples = new RateAdjustedSamples(reader.ToSampleProvider(), pitch);
                // Altering the announced sample rate changes both pitch and
                // duration (simple resampling-style effect, intentionally).
                output.Init(new SampleToWaveProvider16(samples));
                output.PlaybackStopped += OnStopped;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Play() => output?.Play();

        private void OnStopped(object? sender, StoppedEventArgs args) => Dispose();

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            Active.TryRemove(this, out _);
            try
            {
                if (output is not null)
                {
                    output.PlaybackStopped -= OnStopped;
                    output.Dispose();
                }
            }
            catch { }
            try { reader?.Dispose(); } catch { }
            try { bytes.Dispose(); } catch { }
        }
    }

    private sealed class RateAdjustedSamples : ISampleProvider
    {
        private readonly ISampleProvider source;
        public WaveFormat WaveFormat { get; }

        public RateAdjustedSamples(ISampleProvider source, double pitch)
        {
            this.source = source;
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(
                (int)Math.Round(source.WaveFormat.SampleRate * Math.Clamp(pitch, 0.95, 1.15)),
                source.WaveFormat.Channels);
        }

        public int Read(float[] buffer, int offset, int count) =>
            source.Read(buffer, offset, count);
    }
}
