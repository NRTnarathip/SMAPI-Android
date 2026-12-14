using StardewModdingAPI.Framework.ModLoading.Rewriters;
using StardewValley;

namespace StardewModdingAPI.Android.Facades;

/// <summary>Compatibility facade for <see cref="ICue"/>; only used by SMAPI's assembly rewriting.</summary>
internal interface CueFacade : ICue, IRewriteFacade
{
    float Pitch { get; set; }
    float Volume { get; set; }
    bool IsPitchBeingControlledByRPC { get; }
}
