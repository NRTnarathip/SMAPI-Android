using StardewModdingAPI.Framework.ModLoading.Rewriters;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.Facades;

/// <summary>Compatibility facade for <see cref="GameMenu"/>; only used by SMAPI's assembly rewriting.</summary>
public class GameMenuFacade : GameMenu, IRewriteFacade
{
    public GameMenuFacade(int startingTab, int extra = -1, bool playOpeningSound = true)
        : base() { }
}
