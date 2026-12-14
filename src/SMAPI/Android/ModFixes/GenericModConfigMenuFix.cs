using System;
using System.Reflection;
using HarmonyLib;
using StardewModdingAPI.Events;
using StardewModdingAPI.Framework;

namespace StardewModdingAPI.Android.ModFixes;

/// <summary>Routes Generic Mod Config Menu's render hook through SMAPI's Android render steps.</summary>
internal static class GenericModConfigMenuFix
{
    private static IMonitor Monitor = null!;
    private static MethodInfo? modEntryOnRenderedMethod;

    /// <summary>Register the fix for the Generic Mod Config Menu assembly.</summary>
    internal static void Initialize(ModFixRegistry registry)
    {
        Monitor = SCore.Instance.SMAPIMonitor;
        registry.RegisterAssemblyLoaded("GenericModConfigMenu.dll", OnAssemblyLoaded);
    }

    private static void OnAssemblyLoaded(Assembly assembly)
    {
        Monitor.Log("Start GenericModConfigFix");

        var modEntry = assembly.GetType("GenericModConfigMenu.Mod");
        modEntryOnRenderedMethod = AccessTools.Method(modEntry, "OnRendered");
        AndroidBootstrap.HarmonyInstance!.Patch(
            original: modEntryOnRenderedMethod,
            prefix: new HarmonyMethod(typeof(GenericModConfigMenuFix), nameof(PrefixOnRendered))
        );

        // render on the Overlays step instead
        SCore.OnRenderedStepEvent += OnRenderedStep;

        Monitor.Log("Patch ModEntry.OnRendered()");
        Monitor.Log("Done GenericModConfigFix");
    }

    private static void OnRenderedStep(StardewValley.Mods.RenderSteps step, Microsoft.Xna.Framework.Graphics.SpriteBatch spriteBatch, Microsoft.Xna.Framework.Graphics.RenderTarget2D? renderTarget)
    {
        if (SModHooks.CurrentRenderedStep != StardewValley.Mods.RenderSteps.Overlays)
            return;

        IModMetadata modApi = SCore.Instance.GetModRegistry().Get("spacechase0.GenericModConfigMenu");
        modEntryOnRenderedMethod?.Invoke(modApi.Mod, [null, new RenderedEventArgs()]);
    }

    private static bool PrefixOnRendered(object sender, RenderedEventArgs e)
    {
        return SModHooks.CurrentRenderedStep == StardewValley.Mods.RenderSteps.Overlays;
    }
}
