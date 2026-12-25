using System;
using System.Reflection;
using HarmonyLib;
using StardewModdingAPI.Android.Backup;
using StardewModdingAPI.Android.Configuration;
using StardewModdingAPI.Android.Logging;
using StardewModdingAPI.Android.ModFixes;
using StardewModdingAPI.Android.Rewriters;
using StardewModdingAPI.Android.UI;
using StardewModdingAPI.Framework;
using StardewModdingAPI.Internal;
using StardewValley;
using StardewValley.Menus;

namespace StardewModdingAPI.Android;

/// <summary>Applies every Android-only patch and starts the Android-specific services.</summary>
[HarmonyPatch]
internal static class AndroidBootstrap
{
    /// <summary>The Harmony instance that owns SMAPI's Android patches.</summary>
    public static Harmony? HarmonyInstance { get; private set; }

    /// <summary>Prepare logging, overlays, and the ADB bridge before the game starts.</summary>
    internal static void Initialize()
    {
        bool adbEnabled = AndroidSettings.Current.Adb;
        AndroidLog.IsEnabled = adbEnabled;

        AndroidLog.Write("===========================");
        AndroidLog.Write("===========================");
        AndroidLog.Write("On AndroidBootstrap.Initialize()");

        try
        {
            if (adbEnabled && AndroidLog.IsAdbEnabled)
                Log.enabled = true;

            HarmonyInstance = new Harmony(nameof(AndroidBootstrap));
            JoypadOpacityOption.Initialize(HarmonyInstance);
            VersionOverlay.Initialize();
            // Android: let the ADB shell push SMAPI console commands into the running game.
            if (adbEnabled)
                Adb.AdbCommandBridge.Initialize();
        }
        catch (Exception ex)
        {
            Console.WriteLine("Error on AndroidBootstrap.Initialize()");
            AndroidLog.Write(ex);
            throw;
        }
    }

    /// <summary>Apply all Harmony attributes declared in this assembly.</summary>
    private static void ApplyAttributePatches()
    {
        var monitor = SCore.Instance.SMAPIMonitor;
        monitor.Log("On ApplyHarmonyPatchAll()..");
        try
        {
            HarmonyInstance!.PatchAll();
            monitor.Log("Done harmony.PatchAll()");
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            monitor.Log(ex.GetLogSummary(), LogLevel.Error);
            throw;
        }
    }

    /// <summary>Register every per-mod fix before the game starts.</summary>
    private static void RegisterModFixes()
    {
        var registry = ModFixRegistry.Initialize();
        FarmTypeManagerFix.Initialize(registry);
        SpaceCoreFix.Initialize(registry);
        StardewValleyExpandedFix.Initialize(registry);
        GenericModConfigMenuFix.Initialize(registry);
        UnlockableBundlesFix.Initialize(registry);
        FashionSenseFix.Initialize(registry);
        SaveBackupDisableFix.Initialize(registry);
        QuickSaveMenuIntegration.Initialize(registry);
        VirtualKeyboardFix.Initialize(registry);
    }

    /// <summary>Start the services and patches that must exist before <see cref="SCore"/> runs.</summary>
    internal static void PatchGame()
    {
        new SaveBackupService().Run();

        RegisterModFixes();
        ApplyAttributePatches();
        VectorTypeConverters.Register();
        FarmChooserPatcher.Register(HarmonyInstance!);
        LetterViewerMenuPatcher.Register(HarmonyInstance!);
    }

    /// <summary>Skip the game's emergency-save prompt, which the launcher can't display.</summary>
    /// <param name="__result">Always <c>false</c>, since the check is skipped.</param>
    /// <returns><c>false</c> to skip the original method.</returns>
    [HarmonyPatch(typeof(TitleMenu), nameof(TitleMenu.checkForAndLoadEmergencySave))]
    [HarmonyPrefix]
    private static bool SkipEmergencySavePrompt(ref bool __result)
    {
        TitleMenu.PromptedEmergencySave = true;
        __result = false;
        return false;
    }

    /// <summary>Skip loading the game's emergency save from the title splash and options page, since SMAPI disables emergency saves on Android.</summary>
    /// <param name="__result">Always <c>false</c>, since the check is skipped.</param>
    /// <returns><c>false</c> to skip the original method.</returns>
    [HarmonyPatch(typeof(StardewValley.SaveGame), nameof(StardewValley.SaveGame.checkForAndLoadEmergencySave))]
    [HarmonyPrefix]
    private static bool SkipSaveGameEmergencySavePrompt(ref bool __result)
    {
        __result = false;
        return false;
    }

    /// <summary>Unlock multiplayer on the title menu by default, instead of requiring the hidden leaf-tap Konami code.</summary>
    [HarmonyPatch(typeof(TitleMenu), MethodType.Constructor)]
    [HarmonyPrefix]
    private static void UnlockMultiplayerBeforeTitleMenu()
    {
        if (Game1.UnlockedMultiplayer)
            return;

        try
        {
            Game1.UnlockedMultiplayer = true;
        }
        catch (Exception ex)
        {
            // Android: if SharedPreferences isn't reachable yet, set the backing field directly so the title menu still shows Co-op.
            AndroidLog.Write("Failed to persist UnlockedMultiplayer; setting field directly: " + ex);
            typeof(Game1)
                .GetField("unlockedMultiplayer", BindingFlags.Static | BindingFlags.NonPublic)?
                .SetValue(null, true);
        }
    }
}
