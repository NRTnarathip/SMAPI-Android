using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;
using StardewModdingAPI.Framework;
using StardewModdingAPI.Framework.ModLoading.Framework;
using StardewModdingAPI.Framework.ModLoading.Rewriters;
using StardewModdingAPI.Internal;

namespace StardewModdingAPI.Android.Rewriters;

/// <summary>An IL rewrite keyed by the declaring type's full name.</summary>
public sealed class TypeRewriteCallback
{
    /// <summary>The callback that decides whether and how to rewrite a call.</summary>
    public delegate bool CallbackDelegate(
        TypeRewriteCallback callback,
        MethodReference method,
        ModuleDefinition module,
        ILProcessor il,
        Instruction instruction);

    public TypeRewriteCallback(string typeFullName, CallbackDelegate callback)
    {
        this.TypeFullName = typeFullName;
        this.Callback = callback;
    }

    /// <summary>The declaring type's full name.</summary>
    public string TypeFullName { get; }

    /// <summary>The rewrite callback.</summary>
    public CallbackDelegate Callback { get; }
}

/// <summary>Rewrites calls to instance methods into calls to static compatibility methods.</summary>
internal class MethodToStaticRewriter : BaseInstructionHandler
{
    /// <summary>Selects a method from a type's method list.</summary>
    public delegate bool SelectMethodCallback(MethodInfo method);

    /// <summary>Adjusts a mapping after both methods are found.</summary>
    public delegate void MethodMappingEditor(MethodMapping mapping);

    /// <summary>One source-to-replacement method mapping.</summary>
    public sealed class MethodMapping
    {
        public MethodMapping(MethodInfo sourceMethod, MethodInfo replacementMethod)
        {
            this.SourceMethod = sourceMethod;
            this.ReplacementMethod = replacementMethod;
            this.SourceFullName = GetMethodFullName(sourceMethod);
            this.ReplacementFullName = GetMethodFullName(replacementMethod);
        }

        /// <summary>The instance method being replaced.</summary>
        public MethodInfo SourceMethod { get; }

        /// <summary>The static method that replaces it.</summary>
        public MethodInfo ReplacementMethod { get; }

        /// <summary>The source method's Cecil full name.</summary>
        public string SourceFullName;

        /// <summary>The replacement method's Cecil full name.</summary>
        public string ReplacementFullName;

        /// <summary>Add an extra parameter type to the source method signature.</summary>
        public void AddParameterToSource(Type parameterType)
        {
            bool hasNoParameters = this.SourceFullName[this.SourceFullName.Length - 2] == '(';
            this.SourceFullName = this.SourceFullName.Replace(
                ")",
                hasNoParameters ? $"{parameterType.FullName})" : $",{parameterType.FullName})"
            );
        }
    }

    /// <summary>Mappings keyed by the source method's full name.</summary>
    public readonly Dictionary<string, MethodMapping> MethodMappings = new();

    /// <summary>Type-level rewrite callbacks keyed by declaring type full name.</summary>
    public readonly Dictionary<string, TypeRewriteCallback> TypeCallbacks = new();

    /// <summary>Mappings keyed by the original method full name.</summary>
    private readonly Dictionary<string, MethodInfo> methodsByFullName = new();

    public MethodToStaticRewriter()
        : base("Rewrite map method to static method") { }

    /// <summary>Get the Cecil-style full name of a method.</summary>
    public static string GetMethodFullName(MethodInfo method)
    {
        string returnFullName = RewriteHelper.GetFullCecilName(method.ReturnType);
        string parameters = string.Join(",", method.GetParameters().Select(p => RewriteHelper.GetFullCecilName(p.ParameterType)));
        return $"{returnFullName} {method.DeclaringType}::{method.Name}({parameters})";
    }

    /// <summary>Find the first method matching the selector.</summary>
    public MethodInfo? FindMethod(Type type, SelectMethodCallback selector)
    {
        return type.GetMethods().FirstOrDefault(method => selector(method));
    }

    /// <summary>Map an instance method to a static replacement.</summary>
    public MethodToStaticRewriter MapMethod(
        Type sourceType,
        SelectMethodCallback sourceSelector,
        Type replacementType,
        SelectMethodCallback replacementSelector,
        MethodMappingEditor? postEdit = null)
    {
        var sourceMethod = this.FindMethod(sourceType, sourceSelector);
        if (sourceMethod == null)
        {
            Console.WriteLine("Error not found src method in type: " + sourceType);
            return this;
        }

        var replacementMethod = this.FindMethod(replacementType, replacementSelector);
        if (replacementMethod == null)
        {
            Console.WriteLine("Error not found new method in type: " + replacementType);
            return this;
        }

        var mapping = new MethodMapping(sourceMethod, replacementMethod);
        postEdit?.Invoke(mapping);

        // the mapping must be keyed after post-edits finish changing the source signature
        this.MethodMappings.TryAdd(mapping.SourceFullName, mapping);
        return this;
    }

    /// <summary>Map an original method full name to a replacement method.</summary>
    public MethodToStaticRewriter MapMethodByFullName(string originalMethodFullName, MethodInfo replacementMethod)
    {
        this.methodsByFullName[originalMethodFullName] = replacementMethod;
        return this;
    }

    /// <summary>Map every call to methods on a type through a callback.</summary>
    public MethodToStaticRewriter MapType(string typeFullName, TypeRewriteCallback.CallbackDelegate callback)
    {
        this.TypeCallbacks.TryAdd(typeFullName, new TypeRewriteCallback(typeFullName, callback));
        return this;
    }

    /// <inheritdoc />
    public override bool Handle(ModuleDefinition module, ILProcessor il, Instruction instruction)
    {
        var method = RewriteHelper.AsMethodReference(instruction);
        if (method == null)
            return false;

        string methodFullName = method.FullName;
        try
        {
            if (this.TypeCallbacks.TryGetValue(method.DeclaringType.FullName, out var typeCallback))
            {
                bool rewritten = typeCallback.Callback(typeCallback, method, module, il, instruction);
                if (rewritten)
                {
                    this.Phrases.Add($"Replace Method: {methodFullName}");
                    return this.MarkRewritten();
                }
            }

            if (this.MethodMappings.TryGetValue(methodFullName, out var mapping))
            {
                instruction.Operand = module.ImportReference(mapping.ReplacementMethod);
                this.Phrases.Add($"Replace Method: {methodFullName}");
                return this.MarkRewritten();
            }

            if (this.methodsByFullName.TryGetValue(methodFullName, out var replacement))
            {
                instruction.Operand = module.ImportReference(replacement);
                this.Phrases.Add($"Replace Method: {methodFullName}");
                return this.MarkRewritten();
            }
        }
        catch (Exception ex)
        {
            SCore.Instance.SMAPIMonitor.Log(ex.GetLogSummary(), LogLevel.Error);
        }

        return false;
    }
}
