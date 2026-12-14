using Mono.Cecil;
using Mono.Cecil.Cil;

namespace StardewModdingAPI.Android.Rewriters;

/// <summary>Removes <see cref="Microsoft.Xna.Framework.GameWindow"/> keyboard event subscriptions, which don't exist on Android.</summary>
internal static class GameWindowRewriter
{
    private const string AddKeyDownFullName = "System.Void Microsoft.Xna.Framework.GameWindow::add_KeyDown(System.EventHandler`1<Microsoft.Xna.Framework.InputKeyEventArgs>)";
    private const string RemoveKeyDownFullName = "System.Void Microsoft.Xna.Framework.GameWindow::remove_KeyDown(System.EventHandler`1<Microsoft.Xna.Framework.InputKeyEventArgs>)";

    /// <summary>Turn key-down add/remove calls into no-ops.</summary>
    internal static bool RewriteKeyDownEvents(TypeRewriteCallback callback, MethodReference method, ModuleDefinition module, ILProcessor il, Instruction instruction)
    {
        if (method.FullName != AddKeyDownFullName && method.FullName != RemoveKeyDownFullName)
            return false;

        instruction.OpCode = OpCodes.Nop;
        instruction.Operand = null;
        return true;
    }
}
