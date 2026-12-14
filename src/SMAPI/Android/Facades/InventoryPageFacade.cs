using System.Reflection;
using StardewModdingAPI.Framework.ModLoading.Rewriters;
using StardewValley;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.Facades;

/// <summary>Compatibility facade for <see cref="InventoryPage"/>; only used by SMAPI's assembly rewriting.</summary>
public class InventoryPageFacade : InventoryPage, IRewriteFacade
{
    private static readonly FieldInfo HoveredItemField = typeof(InventoryPage).GetField("hoveredItem",
        BindingFlags.Instance | BindingFlags.NonPublic);

    public InventoryPageFacade(int x, int y, int width, int height)
        : base(x, y, width, height) { }

    public Item hoveredItem
    {
        get => HoveredItemField.GetValue(this) as Item;
        set => HoveredItemField.SetValue(this, value);
    }
}
