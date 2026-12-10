# Stage Suite

Client-side mods for **Stage Tour** (PC), built on [BepInEx 6](https://github.com/BepInEx/BepInEx).

> ⚠️ **Beta.** Tested on a single setup (Stage Tour on Unity 6000.3.19f1, BepInEx 6.0.0-be.793, 5-lane guitar, single player). Back up your game folder before installing and report problems in [Issues](https://github.com/jakequi/stage-suite/issues).

## Highway Plus

Lets you see further down the note highway.

Stage Tour draws a ~70-unit highway but hides everything above roughly 58% of the screen, so you only ever see the first ~21 units of it. Highway Plus moves that cut-off further up the screen. Nothing else is touched: the camera, highway model, note spawning, track speed, hit windows, calibration and scoring all stay vanilla.

| Setting | Effect |
|---|---|
| **1.0** | Vanilla |
| **2.0** | See twice as far ahead |
| **2.5** | Maximum (the end of the game's highway model) |

| Before (vanilla, 1.0) | After (2.5) |
|---|---|
| ![Vanilla highway](docs/highway-before.jpg) | ![Highway Plus at 2.5x](docs/highway-after.jpg) |

*Same song, a fraction of a second apart.*

### Features

- **Highway Length** slider in the player profile settings panel, directly under **Track Speed**
- **Track Speed** and **Highway Length** sliders in the in-song pause menu; changes apply as soon as you resume
- **F9 / F10** keyboard shortcuts to shorten / lengthen the highway mid-song
- The setting is saved between sessions

## Installation

1. **Install BepInEx 6 (IL2CPP, x64).**
   Download `BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793+dbc82f0.zip` from the
   [BepInEx bleeding-edge builds](https://builds.bepinex.dev/projects/bepinex_be) page and extract it into your Stage Tour folder, the one containing `StageTour.exe`.
   (To find it in Steam: right-click Stage Tour → *Manage* → *Browse local files*.)
2. **Run the game once** and wait at the main menu, then quit. The first launch takes a few minutes while BepInEx generates its files; later launches are normal.
3. **Install Highway Plus.** Download `HighwayPlus-v0.1.0-beta.zip` from [Releases](https://github.com/jakequi/stage-suite/releases) and extract it into the same Stage Tour folder. You should end up with:
   ```
   Stage Tour/
   ├─ StageTour.exe
   └─ BepInEx/
      └─ plugins/
         └─ HighwayPlus/
            └─ HighwayPlus.dll
   ```
4. Launch the game. Open your player panel → profile settings, and **Highway Length** appears under **Track Speed**.

## Usage

- **Menus:** player panel → profile settings → **Highway Length** (1.0 – 2.5).
- **During a song:** pause. The pause menu has **Track Speed** and **Highway Length** sliders under the usual buttons.
- **Keyboard:** **F9** shorter, **F10** longer (only while a highway is on screen).

## Configuration

Settings are stored in `BepInEx/config/local.stagetour.highwayplus.cfg`. The file is created on first launch.

| Section | Key | Default | Description |
|---|---|---|---|
| `Highway` | `LengthMultiplier` | `2.0` | How far ahead you can see. `1` = vanilla, max `2.5`. |
| `Highway` | `VisibleCutoffScreenY` | `0` | Override: exact screen height (0 = bottom, 1 = top) where the highway fades out. `0` = use `LengthMultiplier`. Vanilla is ≈ `0.58`. |
| `Highway` | `FarEndMargin` | `0.04` | Part of the highway model kept hidden at its far end so its edge never shows. |
| `Hotkeys` | `Enabled` | `true` | Turn the keyboard shortcuts on or off. |
| `Hotkeys` | `ShorterKey` / `LongerKey` | `120` / `121` | [Windows virtual-key codes](https://learn.microsoft.com/windows/win32/inputdev/virtual-key-codes). The defaults are F9 / F10. |
| `Debug` | `VerboseLogging` | `false` | Log extra detail to `BepInEx/LogOutput.log`. |

## Uninstalling

- **Highway Plus only:** delete `BepInEx/plugins/HighwayPlus/`.
- **Everything:** delete `BepInEx/`, `dotnet/`, `winhttp.dll`, `doorstop_config.ini` and `changelog.txt` from the game folder, or use Steam's *Verify integrity of game files*.

## Known issues / notes

- **Beta:** only tested with 5-lane guitar in single player. Drums, gamepad lanes and multiplayer layouts should work but haven't been tested.
- The pause-menu sliders are copies of the profile panel's slider, so they may not perfectly match the pause menu's styling.
- A Track Speed change made from the pause menu may not be saved to your profile. If it's gone after you restart the game, set it again from the profile settings panel.
- A game update can break the mod. If the game misbehaves after an update, remove the plugin and check for a new release.
- Visual only, but play online or in parties with mods installed at your own discretion.

## Building from source

Requirements: .NET 6+ SDK and a Stage Tour install with BepInEx already set up and launched once, so that `BepInEx/interop` exists.

```sh
cd HighwayPlus
dotnet build -c Release -p:GameDir="C:\Path\To\Stage Tour"
```

The DLL is written to `HighwayPlus/bin/Release/net6.0/` and, if the game folder is found, copied into `BepInEx/plugins/HighwayPlus/`. The game's own assemblies are referenced from your install and are never committed to this repo.

## Disclaimer

This is an unofficial fan project. It is not affiliated with or endorsed by RedOctane Games. *Stage Tour* and related names are the property of their respective owners.
