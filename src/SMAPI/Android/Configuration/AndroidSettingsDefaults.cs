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

    /// <summary>Whether the rewrite cache is enabled.</summary>
    public const bool RewriteCacheEnabled = true;

    /// <summary>The default maximum rewrite-cache size (512 MiB).</summary>
    public const long RewriteCacheMaxSizeBytes = 512L * 1024 * 1024;


    /*********
    ** Public methods
    *********/
    /// <summary>Get the default settings JSON shipped in the pack zip.</summary>
    public static string GetJson()
    {
        return "{\n"
            + $"  \"Adb\": {FormatBool(Adb)},\n"
            + $"  \"SkipIntro\": {FormatBool(SkipIntro)},\n"
            + "  \"RewriteCache\": {\n"
            + $"    \"Enabled\": {FormatBool(RewriteCacheEnabled)},\n"
            + $"    \"MaxSizeBytes\": {RewriteCacheMaxSizeBytes}\n"
            + "  },\n"
            + "  \"DisabledMods\": []\n"
            + "}";
    }


    /*********
    ** Private methods
    *********/
    /// <summary>Format a boolean as a JSON literal.</summary>
    /// <param name="value">The value to format.</param>
    private static string FormatBool(bool value)
    {
        return value ? "true" : "false";
    }
}
#endif
