using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Android.Audio;
using StardewModdingAPI.Android.Loading;
using StardewModdingAPI.Framework;
using StardewModdingAPI.Internal.ConsoleWriting;
using StardewValley;

namespace StardewModdingAPI.Android.UI;

/// <summary>Shows mod-loading progress and a live SMAPI log on screen while the game starts.</summary>
internal static class LoadingOverlay
{
    /*********
    ** Nested types
    *********/
    /// <summary>The main loading phase shown in the overlay.</summary>
    internal enum LoadingPhase
    {
        PreparingMods,
        LaunchingMods,
        LoadingContent,
        LoadingAudio,
        Finishing,
        Ready,
        Viewing
    }

    /// <summary>One parsed log line kept in the overlay ring buffer.</summary>
    internal readonly struct LogEntry
    {
        public LogEntry(ConsoleLogLevel level, string time, string source, string message, bool hasHeader)
        {
            this.Level = level;
            this.Time = time;
            this.Source = source;
            this.Message = message;
            this.HasHeader = hasHeader;
        }

        /// <summary>The log severity.</summary>
        public ConsoleLogLevel Level { get; }

        /// <summary>The <c>HH:mm:ss</c> time parsed from the log prefix, if any.</summary>
        public string Time { get; }

        /// <summary>The log source parsed from the prefix, if any.</summary>
        public string Source { get; }

        /// <summary>The message text (without the log prefix).</summary>
        public string Message { get; }

        /// <summary>Whether the line started with a parsed <c>[time LEVEL source]</c> prefix.</summary>
        public bool HasHeader { get; }
    }

    /// <summary>A snapshot of everything the renderer needs for one frame.</summary>
    internal readonly struct FrameSnapshot
    {
        public FrameSnapshot(
            float alpha,
            bool isHiding,
            bool isViewer,
            LoadingPhase phase,
            int modsEntered,
            int modsTotal,
            int contentPacks,
            string? currentModName,
            ContentLoadCoordinator.ContentLoadState contentState,
            bool audioLoading,
            bool audioHasCues,
            int audioSettled,
            int audioTotal,
            int warnings,
            int errors,
            string? lastErrorSource,
            string? lastErrorText,
            int logCount,
            long logVersion,
            float animationSeconds,
            float deltaSeconds,
            float fadeProgress)
        {
            this.Alpha = alpha;
            this.IsHiding = isHiding;
            this.IsViewer = isViewer;
            this.Phase = phase;
            this.ModsEntered = modsEntered;
            this.ModsTotal = modsTotal;
            this.ContentPacks = contentPacks;
            this.CurrentModName = currentModName;
            this.ContentState = contentState;
            this.AudioLoading = audioLoading;
            this.AudioHasCues = audioHasCues;
            this.AudioSettled = audioSettled;
            this.AudioTotal = audioTotal;
            this.Warnings = warnings;
            this.Errors = errors;
            this.LastErrorSource = lastErrorSource;
            this.LastErrorText = lastErrorText;
            this.LogCount = logCount;
            this.LogVersion = logVersion;
            this.AnimationSeconds = animationSeconds;
            this.DeltaSeconds = deltaSeconds;
            this.FadeProgress = fadeProgress;
        }

        public float Alpha { get; }
        public bool IsHiding { get; }
        public bool IsViewer { get; }
        public LoadingPhase Phase { get; }
        public int ModsEntered { get; }
        public int ModsTotal { get; }
        public int ContentPacks { get; }
        public string? CurrentModName { get; }
        public ContentLoadCoordinator.ContentLoadState ContentState { get; }
        public bool AudioLoading { get; }
        public bool AudioHasCues { get; }
        public int AudioSettled { get; }
        public int AudioTotal { get; }
        public int Warnings { get; }
        public int Errors { get; }
        public string? LastErrorSource { get; }
        public string? LastErrorText { get; }
        public int LogCount { get; }
        public long LogVersion { get; }
        public float AnimationSeconds { get; }
        public float DeltaSeconds { get; }

        /// <summary>The linear progress of the active fade (0..1), or 1 when fully visible.</summary>
        public float FadeProgress { get; }
    }

    /*********
    ** Fields
    *********/
    /// <summary>The maximum number of raw log lines kept in memory.</summary>
    internal const int MaxLogLines = 512;

    /// <summary>How long the overlay takes to fade in once shown, in milliseconds.</summary>
    private const float FadeInMilliseconds = 260f;

    /// <summary>How long the overlay takes to fade out once hidden, in milliseconds.</summary>
    private const float FadeOutMilliseconds = 320f;

    private static readonly object StateLock = new();
    private static readonly object LogLock = new();

    private static readonly LogEntry[] LogBuffer = new LogEntry[MaxLogLines];
    private static readonly LogEntry[] FallbackBuffer = new LogEntry[32];

    private static int overlayUsers;
    private static bool isInitialized;
    private static bool callbackRegistered;
    private static bool drawHookRegistered;
    private static volatile bool isVisible;
    private static bool isHiding;
    private static bool viewerOpen;
    private static long fadeStartTimestamp;

    private static LocalizedContentManager? contentManager;
    private static SpriteFont? font;

    private static int logStart;
    private static int logCount;
    private static long logVersion;
    private static int warningCount;
    private static int errorCount;
    private static string? lastErrorSource;
    private static string? lastErrorText;

    private static bool rendererFailed;
    private static bool rendererFailureLogged;


    /*********
    ** Public methods
    *********/
    /// <summary>Start showing the overlay (or increment its ref-count if already visible).</summary>
    /// <returns>Returns true if this call started a new overlay session.</returns>
    internal static bool Show()
    {
        bool firstShow = false;
        bool registerCallback = false;

        lock (StateLock)
        {
            overlayUsers++;
            if (overlayUsers == 1)
            {
                firstShow = true;
                viewerOpen = false;
                isVisible = true;
                isHiding = false;
                fadeStartTimestamp = Environment.TickCount64;

                if (!isInitialized)
                {
                    isInitialized = true;
                    Initialize();
                }

                if (!callbackRegistered)
                {
                    callbackRegistered = true;
                    registerCallback = true;
                }
            }
            else
            {
                // showing again while fading out cancels the fade and reverses it from the current alpha
                if (isHiding && isVisible && fadeStartTimestamp > 0)
                {
                    float elapsed = Environment.TickCount64 - fadeStartTimestamp;
                    float t = Math.Clamp(elapsed / FadeOutMilliseconds, 0f, 1f);
                    float alpha = 1f - SmoothStep(t);
                    float fadeInProgress = 1f - MathF.Cbrt(Math.Max(0f, 1f - alpha));
                    isHiding = false;
                    fadeStartTimestamp = Environment.TickCount64 - (long)(fadeInProgress * FadeInMilliseconds);
                }
            }
        }

        if (firstShow)
            ResetLog();
        if (registerCallback)
            Monitor.RegisterOnLogImpl(AppendLogLine);

        return firstShow;
    }

    /// <summary>Hide the overlay (or decrement its ref-count); once the last user hides it, it fades out.</summary>
    internal static void Hide()
    {
        bool unregisterCallback = false;

        lock (StateLock)
        {
            if (overlayUsers <= 0)
                return;

            overlayUsers--;
            if (overlayUsers > 0)
                return;

            if (callbackRegistered)
            {
                callbackRegistered = false;
                unregisterCallback = true;
            }

            if (isVisible)
            {
                isHiding = true;
                fadeStartTimestamp = Environment.TickCount64;
            }
        }

        if (unregisterCallback)
            Monitor.UnregisterOnLogImpl(AppendLogLine);
    }

    /// <summary>Whether the on-demand log viewer is currently shown.</summary>
    internal static bool IsViewerOpen
    {
        get
        {
            lock (StateLock)
                return viewerOpen;
        }
    }

    /// <summary>Show the overlay as a log viewer loaded from the current SMAPI log file.</summary>
    internal static void OpenLogViewer()
    {
        lock (StateLock)
        {
            if (overlayUsers > 0 || viewerOpen)
                return;

            if (!isInitialized)
            {
                isInitialized = true;
                Initialize();
            }
        }

        LoadLogFileIntoBuffer();

        lock (StateLock)
        {
            if (overlayUsers > 0)
                return;

            viewerOpen = true;
            isVisible = true;
            isHiding = false;
            fadeStartTimestamp = Environment.TickCount64;
        }
    }

    /// <summary>Get the log viewer's close button size in pixels.</summary>
    /// <param name="ui">The UI scale factor.</param>
    internal static int GetViewerCloseButtonSize(float ui)
    {
        return Math.Max(48, (int)MathF.Round(64f * ui));
    }

    /// <summary>Get the close button bounds in the log viewer header.</summary>
    /// <param name="containerX">The left edge of the overlay content.</param>
    /// <param name="containerW">The width of the overlay content.</param>
    /// <param name="topY">The top edge of the header.</param>
    /// <param name="headerH">The header height.</param>
    /// <param name="ui">The UI scale factor.</param>
    internal static Rectangle GetViewerCloseButtonBounds(int containerX, int containerW, int topY, int headerH, float ui)
    {
        int closeSize = GetViewerCloseButtonSize(ui);
        int closeX = containerX + containerW - closeSize;
        int closeY = topY + ((headerH - closeSize) / 2);
        return new Rectangle(closeX, closeY, closeSize, closeSize);
    }

    /// <summary>Get the log viewer's close button bounds in screen coordinates.</summary>
    /// <param name="bounds">The close button bounds.</param>
    /// <returns>Returns false if the screen size isn't available yet.</returns>
    internal static bool TryGetViewerCloseButtonBounds(out Rectangle bounds)
    {
        Rectangle screen = Game1.game1.localMultiplayerWindow;
        int width = screen.Width;
        int height = screen.Height;
        if (width <= 0 || height <= 0)
        {
            Viewport viewport = Game1.game1.GraphicsDevice.Viewport;
            width = viewport.Width;
            height = viewport.Height;
        }
        if (width <= 0 || height <= 0)
        {
            bounds = default;
            return false;
        }

        float ui = Math.Clamp(MathF.Min(height / 720f, width / 1280f), 0.85f, 3f);
        int marginX = (int)MathF.Round(MathF.Max(width * 0.03f, 20f * ui));
        int containerW = Math.Min(width - (marginX * 2), (int)MathF.Round(1760f * ui));
        int containerX = (width - containerW) / 2;
        int topY = (int)MathF.Round(12f * ui);
        int headerH = Math.Max((int)MathF.Round(32f * ui), GetViewerCloseButtonSize(ui));
        bounds = GetViewerCloseButtonBounds(containerX, containerW, topY, headerH, ui);
        return true;
    }

    /// <summary>Close the on-demand log viewer (fades out).</summary>
    internal static void CloseViewer()
    {
        lock (StateLock)
        {
            if (!viewerOpen || isHiding)
                return;

            isHiding = true;
            fadeStartTimestamp = Environment.TickCount64;
        }
    }


    /*********
    ** Internal helpers (used by the renderer)
    *********/
    /// <summary>Copy the newest log lines into a caller-provided buffer.</summary>
    /// <param name="destination">The buffer to fill.</param>
    /// <param name="maxLines">The maximum number of lines to copy.</param>
    /// <param name="version">The log version the copy was made from.</param>
    /// <returns>Returns the number of lines copied (ordered oldest to newest).</returns>
    internal static int CopyTailLogLines(LogEntry[] destination, int maxLines, out long version)
    {
        lock (LogLock)
        {
            int count = Math.Min(Math.Min(maxLines, logCount), destination.Length);
            int offset = logCount - count;
            for (int i = 0; i < count; i++)
                destination[i] = LogBuffer[(logStart + offset + i) % MaxLogLines];
            version = logVersion;
            return count;
        }
    }


    /*********
    ** Private methods
    *********/
    /// <summary>Load the overlay font and register the draw hook once.</summary>
    private static void Initialize()
    {
        try
        {
            contentManager = Game1.game1.CreateContentManager(Game1.content.ServiceProvider, Game1.content.RootDirectory);
            font = contentManager.Load<SpriteFont>("Fonts\\SmallFont");
        }
        catch (Exception ex)
        {
            Console.WriteLine("Android loading overlay: couldn't load the overlay font: " + ex);
            font = null;
        }

        if (!drawHookRegistered)
        {
            SGameRunner.RegisterOnDraw(Draw);
            drawHookRegistered = true;
        }
    }

    private static void ResetLog()
    {
        lock (LogLock)
            ResetLogUnsafe();
    }

    private static void ResetLogUnsafe()
    {
        Array.Clear(LogBuffer, 0, LogBuffer.Length);
        logStart = 0;
        logCount = 0;
        logVersion++;
        warningCount = 0;
        errorCount = 0;
        lastErrorSource = null;
        lastErrorText = null;
    }

    private static void AppendLogLine(ConsoleLogLevel logLevel, string message)
    {
        if (string.IsNullOrEmpty(message))
            return;

        bool isFirstLine = true;
        int start = 0;
        while (start <= message.Length)
        {
            int end = start;
            while (end < message.Length && message[end] != '\r' && message[end] != '\n')
                end++;

            if (end > start)
                AddLogLine(logLevel, message.Substring(start, end - start), isFirstLine);

            isFirstLine = false;
            if (end >= message.Length)
                break;
            if (message[end] == '\r' && end + 1 < message.Length && message[end + 1] == '\n')
                end++;
            start = end + 1;
        }
    }

    private static void AddLogLine(ConsoleLogLevel level, string raw, bool isFirstLine)
    {
        LogEntry entry;
        if (TryParseHeader(raw, out string time, out string source, out string text))
            entry = new LogEntry(level, time, source, text, hasHeader: true);
        else
            entry = new LogEntry(level, string.Empty, string.Empty, raw, hasHeader: false);

        lock (LogLock)
        {
            if (logCount == MaxLogLines)
            {
                logStart = (logStart + 1) % MaxLogLines;
                logCount--;
            }
            LogBuffer[(logStart + logCount) % MaxLogLines] = entry;
            logCount++;
            logVersion++;

            if (level == ConsoleLogLevel.Warn)
                warningCount++;
            else if (level is ConsoleLogLevel.Error or ConsoleLogLevel.Critical)
            {
                errorCount++;
                if (isFirstLine)
                {
                    lastErrorSource = entry.HasHeader ? entry.Source : null;
                    lastErrorText = entry.Message;
                }
            }
        }
    }

    /// <summary>Try to parse SMAPI's <c>[HH:mm:ss LEVEL source] message</c> log prefix.</summary>
    private static bool TryParseHeader(string raw, out string time, out string source, out string text)
    {
        return TryParseHeaderParts(raw, out time, out _, out source, out text);
    }

    /// <summary>Try to parse SMAPI's <c>[HH:mm:ss LEVEL source] message</c> log prefix including the level token.</summary>
    private static bool TryParseHeaderParts(string raw, out string time, out string levelToken, out string source, out string text)
    {
        time = string.Empty;
        levelToken = string.Empty;
        source = string.Empty;
        text = string.Empty;

        if (raw.Length < 12 || raw[0] != '[')
            return false;

        int end = raw.IndexOf(']');
        if (end < 10)
            return false;

        string header = raw.Substring(1, end - 1);
        int firstSpace = header.IndexOf(' ');
        if (firstSpace != 8)
            return false;

        string timeToken = header.Substring(0, 8);
        if (timeToken[2] != ':' || timeToken[5] != ':')
            return false;

        int secondSpace = header.IndexOf(' ', firstSpace + 1);
        if (secondSpace <= firstSpace + 1)
            return false;

        time = timeToken;
        levelToken = header.Substring(firstSpace + 1, secondSpace - firstSpace - 1);
        source = header.Substring(secondSpace + 1).Trim();
        text = raw.Substring(end + 1);
        if (text.StartsWith(" ", StringComparison.Ordinal))
            text = text.Substring(1);
        return true;
    }

    private static bool TryParseLevelToken(string token, out ConsoleLogLevel level)
    {
        switch (token.Trim().ToUpperInvariant())
        {
            case "TRACE": level = ConsoleLogLevel.Trace; return true;
            case "DEBUG": level = ConsoleLogLevel.Debug; return true;
            case "INFO": level = ConsoleLogLevel.Info; return true;
            case "WARN": level = ConsoleLogLevel.Warn; return true;
            case "ERROR": level = ConsoleLogLevel.Error; return true;
            case "CRITICAL":
            case "FATAL": level = ConsoleLogLevel.Critical; return true;
            case "ALERT": level = ConsoleLogLevel.Alert; return true;
            case "SUCCESS": level = ConsoleLogLevel.Success; return true;
            default: level = ConsoleLogLevel.Info; return false;
        }
    }

    /// <summary>Read the current SMAPI log file into the overlay ring buffer for the log viewer.</summary>
    private static void LoadLogFileIntoBuffer()
    {
        try
        {
            string? path = FindLogFilePath();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                lock (LogLock)
                    ResetLogUnsafe();
                return;
            }

            // keep only the newest MaxLogLines raw lines
            var tail = new Queue<string>(MaxLogLines);
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(stream))
            {
                string? line;
                while ((line = reader.ReadLine()) is not null)
                {
                    if (tail.Count == MaxLogLines)
                        tail.Dequeue();
                    tail.Enqueue(line);
                }
            }

            var entries = new List<LogEntry>(MaxLogLines);
            int warnings = 0;
            int errors = 0;
            string? errorSource = null;
            string? errorText = null;
            ConsoleLogLevel currentLevel = ConsoleLogLevel.Info;

            foreach (string raw in tail)
            {
                if (string.IsNullOrWhiteSpace(raw))
                    continue;

                if (TryParseHeaderParts(raw, out string time, out string levelToken, out string source, out string text))
                {
                    if (!TryParseLevelToken(levelToken, out currentLevel))
                        currentLevel = ConsoleLogLevel.Info;

                    entries.Add(new LogEntry(currentLevel, time, source, text, hasHeader: true));

                    if (currentLevel == ConsoleLogLevel.Warn)
                        warnings++;
                    else if (currentLevel is ConsoleLogLevel.Error or ConsoleLogLevel.Critical)
                    {
                        errors++;
                        errorSource = source;
                        errorText = text;
                    }
                }
                else
                {
                    entries.Add(new LogEntry(currentLevel, string.Empty, string.Empty, raw, hasHeader: false));
                }
            }

            if (entries.Count > MaxLogLines)
                entries.RemoveRange(0, entries.Count - MaxLogLines);

            lock (LogLock)
            {
                ResetLogUnsafe();
                foreach (LogEntry entry in entries)
                    LogBuffer[logCount++] = entry;
                warningCount = warnings;
                errorCount = errors;
                lastErrorSource = errorSource;
                lastErrorText = errorText;
                logVersion++;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("Android loading overlay: couldn't read the log file for the viewer: " + ex);
            lock (LogLock)
                ResetLogUnsafe();
        }
    }

    private static string? FindLogFilePath()
    {
        try
        {
            string defaultPath = Path.Combine(Constants.LogDir, "SMAPI-latest.txt");
            if (File.Exists(defaultPath))
                return defaultPath;

            if (!Directory.Exists(Constants.LogDir))
                return null;

            string? newest = null;
            DateTime newestWrite = DateTime.MinValue;
            foreach (string file in Directory.GetFiles(Constants.LogDir, "SMAPI-latest*.txt"))
            {
                DateTime write = File.GetLastWriteTimeUtc(file);
                if (write > newestWrite)
                {
                    newestWrite = write;
                    newest = file;
                }
            }
            return newest;
        }
        catch
        {
            return null;
        }
    }

    private static FrameSnapshot BuildSnapshot(GameTime gameTime)
    {
        float alpha = 1f;
        float fadeProgress = 1f;
        bool hiding;
        bool viewer;

        lock (StateLock)
        {
            hiding = isHiding;
            viewer = viewerOpen && overlayUsers == 0;
            if (isVisible && fadeStartTimestamp > 0)
            {
                float elapsed = Environment.TickCount64 - fadeStartTimestamp;
                if (isHiding)
                {
                    fadeProgress = Math.Clamp(elapsed / FadeOutMilliseconds, 0f, 1f);
                    alpha = 1f - SmoothStep(fadeProgress);
                }
                else
                {
                    fadeProgress = Math.Clamp(elapsed / FadeInMilliseconds, 0f, 1f);
                    alpha = EaseOutCubic(fadeProgress);
                    if (fadeProgress >= 1f)
                        fadeStartTimestamp = 0;
                }
            }
        }

        int warnings, errors, lineCount;
        long version;
        string? errorSource, errorText;
        lock (LogLock)
        {
            warnings = warningCount;
            errors = errorCount;
            lineCount = logCount;
            version = logVersion;
            errorSource = lastErrorSource;
            errorText = lastErrorText;
        }

        int modsEntered = ModLoadCoordinator.EnteredMods;
        int modsTotal = ModLoadCoordinator.TotalMods;
        int contentPacks = ModLoadCoordinator.TotalContentPacks;
        string? currentMod = ModLoadCoordinator.CurrentModName;
        ModLoadCoordinator.ModLoadState modState = ModLoadCoordinator.State;
        ContentLoadCoordinator.ContentLoadState contentState = ContentLoadCoordinator.State;

        AndroidAudioCueManager? audio = AndroidAudioCueManager.Instance;
        bool audioLoading = audio?.IsLoadingCues ?? false;
        int audioSettled = audio?.SettledCueCount ?? 0;
        int audioTotal = audio?.TotalCueCount ?? 0;
        bool audioHasCues = audioTotal > 0 || audioLoading;

        bool modsDone = contentState != ContentLoadCoordinator.ContentLoadState.None
            || modState is ModLoadCoordinator.ModLoadState.AwaitingConfirmation or ModLoadCoordinator.ModLoadState.Confirmed;
        if (modsDone && modsTotal < 0)
            modsTotal = modsEntered;

        LoadingPhase phase;
        if (viewer)
            phase = LoadingPhase.Viewing;
        else if (hiding)
            phase = LoadingPhase.Ready;
        else if (!modsDone)
            phase = modsTotal < 0 ? LoadingPhase.PreparingMods : LoadingPhase.LaunchingMods;
        else if (contentState != ContentLoadCoordinator.ContentLoadState.Loaded)
            phase = LoadingPhase.LoadingContent;
        else if (audioLoading)
            phase = LoadingPhase.LoadingAudio;
        else
            phase = LoadingPhase.Finishing;

        float delta = (float)Math.Clamp(gameTime.ElapsedGameTime.TotalSeconds, 0d, 0.1d);

        return new FrameSnapshot(
            alpha: alpha,
            isHiding: hiding,
            isViewer: viewer,
            phase: phase,
            modsEntered: modsEntered,
            modsTotal: modsTotal,
            contentPacks: contentPacks,
            currentModName: currentMod,
            contentState: contentState,
            audioLoading: audioLoading,
            audioHasCues: audioHasCues,
            audioSettled: audioSettled,
            audioTotal: audioTotal,
            warnings: warnings,
            errors: errors,
            lastErrorSource: errorSource,
            lastErrorText: errorText,
            logCount: lineCount,
            logVersion: version,
            animationSeconds: (float)gameTime.TotalGameTime.TotalSeconds,
            deltaSeconds: delta,
            fadeProgress: fadeProgress
        );
    }

    private static void Draw(GameTime gameTime)
    {
        if (!isVisible)
            return;

        FrameSnapshot snapshot;
        try
        {
            snapshot = BuildSnapshot(gameTime);
        }
        catch (Exception ex)
        {
            LogRendererFailure(ex);
            return;
        }

        if (snapshot.Alpha <= 0f)
        {
            if (snapshot.IsHiding)
                CompleteFadeOut();
            return;
        }

        if (!rendererFailed && font is not null)
        {
            try
            {
                LoadingOverlayRenderer.Draw(gameTime, snapshot, font);
                return;
            }
            catch (Exception ex)
            {
                LogRendererFailure(ex);
            }
        }

        DrawFallback(snapshot);
    }

    private static float SmoothStep(float t)
    {
        return t * t * (3f - 2f * t);
    }

    private static float EaseOutCubic(float t)
    {
        float inv = 1f - t;
        return 1f - (inv * inv * inv);
    }

    private static void CompleteFadeOut()
    {
        lock (StateLock)
        {
            if (overlayUsers > 0)
                return;

            isVisible = false;
            isHiding = false;
            viewerOpen = false;
            fadeStartTimestamp = 0;

            lock (LogLock)
                ResetLogUnsafe();
        }
    }

    private static void LogRendererFailure(Exception ex)
    {
        rendererFailed = true;
        if (rendererFailureLogged)
            return;

        rendererFailureLogged = true;
        Console.WriteLine("Android loading overlay renderer failed, using fallback: " + ex);
    }

    /// <summary>Plain-text fallback used if the styled renderer fails, so startup info stays visible.</summary>
    private static void DrawFallback(FrameSnapshot snapshot)
    {
        if (font is null)
            return;

        try
        {
            int count = CopyTailLogLines(FallbackBuffer, FallbackBuffer.Length, out _);
            var spriteBatch = Game1.spriteBatch;
            Game1.game1.GraphicsDevice.Clear(Color.Black);
            spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);

            var screenSize = Game1.game1.localMultiplayerWindow;
            float lineHeight = font.MeasureString("AAA").Y * 1.3f;
            for (int i = 0; i < count; i++)
            {
                LogEntry line = FallbackBuffer[count - i - 1];
                float y = screenSize.Height - 30 - (lineHeight * (i + 1));
                if (y < 0)
                    break;

                string text = line.HasHeader
                    ? $"{line.Time} {line.Source}: {line.Message}"
                    : line.Message;
                spriteBatch.DrawString(font, text, new Vector2(100, y), GetFallbackColor(line.Level) * snapshot.Alpha, 0f, Vector2.Zero, 1.3f, SpriteEffects.None, 10);
            }

            spriteBatch.End();
        }
        catch (Exception ex)
        {
            if (!rendererFailureLogged)
                LogRendererFailure(ex);
        }
    }

    private static Color GetFallbackColor(ConsoleLogLevel logLevel)
    {
        switch ((LogLevel)logLevel)
        {
            case LogLevel.Alert:
                return new Color(155, 56, 255);
            case LogLevel.Warn:
                return new Color(255, 146, 56);
            case LogLevel.Error:
                return new Color(255, 56, 70);
            default:
                return Color.White;
        }
    }
}
