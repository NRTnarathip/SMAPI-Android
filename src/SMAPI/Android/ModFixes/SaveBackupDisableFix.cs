using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI.Framework;
using StardewModdingAPI.Internal;
using StardewValley;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.ModFixes;

/// <summary>Disables the game's own save backup, which doesn't work on Android.</summary>
internal static class SaveBackupDisableFix
{
    private const string DisableQuickSaveButtonText = "Disable SaveBackup By SMAPI Android! \n Please Use Mod QuickSave!";

    private static readonly Type OptionsPageType = typeof(OptionsPage);
    private static readonly FieldInfo OptionsField = OptionsPageType.GetField("options", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly Type OptionsButtonType = typeof(OptionsButton);
    private static readonly FieldInfo ButtonLabelField = OptionsButtonType.GetField("_label", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo ButtonPaddingYField = OptionsButtonType.GetField("paddingY", BindingFlags.Instance | BindingFlags.NonPublic);

    private static bool isPatched;

    /// <summary>Register the fix for the mods that trigger it.</summary>
    public static void Initialize(ModFixRegistry registry)
    {
        registry.RegisterAssemblyLoaded(SpaceCoreFix.AssemblyFileName, OnAssemblyLoaded);
        registry.RegisterAssemblyLoaded(FarmTypeManagerFix.AssemblyFileName, OnAssemblyLoaded);
    }

    private static void OnAssemblyLoaded(Assembly assembly)
    {
        ApplyPatches();
    }

    private static void ApplyPatches()
    {
        if (isPatched)
            return;

        isPatched = true;
        var monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            monitor.Log("Start DisableQuickSave Fix..");
            var harmony = AndroidBootstrap.HarmonyInstance!;

            var optionsPageConstructor = AccessTools.Constructor(OptionsPageType,
            [
                typeof(int), typeof(int), typeof(int), typeof(int),
                typeof(float), typeof(float)
            ]);
            harmony.Patch(
                original: optionsPageConstructor,
                postfix: new HarmonyMethod(typeof(SaveBackupDisableFix), nameof(PostfixOptionsPageConstructor))
            );

            harmony.Patch(
                original: typeof(Game1).GetMethod(nameof(Game1.saveWholeBackup)),
                prefix: new HarmonyMethod(typeof(SaveBackupDisableFix), nameof(PrefixSaveWholeBackup))
            );
            monitor.Log("Disable Game1.saveWholeBackup");

            // called from SMAPIActivity.OnPause()
            harmony.Patch(
                original: AccessTools.Method(typeof(Game1), nameof(Game1.emergencyBackup)),
                prefix: new HarmonyMethod(typeof(SaveBackupDisableFix), nameof(PrefixEmergencyBackup))
            );
            monitor.Log("Disable Game1.emergencyBackup()");
        }
        catch (Exception ex)
        {
            monitor.Log(ex.ToString(), LogLevel.Error);
        }
    }

    private static void PostfixOptionsPageConstructor(OptionsPage __instance,
        ref List<OptionsElement> ___options,
        int x, int y, int width, int height, float widthMod = 1f, float heightMod = 1f)
    {
        try
        {
            string saveBackupText = Game1.content.LoadString("Strings\\UI:save_backup");
            var button = ___options.Find(element =>
                element is OptionsButton option && option.label.Equals(saveBackupText, StringComparison.OrdinalIgnoreCase)
            ) as OptionsButton;
            if (button is null)
                return;

            ButtonLabelField.SetValue(button, DisableQuickSaveButtonText);
            int paddingY = (int)ButtonPaddingYField.GetValue(button)!;
            button.enabled = false;

            int widthValue = (int)Game1.dialogueFont.MeasureString(DisableQuickSaveButtonText).X + 64;
            int heightValue = (int)Game1.dialogueFont.MeasureString(DisableQuickSaveButtonText).Y + paddingY * 2;
            button.bounds = new Rectangle(button.bounds.X, button.bounds.Y, widthValue, heightValue);
            button.button = new ClickableComponent(button.bounds, "OptionsButton_" + DisableQuickSaveButtonText);
        }
        catch (Exception ex)
        {
            SCore.Instance.SMAPIMonitor.Log(ex.GetLogSummary(), LogLevel.Warn);
        }
    }

    private static bool PrefixSaveWholeBackup()
    {
        SCore.Instance.SMAPIMonitor.Log("bypass saveWholeBackup()");
        return false;
    }

    private static bool PrefixEmergencyBackup()
    {
        SCore.Instance.SMAPIMonitor.Log("bypass Game1.emergencyBackup()");
        return false;
    }
}
