using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using StardewModdingAPI.Framework;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.ModFixes;

/// <summary>Adds Quick Save buttons to the options page when the Quick Save mod is installed.</summary>
internal static class QuickSaveMenuIntegration
{
    private const string QuickSaveButtonText = "Quick Save";
    private const string LoadQuickSaveButtonText = "Load Last Quick Save";

    private static bool isQuickSaveModAvailable;
    private static Type? mainType;
    private static MethodInfo? trySaveMethod;
    private static MethodInfo? tryLoadMethod;
    private static IMonitor Monitor = null!;
    private static OptionsPage? optionsPage;

    /// <summary>Register the Quick Save mod integration.</summary>
    internal static void Initialize(ModFixRegistry registry)
    {
        Monitor = SCore.Instance.GetMonitorForGame();
        registry.RegisterAssemblyLoaded("QuickSave.dll", assembly =>
        {
            isQuickSaveModAvailable = true;
            mainType = assembly.GetType("QuickSave.Lib.Main");
            trySaveMethod = AccessTools.Method(mainType, "TrySave");
            tryLoadMethod = AccessTools.Method(mainType, "TryLoad");
        });
    }

    /// <summary>Insert the Quick Save buttons into the options page.</summary>
    internal static void AddButtons(OptionsPage page, ref List<OptionsElement> options)
    {
        if (!isQuickSaveModAvailable)
            return;

        optionsPage = page;
        options.Insert(2, new OptionsButton(QuickSaveButtonText, OnClickQuickSave));
        options.Insert(3, new OptionsButton(LoadQuickSaveButtonText, OnClickLoadQuickSave));
    }

    private static void TryCloseMenu()
    {
        if (optionsPage == null)
            return;

        var onTapCloseButton = AccessTools.Method(optionsPage.GetType(), "OnTapCloseButton");
        onTapCloseButton.Invoke(optionsPage, []);
    }

    private static void OnClickQuickSave()
    {
        try
        {
            trySaveMethod!.Invoke(null, null);
            TryCloseMenu();
        }
        catch (Exception ex)
        {
            Monitor.Log($"Error invoking QuickSave TrySave(): {ex}", LogLevel.Error);
        }
    }

    private static void OnClickLoadQuickSave()
    {
        try
        {
            tryLoadMethod!.Invoke(null, null);
            TryCloseMenu();
        }
        catch (Exception ex)
        {
            Monitor.Log($"Error invoking QuickSave TryLoad(): {ex}", LogLevel.Error);
        }
    }
}
