#if SMAPI_FOR_ANDROID
using System;
using Newtonsoft.Json;
using StardewModdingAPI.Toolkit.Framework.ModData;

namespace StardewModdingAPI.Android.ModLoading;

/// <summary>The metadata stored alongside a cached rewritten mod assembly.</summary>
internal sealed class RewrittenAssemblyCacheEntry
{
    /*********
    ** Accessors
    *********/
    /// <summary>The cache format version; entries with a different version are ignored.</summary>
    public int FormatVersion { get; set; }

    /// <summary>The assembly's simple name, e.g. <c>ContentPatcher</c>.</summary>
    public string AssemblyName { get; set; } = "";

    /// <summary>The absolute path of the original assembly file.</summary>
    public string SourcePath { get; set; } = "";

    /// <summary>Whether the rewrite pass modified the assembly, i.e. whether the cached DLL must be loaded instead of the original.</summary>
    public bool Changed { get; set; }

    /// <summary>The mod warnings added by the rewrite pass, as a <see cref="ModWarning"/> flags string.</summary>
    public string Warnings { get; set; } = nameof(ModWarning.None);

    /// <summary>The log messages emitted by the rewrite pass, replayed when the entry is reused.</summary>
    public string[] Messages { get; set; } = [];

    /// <summary>How long the rewrite pass took when this entry was created, in milliseconds.</summary>
    public long RewriteMs { get; set; }

    /// <summary>The size of the cached rewritten assembly, used to detect truncated files.</summary>
    public long AssemblySize { get; set; }

    /// <summary>The size of the cached symbol file, or zero if there were no symbols.</summary>
    public long SymbolSize { get; set; }

    /// <summary>When the entry was created (UTC).</summary>
    public DateTime CreatedUtc { get; set; }


    /*********
    ** Public methods
    *********/
    /// <summary>Read an entry from a JSON file, or get null if it's missing or unreadable.</summary>
    /// <param name="path">The JSON file path.</param>
    public static RewrittenAssemblyCacheEntry? Read(string path)
    {
        try
        {
            return JsonConvert.DeserializeObject<RewrittenAssemblyCacheEntry>(System.IO.File.ReadAllText(path));
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Get the mod warnings recorded in the entry.</summary>
    public ModWarning GetWarnings()
    {
        return Enum.TryParse(this.Warnings, ignoreCase: true, out ModWarning warnings)
            ? warnings
            : ModWarning.None;
    }
}
#endif
