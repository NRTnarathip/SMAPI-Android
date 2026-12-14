using System;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.Rewriters;

/// <summary>Recreates the trash-can button that Android's <see cref="MenuWithInventory"/> constructor omits.</summary>
[HarmonyPatch]
internal static class MenuWithInventoryPatcher
{
    [HarmonyPatch(methodType: MethodType.Constructor)]
    [HarmonyPatch(typeof(MenuWithInventory))]
    [HarmonyPatch(new Type[]
    {
        typeof(InventoryMenu.highlightThisItem),
        typeof(bool),
        typeof(bool),
        typeof(int),
        typeof(int),
        typeof(int),
        typeof(int)
    })]
    [HarmonyPostfix]
    private static void AddTrashCan(MenuWithInventory __instance,
        InventoryMenu.highlightThisItem highlighterMethod = null,
        bool okButton = false, bool trashCan = false,
        int xPositionOnScreen = 0, int yPositionOnScreen = 0,
        int width = 1280, int height = 720)
    {
        if (!trashCan)
            return;

        int x = __instance.xPositionOnScreen + width + 4;
        int y = __instance.yPositionOnScreen + height - 192 - 32 - IClickableMenu.borderWidth - 104;
        __instance.trashCan = new ClickableTextureComponent(
            new Rectangle(x, y, 64, 104),
            Game1.mouseCursors,
            new Rectangle(564 + Game1.player.trashCanLevel * 18, 102, 18, 26),
            4f)
        {
            myID = 5948,
            downNeighborID = 4857,
            leftNeighborID = 12,
            upNeighborID = 106
        };

        Console.WriteLine("Done patch create trashCan Obj in side: " + __instance);
    }
}
