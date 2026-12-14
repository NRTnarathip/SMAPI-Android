using System;
using HarmonyLib;
using StardewModdingAPI.Internal;
using StardewValley;

namespace StardewModdingAPI.Android.Platform;

/// <summary>Exposes the running Android activity so SMAPI can host and close the game view.</summary>
internal static class GameActivity
{
    private static global::Android.App.Activity? activity;

    /// <summary>The launcher's current activity.</summary>
    public static global::Android.App.Activity Current
    {
        get
        {
            if (activity is null)
            {
                var instanceField = AccessTools.Field(typeof(MainActivity), "instance");
                activity = instanceField.GetValue(null) as global::Android.App.Activity;
            }

            return activity!;
        }
    }

    /// <summary>Finish the activity, closing the game.</summary>
    public static void FinishGame()
    {
        var monitor = Framework.SCore.Instance?.SMAPIMonitor;
        monitor?.Log("Try Exit Game At GameActivity");
        try
        {
            Current.Finish();
            monitor?.Log("Done Exit Game.");
        }
        catch (Exception ex)
        {
            monitor?.Log(ex.GetLogSummary());
            Console.WriteLine(ex);
            throw;
        }
    }
}
