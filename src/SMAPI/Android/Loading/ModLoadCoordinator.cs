using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Android.ModFixes;
using StardewModdingAPI.Framework;
using StardewModdingAPI.Framework.Logging;
using StardewModdingAPI.Internal.ConsoleWriting;
using StardewValley;

namespace StardewModdingAPI.Android.Loading;

/// <summary>Loads mods in the background and optionally renders their log on screen while they start.</summary>
internal static class ModLoadCoordinator
{
    /// <summary>Where the mod loader stands in the startup sequence.</summary>
    public enum ModLoadState
    {
        None = 0,
        Starting = 1,
        AwaitingConfirmation = 2,
        Confirmed = 3
    }

    /// <summary>How long the on-screen log keeps a line, in lines of text.</summary>
    private const float OverlayFontScale = 1.3f;

    private static readonly object stateLock = new();
    private static readonly object pendingEntriesLock = new();
    private static readonly object overlayLinesLock = new();

    private static ModLoadState state = ModLoadState.None;
    private static readonly Queue<Task> pendingModEntries = new();
    private static readonly List<OverlayLine> overlayLines = new();

    private static SpriteFont? overlayFont;
    private static LocalizedContentManager? overlayContent;
    private static float overlayLineHeight;
    private static int overlayUsers;
    private static bool isOverlayInitialized;

    /// <summary>The current load state.</summary>
    public static ModLoadState State
    {
        get
        {
            lock (stateLock)
                return state;
        }
        set
        {
            lock (stateLock)
                state = value;
        }
    }

    private static bool IsOverlayVisible
    {
        get
        {
            lock (stateLock)
                return overlayUsers > 0;
        }
    }

    /// <summary>Run one queued mod entry method on the main thread, if any is waiting.</summary>
    internal static void RunPendingModEntries()
    {
        // Wait for the game's threaded init tasks (sounds/serializers) before mods can run.
        // Mods like SVE wrap AmbientLocationSounds.engine in Entry(), which races with the
        // background InitializeSounds thread and otherwise captures a null cue.
        if (!ContentLoadCoordinator.SoundsInitialized || !ContentLoadCoordinator.SerializersInitialized)
            return;

        Task? pending;
        lock (pendingEntriesLock)
            pendingModEntries.TryDequeue(out pending);

        if (pending is null)
            return;

        try
        {
            pending.RunSynchronously();
        }
        catch (Exception ex)
        {
            Console.WriteLine("exception on task: " + ex);
        }
    }

    /// <summary>Queue a mod's entry method to run on the main thread, and wait for it.</summary>
    /// <param name="mod">The mod to start.</param>
    internal static void StartModEntry(IMod mod)
    {
        var entryTask = new Task(() =>
        {
            mod.Entry(mod.Helper);
            ModFixRegistry.Instance.NotifyPostEntry(mod);
        });

        lock (pendingEntriesLock)
            pendingModEntries.Enqueue(entryTask);

        try
        {
            entryTask.Wait();
        }
        catch (Exception)
        {
            throw entryTask.Exception!;
        }
    }

    /// <summary>Start mirroring SMAPI log output onto the game screen.</summary>
    internal static void ShowLogOverlay()
    {
        if (!isOverlayInitialized)
        {
            overlayContent = Game1.game1.CreateContentManager(Game1.content.ServiceProvider, Game1.content.RootDirectory);
            overlayFont = overlayContent.Load<SpriteFont>("Fonts\\SmallFont");
            overlayLineHeight = overlayFont.MeasureString("AAA").Y;
            SGameRunner.RegisterOnDraw(DrawOverlay);
            isOverlayInitialized = true;
        }

        lock (stateLock)
        {
            if (overlayUsers++ > 0)
                return;
        }

        Monitor.RegisterOnLogImpl(AppendLogLine);
        ClearOverlay();
    }

    /// <summary>Stop mirroring SMAPI log output onto the game screen.</summary>
    internal static void HideLogOverlay()
    {
        lock (stateLock)
        {
            if (overlayUsers <= 0)
                return;
            overlayUsers--;
            if (overlayUsers > 0)
                return;
        }

        Monitor.UnregisterOnLogImpl(AppendLogLine);
        ClearOverlay();
    }

    private static void ClearOverlay()
    {
        lock (overlayLinesLock)
            overlayLines.Clear();
    }

    private static void AppendLogLine(ConsoleLogLevel logLevel, string message)
    {
        lock (overlayLinesLock)
        {
            foreach (string line in message.Split(["\r\n", "\n", "\r"], StringSplitOptions.None))
                overlayLines.Add(new OverlayLine(logLevel, line));
        }
    }

    private static void DrawOverlay(GameTime gameTime)
    {
        if (!IsOverlayVisible || overlayFont is null)
            return;

        OverlayLine[] lines;
        lock (overlayLinesLock)
            lines = overlayLines.ToArray();

        var spriteBatch = Game1.spriteBatch;
        spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);

        var screenSize = Game1.game1.localMultiplayerWindow;
        Game1.game1.GraphicsDevice.Clear(Color.Black);

        Color lineColor = Color.White;
        for (int index = 0; index < lines.Length; index++)
        {
            // draw newest line at the bottom, older lines above it
            OverlayLine line = lines[lines.Length - index - 1];
            float lineHeight = OverlayFontScale * overlayLineHeight;
            int startDrawY = screenSize.Height - 30;
            var position = new Vector2(100, startDrawY - (lineHeight + (lineHeight * index)));
            if (position.Y < 0)
                break;

            lineColor = GetColor(line.Level);
            spriteBatch.DrawString(overlayFont, line.Text, position, lineColor,
                0f, Vector2.Zero, OverlayFontScale, SpriteEffects.None, 10);
        }

        spriteBatch.End();
    }

    private static Color GetColor(ConsoleLogLevel logLevel)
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

    /// <summary>One line queued for the on-screen log overlay.</summary>
    private readonly struct OverlayLine
    {
        public OverlayLine(ConsoleLogLevel level, string text)
        {
            this.Level = level;
            this.Text = text;
        }

        public ConsoleLogLevel Level { get; }

        public string Text { get; }
    }
}
