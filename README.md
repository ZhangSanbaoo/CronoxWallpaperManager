<p align="center"><img src="assets/logo.png" width="96" alt="CWM logo"></p>
<h1 align="center">Cronox Wallpaper Manager</h1>
<p align="center">Custom video wallpapers and automatic rotation for the ROG Cronox GR801 LCD.</p>
<p align="center"><a href="https://github.com/ZhangSanbaoo/CronoxWallpaperManager/releases"><img src="https://img.shields.io/github/v/release/ZhangSanbaoo/CronoxWallpaperManager?include_prereleases&label=release" alt="Release"></a> <img src="https://img.shields.io/badge/Windows-x64-blue" alt="Windows x64"> <img src="https://img.shields.io/badge/.NET-8-512BD4" alt=".NET 8"> <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="MIT"></a></p>
<p align="center">English · <a href="README.zh-CN.md">简体中文</a></p>

> Unofficial community project. v0.1.5 is an early public preview, intended for GR801 with ASUS CyberView Portal 1.0.5. Other devices, firmware and software versions are not verified.

![main-en](C:\Users\ZhangSanbao\Desktop\CronoxWallpaperManager-v0.1.5-GitHub\assets\screenshots\main-en.png)

## Features

- Import video wallpapers or link existing folders; search, preview and rename library entries without deleting the original videos.
- Create independent playlists, reorder their contents, and choose a separate playlist for rotation. Use Ctrl/Shift to select multiple items.
- Sequential or shuffle rotation, with an upcoming wallpaper indicator in sequential mode.
- Local FFmpeg conversion with reusable validated caches, batch conversion, progress and cancellation.
- Restore playback state, tray operation, optional launch at sign-in and automatic CyberView connection/switching.
- Dark interface, English and Simplified Chinese, live language switching.

![settings-en](C:\Users\ZhangSanbao\Desktop\CronoxWallpaperManager-v0.1.5-GitHub\assets\screenshots\settings-en.png)

## Download and requirements

Download the Windows x64 ZIP from [Releases](https://github.com/ZhangSanbaoo/CronoxWallpaperManager/releases). Extract the entire archive into a trusted writable folder. Do not run the EXE from inside the ZIP.

- Windows x64 and the ROG Cronox GR801 LCD, with ASUS CyberView Portal 1.0.5 installed.
- FFmpeg and FFprobe. Install from [FFmpeg downloads](https://ffmpeg.org/download.html), put trusted `ffmpeg.exe` and `ffprobe.exe` in the application's `tools/` folder, or make them available on PATH. The software can also search the CyberView installation. For example, `winget install --id Gyan.FFmpeg --exact`.
- Administrator access: CWM requests elevation on launch. The self-contained release does not require a separate .NET SDK installation.

Neither CyberView nor FFmpeg binaries are distributed with CWM.

## Quick start

1. Run `CronoxWallpaperManager.exe` and approve UAC. Click **Launch CyberView** and connect to the local compatibility (debug) mode. If standard CyberView is already running, enable automatic switching in Settings or exit it completely, including the tray instance.
2. Import videos or link a folder. Select one or more entries and pre-convert them using the default local FFmpeg engine. Choose a single wallpaper and apply it to the display.
3. Create a playlist, switch to All Wallpapers, select entries and add them to the current playlist. Switch to the current playlist view to reorder or remove members.
4. In Auto Rotation, choose the rotation playlist, interval and sequential/shuffle mode, then start rotation. Settings can restore the last wallpaper, playlist, mode and running state on restart.

## Startup and compatibility mode

Enable launch at startup in Settings to register a highest-privilege Windows sign-in task. CWM can start minimized to the tray. With auto-connect, auto-launch and automatic switching enabled, it can close a standard CyberView instance and relaunch it with the local debug interface. If graceful exit fails, switching may terminate the verified CyberView process; this can interrupt vendor tasks. CWM does not change ASUS scheduled tasks. Disable CWM startup before moving or removing its installation.

## Conversion and safety

The default local engine produces centered 1440×346 H.264 High / Level 3.2, yuv420p video without audio, up to 60 FPS, with a 20 MiB output limit. It validates input and output by decoding. Native ASUS conversion is experimental; it may encounter errors and cannot reliably cancel an in-flight vendor task. Canceling a USB transfer may likewise only stop CWM's wait. If instructed, fully exit CyberView and relaunch before continuing; do not bypass pending-task protection.

CWM uses the local Electron CDP interface at `127.0.0.1:9222`. It is unauthenticated. Never expose or forward the port; use only a trusted PC and trusted FFmpeg binaries (child processes may inherit elevation). Avoid simultaneous conversions in CyberView. API success does not prove the LCD is displaying the file. If even official wallpapers show a black screen, stop transfers, check the official software, and if needed shut down the PC normally and fully disconnect power before restarting. The underlying cause of the previously observed black screen is not established.

## Data and upgrades

The portable folder stores `config.json`, `wallpapers/`, `cache/`, `logs/` and optional `tools/`. Back up these files before updating. With both apps closed, copy the config, wallpapers and known-good cache into the new installation; retain linked source paths. Reconvert invalid or missing caches. Removing an entry from CWM does not delete its original file; removing a playlist member does not remove the library entry.

## Build from source

Install the .NET 8 SDK, clone this repository and run `build.cmd`. Output: `dist/CronoxWallpaperManager/`. The GitHub Actions Windows workflow also builds a downloadable artifact. For source changes and verification notes, see [CHANGELOG.md](CHANGELOG.md).

## Feedback and license

Report reproducible issues in [GitHub Issues](https://github.com/ZhangSanbaoo/CronoxWallpaperManager/issues), including CWM/CyberView version and sanitized logs. Do not post private media, personal paths or credentials. See [SECURITY.md](SECURITY.md) for security reports.

Developed by **Zhang Sanbao (张三包)**. Source licensed under [MIT](LICENSE). See [third-party notices](THIRD-PARTY-NOTICES.md). Not affiliated with or endorsed by ASUS or ROG.
