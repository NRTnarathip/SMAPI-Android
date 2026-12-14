using System;
using System.Collections.Concurrent;
using System.Threading;
using HarmonyLib;
using Microsoft.Xna.Framework.Audio;
using NVorbis;

namespace StardewModdingAPI.Android.Audio;

/// <summary>A <see cref="SoundEffect"/> that streams an OGG file from a background thread.</summary>
public class OggStreamSoundEffect : SoundEffect
{
    private const int BufferSize = 16384;
    private const int BufferSamples = 8192;

    private string fileName = null!;
    private long totalSamplesPerChannel;
    private int sampleRate;
    private AudioChannels channels;

    /// <inheritdoc />
    public OggStreamSoundEffect(byte[] buffer, int sampleRate, AudioChannels channels)
        : base(buffer, sampleRate, channels) { }

    /// <inheritdoc />
    public OggStreamSoundEffect(byte[] buffer, int offset, int count, int sampleRate, AudioChannels channels, int loopStart, int loopLength)
        : base(buffer, offset, count, sampleRate, channels, loopStart, loopLength) { }

    /// <summary>Create a streaming effect for the given OGG file.</summary>
    /// <param name="oggFileName">The OGG file path.</param>
    public static OggStreamSoundEffect CreateFromFile(string oggFileName)
    {
        var effect = AccessTools.CreateInstance<OggStreamSoundEffect>();
        using (var reader = new VorbisReader(oggFileName))
        {
            effect.fileName = oggFileName;
            effect.totalSamplesPerChannel = reader.TotalSamples;
            effect.sampleRate = reader.SampleRate;
            effect.channels = reader.Channels != 2 ? AudioChannels.Mono : AudioChannels.Stereo;
        }

        return effect;
    }

    /// <summary>The OGG file this stream reads from.</summary>
    public string FileName => this.fileName;

    /// <summary>The total playback length of the OGG file.</summary>
    public TimeSpan StreamDuration => this.sampleRate > 0
        ? TimeSpan.FromSeconds((double)this.totalSamplesPerChannel / this.sampleRate)
        : TimeSpan.Zero;

    /// <summary>The sample rate in Hz.</summary>
    public int SampleRateHz => this.sampleRate;

    /// <summary>Whether the file is mono instead of stereo.</summary>
    public bool IsMono => this.channels == AudioChannels.Mono;

    /// <inheritdoc />
    public override SoundEffectInstance GetPooledInstance(bool forXAct)
    {
        var sound = new DynamicSoundEffectInstance(this.sampleRate, this.channels);
        sound._isXAct = forXAct;
        var queue = new ConcurrentQueue<byte[]>();
        var signal = new AutoResetEvent(initialState: false);
        var stop = new AutoResetEvent(initialState: false);

        sound.BufferNeeded += delegate
        {
            try
            {
                do
                {
                    int submitted = 0;
                    while (queue.Count > 0)
                    {
                        if (queue.TryDequeue(out byte[]? buffer))
                        {
                            sound.SubmitBuffer(buffer);
                            submitted++;
                        }
                    }
                    signal.Set();

                    if (submitted > 0)
                        return;
                }
                while (!stop.WaitOne(0));

                sound.Stop();
            }
            catch (Exception)
            {
                // the instance was disposed while streaming
            }
        };

        var streamThread = new Thread((ThreadStart)delegate
        {
            // size the final short buffer from the remaining samples
            int remainingBufferSize = (int)(this.totalSamplesPerChannel * (long)this.channels * 2 % BufferSize);
            int loopIterationCount = 0;
            var floatBuffer = new float[BufferSamples];
            var shortBuffer = new short[BufferSamples];
            int rotatingBufferIndex = 0;

            // rotate buffers so a queued buffer isn't overwritten while the audio thread reads it
            byte[][] rotatingBuffers =
            [
                new byte[BufferSize], new byte[BufferSize],
                new byte[BufferSize], new byte[BufferSize]
            ];
            var finalSmallBuffer = new byte[remainingBufferSize];

            var vorbisReader = new VorbisReader(this.fileName);

            // works around NVorbis.StreamPageReader.GetPageRaw occasionally throwing out of range
            long totalSamples = vorbisReader.TotalSamples;

            try
            {
                do
                {
                    vorbisReader.SeekTo(0);
                    while (!sound.IsDisposed)
                    {
                        while (queue.Count < 3 && vorbisReader.SamplePosition < totalSamples)
                        {
                            byte[] currentBuffer = finalSmallBuffer;
                            int samplesToRead = Math.Min(BufferSamples, (int)((totalSamples - vorbisReader.SamplePosition) * (long)this.channels));

                            if (samplesToRead == BufferSamples)
                            {
                                currentBuffer = rotatingBuffers[rotatingBufferIndex];
                                rotatingBufferIndex = (rotatingBufferIndex + 1) % 4;
                            }

                            samplesToRead = vorbisReader.ReadSamples(floatBuffer, 0, samplesToRead);
                            OggStream.CastBuffer(floatBuffer, shortBuffer, samplesToRead);
                            Buffer.BlockCopy(shortBuffer, 0, currentBuffer, 0, samplesToRead * 2);

                            queue.Enqueue(currentBuffer);

                            if (vorbisReader.SamplePosition >= totalSamples)
                                goto EndReadingLoop;
                        }

                        // wait up to a second for the audio thread to consume a buffer
                        signal.WaitOne(1000);
                        continue;

                    EndReadingLoop:
                        break;
                    }
                }
                while (!sound.IsDisposed && (sound.LoopCount >= 255 || loopIterationCount++ < sound.LoopCount));
            }
            finally
            {
                vorbisReader.Dispose();
                stop.Set();
            }
        });

        streamThread.Priority = ThreadPriority.Highest;
        streamThread.Start();

        return sound;
    }
}
