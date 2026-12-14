<#
.SYNOPSIS
    Build SMAPI in the given configuration and pack the zip into Artifacts.

.DESCRIPTION
    Shared driver behind pack-release.ps1 and pack-debug.ps1. Builds src/SMAPI,
    builds PackSMAPIZip, then runs the packer with BuildOutputDir as its argument
    (the packer writes <BuildOutputDir>/SMAPI-Android-<version>-(<buildCode>).zip).

.PARAMETER Configuration
    MSBuild configuration to build SMAPI with: 'Android Release' or 'Android Debug'.

.PARAMETER NoPause
    Don't wait for Enter before closing.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('Android Release', 'Android Debug')]
    [string] $Configuration,

    [switch] $NoPause
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$buildOutputDir = Join-Path $repoRoot 'Artifacts'
$isRelease = $Configuration -eq 'Android Release'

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
    Write-Host " SMAPI Android - $Configuration build + pack"
    if ($isRelease) {
        Write-Host ' Official build - zip for Nexus'
    }
    else {
        Write-Host ' Test build - zip named ...-Debug.zip, NOT for Nexus'
    }
    Write-Host '============================================================'

    Invoke-BuildStep '1/3 Building SMAPI' {
        dotnet build (Join-Path $repoRoot 'src\SMAPI\SMAPI.csproj') -c $Configuration -p:Platform=ARM64 --nologo
    }

    Invoke-BuildStep '2/3 Building PackSMAPIZip' {
        dotnet build (Join-Path $repoRoot 'src\PackSMAPIZip\PackSMAPIZip.csproj') -c Release --nologo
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
