using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Framework.ModLoading.Rewriters;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.Facades;

/// <summary>Compatibility facade for <see cref="OptionsDropDown"/>; only used by SMAPI's assembly rewriting.</summary>
public class OptionsDropDownFacade : OptionsDropDown, IRewriteFacade
{
    public OptionsDropDownFacade(string label, int whichOption, int x = -1, int y = -1)
        : base(label, whichOption, x, y) { }

    // adds the context parameter the Android build lacks
    public void draw(SpriteBatch b, int slotX, int slotY, IClickableMenu context = null)
    {
        base.draw(b, slotX, slotY);
    }
}
