using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using StardewModdingAPI.Android.ModFixes;
using StardewModdingAPI.Android.UI;
using StardewModdingAPI.Framework;
using StardewValley;

namespace StardewModdingAPI.Android.Loading;

/// <summary>Loads mods in the background and reports their progress to the loading overlay.</summary>
internal static class ModLoadCoordinator
{
    /// <summary>Where the mod loader stands in the startup sequence.</summary>
    public enum ModLoadState
    {
        None = 0,
        Starting = 1,
        AwaitingConfirmation = 2,
        Confirmed = 3
    }

    private static readonly object stateLock = new();
    private static readonly object pendingEntriesLock = new();

    private static ModLoadState state = ModLoadState.None;
    private static readonly Queue<Task> pendingModEntries = new();

    private static int totalMods = -1;
    private static int totalContentPacks;
    private static int enteredMods;
    private static string? currentModName;

    /// <summary>The current load state.</summary>
    public static ModLoadState State
    {
        get
        {
            lock (stateLock)
                return state;
        }
        set
        {
            lock (stateLock)
                state = value;
        }
    }

    /// <summary>The total number of mods that will run their entry method, or -1 if not known yet.</summary>
    internal static int TotalMods => Volatile.Read(ref totalMods);

    /// <summary>The total number of loaded content packs.</summary>
    internal static int TotalContentPacks => Volatile.Read(ref totalContentPacks);

    /// <summary>The number of mods whose entry method has finished.</summary>
    internal static int EnteredMods => Volatile.Read(ref enteredMods);

    /// <summary>The display name of the mod whose entry method is currently running, if any.</summary>
    internal static string? CurrentModName => Volatile.Read(ref currentModName);

    /// <summary>Run one queued mod entry method on the main thread, if any is waiting.</summary>
    internal static void RunPendingModEntries()
    {
        // Wait for the game's threaded init tasks (sounds/serializers) before mods can run.
        // Mods like SVE wrap AmbientLocationSounds.engine in Entry(), which races with the
        // background InitializeSounds thread and otherwise captures a null cue.
        if (!ContentLoadCoordinator.SoundsInitialized || !ContentLoadCoordinator.SerializersInitialized)
            return;

        Task? pending;
        lock (pendingEntriesLock)
            pendingModEntries.TryDequeue(out pending);

        if (pending is null)
            return;

        try
        {
            pending.RunSynchronously();
        }
        catch (Exception ex)
        {
            Console.WriteLine("exception on task: " + ex);
        }
    }

    /// <summary>Queue a mod's entry method to run on the main thread, and wait for it.</summary>
    /// <param name="mod">The mod to start.</param>
    internal static void StartModEntry(IMod mod)
    {
        if (Volatile.Read(ref totalMods) < 0)
            CaptureModCounts();

        Volatile.Write(ref currentModName, mod.ModManifest?.Name ?? mod.GetType().Name);

        var entryTask = new Task(() =>
        {
            mod.Entry(mod.Helper);
            ModFixRegistry.Instance.NotifyPostEntry(mod);
        });

        lock (pendingEntriesLock)
            pendingModEntries.Enqueue(entryTask);

        try
        {
            entryTask.Wait();
        }
        catch (Exception)
        {
            throw entryTask.Exception!;
        }
        finally
        {
            Interlocked.Increment(ref enteredMods);
            Volatile.Write(ref currentModName, null);
        }
    }

    /// <summary>Start showing the loading overlay and reset its progress counters.</summary>
    internal static void ShowLogOverlay()
    {
        if (LoadingOverlay.Show())
            ResetProgress();
    }

    /// <summary>Hide the loading overlay (it fades out once the last user hides it).</summary>
    internal static void HideLogOverlay()
    {
        LoadingOverlay.Hide();
    }

    /// <summary>Reset the mod progress counters for a new loading session.</summary>
    private static void ResetProgress()
    {
        Volatile.Write(ref totalMods, -1);
        Volatile.Write(ref totalContentPacks, 0);
        Interlocked.Exchange(ref enteredMods, 0);
        Volatile.Write(ref currentModName, null);
    }

    /// <summary>Read the number of loaded mods/content packs from the registry once they're known.</summary>
    private static void CaptureModCounts()
    {
        try
        {
            ModRegistry? registry = SCore.Instance?.GetModRegistry();
            if (registry is null)
                return;

            int mods = 0;
            int packs = 0;
            foreach (var metadata in registry.GetAll())
            {
                if (metadata.IsContentPack)
                    packs++;
                else
                    mods++;
            }

            Volatile.Write(ref totalContentPacks, packs);
            Volatile.Write(ref totalMods, mods);
        }
        catch (Exception ex)
        {
            Console.WriteLine("Android mod loader: couldn't count loaded mods: " + ex);
        }
    }
}
