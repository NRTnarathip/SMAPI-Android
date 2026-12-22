<#
.SYNOPSIS
    Build SMAPI in the Android configuration with the given BuildType and pack the zip into Artifacts.

.DESCRIPTION
    Shared driver behind pack-release.ps1 and pack-debug.ps1. Builds src/SMAPI,
    builds PackSMAPIZip, then runs the packer with BuildOutputDir as its argument
    (the packer writes <BuildOutputDir>/SMAPI-Android-<version>-<commitLabel>.zip for Release
    (<commitLabel> is CommitHash, with -dirty appended when the tree is dirty; a dirty
    Release build shows a warning and requires confirmation before building)
    and SMAPI-Android-<version>-<BuildTimestamp>-<BuildType>.zip for Debug).

.PARAMETER BuildType
    Build type recorded in the DLL: 'Release' (official Nexus build) or 'Debug' (test build, default).

.PARAMETER NoPause
    Don't wait for Enter before closing.
#>
[CmdletBinding()]
param(
    [ValidateSet('Release', 'Debug')]
    [string] $BuildType = 'Debug',

    [switch] $NoPause
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$buildOutputDir = Join-Path $repoRoot 'Artifacts'
$isRelease = $BuildType -eq 'Release'

# Pack builds are quiet: hide compiler/analyzer/NuGet warnings so only errors and progress show.
# NoWarn overrides common.targets' NoWarn on the command line, so re-list its entries too.
$quietBuildArgs = @(
    '-p:WarningLevel=0'
    '-p:NoWarn=XA0101%3BCS0436%3BCA1416%3BCS0809%3BNU1701'
)

function Invoke-BuildStep {
    param(
        [string] $Label,
        [scriptblock] $Command
    )

    Write-Host ''
    Write-Host "[$Label]"
    & $Command
    if ($LASTEXITCODE -ne 0) {
        throw "Step '$Label' failed with exit code $LASTEXITCODE."
    }
}

$exitCode = 0
try {
    Write-Host '============================================================'
    Write-Host " SMAPI Android - $BuildType build + pack"
    if ($isRelease) {
        Write-Host ' Official build - zip for Nexus: SMAPI-Android-<version>-<commitHash>[-dirty].zip'
    }
    else {
        Write-Host ' Test build - zip named ...-<BuildTimestamp>-Debug.zip, NOT for Nexus'
    }
    Write-Host '============================================================'

    if ($isRelease) {
        $gitStatus = & git -C $repoRoot status --porcelain --untracked-files=normal
        if ($LASTEXITCODE -ne 0) {
            throw 'git status failed; cannot check whether the working tree is clean for a Release build.'
        }
        if ($gitStatus) {
            Write-Host ''
            Write-Host 'WARNING: git working tree is dirty.' -ForegroundColor Yellow
            Write-Host 'This Release build will be named ...-<commitHash>-dirty.zip, NOT a clean release.' -ForegroundColor Yellow
            $gitStatus | ForEach-Object { Write-Host "  $_" -ForegroundColor Yellow }
            Write-Host ''
            $prompt = 'Continue with dirty Release build? (y/N)'
            $answer = if ([Console]::IsInputRedirected) { [Console]::In.ReadLine() } else { Read-Host $prompt }
            if ($answer -notmatch '^\s*(y|yes)\s*$') {
                throw 'Release build cancelled because the git working tree is dirty.'
            }
        }
    }

    Invoke-BuildStep '1/3 Building SMAPI' {
        dotnet build (Join-Path $repoRoot 'src\SMAPI\SMAPI.csproj') -c Android -p:Platform=ARM64 -p:BuildType=$BuildType @quietBuildArgs --nologo
    }

    Invoke-BuildStep '2/3 Building PackSMAPIZip' {
        dotnet build (Join-Path $repoRoot 'src\PackSMAPIZip\PackSMAPIZip.csproj') -c Release @quietBuildArgs --nologo
    }

    Write-Host ''
    Write-Host '[3/3 Packing zip]'
    $packerDir = Join-Path $repoRoot 'src\PackSMAPIZip\bin\Release\net8.0'
    $packerExe = Join-Path $packerDir 'PackSMAPIZip.exe'
    Push-Location $packerDir
    try {
        & $packerExe $buildOutputDir
        $packerExitCode = $LASTEXITCODE
    }
    finally {
        Pop-Location
    }
    if ($packerExitCode -ne 0) {
        throw "Packer failed with exit code $packerExitCode."
    }

    Write-Host ''
    Write-Host 'Done. The zip was written to:'
    Write-Host "  $buildOutputDir"
}
catch {
    Write-Host ''
    Write-Host "BUILD FAILED: $($_.Exception.Message)" -ForegroundColor Red
    $exitCode = 1
}
finally {
    if (-not $NoPause -and -not [Console]::IsInputRedirected) {
        Read-Host 'Press Enter to exit' | Out-Null
    }
}

exit $exitCode
