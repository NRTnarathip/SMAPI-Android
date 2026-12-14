using System;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;
using StardewModdingAPI.Framework;
using StardewValley;
using StardewValley.Monsters;

namespace StardewModdingAPI.Android.ModFixes;

/// <summary>Fixes Farm Type Manager's monster optimization, which misbehaves on Android.</summary>
internal static class FarmTypeManagerFix
{
    /// <summary>The mod assembly this fix applies to.</summary>
    public const string AssemblyFileName = "FarmTypeManager.dll";

    /// <summary>Register the fix for the Farm Type Manager assembly.</summary>
    internal static void Initialize(ModFixRegistry registry)
    {
        registry.RegisterAssemblyLoaded(AssemblyFileName, OnAssemblyLoaded);
    }

    private static void OnAssemblyLoaded(Assembly assembly)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        monitor.Log("start FarmTypeManagerFix");
        try
        {
            ApplyFix(assembly);
        }
        catch (Exception ex)
        {
            monitor.Log(ex.ToString(), LogLevel.Error);
        }
        monitor.Log("done FarmTypeManagerFix");
    }

    private static void ApplyFix(Assembly farmTypeManager)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        monitor.Log("Start patching fix");
        var harmony = new Harmony(nameof(FarmTypeManagerFix));

        Type? optimizeMonsterCodePatcher = farmTypeManager.GetType("FarmTypeManager.ModEntry+HarmonyPatch_OptimizeMonsterCode");
        var applyPatchMethod = AccessTools.Method(optimizeMonsterCodePatcher, "ApplyPatch");
        harmony.Patch(
            original: applyPatchMethod,
            prefix: AccessTools.Method(typeof(FarmTypeManagerFix), nameof(SkipApplyPatch))
        );

        monitor.Log($"Applying Harmony patch \"{nameof(FarmTypeManagerFix)}\": prefixing SDV method \"Monster.findPlayer\".", LogLevel.Trace);
        harmony.Patch(
            original: AccessTools.Method(typeof(Monster), "findPlayer", []),
            prefix: new HarmonyMethod(typeof(FarmTypeManagerFix), nameof(PrefixFindPlayer))
        );

        monitor.Log($"Applying Harmony patch \"{nameof(FarmTypeManagerFix)}\": postfixing SDV method \"Monster.findPlayer\".", LogLevel.Trace);
        harmony.Patch(
            original: AccessTools.Method(typeof(Monster), "findPlayer", []),
            postfix: new HarmonyMethod(typeof(FarmTypeManagerFix), nameof(PostfixFindPlayer))
        );
    }

    /// <summary>Block the mod's own optimization patch.</summary>
    public static bool SkipApplyPatch(Harmony harmony)
    {
        return false;
    }

    /// <summary>Apply the monster optimization directly, for reference.</summary>
    public static void ApplyOptimizedMonsterPatches(Harmony harmony)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            monitor.Log($"Applying Harmony patch \"{nameof(ApplyOptimizedMonsterPatches)}\": prefixing SDV method \"Monster.findPlayer\".", LogLevel.Trace);
            harmony.Patch(
                original: AccessTools.Method(typeof(Monster), "findPlayer", []),
                prefix: new HarmonyMethod(typeof(FarmTypeManagerFix), nameof(PrefixFindPlayer))
            );

            monitor.Log($"Applying Harmony patch \"{nameof(FarmTypeManagerFix)}\": postfixing SDV method \"Monster.findPlayer\".", LogLevel.Trace);
            harmony.Patch(
                original: AccessTools.Method(typeof(Monster), "findPlayer", []),
                postfix: new HarmonyMethod(typeof(FarmTypeManagerFix), nameof(PostfixFindPlayer))
            );
        }
        catch (Exception ex)
        {
            monitor.LogOnce($"Harmony patch \"{nameof(FarmTypeManagerFix)}\" failed to apply. Monsters might slow the game down or cause errors. Full error message: \n{ex}", LogLevel.Error);
        }
    }

    private static bool PrefixFindPlayer(ref Farmer __result)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            if (Context.IsMultiplayer)
                return true;

            __result = Game1.player;
            return false;
        }
        catch (Exception ex)
        {
            monitor.LogOnce($"Harmony patch \"{nameof(PrefixFindPlayer)}\" has encountered an error. Monsters might cause the game to run slower in single-player mode. Full error message: \n{ex}", LogLevel.Error);
            return true;
        }
    }

    private static void PostfixFindPlayer(ref Farmer __result)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            if (__result != null)
                return;

            __result = Game1.player;
            if (__result == null)
            {
                monitor.LogOnce("Monster.findPlayer and Game1.player both returned null. If errors occur, please share your full log file with this mod's developer.", LogLevel.Debug);
                return;
            }

            monitor.LogOnce("Monster.findPlayer returned null. Using Game1.player instead.", LogLevel.Trace);
        }
        catch (Exception ex)
        {
            monitor.LogOnce($"Harmony patch \"{nameof(PostfixFindPlayer)}\" has encountered an error. Full error message: \n{ex}", LogLevel.Error);
        }
    }
}
