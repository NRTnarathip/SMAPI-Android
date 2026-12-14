using System;
using System.Reflection;
using HarmonyLib;
using StardewModdingAPI.Framework;
using StardewModdingAPI.Internal;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.ModFixes;

/// <summary>Undoes Unlockable Bundles' inventory-page constructor patch once the mod finishes loading.</summary>
internal static class UnlockableBundlesFix
{
    private const string AssemblyFileName = "Unlockable Bundles.dll";

    private static IMonitor Monitor = null!;
    private static Type? inventoryPageType;
    private static MethodInfo? constructorPostfixMethod;

    /// <summary>Register the fix for the Unlockable Bundles assembly.</summary>
    public static void Initialize(ModFixRegistry registry)
    {
        Monitor = registry.Monitor;
        registry.RegisterAssemblyLoaded(AssemblyFileName, OnAssemblyLoaded);
        registry.RegisterPostEntry(AssemblyFileName, OnPostEntry);
    }

    private static void OnPostEntry(IMod mod)
    {
        Monitor.Log("OnPostModEntry on UnlockableBundlesModFix");

        // Harmony ID belongs to the mod, so it must stay unchanged
        var harmony = new Harmony("DLX.Bundles");
        var inventoryPageConstructor = AccessTools.Constructor(typeof(InventoryPage), [typeof(int), typeof(int), typeof(int), typeof(int)]);
        harmony.Unpatch(inventoryPageConstructor, constructorPostfixMethod);
        Monitor.Log("Unpatched: " + constructorPostfixMethod);
    }

    private static void OnAssemblyLoaded(Assembly assembly)
    {
        Monitor.Log("Start UnlockableBundlesModFix");

        try
        {
            inventoryPageType = assembly.GetType("Unlockable_Bundles.Lib._InventoryPage");
            constructorPostfixMethod = AccessTools.Method(inventoryPageType, "Constructor_Postfix");

            AndroidBootstrap.HarmonyInstance!.Patch(
                original: AccessTools.Method(typeof(GameMenu), "setupMenus"),
                postfix: new HarmonyMethod(typeof(UnlockableBundlesFix), nameof(PostfixSetupMenus))
            );
        }
        catch (Exception ex)
        {
            Monitor.Log(ex.GetLogSummary(), LogLevel.Error);
        }

        Monitor.Log("Done UnlockableBundlesModFix");
    }

    private static void PostfixSetupMenus(GameMenu __instance, bool standardTabs, bool optionsOnly)
    {
        Console.WriteLine("on post fix GameMenu.setupMenus");
        if (__instance.pages.Count == 0)
            return;

        var inventoryPage = __instance.pages[0] as InventoryPage;
        if (inventoryPage is null)
            return;

        var menu = inventoryPage.inventory;

        // prepare state
        inventoryPage.organizeButton = menu.organizeButton;
        inventoryPage.junimoNoteIcon = __instance.junimoNoteIcon;

        constructorPostfixMethod!.Invoke(null, [inventoryPage]);

        // restore
        inventoryPage.organizeButton = inventoryPage.junimoNoteIcon = null;
    }
}
