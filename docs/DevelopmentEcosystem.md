# DoomRE Development Ecosystem

Status: proposed design (not implemented yet).

This doc lays out a first-party authoring, build, and studio toolchain for DoomRE. The goal is to treat this repo like the original DOOM codebase so a standalone IWAD or a PWAD can be created, compiled, playtested, verified, and shipped from text and raw source assets without external editors.

## 1. 1993 pipeline vs DoomRE studio

In 1993, id Software did not edit binary `.wad` files by hand. They built DOOM on NeXTSTEP workstations with their own source-to-binary tools and treated `DOOM.WAD` as a build output. DoomRE already has the runtime reader (`lib/DoomRE.Wad`), 35 Hz simulation (`src/DoomRE.World`, `src/DoomRE.Level`), software BSP renderer (`src/DoomRE.Level.Frontend`), and DMX/OPL2 audio stack (`lib/DoomRE.Audio`). Adding the authoring and compiler side completes the loop.

| 1993 id Software tool    | Original role                                                     | DoomRE equivalent                                       | Existing code reused                                                             |
| :----------------------- | :---------------------------------------------------------------- | :------------------------------------------------------ | :------------------------------------------------------------------------------- |
| DoomEd (NeXTSTEP)        | 2D sector/linedef/thing editor (`.DWD` source maps)               | `DoomRE.Studio` level workspace (2D CAD + live 3D view) | `LevelBspRenderer`, `AppFrameBuffer`, `LevelAutomap`, `AlvorKit.UI.Blend`        |
| DoomBSP                  | Compiles map geometry into `NODES`/`SEGS`/`SSECTORS`              | `BspCompiler` (`lib/DoomRE.Build`)                      | `WadMapData`, `Fixed16`, `DoomTables`                                            |
| Blockmap / RMB           | Generates `BLOCKMAP` collision grid and `REJECT` LOS matrix       | `BlockmapCompiler` + `RejectCompiler`                   | `WadBlockmap`                                                                    |
| `dcolors.c`              | Generates 14 `PLAYPAL` tints and 34-band `COLORMAP`               | `ColorTableCompiler` + palette workspace                | `WadPaletteSet`, `WadColormap`                                                   |
| Lumpy / Grabber          | Quantizes art into `patch_t`, flats, sprites, `TEXTURE1`/`PNAMES` | `GraphicCompiler` + texture/sprite workspace            | `WadPatch`, `WadTextureCatalog`, `WadSpriteCatalog`, `AlvorKit.FastNoise2.Graph` |
| DMX / MIDI2MUS / GENMIDI | Compiles `.mid` to `.mus`, `.wav` to 8-bit DMX, OPL2 patch banks  | `AudioCompiler` + OPL2 audio workbench                  | `Opl2Synth`, `Opl2VoiceBank`, `MusEventParser`, `DmxSoundDecoder`, `WadGenMidi`  |
| `wadlink`                | Packs compiled lumps into a deterministic `IWAD` or `PWAD`        | `WadLinker` + `DoomRE.BuildCli`                         | `WadArchive`, `WadEndoom`, `AlvorKit.Hashing`                                    |
| Manual DOS reboot        | Copy WAD and restart the game to test                             | `AlvorBridge` hot-reload + Play From Camera             | `AlvorKit.Bridge`, `DoomRE.Dev`, `DoomRE.DemoVerify`                             |

## 2. Architecture and package split

The shipping game (`src/DoomRE`) keeps no editor or compiler dependencies. All asset encoders and map compilers live in a pure-C# library (`lib/DoomRE.Build`) shared by a headless CLI (`scripts/DoomRE.BuildCli`) and an `AlvorKit.UI.Blend` desktop studio (`scripts/DoomRE.Studio`).

```mermaid
flowchart LR
    subgraph Source["content/<project>/ (Git-friendly source tree)"]
        MAPS["maps/*.dmap.toml"]
        ART["textures/ + sprites/ + ui/"]
        PAL["palette/playpal.toml + colormap.toml"]
        AUD["audio/genmidi.toml + music/ + sfx/"]
        GAME["game.toml + demos/ + endoom"]
    end

    subgraph Build["lib/DoomRE.Build (Pure C#, incremental via AlvorKit.Hashing)"]
        COL["ColorTableCompiler"]
        GFX["GraphicCompiler + FnGraph Gen"]
        BSP["Bsp + Blockmap + Reject Compilers"]
        SFX["AudioCompiler (MUS / DMX / GENMIDI)"]
        LINK["WadLinker & Completeness Validator"]
    end

    subgraph Tools["Studio & Verification"]
        STUDIO["scripts/DoomRE.Studio (AlvorKit.UI.Blend)"]
        CLI["scripts/DoomRE.BuildCli (CI / Decompiler)"]
        DEV["scripts/DoomRE.Dev (AlvorBridge Hot-Reload)"]
        QA["DoomRE.DemoVerify + Automated Sweeps"]
    end

    WAD[("out/wads/<game>.wad\n(IWAD or PWAD)")]

    PAL --> COL --> LINK
    ART --> GFX --> LINK
    MAPS --> BSP --> LINK
    AUD --> SFX --> LINK
    GAME --> LINK
    LINK --> WAD
    STUDIO <-->|"Author & Live Preview"| Source
    STUDIO -->|"In-Process Incremental Build"| Build
    STUDIO -->|"Hot-Reload Lumps / Teleport Camera"| DEV
    CLI --> Build
    WAD --> DEV
    WAD --> QA
```

### Proposed projects

| Project                   | Role and dependencies                                                                                                                                                                                                                                                                                                                  | Purpose                                                                                                              |
| :------------------------ | :------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | :------------------------------------------------------------------------------------------------------------------- |
| `lib/DoomRE.Build`        | Pure-C# encoders and compilers (`WadWriter`, `BspCompiler`, `BlockmapCompiler`, `RejectCompiler`, `ColorTableCompiler`, `GraphicCompiler`, `AudioCompiler`, `EndoomCompiler`, `WadDecompiler`). References `DoomRE.Wad`, `DoomRE.Audio`, `AlvorKit.Hashing`, `AlvorKit.Maths`, `AlvorKit.FastNoise2.Graph`, `Tomlyn`, `StbImageSharp`. | No UI, Vulkan, or windowing dependencies. Can be tested on its own and shared across CI, CLI, and Studio.            |
| `scripts/DoomRE.BuildCli` | Headless CLI (`build`, `watch`, `validate`, `decompile`, `bsp`, `new-project`). References `DoomRE.Build`, `DoomRE.World`, `DoomRE.Level`.                                                                                                                                                                                             | CI builds, terminal iteration, and turning an existing legal WAD into an editable source folder.                     |
| `scripts/DoomRE.Studio`   | 5-workspace desktop studio (`AlvorKit.UI.Blend`, `AlvorKit.Engine.Vulkan`, `RootFileDialogs`). References `DoomRE.Build`, `DoomRE.App.Frontend`, `DoomRE.Level.Frontend`, `AlvorKit.Engine.UI.Blend`, `AlvorKit.Engine.Loop`, and the `AlvorKit.Bridge` client.                                                                        | Reuses `LevelBspRenderer`, `AppVulkanPresenter`, `Opl2Synth`, and `AlvorKit.Audio` so previews match in-game output. |

## 3. Source project layout (`content/<project>/`)

Binary `.wad` files do not diff or merge well in Git. Each game or PWAD lives in a text-and-asset folder that compiles deterministically into `out/wads/<name>.wad`:

```text
content/<project>/
├── game.toml                    # IWAD or PWAD, base IWAD (if PWAD), mode, episode/map table
├── palette/
│   ├── playpal.toml             # 256 base RGB colors + pain/pickup/radsuit tint curves -> PLAYPAL
│   └── colormap.toml            # 32 light-falloff bands (dcolors RGB / OKLab / tint fog) -> COLORMAP
├── textures/
│   ├── patches/                 # RGBA PNGs (quantized on build) + optional .toml metadata
│   ├── flats/                   # 64x64 PNGs -> F_START..F_END + animated flat groups
│   ├── procedural/              # AlvorKit FastNoise2 (FnGraph) recipes -> flats, skies, walls
│   ├── textures.toml            # Composite wall textures (width, height, layered PNAMES + X/Y offsets)
│   └── animations.toml          # Switch pairs (SW1*/SW2*) and wall/flat animation cycle checks
├── sprites/
│   └── <4CHAR>/                 # e.g. POSS/, TROO/, PISG/
│       ├── sprite.toml          # Left/Top pivot offsets, mirror pairs (A2A8), PSprite HUD alignment
│       └── *.png                # Source sprite art (alpha -> transparent posts)
├── ui/
│   ├── screens/                 # 320x200 PNGs -> TITLEPIC, CREDIT, HELP1/2, INTERPIC, BOSSBACK, WIMAP0..2
│   ├── statusbar/               # STBAR, STF* face frames, STKEYS*, STAMMO*
│   ├── fonts/                   # Bitmap sheets sliced into STCFN033..095, STNUM0..9, WIO*
│   └── endoom.txt               # 80x25 CP437 + 16-color VGA attributes -> ENDOOM (4,000 bytes)
├── audio/
│   ├── genmidi.toml             # 175 OPL2 2-op FM instruments (128 melodic + 47 percussion) -> GENMIDI
│   ├── music/                   # Standard MIDI (.mid) or .mus.toml -> 140 Hz MUS lumps (D_*)
│   └── sfx/                     # Source WAVs + per-sound sample rate/trim/normalize -> DMX DS* lumps
├── maps/
│   ├── E1M1.dmap.toml           # Vertices, sectors, linedefs, sidedefs, things, editor layers/bookmarks
│   └── ...
├── gameplay/
│   └── campaign.toml            # Episode list, par times, skies, music bindings, intermission/finale text
└── demos/
    └── demo1..4.lmp             # Attract-loop demos recorded from DoomRE and linked into IWAD
```

### Round-trip bootstrap (`WadDecompiler`)

Running `DoomRE.BuildCli decompile freedoom1.wad content/freedoom1` (or on any PWAD) unpacks every lump back into PNGs, WAVs, MIDIs, map files, and TOML manifests. That gives a round-trip test (`decompile` -> `build` -> verify in `DoomRE.DemoVerify`) and a concrete template for writing a new IWAD from scratch.

## 4. Compiler specs (`lib/DoomRE.Build`)

Each compiler mirrors an existing reader in `lib/DoomRE.Wad` or `lib/DoomRE.Audio` and keeps output compatible with vanilla v1.9.

### 4.1 `ColorTableCompiler`

Inverse of [WadPaletteSet.cs](../lib/DoomRE.Wad/WadPaletteSet.cs) and [WadColormap.cs](../lib/DoomRE.Wad/WadColormap.cs).

- `PLAYPAL` (14 x 768 bytes): takes 256 base RGB colors and builds palettes `1..8` (damage/berserk red), `9..12` (pickup gold), and `13` (radsuit green) from curves in `playpal.toml`.
- `COLORMAP` (34 x 256 bytes): builds light maps `0..31` (full bright to dark), map `32` (invulnerability inverse grayscale), and map `33` (all-black).
- Supports classic `dcolors` Euclidean RGB, OKLab (fewer hue jumps in dark sectors), and tinted fog fades.
- Checks that palette indices `0x70..0x7F` form a green ramp because `WadColormap` remaps `0x70..0x7F` to indigo, brown, and red (`0x60`/`0x40`/`0x20`) for Players 2 to 4.

### 4.2 `GraphicCompiler` and procedural `FnGraph` materials

Inverse of [WadPatch.cs](../lib/DoomRE.Wad/WadPatch.cs), [WadTextureCatalog.cs](../lib/DoomRE.Wad/Assets/WadTextureCatalog.cs), and [WadSpriteCatalog.cs](../lib/DoomRE.Wad/Assets/WadSpriteCatalog.cs).

- Quantization: maps RGBA PNGs to active `PLAYPAL` indices with selectable dithering (`Nearest`, `Bayer 2x2`, `Bayer 4x4`, `Floyd-Steinberg`) and an alpha threshold for transparency.
- `patch_t` encoder: emits column-post runs with DeePsea tall-patch support (`> 254px` relative `topDelta`) and column deduplication.
- Composite wall textures (`PNAMES` + `TEXTURE1`/`TEXTURE2`): deduplicates patch names, checks power-of-2 widths and non-zero heights, and warns on multi-patch two-sided midtexture (`Medusa`) setups.
- Flats (`F_START..F_END`): writes raw 64x64 (4,096-byte) row-major indexed lumps.
- Sprites (`S_START..S_END`): encodes rotation names (`A0` single-angle, `A1..A8` 8-angle, and mirrored pairs like `A2A8`).
- Procedural `FnGraph` generator: uses `AlvorKit.FastNoise2.Graph` with 4D toroidal sampling to build tiling 64x64 flats (liquids, stone, marble) and 256x128 sky panoramas quantized to `PLAYPAL`.

### 4.3 Map spatial compilers

Inverse of [WadMapData.cs](../lib/DoomRE.Wad/Map/WadMapData.cs) and [WadBlockmap.cs](../lib/DoomRE.Wad/Map/WadBlockmap.cs).

1. `BspCompiler` (`VERTEXES`, `SEGS`, `SSECTORS`, `NODES`): turns linedefs into initial segs, recursively splits into convex subsectors with a split/balance cost function, keeps floating-point split intersections before vertex snapping to cut down on slime trails, and writes node bounding boxes in `[top, bottom, left, right]` order. Includes a fast profile (`< 50 ms` for editor preview) and a release profile (deeper search for fewer splits).
2. `BlockmapCompiler` (`BLOCKMAP`): builds the 128x128 collision grid with the leading `0x0000` sentinel word per cell for vanilla `P_BlockLinesIterator` compatibility, and deduplicates identical cell lists so large maps stay inside 16-bit offsets.
3. `RejectCompiler` (`REJECT`): builds the `ceil(S * S / 8)` sector-to-sector LOS rejection table for release builds, or a fast zero-filled table during editor iteration.
4. Static map validator: checks for unclosed sectors, missing upper/lower textures on height steps, zero-length or overlapping linedefs, broken tags, missing Player 1 starts, stuck monsters, and estimates vanilla visplane (`128`) and drawseg (`256`) counts per area.

### 4.4 `AudioCompiler`

Inverse of [DmxSoundDecoder.cs](../lib/DoomRE.Audio/DmxSoundDecoder.cs), [MusSong.cs](../lib/DoomRE.Audio/MusSong.cs), and [WadGenMidi.cs](../lib/DoomRE.Wad/Assets/WadGenMidi.cs).

- DMX SFX (`DS*`): reads PCM `.wav`, downmixes to mono, resamples to 11,025 Hz or 22,050 Hz, runs optional trim/normalize, and writes unsigned 8-bit PCM with the 16-sample silence pad and 8-byte DMX format-3 header.
- MIDI to `MUS` (`D_*`): compiles Standard MIDI Files (`.mid`) onto DOOM's 140 Hz tick clock, remaps percussion channel 9 to MUS channel 15, drops unsupported meta events, and warns past the classic 64 KB MUS lump limit.
- `GENMIDI` (11,908 bytes): compiles `genmidi.toml` into the `#OPL_II#` header, 175 x 36-byte double-voice records, and 175 x 32-byte ASCII instrument names.

### 4.5 `EndoomCompiler` and `WadLinker`

Inverse of [WadEndoom.cs](../lib/DoomRE.Wad/Assets/WadEndoom.cs) and [WadArchive.cs](../lib/DoomRE.Wad/WadArchive.cs).

- `EndoomCompiler`: encodes 80x25 CP437 glyphs and VGA attribute bytes into the 4,000-byte `ENDOOM` lump.
- `WadLinker`: writes deterministic little-endian `IWAD` or `PWAD` archives with namespace markers (`P_START`/`P_END`, `F_START`/`F_END`, `S_START`/`S_END`), caches unchanged stages with `AlvorKit.Hashing`, and checks IWAD lump completeness.

## 5. Studio suite (`scripts/DoomRE.Studio`)

Built on `AlvorKit.UI.Blend` and `RootFileDialogs`, split into five workspaces:

1. Level Editor (`DoomRE.Ed`): 2D CAD canvas with power-of-2 snap grids (`1..128` units), polygon sector drawing and splitting, vertex merge, linedef editing, Thing placement with facing arrows and skill filters, tag-link arrows, and optional BSP/blockmap/visplane overlays. Includes an embedded 3D view driven by `LevelBspRenderer` + `AppFrameBuffer` for exact `PLAYPAL`/`COLORMAP` lighting, offset nudging, height edits, texture painting, undo/redo, live map diagnostics, and one-click Play From Camera hot-reload into `DoomRE.Dev`.
2. Texture, Sprite and Material Studio: composite `TEXTURE1` layer editor with 2x2 tiling preview and `COLORMAP` light-band slider (`0..31`), sprite `(LeftOffset, TopOffset)` pivot editor over a floor line, 8-angle rotation turntable (`A1..A8` and `A2A8` mirrors), weapon `PSprite` HUD alignment, `DoomInfoCatalog` state playback, and an `FnGraph` procedural material editor.
3. Palette, Lighting and UI Studio: 16x16 `PLAYPAL` editor, 14-palette tint preview, 256x34 `COLORMAP` grid, protected `0x70..0x7F` multiplayer ramp indicator, UI font sheet slicer (`STCFN*`), and 80x25 CP437 `ENDOOM` editor.
4. Audio and OPL2 FM Synth Workbench: live 175-instrument `GENMIDI` editor (Modulator/Carrier ADSR, waveforms, feedback, multiplier, KSL, detune) played directly through `DoomRE.Audio.Opl2Synth`, 140 Hz `MUS` piano roll with channel mute/solo, instrument hot-swap, 64 KB size gauge, and a DMX `.wav` trimmer with A/B comparison against 8-bit DMX output.
5. Game Data, Build and QA Dashboard: campaign progression (`E1M1..E1M9` / `MAP01..MAP32`), par times, skies, music bindings, intermission pins, finale text, `DoomInfoCatalog` browser (138 Mobj types, 967 states, weapons), incremental build graph, lump size breakdown, attract demo recording (`DEMO1..4`), headless 35 Hz map sweeps, and release packaging.

## 6. Live dev loop and `AlvorBridge` hot-reload

```mermaid
sequenceDiagram
    participant Artist as Designer in DoomRE.Studio
    participant Build as DoomRE.Build (Incremental)
    participant Bridge as AlvorBridge (HTTP/JSON)
    participant Game as Running DoomRE.Dev

    Artist->>Build: Edit sector / texture / PLAYPAL / OPL2 patch (Ctrl+S)
    Build->>Build: Hash inputs (AlvorKit.Hashing) & rebuild dirty lumps (<50 ms)
    Build->>Bridge: POST /api/actions/hot-reload { wadPath, changedCategories, cameraPose }
    alt Palette or Colormap Changed
        Bridge->>Game: Reload PLAYPAL/COLORMAP & presenter.SetPaletteTable()
    else Textures / Flats / Sprites Changed
        Bridge->>Game: Reload WadTextureCatalog & AppPatchCache in place
    else Audio / GENMIDI Changed
        Bridge->>Game: audio.ResetForIwadSwitch() & restart active track
    else Map Geometry Changed
        Bridge->>Game: Reload LevelScope + restore player (X, Y, Z, Angle, Health, Weapons)
    end
    Game-->>Artist: Live visual and audio update at 35 Hz
```

## 7. Roadmap

| Milestone                                  | Deliverable                                                                                                                                                                      | Exit criteria                                                                                                                              |
| :----------------------------------------- | :------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | :----------------------------------------------------------------------------------------------------------------------------------------- |
| M1: Core WAD compiler and decompiler       | `lib/DoomRE.Build` (`WadWriter`, `ColorTableCompiler`, `GraphicCompiler`, `AudioCompiler`, `EndoomCompiler`, `WadLinker`, `WadDecompiler`) + `scripts/DoomRE.BuildCli`           | Decompile `freedoom1.wad`, rebuild from source, and pass the map sweep in `DoomRE.DemoVerify` with no missing lumps.                       |
| M2: Spatial map compilers                  | `BspCompiler`, `BlockmapCompiler`, `RejectCompiler`, map text codec, and static validator                                                                                        | Compile multi-sector maps with doors, lifts, secrets, stairs, and skies in `< 50 ms`; output loads in DoomRE and vanilla-compatible ports. |
| M3: Studio shell and asset workspaces      | `scripts/DoomRE.Studio` (`AlvorKit.UI.Blend` shell, `RootFileDialogs`, texture compositor, sprite pivot editor, `FnGraph` flat generator, `PLAYPAL`/`COLORMAP`/`ENDOOM` editors) | Author a custom texture, sprite, palette, and `ENDOOM` screen in Studio and export a playable PWAD.                                        |
| M4: Level editor and live hot-reload       | 2D CAD canvas, embedded `LevelBspRenderer` 3D view, undo/redo, tag links, live validator, and Play From Camera hot-reload into `DoomRE.Dev`                                      | Build a playable level from scratch and hot-reload edits into a running `DoomRE.Dev` in `< 100 ms`.                                        |
| M5: Audio and OPL2 workbench               | Live `GENMIDI` 2-op FM editor via `Opl2Synth`, `.mid` to `.mus` piano roll, DMX `.wav` processor                                                                                 | Edit an OPL2 instrument, convert a MIDI track, convert a WAV to DMX `DS*`, and hear it live in-game.                                       |
| M6: Campaign/QA dashboard and starter IWAD | Campaign editor, `DoomInfoCatalog` browser, `DEMO1..4` capture, headless QA sweep, and an original starter IWAD (`content/starter/`)                                             | One command builds `content/starter/` from source into a self-contained playable IWAD with no external assets.                             |

## 8. Open questions

1. Map source format: native `.dmap.toml` (clean Git diffs, AlvorKit TOML style, editor layers/bookmarks, plus WAD import/export) vs standard UDMF (`TEXTMAP`) for direct compatibility with tools like Ultimate Doom Builder.
2. Data-driven actors and states: keep `DoomInfoCatalog` fixed to vanilla v1.9 (read-only in Studio) vs optional per-project `actors.toml` overrides (disabled automatically during vanilla demo playback).
3. Starter IWAD: whether M6 ships a small original CC0/MIT starter project (`content/starter/`) built with the DoomRE tools as a working example and CI target.
4. Packaging: one `DoomRE.Studio` executable with five workspaces vs separate smaller executables per tool (`DoomRE.Ed`, `DoomRE.Tex`, `DoomRE.Synth`).
