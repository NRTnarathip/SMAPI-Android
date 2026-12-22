namespace StardewModdingAPI.Android;

/// <summary>Build metadata that the launcher and packer read from the compiled assembly.</summary>
public static class AndroidBuildInfo
{
    /// <summary>The git short SHA of the commit this assembly was built from (or <c>nogit</c> when git wasn't available).</summary>
    public const string CommitHash = GeneratedAndroidBuildInfo.CommitHash;

    /// <summary>Whether the working tree had uncommitted changes when this assembly was built.</summary>
    public const bool IsDirty = GeneratedAndroidBuildInfo.IsDirty;

    /// <summary>The Unix timestamp of this build, used for the build date and to tell rebuilds of the same commit apart.</summary>
    public const long BuildTimestamp = GeneratedAndroidBuildInfo.BuildTimestamp;

    /// <summary>Commit hash with a <c>-dirty</c> suffix when the working tree wasn't clean, for version strings and filenames.</summary>
    public static string CommitLabel => IsDirty ? $"{CommitHash}-dirty" : CommitHash;

    /// <summary>
    /// The identity of this exact build for per-build caches. The Unix build timestamp makes every
    /// rebuild unique, so the cache is invalidated even when the commit hasn't changed.
    /// </summary>
    public static string BuildCacheKey => $"{BuildTimestamp}";

    /// <summary>
    /// How this assembly was built: <c>Release</c> for the official build distributed on Nexus,
    /// <c>Debug</c> for unverified test builds. Generated from the <c>BuildType</c> build property.
    /// </summary>
    public const string BuildType = GeneratedAndroidBuildInfo.BuildType;
}
