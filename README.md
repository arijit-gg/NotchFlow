# NotchFlow

A lightweight, native Windows **Dynamic Island / Notch** app inspired by NotchPixel — built with pure C# + WPF + WinRT (`~134 KB`, zero external dependencies).

## Quick Start
- **Double-click** [`Launch NotchFlow.bat`](Launch%20NotchFlow.bat) or run `dist\NotchFlow.exe`.
- To rebuild from source: `powershell -ExecutionPolicy Bypass -File .\build.ps1 -Run`

## Features
- **Screen Notch & Floating Island modes** with smooth concave top shoulders and spring-eased hover expansion.
- **macOS Liquid Glass Dock:** Automatically hides the Windows taskbar while NotchFlow is running and replaces it with a centered, live-blurred Liquid Glass dock featuring pinned taskbar apps, running app dots, Start/Applications launcher, Trash (empty/full), hover magnification wave, launch bounce animations, floating tooltips, and fullscreen auto-hide. Restores the real Windows taskbar whenever toggled off or when NotchFlow exits.
- **5 Visual Themes:** Liquid Glass, Obsidian, Graphite, Acrylic, and Pastel Dusk.
- **Universal Now Playing + Synced Lyrics:** Reads real Windows media sessions (Spotify, YouTube in Chrome/Brave/Edge, Apple Music, VLC) with album art, ambient glow, interactive seek bar, live CoreAudio equalizer bars, and synced lyrics via LRCLIB.
- **Game Barrel (Game Drawer):** Side-peeking rotating revolver cylinder game launcher (`Ctrl + Alt + L` or edge handle) with drag-to-spin momentum, mechanical click sound, auto-scan for Steam/Epic/GOG, local cover art, quick filter ring (`All` / `Favorites` / `Recent`), live CPU/RAM stats badge, theme sync, click-outside-to-close, and built-in settings.
- **Game Strip & Fullscreen Auto-Hide:** Compact top-center overlay showing live CPU, RAM, GPU usage/temp (NVIDIA), battery, mic state, and active track during fullscreen apps or games.
- **System Controls & Global Mic Mute:** Volume slider, 1-click default audio output switcher, global microphone mute across all capture devices with call/mute timer, quick actions (Screenshot, Wi-Fi, Bluetooth, Night Light, Sound, Task Manager, Lock PC), and pinned launcher.
- **Live Wallpaper:** Plays looping video wallpapers (`.mp4`, `.wmv`, `.mov`, `.avi`) behind desktop icons using hardware-accelerated `MediaElement`, with mute, volume control, and **Pause in fullscreen apps** enabled by default (so CPU/GPU usage drops to ~0% while gaming).
- **Live Weather & Clock:** Powered by Open-Meteo (no API key needed) with city search in Settings.

## Global Hotkeys
| Shortcut | Action |
|---|---|
| `Ctrl + Alt + N` | Open / Close (Pin) Island |
| `Ctrl + Alt + M` | Global Microphone Mute |
| `Ctrl + Alt + G` | Toggle Game Strip |
| `Ctrl + Alt + L` | Open / Close Game Barrel |

## Settings & Data
- All settings are stored locally in `%APPDATA%\NotchFlow\config.json`.
- Right-click the **NotchFlow** system tray icon anytime to toggle modes, switch themes, open Settings, or quit.
