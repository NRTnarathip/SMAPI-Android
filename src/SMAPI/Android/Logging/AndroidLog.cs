using System;
using System.Threading;
using HarmonyLib;
using StardewValley;

namespace StardewModdingAPI.Android.Logging;

/// <summary>Mirrors SMAPI output to Android logcat when ADB debugging is enabled.</summary>
public static class AndroidLog
{
    /// <summary>The logcat tag used for all mirrored messages.</summary>
    private const string LogTag = "SMAPI-Tag";

    /// <summary>How often the device's USB debugging setting is re-checked.</summary>
    private const long AdbPollIntervalMs = 10_000;

    private static long lastAdbPollMs = -AdbPollIntervalMs;
    private static volatile bool isAdbEnabled;

    /// <summary>Whether ADB debugging is currently enabled on the device (re-checked every 10 seconds).</summary>
    public static bool IsAdbEnabled
    {
        get
        {
            long now = Environment.TickCount64;
            if (now - Volatile.Read(ref lastAdbPollMs) > AdbPollIntervalMs)
            {
                Volatile.Write(ref lastAdbPollMs, now);

                bool enabled = QueryAdbEnabled(isAdbEnabled);
                if (enabled && !isAdbEnabled)
                    EnableAndroidLog();
                isAdbEnabled = enabled;
            }

            return isAdbEnabled;
        }
    }

    /// <summary>Whether ADB integration is enabled in <c>.smapi/settings.json</c>.</summary>
    public static bool IsEnabled { get; set; } = true;

    /// <summary>Whether a message should be mirrored to logcat.</summary>
    private static bool IsActive => IsEnabled && IsAdbEnabled;

    /// <summary>Write a message to logcat, if ADB debugging is enabled.</summary>
    /// <param name="message">The message to write.</param>
    public static void Write(object? message)
    {
        if (!IsActive)
            return;

        try
        {
            global::Android.Util.Log.Debug(LogTag, message?.ToString() ?? "");
        }
        catch (Exception ex)
        {
            global::Android.Util.Log.Debug(LogTag, ex.Message);
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(SaveGame), "LogVerbose")]
    private static void PrefixSaveGameLogVerbose(string message)
    {
        Write("Prefix_SaveGame_LogVerbose: " + message);
    }

    /// <summary>Read the device's USB debugging setting, keeping the previous value if it can't be read.</summary>
    /// <param name="fallback">The value to keep if the setting can't be read.</param>
    private static bool QueryAdbEnabled(bool fallback)
    {
        try
        {
            return global::Android.Provider.Settings.Global.GetInt(
                global::Android.App.Application.Context.ContentResolver,
                global::Android.Provider.Settings.Global.AdbEnabled,
                0
            ) == 1;
        }
        catch
        {
            return fallback;
        }
    }

    /// <summary>Enable the game's log binding once USB debugging becomes available.</summary>
    private static void EnableAndroidLog()
    {
        try
        {
            global::Log.enabled = true;
        }
        catch
        {
            // best-effort; Write calls Android.Util.Log.Debug directly
        }
    }
}
