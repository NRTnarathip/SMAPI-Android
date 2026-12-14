using Mono.Cecil;
using Mono.Cecil.Cil;

namespace StardewModdingAPI.Android.Rewriters;

/// <summary>Removes <c>StardewValley.KeyboardInput</c> key-down subscriptions, which don't exist on Android.</summary>
internal static class KeyboardInputRewriter
{
    /// <summary>Turn key-down add/remove calls into no-ops.</summary>
    internal static bool RewriteKeyDownEvents(TypeRewriteCallback callback, MethodReference method, ModuleDefinition module, ILProcessor il, Instruction instruction)
    {
        if (!method.FullName.Contains("remove_KeyDown") && !method.FullName.Contains("add_KeyDown"))
            return false;

        instruction.OpCode = OpCodes.Nop;
        instruction.Operand = null;
        return true;
    }
}

/// <summary>Stand-in for the missing <c>StardewValley.KeyEventHandler</c> constructor.</summary>
internal static class KeyEventHandlerStub
{
    /// <summary>No-op replacement for the missing constructor.</summary>
    public static void ConstructorStub(object sender, int ptr)
    {
        // Intentionally empty: the game's key event handler type is missing on Android.
    }
}
