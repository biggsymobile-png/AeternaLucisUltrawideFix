# Aeterna Lucis Ultrawide Fix

A MelonLoader mod that makes **Aeterna Lucis** (Steam, IL2CPP, Unity 6) play properly on ultrawide screens (21:9, 32:9, any resolution).

Written from scratch. It does not scan the game's UI every frame. Instead it hooks the game's own aspect-ratio system (`ViewportAspectRatio`) with Harmony and reacts only when something changes.

## What it does

- **Full-width gameplay.** It sets the game's own target aspect to your screen's, so the game removes its 16:9 black bars and handles the wider view and ProCamera2D itself.
- **Correct UI size.** The game's canvases scale from screen width, which zooms every menu in on wide screens. The mod switches them to scale from height, so they keep their intended 16:9 size.
- **Full-screen effects reach the edges.** Fades, black screens, dims, flashes and banners are widened. Text, artwork and HUD keep their placement. The mod only changes anchors, so the game's own UI animations still work.
- **16:9 with black bars in menus.** The main menu, pause menu and in-game menus (map, progress and so on) use a cloud backdrop built only for 16:9. While they are open the mod turns the game's own bars back on, and gameplay returns to full width afterwards.
- **Steadier frame times.** There is no per-frame scanning, and the game's GPU-timing-driven dynamic resolution is kept off by default.

## Install

**Easy way:** run `AeternaLucisUltrawideFix-Installer.exe` from the [Releases](../../releases) page. It finds the game through Steam, checks that MelonLoader is installed, backs up any existing copy of the mod and copies it into `Mods`.

- `AeternaLucisUltrawideFix-Installer.exe --uninstall` disables the mod.
- `AeternaLucisUltrawideFix-Installer.exe "D:\path\to\Aeterna Lucis"` uses a specific game folder.

**Manual way:**
1. Install [MelonLoader](https://github.com/LavaGang/MelonLoader) 0.7 or newer into the game folder, run the game once, then close it.
2. Copy `AeternaLucisUltrawide.dll` into `<game>\Mods\`.

## Settings

These are created on first launch in `<game>\UserData\MelonPreferences.cfg` under `[AeternaLucisUltrawide]`.

| Setting | Default | What it does |
|---|---|---|
| `ResolutionWidth` / `ResolutionHeight` | 0 | Forces a resolution at startup (0 = leave the game's). |
| `FullscreenMode` | Keep | Used with a forced resolution: `Borderless`, `Exclusive`, `Windowed` or `Keep`. |
| `ViewportAspect` | 0 | Caps the playfield aspect (0 = match the screen). For example, `2.3889` gives 21:9 on a 32:9 screen. |
| `HeightBasedUIScale` | true | Scales menus and HUD from height, which fixes zoomed-in menus. |
| `MainMenuBars` | true | Uses 16:9 with black bars on the main and pause menus. |
| `InGameMenuBars` | true | Also uses 16:9 with black bars in the in-game menus. |
| `WidenBackgrounds` | true | Stretches full-screen fills to the full width. |
| `ArtworkMode` | Fill | Full-screen artwork: `Fill`, `Stretch` or `Keep16x9`. |
| `HudToScreenEdges` | false | Moves edge-anchored UI out to the screen edges. |
| `ForceBackground` / `Exclude` | | Object names or paths (from UnityExplorer) to always widen, or never touch. |
| `DisableDynamicResolution` | true | Keeps dynamic resolution off for even frame pacing. |
| `RescanInterval` | 0 | Overrides the game's UI rescan interval (0 = keep the game's). |
| `TargetFrameRate` | 0 | Forces a frame-rate cap (0 = leave the game's). |
| `DebugLog` | false | Logs every UI object the mod changes. |

## Build

You need the .NET 8 SDK and the game with MelonLoader installed and run once, so that `MelonLoader\Il2CppAssemblies` exists.

```
dotnet build AeternaLucisUltrawide.csproj -c Release -p:GameDir="D:\SteamLibrary\steamapps\common\Aeterna Lucis"
dotnet publish Installer/Installer.csproj -c Release
```

The mod is written to `bin/Release/net6.0/AeternaLucisUltrawide.dll`. The single-file installer is written to `Installer/bin/Release/net8.0/win-x64/publish/` and has the mod built into it.

No game files are included in this repository.
