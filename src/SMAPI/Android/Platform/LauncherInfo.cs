using System;
using Android.App;
using Android.Content.PM;
using Android.OS;

namespace StardewModdingAPI.Android.Platform;

/// <summary>Reads metadata about the launcher package that hosts SMAPI.</summary>
internal static class LauncherInfo
{
    /// <summary>The launcher's own package metadata.</summary>
    public static readonly PackageInfo Package = GetPackage(Application.Context.PackageName);

    /// <summary>The launcher's version name.</summary>
    public static Version CurrentVersion => new(Package.VersionName);

    /// <summary>The launcher's version code.</summary>
    public static int CurrentBuild => Package.VersionCode;

    /// <summary>Get metadata for a package, or <c>null</c> if it can't be read.</summary>
    /// <param name="packageName">The package name to look up.</param>
    public static PackageInfo GetPackage(string packageName)
    {
        try
        {
            var context = Application.Context;
            return Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu
                ? context.PackageManager.GetPackageInfo(packageName, PackageManager.PackageInfoFlags.Of(PackageInfoFlagsLong.None))
                : context.PackageManager.GetPackageInfo(packageName, 0);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
