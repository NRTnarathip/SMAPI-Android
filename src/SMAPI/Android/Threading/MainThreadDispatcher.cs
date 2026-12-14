using System;
using System.Threading;
using System.Threading.Tasks;

namespace StardewModdingAPI.Android.Threading;

/// <summary>Identifies the game's main thread and marshals work onto it.</summary>
internal static class MainThreadDispatcher
{
    /// <summary>The game's main thread.</summary>
    internal static Thread MainThread { get; private set; } = null!;

    /// <summary>The managed ID of <see cref="MainThread"/>.</summary>
    internal static int MainThreadId => MainThread.ManagedThreadId;

    /// <summary>Whether the calling code runs on the game's main thread.</summary>
    internal static bool IsOnMainThread => Thread.CurrentThread.ManagedThreadId == MainThreadId;

    /// <summary>Whether the calling code runs on a background thread.</summary>
    internal static bool IsOnBackgroundThread => IsOnMainThread is false;

    /// <summary>Record the thread that called the SMAPI entry point.</summary>
    public static void Initialize()
    {
        MainThread = Thread.CurrentThread;
    }

    /// <summary>Run a callback on the game's main thread and wait for it to finish.</summary>
    /// <param name="callback">The work to run.</param>
    /// <param name="taskName">An optional name shown in the log when the task runs.</param>
    public static void RunOnMainThread(Action callback, string? taskName = null)
    {
        var task = new Task(callback);
        AsyncTaskDispatcher.EnqueueMainThread(task, taskName);
        task.Wait();
    }
}
