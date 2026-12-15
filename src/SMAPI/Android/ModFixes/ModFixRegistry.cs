using System;
using System.Collections.Generic;
using System.Reflection;
using Mono.Cecil;
using StardewModdingAPI.Framework;
using StardewModdingAPI.Framework.ModLoading;
using StardewModdingAPI.Internal;

namespace StardewModdingAPI.Android.ModFixes;

/// <summary>Registers per-mod fixes and applies them when a mod assembly loads or is rewritten.</summary>
internal sealed class ModFixRegistry
{
    /// <summary>Invoked after a mod's entry method completes.</summary>
    internal delegate void PostEntryDelegate(IMod mod);

    private sealed class AssemblyLoadCallbacks
    {
        private readonly List<Action<Assembly>> callbacks = new();

        public void Add(Action<Assembly> callback)
        {
            this.callbacks.Add(callback);
        }

        public void InvokeAll(Assembly assembly)
        {
            foreach (var callback in this.callbacks)
                callback(assembly);
        }
    }

    private readonly Dictionary<string, AssemblyLoadCallbacks> assemblyLoadCallbacks = new();
    private readonly Dictionary<string, Func<AssemblyDefinition, IModMetadata, bool>> assemblyPreRewriters = new();
    private readonly Dictionary<string, Action<AssemblyDefinition>> assemblyRewriteCallbacks = new();
    private readonly Dictionary<string, PostEntryDelegate> postEntryCallbacks = new();

    /// <summary>The current registry.</summary>
    public static ModFixRegistry Instance { get; private set; } = null!;

    /// <summary>Writes messages to SMAPI's log.</summary>
    public IMonitor Monitor { get; }

    private ModFixRegistry()
    {
        this.Monitor = SCore.Instance.SMAPIMonitor;
    }

    /// <summary>Create the registry and start listening for assembly loads.</summary>
    public static ModFixRegistry Initialize()
    {
        Instance = new ModFixRegistry();
        AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
        return Instance;
    }

    private static void OnAssemblyLoad(object? sender, AssemblyLoadEventArgs args)
    {
        Instance.OnAssemblyLoaded(args.LoadedAssembly);
    }

    private void OnAssemblyLoaded(Assembly assembly)
    {
        string fileName = assembly.GetName().Name + ".dll";
        if (!this.assemblyLoadCallbacks.TryGetValue(fileName, out var callbacks))
            return;

        try
        {
            callbacks.InvokeAll(assembly);
        }
        catch (Exception ex)
        {
            SCore.Instance.SMAPIMonitor.Log(ex.ToString(), LogLevel.Error);
        }
    }

    /// <summary>Run a callback when the given mod assembly loads.</summary>
    /// <param name="assemblyFileName">The mod's DLL file name, e.g. <c>SpaceCore.dll</c>.</param>
    /// <param name="callback">The callback to run.</param>
    public void RegisterAssemblyLoaded(string assemblyFileName, Action<Assembly> callback)
    {
        if (!this.assemblyLoadCallbacks.TryGetValue(assemblyFileName, out var callbacks))
        {
            callbacks = new AssemblyLoadCallbacks();
            this.assemblyLoadCallbacks.Add(assemblyFileName, callbacks);
        }

        callbacks.Add(callback);
    }

    /// <summary>Register a Cecil-level rewrite for a mod assembly.</summary>
    /// <param name="assemblyName">The mod assembly's simple name.</param>
    /// <param name="callback">The rewrite to apply.</param>
    internal void RegisterAssemblyRewriter(string assemblyName, Action<AssemblyDefinition> callback)
    {
        this.assemblyRewriteCallbacks.TryAdd(assemblyName, callback);
    }

    /// <summary>Register a Cecil rewrite that runs before the assembly's compatibility checks.</summary>
    /// <param name="assemblyFileName">The mod's DLL file name, e.g. <c>VirtualKeyboard.dll</c>.</param>
    /// <param name="callback">The rewrite to apply; receives the parsed mod assembly and its mod metadata, and returns whether the assembly was changed.</param>
    internal void RegisterPreRewriter(string assemblyFileName, Func<AssemblyDefinition, IModMetadata, bool> callback)
    {
        this.assemblyPreRewriters[assemblyFileName] = callback;
    }

    /// <summary>Apply any registered pre-rewrite before the mod assembly's compatibility checks, so restored references aren't flagged as broken.</summary>
    /// <param name="assembly">The parsed mod assembly.</param>
    /// <param name="mod">The mod metadata, including its manifest version.</param>
    /// <returns>Whether the assembly was changed.</returns>
    internal bool TryPreRewriteAssembly(AssemblyParseResult assembly, IModMetadata mod)
    {
        string fileName = assembly.File.Name;
        if (!this.assemblyPreRewriters.TryGetValue(fileName, out var callback))
            return false;

        this.assemblyPreRewriters.Remove(fileName);

        try
        {
            if (!callback(assembly.Definition, mod))
                return false;

            this.Monitor.Log($"Restored old mobile API references in {fileName}.");
            return true;
        }
        catch (Exception ex)
        {
            this.Monitor.Log(ex.ToString(), LogLevel.Error);
            return false;
        }
    }

    /// <summary>Apply any registered Cecil rewrite before the mod assembly is loaded.</summary>
    /// <param name="assembly">The parsed mod assembly.</param>
    /// <param name="hasRewrite">Whether a rewrite was applied.</param>
    /// <param name="exception">The error that occurred, if any.</param>
    internal void TryRewriteAssembly(AssemblyParseResult assembly, out bool hasRewrite, out Exception? exception)
    {
        string assemblyName = assembly.Definition.Name.Name;
        hasRewrite = false;
        exception = null;

        if (!this.assemblyRewriteCallbacks.TryGetValue(assemblyName, out var callback))
            return;

        this.assemblyRewriteCallbacks.Remove(assemblyName);
        this.Monitor.Log("Try ModFixManager rewrite mod: " + assembly.Definition.Name);

        try
        {
            callback(assembly.Definition);
            hasRewrite = true;
            this.Monitor.Log("Done rewrite mod: " + assembly.Definition.Name);
        }
        catch (Exception ex)
        {
            this.Monitor.Log(ex.ToString(), LogLevel.Error);
            exception = ex;
        }
    }

    /// <summary>Register a callback that runs after a mod's entry method.</summary>
    /// <param name="assemblyFileName">The mod's DLL file name.</param>
    /// <param name="callback">The callback to run.</param>
    internal void RegisterPostEntry(string assemblyFileName, PostEntryDelegate callback)
    {
        this.postEntryCallbacks[assemblyFileName] = callback;
    }

    /// <summary>Run the post-entry callback registered for the mod, if any.</summary>
    /// <param name="mod">The mod that finished its entry method.</param>
    internal void NotifyPostEntry(IMod mod)
    {
        try
        {
            string fileName = new AssemblyName(mod.GetType().Assembly.FullName).Name + ".dll";
            if (this.postEntryCallbacks.TryGetValue(fileName, out var callback))
                callback(mod);
        }
        catch (Exception ex)
        {
            SCore.Instance.SMAPIMonitor.Log(ex.GetLogSummary(), LogLevel.Error);
        }
    }
}
