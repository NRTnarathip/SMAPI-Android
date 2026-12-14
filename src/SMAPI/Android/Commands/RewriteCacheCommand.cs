#if SMAPI_FOR_ANDROID
using System;
using StardewModdingAPI.Android.ModLoading;
using StardewModdingAPI.Framework.Commands;

namespace StardewModdingAPI.Android.Commands;

/// <summary>Android-only console command to inspect or control the rewritten-assembly cache.</summary>
internal sealed class RewriteCacheCommand : IInternalCommand
{
    /// <inheritdoc />
    public string Name { get; } = "rewrite_cache";

    /// <inheritdoc />
    public string Description { get; } =
        """
        Manages the disk cache of rewritten mod assemblies, which skips the rewrite pass on later launches.

        Usage: rewrite_cache status
        Shows whether the cache is enabled, how many entries it holds, and the result of the last mod load.

        Usage: rewrite_cache clear
        Deletes every cached assembly (it's rebuilt on the next launch).

        Usage: rewrite_cache on | off
        Enables or disables the cache. Changes take effect on the next launch.
        """;

    /// <inheritdoc />
    public void HandleCommand(string[] args, IMonitor monitor)
    {
        string action = args.Length > 0 ? args[0].Trim().ToLowerInvariant() : "status";

        switch (action)
        {
            case "status":
                this.ShowStatus(monitor);
                break;

            case "clear":
                {
                    long freed = RewrittenAssemblyCache.ClearCache();
                    monitor.Log($"rewrite_cache: deleted cached assemblies ({FormatSize(freed)} freed). They will be rebuilt on the next launch.", LogLevel.Info);
                }
                break;

            case "on":
            case "off":
                {
                    bool enabled = action == "on";
                    RewrittenAssemblyCache.SetEnabledOnDisk(enabled);
                    monitor.Log($"rewrite_cache: {(enabled ? "enabled" : "disabled")} in '.smapi/settings.json'. This takes effect on the next launch.", LogLevel.Info);
                }
                break;

            default:
                monitor.Log("Usage: rewrite_cache status | clear | on | off", LogLevel.Info);
                break;
        }
    }

    /// <summary>Log the current cache state.</summary>
    /// <param name="monitor">Encapsulates monitoring and logging.</param>
    private void ShowStatus(IMonitor monitor)
    {
        bool enabled = RewrittenAssemblyCache.IsEnabledOnDisk();
        (int entries, long size) = RewrittenAssemblyCache.GetCacheStats();

        monitor.Log(
            $"rewrite_cache: {(enabled ? "enabled" : "disabled")}, {entries} cached assembl{(entries == 1 ? "y" : "ies")} ({FormatSize(size)}).\n"
            + $"  settings: {RewrittenAssemblyCache.SettingsPath}\n"
            + $"  cache: {RewrittenAssemblyCache.RootPath}\n"
            + $"  last run: {RewrittenAssemblyCache.LastSummary ?? "no mod load has happened yet"}",
            LogLevel.Info
        );
    }

    /// <summary>Format a byte count for a log message.</summary>
    /// <param name="bytes">The size in bytes.</param>
    private static string FormatSize(long bytes)
    {
        const double mb = 1024 * 1024;
        const double kb = 1024;

        return bytes >= mb
            ? $"{bytes / mb:0.0} MB"
            : $"{bytes / kb:0.0} KB";
    }
}
#endif
