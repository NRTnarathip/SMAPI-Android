#if SMAPI_FOR_ANDROID
using System;
using Microsoft.Xna.Framework.Audio;
using StardewValley;

namespace StardewModdingAPI.Android.Audio;

/// <summary>Owns the single streamed OGG clip started by the audio test commands (<c>play_ogg</c> / <c>stop_ogg</c>).</summary>
/// <remarks>Only one test clip plays at a time; starting a new one stops the previous one.</remarks>
internal static class OggPlaybackSession
{
    /// <summary>The instance currently playing, if any.</summary>
    private static SoundEffectInstance? instance;

    /// <summary>The stream backing <see cref="instance"/>.</summary>
    private static OggStreamSoundEffect? effect;

    /// <summary>Whether a test clip is currently playing.</summary>
    public static bool IsPlaying => instance is not null;

    /// <summary>The file name of the clip currently playing, if any.</summary>
    public static string? FileName => effect?.FileName;

    /// <summary>Stop any current clip and start streaming the given OGG file.</summary>
    /// <param name="path">The absolute OGG file path.</param>
    /// <param name="loop">Whether to keep repeating until stopped.</param>
    /// <returns>The stream that was started.</returns>
    public static OggStreamSoundEffect Play(string path, bool loop)
    {
        Stop();

        // avoid overlapping the title/location music so the test track is easy to judge
        Game1.stopMusicTrack(StardewValley.GameData.MusicContext.Default);

        OggStreamSoundEffect newEffect = OggStreamSoundEffect.CreateFromFile(path);
        SoundEffectInstance newInstance = newEffect.GetPooledInstance(false)
            ?? throw new InvalidOperationException("No audio instance is available.");

        try
        {
            // the stream thread re-seeks while LoopCount >= 255
            if (loop)
                newInstance.LoopCount = 255u;

            newInstance.Volume = 1f;
            newInstance.Play();
        }
        catch
        {
            try { newInstance.Dispose(); } catch { /* already disposed */ }
            throw;
        }

        instance = newInstance;
        effect = newEffect;
        return newEffect;
    }

    /// <summary>Stop the current clip, if any.</summary>
    /// <returns>Whether a clip was playing.</returns>
    public static bool Stop()
    {
        SoundEffectInstance? playing = instance;
        instance = null;
        effect = null; // the stream thread keeps the effect alive until it stops

        if (playing is null)
            return false;

        try
        {
            playing.Stop();
        }
        catch
        {
            // already stopped/disposed
        }

        try
        {
            playing.Dispose();
        }
        catch
        {
            // already disposed
        }

        return true;
    }
}
#endif
