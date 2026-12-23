using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using StardewValley;

namespace StardewModdingAPI.Android.UI;

/// <summary>Handles taps/clicks while the log viewer is open, including when opened by console command.</summary>
[HarmonyPatch]
internal static class LogViewerInputPatch
{
    /// <summary>Intercept input before menus and gameplay read the mouse state.</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Game1), "_update")]
    private static void UpdatePrefix()
    {
        if (!LoadingOverlay.IsViewerOpen)
            return;

        MouseState current = Game1.input.GetMouseState();
        bool newPress = current.LeftButton == ButtonState.Pressed && Game1.oldMouseState.LeftButton != ButtonState.Pressed;

        // swallow the click so the screen underneath doesn't react
        Game1.oldMouseState = current;

        if (!newPress)
            return;

        // only the header close button closes the viewer; other taps are swallowed
        if (LoadingOverlay.TryGetViewerCloseButtonBounds(out Rectangle closeBounds)
            && closeBounds.Contains(current.X, current.Y))
        {
            Game1.playSound("bigDeSelect");
            LoadingOverlay.CloseViewer();
        }
    }
}
