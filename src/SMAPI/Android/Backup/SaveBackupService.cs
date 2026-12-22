using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using StardewModdingAPI.Framework;
using StardewValley;

namespace StardewModdingAPI.Android.Backup;

/// <summary>Backs up save folders once per day and prunes old backups.</summary>
/// <remarks>Derived from the original SMAPI save-backup code.</remarks>
internal sealed class SaveBackupService
{
    private const int MaxBackups = 20;

    private static readonly string BackupDirectory = Path.Combine(EarlyConstants.ExternalFilesDir, "save-backups");

    private static string BackupLabel =>
        $"{DateTime.UtcNow:yyyy-MM-dd}" +
        $" - SMAPI {Constants.ApiVersionForAndroid} - {AndroidBuildInfo.CommitLabel}" +
        $" with Stardew Valley {Game1.version}";

    private static string BackupFileName => $"{BackupLabel}.zip";

    private IMonitor Monitor => SCore.Instance.SMAPIMonitor;

    /// <summary>Run the backup in the background.</summary>
    public void Run()
    {
        this.Monitor.Log("Starting saves backup...");
        try
        {
            var backupFolder = new DirectoryInfo(BackupDirectory);
            backupFolder.Create();

            Task
                .Run(() => this.CreateBackup(backupFolder))
                .ContinueWith(_ => this.PruneBackups(backupFolder, MaxBackups));
        }
        catch (Exception ex)
        {
            this.Monitor.Log($"Error backing up saves: {ex}", LogLevel.Error);
        }
    }

    private void CreateBackup(DirectoryInfo backupFolder)
    {
        try
        {
            var targetFile = new FileInfo(Path.Combine(backupFolder.FullName, BackupFileName));
            var fallbackDir = new DirectoryInfo(Path.Combine(backupFolder.FullName, BackupLabel));
            if (targetFile.Exists || fallbackDir.Exists)
            {
                this.Monitor.Log("Already backed up today.");
                return;
            }

            // copy only top-level save folders (Name_ID)
            var savesDir = new DirectoryInfo(Constants.SavesPath);
            if (!this.CopyRecursive(savesDir, fallbackDir, entry => this.IsSaveFolder(savesDir, entry), copyRoot: false))
            {
                this.Monitor.Log("No saves found.");
                return;
            }

            if (!this.TryCompress(fallbackDir.FullName, targetFile, out Exception? compressError))
            {
                this.Monitor.Log(Constants.TargetPlatform != GamePlatform.Android
                    ? $"Backed up to {fallbackDir.FullName}."
                    : $"Backed up to {fallbackDir.FullName}. Couldn't compress backup:\n{compressError}"
                );
            }
            else
            {
                this.Monitor.Log($"Backed up to {targetFile.FullName}.");
                fallbackDir.Delete(recursive: true);
            }
        }
        catch (Exception ex)
        {
            this.Monitor.Log("Couldn't back up saves (see log file for details).", LogLevel.Warn);
            this.Monitor.Log(ex.ToString());
        }
    }

    private void PruneBackups(DirectoryInfo backupFolder, int backupsToKeep)
    {
        try
        {
            var oldBackups = backupFolder
                .GetFileSystemInfos()
                .OrderByDescending(entry => entry.CreationTimeUtc)
                .Skip(backupsToKeep);

            foreach (FileSystemInfo entry in oldBackups)
            {
                try
                {
                    this.Monitor.Log($"Deleting {entry.Name}...");
                    if (entry is DirectoryInfo folder)
                        folder.Delete(recursive: true);
                    else
                        entry.Delete();
                }
                catch (Exception ex)
                {
                    this.Monitor.Log($"Error deleting old save backup '{entry.Name}': {ex}", LogLevel.Error);
                }
            }
        }
        catch (Exception ex)
        {
            this.Monitor.Log("Couldn't remove old backups (see log file for details).", LogLevel.Warn);
            this.Monitor.Log(ex.ToString());
        }
    }

    private bool TryCompress(string sourcePath, FileInfo destination, [NotNullWhen(false)] out Exception? error)
    {
        try
        {
            ZipFile.CreateFromDirectory(sourcePath, destination.FullName, CompressionLevel.Fastest, false);
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            error = ex;
            return false;
        }
    }

    /// <summary>Recursively copy a file or folder.</summary>
    /// <returns>Whether anything was copied.</returns>
    private bool CopyRecursive(FileSystemInfo source, DirectoryInfo targetFolder, Func<FileSystemInfo, bool>? filter, bool copyRoot = true)
    {
        if (!source.Exists || filter?.Invoke(source) == false)
            return false;

        bool anyCopied = false;

        switch (source)
        {
            case FileInfo sourceFile:
                targetFolder.Create();
                sourceFile.CopyTo(Path.Combine(targetFolder.FullName, sourceFile.Name));
                anyCopied = true;
                break;

            case DirectoryInfo sourceDir:
                var targetSubfolder = copyRoot
                    ? new DirectoryInfo(Path.Combine(targetFolder.FullName, sourceDir.Name))
                    : targetFolder;

                foreach (var entry in sourceDir.EnumerateFileSystemInfos())
                    anyCopied = this.CopyRecursive(entry, targetSubfolder, filter) || anyCopied;
                break;

            default:
                throw new NotSupportedException($"Unknown filesystem info type '{source.GetType().FullName}'.");
        }

        return anyCopied;
    }

    /// <summary>Match top-level folders named <c>Name_ID</c>.</summary>
    private bool IsSaveFolder(DirectoryInfo savesFolder, FileSystemInfo entry)
    {
        string? parentPath = (entry as FileInfo)?.DirectoryName ?? (entry as DirectoryInfo)?.Parent?.FullName;
        if (parentPath != savesFolder.FullName)
            return true;

        return
            entry is DirectoryInfo
            && ulong.TryParse(entry.Name.Split('_').Last(), out _);
    }
}
