using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using StardewModdingAPI.Android.Loading;
using StardewModdingAPI.Android.Threading;
using StardewModdingAPI.Framework;
using StardewModdingAPI.Internal;
using StardewValley;
using StardewValley.Audio;
using StardewValley.Extensions;

namespace StardewModdingAPI.Android.Audio;

/// <summary>Applies <c>Data/AudioChanges</c> while decoding OGG files off the main thread.</summary>
[HarmonyPatch]
internal sealed class AndroidAudioCueManager : AudioCueModificationManager
{
    /// <summary>
    /// Android: some mods (e.g. Ridgeside Village) ship long music tracks with <c>StreamedVorbis: false</c>,
    /// which forces a full PCM decode plus a native RtapSpring copy per track. Treat Music cues as
    /// streamed like SVE does; set this to false to restore the mod's original flag.
    /// </summary>
    private const bool ForceStreamNonStreamedMusicOnAndroid = true;

    /// <summary>Where cue loading stands.</summary>
    public enum AudioCueLoadState
    {
        None,
        Loading,
        Loaded
    }

    /// <summary>The most recent instance.</summary>
    public static AndroidAudioCueManager? Instance { get; private set; }

    // decoding is CPU bound; cap it so a handful of long tracks don't spike memory at once
    private static readonly SemaphoreSlim DecodeGate = new(initialCount: 2);

    // reading OGG headers is cheap, so allow more of them in parallel than full PCM decodes
    private static readonly SemaphoreSlim StreamGate = new(initialCount: 6);

    private readonly ConcurrentDictionary<string, CueDefinition> loadedCues = new();
    private readonly HashSet<string> settledKeys = new();
    private readonly IMonitor monitor;

    private int loadGeneration;
    private int activeGeneration;
    private int totalCues;
    private int settledCues;
    private int completionHandled;
    private Stopwatch? loadStopwatch;
    private bool logOverlayActive;

    /// <summary>The current load state.</summary>
    public AudioCueLoadState State { get; private set; } = AudioCueLoadState.None;

    /// <summary>Whether cues are currently being decoded in the background.</summary>
    internal bool IsLoadingCues => this.State == AudioCueLoadState.Loading;

    /// <summary>The number of cues decoded so far.</summary>
    internal int SettledCueCount => Volatile.Read(ref this.settledCues);

    /// <summary>The total number of cues to decode.</summary>
    internal int TotalCueCount => Volatile.Read(ref this.totalCues);

    public AndroidAudioCueManager()
    {
        Instance = this;
        this.monitor = SCore.Instance.SMAPIMonitor;
    }

    /// <summary>Replace the game's startup with the Android-aware loader.</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(AudioCueModificationManager), nameof(OnStartup))]
    private static bool PrefixOnStartup()
    {
        Instance!.StartUp();
        return false;
    }

    private void StartUp()
    {
        this.monitor.Log("Starting load cueModificationData...");
        this.cueModificationData = DataLoader.AudioChanges(Game1.content);
        this.ApplyAllCueModifications();
    }

    /// <inheritdoc />
    public override void ApplyAllCueModifications()
    {
        try
        {
            if (this.cueModificationData.Count == 0)
                return;

            int generation = Interlocked.Increment(ref this.loadGeneration);
            Volatile.Write(ref this.activeGeneration, generation);

            this.State = AudioCueLoadState.Loading;
            if (!this.logOverlayActive)
            {
                this.logOverlayActive = true;
                ModLoadCoordinator.ShowLogOverlay();
            }
            GameUpdateDispatcher.Subscribe(this.OnGameUpdate);

            this.totalCues = this.cueModificationData.Count;
            this.settledCues = 0;
            this.completionHandled = 0;
            this.loadStopwatch = Stopwatch.StartNew();
            lock (this.settledKeys)
                this.settledKeys.Clear();

            // Multiple AudioChanges keys can target the same cue Id. Apply only the last one, matching
            // the previous in-order synchronous behaviour, and skip the duplicate decode/upload work.
            var lastKeyByCueId = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string key in this.cueModificationData.Keys)
            {
                string cueId = this.cueModificationData[key].Id;
                if (!string.IsNullOrEmpty(cueId))
                    lastKeyByCueId[cueId] = key;
            }

            foreach (string key in this.cueModificationData.Keys)
            {
                var item = this.cueModificationData[key];
                string displayName = $"Apply CueModify key: {key}, filePath[0]: {item.FilePaths?.FirstOrDefault()}";

                // Decoding a (sometimes multi-minute) OGG is CPU and allocation heavy, so only do the
                // cheap cue lookup on the main thread and let the thread pool decode the audio.
                AsyncTaskDispatcher.EnqueueMainThread(
                    () => this.PrepareCue(key, displayName, generation, lastKeyByCueId),
                    displayName
                );
            }
        }
        catch (Exception ex)
        {
            this.monitor.Log(ex.GetLogSummary(), LogLevel.Error);
        }
    }

    private bool OnGameUpdate(GameTime time)
    {
        if (Volatile.Read(ref this.activeGeneration) != Volatile.Read(ref this.loadGeneration))
            return false;

        if (Volatile.Read(ref this.settledCues) >= Volatile.Read(ref this.totalCues))
        {
            this.TryCompleteLoading();
            return false;
        }

        return true;
    }

    private void Settle(string key, int generation)
    {
        if (generation != Volatile.Read(ref this.loadGeneration))
            return;

        bool added;
        lock (this.settledKeys)
            added = this.settledKeys.Add(key);

        if (!added)
            return;

        if (Interlocked.Increment(ref this.settledCues) >= Volatile.Read(ref this.totalCues))
            this.TryCompleteLoading();
    }

    private void TryCompleteLoading()
    {
        if (Interlocked.Exchange(ref this.completionHandled, 1) != 0)
            return;

        GameUpdateDispatcher.Unsubscribe(this.OnGameUpdate);
        if (this.logOverlayActive)
        {
            this.logOverlayActive = false;
            ModLoadCoordinator.HideLogOverlay();
        }
        this.State = AudioCueLoadState.Loaded;

        this.loadStopwatch?.Stop();
        if (this.loadStopwatch is not null)
            this.monitor.Log($"Audio cue loading finished: {this.totalCues} cues in {this.loadStopwatch.Elapsed.TotalMilliseconds:F1}ms", LogLevel.Trace);
    }

    private static bool IsMusicCategory(string? category)
    {
        return category is not null && category.Equals("Music", StringComparison.OrdinalIgnoreCase);
    }

    private void PrepareCue(string key, string displayName, int generation, Dictionary<string, string> lastKeyByCueId)
    {
        if (generation != Volatile.Read(ref this.loadGeneration))
            return;

        CueLoadRequest? request = null;
        try
        {
            if (!this.cueModificationData.TryGetValue(key, out var modification))
            {
                this.Settle(key, generation);
                return;
            }

            if (!string.IsNullOrEmpty(modification.Id)
                && lastKeyByCueId.TryGetValue(modification.Id, out string? winner)
                && winner != key)
            {
                // another key targets the same cue and is applied last
                this.Settle(key, generation);
                return;
            }

            var soundBankWrapper = Game1.soundBank as SoundBankWrapper;
            var soundBank = soundBankWrapper?.GetSoundBank();
            if (soundBank is null)
            {
                this.monitor.Log($"Can't apply audio cue modification '{key}': sound bank isn't ready.", LogLevel.Warn);
                this.Settle(key, generation);
                return;
            }

            bool isModification = soundBank.Exists(modification.Id);
            CueDefinition definition = isModification
                ? soundBank.GetCueDefinition(modification.Id)
                : new CueDefinition { name = modification.Id };

            int categoryIndex = Game1.audioEngine.GetCategoryIndexCompat("Default");
            if (modification.Category != null)
                categoryIndex = Game1.audioEngine.GetCategoryIndexCompat(modification.Category);

            request = new CueLoadRequest
            {
                Key = key,
                DisplayName = displayName,
                Generation = generation,
                SoundBankWrapper = soundBankWrapper,
                Definition = definition,
                CategoryIndex = categoryIndex,
                IsModification = isModification,
                Looped = modification.Looped,
                UseReverb = modification.UseReverb,
                HasFilePaths = modification.FilePaths != null
            };

            if (modification.FilePaths != null)
            {
                foreach (string path in modification.FilePaths)
                {
                    string filePath;
                    try
                    {
                        filePath = this.GetFilePath(path);
                    }
                    catch (Exception ex)
                    {
                        request.Files.Add(new CueFile { FilePath = path, Failed = true, Error = ex });
                        continue;
                    }

                    bool isVorbis = Path.GetExtension(filePath).EqualsIgnoreCase(".ogg");
                    request.Files.Add(new CueFile
                    {
                        FilePath = filePath,
                        IsVorbis = isVorbis,
                        StreamedVorbis = isVorbis
                            && (modification.StreamedVorbis
                                || (ForceStreamNonStreamedMusicOnAndroid && IsMusicCategory(modification.Category)))
                    });
                }
            }

            int pendingFiles = request.Files.Count(file => !file.Failed);
            if (pendingFiles == 0)
            {
                // no file work to do: attach the cue right away
                this.AttachCue(request);
                return;
            }

            request.RemainingFiles = pendingFiles;
            foreach (CueFile file in request.Files)
            {
                if (file.Failed)
                    continue;

                _ = Task.Run(() => this.DecodeFileAsync(request, file));
            }
        }
        catch (Exception ex)
        {
            this.monitor.Log(ex.GetLogSummary(), LogLevel.Error);
            this.Settle(request?.Key ?? key, generation);
        }
    }

    /// <summary>Runs on the thread pool: decode one file into memory, without touching the audio hardware.</summary>
    private async Task DecodeFileAsync(CueLoadRequest request, CueFile file)
    {
        try
        {
            if (request.Generation != Volatile.Read(ref this.loadGeneration))
                return;

            SemaphoreSlim? gate = file.StreamedVorbis ? StreamGate : (file.IsVorbis ? DecodeGate : null);
            if (gate is null)
            {
                // .wav and other formats need the audio engine, so create them on the main thread
                return;
            }

            await gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (request.Generation != Volatile.Read(ref this.loadGeneration))
                    return;

                var stopwatch = Stopwatch.StartNew();
                string mode;
                string detail;

                if (file.StreamedVorbis)
                {
                    // streaming only reads the OGG headers, no audio hardware involved
                    file.Ready = OggStreamSoundEffect.CreateFromFile(file.FilePath);
                    mode = "stream";
                    detail = $"{new FileInfo(file.FilePath).Length / 1024} KB";
                }
                else
                {
                    // PlatformInitializePcm only allocates/copies the native RtapSpring buffer, so the
                    // whole decode + SoundEffect creation can run here instead of on the main thread.
                    var decoded = VorbisSoundEffect.DecodeFile(file.FilePath);
                    file.Ready = VorbisSoundEffect.FromDecoded(decoded);
                    mode = "pcm";
                    detail = $"{decoded.Duration.TotalSeconds:F1}s, PCM {decoded.PcmLength / (1024f * 1024f):F1} MB";
                }

                stopwatch.Stop();
                this.monitor.Log($"Cue audio ready: '{file.FilePath}' ({detail}) via {mode} in {stopwatch.Elapsed.TotalMilliseconds:F1}ms", LogLevel.Trace);
            }
            finally
            {
                gate.Release();
            }
        }
        catch (Exception ex)
        {
            file.Failed = true;
            file.Error = ex;
        }
        finally
        {
            if (Interlocked.Decrement(ref request.RemainingFiles) == 0)
                _ = AsyncTaskDispatcher.EnqueueMainThread(() => this.AttachCue(request), request.DisplayName);
        }
    }

    /// <summary>Runs on the main thread: register the already prepared sound effects in the sound bank.</summary>
    private void AttachCue(CueLoadRequest request)
    {
        if (request.Generation != Volatile.Read(ref this.loadGeneration))
            return;

        try
        {
            var soundBank = request.SoundBankWrapper.GetSoundBank();
            var effects = new List<SoundEffect>(request.Files.Count);

            foreach (CueFile file in request.Files)
            {
                if (file.Failed)
                {
                    Game1.log.Error("Error loading sound: " + file.FilePath, file.Error);
                    continue;
                }

                try
                {
                    SoundEffect? effect = file.Ready;
                    if (effect is null)
                    {
                        if (file.IsVorbis)
                        {
                            Game1.log.Error("Error loading sound: " + file.FilePath, new InvalidOperationException("The OGG file was not prepared."));
                            continue;
                        }

                        effect = SoundEffect.FromFile(file.FilePath);
                    }

                    effects.Add(effect);
                }
                catch (Exception ex)
                {
                    Game1.log.Error("Error loading sound: " + file.FilePath, ex);
                }
            }

            if (request.HasFilePaths)
            {
                request.Definition.SetSound(effects.ToArray(), request.CategoryIndex, request.Looped, request.UseReverb);
                if (request.IsModification)
                    request.Definition.OnModified?.Invoke();
            }
            soundBank.AddCue(request.Definition);
            this.loadedCues.TryAdd(request.Key, request.Definition);
        }
        catch (NoAudioHardwareException)
        {
            Game1.log.Warn("Can't apply modifications for audio cue '" + request.Key + "' because there's no audio hardware available.");
        }
        catch (Exception ex)
        {
            this.monitor.Log(ex.ToString(), LogLevel.Error);
        }
        finally
        {
            this.Settle(request.Key, request.Generation);
        }
    }

    /// <inheritdoc />
    public override void ApplyCueModification(string key)
    {
        try
        {
            if (!this.cueModificationData.TryGetValue(key, out var modification))
                return;

            bool isModification = false;
            int categoryIndex = Game1.audioEngine.GetCategoryIndexCompat("Default");
            CueDefinition definition;
            var soundBank = (Game1.soundBank as SoundBankWrapper)!.GetSoundBank();

            if (soundBank.Exists(modification.Id))
            {
                definition = soundBank.GetCueDefinition(modification.Id);
                isModification = true;
            }
            else
            {
                definition = new CueDefinition();
                definition.name = modification.Id;
            }

            if (modification.Category != null)
                categoryIndex = Game1.audioEngine.GetCategoryIndexCompat(modification.Category);

            if (modification.FilePaths != null)
            {
                var effects = new SoundEffect[modification.FilePaths.Count];
                for (int index = 0; index < modification.FilePaths.Count; index++)
                {
                    string filePath = this.GetFilePath(modification.FilePaths[index]);
                    bool isVorbis = Path.GetExtension(filePath).EqualsIgnoreCase(".ogg");
                    bool useStream = isVorbis
                        && (modification.StreamedVorbis
                            || (ForceStreamNonStreamedMusicOnAndroid && IsMusicCategory(modification.Category)));
                    int invalidSounds = 0;

                    try
                    {
                        SoundEffect effect;
                        if (useStream)
                            effect = OggStreamSoundEffect.CreateFromFile(filePath);
                        else if (isVorbis)
                            effect = VorbisSoundEffect.CreateFromFile(filePath);
                        else
                            effect = SoundEffect.FromFile(filePath);

                        effects[index - invalidSounds] = effect;
                    }
                    catch (Exception ex)
                    {
                        Game1.log.Error("Error loading sound: " + filePath, ex);
                        invalidSounds++;
                    }

                    if (invalidSounds > 0)
                        Array.Resize(ref effects, effects.Length - invalidSounds);
                }

                definition.SetSound(effects, categoryIndex, modification.Looped, modification.UseReverb);
                if (isModification)
                    definition.OnModified?.Invoke();
            }

            soundBank.AddCue(definition);
            this.loadedCues.TryAdd(key, definition);
        }
        catch (NoAudioHardwareException)
        {
            Game1.log.Warn("Can't apply modifications for audio cue '" + key + "' because there's no audio hardware available.");
        }
        catch (Exception ex)
        {
            this.monitor.Log(ex.ToString(), LogLevel.Error);
        }
    }

    /// <summary>A cue whose files are being decoded.</summary>
    private sealed class CueLoadRequest
    {
        public string Key { get; init; } = null!;
        public string DisplayName { get; init; } = null!;
        public int Generation { get; init; }
        public SoundBankWrapper SoundBankWrapper { get; init; } = null!;
        public CueDefinition Definition { get; init; } = null!;
        public int CategoryIndex { get; init; }
        public bool IsModification { get; init; }
        public bool Looped { get; init; }
        public bool UseReverb { get; init; }
        public bool HasFilePaths { get; init; }
        public List<CueFile> Files { get; } = new();
        public int RemainingFiles;
    }

    /// <summary>One file belonging to a cue.</summary>
    private sealed class CueFile
    {
        public string FilePath { get; init; } = null!;
        public bool IsVorbis { get; init; }
        public bool StreamedVorbis { get; init; }
        public SoundEffect? Ready;
        public bool Failed;
        public Exception? Error;
    }
}
