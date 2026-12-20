using System;
using System.Threading;
using System.Threading.Tasks;

namespace StardewModdingAPI.Android.Threading;

/// <summary>Identifies the game's main thread and marshals work onto it.</summary>
internal static class MainThreadDispatcher
{
    /// <summary>The game's main thread.</summary>
    private static Thread? mainThread;

    /// <summary>The managed ID of the game's main thread, or <c>-1</c> before it is bound.</summary>
    private static int mainThreadId = -1;

    /// <summary>The game's main thread.</summary>
    internal static Thread MainThread => Volatile.Read(ref mainThread)!;

    /// <summary>The managed ID of <see cref="MainThread"/>.</summary>
    internal static int MainThreadId => Volatile.Read(ref mainThreadId);

    /// <summary>Whether the calling code runs on the game's main thread.</summary>
    internal static bool IsOnMainThread => Thread.CurrentThread.ManagedThreadId == Volatile.Read(ref mainThreadId);

    /// <summary>Whether the calling code runs on a background thread.</summary>
    internal static bool IsOnBackgroundThread => IsOnMainThread is false;

    /// <summary>Record the thread that called the SMAPI entry point.</summary>
    public static void Initialize()
    {
        BindCurrentThread();
    }

    /// <summary>Bind the game's main thread to the calling thread, if it isn't already bound.</summary>
    /// <remarks>
    /// The launcher can run the game loop on a dedicated thread (<c>RenderOnUIThread=false</c>),
    /// so the SMAPI entry thread (Android UI thread) is no longer the game thread. This is called
    /// from <see cref="GameThreadAffinity"/> on <c>Game.DoInitialize</c>/<c>Game.DoUpdate</c>.
    /// Fields are written/read with <see cref="Volatile"/> because other threads (e.g. background
    /// asset loaders) check <see cref="IsOnBackgroundThread"/> on ARM64.
    /// </remarks>
    /// <returns><c>true</c> if the bound main thread changed; else <c>false</c>.</returns>
    internal static bool BindCurrentThread()
    {
        Thread current = Thread.CurrentThread;
        int currentId = current.ManagedThreadId;
        if (Volatile.Read(ref mainThreadId) == currentId)
            return false;

        Volatile.Write(ref mainThread, current);
        Volatile.Write(ref mainThreadId, currentId);
        return true;
    }

    /// <summary>Run a callback on the game's main thread and wait for it to finish.</summary>
    /// <param name="callback">The work to run.</param>
    /// <param name="taskName">An optional name shown in the log when the task runs.</param>
    public static void RunOnMainThread(Action callback, string? taskName = null)
    {
        // already on the main thread: running directly avoids waiting on a queue only this thread drains
        if (IsOnMainThread)
        {
            callback();
            return;
        }

        var task = new Task(callback);
        AsyncTaskDispatcher.EnqueueMainThread(task, taskName);
        task.Wait();
    }
}
