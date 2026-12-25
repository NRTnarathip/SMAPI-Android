#if SMAPI_FOR_ANDROID
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using StardewModdingAPI.Android.UI;
using StardewModdingAPI.Framework;

namespace StardewModdingAPI.Android.Configuration;

/// <summary>The Android-only SMAPI settings stored in <c>.smapi/settings.json</c>.</summary>
/// <remarks>
/// These are settings which only make sense on Android, so they live outside upstream's
/// <c>smapi-internal/config.json</c> to keep merges clean. The file is created with defaults on first launch and can be
/// edited while the game isn't running.
/// </remarks>
internal sealed class AndroidSettings
{
    /*********
    ** Fields
    *********/
    /// <summary>Synchronizes access to <see cref="Instance"/> and file writes.</summary>
    private static readonly object SyncRoot = new();

    /// <summary>The cached settings instance.</summary>
    private static AndroidSettings? Instance;

    /// <summary>The field backing <see cref="DisabledMods"/>.</summary>
    private HashSet<string> DisabledModsImpl = CreateModSet();


    /*********
    ** Accessors
    *********/
    /// <summary>The directory containing the Android settings.</summary>
    public static string DirectoryPath => Path.Combine(Constants.DataPath, ".smapi");

    /// <summary>The settings file path.</summary>
    public static string SettingsPath => Path.Combine(DirectoryPath, "settings.json");

    /// <summary>The legacy rewrite-cache settings file, which is imported on first load.</summary>
    private static string LegacyRewriteCacheSettingsPath => Path.Combine(DirectoryPath, "rewrite-cache", "settings.json");

    /// <summary>Whether to enable the ADB integration (logcat mirroring and the console command bridge).</summary>
    public bool Adb { get; set; } = AndroidSettingsDefaults.Adb;

    /// <summary>Whether to skip the title-screen intro animation and show the title buttons immediately.</summary>
    public bool SkipIntro { get; set; } = AndroidSettingsDefaults.SkipIntro;

    /// <summary>Whether to skip loading every mod in the Mods folder.</summary>
    public bool NoMods { get; set; } = AndroidSettingsDefaults.NoMods;

    /// <summary>The style of the on-screen virtual joypad button icons: <c>xbox</c>, <c>nintendoSwitch</c>, <c>ab</c>, or <c>ps5</c>.</summary>
    public string JoystickTextureStyle { get; set; } = AndroidSettingsDefaults.JoystickTextureStyle;

    /// <summary>The opacity of the on-screen virtual joypad buttons (move joystick, A, B) as a percentage (10–100).</summary>
    public int JoypadOpacity { get; set; } = AndroidSettingsDefaults.JoypadOpacity;

    /// <summary>The rewrite-cache settings.</summary>
    public RewriteCacheSettings RewriteCache { get; set; } = new();

    /// <summary>The mod unique IDs or folder names to skip when loading mods.</summary>
    /// <remarks>Compared case-insensitively. A value can be a mod unique ID, a folder name, or a path relative to the Mods folder.</remarks>
    public HashSet<string> DisabledMods
    {
        get => this.DisabledModsImpl;
        set => this.DisabledModsImpl = CreateModSet(value);
    }

    /// <summary>The current settings, loaded on first access.</summary>
    public static AndroidSettings Current
    {
        get
        {
            lock (SyncRoot)
                return Instance ??= Load();
        }
    }


    /*********
    ** Public methods
    *********/
    /// <summary>Reload the settings from disk, discarding unsaved changes.</summary>
    public static void Reload()
    {
        lock (SyncRoot)
            Instance = Load();
    }

    /// <summary>Modify and persist the settings.</summary>
    /// <param name="update">The changes to apply.</param>
    public static void Update(Action<AndroidSettings> update)
    {
        lock (SyncRoot)
        {
            AndroidSettings settings = Instance ??= Load();
            update(settings);
            settings.Normalize();
            Save(settings);
        }
    }

    /// <summary>Add or remove a mod from <see cref="DisabledMods"/> and persist the change.</summary>
    /// <param name="key">The mod unique ID, folder name, or relative path.</param>
    /// <param name="disabled">Whether the mod should be disabled.</param>
    /// <returns>Returns whether <see cref="DisabledMods"/> changed.</returns>
    public static bool SetModDisabled(string key, bool disabled)
    {
        string normalizedKey = NormalizeModKey(key);
        if (normalizedKey.Length == 0)
            return false;

        bool changed = false;
        Update(settings =>
        {
            changed = disabled
                ? settings.DisabledMods.Add(normalizedKey)
                : settings.DisabledMods.Remove(normalizedKey);
        });

        return changed;
    }

    /// <summary>Get whether a mod matches one of the configured disabled entries.</summary>
    /// <param name="mod">The mod to check.</param>
    /// <param name="matchedKey">The configured entry which matched, if any.</param>
    public bool IsModDisabled(IModMetadata mod, out string? matchedKey)
    {
        matchedKey = null;
        if (this.DisabledMods.Count == 0)
            return false;

        foreach (string candidate in GetModKeys(mod))
        {
            if (!this.DisabledMods.Contains(candidate))
                continue;

            matchedKey = candidate;
            return true;
        }

        return false;
    }

    /// <summary>Get the configured disabled entries which match no installed mod.</summary>
    /// <param name="mods">The installed mods.</param>
    public string[] GetUnmatchedDisabledMods(IEnumerable<IModMetadata> mods)
    {
        HashSet<string> matched = CreateModSet();
        foreach (IModMetadata mod in mods)
        {
            foreach (string key in GetModKeys(mod))
            {
                if (this.DisabledMods.Contains(key))
                    matched.Add(key);
            }
        }

        return this.DisabledMods
            .Where(key => !matched.Contains(key))
            .OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }


    /*********
    ** Private methods
    *********/
    /// <summary>Normalize a settings instance loaded from disk.</summary>
    private void Normalize()
    {
        this.JoystickTextureStyle = JoystickStyles.Normalize(this.JoystickTextureStyle);
        this.JoypadOpacity = Math.Clamp(this.JoypadOpacity, AndroidSettingsDefaults.JoypadOpacityMin, AndroidSettingsDefaults.JoypadOpacityMax);
        this.RewriteCache ??= new RewriteCacheSettings();
        this.DisabledMods = this.DisabledModsImpl;
    }

    /// <summary>Load the settings from disk, importing the legacy rewrite-cache settings if needed.</summary>
    private static AndroidSettings Load()
    {
        AndroidSettings? settings = TryRead<AndroidSettings>(SettingsPath);
        bool migratedLegacy = false;

        if (settings is null && !File.Exists(SettingsPath))
        {
            RewriteCacheSettings? legacy = TryRead<RewriteCacheSettings>(LegacyRewriteCacheSettingsPath);
            if (legacy is not null)
            {
                settings = new AndroidSettings { RewriteCache = legacy };
                migratedLegacy = true;
            }
        }

        settings ??= new AndroidSettings();
        settings.Normalize();

        // create the file with defaults on first launch, so players can find and edit it
        if (!File.Exists(SettingsPath))
        {
            try
            {
                Save(settings);
            }
            catch
            {
                // keep defaults in memory; the file is created again on the next launch or save
            }
        }

        // the legacy file has been imported, so remove it to avoid two sources of truth
        if (migratedLegacy)
        {
            try
            {
                File.Delete(LegacyRewriteCacheSettingsPath);
            }
            catch
            {
                // best effort
            }
        }

        return settings;
    }

    /// <summary>Read a JSON file, or get null if it's missing or invalid.</summary>
    /// <typeparam name="T">The model type.</typeparam>
    /// <param name="path">The file path.</param>
    private static T? TryRead<T>(string path)
        where T : class
    {
        try
        {
            return File.Exists(path)
                ? JsonConvert.DeserializeObject<T>(File.ReadAllText(path))
                : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Write the settings to disk.</summary>
    /// <param name="settings">The settings to save.</param>
    private static void Save(AndroidSettings settings)
    {
        Directory.CreateDirectory(DirectoryPath);

        string path = SettingsPath;
        string tempPath = path + ".tmp";
        File.WriteAllText(tempPath, JsonConvert.SerializeObject(settings, Formatting.Indented));
        File.Move(tempPath, path, overwrite: true);
    }

    /// <summary>Get the values a disabled setting can match for a mod.</summary>
    /// <param name="mod">The mod to check.</param>
    private static IEnumerable<string> GetModKeys(IModMetadata mod)
    {
        string? id = mod.Manifest?.UniqueID;
        if (!string.IsNullOrWhiteSpace(id))
            yield return NormalizeModKey(id);

        string folderName = Path.GetFileName(mod.DirectoryPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (!string.IsNullOrWhiteSpace(folderName))
            yield return NormalizeModKey(folderName);

        yield return NormalizeModKey(mod.RelativeDirectoryPath);
        yield return NormalizeModKey(mod.GetRelativePathWithRoot());
    }

    /// <summary>Normalize a mod ID or folder path so both slash styles and stray whitespace match.</summary>
    /// <param name="key">The value to normalize.</param>
    private static string NormalizeModKey(string key)
    {
        return key.Trim().Replace('\\', '/').TrimEnd('/');
    }

    /// <summary>Create a case-insensitive set of normalized mod keys.</summary>
    /// <param name="values">The values to copy.</param>
    private static HashSet<string> CreateModSet(IEnumerable<string>? values = null)
    {
        return new HashSet<string>(
            (values ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).Select(NormalizeModKey),
            StringComparer.OrdinalIgnoreCase
        );
    }
}

/// <summary>The rewrite-cache settings nested in <see cref="AndroidSettings"/>.</summary>
internal sealed class RewriteCacheSettings
{
    /// <summary>Whether the cache is enabled.</summary>
    public bool Enabled { get; set; } = AndroidSettingsDefaults.RewriteCacheEnabled;

    /// <summary>The maximum cache size in bytes; zero or negative uses the default.</summary>
    public long MaxSizeBytes { get; set; } = AndroidSettingsDefaults.RewriteCacheMaxSizeBytes;
}
#endif
