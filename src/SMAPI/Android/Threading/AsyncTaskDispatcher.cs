using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using StardewModdingAPI.Framework;
using StardewModdingAPI.Internal;

namespace StardewModdingAPI.Android.Threading;

/// <summary>Runs queued work on the main thread each game tick, and tracks background tasks.</summary>
internal static class AsyncTaskDispatcher
{
    /// <summary>The longest a single frame may spend draining main-thread work before the rest waits a frame.</summary>
    private const double MaxFrameTaskMilliseconds = 32;

    /// <summary>Warn when one batch of main-thread work exceeds this many milliseconds.</summary>
    private const double LongTaskWarningMilliseconds = 2000;

    private static IMonitor Monitor => SCore.Instance.SMAPIMonitor;

    /// <summary>A task waiting to run on the main thread.</summary>
    internal sealed class QueuedTask
    {
        public QueuedTask(Task task, string? name)
        {
            this.Task = task;
            this.Name = name;
        }

        /// <summary>The work to run.</summary>
        public Task Task { get; }

        /// <summary>The name shown in the log, if any.</summary>
        public string? Name { get; }
    }

    private static readonly List<Task> backgroundTasks = new();
    private static readonly ConcurrentQueue<QueuedTask> pendingMainThreadTasks = new();

    /// <summary>Start pumping main-thread tasks once per game update.</summary>
    internal static void Initialize()
    {
        GameUpdateDispatcher.Subscribe(OnGameUpdate);
    }

    /// <summary>Queue a callback to run on the next main-thread frame.</summary>
    /// <param name="callback">The work to run.</param>
    /// <param name="name">An optional name shown in the log.</param>
    /// <returns>The queued task.</returns>
    internal static Task EnqueueMainThread(Action callback, string? name = null)
    {
        return EnqueueMainThread(new Task(callback), name);
    }

    /// <summary>Queue an existing task to run on the next main-thread frame.</summary>
    /// <param name="task">The task to run.</param>
    /// <param name="name">An optional name shown in the log.</param>
    /// <returns>The queued task.</returns>
    internal static Task EnqueueMainThread(Task task, string? name = null)
    {
        pendingMainThreadTasks.Enqueue(new QueuedTask(task, name));
        return task;
    }

    /// <summary>Run a task on a background thread and track it until it completes.</summary>
    /// <param name="callback">The work to run.</param>
    /// <param name="name">The task name shown in the log.</param>
    /// <returns>The task that runs the callback.</returns>
    internal static Task RunInBackground(Action callback, string name)
    {
        return RunInBackground(new Task(callback), name);
    }

    /// <summary>Run an existing task on a background thread and track it until it completes.</summary>
    /// <param name="work">The task to run.</param>
    /// <param name="name">The task name shown in the log.</param>
    /// <returns>The wrapper task that runs <paramref name="work"/>.</returns>
    internal static Task RunInBackground(Task work, string name)
    {
        Monitor.Log($"Try StartTask name: '{name}' on Android SModHook");

        var wrapper = new Task(() =>
        {
            try
            {
                var stopwatch = Stopwatch.StartNew();
                Monitor.Log($"Starting Task On Background id: '{name}'");
                work.RunSynchronously();
                stopwatch.Stop();
                Monitor.Log($"Completed Task On Background id: {name} in {stopwatch.Elapsed.TotalMilliseconds}ms");
            }
            catch (Exception ex)
            {
                Monitor.Log($"Exception on task id: {name}");
                Monitor.Log(ex.GetLogSummary());
            }
        });

        lock (backgroundTasks)
        {
            backgroundTasks.Add(wrapper);
        }

        wrapper.Start();
        return wrapper;
    }

    /// <summary>Run queued main-thread work, then report whether the game update should be skipped.</summary>
    /// <param name="gameTime">The current game timing state.</param>
    /// <returns>Whether any main-thread or background task still needs the game update skipped.</returns>
    private static bool OnGameUpdate(GameTime gameTime)
    {
        bool skipGameUpdate = false;

        double totalMilliseconds = 0;
        while (pendingMainThreadTasks.TryDequeue(out QueuedTask? pending))
        {
            bool logTask = pending.Name is not null;
            skipGameUpdate = true;

            var stopwatch = Stopwatch.StartNew();
            pending.Task.RunSynchronously();
            stopwatch.Stop();

            totalMilliseconds += stopwatch.Elapsed.TotalMilliseconds;
            if (logTask)
                Monitor.Log($"Done taskOnMainThread: '{pending.Name}' in {stopwatch.Elapsed.TotalMilliseconds}ms");

            if (totalMilliseconds > LongTaskWarningMilliseconds)
            {
                Monitor.Log($"Warn!!, current task MainThread '{pending.Name}' it's very long time in {totalMilliseconds:F3}ms", LogLevel.Warn);
            }

            // keep each frame responsive by deferring the remaining work to the next tick
            if (totalMilliseconds > MaxFrameTaskMilliseconds)
                break;
        }

        lock (backgroundTasks)
        {
            if (backgroundTasks.Count > 0)
            {
                backgroundTasks.RemoveAll(task => task.IsCompleted);
                if (backgroundTasks.Count > 0)
                    skipGameUpdate = true;
            }
        }

        return skipGameUpdate;
    }
}
