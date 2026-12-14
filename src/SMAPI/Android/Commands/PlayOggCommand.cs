#if SMAPI_FOR_ANDROID
using System;
using System.IO;
using System.Linq;
using StardewModdingAPI.Android.Audio;
using StardewModdingAPI.Framework.Commands;
using StardewModdingAPI.Internal;
using StardewValley;

namespace StardewModdingAPI.Android.Commands;

/// <summary>Android-only console command to play an arbitrary <c>.ogg</c> file through the streamed vorbis pipeline.</summary>
internal sealed class PlayOggCommand : IInternalCommand
{
    /// <inheritdoc />
    public string Name { get; } = "play_ogg";

    /// <inheritdoc />
    public string Description { get; } =
        """
        Plays an OGG file through SMAPI's streamed OGG pipeline (for audio testing on Android).

        Usage: play_ogg "<file path or cue id>" [loop]
        - file path or cue id: an absolute .ogg path, or the Id of a modded cue (e.g. FallInRidgeside).
        - loop: optional; keep repeating until 'stop_ogg'.

        Usage: play_ogg list
        Lists the modded .ogg cues loaded from Data/AudioChanges.

        Usage: play_ogg stop
        Stops playback (same as 'stop_ogg').
        """;

    /// <inheritdoc />
    public void HandleCommand(string[] args, IMonitor monitor)
    {
        if (args.Length == 0)
        {
            monitor.Log("Usage: play_ogg \"<file path or cue id>\" [loop] | play_ogg list | play_ogg stop", LogLevel.Info);
            return;
        }

        if (args.Length == 1)
        {
            if (args[0].Equals("stop", StringComparison.OrdinalIgnoreCase))
            {
                this.StopPlayback(monitor);
                return;
            }

            if (args[0].Equals("list", StringComparison.OrdinalIgnoreCase))
            {
                this.ListCues(monitor);
                return;
            }
        }

        bool loop = args.Length > 1 && args[^1].Equals("loop", StringComparison.OrdinalIgnoreCase);
        string target = string.Join(" ", loop ? args[..^1] : args).Trim();
        if (target.Length >= 2 && target[0] == '"' && target[^1] == '"')
            target = target[1..^1];

        // resolve to a file path: literal path first, then a Data/AudioChanges cue Id
        string path = this.ResolvePath(target);
        if (!File.Exists(path))
        {
            string? cuePath = this.TryResolveCueFile(target);
            if (cuePath != null)
                path = cuePath;
        }

        if (!File.Exists(path))
        {
            monitor.Log($"play_ogg: file or cue not found: '{target}'", LogLevel.Error);
            return;
        }

        if (!path.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase))
        {
            monitor.Log($"play_ogg: not an .ogg file: '{path}'", LogLevel.Error);
            return;
        }

        try
        {
            OggStreamSoundEffect effect = OggPlaybackSession.Play(path, loop);
            monitor.Log(
                $"play_ogg: playing '{Path.GetFileName(path)}' "
                + $"({effect.StreamDuration.TotalSeconds:F1}s, {effect.SampleRateHz} Hz, {(effect.IsMono ? "mono" : "stereo")}{(loop ? ", looped" : "")})",
                LogLevel.Info
            );
        }
        catch (Exception ex)
        {
            monitor.Log($"play_ogg failed for '{path}':\n{ex.GetLogSummary()}", LogLevel.Error);
            OggPlaybackSession.Stop();
        }
    }

    private void StopPlayback(IMonitor monitor)
    {
        if (OggPlaybackSession.Stop())
            monitor.Log("play_ogg: stopped.", LogLevel.Info);
        else
            monitor.Log("play_ogg: nothing is playing.", LogLevel.Info);
    }

    private void ListCues(IMonitor monitor)
    {
        var data = Game1.CueModification?.cueModificationData;
        if (data is null || data.Count == 0)
        {
            monitor.Log("play_ogg: no modded cues are loaded (Data/AudioChanges is empty).", LogLevel.Info);
            return;
        }

        string[] lines = data.Values
            .Where(cue => cue?.Id is not null)
            .Select(cue => (Id: cue.Id, File: cue.FilePaths?.FirstOrDefault()))
            .Where(entry => entry.File?.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) == true)
            .Select(entry => $"  {entry.Id}: {entry.File}")
            .ToArray();

        if (lines.Length == 0)
        {
            monitor.Log("play_ogg: no .ogg cues found in Data/AudioChanges.", LogLevel.Info);
            return;
        }

        monitor.Log($"play_ogg: {lines.Length} modded .ogg cue(s). Play one with 'play_ogg <cue id>'.\n{string.Join("\n", lines)}", LogLevel.Info);
    }

    private string ResolvePath(string rawPath)
    {
        string path = rawPath.Trim();
        if (Path.IsPathRooted(path))
            return path;

        string[] roots = [Constants.ModsPath, Constants.GamePath, Directory.GetCurrentDirectory()];
        foreach (string root in roots)
        {
            if (string.IsNullOrWhiteSpace(root))
                continue;

            string candidate = Path.Combine(root, path);
            if (File.Exists(candidate))
                return candidate;
        }

        return path;
    }

    private string? TryResolveCueFile(string cueId)
    {
        var data = Game1.CueModification?.cueModificationData;
        if (data is null)
            return null;

        foreach (var cue in data.Values)
        {
            if (cue?.Id is null || !cue.Id.Equals(cueId, StringComparison.OrdinalIgnoreCase))
                continue;

            string? file =
                cue.FilePaths?.FirstOrDefault(path => path?.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) == true)
                ?? cue.FilePaths?.FirstOrDefault(path => !string.IsNullOrWhiteSpace(path));

            if (!string.IsNullOrWhiteSpace(file))
                return this.ResolvePath(file);
        }

        return null;
    }
}
#endif
