# Game Repository Instructions

Before designing or editing in this repository, read:

1. This repository's `README.md`, relevant project and source files, and every
   applicable local `AGENTS.md` from the root to each target directory.
2. `../AlvorKit/docs/GameRepositoryInstructions.md`.
3. Every topic policy routed by that shared game guide for the intended paths
   and operation. Read `../AlvorKit/AGENTS.md` and applicable scoped AlvorKit
   instructions before designing a solution that changes AlvorKit.

Repeat the preflight if the solution scope expands. Do not assume another
sibling game repository exists.

## Local Overrides

- Use `src/` for the game, `lib/` for independently consumable pure-C# format and audio libraries (`DoomRE.Wad`, `DoomRE.Audio`), and `scripts/` for the development launcher (`DoomRE.Dev`), standalone packager (`DoomRE.Package`), and verification suites (`DoomRE.DemoVerify`, `DoomRE.NetVerify`, `DoomRE.AudioVerify`).
- Scope hierarchy is **`App -> World -> Level`** (`AppScope` / `AppLoaderScope`, `WorldScope` / `WorldLoaderScope`, `LevelScope` / `LevelLoaderScope`). Scope identity lives in `Layer/Scope/`, Vulkan resource owners (`AppVk`, `WorldVk`, `LevelVk`) and symmetric loaders/unloaders live in `Layer/`.
- Keep pure WAD discovery, settings, and game identity in `DoomRE.App`, shared Vulkan 1.3 indexed presentation (`AppVulkanPresenter`), `AppAudio`, persisted settings/controls, and WAD graphic caches in `DoomRE.App.Frontend`, pure fixed-point math, tables, actor/state catalogs, `TicCmd`, saves, demos, intermission, and finale state in `DoomRE.World`, pure AlvorKit ECS (`LevelEntArena`, `ILevelComponents`), 35 Hz deterministic simulation, collision, specials, combat, and AI in `DoomRE.Level`, limit-removed software BSP/HUD/automap rendering, input, and audio driving in `DoomRE.Level.Frontend`, and states/lifecycle/classic menus in `DoomRE.Menus`.
- Preserve 4-player lockstep `TicCmd` determinism across `DoomRE.World` and `DoomRE.Level` so multiplayer (`DoomRE.Protocol`, `DoomRE.Net`) layers cleanly without altering pure simulation rules.
- Create inspectable game lifetimes through `InjectorScopeGraph` with symmetric `*Loader` / `*FrontendLoader` and `*FrontendUnloader` / `*Unloader` runs. End active level, world, and app scopes cleanly on transition and exit.
- Keep the development (`scripts/DoomRE.Dev`) and release (`src/DoomRE`) clients on the same `RootLoadState` boot path. Attach `BridgeSetup` and `AlvorKit.Bridge.Generator` in `DoomRE.Dev`.
- Never commit copyrighted DOOM WAD files, demos, or save files.
- Use `Ent` / `Ents` for all repository-owned prose, types, and identifiers per AlvorKit rules.
