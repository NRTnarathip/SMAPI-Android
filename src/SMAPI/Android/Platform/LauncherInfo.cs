using System;
using System.Linq;
using System.Reflection;
using Android.App;
using Android.Content.PM;
using Android.OS;

namespace StardewModdingAPI.Android.Platform;

/// <summary>Reads metadata about the launcher package that hosts SMAPI.</summary>
internal static class LauncherInfo
{
    /// <summary>The launcher's own package metadata, if it could be read.</summary>
    public static readonly PackageInfo? Package = GetPackage(Application.Context.PackageName);

    /// <summary>The launcher's version name, or <c>0.0</c> if it can't be read or parsed.</summary>
    public static Version CurrentVersion => ParseNumericVersion(Package?.VersionName);

    /// <summary>The launcher's version code, or <c>0</c> if it can't be read.</summary>
    public static int CurrentBuild
    {
        get
        {
            PackageInfo? package = Package;
            if (package is null)
                return 0;

#pragma warning disable CA1422 // PackageInfo.VersionCode is obsolete on API 28+, guarded by the SdkInt check
            return Build.VERSION.SdkInt >= BuildVersionCodes.P
                ? (int)package.LongVersionCode
                : package.VersionCode;
#pragma warning restore CA1422
        }
    }

    /// <summary>The launcher's git commit label (e.g. <c>69e97ee</c> or <c>69e97ee-dirty</c>), or <c>null</c> when the launcher doesn't embed build metadata.</summary>
    public static string? CommitLabel
    {
        get
        {
            try
            {
                Type? type = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(assembly => assembly.GetName().Name == "SMAPIGameLoader")
                    ?.GetType("Launcher.LauncherBuildInfo");
                if (type is null)
                    return null;

                string? hash = type.GetField("CommitHash", BindingFlags.Public | BindingFlags.Static)?.GetRawConstantValue() as string;
                if (string.IsNullOrEmpty(hash))
                    return null;

                bool isDirty = type.GetField("IsDirty", BindingFlags.Public | BindingFlags.Static)?.GetRawConstantValue() is true;
                return isDirty ? $"{hash}-dirty" : hash;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

    /// <summary>Get metadata for a package, or <c>null</c> if it can't be read.</summary>
    /// <param name="packageName">The package name to look up.</param>
    public static PackageInfo? GetPackage(string? packageName)
    {
        if (string.IsNullOrEmpty(packageName))
            return null;

        try
        {
            var context = Application.Context;
            PackageManager? packageManager = context.PackageManager;
            if (packageManager is null)
                return null;

            return Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu
                ? packageManager.GetPackageInfo(packageName, PackageManager.PackageInfoFlags.Of(PackageInfoFlagsLong.None))
                : packageManager.GetPackageInfo(packageName, 0);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Parse a version name like <c>2.3.0</c> or <c>2.3.0-beta</c>, falling back to <c>0.0</c>.</summary>
    /// <param name="raw">The raw version name from package metadata.</param>
    private static Version ParseNumericVersion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return new Version(0, 0);

        string core = raw.Trim().Split('-', '+', ' ')[0];
        return Version.TryParse(core, out Version? parsed) ? parsed : new Version(0, 0);
    }
}
