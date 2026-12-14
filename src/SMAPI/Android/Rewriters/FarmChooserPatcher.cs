using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Framework;
using StardewValley;
using StardewValley.GameData;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.Rewriters;

/// <summary>Adds modded farm types to the Android farm chooser.</summary>
[HarmonyPatch]
internal static class FarmChooserPatcher
{
    private const string MeadowlandsFarmId = "MeadowlandsFarm";

    private static readonly Dictionary<string, ModFarmType> modFarms = new();
    private static int selectedFarmIndex;

    /// <summary>Register the farm-chooser patches.</summary>
    public static void Register(Harmony harmony)
    {
        var constructor = AccessTools.Constructor(typeof(MobileFarmChooser),
        [
            typeof(int), typeof(int), typeof(int), typeof(int),
            typeof(CharacterCustomization.Source), typeof(bool), typeof(bool)
        ]);
        harmony.Patch(constructor,
            prefix: AccessTools.Method(typeof(FarmChooserPatcher), nameof(PrefixConstructor)),
            postfix: AccessTools.Method(typeof(FarmChooserPatcher), nameof(PostfixConstructor)));

        var optionButtonClick = AccessTools.Method(typeof(MobileFarmChooser), "optionButtonClick");
        harmony.Patch(optionButtonClick,
            prefix: AccessTools.Method(typeof(FarmChooserPatcher), nameof(PrefixOptionButtonClick)));

        SCore.Instance.SMAPIMonitor.Log("FarmChooserPatcher patched");
    }

    private static void PrefixConstructor(MobileFarmChooser __instance)
    {
        // force reset to Standard Farm
        Game1.whichFarm = 0;
        selectedFarmIndex = 0;

        if (modFarms.Count > 0)
            return;

        foreach (var farm in DataLoader.AdditionalFarms(Game1.content))
            modFarms.TryAdd(farm.Id, farm);
    }

    private static void PostfixConstructor(
        MobileFarmChooser __instance,
        int ___startX,
        int ___buttonY,
        int ___farmButtonWidth,
        int ___farmButtonSpacing,
        bool ___isStandaloneScreen,
        Dictionary<int, ClickableComponent> ___farmTypeButtonLookup)
    {
        // 8 buttons means the vanilla buttons are already set up
        if (__instance.farmTypeButtons.Count != 8)
            return;

        int buttonOffset = ___farmButtonWidth + ___farmButtonSpacing;
        int modFarmIndex = 7;

        foreach (var farm in modFarms.Values)
        {
            if (farm.Id == MeadowlandsFarmId)
                continue;

            modFarmIndex++;

            var texture = Game1.content.Load<Texture2D>(farm.IconTexture);
            var tooltip = GetFarmTypeTooltip(farm.TooltipStringPath);

            int buttonIndex = __instance.farmTypeButtons.Count;
            var button = new ClickableTextureComponent(
                "ModFarm_" + farm.Id,
                new Rectangle(___startX + buttonIndex * buttonOffset, ___buttonY, 76, 76),
                null,
                tooltip,
                texture,
                new Rectangle(0, 0, 22, 20),
                4f);

            __instance.farmTypeButtons.Add(button);
            ___farmTypeButtonLookup.TryAdd(modFarmIndex, button);
        }
    }

    private static string GetFarmTypeTooltip(string translationKey)
    {
        string text = Game1.content.LoadString(translationKey);
        string[] parts = text.Split('_', 2);
        if (parts.Length == 1 || parts[1].Length == 0)
            text = parts[0] + "_ ";

        return text;
    }

    private static bool PrefixOptionButtonClick(
        MobileFarmChooser __instance,
        CharacterCustomization.Source ___source,
        ref string ___nameString,
        ref string ___descString,
        ref Vector2 ___nameSize,
        ref Vector2 ___descSize,
        Dictionary<int, ClickableComponent> ___farmTypeButtonLookup,
        bool ___isStandaloneScreen,
        string name)
    {
        if (modFarms.Count == 0)
            return true;

        var farmTypeButtons = __instance.farmTypeButtons;
        var button = farmTypeButtons.SingleOrDefault(entry => entry.name == name);
        Console.WriteLine("selected farm btn: " + button?.name);
        if (button == null)
            return true;

        // refresh first
        Game1.whichModFarm = null;
        if (!button.name.StartsWith("ModFarm_"))
            return true;

        string modFarmId = name.Replace("ModFarm_", "");
        if (!modFarms.TryGetValue(modFarmId, out var modFarm))
            return true;

        if (___source != CharacterCustomization.Source.NewGame
            && ___source != CharacterCustomization.Source.HostNewFarm)
            return true;

        Game1.whichFarm = 7;
        Game1.whichModFarm = modFarm;
        Game1.spawnMonstersAtNight = modFarm.SpawnMonstersByDefault;
        Game1.playSound("coin");

        ___nameString = button.hoverText.Split('_')[0];
        ___descString = button.hoverText.Split('_')[1];
        ___nameSize = Game1.dialogueFont.MeasureString(___nameString);
        ___descSize = Game1.dialogueFont.MeasureString(___descString);

        Console.WriteLine("apply which mod farm: " + modFarm.Id);
        return false;
    }

    private static void InvokeOptionButtonClick(this MobileFarmChooser menu, string name)
    {
        var method = AccessTools.Method(typeof(MobileFarmChooser), "optionButtonClick");
        method.Invoke(menu, [name]);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(MobileFarmChooser), nameof(MobileFarmChooser.receiveLeftClick))]
    private static bool PrefixReceiveLeftClick(
        MobileFarmChooser __instance,
        bool ___isStandaloneScreen,
        ClickableTextureComponent ___leftSelectButton,
        ClickableTextureComponent ___rightSelectButton,
        TextBox ___farmnameBox,
        ClickableTextureComponent ___backButton,
        ClickableTextureComponent ___okButton,
        int x, int y, bool playSound = true)
    {
        var farmTypeButtons = __instance.farmTypeButtons;

        if (___isStandaloneScreen)
        {
            foreach (ClickableTextureComponent button in farmTypeButtons)
            {
                if (button.containsPoint(x, y) && !button.name.Contains("Gray"))
                    __instance.InvokeOptionButtonClick(button.name);
            }
        }
        else
        {
            int previousIndex = selectedFarmIndex;
            if (___leftSelectButton.containsPoint(x, y))
                selectedFarmIndex--;
            else if (___rightSelectButton.containsPoint(x, y))
                selectedFarmIndex++;

            if (previousIndex != selectedFarmIndex)
            {
                if (selectedFarmIndex >= farmTypeButtons.Count)
                    selectedFarmIndex = 0;
                else if (selectedFarmIndex < 0)
                    selectedFarmIndex = farmTypeButtons.Count - 1;

                var currentFarmType = farmTypeButtons[selectedFarmIndex];
                Game1.whichFarm = Math.Clamp(selectedFarmIndex, 0, 7);
                __instance.InvokeOptionButtonClick(currentFarmType.name);
            }
        }

        if (___isStandaloneScreen)
        {
            ___farmnameBox?.Update();
            if (___okButton.containsPoint(x, y) && __instance.canLeaveMenu())
                Game1.playSound("smallSelect");
            if (___backButton.containsPoint(x, y))
                Game1.playSound("smallSelect");
        }

        return false;
    }

    // fix farm-type buttons not rendering correctly in single-player
    [HarmonyPrefix]
    [HarmonyPatch(typeof(MobileFarmChooser), nameof(MobileFarmChooser.draw))]
    private static void PrefixDraw(
        MobileFarmChooser __instance,
        Dictionary<int, ClickableComponent> ___farmTypeButtonLookup,
        bool ___isStandaloneScreen,
        CharacterCustomization.Source ___source,
        SpriteBatch b)
    {
        if (___source.HasFlag(CharacterCustomization.Source.HostNewFarm))
            return;

        if (Game1.whichModFarm?.Id != MeadowlandsFarmId)
        {
            Game1.whichFarm = selectedFarmIndex;
            ___farmTypeButtonLookup[7] = __instance.farmTypeButtons[selectedFarmIndex];
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(MobileFarmChooser), nameof(MobileFarmChooser.draw))]
    private static void PostfixDraw(
        MobileFarmChooser __instance,
        Dictionary<int, ClickableComponent> ___farmTypeButtonLookup,
        CharacterCustomization.Source ___source,
        SpriteBatch b)
    {
        if (___source.HasFlag(CharacterCustomization.Source.HostNewFarm))
            return;

        Game1.whichFarm = Math.Clamp(selectedFarmIndex, 0, 7);
        ___farmTypeButtonLookup[7] = __instance.farmTypeButtons[7];
    }
}
