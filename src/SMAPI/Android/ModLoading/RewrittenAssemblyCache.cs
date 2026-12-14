#if SMAPI_FOR_ANDROID
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Mono.Cecil;
using Newtonsoft.Json;
using StardewModdingAPI.Framework;
using StardewModdingAPI.Framework.ModLoading;
using StardewModdingAPI.Toolkit.Framework.ModData;

namespace StardewModdingAPI.Android.ModLoading;

/// <summary>An on-disk cache of rewritten mod assemblies, so the expensive rewrite pass only runs when its inputs change.</summary>
/// <remarks>
/// The rewrite pass is deterministic for a given set of inputs, so the output is cached per assembly and replayed on later
/// launches: the rewritten DLL/PDB are loaded directly, and the warnings/log messages it produced are replayed so the log
/// and mod warnings look the same as a fresh rewrite.
/// </remarks>
internal sealed class RewrittenAssemblyCache
{
    /*********
    ** Fields
    *********/
    /// <summary>The cache layout version. Bump this to invalidate all entries after a layout change.</summary>
    private const int FormatVersion = 1;

    /// <summary>The default maximum size of the cache, after which the oldest entries are deleted.</summary>
    private const long DefaultMaxSizeBytes = 512L * 1024 * 1024;

    /// <summary>An environment variable which disables the cache when set, for troubleshooting.</summary>
    private const string DisableEnvironmentVariable = "SMAPI_NO_REWRITE_CACHE";

    /// <summary>Encapsulates monitoring and logging.</summary>
    private readonly IMonitor Monitor;

    /// <summary>Whether to detect paranoid mode issues (part of the rewrite inputs).</summary>
    private readonly bool ParanoidMode;

    /// <summary>Whether to rewrite mods for compatibility (part of the rewrite inputs).</summary>
    private readonly bool RewriteMods;

    /// <summary>Whether to include more technical details about broken mods in the TRACE logs (part of the rewrite inputs).</summary>
    private readonly bool LogTechnicalDetails;

    /// <summary>The cache session for each assembly being loaded in this pass, keyed by assembly simple name.</summary>
    private readonly Dictionary<string, Session> Sessions = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A memoized stamp for each mod directory, since a rewrite can resolve types from sibling assemblies.</summary>
    private readonly Dictionary<string, string> DirectoryStamps = new(StringComparer.Ordinal);

    /// <summary>The session whose rewrite messages are currently being captured.</summary>
    private Session? RecordingSession;

    /// <summary>The error messages already logged, to avoid repeating them for every assembly.</summary>
    private readonly HashSet<string> LoggedErrors = [];

    /// <summary>The number of assemblies loaded from the cache in this pass.</summary>
    private int Hits;

    /// <summary>The number of assemblies rewritten in this pass.</summary>
    private int Misses;

    /// <summary>The number of entries written to the cache in this pass.</summary>
    private int EntriesWritten;

    /// <summary>The total rewrite time skipped by loading from the cache in this pass, in milliseconds.</summary>
    private long SavedMs;


    /*********
    ** Accessors
    *********/
    /// <summary>Whether the cache is enabled for this pass.</summary>
    public bool Enabled { get; private set; }

    /// <summary>Why the cache is disabled, if it is.</summary>
    public string? DisabledReason { get; private set; }

    /// <summary>The maximum cache size in bytes.</summary>
    public long MaxSizeBytes { get; private set; }

    /// <summary>The root cache directory.</summary>
    public static string RootPath => Path.Combine(Constants.DataPath, ".smapi", "rewrite-cache");

    /// <summary>The settings file path.</summary>
    public static string SettingsPath => Path.Combine(RootPath, "settings.json");

    /// <summary>The latest cache summary from <see cref="Flush"/>, for the <c>rewrite_cache status</c> command.</summary>
    public static string? LastSummary { get; private set; }


    /*********
    ** Public methods
    *********/
    /// <summary>Construct an instance.</summary>
    /// <param name="monitor">Encapsulates monitoring and logging.</param>
    /// <param name="paranoidMode">Whether to detect paranoid mode issues.</param>
    /// <param name="rewriteMods">Whether to rewrite mods for compatibility.</param>
    /// <param name="logTechnicalDetailsForBrokenMods">Whether to include more technical details about broken mods in the TRACE logs.</param>
    public RewrittenAssemblyCache(IMonitor monitor, bool paranoidMode, bool rewriteMods, bool logTechnicalDetailsForBrokenMods)
    {
        this.Monitor = monitor;
        this.ParanoidMode = paranoidMode;
        this.RewriteMods = rewriteMods;
        this.LogTechnicalDetails = logTechnicalDetailsForBrokenMods;

        Settings settings = LoadSettings();
        this.MaxSizeBytes = settings.MaxSizeBytes > 0 ? settings.MaxSizeBytes : DefaultMaxSizeBytes;

        string? disableOverride = Environment.GetEnvironmentVariable(DisableEnvironmentVariable);
        this.Enabled = settings.Enabled && string.IsNullOrWhiteSpace(disableOverride);

        if (this.Enabled)
        {
            try
            {
                this.PrepareDirectories();
            }
            catch (Exception ex)
            {
                this.Disable($"couldn't prepare '{RootPath}' ({ex.GetType().Name}: {ex.Message})");
            }
        }
        else if (!settings.Enabled)
            this.DisabledReason = "turned off with the 'rewrite_cache off' command";
        else
            this.DisabledReason = $"the {DisableEnvironmentVariable} environment variable is set";
    }

    /// <summary>Use a cached rewritten assembly instead of the original when the cache has a valid entry.</summary>
    /// <param name="file">The original assembly file.</param>
    /// <param name="assemblyBytes">The original assembly bytes.</param>
    /// <param name="cachedAssemblyBytes">The cached rewritten assembly bytes, if available.</param>
    /// <param name="cachedSymbolBytes">The cached symbols matching <paramref name="cachedAssemblyBytes"/>, if any.</param>
    /// <returns>Returns whether <paramref name="cachedAssemblyBytes"/> should be used instead of the original assembly.</returns>
    public bool TryUseCachedAssembly(FileInfo file, byte[] assemblyBytes, out byte[]? cachedAssemblyBytes, out byte[]? cachedSymbolBytes)
    {
        cachedAssemblyBytes = null;
        cachedSymbolBytes = null;

        if (!this.Enabled)
            return false;

        string name = Path.GetFileNameWithoutExtension(file.Name);
        Session? session = null;
        try
        {
            string key = this.GetCacheKey(file, assemblyBytes);
            session = new(name, this.GetEntryPath(name, key, "dll"), this.GetEntryPath(name, key, "json"), this.GetEntryPath(name, key, "pdb"));
            this.Sessions[name] = session;

            RewrittenAssemblyCacheEntry? entry = RewrittenAssemblyCacheEntry.Read(session.JsonPath);
            if (entry is null)
            {
                if (File.Exists(session.JsonPath))
                    this.DeleteEntryFiles(session);
                return false;
            }

            if (entry.FormatVersion != FormatVersion || !string.Equals(entry.AssemblyName, name, StringComparison.OrdinalIgnoreCase))
            {
                this.DeleteEntryFiles(session);
                return false;
            }

            session.Entry = entry;
            session.Hit = true;

            // an unchanged assembly is loaded from its original file, so no payload is needed
            if (!entry.Changed)
                return false;

            // read the cached rewrite output
            byte[] dll = File.ReadAllBytes(session.DllPath);
            if (dll.Length != entry.AssemblySize || dll.Length < 2 || dll[0] != 'M' || dll[1] != 'Z')
                throw new InvalidDataException("the cached assembly is truncated or invalid");

            byte[]? symbols = null;
            if (File.Exists(session.PdbPath))
            {
                byte[] pdb = File.ReadAllBytes(session.PdbPath);
                if (pdb.Length > 0 && pdb.Length == entry.SymbolSize)
                    symbols = pdb;
            }

            // if the original has symbols, the cached copy must have matching symbols too (otherwise Cecil will reject them)
            if (symbols is null && File.Exists(this.GetOriginalSymbolPath(file)))
                throw new InvalidDataException("the cached symbols are missing or invalid");

            cachedAssemblyBytes = dll;
            cachedSymbolBytes = symbols;
            return true;
        }
        catch (Exception ex)
        {
            // keep the session so the rewrite that follows is cached again in this pass
            if (session is not null)
            {
                session.Hit = false;
                session.Entry = null;
                this.DeleteEntryFiles(session);
            }
            this.LogError($"Couldn't use the cached rewrite of '{file.Name}', so it will be rewritten instead. Technical details: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    /// <summary>Replay a cached rewrite result for an assembly, if it has one.</summary>
    /// <param name="mod">The mod for which the assembly is being loaded.</param>
    /// <param name="assembly">The assembly being rewritten.</param>
    /// <param name="loggedMessages">The messages that have already been logged for this mod.</param>
    /// <param name="cachedChanged">Whether the cached rewrite modified the assembly.</param>
    /// <returns>Returns whether a cached result was used, in which case the rewrite must be skipped.</returns>
    public bool TryReplay(IModMetadata mod, AssemblyDefinition assembly, HashSet<string> loggedMessages, out bool cachedChanged)
    {
        cachedChanged = false;
        this.RecordingSession = null;

        if (!this.Enabled)
            return false;

        string name = assembly.Name.Name;
        if (!this.Sessions.TryGetValue(name, out Session? session))
            return false;

        if (session.Hit && session.Entry is not null)
        {
            cachedChanged = session.Entry.Changed;
            this.Hits++;
            this.SavedMs += session.Entry.RewriteMs;

            ModWarning warnings = session.Entry.GetWarnings();
            if (warnings != ModWarning.None)
                mod.SetWarning(warnings);

            foreach (string message in session.Entry.Messages)
                this.Monitor.LogOnce(loggedMessages, message);

            this.Monitor.LogOnce(loggedMessages, $"      Loaded {name}.dll from rewrite cache (saved ~{FormatDuration(session.Entry.RewriteMs)}).");
            return true;
        }

        // no cache entry: track the rewrite so it can be cached afterwards
        session.WarningsBefore = mod.Warnings;
        session.Messages.Clear();
        session.Timer = Stopwatch.StartNew();
        this.RecordingSession = session;
        this.Misses++;
        return false;
    }

    /// <summary>Record a log message emitted by the rewrite pass, so it can be replayed when the assembly is loaded from the cache.</summary>
    /// <param name="message">The message that was logged.</param>
    public void RecordMessage(string message)
    {
        this.RecordingSession?.Messages.Add(message);
    }

    /// <summary>Cache the rewritten output of an assembly.</summary>
    /// <param name="mod">The mod for which the assembly was rewritten.</param>
    /// <param name="assembly">The rewritten assembly.</param>
    /// <param name="assemblyBytes">The serialized rewritten assembly.</param>
    /// <param name="symbolBytes">The serialized symbols, or an empty array if none.</param>
    public void SaveRewritten(IModMetadata mod, AssemblyParseResult assembly, byte[] assemblyBytes, byte[] symbolBytes)
    {
        this.Save(mod, assembly, assemblyBytes, symbolBytes);
    }

    /// <summary>Remember that an assembly needed no rewrite, so the rewrite pass can be skipped next time.</summary>
    /// <param name="mod">The mod for which the assembly was loaded.</param>
    /// <param name="assembly">The assembly that was loaded.</param>
    public void SaveUnchanged(IModMetadata mod, AssemblyParseResult assembly)
    {
        this.Save(mod, assembly, null, null);
    }

    /// <summary>Load a rewritten assembly from the cache, if this is a hit that changed the assembly.</summary>
    /// <param name="assembly">The assembly being loaded.</param>
    /// <param name="loadedAssembly">The loaded assembly, if available.</param>
    /// <returns>Returns whether <paramref name="loadedAssembly"/> should be used instead of serializing the assembly definition.</returns>
    public bool TryLoad(AssemblyParseResult assembly, out Assembly? loadedAssembly)
    {
        loadedAssembly = null;

        if (!this.Enabled)
            return false;

        string name = Path.GetFileNameWithoutExtension(assembly.File.Name);
        if (!this.Sessions.TryGetValue(name, out Session? session))
            return false;
        if (!session.Hit || session.Entry is null || !session.Entry.Changed)
            return false;

        try
        {
            byte[] dll = File.ReadAllBytes(session.DllPath);
            byte[] symbols = File.Exists(session.PdbPath) ? File.ReadAllBytes(session.PdbPath) : [];
            loadedAssembly = Assembly.Load(dll, symbols);
            return true;
        }
        catch (Exception ex)
        {
            // leave the entry in place: the caller will serialize the already-rewritten definition, and the entry is
            // rebuilt from the original assembly on the next launch
            this.DeleteEntryFiles(session);
            this.LogError($"Couldn't load the cached rewrite of '{assembly.File.Name}', so it will be rebuilt. Technical details: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    /// <summary>Prune the cache and log a summary of the pass.</summary>
    public void Flush()
    {
        if (!this.Enabled)
        {
            this.Monitor.Log($"[SMAPI] Rewrite cache is disabled ({this.DisabledReason ?? "unknown reason"}).", LogLevel.Trace);
            return;
        }

        try
        {
            this.PruneBySize();
        }
        catch (Exception ex)
        {
            this.LogError($"Couldn't prune the rewrite cache. Technical details: {ex.GetType().Name}: {ex.Message}");
        }

        int total = this.Hits + this.Misses;
        string summary = total == 0
            ? "[SMAPI] Rewrite cache: no mod assemblies were processed."
            : $"[SMAPI] Rewrite cache: {this.Hits}/{total} assemblies loaded from cache (saved ~{FormatDuration(this.SavedMs)}), {this.EntriesWritten} written to cache.";

        LastSummary = summary;
        this.Monitor.Log(summary, LogLevel.Trace);
    }


    /*********
    ** Settings and command helpers
    *********/
    /// <summary>Get whether the cache is enabled in its settings file.</summary>
    public static bool IsEnabledOnDisk()
    {
        return LoadSettings().Enabled;
    }

    /// <summary>Persist whether the cache should be enabled.</summary>
    public static void SetEnabledOnDisk(bool enabled)
    {
        Settings settings = LoadSettings();
        settings.Enabled = enabled;
        Directory.CreateDirectory(RootPath);
        File.WriteAllText(SettingsPath, JsonConvert.SerializeObject(settings, Formatting.Indented));
    }

    /// <summary>Delete every cached assembly.</summary>
    /// <returns>Returns the number of bytes freed.</returns>
    public static long ClearCache()
    {
        long freed = 0;
        try
        {
            foreach (string dir in Directory.GetDirectories(RootPath))
            {
                freed += GetDirectorySize(dir);
                try
                {
                    Directory.Delete(dir, recursive: true);
                }
                catch
                {
                    // best effort: an in-use file will be pruned on a later launch
                }
            }
        }
        catch
        {
            // no cache directory yet
        }

        return freed;
    }

    /// <summary>Get the number of cached entries and their total size.</summary>
    public static (int Entries, long SizeBytes) GetCacheStats()
    {
        int entries = 0;
        long size = 0;

        try
        {
            foreach (string dir in Directory.GetDirectories(RootPath))
            {
                size += GetDirectorySize(dir);
                entries += Directory.GetFiles(dir, "*.json", SearchOption.AllDirectories).Length;
            }
        }
        catch
        {
            // no cache directory yet
        }

        return (entries, size);
    }

    /// <summary>Format a duration for a log message.</summary>
    public static string FormatDuration(long milliseconds)
    {
        return milliseconds < 1000
            ? $"{milliseconds}ms"
            : $"{milliseconds / 1000.0:0.0}s";
    }


    /*********
    ** Private methods
    *********/
    /// <summary>Create the cache directories and remove entries which can never be reused.</summary>
    private void PrepareDirectories()
    {
        Directory.CreateDirectory(this.GetBuildDirectory());

        // caches from other SMAPI builds can never be reused
        foreach (DirectoryInfo dir in new DirectoryInfo(this.GetVersionDirectory()).EnumerateDirectories())
        {
            if (dir.Name == AndroidBuildInfo.BuildCode)
                continue;

            try
            {
                dir.Delete(recursive: true);
            }
            catch
            {
                // best effort
            }
        }

        // remove partial writes
        foreach (FileInfo file in new DirectoryInfo(this.GetBuildDirectory()).EnumerateFiles("*.tmp"))
        {
            try
            {
                file.Delete();
            }
            catch
            {
                // best effort
            }
        }
    }

    /// <summary>Save a rewrite outcome to the cache, unless it was already cached.</summary>
    /// <param name="mod">The mod for which the assembly was rewritten.</param>
    /// <param name="assembly">The assembly.</param>
    /// <param name="assemblyBytes">The rewritten assembly bytes, or null if the assembly needed no rewrite.</param>
    /// <param name="symbolBytes">The rewritten symbols, or null if the assembly needed no rewrite.</param>
    private void Save(IModMetadata mod, AssemblyParseResult assembly, byte[]? assemblyBytes, byte[]? symbolBytes)
    {
        this.RecordingSession = null;

        if (!this.Enabled)
            return;
        if (!this.Sessions.TryGetValue(Path.GetFileNameWithoutExtension(assembly.File.Name), out Session? session))
            return;
        if (session.Hit || session.Saved || session.Timer is null)
            return;

        session.Timer.Stop();
        try
        {
            RewrittenAssemblyCacheEntry entry = new()
            {
                FormatVersion = FormatVersion,
                AssemblyName = session.Name,
                SourcePath = assembly.File.FullName,
                Changed = assemblyBytes is not null,
                Warnings = (mod.Warnings & ~session.WarningsBefore).ToString(),
                Messages = session.Messages.ToArray(),
                RewriteMs = session.Timer.ElapsedMilliseconds,
                AssemblySize = assemblyBytes?.Length ?? 0,
                SymbolSize = symbolBytes?.Length ?? 0,
                CreatedUtc = DateTime.UtcNow
            };

            Directory.CreateDirectory(this.GetBuildDirectory());
            if (assemblyBytes is not null)
                WriteFileAtomic(session.DllPath, assemblyBytes);
            if (symbolBytes is { Length: > 0 })
                WriteFileAtomic(session.PdbPath, symbolBytes);
            WriteFileAtomic(session.JsonPath, Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(entry, Formatting.Indented)));

            session.Saved = true;
            this.EntriesWritten++;
        }
        catch (Exception ex)
        {
            this.LogError($"Couldn't write the rewrite cache for '{assembly.File.Name}'. Technical details: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>Get the cache key for an assembly, which covers every input that can change the rewrite output.</summary>
    /// <param name="file">The original assembly file.</param>
    /// <param name="assemblyBytes">The original assembly bytes.</param>
    private string GetCacheKey(FileInfo file, byte[] assemblyBytes)
    {
        StringBuilder key = new();
        key.Append("format=").Append(FormatVersion).Append('\n');
        key.Append("build=").Append(AndroidBuildInfo.BuildCode).Append('\n');
        key.Append("api=").Append(Constants.ApiVersionForAndroid).Append('\n');
        key.Append("game=").Append(Constants.GameVersion).Append('|').Append(Constants.GetBuildVersionLabel()).Append('\n');
        key.Append("gameasm=").Append(GetShellStamp(Path.Combine(Constants.GamePath, "StardewValley.dll"))).Append('\n');
        key.Append("platform=").Append(Constants.TargetPlatform).Append('|').Append(Constants.Platform).Append('|').Append(Constants.GameFramework).Append('\n');
        key.Append("flags=").Append(this.RewriteMods ? '1' : '0').Append(this.ParanoidMode ? '1' : '0').Append(this.LogTechnicalDetails ? '1' : '0').Append('\n');
        key.Append("dll=").Append(Convert.ToHexString(SHA256.HashData(assemblyBytes))).Append('\n');
        key.Append("pdb=").Append(GetShellStamp(this.GetOriginalSymbolPath(file))).Append('\n');
        key.Append("dir=").Append(this.GetDirectoryStamp(file.Directory!)).Append('\n');

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key.ToString()))).ToLowerInvariant();
    }

    /// <summary>Get a cheap content stamp for a directory, since rewrites can resolve types from sibling assemblies.</summary>
    /// <param name="directory">The directory containing the assembly.</param>
    private string GetDirectoryStamp(DirectoryInfo directory)
    {
        if (this.DirectoryStamps.TryGetValue(directory.FullName, out string? cached))
            return cached;

        List<string> entries = [];
        foreach (FileInfo file in directory.EnumerateFiles())
        {
            if (file.Extension.Equals(".dll", StringComparison.OrdinalIgnoreCase))
                entries.Add($"{file.Name}|{file.Length}|{file.LastWriteTimeUtc.Ticks}");
        }
        entries.Sort(StringComparer.OrdinalIgnoreCase);

        string stamp = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", entries)))).ToLowerInvariant()[..16];
        this.DirectoryStamps[directory.FullName] = stamp;
        return stamp;
    }

    /// <summary>Delete the oldest entries until the cache is below its size cap.</summary>
    private void PruneBySize()
    {
        DirectoryInfo dir = new(this.GetBuildDirectory());
        if (!dir.Exists)
            return;

        FileInfo[] files = dir.GetFiles();
        long total = files.Sum(p => p.Length);
        if (total <= this.MaxSizeBytes)
            return;

        long target = (long)(this.MaxSizeBytes * 0.8);
        foreach (FileInfo jsonFile in files.Where(p => p.Extension.Equals(".json", StringComparison.OrdinalIgnoreCase)).OrderBy(p => p.LastWriteTimeUtc))
        {
            if (total <= target)
                break;

            total -= this.DeleteEntryFiles(jsonFile.FullName);
        }
    }

    /// <summary>Delete the files for a cached entry by its JSON path.</summary>
    /// <param name="jsonPath">The entry's JSON path.</param>
    /// <returns>Returns the number of bytes freed.</returns>
    private long DeleteEntryFiles(string jsonPath)
    {
        long freed = 0;
        string stem = jsonPath[..^".json".Length];
        foreach (string path in new[] { jsonPath, stem + ".dll", stem + ".pdb" })
        {
            try
            {
                FileInfo file = new(path);
                if (file.Exists)
                {
                    freed += file.Length;
                    file.Delete();
                }
            }
            catch
            {
                // best effort: an in-use file will be pruned on a later launch
            }
        }

        return freed;
    }

    /// <summary>Delete the files for a cached entry.</summary>
    /// <param name="session">The assembly's session.</param>
    private long DeleteEntryFiles(Session session)
    {
        return this.DeleteEntryFiles(session.JsonPath);
    }

    /// <summary>Disable the cache and log why.</summary>
    /// <param name="reason">The reason the cache can't be used.</param>
    private void Disable(string reason)
    {
        this.Enabled = false;
        this.DisabledReason = reason;
        this.LogError($"[SMAPI] The mod rewrite cache is disabled: {reason}");
    }

    /// <summary>Log an error once per pass.</summary>
    /// <param name="message">The message to log.</param>
    private void LogError(string message)
    {
        if (this.LoggedErrors.Add(message))
            this.Monitor.Log(message, LogLevel.Warn);
    }

    /// <summary>Get the path for one file of a cached entry.</summary>
    /// <param name="assemblyName">The assembly simple name.</param>
    /// <param name="key">The cache key.</param>
    /// <param name="extension">The file extension, without a leading dot.</param>
    private string GetEntryPath(string assemblyName, string key, string extension)
    {
        string safeName = assemblyName;
        foreach (char invalid in Path.GetInvalidFileNameChars())
            safeName = safeName.Replace(invalid, '_');

        return Path.Combine(this.GetBuildDirectory(), $"{safeName}.{key}.{extension}");
    }

    /// <summary>Get the symbol file path matching an original assembly file.</summary>
    /// <param name="file">The assembly file.</param>
    private string GetOriginalSymbolPath(FileInfo file)
    {
        return Path.Combine(file.DirectoryName!, Path.GetFileNameWithoutExtension(file.Name) + ".pdb");
    }

    /// <summary>Get the directory for the current SMAPI build.</summary>
    private string GetBuildDirectory()
    {
        return Path.Combine(this.GetVersionDirectory(), AndroidBuildInfo.BuildCode);
    }

    /// <summary>Get the directory for the current cache layout version.</summary>
    private string GetVersionDirectory()
    {
        return Path.Combine(RootPath, $"v{FormatVersion}");
    }

    /// <summary>Get a cheap content stamp for a file (length and last write time).</summary>
    /// <param name="path">The file path.</param>
    private static string GetShellStamp(string path)
    {
        FileInfo file = new(path);
        return file.Exists
            ? $"{file.Length}:{file.LastWriteTimeUtc.Ticks}"
            : "none";
    }

    /// <summary>Write a file so a crash can't leave a half-written file in place.</summary>
    /// <param name="path">The destination path.</param>
    /// <param name="bytes">The content to write.</param>
    private static void WriteFileAtomic(string path, byte[] bytes)
    {
        string temp = path + ".tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Get the total size of the files in a directory, recursively.</summary>
    /// <param name="path">The directory path.</param>
    private static long GetDirectorySize(string path)
    {
        try
        {
            return new DirectoryInfo(path)
                .EnumerateFiles("*", SearchOption.AllDirectories)
                .Sum(p => p.Length);
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>Load the cache settings, falling back to defaults.</summary>
    private static Settings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                Settings? settings = JsonConvert.DeserializeObject<Settings>(File.ReadAllText(SettingsPath));
                if (settings is not null)
                    return settings;
            }
        }
        catch
        {
            // use defaults
        }

        return new Settings();
    }


    /*********
    ** Private types
    *********/
    /// <summary>The cache state for one assembly in the current load pass.</summary>
    private sealed class Session
    {
        /// <summary>The assembly simple name.</summary>
        public string Name { get; }

        /// <summary>The cached rewritten assembly path.</summary>
        public string DllPath { get; }

        /// <summary>The cached entry metadata path.</summary>
        public string JsonPath { get; }

        /// <summary>The cached symbols path.</summary>
        public string PdbPath { get; }

        /// <summary>The cached entry, if this is a cache hit.</summary>
        public RewrittenAssemblyCacheEntry? Entry { get; set; }

        /// <summary>Whether a valid cached entry was found.</summary>
        public bool Hit { get; set; }

        /// <summary>Whether this entry was written to the cache in this pass.</summary>
        public bool Saved { get; set; }

        /// <summary>The mod warnings that were already set before the rewrite started.</summary>
        public ModWarning WarningsBefore { get; set; }

        /// <summary>The log messages emitted by the rewrite pass.</summary>
        public List<string> Messages { get; } = [];

        /// <summary>Times the rewrite pass.</summary>
        public Stopwatch? Timer { get; set; }

        public Session(string name, string dllPath, string jsonPath, string pdbPath)
        {
            this.Name = name;
            this.DllPath = dllPath;
            this.JsonPath = jsonPath;
            this.PdbPath = pdbPath;
        }
    }

    /// <summary>The persisted cache settings.</summary>
    internal sealed class Settings
    {
        /// <summary>Whether the cache is enabled.</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>The maximum cache size in bytes; zero or negative uses the default.</summary>
        public long MaxSizeBytes { get; set; } = DefaultMaxSizeBytes;
    }
}
#endif
