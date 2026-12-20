using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Android.Configuration;
using StardewModdingAPI.Android.Loading;
using StardewModdingAPI.Framework;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Mods;

namespace StardewModdingAPI.Android.UI;

/// <summary>Draws SMAPI build information on the title screen.</summary>
internal static class VersionOverlay
{
    private static readonly Color ShadowColor = Color.Black;

    private static SpriteFont? font;
    private static List<string>? lines;
    private static float lineHeight;
    private static bool skipIntro;
    private static TitleMenu? lastLoggedReadyTitleMenu;

    /// <summary>Start drawing the overlay on the title screen.</summary>
    internal static void Initialize()
    {
        skipIntro = AndroidSettings.Current.SkipIntro;
        SCore.OnRenderedStepEvent += OnRenderedStep;
    }

    private static void OnRenderedStep(RenderSteps step, SpriteBatch spriteBatch, RenderTarget2D? renderTarget)
    {
        if (step == RenderSteps.Menu)
        {
            RenderBuildInfo(spriteBatch);
        }
        else if (step == RenderSteps.Overlays)
        {
            var titleMenu = Game1.activeClickableMenu as TitleMenu;
            if (titleMenu is null)
            {
                lastLoggedReadyTitleMenu = null;
                return;
            }

            // WIP: fixes a bug where the screen stays white
            if (skipIntro && TitleMenu.subMenu == null && titleMenu.birds.Count > 0)
                titleMenu.skipToTitleButtons();

            // log once when the intro finished and the Load/New Game buttons are clickable
            if (!ReferenceEquals(lastLoggedReadyTitleMenu, titleMenu)
                && TitleMenu.subMenu is null
                && titleMenu.titleInPosition
                && titleMenu.buttonsToShow >= TitleMenu.numberOfButtons
                && !titleMenu.isTransitioningButtons
                && !titleMenu.transitioningCharacterCreationMenu
                && titleMenu.logoFadeTimer <= 0
                && titleMenu.fadeFromWhiteTimer <= 0)
            {
                lastLoggedReadyTitleMenu = titleMenu;
                ModLoadCoordinator.HideLogOverlay();
                SCore.Instance?.SMAPIMonitor.Log("Title menu ready: Load/New Game buttons are available.", LogLevel.Info);
            }
        }
    }

    private static void RenderBuildInfo(SpriteBatch spriteBatch)
    {
        // don't draw over the character customization or other submenus
        var titleMenu = Game1.activeClickableMenu as TitleMenu;
        if (titleMenu == null || TitleMenu.subMenu != null)
            return;

        if (titleMenu.isTransitioningButtons)
            return;

        if (titleMenu.logoFadeTimer > 0)
            return;

        font ??= Game1.smallFont;
        if (font == null)
            return;

        if (lines == null)
        {
            lines = new List<string>();
            lineHeight = font.MeasureString("AAA").Y;

            lines.Add($"SMAPI: v{Constants.ApiVersionForAndroid}-{AndroidBuildInfo.BuildCode}");
            lines.Add($"Game: v{Constants.GameVersion}");
            lines.Add("Discord: SMAPI Thailand & Global");
            lines.Add("Github: NRTnarathip");
        }

        var viewport = Game1.viewport;
        for (int index = 0; index < lines.Count; index++)
        {
            string text = lines[lines.Count - index - 1];
            var position = new Vector2(
                50,
                viewport.Height - (20 + lineHeight + (lineHeight * index))
            );

            // draw a four-way shadow, then the text
            spriteBatch.DrawString(font, text, position + new Vector2(-2, 2), ShadowColor);
            spriteBatch.DrawString(font, text, position + new Vector2(2, 2), ShadowColor);
            spriteBatch.DrawString(font, text, position + new Vector2(-2, -2), ShadowColor);
            spriteBatch.DrawString(font, text, position + new Vector2(2, -2), ShadowColor);
            spriteBatch.DrawString(font, text, position, Color.White);
        }
    }
}
