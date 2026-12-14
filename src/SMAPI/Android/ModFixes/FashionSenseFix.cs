using System;
using System.Reflection;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI.Framework;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.ModFixes;

/// <summary>Fixes Fashion Sense's character-customization patch and slider alignment on Android.</summary>
internal static class FashionSenseFix
{
    private static Type? characterCustomizationPatchType;
    private static Type? simpleSliderType;
    private static FieldInfo? inputField;

    /// <summary>Register the fix for the Fashion Sense assembly.</summary>
    internal static void Initialize(ModFixRegistry registry)
    {
        registry.RegisterAssemblyLoaded("FashionSense.dll", OnAssemblyLoaded);
    }

    private static void OnAssemblyLoaded(Assembly assembly)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        monitor.Log("start FashionSense ModFix");
        try
        {
            var harmony = new Harmony(nameof(FashionSenseFix));

            characterCustomizationPatchType = assembly.GetType("FashionSense.Framework.Patches.Menus.CharacterCustomizationPatch");
            simpleSliderType = assembly.GetType("FashionSense.Framework.UI.Components.SimpleSlider");

            harmony.Patch(
                AccessTools.Method(characterCustomizationPatchType, "Apply"),
                prefix: AccessTools.Method(typeof(FashionSenseFix), nameof(PrefixApply))
            );

            var simpleSliderConstructor = simpleSliderType!.FirstConstructor(_ => true);
            harmony.Patch(
                simpleSliderConstructor,
                postfix: AccessTools.Method(typeof(FashionSenseFix), nameof(PostfixSimpleSliderConstructor))
            );

            monitor.Log("successfully FashionSense ModFix");
        }
        catch (Exception ex)
        {
            monitor.Log(ex.ToString(), LogLevel.Error);
        }
    }

    private static bool PrefixApply(Harmony harmony)
    {
        SCore.Instance.SMAPIMonitor.Log("start prefix Apply(harmony)");
        SCore.Instance.SMAPIMonitor.Log("done prefix Apply(harmony)");
        return false;
    }

    private static void PostfixSimpleSliderConstructor(object __instance, Rectangle bounds, int min, int max)
    {
        inputField ??= AccessTools.Field(simpleSliderType, "input");

        var inputTextBox = (TextBox)inputField!.GetValue(__instance)!;
        inputTextBox.drawBackground = false;
        inputTextBox.Y -= 12; // align the number to the slider center
    }
}
