namespace StardewModdingAPI.Android;

/// <summary>Build metadata that the launcher and packer read from the compiled assembly.</summary>
public static class AndroidBuildInfo
{
    /// <summary>The Unix timestamp of this build, used to detect a newer SMAPI build.</summary>
    public const string BuildCode = GeneratedAndroidBuildInfo.BuildCode;

    /// <summary>
    /// How this assembly was built: <c>Release</c> for the official build distributed on Nexus,
    /// <c>Debug</c> for unverified test builds. Generated from the <c>BuildType</c> build property.
    /// </summary>
    public const string BuildType = GeneratedAndroidBuildInfo.BuildType;
}
