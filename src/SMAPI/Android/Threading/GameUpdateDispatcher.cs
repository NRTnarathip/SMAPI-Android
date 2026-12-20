using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Android.App;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI.Android.Platform;
using StardewModdingAPI.Framework;
using StardewModdingAPI.Internal;
using StardewValley;

namespace StardewModdingAPI.Android.Threading;

/// <summary>Runs registered callbacks before the game's own update, and can skip that update.</summary>
[HarmonyPatch]
internal static class GameUpdateDispatcher
{
    /// <summary>A callback invoked once per game update.</summary>
    /// <param name="gameTime">The current game timing state.</param>
    /// <returns>Whether the game's own update should be skipped this frame.</returns>
    internal delegate bool GameUpdateCallback(GameTime gameTime);

    /// <summary>Whether the original game update should be skipped this frame.</summary>
    public static bool SkipGameUpdate { get; private set; }

    private static readonly HashSet<GameUpdateCallback> callbacks = new();
    private static readonly ConcurrentQueue<GameUpdateCallback> pendingAdditions = new();
    private static readonly ConcurrentQueue<GameUpdateCallback> pendingRemovals = new();

    /// <summary>Register a callback. Safe to call from any thread; applied on the next update.</summary>
    /// <param name="callback">The callback to invoke each update.</param>
    internal static void Subscribe(GameUpdateCallback callback)
    {
        pendingAdditions.Enqueue(callback);
    }

    /// <summary>Unregister a callback. Safe to call from any thread; applied on the next update.</summary>
    /// <param name="callback">The callback to remove.</param>
    internal static void Unsubscribe(GameUpdateCallback callback)
    {
        pendingRemovals.Enqueue(callback);
    }

    /// <summary>Invoke every registered callback for this frame.</summary>
    /// <param name="gameTime">The current game timing state.</param>
    internal static void Update(GameTime gameTime)
    {
        SkipGameUpdate = false;

        while (pendingAdditions.TryDequeue(out GameUpdateCallback? added))
            callbacks.Add(added);

        while (pendingRemovals.TryDequeue(out GameUpdateCallback? removed))
            callbacks.Remove(removed);

        foreach (GameUpdateCallback callback in callbacks)
        {
            try
            {
                if (callback(gameTime))
                    SkipGameUpdate = true;
            }
            catch (Exception ex)
            {
                string source = callback.Method.DeclaringType is { } declaring
                    ? $"{declaring.FullName}.{callback.Method.Name}"
                    : callback.Method.Name;
                SCore.Instance?.SMAPIMonitor?.Log($"Unhandled exception in game update callback ({source}): {ex.GetLogSummary()}", LogLevel.Error);
            }
        }
    }

    /// <summary>Clear accumulated frame time so a large stall doesn't make the game loop catch up in one burst.</summary>
    /// <param name="gameTime">The current game timing state.</param>
    [HarmonyPostfix]
    [HarmonyPatch(typeof(Game), "DoUpdate")]
    private static void PostfixDoUpdate(GameTime gameTime)
    {
        var game = SGameRunner.instance as Game;
        var accumulatedElapsedTimeField = AccessTools.Field(game.GetType(), "_accumulatedElapsedTime");
        var accumulatedElapsedTime = (TimeSpan)accumulatedElapsedTimeField.GetValue(game);

        if (accumulatedElapsedTime.TotalSeconds > 0.15f)
        {
            accumulatedElapsedTime = TimeSpan.FromSeconds(0f);
            accumulatedElapsedTimeField.SetValue(game, accumulatedElapsedTime);
        }
    }

    // diagnostic helper kept for ad-hoc profiling; not called by default
    private static readonly Stopwatch memoryLogTimer = Stopwatch.StartNew();

    /// <summary>Log device memory usage at most once per second.</summary>
    private static void LogMemoryUsage()
    {
        const int refreshTimeMs = 1000;
        if (memoryLogTimer.Elapsed.TotalMilliseconds < refreshTimeMs)
            return;

        memoryLogTimer.Restart();

        var activity = GameActivity.Current;
        ActivityManager activityManager = activity.GetSystemService(Service.ActivityService) as ActivityManager;
        var memoryInfo = new ActivityManager.MemoryInfo();
        activityManager.GetMemoryInfo(memoryInfo);

        StringBuilder log = new();
        log.AppendLine("====== Log Mem Info ======");
        log.AppendLine($"Total Mem: {memoryInfo.TotalMem.ToMegabytes():F3} MB");
        log.AppendLine($"Available  Mem: {memoryInfo.AvailMem.ToMegabytes():F3} MB");
        log.AppendLine($"Is Low Mem: {memoryInfo.LowMemory}");

        SCore.Instance?.SMAPIMonitor.Log(log.ToString(), LogLevel.Trace);
    }

    private static float ToMegabytes(this long bytes) => (float)bytes / (1024f * 1024f);
}
