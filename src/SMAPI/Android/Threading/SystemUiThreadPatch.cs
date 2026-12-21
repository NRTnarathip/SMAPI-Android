using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Android.Views;
using HarmonyLib;
using StardewModdingAPI.Android.Platform;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.Threading;

/// <summary>Routes the game's legacy system-bar writes through the Android UI thread.</summary>
/// <remarks>
/// The launcher runs the game update loop on a dedicated thread (<c>RenderOnUIThread=false</c>),
/// but <see cref="TextBox.HideStatusBar"/> and <see cref="ChatBox.clickAway"/> write
/// <c>Activity.Window.DecorView.SystemUiVisibility</c> from that thread.
/// </remarks>
[HarmonyPatch]
internal static class SystemUiThreadPatch
{
    /// <summary>Run the text box's immersive restore on the UI thread.</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(TextBox), nameof(TextBox.HideStatusBar))]
    private static bool PrefixHideStatusBar()
    {
        AndroidWindowUi.RequestHideStatusBar();
        return false;
    }

    /// <summary>Replace the direct decor-view write in <see cref="ChatBox.clickAway"/> with a UI-thread hop.</summary>
    [HarmonyTranspiler]
    [HarmonyPatch(typeof(ChatBox), nameof(ChatBox.clickAway))]
    private static IEnumerable<CodeInstruction> TranspileClickAway(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo? setter = AccessTools.PropertySetter(typeof(View), nameof(View.SystemUiVisibility));
        MethodInfo? replacement = AccessTools.Method(typeof(AndroidWindowUi), nameof(AndroidWindowUi.SetSystemUiVisibilityOnUiThread));
        bool patch = setter is not null && replacement is not null;

        foreach (CodeInstruction instruction in instructions)
        {
            if (patch && instruction.operand is MethodInfo method && method == setter)
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = replacement;
            }
            yield return instruction;
        }
    }
}
