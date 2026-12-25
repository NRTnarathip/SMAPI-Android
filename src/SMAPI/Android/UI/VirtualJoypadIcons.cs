using System;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Android.Configuration;
using StardewModdingAPI.Android.Logging;
using StardewValley;
using StardewValley.Mobile;
using StardewValley.Tools;

namespace StardewModdingAPI.Android.UI;

/// <summary>Draws controller-style badges over the mobile virtual joypad buttons so players can tell the two buttons apart.</summary>
[HarmonyPatch]
internal static class VirtualJoypadIcons
{
    /*********
    ** Constants
    *********/
    /// <summary>The icon texture size in pixels (matches the 37x37 joypad circle in the game's mobile sprite sheet).</summary>
    private const int IconSize = 37;

    /// <summary>The center coordinate of the icon texture.</summary>
    private const float IconCenter = (IconSize - 1) / 2f;

    private static readonly Color OutlineColor = new(28, 16, 10, 240);
    private static readonly Color DiscTop = new(96, 61, 40, 170);
    private static readonly Color DiscBottom = new(44, 27, 18, 190);
    private static readonly Color GlyphShadowColor = new(30, 16, 9, 235);

    /// <summary>Fast access to the game's private fade-in alpha (0-1) for the joypad buttons.</summary>
    private static readonly AccessTools.FieldRef<VirtualJoypad, float> ButtonFadeAlpha = AccessTools.FieldRefAccess<VirtualJoypad, float>("buttonFadeAlpha");

    private static JoystickStyleItem style = JoystickStyles.Default;
    private static bool styleLoaded;
    private static Texture2D? iconMove;
    private static Texture2D? iconUseTool;
    private static Texture2D? iconCheck;
    private static GraphicsDevice? cachedDevice;
    private static bool failed;


    /*********
    ** Public methods
    *********/
    /// <summary>Switch the icon style and discard the cached textures so they're rebuilt on the next draw.</summary>
    /// <param name="value">The style setting value or alias (see <see cref="JoystickStyles"/>).</param>
    internal static void ApplyStyle(string value)
    {
        style = JoystickStyles.Find(value);
        styleLoaded = true;
        DisposeTextures();
    }


    /*********
    ** Private methods
    *********/
    /// <summary>Draw the button badges after the game draws its own joypad circles.</summary>
    /// <param name="__instance">The virtual joypad being drawn.</param>
    /// <param name="b">The sprite batch used for the joypad render step.</param>
    [HarmonyPostfix]
    [HarmonyPatch(typeof(VirtualJoypad), nameof(VirtualJoypad.draw))]
    private static void DrawPostfix(VirtualJoypad __instance, SpriteBatch b)
    {
        if (failed)
            return;

        try
        {
            DrawIcons(__instance, b);
        }
        catch (Exception ex)
        {
            failed = true;
            AndroidLog.Write($"VirtualJoypadIcons disabled after an error: {ex}");
        }
    }

    private static void DrawIcons(VirtualJoypad joypad, SpriteBatch b)
    {
        if (Game1.options == null || Game1.player == null)
            return;
        if (!joypad.showJoystick && !joypad.adjustmentMode)
            return;

        float baseAlpha = joypad.buttonAlpha * ButtonFadeAlpha(joypad);
        if (baseAlpha <= 0f)
            return;

        EnsureStyleLoaded();
        if (!style.DrawBadges)
            return;

        EnsureTextures(b.GraphicsDevice);

        // the game draws the base circles at 40% opacity; brighten the badges so the glyphs stay readable
        float idleAlpha = Math.Min(1f, baseAlpha * 2f);
        float pressedAlpha = Math.Min(1f, baseAlpha * 3f);

        // draw the move joystick badge too, so all three buttons share the same look and effective opacity
        DrawIcon(b, iconMove!, joypad.joystick.bounds, joypad.joystickHeld ? pressedAlpha : idleAlpha);

        if (ShowsActionButtons())
        {
            // the game's buttonA is the use-tool button; buttonB is the check/action button
            DrawIcon(b, iconUseTool!, joypad.buttonA.bounds, joypad.ButtonAPressed ? pressedAlpha : idleAlpha);
            DrawIcon(b, iconCheck!, joypad.buttonB.bounds, joypad.ButtonBPressed ? pressedAlpha : idleAlpha);
        }
    }

    /// <summary>Whether the game currently draws the A/B action buttons for the active weapon-control mode.</summary>
    private static bool ShowsActionButtons()
    {
        int weaponControl = Game1.options.weaponControl;
        if (weaponControl == 4 || weaponControl == 8)
            return true;

        if (weaponControl == 5 || weaponControl == 6)
            return Game1.player.CurrentTool is MeleeWeapon weapon && !weapon.isScythe();

        return false;
    }

    private static void DrawIcon(SpriteBatch b, Texture2D texture, Rectangle bounds, float alpha)
    {
        int size = bounds.Width;
        if (size <= 0)
            return;

        // VirtualJoypad treats bounds.X/Y as the button center (it draws the source circle with a center origin)
        var destination = new Rectangle(bounds.X - (size / 2), bounds.Y - (size / 2), size, size);
        b.Draw(texture, destination, Color.White * alpha);
    }

    private static void EnsureStyleLoaded()
    {
        if (styleLoaded)
            return;

        styleLoaded = true;
        style = JoystickStyles.Find(AndroidSettings.Current.JoystickTextureStyle);
    }

    private static void EnsureTextures(GraphicsDevice device)
    {
        if (cachedDevice == device && iconMove != null && iconUseTool != null && iconCheck != null)
            return;

        DisposeTextures();
        cachedDevice = device;

        iconMove = CreateIconTexture(device, JoystickStyles.MoveGlyph, JoystickStyles.MoveAccent);
        iconUseTool = CreateIconTexture(device, style.UseToolGlyph, style.UseToolAccent);
        iconCheck = CreateIconTexture(device, style.CheckGlyph, style.CheckAccent);
    }

    private static void DisposeTextures()
    {
        try { iconMove?.Dispose(); } catch { /* ignore */ }
        try { iconUseTool?.Dispose(); } catch { /* ignore */ }
        try { iconCheck?.Dispose(); } catch { /* ignore */ }
        iconMove = null;
        iconUseTool = null;
        iconCheck = null;
    }

    private static Texture2D CreateIconTexture(GraphicsDevice device, string[] glyph, Color accent)
    {
        var pixels = new Color[IconSize * IconSize];

        // draw the circular badge
        for (int y = 0; y < IconSize; y++)
        {
            float dy = y - IconCenter;
            for (int x = 0; x < IconSize; x++)
            {
                float dx = x - IconCenter;
                float distance = MathF.Sqrt((dx * dx) + (dy * dy));
                Color color;
                if (distance > 18f)
                    color = Color.Transparent;
                else if (distance > 16.6f)
                    color = OutlineColor;
                else if (distance > 14.2f)
                    color = accent;
                else if (distance > 13.3f)
                    color = OutlineColor;
                else
                {
                    float t = Math.Clamp((dy + IconCenter) / (IconSize - 1), 0f, 1f); // 0 = top, 1 = bottom
                    color = Color.Lerp(DiscTop, DiscBottom, t);
                }

                pixels[(y * IconSize) + x] = color;
            }
        }

        // draw the glyph in the same accent color with a 1px drop shadow
        Color glyphColor = accent;
        const int scale = 2;
        int textWidth = glyph[0].Length * scale;
        int textHeight = glyph.Length * scale;
        int startX = (IconSize - textWidth) / 2;
        int startY = (IconSize - textHeight) / 2;
        for (int row = 0; row < glyph.Length; row++)
        {
            string line = glyph[row];
            for (int column = 0; column < line.Length; column++)
            {
                if (line[column] != '#')
                    continue;

                for (int sy = 0; sy < scale; sy++)
                {
                    for (int sx = 0; sx < scale; sx++)
                    {
                        int x = startX + (column * scale) + sx;
                        int y = startY + (row * scale) + sy;
                        SetPixel(pixels, x + 1, y + 1, GlyphShadowColor);
                        SetPixel(pixels, x, y, glyphColor);
                    }
                }
            }
        }

        var texture = new Texture2D(device, IconSize, IconSize);
        texture.SetData(pixels);
        return texture;
    }

    private static void SetPixel(Color[] pixels, int x, int y, Color color)
    {
        if (x < 0 || y < 0 || x >= IconSize || y >= IconSize)
            return;
        pixels[(y * IconSize) + x] = color;
    }
}
