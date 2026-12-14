using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;
using StardewModdingAPI.Framework;
using StardewValley;

namespace StardewModdingAPI.Android.ModFixes;

/// <summary>Disables Space Core methods that don't work on Android.</summary>
internal static class SpaceCoreFix
{
    /// <summary>The mod assembly this fix applies to.</summary>
    public const string AssemblyFileName = "SpaceCore.dll";

    private static Assembly? modAssembly;

    /// <summary>Register the fix for the Space Core assembly.</summary>
    public static void Initialize(ModFixRegistry registry)
    {
        registry.RegisterAssemblyLoaded(AssemblyFileName, OnAssemblyLoaded);
    }

    /// <summary>Patch Space Core's assembly before it loads.</summary>
    private static void RewriteAssembly(AssemblyDefinition assembly)
    {
        Console.WriteLine("try rewrite SpaceCore.dll");
        var mainModule = assembly.MainModule;

        var patchType = mainModule.GetType("SpaceCore.VanillaAssetExpansion.FarmerAlwaysAcceptVirtualCurrencyPatch1");
        var harmonyPatchAttribute = patchType.CustomAttributes[0];
        var patchTypes = harmonyPatchAttribute.ConstructorArguments[2];
        var argumentTypes = (CustomAttributeArgument[])patchTypes.Value!;

        var boolType = mainModule.ImportReference(typeof(bool));
        var newArgument = new CustomAttributeArgument(boolType, boolType);
        var argumentList = new List<CustomAttributeArgument>(argumentTypes) { newArgument };
        harmonyPatchAttribute.ConstructorArguments[2] = new CustomAttributeArgument(patchTypes.Type, argumentList.ToArray());
    }

    private static void OnAssemblyLoaded(Assembly assembly)
    {
        modAssembly = assembly;
        var monitor = SCore.Instance.SMAPIMonitor;
        monitor.Log("Start SpaceCoreFix");
        try
        {
            var modEntry = modAssembly.GetType("SpaceCore.SpaceCore");
            AndroidBootstrap.HarmonyInstance!.Patch(
                original: AccessTools.Method(modEntry, "GatherLocals"),
                prefix: AccessTools.Method(typeof(SpaceCoreFix), nameof(PrefixGatherLocals))
            );
            monitor.Log("Disable GatherLocals()");
        }
        catch (Exception ex)
        {
            monitor.Log(ex.ToString());
        }

        monitor.Log("Done SpaceCoreFix");
    }

    private static bool PrefixGatherLocals()
    {
        SCore.Instance.SMAPIMonitor.Log("call GatherLocals() for android");
        return false;
    }
}
