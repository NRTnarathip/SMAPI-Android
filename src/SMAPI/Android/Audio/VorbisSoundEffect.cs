using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Microsoft.Xna.Framework.Audio;
using NVorbis;

namespace StardewModdingAPI.Android.Audio;

/// <summary>A <see cref="SoundEffect"/> created from fully decoded OGG PCM.</summary>
public class VorbisSoundEffect : SoundEffect
{
    private const int DecodeChunkSamples = 8192;
    private const int BytesPerSample = 2;
    private const int FileBufferSize = 64 * 1024;

    private static readonly FieldInfo DurationField = AccessTools.Field(typeof(SoundEffect), "_duration");
    private static readonly MethodInfo InitializeMethod = AccessTools.Method(typeof(SoundEffect), "Initialize");
    private static readonly MethodInfo PlatformInitializePcmMethod = AccessTools.Method(typeof(SoundEffect), "PlatformInitializePcm");

    /// <inheritdoc />
    public VorbisSoundEffect(byte[] buffer, int sampleRate, AudioChannels channels)
        : base(buffer, sampleRate, channels) { }

    /// <inheritdoc />
    public VorbisSoundEffect(byte[] buffer, int offset, int count, int sampleRate, AudioChannels channels, int loopStart, int loopLength)
        : base(buffer, offset, count, sampleRate, channels, loopStart, loopLength) { }

    /// <summary>Raw 16-bit PCM decoded from an OGG file.</summary>
    public sealed class DecodedAudio
    {
        public byte[] Pcm = null!;
        public int PcmLength;
        public int SampleRate;
        public AudioChannels Channels;
        public TimeSpan Duration;
        public int TotalSamples;
    }

    /// <summary>Decode an OGG file to raw 16-bit PCM. Safe to call off the main thread (no audio hardware access).</summary>
    /// <param name="soundFilePath">The OGG file path.</param>
    public static DecodedAudio DecodeFile(string soundFilePath)
    {
        using var stream = new FileStream(soundFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, FileBufferSize, FileOptions.SequentialScan);
        using var reader = new VorbisReader(stream, closeOnDispose: true);

        int channelCount = Math.Max(reader.Channels, 1);
        int sampleRate = reader.SampleRate;
        long totalSamples = reader.TotalSamples;
        TimeSpan duration = reader.TotalTime;

        int chunkSamples = DecodeChunkSamples * channelCount;
        var floatBuffer = new float[chunkSamples];
        var shortBuffer = new short[chunkSamples];
        var byteBuffer = new byte[chunkSamples * BytesPerSample];

        int capacity = 0;
        if (totalSamples > 0 && totalSamples <= int.MaxValue / (channelCount * BytesPerSample))
            capacity = (int)totalSamples * channelCount * BytesPerSample;

        using var pcm = new MemoryStream(capacity);
        int samplesRead;
        while ((samplesRead = reader.ReadSamples(floatBuffer, 0, chunkSamples)) > 0)
        {
            OggStream.CastBuffer(floatBuffer, shortBuffer, samplesRead);
            int byteCount = samplesRead * BytesPerSample;
            Buffer.BlockCopy(shortBuffer, 0, byteBuffer, 0, byteCount);
            pcm.Write(byteBuffer, 0, byteCount);
        }

        return new DecodedAudio
        {
            Pcm = pcm.GetBuffer(),
            PcmLength = (int)pcm.Length,
            SampleRate = sampleRate,
            Channels = (AudioChannels)channelCount,
            Duration = duration,
            TotalSamples = (int)Math.Min(totalSamples, int.MaxValue)
        };
    }

    /// <summary>Create a native-backed effect from already decoded PCM. Safe off the main thread.</summary>
    /// <param name="decoded">The decoded audio data.</param>
    public static VorbisSoundEffect FromDecoded(DecodedAudio decoded)
    {
        var effect = AccessTools.CreateInstance<VorbisSoundEffect>();
        InitializeMethod.Invoke(effect, null);
        DurationField.SetValue(effect, decoded.Duration);
        PlatformInitializePcmMethod.Invoke(effect, [
            decoded.Pcm, 0, decoded.PcmLength, 16,
            decoded.SampleRate, decoded.Channels, 0,
            decoded.TotalSamples
        ]);

        return effect;
    }

    /// <summary>Decode an OGG file and create the effect in one step.</summary>
    /// <param name="soundFilePath">The OGG file path.</param>
    public static VorbisSoundEffect CreateFromFile(string soundFilePath)
    {
        return FromDecoded(DecodeFile(soundFilePath));
    }
}
