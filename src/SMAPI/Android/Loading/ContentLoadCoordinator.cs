using System;
using HarmonyLib;
using StardewModdingAPI.Android.Audio;
using StardewModdingAPI.Framework;
using StardewValley;

namespace StardewModdingAPI.Android.Loading;

/// <summary>Advances the game's incremental content load one step per frame.</summary>
internal static class ContentLoadCoordinator
{
    /// <summary>Where the content loader stands.</summary>
    public enum ContentLoadState
    {
        None,
        Loading,
        Loaded
    }

    private static int tickCount;

    /// <summary>The current content load state.</summary>
    public static ContentLoadState State { get; private set; } = ContentLoadState.None;

    /// <summary>Whether the game has finished loading content.</summary>
    public static bool IsComplete => State == ContentLoadState.Loaded;

    /// <summary>Whether the game has finished initializing its serializers.</summary>
    public static bool SerializersInitialized
    {
        get => (bool)AccessTools.Field(typeof(Game1), "FinishedFirstInitSerializers").GetValue(null);
        set => AccessTools.Field(typeof(Game1), "FinishedFirstInitSerializers").SetValue(null, value);
    }

    /// <summary>Whether the game has finished its first content load.</summary>
    public static bool ContentLoaded
    {
        get => (bool)AccessTools.Field(typeof(Game1), "FinishedFirstLoadContent").GetValue(null);
        set => AccessTools.Field(typeof(Game1), "FinishedFirstLoadContent").SetValue(null, value);
    }

    /// <summary>Whether the game has finished loading its first sounds.</summary>
    public static bool SoundsInitialized
    {
        get => (bool)AccessTools.Field(typeof(Game1), "FinishedFirstInitSounds").GetValue(null);
        set => AccessTools.Field(typeof(Game1), "FinishedFirstInitSounds").SetValue(null, value);
    }

    /// <summary>Whether SMAPI's additional content load has finished.</summary>
    public static bool CustomContentLoaded { get; set; }

    /// <summary>Advance the incremental load by one step.</summary>
    public static void Advance()
    {
        tickCount++;
        if (tickCount == 1)
            BeginLoading();

        bool finished = SGame.LoadContentEnumerator!.MoveNext() is false;
        if (finished)
        {
            ContentLoaded = true;
            CustomContentLoaded = true;
        }

        if (ContentLoaded && SoundsInitialized && SerializersInitialized && CustomContentLoaded)
        {
            AccessTools.Field(typeof(Game1), "FinishedIncrementalLoad").SetValue(null, true);
            State = ContentLoadState.Loaded;
            SGame.LoadContentEnumerator = null;
            (SGame.game1 as SGame)?.OnAndroidContentLoaded();
            AccessTools.Method(typeof(Game1), "AfterLoadContent").Invoke(Game1.game1, null);
        }
    }

    private static void BeginLoading()
    {
        State = ContentLoadState.Loading;

        // use the Android-aware cue manager so OGG cues are decoded off the main thread
        Game1.CueModification = new AndroidAudioCueManager();
    }
}
