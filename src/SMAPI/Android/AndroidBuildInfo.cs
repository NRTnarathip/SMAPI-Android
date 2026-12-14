namespace StardewModdingAPI.Android;

/// <summary>Build metadata that the launcher and packer read from the compiled assembly.</summary>
public static class AndroidBuildInfo
{
    /// <summary>The Unix timestamp of this build, used to detect a newer SMAPI build.</summary>
    public const string BuildCode = ThisAssembly.Constants.AndroidBuildInfo.BuildCode;
}
