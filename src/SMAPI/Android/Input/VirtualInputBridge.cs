using StardewModdingAPI.Framework.Input;
using StardewValley;

namespace StardewModdingAPI.Android.Input;

/// <summary>Entry point used by the mod-provided virtual keyboard to drive game input.</summary>
public static class VirtualInputBridge
{
    /// <summary>Override a button's pressed state for the current frame.</summary>
    /// <param name="button">The button to override.</param>
    /// <param name="isDown">Whether to mark the button pressed.</param>
    public static void OverrideButton(SButton button, bool isDown)
    {
        var input = Game1.input as SInputState;
        input!.OverrideButton(button, isDown);
    }
}
