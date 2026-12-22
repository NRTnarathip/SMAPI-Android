# Build SMAPI (Android, BuildType=Release) and pack the official zip for Nexus
# (named ...-<commithash>.zip, or ...-<commithash>-dirty.zip when the tree is dirty).
# Pass extra arguments such as -NoPause through to scripts/pack-smapi.ps1.
& (Join-Path $PSScriptRoot 'scripts\pack-smapi.ps1') -BuildType Release @args
exit $LASTEXITCODE
