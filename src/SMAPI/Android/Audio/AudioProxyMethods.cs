using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Microsoft.Xna.Framework.Audio;
using StardewValley;
using StardewValley.Audio;

namespace StardewModdingAPI.Android.Audio;

/// <summary>Rewrites the vanilla <see cref="ISoundBank"/> / <see cref="ICue"/> members that Android's game build lacks.</summary>
[HarmonyPatch]
public static class AudioProxyMethods
{
    private static readonly FieldInfo CategoriesField = AccessTools.Field(typeof(AudioEngine), "_categories");
    private static readonly FieldInfo SoundBankField = AccessTools.Field(typeof(SoundBankWrapper), "soundBank");
    private static readonly Dictionary<ICue, float> cueVolumes = new();
    private static readonly Dictionary<ICue, float> cuePitches = new();

    internal static readonly MethodInfo GetCategoryIndexMethod =
        AccessTools.Method(typeof(AudioProxyMethods), nameof(GetCategoryIndexCompat));

    internal static readonly MethodInfo AddCueMethod =
        AccessTools.Method(typeof(AudioProxyMethods), nameof(AddCueCompat));

    internal static readonly MethodInfo ExistsMethod =
        AccessTools.Method(typeof(AudioProxyMethods), nameof(ExistsCompat));

    internal static readonly MethodInfo VolumeGetterMethod =
        AccessTools.Method(typeof(AudioProxyMethods), nameof(GetVolume));

    internal static readonly MethodInfo VolumeSetterMethod =
        AccessTools.Method(typeof(AudioProxyMethods), nameof(SetVolume));

    internal static readonly MethodInfo PitchGetterMethod =
        AccessTools.Method(typeof(AudioProxyMethods), nameof(GetPitch));

    internal static readonly MethodInfo PitchSetterMethod =
        AccessTools.Method(typeof(AudioProxyMethods), nameof(SetPitch));

    internal static readonly MethodInfo PitchControlledByRpcGetterMethod =
        AccessTools.Method(typeof(AudioProxyMethods), nameof(IsPitchControlledByRpc));

    internal const string VolumeGetterFullName = "System.Single StardewValley.ICue::get_Volume()";
    internal const string VolumeSetterFullName = "System.Void StardewValley.ICue::set_Volume(System.Single)";
    internal const string PitchGetterFullName = "System.Single StardewValley.ICue::get_Pitch()";
    internal const string PitchSetterFullName = "System.Void StardewValley.ICue::set_Pitch(System.Single)";
    internal const string PitchControlledByRpcGetterFullName = "System.Boolean StardewValley.ICue::get_IsPitchBeingControlledByRPC()";
    public const string ExistsFullName = "System.Boolean StardewValley.ISoundBank::Exists(System.String)";

    /// <summary>Find a category index by name, or <c>-1</c> if missing.</summary>
    public static int GetCategoryIndexCompat(this IAudioEngine engine, string name)
    {
        switch (engine)
        {
            case AudioEngineWrapper wrapper:
                return FindCategoryIndex(wrapper.Engine, name);

            case DummyAudioEngine:
                return -1;

            default:
                var getCategoryIndex = AccessTools.Method(engine.GetType(), "GetCategoryIndex");
                return (int)getCategoryIndex.Invoke(engine, [name]);
        }
    }

    private static int FindCategoryIndex(this AudioEngine engine, string name)
    {
        try
        {
            var categories = CategoriesField.GetValue(engine) as AudioCategory[];
            for (int index = 0; index < categories!.Length; index++)
            {
                if (categories[index].Name == name)
                    return index;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
        }

        return -1;
    }

    /// <summary>Add a cue to a sound bank, including wrappers that hide the bank.</summary>
    public static void AddCueCompat(this ISoundBank bank, CueDefinition cue)
    {
        switch (bank)
        {
            case SoundBankWrapper wrapper:
                wrapper.GetSoundBank().AddCue(cue);
                break;

            default:
                AccessTools.Method(bank.GetType(), "AddCue").Invoke(bank, [cue]);
                break;
        }
    }

    /// <summary>Get the wrapped sound bank.</summary>
    public static SoundBank GetSoundBank(this SoundBankWrapper wrapper)
    {
        return (SoundBankField.GetValue(wrapper) as SoundBank)!;
    }

    /// <summary>Check whether a cue exists, treating the dummy bank as always populated.</summary>
    public static bool ExistsCompat(this ISoundBank bank, string name)
    {
        switch (bank)
        {
            case SoundBankWrapper wrapper:
                return wrapper.GetSoundBank().Exists(name);

            case DummySoundBank:
                return true;

            default:
                var result = AccessTools.Method(bank.GetType(), "Exist").Invoke(bank, [name]);
                return (bool)result!;
        }
    }

    internal static float GetVolume(this ICue cue)
    {
        switch (cue)
        {
            case CueWrapper:
            case DummyCue:
                if (!cueVolumes.TryGetValue(cue, out float volume))
                    cueVolumes[cue] = volume = 1f;
                return volume;

            default:
                return (float)AccessTools.Property(cue.GetType(), "Volume").GetValue(cue)!;
        }
    }

    internal static void SetVolume(this ICue cue, float value)
    {
        switch (cue)
        {
            case DummyCue:
            case CueWrapper:
                cueVolumes[cue] = value;
                return;

            default:
                AccessTools.Property(cue.GetType(), "Volume").SetValue(cue, value);
                break;
        }
    }

    internal static float GetPitch(this ICue cue)
    {
        switch (cue)
        {
            case DummyCue:
                // the PC game returns 0f for dummy cues
                return 0f;

            case CueWrapper:
                if (!cuePitches.TryGetValue(cue, out float pitch))
                    pitch = cuePitches[cue] = 0f;
                return pitch;

            default:
                return (float)AccessTools.Property(cue.GetType(), "Pitch").GetValue(cue)!;
        }
    }

    internal static void SetPitch(this ICue cue, float value)
    {
        switch (cue)
        {
            case DummyCue:
            case CueWrapper:
                cuePitches[cue] = value;
                return;

            default:
                AccessTools.Property(cue.GetType(), "Pitch").SetValue(cue, value);
                break;
        }
    }

    internal static bool IsPitchControlledByRpc(this ICue cue)
    {
        return false;
    }
}
