# Stage Suite

Client-side mods for **Stage Tour** (PC), built on [BepInEx 6](https://github.com/BepInEx/BepInEx).

| Mod | What it does |
|---|---|
| [**Highway Plus**](#highway-plus) | See further down the note highway |
| [**Visibility Plus**](#visibility-plus) | Clone Hero / Guitar Hero style glowing HOPOs, less highway flicker |

Each mod works on its own; install one or both.

> ℹ️ Tested on a single setup (Stage Tour on Unity 6000.3.19f1, BepInEx 6.0.0-be.793, 5-lane guitar, single player). Back up your game folder before installing and report problems in [Issues](https://github.com/jakequi/stage-suite/issues).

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
- The star power highway tint is stretched to match, so it still reaches the end of the highway
- The setting is saved between sessions

## Visibility Plus

Makes the highway easier to read.

- **HOPOs stand out** the way they do in Clone Hero / Guitar Hero: a bright white top and a bigger glow, so you can tell them from strum notes at a glance (star power HOPOs included).
- **Strum notes** get a subtle dark ring around the cap, for extra contrast with HOPOs.
- **Less highway flicker:** multisample anti-aliasing (MSAA) on the two highway cameras only (the stage is left untouched) and sharper texture filtering in the distance.

Everything is controlled by one **HOPO Glow** slider:

| HOPO Glow | Effect |
|---|---|
| **1.0** | Vanilla: every effect off |
| **1.1 – 1.5** | Glow fades in; white cap, strum rings and anti-flicker on |
| **1.5 – 2.0** | Glow keeps getting stronger, up to double |

Changes apply instantly, even to notes already on the highway. Visual only: note timing, hit windows and scoring are untouched.

| Before (vanilla) | After |
|---|---|
| ![Vanilla notes, close-up](docs/visibility-before-zoom.jpg) | ![Visibility Plus notes, close-up](docs/visibility-after-zoom.jpg) |
| ![Vanilla highway](docs/visibility-before.jpg) | ![Visibility Plus highway](docs/visibility-after.jpg) |

*Same song, same moment (0:17). The four upper notes are HOPOs; the bottom one is a strum note.*

### Features

- **HOPO Glow** slider in the player profile settings panel and the in-song pause menu (under Highway Plus's sliders if installed)
- Every part can be tuned or turned off in the config file

## Installation

1. **Install BepInEx 6 (IL2CPP, x64).**
   Download `BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793+dbc82f0.zip` from the
   [BepInEx bleeding-edge builds](https://builds.bepinex.dev/projects/bepinex_be) page and extract it into your Stage Tour folder, the one containing `StageTour.exe`.
   (To find it in Steam: right-click Stage Tour → *Manage* → *Browse local files*.)
2. **Run the game once** and wait at the main menu, then quit. The first launch takes a few minutes while BepInEx generates its files; later launches are normal.
3. **Install the mods.** Download `HighwayPlus-v1.0.0.zip` and/or `VisibilityPlus-v1.0.0.zip` from [Releases](https://github.com/jakequi/stage-suite/releases) and extract them into the same Stage Tour folder. You should end up with:
   ```
   Stage Tour/
   ├─ StageTour.exe
   └─ BepInEx/
      └─ plugins/
         ├─ HighwayPlus/
         │  └─ HighwayPlus.dll
         └─ VisibilityPlus/
            └─ VisibilityPlus.dll
   ```
4. Launch the game. Open your player panel → profile settings: **Highway Length** and **HOPO Glow** appear under **Track Speed**.

> Upgrading from a test build? Delete `BepInEx/plugins/HopoPlus/` if you have it, so it doesn't load alongside Visibility Plus.

## Usage

- **Menus:** player panel → profile settings → **Highway Length** (1.0 – 2.5).
- **During a song:** pause. The pause menu has **Track Speed** and **Highway Length** sliders under the usual buttons.
- **Keyboard:** **F9** shorter, **F10** longer (only while a highway is on screen).
- **Visibility Plus:** the **HOPO Glow** slider sits in the same two places (profile settings and pause menu).

## Configuration

The config files are created on first launch.

### Highway Plus: `BepInEx/config/local.stagetour.highwayplus.cfg`

| Section | Key | Default | Description |
|---|---|---|---|
| `Highway` | `LengthMultiplier` | `2.0` | How far ahead you can see. `1` = vanilla, max `2.5`. |
| `Highway` | `VisibleCutoffScreenY` | `0` | Override: exact screen height (0 = bottom, 1 = top) where the highway fades out. `0` = use `LengthMultiplier`. Vanilla is ≈ `0.58`. |
| `Highway` | `FarEndMargin` | `0.04` | Part of the highway model kept hidden at its far end so its edge never shows. |
| `Hotkeys` | `Enabled` | `true` | Turn the keyboard shortcuts on or off. |
| `Hotkeys` | `ShorterKey` / `LongerKey` | `120` / `121` | [Windows virtual-key codes](https://learn.microsoft.com/windows/win32/inputdev/virtual-key-codes). The defaults are F9 / F10. |
| `Debug` | `VerboseLogging` | `false` | Log extra detail to `BepInEx/LogOutput.log`. |

### Visibility Plus: `BepInEx/config/local.stagetour.visibilityplus.cfg`

| Section | Key | Default | Description |
|---|---|---|---|
| `General` | `HopoGlow` | `1.5` | Same as the in-game slider. `1.0` = vanilla, up to `2.0`. |
| `HOPO` | `WhiteCap` | `true` | White top on HOPOs. |
| `HOPO` | `CapSize` | `0.62` | Size of the white top relative to the note. |
| `HOPO` | `GlowScale` | `1.6` | Size of the extra HOPO glow relative to the game's own glow. |
| `Strum` | `DarkRing` | `true` | Dark ring around strum-note caps. |
| `Strum` | `RingOpacity` | `0.85` | How dark the ring is. |
| `Highway` | `MSAA` | `4` | Anti-aliasing samples for the highway: `1` (off), `2`, `4` or `8`. Higher = less flicker, more GPU load. |
| `Highway` | `BeatlineThickness` | `1.0` | Beat-line thickness multiplier. Slightly thicker lines (e.g. `1.25`) flicker less in the distance. |
| `Dev` | `ScreenshotHotkey` | `false` | Developer tool for the before/after screenshots in this README (F11 / F12). |
| `Debug` | `VerboseLogging` | `false` | Log extra detail to `BepInEx/LogOutput.log`. |

## Uninstalling

- **One mod:** delete its folder in `BepInEx/plugins/` (`HighwayPlus/` or `VisibilityPlus/`).
- **Everything:** delete `BepInEx/`, `dotnet/`, `winhttp.dll`, `doorstop_config.ini` and `changelog.txt` from the game folder, or use Steam's *Verify integrity of game files*.

## Known issues / notes

- Only tested with 5-lane guitar in single player. Drums, gamepad lanes and multiplayer layouts should work but haven't been tested.
- The pause-menu sliders are copies of the profile panel's slider, so they may not perfectly match the pause menu's styling.
- A Track Speed change made from the pause menu may not be saved to your profile. If it's gone after you restart the game, set it again from the profile settings panel.
- Visibility Plus's anti-aliasing costs some GPU time. If your frame rate drops, set `MSAA` to `2` or `1`.
- The extra sliders are copies of the game's own sliders, so their styling may differ slightly from the menu around them.
- A game update can break the mods. If the game misbehaves after an update, remove the plugin and check for a new release.
- Visual only, but play online or in parties with mods installed at your own discretion.

## Building from source

Requirements: .NET 6+ SDK and a Stage Tour install with BepInEx already set up and launched once, so that `BepInEx/interop` exists.

```sh
dotnet build HighwayPlus -c Release -p:GameDir="C:\Path\To\Stage Tour"
dotnet build VisibilityPlus -c Release -p:GameDir="C:\Path\To\Stage Tour"
```

Each DLL is written to `<Mod>/bin/Release/net6.0/` and, if the game folder is found, copied into `BepInEx/plugins/<Mod>/`. The game's own assemblies are referenced from your install and are never committed to this repo.

## Disclaimer

This is an unofficial fan project. It is not affiliated with or endorsed by RedOctane Games. *Stage Tour* and related names are the property of their respective owners.
