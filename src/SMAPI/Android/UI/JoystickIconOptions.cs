using System;
using System.Collections.Generic;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Android.Configuration;
using StardewModdingAPI.Android.Logging;
using StardewValley;
using StardewValley.Menus;

namespace StardewModdingAPI.Android.UI;

/// <summary>Adds the virtual joypad icon-style dropdown to the mobile options page.</summary>
[HarmonyPatch]
internal static class JoystickIconOptions
{
    /*********
    ** Constants
    *********/
    /// <summary>A pseudo option ID for the Android-only dropdown (unused by the game's option IDs).</summary>
    private const int OptionId = 152;

    /// <summary>The option ID of the game's "Show controls toggle button" checkbox.</summary>
    private const int ShowControlsToggleOptionId = 140;

    /// <summary>The dropdown label.</summary>
    private const string Label = "Joystick texture style";

    private static readonly AccessTools.FieldRef<OptionsPage, List<OptionsElement>> OptionsField = AccessTools.FieldRefAccess<OptionsPage, List<OptionsElement>>("options");
    private static readonly AccessTools.FieldRef<OptionsPage, MobileScrollbox> ScrollAreaField = AccessTools.FieldRefAccess<OptionsPage, MobileScrollbox>("scrollArea");


    /*********
    ** Private methods
    *********/
    /// <summary>Insert the joystick icon-style dropdown above the "Show controls toggle button" checkbox.</summary>
    /// <param name="__instance">The options page being constructed.</param>
    /// <param name="width">The options page width.</param>
    [HarmonyPostfix]
    [HarmonyPatch(typeof(OptionsPage), MethodType.Constructor,
    [
        typeof(int), typeof(int), typeof(int), typeof(int),
        typeof(float), typeof(float)
    ])]
    private static void AddDropdownPostfix(OptionsPage __instance, int width)
    {
        try
        {
            List<OptionsElement> options = OptionsField(__instance);
            int insertIndex = options.FindIndex(element => element is OptionsCheckbox checkbox && checkbox.whichOption == ShowControlsToggleOptionId);
            if (insertIndex < 0)
                return;

            var label = new OptionsElement(Label);
            var dropdown = new JoystickStyleDropDown(Label, OptionId);
            dropdown.bounds.Width = (int)((width - 92) * 0.75f);
            foreach (JoystickStyleItem style in JoystickStyles.All)
            {
                dropdown.dropDownOptions.Add(style.StyleKey);
                dropdown.dropDownDisplayOptions.Add(style.StyleLabel);
            }

            string currentStyle = JoystickStyles.Normalize(AndroidSettings.Current.JoystickTextureStyle);
            dropdown.selectedOption = Math.Max(0, dropdown.dropDownOptions.IndexOf(currentStyle));
            dropdown.RecalculateBounds();

            options.Insert(insertIndex, dropdown);
            options.Insert(insertIndex, label);

            // the scroll area was sized from the options list in the constructor, so account for the new rows
            MobileScrollbox scrollArea = ScrollAreaField(__instance);
            scrollArea.setMaxYOffset(scrollArea.getMaxYOffset() + ((dropdown.ItemHeight + 20) * 2));
        }
        catch (Exception ex)
        {
            AndroidLog.Write($"JoystickIconOptions.AddDropdownPostfix failed: {ex}");
        }
    }

    /// <summary>Draw the opened dropdown list on top of the other options.</summary>
    /// <param name="__instance">The options page being drawn.</param>
    /// <param name="b">The sprite batch used to draw the options page.</param>
    [HarmonyPostfix]
    [HarmonyPatch(typeof(OptionsPage), nameof(OptionsPage.draw))]
    private static void DrawPostfix(OptionsPage __instance, SpriteBatch b)
    {
        try
        {
            foreach (OptionsElement element in OptionsField(__instance))
            {
                if (element is JoystickStyleDropDown { dropDownOpen: true } dropdown)
                {
                    dropdown.DrawOpenList(b);
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            AndroidLog.Write($"JoystickIconOptions.DrawPostfix failed: {ex}");
        }
    }

    /// <summary>Apply and save the selected joypad icon style when the dropdown changes.</summary>
    /// <param name="which">The option ID being changed.</param>
    /// <param name="value">The selected dropdown option value.</param>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Options), nameof(Options.changeDropDownOption))]
    private static void ChangeDropDownOptionPrefix(int which, string value)
    {
        if (which != OptionId)
            return;

        string style = JoystickStyles.Normalize(value);
        VirtualJoypadIcons.ApplyStyle(style);
        AndroidSettings.Update(settings => settings.JoystickTextureStyle = style);
    }


    /*********
    ** Private types
    *********/
    /// <summary>An <see cref="OptionsDropDown"/> that opens upward when the list would run off the bottom of the screen.</summary>
    private sealed class JoystickStyleDropDown : OptionsDropDown
    {
        public JoystickStyleDropDown(string label, int whichOption)
            : base(label, whichOption) { }

        /// <summary>Get the bounds of the opened option list.</summary>
        private Rectangle GetListBounds()
        {
            int listHeight = this.bounds.Height * Math.Max(1, this.dropDownOptions.Count);
            int listY = this.bounds.Y;
            if (listY + listHeight > Game1.uiViewport.Height)
                listY = Math.Max(0, this.bounds.Bottom - listHeight);
            return new Rectangle(this.bounds.X, listY, this.bounds.Width, listHeight);
        }

        /// <summary>Open the list, or select an option when the list is open.</summary>
        public override void receiveLeftClick(int x, int y)
        {
            if (this.dropDownOpen)
            {
                Rectangle listBounds = this.GetListBounds();
                this.dropDownOpen = false;
                if (listBounds.Contains(x, y))
                {
                    this.selectedOption = Math.Clamp((y - listBounds.Y) / this.bounds.Height, 0, this.dropDownOptions.Count - 1);
                    Game1.options.changeDropDownOption(this.whichOption, this.dropDownOptions[this.selectedOption]);
                }
                OptionsDropDown.selected = null;
            }
            else if (this.bounds.Contains(x, y))
            {
                this.dropDownOpen = true;
                Game1.playSound("shwip");
                OptionsDropDown.selected = this;
            }
        }

        /// <summary>Draw the closed dropdown box (the open list is drawn on top by <see cref="DrawPostfix"/>).</summary>
        public override void draw(SpriteBatch b, int slotX, int slotY)
        {
            this.recentSlotY = slotY;
            if (this.dropDownOpen)
                return;

            float alpha = this.greyedOut ? 0.33f : 1f;
            IClickableMenu.drawTextureBox(b, Game1.mouseCursors, dropDownBGSource, slotX + this.bounds.X, slotY + this.bounds.Y, this.bounds.Width - 44, this.bounds.Height, Color.White * alpha, 4f, drawShadow: false);
            string text = this.selectedOption >= 0 && this.selectedOption < this.dropDownDisplayOptions.Count
                ? this.dropDownDisplayOptions[this.selectedOption]
                : "";
            b.DrawString(Game1.smallFont, text, new Vector2(slotX + this.bounds.X + 8, slotY + this.bounds.Y + (Game1.options.bigFonts ? 4 : 12)), Game1.textColor * alpha, 0f, Vector2.Zero, 1f, SpriteEffects.None, 0.88f);
            b.Draw(Game1.mouseCursors, new Vector2(slotX + this.bounds.X + this.bounds.Width - 48, slotY + this.bounds.Y), dropDownButtonSource, Color.White * alpha, 0f, Vector2.Zero, 4f, SpriteEffects.None, 0.88f);
        }

        /// <summary>Draw the opened option list.</summary>
        public void DrawOpenList(SpriteBatch b)
        {
            float alpha = this.greyedOut ? 0.33f : 1f;
            Rectangle list = this.GetListBounds();

            IClickableMenu.drawTextureBox(b, Game1.mouseCursors, dropDownBGSource, list.X, list.Y, list.Width - 44, list.Height, Color.White * alpha, 4f, drawShadow: false);
            for (int i = 0; i < this.dropDownDisplayOptions.Count; i++)
            {
                int rowY = list.Y + (i * this.bounds.Height);
                if (i == this.selectedOption)
                    b.Draw(Game1.staminaRect, new Rectangle(list.X + 4, rowY + 4, list.Width - 52, this.bounds.Height - 8), new Rectangle(0, 0, 1, 1), Color.Wheat, 0f, Vector2.Zero, SpriteEffects.None, 0.975f);
                b.DrawString(Game1.smallFont, this.dropDownDisplayOptions[i], new Vector2(list.X + 8, rowY + (Game1.options.bigFonts ? 4 : 12)), Game1.textColor * alpha, 0f, Vector2.Zero, 1f, SpriteEffects.None, 0.98f);
            }
            // keep the drop-down arrow on the top row of the list, matching the game's own dropdown draw order
            b.Draw(Game1.mouseCursors, new Vector2(this.bounds.X + this.bounds.Width - 48, list.Y), dropDownButtonSource, Color.Wheat * alpha, 0f, Vector2.Zero, 4f, SpriteEffects.None, 0.981f);
        }
    }
}
