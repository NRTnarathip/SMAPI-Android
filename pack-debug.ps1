# Build SMAPI (Android, BuildType=Debug) and pack a test zip (named ...-Debug.zip, not for Nexus).
# Pass extra arguments such as -NoPause through to scripts/pack-smapi.ps1.
& (Join-Path $PSScriptRoot 'scripts\pack-smapi.ps1') -BuildType Debug @args
exit $LASTEXITCODE
