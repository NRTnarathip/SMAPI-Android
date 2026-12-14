using System.Reflection;
using StardewModdingAPI.Framework.ModLoading.Rewriters;
using StardewValley;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.Facades;

/// <summary>Compatibility facade for <see cref="Toolbar"/>; only used by SMAPI's assembly rewriting.</summary>
public class ToolbarFacade : Toolbar, IRewriteFacade
{
    private static readonly FieldInfo HoverItemField = typeof(Toolbar).GetField(nameof(hoverItem),
        BindingFlags.Instance | BindingFlags.NonPublic);

    public Item hoverItem
    {
        get => HoverItemField.GetValue(this) as Item;
        set => HoverItemField.SetValue(this, value);
    }
}
