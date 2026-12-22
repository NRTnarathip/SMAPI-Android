using System;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Android.UI;
using StardewValley;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.UI;

/// <summary>Adds a small log button above the title-screen language button that opens the loading log overlay.</summary>
[HarmonyPatch]
internal static class TitleMenuLogButton
{
    /// <summary>Get the button's bounds relative to the title menu's language button.</summary>
    internal static Rectangle GetButtonBounds(TitleMenu menu)
    {
        Rectangle reference = menu.languageButton.bounds;
        int gap = Math.Max(6, reference.Height / 4);
        return new Rectangle(reference.X, reference.Y - reference.Height - gap, reference.Width, reference.Height);
    }

    /// <summary>Whether the button should be shown on the title menu.</summary>
    internal static bool IsVisible(TitleMenu menu)
    {
        return TitleMenu.subMenu is null
            && menu.languageButton is not null
            && menu.languageButton.visible
            && menu.titleInPosition
            && !menu.isTransitioningButtons
            && !menu.transitioningCharacterCreationMenu
            && menu.logoFadeTimer <= 0;
    }

    /// <summary>Draw the button during the menu UI render step.</summary>
    internal static void Draw(SpriteBatch spriteBatch, TitleMenu menu)
    {
        if (!IsVisible(menu))
            return;

        Rectangle bounds = GetButtonBounds(menu);
        bool hovered = bounds.Contains(Game1.getMouseX(), Game1.getMouseY());
        LoadingOverlayRenderer.DrawTitleLogButton(spriteBatch, bounds, hovered);
    }

    /// <summary>Open the log viewer when the button is clicked, or close it when any tap happens while it's open.</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(TitleMenu), nameof(TitleMenu.receiveLeftClick))]
    private static bool ReceiveLeftClickPrefix(TitleMenu __instance, int x, int y)
    {
        if (LoadingOverlay.IsViewerOpen)
        {
            LoadingOverlay.CloseViewer();
            return false;
        }

        if (IsVisible(__instance) && GetButtonBounds(__instance).Contains(x, y))
        {
            Game1.playSound("newArtifact");
            LoadingOverlay.OpenLogViewer();
            return false;
        }

        return true;
    }

    /// <summary>Swallow the matching release click while the log viewer is open/closing.</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(TitleMenu), nameof(TitleMenu.releaseLeftClick))]
    private static bool ReleaseLeftClickPrefix()
    {
        return !LoadingOverlay.IsViewerOpen;
    }
}
