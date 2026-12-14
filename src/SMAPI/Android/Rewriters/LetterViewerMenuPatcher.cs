using System.Reflection;
using HarmonyLib;
using Microsoft.Xna.Framework.Input;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.Rewriters;

/// <summary>Replays <see cref="LetterViewerMenu.OnPageChange"/> when the page changes, since Android's build guards it differently.</summary>
[HarmonyPatch]
internal static class LetterViewerMenuPatcher
{
    /// <summary>The full name of the game's <c>OnPageChange</c> method.</summary>
    public const string OnPageChangeFullMethodName = "System.Void StardewValley.Menus.LetterViewerMenu::OnPageChange()";

    /// <summary>The no-op replacement for <c>OnPageChange</c>.</summary>
    public static readonly MethodInfo SkipPageChangeMethod =
        AccessTools.Method(typeof(LetterViewerMenuPatcher), nameof(SkipPageChange));

    private static int lastPage;

    private static void SkipPageChange(this LetterViewerMenu menu)
    {
        // Intentionally empty: the real page-change work runs from the postfixes below.
    }

    private static void InvokePageChange(LetterViewerMenu menu)
    {
        var onPageChange = AccessTools.Method(menu.GetType(), "OnPageChange");
        onPageChange?.Invoke(menu, null);
    }

    /// <summary>Register the constructor and input patches.</summary>
    public static void Register(Harmony harmony)
    {
        var letterMenuType = typeof(LetterViewerMenu);

        harmony.Patch(
            original: AccessTools.Constructor(letterMenuType, [typeof(string)]),
            postfix: new HarmonyMethod(typeof(LetterViewerMenuPatcher), nameof(PostfixStringConstructor))
        );

        harmony.Patch(
            original: AccessTools.Constructor(letterMenuType, [typeof(int)]),
            postfix: new HarmonyMethod(typeof(LetterViewerMenuPatcher), nameof(PostfixSecretNoteConstructor))
        );

        harmony.Patch(
            original: AccessTools.Constructor(letterMenuType, [typeof(string), typeof(string), typeof(bool)]),
            postfix: new HarmonyMethod(typeof(LetterViewerMenuPatcher), nameof(PostfixMailConstructor))
        );
    }

    private static void PostfixStringConstructor(LetterViewerMenu __instance, string text)
    {
        lastPage = __instance.page;
        InvokePageChange(__instance);
    }

    private static void PostfixSecretNoteConstructor(LetterViewerMenu __instance, int secretNoteIndex)
    {
        lastPage = __instance.page;
        InvokePageChange(__instance);
    }

    private static void PostfixMailConstructor(LetterViewerMenu __instance, string mail, string mailTitle, bool fromCollection = false)
    {
        lastPage = __instance.page;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(LetterViewerMenu), nameof(LetterViewerMenu.receiveGamePadButton))]
    private static void PrefixGamePadButton(LetterViewerMenu __instance, Buttons b)
    {
        lastPage = __instance.page;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(LetterViewerMenu), nameof(LetterViewerMenu.receiveGamePadButton))]
    private static void PostfixGamePadButton(LetterViewerMenu __instance, Buttons b)
    {
        int previousPage = lastPage;
        lastPage = __instance.page;

        if (lastPage != previousPage)
            InvokePageChange(__instance);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(LetterViewerMenu), nameof(LetterViewerMenu.receiveLeftClick))]
    private static void PrefixLeftClick(LetterViewerMenu __instance, int x, int y, bool playSound = true)
    {
        lastPage = __instance.page;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(LetterViewerMenu), nameof(LetterViewerMenu.receiveLeftClick))]
    private static void PostfixLeftClick(LetterViewerMenu __instance, int x, int y, bool playSound = true)
    {
        int previousPage = lastPage;
        lastPage = __instance.page;

        if (lastPage != previousPage)
            InvokePageChange(__instance);
    }
}
