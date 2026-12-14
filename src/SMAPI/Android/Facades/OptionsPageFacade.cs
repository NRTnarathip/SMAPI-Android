using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using StardewModdingAPI.Android.ModFixes;
using StardewModdingAPI.Framework.ModLoading.Rewriters;
using StardewValley;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.Facades;

/// <summary>Compatibility facade for <see cref="OptionsPage"/>; only used by SMAPI's assembly rewriting.</summary>
[HarmonyPatch]
public class OptionsPageFacade : OptionsPage, IRewriteFacade
{
    private static readonly FieldInfo OptionsField = typeof(OptionsPage).GetField("options", BindingFlags.Instance | BindingFlags.NonPublic);

    public OptionsPageFacade(int x, int y, int width, int height, float widthMod = 1, float heightMod = 1)
        : base(x, y, width, height, widthMod, heightMod) { }

    public List<OptionsElement> options
    {
        get => (List<OptionsElement>)OptionsField.GetValue(this)!;
        set => OptionsField.SetValue(this, value);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(OptionsPage), methodType: MethodType.Constructor,
    [
        typeof(int), typeof(int), typeof(int), typeof(int),
        typeof(float), typeof(float)
    ])]
    private static void AddToggleAnimalSoundsOption(OptionsPage __instance,
        ref List<OptionsElement> ___options,
        int x, int y, int width, int height, float widthMod = 1f, float heightMod = 1f)
    {
        int toggleAnimalSoundsIndex = ___options.FindIndex(element =>
            element is OptionsCheckbox checkbox && checkbox.whichOption == 43);

        ___options.Insert(toggleAnimalSoundsIndex,
            new OptionsCheckbox(
                Game1.content.LoadString("Strings\\StringsFromCSFiles:OptionsPage.cs.11246"),
                3
            ));

        QuickSaveMenuIntegration.AddButtons(__instance, ref ___options);
    }
}
