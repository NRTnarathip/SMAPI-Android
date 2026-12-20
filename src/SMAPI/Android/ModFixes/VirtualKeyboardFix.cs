using System.Collections.Generic;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;
using StardewModdingAPI.Android.Input;
using StardewModdingAPI.Framework;

namespace StardewModdingAPI.Android.ModFixes;

/// <summary>Fixes Virtual Keyboard 2.0.3 and earlier so it loads on Android and respects the <c>SkipIntro</c> setting.</summary>
/// <remarks>
/// The <c>Mobile*Tool</c> types were renamed when the mobile runtime moved into <see cref="StardewModdingAPI.Android"/>.
/// Their references no longer resolve, so SMAPI would flag the mod as broken code and skip it. Map them onto the
/// current input bridges before the compatibility checks run. These builds also call <c>TitleMenu.skipToTitleButtons()</c>
/// on every title frame, which ignores the <c>SkipIntro</c> setting in <c>.smapi/settings.json</c>; that call is dropped so
/// SMAPI's title overlay decides whether to skip the intro. This fix is only applied to Virtual Keyboard 2.0.3 and
/// earlier; later versions call the <c>Android.Input</c> bridges (or reflection) directly, so they must be loaded as-is.
/// </remarks>
internal static class VirtualKeyboardFix
{
    /// <summary>The mod's assembly file name.</summary>
    private const string AssemblyFileName = "VirtualKeyboard.dll";

    /// <summary>The newest mod version that still uses the removed <c>Mobile*Tool</c> API.</summary>
    private static readonly ISemanticVersion MaxFixedVersion = new SemanticVersion(2, 0, 3);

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

    /// <summary>Rewrite references to the removed mobile helpers for supported mod versions.</summary>
    /// <param name="assembly">The mod assembly to rewrite.</param>
    /// <param name="mod">The mod metadata, including its manifest version.</param>
    /// <returns>Whether any reference was rewritten.</returns>
    private static bool Rewrite(AssemblyDefinition assembly, IModMetadata mod)
    {
        ISemanticVersion? version = mod.Manifest?.Version;
        if (version == null || version.IsNewerThan(MaxFixedVersion))
            return false;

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

                        // Android: remove the mod's hardcoded intro skip so the SkipIntro setting controls it
                        if (reference.DeclaringType.FullName == "StardewValley.Menus.TitleMenu"
                            && reference.Name == "skipToTitleButtons"
                            && reference.HasThis
                            && reference.Parameters.Count == 0)
                        {
                            instruction.OpCode = OpCodes.Pop;
                            instruction.Operand = null;
                            rewritten = true;
                            continue;
                        }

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
