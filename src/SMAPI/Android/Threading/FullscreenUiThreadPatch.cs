using Android.Views;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI.Android.Platform;

namespace StardewModdingAPI.Android.Threading;

/// <summary>
/// Runs MonoGame's fullscreen window flag changes on the Android UI thread.
/// </summary>
/// <remarks>
/// The launcher runs the game loop on a dedicated thread (<c>RenderOnUIThread=false</c>), but
/// <see cref="GraphicsDeviceManager"/> touches <c>Activity.Window</c> from whichever thread sets
/// <c>IsFullScreen</c>. On Android that throws <c>CalledFromWrongThreadException</c> when triggered
/// from the game thread, e.g. the first <c>TitleMenu</c> update calls
/// <c>Options.setWindowedOption</c> → <c>Game1.toggleFullscreen</c>.
/// </remarks>
[HarmonyPatch]
internal static class FullscreenUiThreadPatch
{
    /// <summary>Apply the window flag changes on the UI thread instead of the calling game thread.</summary>
    /// <param name="__instance">The graphics device manager whose fullscreen state changed.</param>
    /// <returns><c>false</c> to skip the original cross-thread window access, or <c>true</c> if no activity is available yet.</returns>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(GraphicsDeviceManager), "ForceSetFullScreen")]
    private static bool PrefixForceSetFullScreen(GraphicsDeviceManager __instance)
    {
        var activity = GameActivity.Current;
        if (activity?.Window is null)
            return true;

        bool fullScreen = __instance.IsFullScreen;
        activity.RunOnUiThread(() =>
        {
            var window = activity.Window;
            if (window is null)
                return;

            if (fullScreen)
            {
                window.ClearFlags(WindowManagerFlags.ForceNotFullscreen);
                window.SetFlags(WindowManagerFlags.Fullscreen, WindowManagerFlags.Fullscreen);
            }
            else
            {
                window.SetFlags(WindowManagerFlags.ForceNotFullscreen, WindowManagerFlags.ForceNotFullscreen);
            }
        });
        return false;
    }
}
