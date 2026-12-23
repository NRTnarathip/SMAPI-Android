using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI.Android.Loading;
using StardewModdingAPI.Internal.ConsoleWriting;
using StardewValley;

namespace StardewModdingAPI.Android.UI;

/// <summary>Draws the modern dark loading overlay: progress card, stepper, stats, and live log console.</summary>
internal static class LoadingOverlayRenderer
{
    /*********
    ** Nested types
    *********/
    private struct LogVisualRow
    {
        public ConsoleLogLevel Level;
        public string Time;
        public string Source;
        public string Text;
        public bool HasHeader;
    }

    /*********
    ** Palette
    *********/
    private static readonly Color BgTop = new(10, 14, 26);
    private static readonly Color BgBottom = new(17, 24, 39);
    private static readonly Color CardFill = new(20, 27, 45);
    private static readonly Color CardBorder = new(43, 55, 82);
    private static readonly Color ConsoleFill = new(11, 17, 32);
    private static readonly Color BarTrack = new(27, 37, 60);
    private static readonly Color Accent = new(245, 166, 35);
    private static readonly Color AccentSoft = new(255, 198, 92);
    private static readonly Color TextPrimary = new(232, 237, 247);
    private static readonly Color TextSecondary = new(168, 179, 199);
    private static readonly Color TextMuted = new(111, 124, 147);
    private static readonly Color SourceColor = new(143, 163, 200);
    private static readonly Color Success = new(95, 211, 141);
    private static readonly Color Warn = new(245, 176, 76);
    private static readonly Color Error = new(255, 93, 108);
    private static readonly Color Alert = new(180, 140, 255);
    private static readonly Color Info = new(143, 184, 255);
    private static readonly Color WarnMessage = new(255, 217, 160);
    private static readonly Color ErrorMessage = new(255, 194, 200);
    private static readonly Color AlertMessage = new(217, 200, 255);

    private static readonly string[] LevelLabels = ["TRACE", "DEBUG", "INFO", "WARN", "ERROR", "FATAL", "ALERT", "SUCCESS"];
    private static readonly string[] TitleLogIconRows =
    [
        " ######################### ",
        "#o+++++++++++++++++++++++o#",
        "#+ooooooooooooooooooooooo+#",
        "###########################",
        "#ss#sssssssssssssssssss#ss#",
        "#ss#mmmmmmmmmmmmmmmmmms#ss#",
        "#oo#mmh............hmms#oo#",
        "#o+smh..............hms#o+#",
        "#o+sm................ms#o+#",
        "#o+sm...XXXXXXXXXXX..ms#o+#",
        "#o+sm...XXXXXXXXXXX..ms#o+#",
        "#o+sm................ms#o+#",
        "#o+sm...XXXXXXXXXXX..ms#o+#",
        "#o+sm...XXXXXXXXXXX..ms#o+#",
        "#o+sm................ms#o+#",
        "#o+sm...XXXXXXXX.....ms#o+#",
        "#o+sm...XXXXXXXX.....ms#o+#",
        "#o+sm................ms#o+#",
        "#o+#mh..............hms#o+#",
        "#o+#smh............hmms#o+#",
        "#oo#ssmmmmmmmmmmmmhmmss#so#",
        "#######sssssssssssss#####s#",
        "#o+++++++++++++++++++++++o#",
        "#ooooooooooooooooooooooooo#",
        "########################## ",
    ];

    /*********
    ** Graphics resources
    *********/
    private static GraphicsDevice? cachedDevice;
    private static int cachedUiKey;
    private static Texture2D? pixelTexture;
    private static Texture2D? dotTexture;
    private static Texture2D? gradientTexture;
    private static int gradientHeight;
    private static Texture2D? titleLogIconIdle;
    private static Texture2D? titleLogIconHover;
    private static readonly Dictionary<(int Radius, int Border), Texture2D> RoundedTextures = new();

    /*********
    ** Layout caches
    *********/
    private static SpriteFont? cachedFont;
    private static float baseLineHeight;
    private static string? versionSubtitle;

    private static bool derivedValid;
    private static LoadingOverlay.LoadingPhase derivedPhase;
    private static int derivedEntered;
    private static int derivedTotal;
    private static int derivedPacks;
    private static int derivedWarnings;
    private static int derivedErrors;
    private static int derivedAudioSettled;
    private static int derivedAudioTotal;
    private static bool derivedAudioHas;
    private static bool derivedAudioLoading;
    private static string? derivedMod;
    private static string stageLabel = string.Empty;
    private static string stageCounter = string.Empty;
    private static string stageDetail = string.Empty;
    private static string cachedStatsText = string.Empty;
    private static float targetProgress;
    private static bool indeterminate;

    private static float displayedProgress;
    private static LoadingOverlay.LoadingPhase displayedPhase;
    private static bool displayedPhaseValid;

    private static readonly LoadingOverlay.LogEntry[] rawCopyBuffer = new LoadingOverlay.LogEntry[64];
    private static readonly List<LogVisualRow> cachedRows = new();
    private static readonly List<string> wrapScratch = new();
    private static long cachedLogVersion = -1;
    private static int cachedLogMessageWidth = -1;
    private static int cachedLogMaxRows = -1;
    private static int cachedLogScaleKey = -1;


    /*********
    ** Draw
    *********/
    /// <summary>Draw one frame of the loading overlay.</summary>
    internal static void Draw(GameTime gameTime, LoadingOverlay.FrameSnapshot snapshot, SpriteFont font)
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
            return;

        GraphicsDevice device = Game1.game1.GraphicsDevice;
        float ui = Math.Clamp(MathF.Min(height / 720f, width / 1280f), 0.85f, 3f);
        EnsureResources(device, height, ui);
        EnsureFontMetrics(font);

        float alpha = snapshot.Alpha;
        int cardRadius = Math.Max(6, (int)MathF.Round(16f * ui));

        float titleScale = ScaleFor(28f * ui);
        float subtitleScale = ScaleFor(20f * ui);
        float stageScale = ScaleFor(36f * ui);
        float counterScale = ScaleFor(28f * ui);
        float detailScale = ScaleFor(24f * ui);
        float statsScale = ScaleFor(20f * ui);
        float calloutScale = ScaleFor(22f * ui);
        float logScale = ScaleFor(28f * ui);
        float pillTextScale = ScaleFor(19f * ui);

        UpdateDerived(snapshot);

        // layout
        int marginX = (int)MathF.Round(MathF.Max(width * 0.03f, 20f * ui));
        int containerW = Math.Min(width - (marginX * 2), (int)MathF.Round(1760f * ui));
        int containerX = (width - containerW) / 2;
        int topY = (int)MathF.Round(12f * ui);
        int headerH = (int)MathF.Round(32f * ui);
        if (snapshot.IsViewer)
            headerH = Math.Max(headerH, LoadingOverlay.GetViewerCloseButtonSize(ui));
        int gap = (int)MathF.Round(8f * ui);

        string? calloutText = null;
        if (snapshot.Errors > 0 && !string.IsNullOrEmpty(snapshot.LastErrorText))
        {
            string source = snapshot.LastErrorSource ?? string.Empty;
            calloutText = source.Length > 0
                ? $"Latest error · {source}: {snapshot.LastErrorText}"
                : $"Latest error · {snapshot.LastErrorText}";
        }

        int cardPadding = (int)MathF.Round(12f * ui);
        int stageRowH = (int)MathF.Round(38f * ui);
        int barGap = (int)MathF.Round(6f * ui);
        int barH = Math.Max(8, (int)MathF.Round(10f * ui));
        int calloutH = calloutText is null ? 0 : Math.Max(26, (int)MathF.Round(34f * ui));
        int calloutGap = calloutText is null ? 0 : (int)MathF.Round(8f * ui);
        int progressCardH = cardPadding + stageRowH
            + (snapshot.IsViewer ? 0 : barGap + barH)
            + calloutGap + calloutH + cardPadding;

        int progressCardY = topY + headerH + (int)MathF.Round(6f * ui);

        int logCardY = progressCardY + progressCardH + gap;
        int logCardBottom = height - (int)MathF.Round(12f * ui);
        int logCardH = Math.Max((int)MathF.Round(150f * ui), logCardBottom - logCardY);

        SpriteBatch spriteBatch = Game1.spriteBatch;
        bool begun = false;
        try
        {
            spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);
            begun = true;

            // backdrop (bottom layer is alpha-blended so the fade-out reveals the title screen)
            if (gradientTexture is not null)
                spriteBatch.Draw(gradientTexture, new Rectangle(0, 0, width, height), new Rectangle(0, 0, 1, gradientHeight), Color.White * alpha);

            // content slides/scales subtly during the fade while the backdrop stays full-screen
            bool animateContent = snapshot.FadeProgress < 0.999f;
            if (animateContent)
            {
                spriteBatch.End();
                Matrix transform = BuildContentTransform(width, height, ui, snapshot);
                spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, transformMatrix: transform);
            }

            DrawHeader(spriteBatch, font, snapshot, containerX, containerW, topY, headerH, titleScale, subtitleScale, pillTextScale, ui, alpha);

            // compact status card: one row (stage + counter + detail + stats) + progress bar
            var progressCardRect = new Rectangle(containerX, progressCardY, containerW, progressCardH);
            DrawRoundedRect(spriteBatch, progressCardRect, cardRadius, CardFill * alpha);

            int innerX = containerX + cardPadding;
            int innerW = containerW - (cardPadding * 2);
            int y = progressCardY + cardPadding;

            // stats text right-aligned on the same row
            Vector2 statsSize = font.MeasureString(cachedStatsText) * statsScale;
            int statsX = innerX + innerW - (int)MathF.Ceiling(statsSize.X);
            Color statsColor = snapshot.Errors > 0
                ? ErrorMessage
                : snapshot.Warnings > 0
                    ? WarnMessage
                    : TextMuted;
            DrawText(spriteBatch, font, cachedStatsText, statsX, y + (stageRowH - statsSize.Y) * 0.5f, statsScale, statsColor, alpha);

            float rightLimit = statsX - (14f * ui);

            // stage label
            Vector2 stageSize = font.MeasureString(stageLabel) * stageScale;
            DrawText(spriteBatch, font, stageLabel, innerX, y + (stageRowH - stageSize.Y) * 0.5f, stageScale, TextPrimary, alpha);
            float x = innerX + stageSize.X + (12f * ui);

            // optional counter
            if (stageCounter.Length > 0)
            {
                Vector2 counterSize = font.MeasureString(stageCounter) * counterScale;
                if (x + counterSize.X <= rightLimit)
                {
                    DrawText(spriteBatch, font, stageCounter, x, y + (stageRowH - counterSize.Y) * 0.5f, counterScale, TextSecondary, alpha);
                    x += counterSize.X + (12f * ui);
                }
            }

            // inline detail (current mod / audio / hint)
            float detailMaxW = rightLimit - x;
            if (detailMaxW > 60f * ui)
            {
                Color detailColor = snapshot.Phase == LoadingOverlay.LoadingPhase.LaunchingMods && snapshot.CurrentModName is not null
                    ? AccentSoft
                    : TextSecondary;
                string detail = FitText(font, stageDetail, detailScale, detailMaxW);
                Vector2 detailSize = font.MeasureString(detail) * detailScale;
                DrawText(spriteBatch, font, detail, x, y + (stageRowH - detailSize.Y) * 0.5f, detailScale, detailColor, alpha);
            }

            y += stageRowH;

            // progress bar
            if (!snapshot.IsViewer)
            {
                y += barGap;
                DrawProgressBar(spriteBatch, innerX, y, innerW, barH, snapshot, ui, alpha);
                y += barH;
            }

            // latest error callout
            if (calloutText is not null)
            {
                y += calloutGap;
                var calloutRect = new Rectangle(innerX, y, innerW, calloutH);
                DrawRoundedRect(spriteBatch, calloutRect, Math.Max(4, (int)MathF.Round(10f * ui)), Color.Lerp(CardFill, Error, 0.18f) * alpha);
                spriteBatch.Draw(pixelTexture, new Rectangle(innerX + (int)MathF.Round(10f * ui), y + (int)MathF.Round(7f * ui), Math.Max(2, (int)MathF.Round(4f * ui)), calloutH - (int)MathF.Round(14f * ui)), Error * alpha);

                float textX = innerX + (int)MathF.Round(22f * ui);
                float maxTextW = innerW - (int)MathF.Round(34f * ui);
                string callout = FitText(font, calloutText, calloutScale, maxTextW);
                float textY = y + (calloutH - (font.MeasureString(callout).Y * calloutScale)) * 0.5f;
                DrawText(spriteBatch, font, callout, textX, textY, calloutScale, ErrorMessage, alpha);
            }

            // log panel (single flat surface, no header/footer/borders)
            var logPanelRect = new Rectangle(containerX, logCardY, containerW, logCardH);
            DrawRoundedRect(spriteBatch, logPanelRect, cardRadius, ConsoleFill * alpha);

            int logPadding = (int)MathF.Round(14f * ui);
            DrawLogRows(spriteBatch, font, snapshot, logScale, containerX + logPadding, logCardY + logPadding, containerW - (logPadding * 2), logCardH - (logPadding * 2), ui, alpha);
        }
        finally
        {
            if (begun)
                spriteBatch.End();
        }
    }


    /*********
    ** Header / cards
    *********/
    private static void DrawHeader(
        SpriteBatch spriteBatch,
        SpriteFont font,
        LoadingOverlay.FrameSnapshot snapshot,
        int containerX,
        int containerW,
        int topY,
        int headerH,
        float titleScale,
        float subtitleScale,
        float pillTextScale,
        float ui,
        float alpha)
    {
        versionSubtitle ??= $"v{Constants.ApiVersionForAndroid}-{AndroidBuildInfo.CommitLabel} · Stardew Valley {Constants.GameVersion} · Android";

        // status pill + close button on the right
        string statusText = snapshot.IsViewer ? "LOG" : snapshot.IsHiding ? "READY" : "LOADING";
        Color statusColor = snapshot.IsViewer ? Accent : snapshot.IsHiding ? Success : Accent;
        int pillH = (int)MathF.Round(26f * ui);
        float dotSize = MathF.Round(8f * ui);
        Vector2 statusSize = font.MeasureString(statusText) * pillTextScale;
        int pillPad = (int)MathF.Round(10f * ui);
        int pillW = pillPad * 2 + (int)dotSize + (int)MathF.Round(6f * ui) + (int)MathF.Ceiling(statusSize.X);
        Rectangle closeBounds = snapshot.IsViewer
            ? LoadingOverlay.GetViewerCloseButtonBounds(containerX, containerW, topY, headerH, ui)
            : default;
        int closeGap = snapshot.IsViewer ? (int)MathF.Round(8f * ui) : 0;
        int pillX = containerX + containerW - pillW - (snapshot.IsViewer ? closeBounds.Width + closeGap : 0);
        int pillY = topY + (int)((headerH - pillH) * 0.5f);
        var pillRect = new Rectangle(pillX, pillY, pillW, pillH);
        DrawRoundedRect(spriteBatch, pillRect, pillH / 2, Color.Lerp(CardFill, statusColor, 0.16f) * alpha);

        float pulse = snapshot.IsHiding || snapshot.IsViewer ? 1f : 0.55f + 0.45f * MathF.Sin(snapshot.AnimationSeconds * 4.2f);
        DrawCircle(spriteBatch, pillX + pillPad + dotSize * 0.5f, pillY + pillH * 0.5f, dotSize, statusColor, pulse * alpha);
        DrawText(spriteBatch, font, statusText, pillX + pillPad + dotSize + 6f * ui, pillY + (pillH - statusSize.Y) * 0.5f, pillTextScale, statusColor, alpha);

        if (snapshot.IsViewer)
            DrawViewerCloseButton(spriteBatch, closeBounds, alpha);

        // compact single-line brand + version
        Vector2 titleSize = font.MeasureString("SMAPI") * titleScale;
        Vector2 subtitleSize = font.MeasureString(versionSubtitle) * subtitleScale;
        int titleY = topY + (int)((headerH - titleSize.Y) * 0.5f);
        int subtitleY = topY + (int)((headerH - subtitleSize.Y) * 0.5f);
        DrawText(spriteBatch, font, "SMAPI", containerX, titleY, titleScale, AccentSoft, alpha);

        int subtitleX = containerX + (int)titleSize.X + (int)MathF.Round(12f * ui);
        float subtitleMaxW = pillX - (int)MathF.Round(10f * ui) - subtitleX;
        string subtitle = FitText(font, versionSubtitle, subtitleScale, subtitleMaxW);
        DrawText(spriteBatch, font, subtitle, subtitleX, subtitleY, subtitleScale, TextSecondary, alpha);
    }

    private static void DrawViewerCloseButton(SpriteBatch spriteBatch, Rectangle bounds, float alpha)
    {
        MouseState mouse = Game1.input.GetMouseState();
        bool hovered = bounds.Contains(mouse.X, mouse.Y);
        Color fill = hovered
            ? Color.Lerp(CardFill, Error, 0.42f)
            : Color.Lerp(CardFill, TextSecondary, 0.16f);
        DrawRoundedRect(spriteBatch, bounds, bounds.Height / 2, fill * alpha);

        float thickness = MathF.Max(2f, MathF.Round(bounds.Width * 0.075f));
        float length = MathF.Round(bounds.Width * 0.42f);
        Vector2 center = new(bounds.Center.X, bounds.Center.Y);
        Color crossColor = (hovered ? TextPrimary : TextSecondary) * alpha;
        float rotation = MathF.PI / 4f;
        spriteBatch.Draw(pixelTexture, center, null, crossColor, rotation, new Vector2(0.5f, 0.5f), new Vector2(length, thickness), SpriteEffects.None, 0f);
        spriteBatch.Draw(pixelTexture, center, null, crossColor, -rotation, new Vector2(0.5f, 0.5f), new Vector2(length, thickness), SpriteEffects.None, 0f);
    }

    private static void DrawProgressBar(SpriteBatch spriteBatch, int x, int y, int width, int height, LoadingOverlay.FrameSnapshot snapshot, float ui, float alpha)
    {
        int radius = height / 2;
        int trackRadius = Math.Min(radius, Math.Max(1, width / 2));
        var trackRect = new Rectangle(x, y, width, height);
        DrawRoundedRect(spriteBatch, trackRect, trackRadius, BarTrack * alpha);

        if (indeterminate)
        {
            float highlightW = MathF.Max(height * 2.5f, width * 0.26f);
            float t = (snapshot.AnimationSeconds * 0.5f) % 2f;
            float pos = t < 1f ? t : 2f - t;
            int highlightX = x + (int)((width - highlightW) * pos);
            DrawRoundedRect(spriteBatch, new Rectangle(highlightX, y, (int)highlightW, height), trackRadius, Accent * (0.85f * alpha));
            return;
        }

        if (!displayedPhaseValid || displayedPhase != snapshot.Phase)
        {
            displayedPhase = snapshot.Phase;
            displayedPhaseValid = true;
            displayedProgress = targetProgress >= 1f ? targetProgress : 0f;
        }
        float speed = MathF.Min(1f, snapshot.DeltaSeconds * 8f);
        displayedProgress += (targetProgress - displayedProgress) * speed;
        if (MathF.Abs(targetProgress - displayedProgress) < 0.002f)
            displayedProgress = targetProgress;

        int fillW = (int)MathF.Round(width * Math.Clamp(displayedProgress, 0f, 1f));
        if (fillW > 0)
        {
            fillW = Math.Max(fillW, height);
            fillW = Math.Min(fillW, width);
            Color fillColor = snapshot.Phase == LoadingOverlay.LoadingPhase.Ready ? Success : Accent;
            DrawRoundedRect(spriteBatch, new Rectangle(x, y, fillW, height), trackRadius, fillColor * alpha);
        }
    }

    /// <summary>Build the subtle scale/slide transform applied to the overlay content during a fade.</summary>
    private static Matrix BuildContentTransform(int width, int height, float ui, LoadingOverlay.FrameSnapshot snapshot)
    {
        float scale;
        float offsetY;
        if (snapshot.IsHiding)
        {
            float t = SmoothStep(snapshot.FadeProgress);
            scale = 1f - (0.012f * t);
            offsetY = -10f * ui * t;
        }
        else
        {
            float t = EaseOutCubic(snapshot.FadeProgress);
            scale = 0.975f + (0.025f * t);
            offsetY = (1f - t) * 18f * ui;
        }

        float centerX = width * 0.5f;
        float centerY = height * 0.5f;
        return Matrix.CreateTranslation(-centerX, -centerY, 0f)
            * Matrix.CreateScale(scale, scale, 1f)
            * Matrix.CreateTranslation(centerX, centerY + offsetY, 0f);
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

    /// <summary>Draw the title-screen log button as a pixel-art icon matching the game's other corner buttons.</summary>
    internal static void DrawTitleLogButton(SpriteBatch spriteBatch, Rectangle bounds, bool hovered)
    {
        GraphicsDevice device = spriteBatch.GraphicsDevice;
        if (cachedDevice != device)
        {
            DisposeResources();
            cachedDevice = device;
        }

        if (titleLogIconIdle is null || titleLogIconHover is null)
        {
            titleLogIconIdle = CreateTitleLogIconTexture(device, hover: false);
            titleLogIconHover = CreateTitleLogIconTexture(device, hover: true);
        }

        spriteBatch.Draw(hovered ? titleLogIconHover : titleLogIconIdle, bounds, Color.White);
    }

    private static Texture2D CreateTitleLogIconTexture(GraphicsDevice device, bool hover)
    {
        const int width = 27;
        const int height = 25;
        var data = new Color[width * height];
        for (int y = 0; y < height; y++)
        {
            string row = TitleLogIconRows[y];
            for (int x = 0; x < width; x++)
                data[(y * width) + x] = GetTitleIconColor(row[x], hover);
        }

        var texture = new Texture2D(device, width, height);
        texture.SetData(data);
        return texture;
    }

    private static Color GetTitleIconColor(char symbol, bool hover)
    {
        Color color;
        switch (symbol)
        {
            case '#': color = new Color(63, 15, 8); break;
            case '.': color = new Color(255, 215, 137); break;
            case 'X': color = new Color(239, 115, 115); break;
            case 'o': color = new Color(226, 122, 62); break;
            case '+': color = new Color(255, 190, 101); break;
            case 's': color = new Color(150, 71, 58); break;
            case 'm': color = new Color(219, 128, 83); break;
            case 'h': color = new Color(249, 177, 99); break;
            default: return Color.Transparent;
        }

        if (hover)
        {
            color = new Color(
                Math.Min(255, (int)(color.R * 1.12f)),
                Math.Min(255, (int)(color.G * 1.12f)),
                Math.Min(255, (int)(color.B * 1.12f)),
                255
            );
        }
        return color;
    }


    /*********
    ** Log console
    *********/
    private static void DrawLogRows(
        SpriteBatch spriteBatch,
        SpriteFont font,
        LoadingOverlay.FrameSnapshot snapshot,
        float logScale,
        int innerX,
        int innerY,
        int innerW,
        int innerH,
        float ui,
        float alpha)
    {
        if (innerW <= 0 || innerH <= 0)
            return;

        float lineH = MeasureLineHeight(font, logScale);
        float rowH = lineH + 4f * ui;
        int maxRows = Math.Max(1, (int)MathF.Floor(innerH / rowH));
        maxRows = Math.Min(maxRows, rawCopyBuffer.Length);

        float timeW = font.MeasureString("00:00:00").X * logScale + 12f * ui;
        float levelW = MeasureMaxLevelLabelWidth(font, logScale) + 12f * ui;
        float sourceW = MathF.Min(MathF.Round(300f * ui), innerW * 0.24f);
        float messageW = innerW - timeW - levelW - sourceW;
        if (messageW < 240f * ui)
        {
            sourceW = MathF.Max(0f, innerW - timeW - levelW - 240f * ui);
            messageW = innerW - timeW - levelW - sourceW;
        }

        EnsureLogLayout(snapshot, font, logScale, messageW, maxRows);

        int rowCount = Math.Min(maxRows, cachedRows.Count);
        if (rowCount <= 0)
            return;

        float timeX = innerX;
        float levelX = innerX + timeW;
        float sourceX = innerX + timeW + levelW;
        float messageX = innerX + timeW + levelW + sourceW;
        float startY = innerY + innerH - (rowCount * rowH);
        int startIndex = cachedRows.Count - rowCount;

        for (int i = 0; i < rowCount; i++)
        {
            LogVisualRow row = cachedRows[startIndex + i];
            float rowY = startY + (i * rowH);

            // subtle alternating row shading so adjacent log lines are easy to tell apart
            if ((i & 1) == 1)
            {
                spriteBatch.Draw(
                    pixelTexture,
                    new Rectangle(innerX, (int)MathF.Round(rowY), innerW, (int)MathF.Round(rowH)),
                    Color.White * (0.045f * alpha)
                );
            }

            Color? highlight = GetHighlightColor(row.Level);
            if (highlight.HasValue)
            {
                var highlightRect = new Rectangle(innerX, (int)rowY, innerW, (int)MathF.Max(1f, rowH - 2f * ui));
                DrawRoundedRect(spriteBatch, highlightRect, Math.Max(3, (int)MathF.Round(6f * ui)), highlight.Value * (0.10f * alpha));
                spriteBatch.Draw(
                    pixelTexture,
                    new Rectangle(innerX, (int)(rowY + 4f * ui), Math.Max(2, (int)MathF.Round(3f * ui)), (int)MathF.Max(2f, rowH - 8f * ui)),
                    highlight.Value * (0.9f * alpha)
                );
            }

            float textY = rowY + ((rowH - lineH) * 0.5f);
            if (row.HasHeader)
            {
                DrawText(spriteBatch, font, row.Time, timeX, textY, logScale, TextMuted, alpha);
                DrawText(spriteBatch, font, GetLevelLabel(row.Level), levelX, textY, logScale, GetLevelColor(row.Level), alpha);
                if (sourceW > 0 && row.Source.Length > 0)
                {
                    string source = FitText(font, row.Source, logScale, sourceW - 10f * ui);
                    DrawText(spriteBatch, font, source, sourceX, textY, logScale, SourceColor, alpha);
                }
            }

            DrawText(spriteBatch, font, row.Text, messageX, textY, logScale, GetMessageColor(row.Level), alpha);
        }
    }

    private static void EnsureLogLayout(LoadingOverlay.FrameSnapshot snapshot, SpriteFont font, float logScale, float messageW, int maxRows)
    {
        int messageWidthKey = Math.Max(0, (int)MathF.Round(messageW));
        int scaleKey = Math.Max(0, (int)MathF.Round(logScale * 1000f));
        if (cachedLogVersion == snapshot.LogVersion
            && cachedLogMessageWidth == messageWidthKey
            && cachedLogMaxRows == maxRows
            && cachedLogScaleKey == scaleKey)
        {
            return;
        }

        cachedLogMessageWidth = messageWidthKey;
        cachedLogMaxRows = maxRows;
        cachedLogScaleKey = scaleKey;
        cachedRows.Clear();

        int copyLimit = Math.Min(maxRows, rawCopyBuffer.Length);
        int count = LoadingOverlay.CopyTailLogLines(rawCopyBuffer, copyLimit, out long version);
        cachedLogVersion = version;

        for (int i = 0; i < count; i++)
        {
            LoadingOverlay.LogEntry entry = rawCopyBuffer[i];
            WrapText(entry.Message, font, logScale, messageW, maxRows, wrapScratch);
            for (int chunkIndex = 0; chunkIndex < wrapScratch.Count; chunkIndex++)
            {
                bool firstChunk = chunkIndex == 0;
                cachedRows.Add(new LogVisualRow
                {
                    Level = entry.Level,
                    HasHeader = entry.HasHeader && firstChunk,
                    Time = firstChunk ? entry.Time : string.Empty,
                    Source = firstChunk ? entry.Source : string.Empty,
                    Text = wrapScratch[chunkIndex]
                });
            }
        }
    }

    private static void WrapText(string text, SpriteFont font, float scale, float maxWidth, int maxChunks, List<string> output)
    {
        output.Clear();
        if (string.IsNullOrEmpty(text))
        {
            output.Add(string.Empty);
            return;
        }
        if (maxWidth <= 0 || font.MeasureString(text).X * scale <= maxWidth)
        {
            output.Add(text);
            return;
        }

        int start = 0;
        int length = text.Length;
        while (start < length && output.Count < maxChunks)
        {
            while (start < length && text[start] == ' ')
                start++;
            if (start >= length)
                break;

            int lo = start + 1;
            int hi = length;
            int best = start + 1;
            while (lo <= hi)
            {
                int mid = lo + ((hi - lo) / 2);
                string candidate = text.Substring(start, mid - start);
                if (font.MeasureString(candidate).X * scale <= maxWidth)
                {
                    best = mid;
                    lo = mid + 1;
                }
                else
                    hi = mid - 1;
            }

            int end = best;
            if (end < length)
            {
                int lastSpace = text.LastIndexOf(' ', end - 1, end - start);
                if (lastSpace > start)
                    end = lastSpace;
            }

            string chunk = text.Substring(start, end - start).TrimEnd();
            bool hasMore = end < length;
            if (output.Count == maxChunks - 1 && hasMore)
                chunk += "...";
            output.Add(chunk);

            start = end;
            if (!hasMore)
                break;
        }

        if (output.Count == 0)
            output.Add(text);
    }

    private static float MeasureMaxLevelLabelWidth(SpriteFont font, float scale)
    {
        float max = 0f;
        foreach (string label in LevelLabels)
            max = MathF.Max(max, font.MeasureString(label).X);
        return max * scale;
    }

    private static string GetLevelLabel(ConsoleLogLevel level)
    {
        return level switch
        {
            ConsoleLogLevel.Trace => "TRACE",
            ConsoleLogLevel.Debug => "DEBUG",
            ConsoleLogLevel.Info => "INFO",
            ConsoleLogLevel.Warn => "WARN",
            ConsoleLogLevel.Error => "ERROR",
            ConsoleLogLevel.Critical => "FATAL",
            ConsoleLogLevel.Alert => "ALERT",
            ConsoleLogLevel.Success => "SUCCESS",
            _ => "INFO"
        };
    }

    private static Color GetLevelColor(ConsoleLogLevel level)
    {
        return level switch
        {
            ConsoleLogLevel.Warn => Warn,
            ConsoleLogLevel.Error or ConsoleLogLevel.Critical => Error,
            ConsoleLogLevel.Alert => Alert,
            ConsoleLogLevel.Success => Success,
            ConsoleLogLevel.Info => Info,
            _ => TextMuted
        };
    }

    private static Color GetMessageColor(ConsoleLogLevel level)
    {
        return level switch
        {
            ConsoleLogLevel.Warn => WarnMessage,
            ConsoleLogLevel.Error or ConsoleLogLevel.Critical => ErrorMessage,
            ConsoleLogLevel.Alert => AlertMessage,
            ConsoleLogLevel.Success => Success,
            ConsoleLogLevel.Trace or ConsoleLogLevel.Debug => TextSecondary,
            _ => TextPrimary
        };
    }

    private static Color? GetHighlightColor(ConsoleLogLevel level)
    {
        return level switch
        {
            ConsoleLogLevel.Warn => Warn,
            ConsoleLogLevel.Error or ConsoleLogLevel.Critical => Error,
            ConsoleLogLevel.Alert => Alert,
            _ => null
        };
    }


    /*********
    ** Derived text/state cache
    *********/
    private static void UpdateDerived(LoadingOverlay.FrameSnapshot snapshot)
    {
        bool changed = !derivedValid
            || derivedPhase != snapshot.Phase
            || derivedEntered != snapshot.ModsEntered
            || derivedTotal != snapshot.ModsTotal
            || derivedPacks != snapshot.ContentPacks
            || derivedWarnings != snapshot.Warnings
            || derivedErrors != snapshot.Errors
            || derivedAudioSettled != snapshot.AudioSettled
            || derivedAudioTotal != snapshot.AudioTotal
            || derivedAudioHas != snapshot.AudioHasCues
            || derivedAudioLoading != snapshot.AudioLoading
            || derivedMod != snapshot.CurrentModName;

        if (!changed)
            return;

        derivedValid = true;
        derivedPhase = snapshot.Phase;
        derivedEntered = snapshot.ModsEntered;
        derivedTotal = snapshot.ModsTotal;
        derivedPacks = snapshot.ContentPacks;
        derivedWarnings = snapshot.Warnings;
        derivedErrors = snapshot.Errors;
        derivedAudioSettled = snapshot.AudioSettled;
        derivedAudioTotal = snapshot.AudioTotal;
        derivedAudioHas = snapshot.AudioHasCues;
        derivedAudioLoading = snapshot.AudioLoading;
        derivedMod = snapshot.CurrentModName;

        switch (snapshot.Phase)
        {
            case LoadingOverlay.LoadingPhase.PreparingMods:
                stageLabel = "Preparing mods…";
                stageCounter = string.Empty;
                stageDetail = "Reading mod manifests and checking dependencies";
                indeterminate = true;
                targetProgress = 0f;
                break;

            case LoadingOverlay.LoadingPhase.LaunchingMods:
                stageLabel = "Launching mods…";
                if (snapshot.ModsTotal >= 0)
                {
                    stageCounter = $"{snapshot.ModsEntered} / {snapshot.ModsTotal}";
                    if (snapshot.ModsTotal > 0)
                    {
                        indeterminate = false;
                        targetProgress = Math.Clamp(snapshot.ModsEntered / (float)snapshot.ModsTotal, 0f, 1f);
                    }
                    else
                    {
                        indeterminate = true;
                        targetProgress = 0f;
                    }
                }
                else
                {
                    stageCounter = string.Empty;
                    indeterminate = true;
                    targetProgress = 0f;
                }
                stageDetail = snapshot.CurrentModName ?? "Starting mods…";
                break;

            case LoadingOverlay.LoadingPhase.LoadingContent:
                stageLabel = "Loading game content…";
                stageCounter = string.Empty;
                stageDetail = snapshot.AudioLoading && snapshot.AudioTotal > 0
                    ? $"Audio cues {snapshot.AudioSettled} / {snapshot.AudioTotal}"
                    : "Loading assets and sounds";
                indeterminate = true;
                targetProgress = 0f;
                break;

            case LoadingOverlay.LoadingPhase.LoadingAudio:
                stageLabel = "Finishing audio…";
                stageDetail = "Preparing remaining sound effects";
                if (snapshot.AudioTotal > 0)
                {
                    stageCounter = $"{snapshot.AudioSettled} / {snapshot.AudioTotal}";
                    indeterminate = false;
                    targetProgress = Math.Clamp(snapshot.AudioSettled / (float)snapshot.AudioTotal, 0f, 1f);
                }
                else
                {
                    stageCounter = string.Empty;
                    indeterminate = true;
                    targetProgress = 0f;
                }
                break;

            case LoadingOverlay.LoadingPhase.Finishing:
                stageLabel = "Almost ready…";
                stageCounter = string.Empty;
                stageDetail = "Waiting for the title screen";
                indeterminate = false;
                targetProgress = 1f;
                break;

            case LoadingOverlay.LoadingPhase.Viewing:
                stageLabel = "SMAPI Log";
                stageCounter = string.Empty;
                stageDetail = "Tap the close button to close";
                indeterminate = false;
                targetProgress = 1f;
                break;

            default: // Ready
                stageLabel = "Ready";
                stageCounter = string.Empty;
                stageDetail = "Opening the title screen";
                indeterminate = false;
                targetProgress = 1f;
                break;
        }

        // compact inline stats text
        bool modsKnown = snapshot.ModsTotal >= 0;
        string stats = modsKnown
            ? $"Mods {snapshot.ModsEntered}/{snapshot.ModsTotal} · Packs {snapshot.ContentPacks}"
            : "Mods —";
        if (snapshot.AudioHasCues)
            stats += snapshot.AudioLoading
                ? $" · Audio {snapshot.AudioSettled}/{snapshot.AudioTotal}"
                : $" · Audio {snapshot.AudioTotal} cues";
        stats += $" · Warnings {snapshot.Warnings} · Errors {snapshot.Errors}";
        cachedStatsText = stats;
    }

    /*********
    ** Graphics helpers
    *********/
    private static void EnsureResources(GraphicsDevice device, int height, float ui)
    {
        int uiKey = Math.Max(1, (int)MathF.Round(ui * 100f));
        if (cachedDevice != device || cachedUiKey != uiKey)
        {
            DisposeResources();
            cachedDevice = device;
            cachedUiKey = uiKey;

            pixelTexture = new Texture2D(device, 1, 1);
            pixelTexture.SetData([Color.White]);
            dotTexture = CreateCircleTexture(device, Math.Max(8, (int)MathF.Round(14f * ui)));
        }

        if (gradientTexture is null || gradientHeight != height)
        {
            gradientTexture?.Dispose();
            gradientTexture = CreateGradientTexture(device, height);
            gradientHeight = height;
        }
    }

    private static void DisposeResources()
    {
        foreach (Texture2D texture in RoundedTextures.Values)
        {
            try { texture.Dispose(); }
            catch { /* ignore */ }
        }
        RoundedTextures.Clear();

        try { pixelTexture?.Dispose(); } catch { /* ignore */ }
        try { dotTexture?.Dispose(); } catch { /* ignore */ }
        try { gradientTexture?.Dispose(); } catch { /* ignore */ }
        try { titleLogIconIdle?.Dispose(); } catch { /* ignore */ }
        try { titleLogIconHover?.Dispose(); } catch { /* ignore */ }
        pixelTexture = null;
        dotTexture = null;
        gradientTexture = null;
        gradientHeight = 0;
        titleLogIconIdle = null;
        titleLogIconHover = null;
    }

    private static Texture2D GetRoundedTexture(GraphicsDevice device, int radius, int border)
    {
        if (RoundedTextures.TryGetValue((radius, border), out Texture2D? texture))
            return texture;

        texture = CreateRoundedTexture(device, radius, border);
        RoundedTextures[(radius, border)] = texture;
        return texture;
    }

    private static Texture2D CreateRoundedTexture(GraphicsDevice device, int radius, int border)
    {
        int size = (radius * 2) + 2;
        var data = new Color[size * size];
        float half = size * 0.5f;
        float innerHalf = half - radius;

        for (int y = 0; y < size; y++)
        {
            float py = (y + 0.5f) - half;
            float absPy = MathF.Abs(py);
            for (int x = 0; x < size; x++)
            {
                float px = (x + 0.5f) - half;
                float absPx = MathF.Abs(px);
                float qx = absPx - innerHalf;
                float qy = absPy - innerHalf;
                float ax = MathF.Max(qx, 0f);
                float ay = MathF.Max(qy, 0f);
                float d = MathF.Sqrt((ax * ax) + (ay * ay)) + MathF.Min(MathF.Max(qx, qy), 0f) - radius;

                float outer = Math.Clamp(0.5f - d, 0f, 1f);
                float alphaValue = outer;
                if (border > 0)
                {
                    float inner = Math.Clamp(0.5f - (d + border), 0f, 1f);
                    alphaValue = MathF.Max(0f, outer - inner);
                }

                byte value = (byte)Math.Clamp((int)MathF.Round(alphaValue * 255f), 0, 255);
                data[(y * size) + x] = new Color(value, value, value, value);
            }
        }

        var texture = new Texture2D(device, size, size);
        texture.SetData(data);
        return texture;
    }

    private static Texture2D CreateCircleTexture(GraphicsDevice device, int diameter)
    {
        var data = new Color[diameter * diameter];
        float half = diameter * 0.5f;
        float radius = half - 0.5f;
        for (int y = 0; y < diameter; y++)
        {
            float py = (y + 0.5f) - half;
            for (int x = 0; x < diameter; x++)
            {
                float px = (x + 0.5f) - half;
                float dist = MathF.Sqrt((px * px) + (py * py)) - radius;
                float coverage = Math.Clamp(0.5f - dist, 0f, 1f);
                byte value = (byte)Math.Clamp((int)MathF.Round(coverage * 255f), 0, 255);
                data[(y * diameter) + x] = new Color(value, value, value, value);
            }
        }

        var texture = new Texture2D(device, diameter, diameter);
        texture.SetData(data);
        return texture;
    }

    private static Texture2D CreateGradientTexture(GraphicsDevice device, int height)
    {
        height = Math.Max(2, height);
        var data = new Color[height];
        for (int y = 0; y < height; y++)
        {
            float t = y / (float)(height - 1);
            data[y] = new Color(
                (byte)MathF.Round(BgTop.R + ((BgBottom.R - BgTop.R) * t)),
                (byte)MathF.Round(BgTop.G + ((BgBottom.G - BgTop.G) * t)),
                (byte)MathF.Round(BgTop.B + ((BgBottom.B - BgTop.B) * t)),
                (byte)255
            );
        }

        var texture = new Texture2D(device, 1, height);
        texture.SetData(data);
        return texture;
    }

    private static void DrawRoundedRect(SpriteBatch spriteBatch, Rectangle dest, int radius, Color color)
    {
        if (pixelTexture is null || cachedDevice is null)
            return;

        radius = Math.Max(1, Math.Min(radius, Math.Min(dest.Width, dest.Height) / 2));
        if (dest.Width < radius * 2 || dest.Height < radius * 2)
        {
            spriteBatch.Draw(pixelTexture, dest, color);
            return;
        }

        Texture2D texture = GetRoundedTexture(cachedDevice, radius, 0);
        DrawNineSlice(spriteBatch, texture, dest, radius, color);
    }

    private static void DrawNineSlice(SpriteBatch spriteBatch, Texture2D texture, Rectangle dest, int slice, Color color)
    {
        int rightSource = slice + 2;
        int middleDestW = dest.Width - (slice * 2);
        int middleDestH = dest.Height - (slice * 2);
        int rightDestX = dest.Right - slice;
        int bottomDestY = dest.Bottom - slice;

        // top row
        spriteBatch.Draw(texture, new Rectangle(dest.X, dest.Y, slice, slice), new Rectangle(0, 0, slice, slice), color);
        if (middleDestW > 0)
            spriteBatch.Draw(texture, new Rectangle(dest.X + slice, dest.Y, middleDestW, slice), new Rectangle(slice, 0, 2, slice), color);
        spriteBatch.Draw(texture, new Rectangle(rightDestX, dest.Y, slice, slice), new Rectangle(rightSource, 0, slice, slice), color);

        // middle row
        if (middleDestH > 0)
        {
            spriteBatch.Draw(texture, new Rectangle(dest.X, dest.Y + slice, slice, middleDestH), new Rectangle(0, slice, slice, 2), color);
            if (middleDestW > 0)
                spriteBatch.Draw(texture, new Rectangle(dest.X + slice, dest.Y + slice, middleDestW, middleDestH), new Rectangle(slice, slice, 2, 2), color);
            spriteBatch.Draw(texture, new Rectangle(rightDestX, dest.Y + slice, slice, middleDestH), new Rectangle(rightSource, slice, slice, 2), color);
        }

        // bottom row
        spriteBatch.Draw(texture, new Rectangle(dest.X, bottomDestY, slice, slice), new Rectangle(0, slice + 2, slice, slice), color);
        if (middleDestW > 0)
            spriteBatch.Draw(texture, new Rectangle(dest.X + slice, bottomDestY, middleDestW, slice), new Rectangle(slice, slice + 2, 2, slice), color);
        spriteBatch.Draw(texture, new Rectangle(rightDestX, bottomDestY, slice, slice), new Rectangle(rightSource, slice + 2, slice, slice), color);
    }

    private static void DrawCircle(SpriteBatch spriteBatch, float centerX, float centerY, float diameter, Color color, float alpha)
    {
        if (dotTexture is null)
            return;

        int size = Math.Max(1, (int)MathF.Round(diameter));
        var rect = new Rectangle((int)MathF.Round(centerX - (size * 0.5f)), (int)MathF.Round(centerY - (size * 0.5f)), size, size);
        spriteBatch.Draw(dotTexture, rect, color * alpha);
    }

    private static void EnsureFontMetrics(SpriteFont font)
    {
        if (ReferenceEquals(cachedFont, font) && baseLineHeight > 0f)
            return;

        cachedFont = font;
        baseLineHeight = font.MeasureString("AAA").Y;
        cachedLogVersion = -1;
        derivedValid = false;
    }

    private static float ScaleFor(float lineHeightPx)
    {
        return baseLineHeight > 0f ? lineHeightPx / baseLineHeight : 1f;
    }

    private static float MeasureLineHeight(SpriteFont font, float scale)
    {
        return font.MeasureString("AAA").Y * scale;
    }

    private static void DrawText(SpriteBatch spriteBatch, SpriteFont font, string text, float x, float y, float scale, Color color, float alpha)
    {
        if (string.IsNullOrEmpty(text))
            return;

        spriteBatch.DrawString(font, text, new Vector2(MathF.Round(x), MathF.Round(y)), color * alpha, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
    }

    private static string FitText(SpriteFont font, string text, float scale, float maxWidth)
    {
        if (string.IsNullOrEmpty(text) || maxWidth <= 0f)
            return string.Empty;
        if (font.MeasureString(text).X * scale <= maxWidth)
            return text;

        const string ellipsis = "...";
        float ellipsisWidth = font.MeasureString(ellipsis).X * scale;
        if (ellipsisWidth >= maxWidth)
            return ellipsis;

        int lo = 0;
        int hi = text.Length;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            string candidate = text.Substring(0, mid) + ellipsis;
            if (font.MeasureString(candidate).X * scale <= maxWidth)
                lo = mid;
            else
                hi = mid - 1;
        }

        return text.Substring(0, lo).TrimEnd() + ellipsis;
    }
}
