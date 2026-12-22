<div align="center">

<img src="assets/banner.svg" alt="SMAPI Android — pixel art banner" width="100%">

<br>

[![Base](https://img.shields.io/badge/SMAPI-4.5.2-e3a244?style=flat-square)](https://github.com/Pathoschild/SMAPI)
[![Target](https://img.shields.io/badge/net9.0--android35.0-arm64%20only-3ddc84?style=flat-square&logo=android&logoColor=white)](#requirements)
[![License](https://img.shields.io/badge/license-LGPL--3.0-blue?style=flat-square)](LICENSE.txt)
[![Launcher](https://img.shields.io/badge/companion-SMAPI%20Launcher-6a5acd?style=flat-square)](https://github.com/NRTnarathip/SMAPI-Android-Launcher)
[![Discord](https://img.shields.io/badge/Discord-SMAPI%20Thailand-5865f2?style=flat-square&logo=discord&logoColor=white)](https://discord.com/invite/ETtycvcJjr)

<p>
  <b>Stardew Valley modding framework — running natively on Android, no PC required.</b><br>
  <sub>Android port of <a href="https://github.com/Pathoschild/SMAPI">Pathoschild/SMAPI</a>, built for arm64 devices.</sub>
</p>

</div>

<img src="assets/divider.svg" alt="" width="100%">

## About

This repository is the Android fork of **SMAPI** (Stardew Modding API), the open-source modding
framework for [Stardew Valley](https://stardewvalley.net/). It tracks upstream **SMAPI 4.5.2** and
compiles as a `net9.0-android35.0` (ARM64) library that boots inside the companion
[SMAPI Launcher](https://github.com/NRTnarathip/SMAPI-Android-Launcher) — loading mods, rewriting
assemblies for compatibility, and providing the same mod API and events as the desktop version.

> [!NOTE]
> Requires the **official Stardew Valley app from the Play Store** and a **64-bit Android 9+** device.
> Modified or pirated game builds are not supported.

> [!TIP]
> This README covers the Android port. The original upstream documentation lives in
> [`docs/README.md`](docs/README.md) and is kept as-is.

## Highlights

| | Feature | What it does on Android |
|:-:|---------|-------------------------|
| 🔌 | **Native runtime** | Loads `StardewModdingAPI.dll` from the launcher's assembly store and hooks into the game's custom runtime. |
| 🧩 | **Mod compatibility** | Full SMAPI mod loading (Content Patcher, SpaceCore, GMCM, C# mods, …) with Cecil rewriting, Harmony support, and targeted fixes for popular mods. |
| ⚡ | **Rewrite cache** | Rewritten mod assemblies are cached in `.smapi/rewrite-cache/`, skipping the expensive rewrite pass on later launches. |
| 🗂️ | **Android settings** | Device-only options in `.smapi/settings.json`: ADB bridge, rewrite cache, disabled mods — plus `mods list\|disable\|enable`. |
| 🛰️ | **ADB bridge** | Run any SMAPI console command from a shell via `scripts/smapi-adb.ps1`, with logcat mirroring under the `SMAPI-Tag` tag. |
| 🎵 | **Audio** | OGG streaming through `OggStreamSoundEffect` (`play_ogg` / `stop_ogg`) and audio cue decoding off the main thread. |
| 💾 | **Responsive loading** | Save loading advances one step per frame and heavy startup work runs on background tasks to keep the game responsive. |
| 📜 | **Logs & diagnostics** | Everything lands in `.../files/ErrorLogs/SMAPI-latest.txt`; the launcher can upload it to [smapi.io/log](https://smapi.io/log). |

## Community & credits

- 💬 **[SMAPI Thailand & Global Discord](https://discord.com/invite/ETtycvcJjr)** — support and modding chat
- Thanks to **Pathoschild** for SMAPI and the Stardew modding community
- Thanks to **Eky-Team** for the .NET 8 → .NET 9 patching guides
- Built alongside the **[SMAPI Android Launcher](https://github.com/NRTnarathip/SMAPI-Android-Launcher)**

## Requirements

- **Android 9.0 (API 28)+** on **arm64-v8a** — 32-bit devices are not supported
- **Stardew Valley** installed from the **Play Store**
- [**SMAPI Launcher**](https://github.com/NRTnarathip/SMAPI-Android-Launcher/releases/latest) (`abc.smapi.gameloader`)
- For building: **.NET 9 SDK** (see [`global.json`](global.json)) and Stardew Valley 1.6 game assemblies in
  `../Assemblies-1.6.15.3` next to the repo (or pass `-p:GamePath=...`)

## Install

**For players:** install the launcher, open it, tap **Download SMAPI → Install**, then **Play Game**.
Full walkthrough: [How To Install SMAPI](https://github.com/NRTnarathip/SMAPI-Android-Launcher/wiki/How-To-Install-SMAPI).

**From source:** pack a zip and install it through the launcher's SMAPI card:

```powershell
.\pack-release.ps1 -NoPause   # official build  -> Artifacts\SMAPI-Android-<version>-<commitHash>[-dirty].zip (dirty warns + confirms)
.\pack-debug.ps1 -NoPause     # test build      -> Artifacts\SMAPI-Android-<version>-<BuildTimestamp>-Debug.zip
```

## Build from source

```powershell
# compile check (fastest)
dotnet build src/SMAPI/SMAPI.csproj -t:Compile -c Android -p:Platform=ARM64 --nologo

# full build -> src/SMAPI/bin/Arm64/Android/StardewModdingAPI.dll
dotnet build src/SMAPI/SMAPI.csproj -c Android -p:Platform=ARM64 -p:BuildType=Debug --nologo

# full build + push to device + launch launcher + Play Game
dotnet build src/SMAPI/SMAPI.csproj -c Android -p:Platform=ARM64 -p:BuildType=Debug -p:AutoDeployToDevice=true --nologo
```

- Always build with configuration **`Android`** — plain `Debug`/`Release` are desktop builds.
- `-p:BuildType=Release|Debug` only tags the build (`AndroidBuildInfo.BuildType`, zip suffix). Default is `Debug`.
- Build metadata comes from git: `CommitHash` is the short SHA (or `nogit`), `IsDirty` is true when the working tree had uncommitted changes, `CommitLabel` is `<CommitHash>` or `<CommitHash>-dirty` (used in logs), and `BuildTimestamp` is the Unix build time (zip names, launcher card + rewrite-cache key).
- `GamePath` (defaults to `../Assemblies-1.6.15.3`) and `CopyToGameFolder=false` are set in [`Directory.Build.props`](Directory.Build.props).
- Building in Visual Studio (`Shift+F6`) automatically pushes the DLL and starts the game. CLI builds only touch a device when you pass `-p:AutoDeployToDevice=true` (same target/code path as Visual Studio).

## Deploy & test

```powershell
.\scripts\adb-wifi.ps1                 # optional: connect adb over Wi-Fi (USB one-time setup)
.\scripts\push-smapi.ps1 -StopApp -PlayGame   # push DLL -> launch launcher -> press Play Game

# talk to the running game from a shell
.\scripts\smapi-adb.ps1 "mods list"
.\scripts\smapi-adb.ps1 "rewrite_cache status"
.\scripts\smapi-adb.ps1 "play_ogg FallInRidgeside"
```

Logs on device: `/storage/emulated/0/Android/data/abc.smapi.gameloader/files/ErrorLogs/SMAPI-latest.txt`

## Project map

| Path | What lives there |
|------|------------------|
| `src/SMAPI/` | SMAPI runtime; Android-only code in `src/SMAPI/Android/` and `*.Android.cs` partials |
| `src/SMAPI.Toolkit/`, `src/SMAPI.Internal/`, `src/SMAPI.Toolkit.CoreInterfaces/` | Shared libraries used by SMAPI |
| `src/MonoMod/` | Pinned MonoMod binaries (`MonoMod.Core`, `Iced`, `RuntimeDetour`, …) |
| `src/PackSMAPIZip/` | Packs the build output into the installable launcher zip |
| `scripts/` | PowerShell helpers: build/pack, push to device, Wi-Fi ADB, in-game ADB bridge |
| `docs/` | Upstream SMAPI docs (`README.md`) plus Android engineering notes |
| `assets/` | Pixel-art artwork used by this README |

## Documentation

| Doc | Contents |
|-----|----------|
| [`docs/README.md`](docs/README.md) | Upstream SMAPI documentation (desktop / original project) |
| [`AGENTS.md`](AGENTS.md) | Build, deploy, testing, and merge-friendly rules for contributors |
| [`docs/android-rewrite-cache.md`](docs/android-rewrite-cache.md) | How the rewritten-assembly cache works and how to clear it |
| [`docs/android-settings.md`](docs/android-settings.md) | `.smapi/settings.json` fields and `mods` command |
| [`docs/android-audio-cue-loading.md`](docs/android-audio-cue-loading.md) | Off-main-thread audio cue decoding |
| [`docs/android-mobile-audit.md`](docs/android-mobile-audit.md) | Android audit backlog and test plan |

## Keeping merges clean

The fork stays close to upstream so new SMAPI releases can be merged with minimal conflicts:

- New Android behavior lives in `src/SMAPI/Android/` or in `*.Android.cs` partial files.
- Edits to upstream files are tiny guards wrapped in `#if SMAPI_FOR_ANDROID` with an `// Android:` comment.
- No reformatting or reordering of upstream code, and no committed build output or binaries.

## License

[GNU LGPL v3.0](LICENSE.txt) — same license as upstream SMAPI.

<div align="center">
  <img src="assets/divider.svg" alt="" width="100%">
  <sub>Made with 🧩 and ☕ · SMAPI 4.5.2 · Android arm64</sub>
</div>
