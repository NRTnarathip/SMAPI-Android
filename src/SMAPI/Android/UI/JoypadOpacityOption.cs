using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Android.Configuration;
using StardewModdingAPI.Android.Logging;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Mobile;

namespace StardewModdingAPI.Android.UI;

/// <summary>Adds a "Joypad Opacity" slider to the game's Adjust Joypad Controls page and applies it to the virtual joypad buttons.</summary>
/// <remarks>
/// The game draws the move joystick, A and B buttons with <see cref="VirtualJoypad.buttonAlpha"/> (0.4 by default) and
/// has no setting for it. This adds a second slider under the game's Button Diameter slider in the adjuster panel,
/// persisted in <c>.smapi/settings.json</c> as <see cref="AndroidSettings.JoypadOpacity"/>.
/// Patches are registered manually via <see cref="Initialize"/> (not attributes) so a missing game method only disables
/// the affected hook instead of failing Harmony's PatchAll and blocking SMAPI startup.
/// </remarks>
internal static class JoypadOpacityOption
{
    /*********
    ** Constants
    *********/
    /// <summary>A pseudo option ID for the Android-only slider, chosen far above the game's option IDs to avoid collisions if new options are added.</summary>
    private const int OptionId = 9997;

    /// <summary>The slider label.</summary>
    private const string Label = "Joypad Opacity";

    /// <summary>The game's original adjuster panel height (its <c>ADJUSTER_PANEL_HEIGHT</c> constant).</summary>
    private const int DefaultPanelHeight = 244;

    /// <summary>The height of an <see cref="OptionsSlider"/> draw (label + track + 80px arrows).</summary>
    private const int SliderHeight = 130;

    /// <summary>Vertical offset from the game's Button Diameter slider to our slider (slider height + 8px gap).</summary>
    private const int SliderOffsetY = SliderHeight + 8;

    /// <summary>Bottom padding below our slider inside the extended adjuster panel.</summary>
    private const int PanelBottomPadding = 12;


    /*********
    ** Fields
    *********/
    /// <summary>The slider added to the adjuster panel, created on first use.</summary>
    private static OptionsSlider? Slider;

    /// <summary>The cached persisted opacity (10-100) so the draw hook doesn't re-read the settings file every frame.</summary>
    private static int SavedOpacity = -1;

    /// <summary>The opacity (10-100) previewed while the Adjust Joypad Controls page is open, or -1 when closed.</summary>
    private static int SessionOpacity = -1;

    /// <summary>The opacity (10-100) to restore when the adjuster's Cancel button is pressed.</summary>
    private static int InitialOpacity = -1;

    /// <summary>Whether the adjuster page was open on the previous draw, to detect opening/closing.</summary>
    private static bool WasAdjusting;

    /// <summary>Whether the panel-height transpiler warning was already logged.</summary>
    private static bool PanelHeightWarned;


    /*********
    ** Public methods
    *********/
    /// <summary>Register the joypad opacity patches, skipping any target method the game doesn't have.</summary>
    /// <param name="harmony">The Harmony instance that owns SMAPI's Android patches.</param>
    internal static void Initialize(Harmony harmony)
    {
        try
        {
            MethodInfo? drawAdjusters = AccessTools.Method(typeof(VirtualJoypad), "drawAdjusters", [typeof(SpriteBatch)]);
            if (drawAdjusters == null)
            {
                AndroidLog.Write("JoypadOpacityOption: VirtualJoypad.drawAdjusters was not found; joypad opacity option disabled.");
                return;
            }

            // register the transpiler and postfix separately so a failed transpile still leaves the slider drawing
            TryPatch(harmony, drawAdjusters, transpiler: nameof(DrawAdjustersTranspiler));
            TryPatch(harmony, drawAdjusters, postfix: nameof(DrawAdjustersPostfix));
            PatchByName(harmony, typeof(VirtualJoypad), nameof(VirtualJoypad.draw), [typeof(SpriteBatch)], prefix: nameof(DrawPrefix));
            PatchByName(harmony, typeof(VirtualJoypad), nameof(VirtualJoypad.receiveLeftClick), [typeof(int), typeof(int), typeof(bool)], prefix: nameof(ReceiveLeftClickPrefix));
            PatchByName(harmony, typeof(VirtualJoypad), nameof(VirtualJoypad.update), [typeof(GameTime)], postfix: nameof(UpdatePostfix));
            PatchByName(harmony, typeof(VirtualJoypad), nameof(VirtualJoypad.releaseLeftClick), [typeof(int), typeof(int)], postfix: nameof(ReleaseLeftClickPostfix));
            PatchByName(harmony, typeof(Options), nameof(Options.changeSliderOption), [typeof(int), typeof(int)], prefix: nameof(ChangeSliderOptionPrefix));
            PatchByName(harmony, typeof(VirtualJoypad), nameof(VirtualJoypad.OnClickSetToDefaults), Type.EmptyTypes, postfix: nameof(OnClickSetToDefaultsPostfix));
            PatchByName(harmony, typeof(VirtualJoypad), "RevertSizeAndPositions", Type.EmptyTypes, postfix: nameof(RevertSizeAndPositionsPostfix));
        }
        catch (Exception ex)
        {
            AndroidLog.Write($"JoypadOpacityOption.Initialize failed; joypad opacity option disabled: {ex}");
        }
    }


    /*********
    ** Private methods
    *********/
    /// <summary>Patch a method on a game type by name and signature, skipping it if the method is missing.</summary>
    private static void PatchByName(Harmony harmony, Type type, string methodName, Type[] parameters, string? prefix = null, string? postfix = null, string? transpiler = null)
    {
        MethodInfo? target;
        try
        {
            target = AccessTools.Method(type, methodName, parameters);
        }
        catch (Exception ex)
        {
            AndroidLog.Write($"JoypadOpacityOption: failed to resolve {type.Name}.{methodName}: {ex}");
            return;
        }

        if (target == null)
        {
            AndroidLog.Write($"JoypadOpacityOption: {type.Name}.{methodName} was not found; skipping its patch.");
            return;
        }

        TryPatch(harmony, target, prefix, postfix, transpiler);
    }

    /// <summary>Apply a patch, logging failures instead of aborting startup.</summary>
    private static void TryPatch(Harmony harmony, MethodInfo target, string? prefix = null, string? postfix = null, string? transpiler = null)
    {
        try
        {
            harmony.Patch(
                original: target,
                prefix: prefix != null ? new HarmonyMethod(typeof(JoypadOpacityOption), prefix) : null,
                postfix: postfix != null ? new HarmonyMethod(typeof(JoypadOpacityOption), postfix) : null,
                transpiler: transpiler != null ? new HarmonyMethod(typeof(JoypadOpacityOption), transpiler) : null
            );
        }
        catch (Exception ex)
        {
            AndroidLog.Write($"JoypadOpacityOption: failed to patch {target.DeclaringType?.Name}.{target.Name}: {ex}");
        }
    }

    /// <summary>Apply the configured opacity to the joypad buttons each time the game draws them.</summary>
    /// <param name="__instance">The virtual joypad being drawn.</param>
    private static void DrawPrefix(VirtualJoypad __instance)
    {
        if (__instance.adjustmentMode)
        {
            if (!WasAdjusting)
            {
                InitialOpacity = GetSavedOpacity();
                SessionOpacity = InitialOpacity;
                if (Slider != null)
                    Slider.value = InitialOpacity;
            }

            int opacity = SessionOpacity >= 0 ? SessionOpacity : InitialOpacity;
            __instance.buttonAlpha = opacity / 100f;
            WasAdjusting = true;
        }
        else
        {
            WasAdjusting = false;
            SessionOpacity = -1;
            __instance.buttonAlpha = GetSavedOpacity() / 100f;
        }
    }

    /// <summary>Replace the adjuster panel's fixed height with one tall enough for the extra slider.</summary>
    /// <param name="instructions">The original method instructions.</param>
    private static IEnumerable<CodeInstruction> DrawAdjustersTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo? getPanelHeight = AccessTools.Method(typeof(JoypadOpacityOption), nameof(GetPanelHeight));
        if (getPanelHeight == null)
        {
            foreach (CodeInstruction instruction in instructions)
                yield return instruction;
            yield break;
        }

        bool replaced = false;
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.opcode == OpCodes.Ldc_I4 && instruction.operand is int value && value == DefaultPanelHeight)
            {
                yield return new CodeInstruction(OpCodes.Call, getPanelHeight) { labels = instruction.labels };
                replaced = true;
            }
            else
            {
                yield return instruction;
            }
        }

        if (!replaced && !PanelHeightWarned)
        {
            PanelHeightWarned = true;
            AndroidLog.Write($"JoypadOpacityOption: drawAdjusters panel-height constant ({DefaultPanelHeight}) not found; the opacity slider may be clipped.");
        }
    }

    /// <summary>Draw our opacity slider below the game's Button Diameter slider.</summary>
    /// <param name="__instance">The virtual joypad being drawn.</param>
    /// <param name="b">The sprite batch used for the joypad render step.</param>
    private static void DrawAdjustersPostfix(VirtualJoypad __instance, SpriteBatch b)
    {
        if (!__instance.adjustmentMode)
            return;

        try
        {
            OptionsSlider? slider = EnsureSlider(__instance);
            if (slider == null)
                return;

            UpdateSliderBounds(__instance, slider);
            slider.draw(b, 0, 0);
        }
        catch (Exception ex)
        {
            AndroidLog.Write($"JoypadOpacityOption.DrawAdjustersPostfix failed: {ex}");
        }
    }

    /// <summary>Handle clicks on our slider before the game's own adjuster click handling.</summary>
    /// <param name="__instance">The virtual joypad receiving the click.</param>
    /// <param name="x">The clicked x coordinate.</param>
    /// <param name="y">The clicked y coordinate.</param>
    /// <returns>Returns false to skip the game's click handling when our slider was clicked.</returns>
    private static bool ReceiveLeftClickPrefix(VirtualJoypad __instance, int x, int y)
    {
        if (!__instance.adjustmentMode)
            return true;

        try
        {
            OptionsSlider? slider = EnsureSlider(__instance);
            if (slider == null)
                return true;

            UpdateSliderBounds(__instance, slider);
            if (!slider.bounds.Contains(x, y))
                return true;

            Toolbar.toolbarPressed = true;
            slider.receiveLeftClick(x, y);
            return false;
        }
        catch (Exception ex)
        {
            AndroidLog.Write($"JoypadOpacityOption.ReceiveLeftClickPrefix failed: {ex}");
            return true;
        }
    }

    /// <summary>Drag our slider while the pointer is held down.</summary>
    /// <param name="__instance">The virtual joypad being updated.</param>
    private static void UpdatePostfix(VirtualJoypad __instance)
    {
        if (!__instance.adjustmentMode || Slider == null || !Slider.isSliding)
            return;

        try
        {
            int mouseX = Game1.getMouseX(ui_scale: true);
            int mouseY = Game1.getMouseY(ui_scale: true);
            Slider.leftClickHeld(mouseX, mouseY);
        }
        catch (Exception ex)
        {
            AndroidLog.Write($"JoypadOpacityOption.UpdatePostfix failed: {ex}");
        }
    }

    /// <summary>Release our slider and persist the chosen opacity.</summary>
    /// <param name="__instance">The virtual joypad receiving the release.</param>
    /// <param name="x">The released x coordinate.</param>
    /// <param name="y">The released y coordinate.</param>
    private static void ReleaseLeftClickPostfix(VirtualJoypad __instance, int x, int y)
    {
        if (!__instance.adjustmentMode || Slider == null)
            return;

        try
        {
            Slider.releaseLeftClick(x, y);
            if (Slider.value != GetSavedOpacity())
                PersistOpacity(Slider.value);
        }
        catch (Exception ex)
        {
            AndroidLog.Write($"JoypadOpacityOption.ReleaseLeftClickPostfix failed: {ex}");
        }
    }

    /// <summary>Intercept the slider's value changes so the joypad previews them live instead of using the game's option table.</summary>
    /// <param name="which">The option ID being changed.</param>
    /// <param name="value">The new slider value.</param>
    /// <returns>Returns false to skip the game's own slider handling for our pseudo option.</returns>
    private static bool ChangeSliderOptionPrefix(int which, int value)
    {
        if (which != OptionId)
            return true;

        SessionOpacity = ClampOpacity(value);
        return false;
    }

    /// <summary>Reset the opacity when the adjuster's Default button is pressed.</summary>
    /// <param name="__instance">The virtual joypad being adjusted.</param>
    private static void OnClickSetToDefaultsPostfix(VirtualJoypad __instance)
    {
        if (!__instance.adjustmentMode)
            return;

        SessionOpacity = AndroidSettingsDefaults.JoypadOpacity;
        if (Slider != null)
            Slider.value = SessionOpacity;
    }

    /// <summary>Restore the previous opacity when the adjuster's Cancel button is pressed.</summary>
    private static void RevertSizeAndPositionsPostfix()
    {
        if (SessionOpacity < 0)
            return;

        int restore = InitialOpacity >= 0 ? InitialOpacity : GetSavedOpacity();
        SessionOpacity = restore;
        if (Slider != null)
            Slider.value = restore;
        if (GetSavedOpacity() != restore)
            PersistOpacity(restore);
    }

    /// <summary>Get the extended adjuster panel height.</summary>
    private static int GetPanelHeight()
    {
        int sliderY = Game1.virtualJoypad?.sizeSlider?.bounds.Y ?? 98;
        return sliderY + SliderOffsetY + SliderHeight + PanelBottomPadding;
    }

    /// <summary>Create the opacity slider on first use.</summary>
    /// <param name="joypad">The virtual joypad whose adjuster page is open.</param>
    private static OptionsSlider? EnsureSlider(VirtualJoypad joypad)
    {
        if (Slider != null)
            return Slider;

        int x = Game1.xEdge + 20;
        int y = (joypad.sizeSlider?.bounds.Y ?? 98) + SliderOffsetY;
        Slider = new OptionsSlider(Label, OptionId, x, y);
        Slider.sliderMinValue = AndroidSettingsDefaults.JoypadOpacityMin;
        Slider.sliderMaxValue = AndroidSettingsDefaults.JoypadOpacityMax;
        Slider.value = SessionOpacity >= 0 ? ClampOpacity(SessionOpacity) : GetSavedOpacity();
        return Slider;
    }

    /// <summary>Match the game's layout for the Button Diameter slider.</summary>
    /// <param name="joypad">The virtual joypad whose adjuster page is open.</param>
    /// <param name="slider">Our opacity slider.</param>
    private static void UpdateSliderBounds(VirtualJoypad joypad, OptionsSlider slider)
    {
        slider.bounds.X = Game1.xEdge + 20;
        slider.bounds.Y = (joypad.sizeSlider?.bounds.Y ?? 98) + SliderOffsetY;
        slider.bounds.Width = joypad.screenWidth - (2 * Game1.xEdge) - 164;
    }

    /// <summary>Get the saved opacity, clamped to the valid range.</summary>
    private static int GetSavedOpacity()
    {
        if (SavedOpacity < 0)
            SavedOpacity = ClampOpacity(AndroidSettings.Current.JoypadOpacity);
        return SavedOpacity;
    }

    /// <summary>Update and save the opacity.</summary>
    /// <param name="value">The opacity percentage to save.</param>
    private static void PersistOpacity(int value)
    {
        value = ClampOpacity(value);
        SavedOpacity = value;
        AndroidSettings.Update(settings => settings.JoypadOpacity = value);
    }

    /// <summary>Clamp an opacity percentage to the slider range.</summary>
    /// <param name="value">The value to clamp.</param>
    private static int ClampOpacity(int value)
    {
        return Math.Clamp(value, AndroidSettingsDefaults.JoypadOpacityMin, AndroidSettingsDefaults.JoypadOpacityMax);
    }
}
