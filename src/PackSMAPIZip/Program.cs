using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Reflection.Metadata;
using System.Text.Json;
using Mono.Cecil;
using PackSMAPIZip;
using StardewModdingAPI.Android.Configuration;
using AssemblyDefinition = Mono.Cecil.AssemblyDefinition;

internal class Program
{
    const string StardewModdingAPIFileName = "StardewModdingAPI.dll";

    static string GetSMAPIVersion(string dllFilePath)
    {
        var assembly = AssemblyDefinition.ReadAssembly(dllFilePath);
        var constantsType = assembly.MainModule.Types.Single(t => t.FullName == "StardewModdingAPI.EarlyConstants");
        var RawApiVersionForAndroidField = constantsType.Fields.Single(p => p.Name == "RawApiVersionForAndroid");
        string version = RawApiVersionForAndroidField.Constant as string
            ?? throw new InvalidOperationException("Couldn't read RawApiVersionForAndroid from the SMAPI assembly.");
        return version;
    }
    static async Task<int> Main(string[] args)
    {
        try
        {
            await StartRunPack(args);
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            Console.Read();
            return 1;
        }
    }

    static string GetOutputSMAPIZipFileName(string smapiBinDir)
    {
        string SMAPIVersionName = GetSMAPIVersion(Path.Combine(smapiBinDir, StardewModdingAPIFileName)).ToString();
        string finalName = $"SMAPI-Android-{SMAPIVersionName}";
        return finalName;
    }

    /// <summary>Find the SMAPI build produced by the Android configuration.</summary>
    static string GetSMAPIBinDir()
    {
        string repoRoot = GetParentDirectory(Directory.GetCurrentDirectory(), 4);
        string dir = Path.Combine(repoRoot, "SMAPI/bin/Arm64/Android");

        if (!File.Exists(Path.Combine(dir, StardewModdingAPIFileName)))
            throw new FileNotFoundException($"No SMAPI build found in: {dir}. Build src/SMAPI first.");

        return dir;
    }

    static async Task StartRunPack(string[] args)
    {
        //Output folder for the packed zip: first arg, or the current directory when omitted.
        string buildOutputDir = args.Length > 0 && !string.IsNullOrWhiteSpace(args[0])
            ? Path.GetFullPath(args[0])
            : Directory.GetCurrentDirectory();

        //Create Folder SMAPI-x.x.x.x
        string SMAPIBinDir = GetSMAPIBinDir();
        var outputSMAPIZipFileName = GetOutputSMAPIZipFileName(SMAPIBinDir);
        string stardewModdingAPIFilePath = Path.Combine(SMAPIBinDir, StardewModdingAPIFileName);
        var buildTool = new SMAPIAndroidBuildTool(stardewModdingAPIFilePath);
        long buildTimestamp = buildTool.GetBuildTimestamp();
        string buildType = buildTool.GetBuildType();
        bool isDirty = buildTool.IsDirty();
        string commitHash = buildTool.GetCommitHash();
        string commitLabel = isDirty ? $"{commitHash}-dirty" : commitHash;
        Console.WriteLine("Start Pack: " + outputSMAPIZipFileName);
        Console.WriteLine("commit: " + commitHash);
        Console.WriteLine("dirty: " + isDirty);
        Console.WriteLine("build type: " + buildType);
        Console.WriteLine("build timestamp: " + buildTimestamp);
        string outputZipName = buildType == "Release"
            ? $"{outputSMAPIZipFileName}-{commitLabel}.zip"
            : $"{outputSMAPIZipFileName}-{buildTimestamp}-{buildType}.zip";
        Console.WriteLine("output zip name: " + outputZipName);
        string smapiOutputDir = Path.Combine(Directory.GetCurrentDirectory(), outputSMAPIZipFileName);
        if (Directory.Exists(smapiOutputDir))
            Directory.Delete(smapiOutputDir, true);
        Directory.CreateDirectory(smapiOutputDir);

        //clone dll files
        string[] dependencies = File.ReadAllLines("dependencies.txt");
        foreach (string dllFileName in dependencies)
        {
            string srcPath = Path.Combine(SMAPIBinDir, dllFileName);
            string destPath = Path.Combine(smapiOutputDir, dllFileName);
            Console.WriteLine("try add: " + srcPath);
            File.Copy(srcPath, destPath, true);
        }

        //build smapi-internal folder
        Console.WriteLine("try build smapi-internal folder");
        string smapiInternalDir = Path.Combine(smapiOutputDir, "smapi-internal");
        Directory.CreateDirectory(smapiInternalDir);
        CloneDirectory(Path.Combine(SMAPIBinDir, "i18n"), Path.Combine(smapiInternalDir, "i18n"));
        File.Copy(Path.Combine(SMAPIBinDir, "SMAPI.config.json"), Path.Combine(smapiInternalDir, "config.json"));
        File.Copy(Path.Combine(SMAPIBinDir, "SMAPI.blacklist.json"), Path.Combine(smapiInternalDir, "blacklist.json"));

        await DownloadSMAPIMetadataJson();
        File.Copy("SMAPI.metadata.json", Path.Combine(smapiInternalDir, "metadata.json"));

        Console.WriteLine("done added smapi-internal");

        //seed default Android settings (.smapi/settings.json is installed under files/, see launcher SMAPIInstaller)
        Console.WriteLine("try add .smapi/settings.json");
        string smapiSettingsDir = Path.Combine(smapiOutputDir, ".smapi");
        Directory.CreateDirectory(smapiSettingsDir);
        string settingsJson = JsonSerializer.Serialize(
            new
            {
                Adb = AndroidSettingsDefaults.Adb,
                SkipIntro = AndroidSettingsDefaults.SkipIntro,
                NoMods = AndroidSettingsDefaults.NoMods,
                JoystickTextureStyle = AndroidSettingsDefaults.JoystickTextureStyle,
                JoypadOpacity = AndroidSettingsDefaults.JoypadOpacity,
                RewriteCache = new
                {
                    Enabled = AndroidSettingsDefaults.RewriteCacheEnabled,
                    MaxSizeBytes = AndroidSettingsDefaults.RewriteCacheMaxSizeBytes
                },
                DisabledMods = Array.Empty<string>()
            },
            new JsonSerializerOptions { WriteIndented = true }
        );
        File.WriteAllText(Path.Combine(smapiSettingsDir, "settings.json"), settingsJson);

        //write version info next to the installed SMAPI assembly
        Console.WriteLine("try add SMAPI.version.json");
        string versionJson = JsonSerializer.Serialize(
            new
            {
                smapiVersion = outputSMAPIZipFileName.Substring("SMAPI-Android-".Length),
                commitHash,
                dirty = isDirty,
                buildTimestamp
            },
            new JsonSerializerOptions { WriteIndented = true }
        );
        File.WriteAllText(Path.Combine(smapiOutputDir, "SMAPI.version.json"), versionJson);

        //Pack SMAPI-x.x.x.x.zip from directory SMAPI-x.x.x.x
        Directory.CreateDirectory(buildOutputDir);
        Console.WriteLine("output dir: " + buildOutputDir);
        string outputZipFilePath = Path.Combine(buildOutputDir, outputZipName);

        Console.WriteLine("try pack SMPAI.zip output at " + outputZipFilePath);
        using var zipStream = File.Open(outputZipFilePath, FileMode.Create, FileAccess.ReadWrite);
        ZipFile.CreateFromDirectory(smapiOutputDir, zipStream, CompressionLevel.Fastest, true);
        Console.WriteLine("done pack & file size: " + zipStream.Length);
        zipStream.Close();

        //clean up
        Directory.Delete(smapiOutputDir, true);
        Console.WriteLine("done delete folder: " + smapiOutputDir);

        Console.WriteLine("Successfully Pack SMAPI Zip");
        Console.WriteLine("result file: " + new FileInfo(outputZipFilePath).Name);
    }

    private static async Task DownloadSMAPIMetadataJson()
    {
        var url = "https://raw.githubusercontent.com/Pathoschild/SMAPI/develop/src/SMAPI.Web/wwwroot/SMAPI.metadata.json";
        var outputPath = "SMAPI.metadata.json";

        using HttpClient client = new HttpClient();
        var json = await client.GetStringAsync(url);
        await File.WriteAllTextAsync(outputPath, json);
        Console.WriteLine("downloaded: " + outputPath);
    }

    static string GetParentDirectory(string currentDir, int levelsUp)
    {
        string targetDir = currentDir;

        for (int i = 0; i < levelsUp; i++)
        {
            string? parentDir = Directory.GetParent(targetDir)?.FullName;
            if (parentDir == null)
                throw new InvalidOperationException("limit directory levels up");
            targetDir = parentDir;
        }

        return targetDir;
    }
    static void CloneDirectory(string sourceDir, string destDir)
    {
        // Ensure destination directory exists
        if (!Directory.Exists(destDir))
        {
            Directory.CreateDirectory(destDir);
        }

        // Copy all files in the source directory to the destination directory
        foreach (string file in Directory.GetFiles(sourceDir))
        {
            string destFile = Path.Combine(destDir, Path.GetFileName(file));
            File.Copy(file, destFile, true); // 'true' allows overwriting existing files
        }

        // Recursively copy subdirectories
        foreach (string subDir in Directory.GetDirectories(sourceDir))
        {
            string destSubDir = Path.Combine(destDir, Path.GetFileName(subDir));
            CloneDirectory(subDir, destSubDir);
        }
    }
}
