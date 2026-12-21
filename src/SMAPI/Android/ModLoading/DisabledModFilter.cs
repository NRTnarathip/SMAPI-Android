#if SMAPI_FOR_ANDROID
using System.Collections.Generic;
using System.Linq;
using StardewModdingAPI.Android.Configuration;
using StardewModdingAPI.Framework;

namespace StardewModdingAPI.Android.ModLoading;

/// <summary>Skips mods listed in <c>.smapi/settings.json</c> before they're validated or loaded.</summary>
internal static class DisabledModFilter
{
    /// <summary>Remove mods disabled in the Android settings.</summary>
    /// <param name="mods">The mods found in the Mods folder.</param>
    /// <param name="monitor">Encapsulates monitoring and logging.</param>
    public static IModMetadata[] Apply(IModMetadata[] mods, IMonitor monitor)
    {
        AndroidSettings settings = AndroidSettings.Current;
        if (settings.NoMods)
        {
            monitor.Log($"  Skipped all {mods.Length} mods (NoMods is enabled in '.smapi/settings.json').");
            return [];
        }

        if (settings.DisabledMods.Count == 0)
            return mods;

        List<IModMetadata> enabled = new(mods.Length);
        foreach (IModMetadata mod in mods)
        {
            if (!settings.IsModDisabled(mod, out string? matchedKey))
            {
                enabled.Add(mod);
                continue;
            }

            monitor.Log($"  Skipped {mod.GetRelativePathWithRoot()} (disabled in '.smapi/settings.json' as '{matchedKey}').");
        }

        foreach (string unmatched in settings.GetUnmatchedDisabledMods(mods))
            monitor.Log($"  The '.smapi/settings.json' file lists a disabled mod which isn't installed: '{unmatched}'.", LogLevel.Warn);

        return enabled.ToArray();
    }
}
#endif
