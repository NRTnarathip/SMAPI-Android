using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.Facades;

/// <summary>A clickable shop tab that filters the displayed items when clicked.</summary>
public class ShopTabClickableTextureComponentFacade : ClickableTextureComponent
{
    /// <summary>Matches items to show when this tab is selected.</summary>
    public Func<ISalable, bool> Filter;

    public ShopTabClickableTextureComponentFacade(string name, Rectangle bounds, string label, string hoverText, Texture2D texture, Rectangle sourceRect, float scale, bool drawShadow = false)
        : base(name, bounds, label, hoverText, texture, sourceRect, scale, drawShadow) { }

    public ShopTabClickableTextureComponentFacade(Rectangle bounds, Texture2D texture, Rectangle sourceRect, float scale, bool drawShadow = false)
        : base(bounds, texture, sourceRect, scale, drawShadow) { }
}
