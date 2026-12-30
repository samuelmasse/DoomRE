<p align="center">
  <img src="res/Icon.png" alt="DoomRE" width="128" />
</p>

<h1 align="center">DoomRE</h1>

<p align="center">
  <a href="https://github.com/samuelmasse/DoomRE/actions/workflows/ci.yml"><img src="https://github.com/samuelmasse/DoomRE/actions/workflows/ci.yml/badge.svg" alt="CI" /></a>
  <img src="https://img.shields.io/badge/.NET-11-512BD4" alt=".NET 11" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-blue" alt="MIT License" /></a>
</p>

DoomRE is a C# / .NET 11 reimplementation of vanilla DOOM v1.9 built on [AlvorKit](https://github.com/samuelmasse/AlvorKit).

It runs The Ultimate DOOM, DOOM II, Final DOOM (TNT Evilution and The Plutonia Experiment), Freedoom, and custom `--file` PWADs with bit-exact vanilla v1.9 demo sync across all 132 official maps. Sync is verified against all 13 built-in IWAD demos and 6 full-game DSDA TAS runs (94 maps, 90,034 tics).

This repository contains no DOOM game assets. Supply your own legally owned IWADs (`DOOM.WAD`, `DOOM2.WAD`, `PLUTONIA.WAD`, `TNT.WAD`) or [Freedoom](https://freedoom.github.io/).

| Classic renderer (320x200 software BSP)                 | Modern renderer (Vulkan 1.3 Hor+ widescreen, `F5`)             |
| :------------------------------------------------------ | :------------------------------------------------------------- |
| ![E1M1 Classic Renderer](docs/images/e1m1-classic.png)  | ![E1M1 Modern Vulkan Renderer](docs/images/e1m1-modern.png)    |
| **DOOM II gameplay (`MAP11`, v1.9 demo playback)**      | **Custom DOOM-styled `AlvorKit.UI` settings**                  |
| ![DOOM II MAP11 Gameplay](docs/images/doom2-combat.png) | ![Modern Video and Gameplay Menu](docs/images/modern-menu.png) |

https://github.com/user-attachments/assets/367dc261-9d6b-4329-85ee-63d3434c7a9f

_Ultimate DOOM Episode 1 vanilla v1.9 TAS (`ep1x308.lmp`) playing back with live `F5` switches between Modern Vulkan 1.3 and Classic `320x200`, GPU screen-melt wipes, and live audio._

## Engine and features

### Simulation

The simulation runs headless at 35 Hz using 16.16 fixed-point math, 32-bit binary angle tables, vanilla `P_Random`/`M_Random`, and AlvorKit's typed ECS (`LevelEntArena`). It implements all 9 weapons (including BFG tracers), all DOOM 1 and DOOM II monsters and bosses, linedef specials 1 to 141, sector specials 1 to 17, Nightmare respawns, MAP30 telefragging, 64-bit-safe saves (`doomsav0..5.dsg`), and `.lmp` demo playback and recording (`--record`).

### Classic and modern Vulkan renderers

Both renderers stay loaded at the same time so pressing `F5` (or changing Renderer in Options) switches between them on the spot without reloading.

- Classic renders the limit-removed 320x200 8-bit software BSP framebuffer through `DoomPresent.slang` with WAD-patch menus, classic status bar, and pixel automap.
- Modern renders directly in Vulkan 1.3 at native window resolution, Hor+ widescreen, and uncapped interpolated framerate. It keeps the same WAD textures, `PLAYPAL`/`COLORMAP` lighting, fake contrast, Spectre fuzz, GPU screen-melt wipes, vector automap, and custom DOOM-styled `AlvorKit.UI` menus.
- If a Steam `DOOM + DOOM II` installation is present, Modern mode also picks up `extras.wad` automatically for Andrew Hulshult's IDKFA / Ogg music, widescreen title/intermission/status bar art, and `DSSECRET`. Loaded PWADs still take priority over remaster art, and the music mode can be switched live in Sound Volume.

### Audio

`DoomRE.Audio` is a standalone C# library with a DMX PCM decoder (using native lump sample rates), a `MUS` and SMF MIDI parser, and an 18-voice 49.7 kHz `GENMIDI` OPL2 FM synthesizer. In-game audio feeds a 16-channel spatial mixer over `AlvorKit.Audio`, alongside Ogg Vorbis streaming when remaster music is active.

### Frontend and multiplayer

The frontend covers the classic attract loop, DOOM 1 animated `WIA*` intermission maps, Cast Call, inline save-slot naming, runtime IWAD switching, live keybind remapping, persisted window layout, and the 80x25 CP437/ANSI `ENDOOM` screen on exit.

Multiplayer (`DoomRE.Protocol` and `DoomRE.Net`) supports 2 to 4 players over star-topology host-relayed UDP lockstep with `BACKUPTICS = 12`, retransmit recovery, `--extra-tic`, per-tic consistency checks, Co-op, Deathmatch 1.0 and 2.0 (`--alt-death`), in-place player respawning, `\` Co-op spy view, `T` chat, and Co-op / Deathmatch intermission scoreboards.

## Vanilla v1.9 accuracy and TAS verification

A vanilla DOOM `.lmp` demo does not save player positions, health, or monster states. It only stores raw player inputs (forward, strafe, turn, and buttons) at 35 Hz. If a single `P_Random` call happens out of order, a 16.16 fixed-point calculation rounds one unit differently, or a linedef triggers a tic late, the run diverges and desyncs permanently.

Short attract demos only cover basic movement and combat, so DoomRE is also verified against 6 full-game DSDA tool-assisted speedruns (TAS) recorded on original DOS DOOM v1.9. Those runs cover all 4 episodes of The Ultimate DOOM plus both 30-map and 32-map DOOM II campaigns (94 maps, 90,034 tics total), and they deliberately push vanilla engine edge cases like wallrunning, strafe50, linedef skips, monster infighting, and frame-exact exits.

For all 13 built-in IWAD demos and all 6 full-game TAS runs, `DoomRE.DemoVerify` checks the exact vanilla v1.9 state on the final tic: episode, map, game state, tic count, 16.16 fixed-point `(X, Y, Z)` position, 32-bit facing angle, health, kill count, and the `P_Random` index (`0..255`). The same suite runs headlessly on `DoomRE.Level` alone (all 6 full-game TAS runs finish in under 5 seconds) and end-to-end through the offscreen Vulkan client (`DoomRE.Dev --time-demo`), alongside save/load determinism checks that verify reloading mid-level produces identical future tics.

You can also watch any of these vanilla v1.9 TAS runs live in Classic or Modern Vulkan mode at `1x` to `64x` speed with `DoomRE.TasWatch`.

| Campaign                  | Demo           | Maps cleared |   Tics | Vanilla v1.9 sync |
| :------------------------ | :------------- | -----------: | -----: | :---------------- |
| Ultimate DOOM Episode 1   | `ep1x308.lmp`  |            8 |  9,272 | Bit-exact         |
| Ultimate DOOM Episode 2   | `ep2x228.lmp`  |            8 |  7,721 | Bit-exact         |
| Ultimate DOOM Episode 3   | `e3dq-255.lmp` |            8 |  9,605 | Bit-exact         |
| Ultimate DOOM Episode 4   | `e4dq-215.lmp` |            8 |  8,276 | Bit-exact         |
| DOOM II 30-Map Speed      | `30uvx942.lmp` |           30 | 22,819 | Bit-exact         |
| DOOM II 32-Map All-Levels | `30uv1402.lmp` |           32 | 32,341 | Bit-exact         |

## WAD files and user data

On first run, DoomRE creates `Documents/My Games/DoomRE/`:

```text
Documents/My Games/DoomRE/
├── GameData/      drop DOOM.WAD, DOOM2.WAD, FREEDOOM1.WAD, PWADs here
├── Saves/         doomsav0.dsg .. doomsav5.dsg
├── Config.toml    optional startup configuration overrides
├── Settings.toml  gameplay, audio, and renderer settings
├── Controls.toml  keyboard, mouse, and controller bindings
└── Window.toml    persisted release window mode, monitor, VSync, and FPS caps
```

IWAD lookup checks three places in order:

1. Explicit override via `--iwad <name-or-path>`, `--game-data <dir>`, `DOOMRE_GAME_DATA`, or `Config.toml`.
2. `Documents/My Games/DoomRE/GameData/`.
3. Steam libraries via `SteamLibraryLocator` (`appmanifest_2280.acf`, `2300`, `2290`, and `libraryfolders.vdf`) on Windows, Linux, and macOS (preferring classic `base/` v1.9 WADs over `rerelease/`).

If no IWAD is found, DoomRE opens a setup screen with links to your `GameData` folder, Steam, and Freedoom, and launches automatically as soon as a `.wad` file is dropped in. When more than one IWAD (or PWAD mod) is available and `--iwad` is not passed, a startup picker lets you choose the game and optional mods. You can come back to the picker anytime with `F7` or Options -> Switch Game.

## Set up and build

Install the .NET 11 SDK and a Vulkan 1.3 driver. Clone `DoomRE` and [AlvorKit](https://github.com/samuelmasse/AlvorKit) side by side so the `../AlvorKit` reference in [Directory.Build.props](Directory.Build.props) resolves:

```text
workspace/
├── AlvorKit/
└── DoomRE/
```

`DoomRE.slnx` is gitignored and generated from the project graph:

```powershell
# Generate DoomRE.slnx
dotnet run --project ../AlvorKit/scripts/AlvorKit.Script.Solution -- --repo-root .

# Build in Release
dotnet build DoomRE.slnx -c Release

# Run the release client
dotnet run --project src/DoomRE -c Release

# Run the AlvorBridge dev client
dotnet run --project scripts/DoomRE.Dev -c Release

# Run the interactive TAS watcher
dotnet run --project scripts/DoomRE.TasWatch -c Release

# Package self-contained single-file builds into dist/<rid>/
dotnet run --project scripts/DoomRE.Package -c Release
```

## Command-line options

All options can also be configured through `Config.toml` (PascalCase keys) or `DOOMRE_*` environment variables. Run `--help` or `--dump-config` to inspect active flags and configuration layers.

| Flag                                        | Description                                                                                  |
| :------------------------------------------ | :------------------------------------------------------------------------------------------- |
| `--game-data <dir>`                         | Explicit directory containing DOOM WAD files (`DOOMRE_GAME_DATA`).                           |
| `--iwad <name-or-path>`                     | Select an IWAD (`DOOM.WAD`, `DOOM2.WAD`, `PLUTONIA.WAD`, `TNT.WAD`, `FREEDOOM1.WAD`, etc.).  |
| `--file <pwad1> [pwad2 ...]`                | Load one or more PWADs on top of the active IWAD.                                            |
| `--warp <map>`                              | Warp directly to a map (`--warp E1M1`, `--warp MAP01`, `--warp 1,1`, or `--warp 1`).         |
| `--skill <1..5>`                            | Difficulty level (1 = I'm Too Young to Die .. 5 = Nightmare!).                               |
| `--no-monsters`, `--fast`, `--respawn`      | Classic gameplay modifiers.                                                                  |
| `--deathmatch`, `--alt-death`               | Deathmatch 1.0 or Deathmatch 2.0 (30-second item respawns).                                  |
| `--play-demo <lump-or-file>`                | Play an IWAD demo lump (`DEMO1`) or external `.lmp` file at 35 Hz.                           |
| `--time-demo <lump-or-file>`                | Uncapped demo playback that logs final state and exits when done.                            |
| `--demo-speed <1..64>`                      | Tics stepped per rendered frame during `--time-demo`.                                        |
| `--record <name>`                           | Record gameplay (including intermissions and finales) to `<name>.lmp` (`Q` stops and saves). |
| `--host <2..4> [--port 5029] [--extra-tic]` | Host a 2 to 4 player UDP lockstep game as Player 1.                                          |
| `--join <ip[:port]> [--extra-tic]`          | Join a hosted UDP lockstep game as Player 2 to 4.                                            |
| `--endoom`                                  | Print the 80x25 ANSI `ENDOOM` banner even when stdout is redirected.                         |
| `--config <path>`, `--dump-config`          | Load an explicit TOML override file, or print effective configuration provenance and exit.   |

### Local or LAN multiplayer example

```powershell
# Terminal 1: Host (Player 1) on E1M1 Co-op
dotnet run --project src/DoomRE -c Release -- --iwad DOOM.WAD --host 2 --warp E1M1 --skill 3 --port 5029 --extra-tic

# Terminal 2: Client (Player 2)
dotnet run --project src/DoomRE -c Release -- --iwad DOOM.WAD --join 127.0.0.1 --port 5029 --extra-tic
```

Pass `--deathmatch` or `--alt-death` on the host for Deathmatch. Press `T` in-game to chat and `\` in Co-op to cycle spy view.

## Controls

Gameplay settings are saved in `Documents/My Games/DoomRE/Settings.toml`. All keyboard, mouse, and twin-stick controller bindings are saved in `Documents/My Games/DoomRE/Controls.toml` and core actions can be rebound in-game under Options -> Controls.

| Action                                                     | Keyboard / Mouse                                | Controller                      |
| :--------------------------------------------------------- | :---------------------------------------------- | :------------------------------ |
| Move / Strafe                                              | `W` `S` / `A` `D` (or `Up` / `Down`)            | Left Stick                      |
| Turn / Look                                                | `Left` `Right` / Mouse X                        | Right Stick                     |
| Strafe-on                                                  | `Left Alt` / `Right Alt` / Right Mouse          | -                               |
| Fire / Use                                                 | Left Mouse / `Ctrl`, `E` / `Space`              | `RT` / `R2`, `A` or `X`         |
| Weapons                                                    | `1` to `7` or Mouse Wheel                       | `LB` / `RB` or D-Pad Left/Right |
| Run                                                        | `Shift` (or Always Run in Options)              | `LT` / `L2` or `L3`             |
| Automap / Viewport size                                    | `Tab` / `-` `=`                                 | `Back` or D-Pad Up              |
| Quick save / Quick load / Chat / Spy / Switch renderer     | `F6` / `F9` / `T` / `\` / `F5`                  | -                               |
| Performance overlay (`Off` -> `Micro` -> `Compact`)        | `` ` `` (backtick)                              | -                               |
| Help / Save / Load / Sound / Switch game / Messages / Quit | `F1` / `F2` / `F3` / `F4` / `F7` / `F8` / `F10` | `Start` (Menu)                  |
| Borderless fullscreen / Toggle VSync (`Off` / `On`)        | `F11` / `F12`                                   | -                               |

## Architecture and project layout

DoomRE uses AlvorKit's `App -> World -> Level` scope hierarchy (`AppScope`, `WorldScope`, `LevelScope`), keeping deterministic simulation separate from Vulkan, audio, and windowing frontends.

```mermaid
flowchart TD
    Root["RootScope<br/>Engine loop"] --> App["AppScope<br/>App + Frontend"]
    App --> World["WorldScope<br/>World + Menus"]
    World --> Level["LevelScope<br/>Sim + Frontend"]

    App -.-> Wad["DoomRE.Wad<br/>WAD + demos"]
    App -.-> Audio["DoomRE.Audio<br/>DMX + OPL2"]
    World -.-> Net["DoomRE.Net<br/>UDP lockstep"]
```

| Path                                                                         | Purpose                                                                                                                                                                                                                          |
| :--------------------------------------------------------------------------- | :------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| [lib/DoomRE.Wad](lib/DoomRE.Wad)                                             | Pure-C# WAD/PWAD archive reader, `PLAYPAL`/`COLORMAP`, patches, textures, flats, sprites, `GENMIDI`, `.lmp` demos, map lumps, and `ENDOOM`.                                                                                      |
| [lib/DoomRE.Audio](lib/DoomRE.Audio)                                         | Pure-C# DMX decoder, `MUS`/MIDI parser, WAV codec, and 18-voice OPL2 FM synth.                                                                                                                                                   |
| [src/DoomRE.App](src/DoomRE.App)                                             | User folders, IWAD/PWAD discovery (CLI, My Games, Steam), launch flags, game identity, save paths, and app scope.                                                                                                                |
| [src/DoomRE.App.Frontend](src/DoomRE.App.Frontend)                           | Vulkan 1.3 indexed presenter, modern 3D/2D/fuzz/wipe Slang shaders and GPU asset packer, `AppAudio` mixer + Ogg streaming, Steam remaster asset loader, WAD graphic caches, and persisted settings.                              |
| [src/DoomRE.World](src/DoomRE.World)                                         | Fixed-point math, vanilla tables, actor and state catalogs, `DoomTicCmd`, demo runner, intermission and finale state machines.                                                                                                   |
| [src/DoomRE.Level](src/DoomRE.Level)                                         | AlvorKit ECS (`LevelEntArena`), 35 Hz simulation, BSP collision, combat, monster and boss AI, sector/linedef specials, and `LevelSaveCodec`.                                                                                     |
| [src/DoomRE.Level.Frontend](src/DoomRE.Level.Frontend)                       | Classic software BSP renderer and modern Vulkan 3D renderer, interpolation, classic and modern HUD/automap, cheats, input, and spatial audio driver.                                                                             |
| [src/DoomRE.Protocol](src/DoomRE.Protocol), [src/DoomRE.Net](src/DoomRE.Net) | Binary UDP wire codec (`AdditiveChecksum64`) and 2 to 4 player star-topology lockstep and chat transport.                                                                                                                        |
| [src/DoomRE.Menus](src/DoomRE.Menus)                                         | Game states (`MissingWadState`, `GamePickerState`, `DemoScreenState`, `LevelPlayState`, `IntermissionState`, `FinaleState`, `NetLobbyState`), classic WAD-patch menus, custom DOOM `AlvorKit.UI` menus, and `AppWorldLifecycle`. |
| [src/DoomRE](src/DoomRE)                                                     | Console-free release executable (`WinExe`).                                                                                                                                                                                      |
| [scripts/DoomRE.Dev](scripts/DoomRE.Dev)                                     | Dev executable with `AlvorBridge` inspection, spatial view, perf telemetry, clock controls, and actions.                                                                                                                         |
| [scripts/DoomRE.TasWatch](scripts/DoomRE.TasWatch)                           | Interactive UI launcher for watching full-game DSDA TAS runs with live `1x` to `64x` speed control.                                                                                                                              |
| [scripts/DoomRE.Package](scripts/DoomRE.Package)                             | Builds standalone self-contained single-file binaries under `dist/<rid>/` (`win-x64`, `linux-x64`, `osx-arm64`).                                                                                                                 |
| [scripts/DoomRE.DemoVerify](scripts/DoomRE.DemoVerify)                       | Headless and live-Vulkan regression suite: map sweep, built-in demos, save/load determinism, and 6 full-game DSDA TAS runs.                                                                                                      |
| [scripts/DoomRE.NetVerify](scripts/DoomRE.NetVerify)                         | 2-player UDP loopback multiplayer tests (Co-op E1M1 and Deathmatch 2.0 MAP01 lockstep, chat, respawn).                                                                                                                           |
| [scripts/DoomRE.AudioVerify](scripts/DoomRE.AudioVerify)                     | Offline DMX decoding, OPL2 440 Hz pitch/loop tests, remaster Ogg/SFX checks, and 44.1 kHz `AudioMixer` verification.                                                                                                             |

## Verification

Run the verification suites against your installed IWADs:

```powershell
# Map sweep, built-in IWAD demos, and save/load determinism
dotnet run --project scripts/DoomRE.DemoVerify -c Release

# 2-player UDP loopback Co-op and Deathmatch 2.0 tests
dotnet run --project scripts/DoomRE.NetVerify -c Release

# DMX, OPL2, remaster Ogg/SFX, and AudioMixer checks
dotnet run --project scripts/DoomRE.AudioVerify -c Release
```

`DoomRE.DemoVerify` can also download the 6 DSDA TAS files above into gitignored `out/tas/` and verify them headlessly or through the Vulkan client:

```powershell
# Download all 6 DSDA TAS files into out/tas/ and verify headless sync
dotnet run --project scripts/DoomRE.DemoVerify -c Release -- --e2e --fetch

# Run the same TAS suite through the offscreen Vulkan client (DoomRE.Dev --time-demo)
dotnet run --project scripts/DoomRE.DemoVerify -c Release -- --e2e --client

# Verify any external vanilla v1.9 .lmp file
dotnet run --project scripts/DoomRE.DemoVerify -c Release -- --tas DOOM2.WAD path/to/demo.lmp 30
```

## License and legal

DoomRE source code is licensed under the [MIT License](LICENSE).

DOOM, DOOM II, Final DOOM, and their game assets are trademarks and copyrights of id Software LLC / ZeniMax Media Inc. DoomRE is an independent engine reimplementation built on AlvorKit and includes no copyrighted game data.
