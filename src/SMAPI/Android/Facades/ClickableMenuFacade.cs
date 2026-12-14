using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Framework.ModLoading.Rewriters;
using StardewValley;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.Facades;

/// <summary>Compatibility facade for <see cref="IClickableMenu"/>; only used by SMAPI's assembly rewriting.</summary>
internal class ClickableMenuFacade : IClickableMenu, IRewriteFacade
{
    /// <summary>Draw an item tooltip, including the additional-crafting-materials parameter the game build lacks.</summary>
    public static void drawToolTip(SpriteBatch b, string hoverText,
        string hoverTitle, Item hoveredItem, bool heldItem = false,
        int healAmountToDisplay = -1, int currencySymbol = 0,
        string extraItemToShowIndex = null, int extraItemToShowAmount = -1,
        CraftingRecipe craftingIngredients = null,
        int moneyAmountToShowAtBottom = -1,
        IList<Item> additionalCraftMaterials = null)
    {
        bool isEdible = hoveredItem is StardewValley.Object @object && @object.edibility.Value != -300;
        string[] buffIconsToDisplay = null;
        if (isEdible && Game1.objectData.TryGetValue(hoveredItem.ItemId, out var data))
            buffIconsToDisplay = GetBuffIcons(hoveredItem, data);

        drawHoverText(b, hoverText, Game1.smallFont,
            heldItem ? 40 : 0, heldItem ? 40 : 0,
            moneyAmountToShowAtBottom, hoverTitle,
            isEdible ? (hoveredItem as StardewValley.Object).edibility.Value : -1,
            buffIconsToDisplay, hoveredItem, currencySymbol,
            extraItemToShowIndex, extraItemToShowAmount,
            -1, -1, 1f, craftingIngredients,
            additional_craft_materials: additionalCraftMaterials);
    }
}
