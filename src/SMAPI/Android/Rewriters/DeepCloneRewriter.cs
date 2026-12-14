using System.Linq;
using System.Reflection;
using Force.DeepCloner;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace StardewModdingAPI.Android.Rewriters;

/// <summary>Redirects generic DeepClone calls to the library's own extension method.</summary>
internal static class DeepCloneRewriter
{
    private static readonly MethodInfo DeepCloneMethod = AccessTools.Method(typeof(DeepClonerExtensions), nameof(DeepClonerExtensions.DeepClone));

    /// <summary>Rewrite a generic <c>DeepClone</c> call to <see cref="DeepClonerExtensions.DeepClone{T}"/>.</summary>
    internal static bool RewriteDeepClone(TypeRewriteCallback callback, MethodReference method, ModuleDefinition module, ILProcessor il, Instruction instruction)
    {
        if (method is not GenericInstanceMethod generic || !method.Name.Contains("DeepClone"))
            return false;

        var importedMethod = module.ImportReference(DeepCloneMethod);
        var newMethod = new GenericInstanceMethod(importedMethod);
        newMethod.GenericArguments.Add(module.ImportReference(generic.GenericArguments[0]));

        instruction.Operand = newMethod;
        return true;
    }
}
