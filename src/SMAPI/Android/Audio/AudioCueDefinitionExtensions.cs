using System;
using HarmonyLib;
using Microsoft.Xna.Framework.Audio;
using StardewValley;
using StardewValley.Audio;

namespace StardewModdingAPI.Android.Audio;

/// <summary>Helpers for replacing the sounds attached to an existing <see cref="CueDefinition"/>.</summary>
internal static class AudioCueDefinitionExtensions
{
    /// <summary>Drop the old sound references and attach the given effects.</summary>
    /// <param name="cue">The cue definition to update.</param>
    /// <param name="soundEffects">The replacement effects.</param>
    /// <param name="categoryId">The audio category index.</param>
    /// <param name="loop">Whether the cue loops.</param>
    /// <param name="useReverb">Whether the cue uses reverb.</param>
    internal static void ReplaceSounds(this CueDefinition cue, SoundEffect[] soundEffects,
        int categoryId, bool loop = false, bool useReverb = false)
    {
        var sounds = cue.sounds;

        foreach (XactSoundBankSound xactSound in sounds)
        {
            if (xactSound.soundClips == null)
            {
                xactSound.soundBank.GetSoundEffectCompat(xactSound.waveBankIndex, xactSound.trackIndex).RemoveDependency();
                continue;
            }

            foreach (var soundClip in xactSound.soundClips)
            {
                foreach (ClipEvent clipEvent in soundClip.clipEvents)
                {
                    if (clipEvent is not PlayWaveEvent playWaveEvent)
                        continue;

                    foreach (PlayWaveVariant variant in playWaveEvent.GetVariants())
                    {
                        _ = variant.GetSoundEffectCompat();
                        variant.GetSoundEffect().RemoveDependency();
                    }
                }
            }
        }

        sounds.Clear();
        sounds.Add(new XactSoundBankSound(soundEffects, categoryId, loop, useReverb));

        foreach (SoundEffect effect in soundEffects)
            effect.AddDependency();

        // re-walk the new sounds so dependency counting stays balanced
        foreach (XactSoundBankSound sound in sounds)
        {
            if (sound.soundClips == null)
                continue;

            foreach (XactClip clip in sound.soundClips)
            {
                foreach (ClipEvent clipEvent in clip.clipEvents)
                    _ = clipEvent is PlayWaveEvent;
            }
        }
    }

    private static SoundEffect GetSoundEffectCompat(this PlayWaveVariant variant)
    {
        if (variant.overrideSoundEffect != null)
            return variant.overrideSoundEffect;

        if (variant.soundBank != null)
            return variant.soundBank.GetSoundEffectCompat(variant.waveBank, variant.track);

        return null!;
    }

    /// <summary>Resolve a sound effect from a bank and track index.</summary>
    public static SoundEffect GetSoundEffectCompat(this SoundBank soundBank, int waveBankIndex, int trackIndex)
    {
        var waveBanks = (WaveBank[])AccessTools.Field(typeof(SoundBank), "_waveBanks").GetValue(soundBank);
        var waveBank = waveBanks[waveBankIndex];

        return waveBank.GetSoundEffect(trackIndex);
    }
}
