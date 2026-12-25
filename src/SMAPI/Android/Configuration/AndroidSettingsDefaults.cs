#if SMAPI_FOR_ANDROID
namespace StardewModdingAPI.Android.Configuration;

/// <summary>The default values for <see cref="AndroidSettings"/>, shared with the packer that generates the zip's <c>.smapi/settings.json</c>.</summary>
internal static class AndroidSettingsDefaults
{
    /*********
    ** Fields
    *********/
    /// <summary>Whether to enable the ADB integration (logcat mirroring and the console command bridge).</summary>
    public const bool Adb = false;

    /// <summary>Whether to skip the title-screen intro animation and show the title buttons immediately.</summary>
    public const bool SkipIntro = false;

    /// <summary>Whether to skip loading every mod in the Mods folder.</summary>
    public const bool NoMods = false;

    /// <summary>Whether the rewrite cache is enabled.</summary>
    public const bool RewriteCacheEnabled = true;

    /// <summary>The default maximum rewrite-cache size (512 MiB).</summary>
    public const long RewriteCacheMaxSizeBytes = 512L * 1024 * 1024;

    /// <summary>The default style of the on-screen virtual joypad button icons. Empty means "use the first registered style" in <c>JoystickStyles</c>.</summary>
    public const string JoystickTextureStyle = "";

    /// <summary>The default opacity of the on-screen virtual joypad buttons (move joystick, A, B), as a percentage. Matches the game's <c>VirtualJoypad.buttonAlpha</c> (0.4).</summary>
    public const int JoypadOpacity = 40;

    /// <summary>The minimum opacity of the on-screen virtual joypad buttons (percentage).</summary>
    public const int JoypadOpacityMin = 10;

    /// <summary>The maximum opacity of the on-screen virtual joypad buttons (percentage).</summary>
    public const int JoypadOpacityMax = 100;
}
#endif
