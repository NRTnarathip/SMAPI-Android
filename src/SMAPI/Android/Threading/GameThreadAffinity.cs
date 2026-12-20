using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI.Framework;
using StardewValley;

namespace StardewModdingAPI.Android.Threading;

/// <summary>
/// Binds SMAPI's main-thread identity to MonoGame's dedicated game-loop thread and answers
/// <see cref="Game1.IsOnMainThread"/> for that thread.
/// </summary>
/// <remarks>
/// The launcher can run the game loop off the Android UI thread (<c>RenderOnUIThread=false</c>),
/// so the thread that called SMAPI's entry point is no longer the game thread. Binding here on
/// <c>Game.DoInitialize</c>/<c>Game.DoUpdate</c> keeps it in one place and covers every update
/// path (mod loader, content loader, and normal play) before any handler runs.
/// </remarks>
[HarmonyPatch]
internal static class GameThreadAffinity
{
    /// <summary>Bind the game thread before MonoGame initializes the game.</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Game), "DoInitialize")]
    private static void PrefixDoInitialize()
    {
        BindAndLog();
    }

    /// <summary>Re-bind the game thread if it changed, before any update handler runs.</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Game), "DoUpdate")]
    private static void PrefixDoUpdate()
    {
        BindAndLog();
    }

    /// <summary>Treat only the bound game thread as Stardew's main thread.</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Game1), nameof(Game1.IsOnMainThread))]
    private static bool PrefixIsOnMainThread(ref bool __result)
    {
        __result = MainThreadDispatcher.IsOnMainThread;
        return false;
    }

    private static void BindAndLog()
    {
        if (!MainThreadDispatcher.BindCurrentThread())
            return;

        SCore.Instance?.SMAPIMonitor?.Log($"Android game thread bound: {MainThreadDispatcher.MainThreadId}.", LogLevel.Info);
    }
}
