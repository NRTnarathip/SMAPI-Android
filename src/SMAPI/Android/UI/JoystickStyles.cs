using System;
using Microsoft.Xna.Framework;

namespace StardewModdingAPI.Android.UI;

/// <summary>The registered virtual joypad button-icon styles. Add a new style here to make it selectable in the options dropdown.</summary>
internal static class JoystickStyles
{
    /*********
    ** Glyphs
    *********/
    /// <summary>5x7 pixel font glyph for "A", drawn at 2x scale.</summary>
    private static readonly string[] GlyphA =
    {
        ".###.",
        "#...#",
        "#...#",
        "#####",
        "#...#",
        "#...#",
        "#...#"
    };

    /// <summary>5x7 pixel font glyph for "B", drawn at 2x scale.</summary>
    private static readonly string[] GlyphB =
    {
        "####.",
        "#...#",
        "#...#",
        "####.",
        "#...#",
        "#...#",
        "####."
    };

    /// <summary>5x7 pixel font glyph for "X", drawn at 2x scale.</summary>
    private static readonly string[] GlyphX =
    {
        "#...#",
        "#...#",
        ".#.#.",
        "..#..",
        ".#.#.",
        "#...#",
        "#...#"
    };

    /// <summary>5x7 pixel font glyph for "Y", drawn at 2x scale.</summary>
    private static readonly string[] GlyphY =
    {
        "#...#",
        "#...#",
        "#...#",
        ".#.#.",
        "..#..",
        "..#..",
        "..#.."
    };

    /// <summary>7x7 pixel glyph for the PlayStation Square button, drawn at 2x scale.</summary>
    private static readonly string[] GlyphSquare =
    {
        "#######",
        "#.....#",
        "#.....#",
        "#.....#",
        "#.....#",
        "#.....#",
        "#######"
    };

    /// <summary>7x7 pixel glyph for the PlayStation Cross button, drawn at 2x scale.</summary>
    private static readonly string[] GlyphCross =
    {
        "#.....#",
        ".#...#.",
        "..#.#..",
        "...#...",
        "..#.#..",
        ".#...#.",
        "#.....#"
    };


    /// <summary>7x7 pixel glyph for the move joystick (four-way arrows), drawn at 2x scale.</summary>
    private static readonly string[] GlyphMove =
    {
        "...#...",
        "..###..",
        ".#.#.#.",
        "###.###",
        ".#.#.#.",
        "..###..",
        "...#..."
    };


    /*********
    ** Colors
    *********/
    /// <summary>Colors sampled from the game's ControllerMaps glyphs.</summary>
    private static readonly Color AccentYellow = new(255, 250, 0, 255);     // Y (Use Tool on Switch)
    private static readonly Color AccentGreen = new(128, 249, 0, 255);      // A (Check/Action on Xbox, Switch)
    private static readonly Color AccentCyan = new(0, 213, 255, 255);       // X (Use Tool on Xbox)
    private static readonly Color AccentGold = new(244, 178, 68, 255);      // A (generic A/B style)
    private static readonly Color AccentBlue = new(86, 176, 224, 255);      // B (generic A/B style)
    private static readonly Color AccentSquare = new(236, 161, 228, 255);   // Square (Use Tool on PlayStation)
    private static readonly Color AccentCross = new(154, 176, 236, 255);    // Cross (Check/Action on PlayStation)
    private static readonly Color AccentMove = new(236, 132, 126, 255);     // Move joystick (soft coral, shared by all styles)


    /*********
    ** Styles
    *********/
    /// <summary>The vanilla style: uses the game's original joypad textures with no badge overlay.</summary>
    private static readonly JoystickStyleItem VanillaStyle = new("vanilla", "Vanilla")
    {
        Aliases = ["default", "game", "original"],
        DrawBadges = false
    };

    /// <summary>All registered styles, sorted A-Z by label for the options dropdown.</summary>
    public static readonly JoystickStyleItem[] All =
    {
        new JoystickStyleItem("ab", "A B")
        {
            Aliases = ["a b", "a/b"],
            UseToolGlyph = GlyphA,
            UseToolAccent = AccentGold,
            CheckGlyph = GlyphB,
            CheckAccent = AccentBlue
        },
        new JoystickStyleItem("nintendoSwitch", "Nintendo Switch")
        {
            Aliases = ["switch"],
            UseToolGlyph = GlyphY,
            UseToolAccent = AccentYellow,
            CheckGlyph = GlyphA,
            CheckAccent = AccentGreen
        },
        new JoystickStyleItem("ps5", "PS5")
        {
            Aliases = ["playstation", "playstation5"],
            UseToolGlyph = GlyphSquare,
            UseToolAccent = AccentSquare,
            CheckGlyph = GlyphCross,
            CheckAccent = AccentCross
        },
        VanillaStyle,
        new JoystickStyleItem("xbox", "Xbox")
        {
            UseToolGlyph = GlyphX,
            UseToolAccent = AccentCyan,
            CheckGlyph = GlyphA,
            CheckAccent = AccentGreen
        }
    };

    /// <summary>The default style: vanilla (the game's original textures).</summary>
    public static JoystickStyleItem Default => VanillaStyle;

    /// <summary>The pixel glyph rows drawn on the move joystick (shared by all styles).</summary>
    public static string[] MoveGlyph => GlyphMove;

    /// <summary>The accent color for the move joystick's ring and glyph (shared by all styles).</summary>
    public static Color MoveAccent => AccentMove;


    /*********
    ** Public methods
    *********/
    /// <summary>Get the style matching a setting value (or alias), falling back to vanilla when empty or unknown.</summary>
    /// <param name="value">The raw setting value.</param>
    public static JoystickStyleItem Find(string? value)
    {
        string key = value?.Trim() ?? "";
        if (key.Length > 0)
        {
            foreach (JoystickStyleItem style in All)
            {
                if (string.Equals(style.StyleKey, key, StringComparison.OrdinalIgnoreCase))
                    return style;

                foreach (string alias in style.Aliases)
                {
                    if (string.Equals(alias, key, StringComparison.OrdinalIgnoreCase))
                        return style;
                }
            }
        }

        return VanillaStyle;
    }

    /// <summary>Normalize a setting value to a registered style key, falling back to vanilla when empty or unknown.</summary>
    /// <param name="value">The raw setting value.</param>
    public static string Normalize(string? value)
    {
        return Find(value).StyleKey;
    }
}
