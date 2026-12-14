using System;
using Microsoft.Xna.Framework.Audio;
using NVorbis;

namespace StardewModdingAPI.Android.Audio;

/// <summary>Streams an OGG file into a <see cref="DynamicSoundEffectInstance"/>.</summary>
public class OggStream : IDisposable
{
    private const int DefaultBufferSize = 44100;
    private const int BytesPerSample = 2;

    private readonly string fileName;
    private readonly float[] sampleBuffer;
    private readonly short[] castBuffer;
    private readonly byte[] byteBuffer;

    private DynamicSoundEffectInstance instance = null!;
    private float volume;

    /// <summary>The underlying vorbis reader.</summary>
    internal VorbisReader Reader { get; private set; } = null!;

    /// <summary>Whether the stream has been opened.</summary>
    internal bool Ready { get; private set; }

    /// <summary>Whether the stream is currently opening.</summary>
    internal bool Preparing { get; private set; }

    /// <summary>Invoked when playback finishes without looping.</summary>
    public Action? FinishedAction { get; private set; }

    /// <summary>The playback volume.</summary>
    public float Volume
    {
        get => this.volume;
        set => this.instance.Volume = value;
    }

    /// <summary>The number of times to loop; 255 means loop forever.</summary>
    public uint LoopCount
    {
        get => this.instance.LoopCount;
        set => this.instance.LoopCount = value;
    }

    /// <summary>Create a stream for the given file.</summary>
    /// <param name="filename">The OGG file path.</param>
    /// <param name="finishedAction">Invoked when playback finishes without looping.</param>
    /// <param name="bufferSize">The number of samples read per buffer.</param>
    public OggStream(string filename, Action? finishedAction = null, int bufferSize = DefaultBufferSize)
    {
        this.fileName = filename;
        this.FinishedAction = finishedAction;
        this.sampleBuffer = new float[bufferSize];
        this.castBuffer = new short[bufferSize];
        this.byteBuffer = new byte[bufferSize * BytesPerSample];
    }

    /// <summary>Open the file ahead of playback.</summary>
    public void Prepare()
    {
        if (!this.Preparing && !this.Ready)
        {
            this.Preparing = true;
            this.Open(precache: true);
        }
    }

    /// <summary>Start or resume playback.</summary>
    public void Play()
    {
        if (this.instance == null)
            return;

        if (this.instance.PendingBufferCount == 0)
            this.SubmitBuffer();
        this.instance.Play();
    }

    /// <summary>Pause playback.</summary>
    public void Pause()
    {
        this.instance.Pause();
    }

    /// <summary>Resume playback.</summary>
    public void Resume()
    {
        this.instance.Resume();
    }

    /// <summary>Stop playback and rewind.</summary>
    public void Stop()
    {
        this.SeekToPosition(TimeSpan.Zero);
        this.instance.Stop();
    }

    /// <summary>Seek to a playback position.</summary>
    public void SeekToPosition(TimeSpan position)
    {
        this.Reader.DecodedTime = position;
    }

    /// <summary>Get the current playback position.</summary>
    public TimeSpan GetPosition()
    {
        return this.Reader?.DecodedTime ?? TimeSpan.Zero;
    }

    /// <summary>Get the total playback length.</summary>
    public TimeSpan GetLength()
    {
        return this.Reader.TotalTime;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (this.instance != null)
        {
            this.instance.Dispose();
            this.instance = null!;
        }
    }

    /// <summary>Open the reader and audio instance.</summary>
    internal void Open(bool precache = false)
    {
        this.Reader = new VorbisReader(this.fileName);
        this.instance = new OggStreamSoundEffectInstance(
            this.Reader.SampleRate,
            this.Reader.Channels == 1 ? AudioChannels.Mono : AudioChannels.Stereo
        );
        this.instance.BufferNeeded += delegate
        {
            this.SubmitBuffer();
        };
        if (precache)
            this.SubmitBuffer();

        this.Ready = true;
        this.Preparing = false;
    }

    /// <summary>Read the next buffer from disk and submit it to the audio instance.</summary>
    public virtual void SubmitBuffer()
    {
        if (this.Reader.DecodedPosition >= this.Reader.TotalSamples)
        {
            if (this.LoopCount == 0)
            {
                if (this.instance.PendingBufferCount == 0)
                {
                    this.FinishedAction?.Invoke();
                    this.instance.FinishedQueueing();
                }
                return;
            }

            this.Reader.DecodedPosition = 0L;
        }

        int samplesRead = this.Reader.ReadSamples(this.sampleBuffer, 0, this.sampleBuffer.Length);
        CastBuffer(this.sampleBuffer, this.castBuffer, samplesRead);
        Buffer.BlockCopy(this.castBuffer, 0, this.byteBuffer, 0, samplesRead * BytesPerSample);
        this.instance.SubmitBuffer(this.byteBuffer, 0, samplesRead * BytesPerSample);
    }

    /// <summary>Convert float samples to 16-bit PCM.</summary>
    public static void CastBuffer(float[] inBuffer, short[] outBuffer, int length)
    {
        for (int index = 0; index < length; index++)
        {
            int sample = (int)(32767f * inBuffer[index]);
            if (sample > 32767)
                sample = 32767;
            else if (sample < -32768)
                sample = -32768;

            outBuffer[index] = (short)sample;
        }
    }

    /// <summary>Get the underlying audio instance.</summary>
    public DynamicSoundEffectInstance GetSoundEffectInstance()
    {
        return this.instance;
    }

    /// <summary>Release the reader and audio instance.</summary>
    internal void Close()
    {
        this.Reader?.Dispose();
        this.Reader = null!;

        this.instance?.Dispose();
        this.instance = null!;

        this.Ready = false;
    }
}
