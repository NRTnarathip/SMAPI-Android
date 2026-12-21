#pragma warning disable CS0618 // mirrors the game's own TextBox/ChatBox legacy SystemUiVisibility writes
using System.Threading;
using Android.OS;
using Android.Views;

namespace StardewModdingAPI.Android.Platform;

/// <summary>UI-thread hops for Android window state touched by the game's update thread.</summary>
internal static class AndroidWindowUi
{
    /// <summary>The game's legacy immersive sticky visibility flags.</summary>
    private const StatusBarVisibility LegacyImmersiveVisibility = (StatusBarVisibility)5894;

    private static int hideStatusBarPending;
    private static long lastHideStatusBarTicks;

    /// <summary>Restore the game's legacy immersive visibility on the Android UI thread.</summary>
    /// <remarks>
    /// <c>TextBox.HideStatusBar</c> is called from the game update loop, which runs on a
    /// dedicated thread (<c>RenderOnUIThread=false</c>). Touching the decor view from that thread
    /// throws on strict Android builds.
    /// </remarks>
    public static void RequestHideStatusBar()
    {
        if (Interlocked.Exchange(ref hideStatusBarPending, 1) != 0)
            return;

        var activity = GameActivity.Current;
        var decor = activity?.Window?.DecorView;
        if (activity is null || decor is null || Build.VERSION.SdkInt < BuildVersionCodes.Kitkat
            || decor.SystemUiVisibility == LegacyImmersiveVisibility
            // when the legacy setter is ignored (edge-to-edge devices), retry at most twice a second
            || System.Environment.TickCount64 - Volatile.Read(ref lastHideStatusBarTicks) < 500)
        {
            Interlocked.Exchange(ref hideStatusBarPending, 0);
            return;
        }

        activity.RunOnUiThread(() =>
        {
            try
            {
                var current = activity.Window?.DecorView;
                if (current is not null && current.SystemUiVisibility != LegacyImmersiveVisibility)
                {
                    current.SystemUiVisibility = LegacyImmersiveVisibility;
                    Volatile.Write(ref lastHideStatusBarTicks, System.Environment.TickCount64);
                }
            }
            finally
            {
                Interlocked.Exchange(ref hideStatusBarPending, 0);
            }
        });
    }

    /// <summary>Set a view's legacy system UI visibility on the Android UI thread.</summary>
    /// <param name="view">The decor view to update.</param>
    /// <param name="visibility">The visibility flags to apply.</param>
    public static void SetSystemUiVisibilityOnUiThread(View? view, StatusBarVisibility visibility)
    {
        if (view is null)
            return;

        var activity = GameActivity.Current;
        if (activity is null)
            return;

        activity.RunOnUiThread(() =>
        {
            if (view.SystemUiVisibility != visibility)
                view.SystemUiVisibility = visibility;
        });
    }
}

#pragma warning restore CS0618
