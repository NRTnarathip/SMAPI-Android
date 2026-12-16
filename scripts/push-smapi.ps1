<#
.SYNOPSIS
    Push the built SMAPI Android DLL to the launcher's app-external files.

.DESCRIPTION
    Copies `StardewModdingAPI.dll` into
    `/storage/emulated/0/Android/data/<PackageName>/files/Stardew Assemblies/`.

    With -PlayGame it also restarts the launcher and triggers Play Game through the
    Adb Bridge. Visual Studio builds call this script automatically through the
    AndroidDeployAndPlay target; CLI builds do too when built with
    -p:AutoDeployToDevice=true.

.PARAMETER Configuration
    Build configuration that contains the DLL (default: "Android").

.PARAMETER Platform
    Build platform folder (default: ARM64).

.PARAMETER PackageName
    Launcher package name (default: abc.smapi.gameloader).

.PARAMETER Adb
    adb executable name or path (default: adb).

.PARAMETER DllPath
    Explicit path to StardewModdingAPI.dll. Defaults to the build output for
    -Configuration/-Platform.

.PARAMETER StopApp
    Force-stop the launcher before pushing.

.PARAMETER PlayGame
    After the push, start the launcher and trigger Play Game through the Adb Bridge.

.EXAMPLE
    .\scripts\push-smapi.ps1

.EXAMPLE
    .\scripts\push-smapi.ps1 -StopApp -PlayGame
#>
[CmdletBinding()]
param(
    [string] $Configuration = "Android",
    [string] $Platform = "ARM64",
    [string] $PackageName = "abc.smapi.gameloader",
    [string] $Adb = "adb",
    [string] $DllPath,
    [switch] $StopApp,
    [switch] $PlayGame
)

$ErrorActionPreference = "Stop"

# Native adb writes progress/daemon banners to stderr; with ErrorActionPreference=Stop
# PowerShell 5 turns that into a terminating error, so capture stdout+stderr here and
# let callers check ExitCode.
function Invoke-Adb {
    param([string[]] $AdbArguments)

    $previous = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        $text = & $Adb @AdbArguments 2>&1 | ForEach-Object { "$_" } | Out-String
        $code = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previous
    }

    return [pscustomobject]@{
        Output = $text.Trim()
        ExitCode = $code
    }
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$localDll = if ($DllPath) { $DllPath } else { Join-Path $repoRoot "src\SMAPI\bin\$Platform\$Configuration\StardewModdingAPI.dll" }
$remoteDll = "/storage/emulated/0/Android/data/$PackageName/files/Stardew Assemblies/StardewModdingAPI.dll"

if (-not (Test-Path -LiteralPath $localDll)) {
    throw "SMAPI DLL not found: $localDll. Build it first with -c `"$Configuration`" -p:Platform=$Platform."
}

$state = Invoke-Adb @("get-state")
if ($state.ExitCode -ne 0 -or $state.Output -notmatch "device") {
    throw "No adb device is connected (adb get-state failed: $($state.Output))."
}

if ($StopApp) {
    $stop = Invoke-Adb @("shell", "am", "force-stop", $PackageName)
    if ($stop.ExitCode -ne 0) {
        throw "Failed to stop $PackageName ($($stop.Output))."
    }
}

$push = Invoke-Adb @("push", $localDll, $remoteDll)
if ($push.ExitCode -ne 0) {
    throw "Failed to push $localDll to the device ($($push.Output))."
}
if ($push.Output) {
    Write-Host $push.Output
}

$size = (Get-Item -LiteralPath $localDll).Length
Write-Host "Pushed $localDll ($size bytes)"

if (-not $PlayGame) {
    Write-Host "Next: run 'push-smapi.ps1 -StopApp -PlayGame' or build with -p:AutoDeployToDevice=true."
    return
}

# start the launcher
$start = Invoke-Adb @("shell", "monkey", "-p", $PackageName, "-c", "android.intent.category.LAUNCHER", "1")
if ($start.ExitCode -ne 0) {
    throw "Failed to start $PackageName ($($start.Output))."
}

# wait until the launcher is the resumed activity, otherwise the bridge receiver isn't registered
$ready = $false
$deadline = (Get-Date).AddSeconds(20)
$resumedPattern = "ResumedActivity.*$([regex]::Escape($PackageName))"
while ((Get-Date) -lt $deadline) {
    $resumed = Invoke-Adb @("shell", "dumpsys", "activity", "activities")
    if ($resumed.Output -match $resumedPattern) {
        $ready = $true
        break
    }
    Start-Sleep -Milliseconds 250
}
if (-not $ready) {
    Write-Warning "Launcher did not reach the foreground within 20s; sending Play Game anyway."
}

# wait until the dynamic bridge receiver answers (it registers in LauncherActivity.OnCreate)
$bridgePattern = 'data="(home|mods|saves|log|settings|mod-config)"'
$deadline = (Get-Date).AddSeconds(20)
while ((Get-Date) -lt $deadline) {
    $state = Invoke-Adb @("shell", "am", "broadcast", "-a", "app.mcp.CMD", "--es", "cmd", "MCP_GetState")
    if ($state.Output -match $bridgePattern) {
        break
    }
    Start-Sleep -Milliseconds 250
}

# trigger Play Game through the Adb Bridge (Dev/DEBUG launcher builds only)
$result = Invoke-Adb @("shell", "am", "broadcast", "-a", "app.mcp.CMD", "--es", "cmd", "MCP_PlayGame")
if ($result.Output -match "starting_game") {
    Write-Host "Play Game triggered."
}
else {
    Write-Warning "Play Game broadcast did not return starting_game. Is the launcher a Dev/DEBUG build? Output: $($result.Output)"
}
