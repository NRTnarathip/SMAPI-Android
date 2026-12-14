using System;
using System.Reflection;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI.Framework;
using StardewValley;
using StardewValley.Network;

namespace StardewModdingAPI.Android.ModFixes;

/// <summary>Fixes Stardew Valley Expanded's TMXL facing-direction patch on Android.</summary>
[HarmonyPatch]
internal static class StardewValleyExpandedFix
{
    private static Type? loadMapFacingDirectionPatchType;

    /// <summary>The facing-direction argument index in a LoadMap property.</summary>
    public static int WhichParameterIsFacingDirection { get; set; } = 4;

    private static IMonitor Monitor { get; set; } = null!;

    /// <summary>Register the fix for the Stardew Valley Expanded assembly.</summary>
    public static void Initialize(ModFixRegistry registry)
    {
        registry.RegisterAssemblyLoaded("StardewValleyExpanded.dll", OnAssemblyLoaded);
    }

    private static void OnAssemblyLoaded(Assembly assembly)
    {
        loadMapFacingDirectionPatchType = assembly.GetType("StardewValleyExpanded.HarmonyPatch_TMXLLoadMapFacingDirection");
        AndroidBootstrap.HarmonyInstance!.Patch(
            original: AccessTools.Method(loadMapFacingDirectionPatchType, "ApplyPatch"),
            prefix: new HarmonyMethod(typeof(StardewValleyExpandedFix), nameof(PrefixApplyPatch))
        );
        Monitor = SCore.Instance.SMAPIMonitor;
    }

    private static bool PrefixApplyPatch(Harmony harmony, IMonitor monitor)
    {
        monitor.Log("Try fix TMXLLoadMapFacingDirection_ApplyPatch", LogLevel.Trace);
        monitor.Log("Applying Harmony patch \"Sve_TXMLMapFacingDir_warpFarmer\": " +
            "prefixing SDV method \"Game1.warpFarmer(LocationRequest, int, int, int)\".");

        harmony.Patch(
            original: AccessTools.Method(typeof(Game1), "warpFarmer",
            [
                typeof(LocationRequest), typeof(int),
                typeof(int), typeof(int)
            ]),
            prefix: new HarmonyMethod(typeof(StardewValleyExpandedFix), nameof(PrefixWarpFarmer))
        );

        return false;
    }

    private static void PrefixWarpFarmer(LocationRequest locationRequest, int tileX, int tileY, ref int facingDirectionAfterWarp)
    {
        try
        {
            Vector2 tile = Game1.player.Tile;
            string? property = Game1.player.currentLocation?.doesTileHaveProperty((int)tile.X, (int)tile.Y, "TouchAction", "Back");
            if (property?.StartsWith("LoadMap", StringComparison.OrdinalIgnoreCase) == true)
            {
                string[] args = property.Split(' ');
                if (args.Length > WhichParameterIsFacingDirection)
                {
                    if (int.TryParse(args[WhichParameterIsFacingDirection], out int facingDirection) && facingDirection is >= 0 and <= 3)
                    {
                        Monitor.VerboseLog($"SveFix: Applying custom facing direction for LoadMap warp: {facingDirection}");
                        facingDirectionAfterWarp = facingDirection;
                    }
                    else if (!string.IsNullOrWhiteSpace(args[WhichParameterIsFacingDirection]))
                    {
                        Monitor.LogOnce($"SveFix: Couldn't parse the custom 'facing direction' value for a TMXL LoadMap property; ignoring it. Debug information will be displayed below.\nLocation: {Game1.currentLocation?.Name ?? "null"}.\nTile: {tile.X},{tile.Y}.\nFacing direction value: \"{args[WhichParameterIsFacingDirection]}\".\nFull property value: \"{property}\".", LogLevel.Debug);
                    }
                }
            }

            Console.WriteLine("End Sve_TXMLMapFacingDir_warpFarmer");
        }
        catch (Exception ex)
        {
            Console.WriteLine("Error on Sve FacingDir warpFarmer");
            Console.WriteLine(ex);
            Monitor.LogOnce($"SveFix: Harmony patch \"{nameof(PrefixWarpFarmer)}\" has encountered an error. LoadMap tile properties might ignore their custom \"facing direction\" values. Full error message: \n{ex}", LogLevel.Error);
        }
    }
}
