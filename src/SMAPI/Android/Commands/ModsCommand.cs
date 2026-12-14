#if SMAPI_FOR_ANDROID
using System;
using System.Linq;
using StardewModdingAPI.Android.Configuration;
using StardewModdingAPI.Framework.Commands;

namespace StardewModdingAPI.Android.Commands;

/// <summary>Android-only console command to manage mods disabled in <c>.smapi/settings.json</c>.</summary>
internal sealed class ModsCommand : IInternalCommand
{
    /// <inheritdoc />
    public string Name { get; } = "mods";

    /// <inheritdoc />
    public string Description { get; } =
        """
        Manages mods disabled in '.smapi/settings.json'. Disabled mods are skipped when the game loads mods, so a change takes effect on the next launch.

        Usage: mods list
        Shows the disabled mod entries.

        Usage: mods disable <unique id | folder name>
        Skips the matching mod on the next launch.

        Usage: mods enable <unique id | folder name>
        Loads the matching mod again on the next launch.
        """;

    /// <inheritdoc />
    public void HandleCommand(string[] args, IMonitor monitor)
    {
        string action = args.Length > 0 ? args[0].Trim().ToLowerInvariant() : "list";

        switch (action)
        {
            case "list":
                this.ShowList(monitor);
                break;

            case "disable":
            case "enable":
                {
                    string key = string.Join(" ", args.Skip(1)).Trim();
                    if (string.IsNullOrWhiteSpace(key))
                    {
                        monitor.Log("Usage: mods disable | enable <unique id | folder name>", LogLevel.Info);
                        break;
                    }

                    bool disable = action == "disable";
                    bool changed = AndroidSettings.SetModDisabled(key, disable);
                    if (!changed)
                        monitor.Log($"mods: '{key}' was already {(disable ? "disabled" : "enabled")}.", LogLevel.Info);
                    else
                        monitor.Log($"mods: {(disable ? "disabled" : "enabled")} '{key}' in '.smapi/settings.json'. This takes effect on the next launch.", LogLevel.Info);
                }
                break;

            default:
                monitor.Log("Usage: mods list | disable <unique id | folder name> | enable <unique id | folder name>", LogLevel.Info);
                break;
        }
    }

    /// <summary>Log the mods disabled in the settings file.</summary>
    /// <param name="monitor">Encapsulates monitoring and logging.</param>
    private void ShowList(IMonitor monitor)
    {
        string[] disabled = AndroidSettings.Current.DisabledMods.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
        if (!disabled.Any())
        {
            monitor.Log($"mods: no mods are disabled. Edit '{AndroidSettings.SettingsPath}' to add some.", LogLevel.Info);
            return;
        }

        monitor.Log(
            $"mods: {disabled.Length} disabled mod entries in '{AndroidSettings.SettingsPath}':\n  {string.Join("\n  ", disabled)}",
            LogLevel.Info
        );
    }
}
#endif
