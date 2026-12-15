using System.Collections.Generic;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;
using StardewModdingAPI.Android.Input;

namespace StardewModdingAPI.Android.ModFixes;

/// <summary>Restores the <c>StardewModdingAPI.Mobile</c> console and input helpers that Virtual Keyboard 2.0.3 and earlier still call.</summary>
/// <remarks>
/// The <c>Mobile*Tool</c> types were renamed when the mobile runtime moved into <see cref="StardewModdingAPI.Android"/>.
/// Their references no longer resolve, so SMAPI would flag the mod as broken code and skip it. Map them onto the
/// current input bridges before the compatibility checks run. Virtual Keyboard versions after 2.0.3 call the
/// <c>Android.Input</c> bridges (or reflection) instead, so these references only exist in older assemblies.
/// </remarks>
internal static class VirtualKeyboardFix
{
    /// <summary>The mod's assembly file name.</summary>
    private const string AssemblyFileName = "VirtualKeyboard.dll";

    /// <summary>The removed members mapped to their current replacement.</summary>
    private static readonly Dictionary<string, MethodInfo> MemberMap = new()
    {
        // MobileConsoleTool.WriteLine() / MobileCommandTool.SendCommand() fed the mobile console
        ["StardewModdingAPI.Mobile.MobileConsoleTool::WriteLine"] = typeof(ConsoleCommandBridge).GetMethod(nameof(ConsoleCommandBridge.Send), [typeof(string)])!,
        ["StardewModdingAPI.Mobile.MobileConsoleTool::ReadLine"] = typeof(ConsoleCommandQueue).GetMethod(nameof(ConsoleCommandQueue.TakeNext), [])!,
        ["StardewModdingAPI.Mobile.MobileCommandTool::SendCommand"] = typeof(ConsoleCommandBridge).GetMethod(nameof(ConsoleCommandBridge.Send), [typeof(string)])!,

        // MobileInputTool.OverrideButton() pressed virtual keys
        ["StardewModdingAPI.Mobile.MobileInputTool::OverrideButton"] = typeof(VirtualInputBridge).GetMethod(nameof(VirtualInputBridge.OverrideButton), [typeof(SButton), typeof(bool)])!
    };

    /// <summary>Register the fix for the Virtual Keyboard assembly.</summary>
    internal static void Initialize(ModFixRegistry registry)
    {
        registry.RegisterPreRewriter(AssemblyFileName, Rewrite);
    }

    /// <summary>Rewrite references to the removed mobile helpers.</summary>
    /// <param name="assembly">The mod assembly to rewrite.</param>
    /// <returns>Whether any reference was rewritten.</returns>
    private static bool Rewrite(AssemblyDefinition assembly)
    {
        bool rewritten = false;

        foreach (ModuleDefinition module in assembly.Modules)
        {
            foreach (TypeDefinition type in module.GetTypes())
            {
                foreach (MethodDefinition method in type.Methods)
                {
                    if (!method.HasBody)
                        continue;

                    foreach (Instruction instruction in method.Body.Instructions)
                    {
                        if (instruction.Operand is not MethodReference reference)
                            continue;

                        string key = $"{reference.DeclaringType.FullName}::{reference.Name}";
                        if (!MemberMap.TryGetValue(key, out MethodInfo? replacement))
                            continue;

                        instruction.Operand = module.ImportReference(replacement);
                        rewritten = true;
                    }
                }
            }
        }

        return rewritten;
    }
}
