using Microsoft.Xna.Framework;

namespace StardewModdingAPI.Android.UI;

/// <summary>Describes one selectable virtual joypad button-icon style.</summary>
public class JoystickStyleItem(string key, string label)
{
    /// <summary>The style key saved in <c>.smapi/settings.json</c>.</summary>
    public string StyleKey = key;

    /// <summary>The label shown in the options dropdown.</summary>
    public string StyleLabel = label;

    /// <summary>Alternate keys accepted when reading the setting (case-insensitive).</summary>
    public string[] Aliases = [];

    /// <summary>Whether to draw the custom badge icons over the game's base circles. False uses the game's vanilla textures unchanged.</summary>
    public bool DrawBadges = true;

    /// <summary>The pixel glyph rows drawn on the use-tool button.</summary>
    public string[] UseToolGlyph = [];

    /// <summary>The accent color for the use-tool button's ring and glyph.</summary>
    public Color UseToolAccent;

    /// <summary>The pixel glyph rows drawn on the check/action button.</summary>
    public string[] CheckGlyph = [];

    /// <summary>The accent color for the check/action button's ring and glyph.</summary>
    public Color CheckAccent;
}
