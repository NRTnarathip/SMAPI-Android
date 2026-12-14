# Build SMAPI (Android Release) and pack the official zip for Nexus.
# Pass extra arguments such as -NoPause through to scripts/pack-smapi.ps1.
& (Join-Path $PSScriptRoot 'scripts\pack-smapi.ps1') -Configuration 'Android Release' @args
exit $LASTEXITCODE
