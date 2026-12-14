using System;
using HarmonyLib;
using StardewValley;

namespace StardewModdingAPI.Android.Logging;

/// <summary>Mirrors SMAPI output to Android logcat when ADB debugging is enabled.</summary>
public static class AndroidLog
{
    /// <summary>The logcat tag used for all mirrored messages.</summary>
    private const string LogTag = "SMAPI-Tag";

    /// <summary>Whether ADB debugging is currently enabled on the device.</summary>
    public static readonly bool IsAdbEnabled = global::Android.Provider.Settings.Global.GetInt(
        global::Android.App.Application.Context.ContentResolver,
        global::Android.Provider.Settings.Global.AdbEnabled,
        0
    ) == 1;

    /// <summary>Write a message to logcat, if ADB debugging is enabled.</summary>
    /// <param name="message">The message to write.</param>
    public static void Write(object? message)
    {
        if (!IsAdbEnabled)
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
}
