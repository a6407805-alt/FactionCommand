# CLAUDE.md — FactionCommand (Unity 6 URP)

When building gameplay, feel, audio, shell, or live features, load the `craft-game-floors` skill; if it isn't installed, ask the user whether to run `unity skill install <client>` (ask: never run it without a yes).

---

## 1. Project Overview
- **Title:** FactionCommand · Unity `6000.6.8f1` · URP 3D · Input System only · uGUI (Canvas + TextMeshPro).
- **Repo (Public):** `https://github.com/a6407805-alt/FactionCommand` (branch `main`).
- **Core Vision:** A standalone, data-driven **turn-based tabletop wargame engine** inspired by 5-phase miniature wargaming (**Command → Movement → Shooting → Charge → Fight**), unit stat profiles (Movement, Toughness, Save, Invuln, Wounds, Leadership, Objective Control), weapon profiles, terrain cover, and objective control — designed so players can plug in **any custom faction** using standard **`.glb`/`.gltf`** 3D models and plain `faction.json` definitions.
- **IP & Asset Rule:** Keep the public repo 100% original. Never commit copyrighted third-party game models, audio, trademarks, or verbatim rulebook text into this repository. Custom user packs are loaded locally at runtime from `%LOCALAPPDATA%\FactionCommand\Factions\` (and `StreamingAssets/Factions/`).
- **Scene:** `Assets/Scenes/MainMenu.unity` is the entry scene. It builds the live 3D War Table diorama (`WarTableBackdrop`), boots the direct-IP VPN lobby (`VpnNetworkSession`), and mounts the complete uGUI menu shell (`MainMenuController`).

## 2. Custom Launcher & Releases (Warframe / RoR2 Broken Characters Style)
- `Launcher/` — WPF `.NET 8` self-contained single-file exe `FactionCommand-Launcher.exe` (`HOME` / `PATCH NOTES` / `FACTIONS` / `SETTINGS`, `INSTALL`/`UPDATE`/`PLAY`, download speed + ETA, atomic `.new` folder swap, offline play, local custom faction `.zip` importer, live Radmin VPN / Hamachi / LAN IP detection + Copy IP, repair, desktop shortcut, uninstall, self-update via `launcher-info.json`, `--screenshot <png>` CI preview mode).
- Local data dirs: `%LOCALAPPDATA%\FactionCommand\Game` (install), `%LOCALAPPDATA%\FactionCommand\launcher.json` (settings), `%LOCALAPPDATA%\FactionCommand\Factions\` (custom faction packs).
- Everything is fetched from the public `latest` release via `https://github.com/a6407805-alt/FactionCommand/releases/latest/download/<file>`: `release-info.json`, `patch-notes.json`, `FactionCommand-Windows.zip`, `launcher-art.png`, `FactionCommand-Launcher.exe`, `launcher-info.json`, `launcher-preview.png`.
- `.github/workflows/launcher.yml` builds `FactionCommand-Launcher.exe` on `windows-latest` whenever `Launcher/**` changes, captures `launcher-preview.png`, and uploads exe + preview first and `launcher-info.json` last.
- Unity game builds are published from Unity Editor via **`FactionCommand > Publish Update...`** (`Assets/Editor/FactionCommandPublisher.cs`, `Ctrl+Shift+Alt+P`), which builds StandaloneWindows64 into `Builds/Windows/FactionCommand.exe`, zips it, and uploads to the `latest` release using a fine-grained GitHub token saved in `EditorPrefs` (never committed).

## 3. Art Bible & Palette (`Assets/Scripts/Core/FactionCommandPalette.cs`)
- **Style:** Tactical tabletop command deck — dark gunmetal slate war-room surfaces accented with forged brass gold and holographic tactical teal, lit by warm overhead table lamps against cool slate shadows.
- **Single Source of Truth:** Never use literal `Color.*` outside `FactionCommandPalette.cs`. Always create materials through `FactionCommandPalette.CreateUrpLit(...)` (URP Lit — never Built-in `Standard`).
- **Core Hexes:** `VoidInk` `#0D1118` · `WarboardSlate` `#1A2029` · `CommandSteel` `#232B36` · `PanelRaised` `#2D3746` · `BrassGold` `#D49B35` · `BrassBright` `#F0BE63` · `TacticalTeal` `#2AD4C5` · `IvoryLight` `#E4DFD3` · `MutedAsh` `#8A96A8` · `SignalCrimson` `#D64545` · `ConfirmEmerald` `#42C87A`.

## 4. Code Map
- `Assets/Scripts/Core/FactionCommandPalette.cs` — Art-bible palette constants and URP Lit material factory.
- `Assets/Scripts/Core/GameSettings.cs` — `PlayerPrefs` settings (`FactionCommand.Settings.*`), applied before scene load: display mode, resolution + aspect ratio, graphics quality, V-Sync, FPS cap, Master/Music/SFX volume, camera sensitivity, edge scroll, default Commander Name, default VPN port (`7777`).
- `Assets/Scripts/Factions/FactionSchema.cs` — Serializable `FactionDefinition`, `UnitProfile`, `WeaponProfile`, and `TurnPhase` enum (`Command`, `Movement`, `Shooting`, `Charge`, `Fight`).
- `Assets/Scripts/Factions/FactionLoader.cs` — Loads built-in starter factions (`Vanguard Coalition`, `Obsidian Directorate`) plus custom JSON packs from `StreamingAssets/Factions/` and `%LOCALAPPDATA%\FactionCommand\Factions/`.
- `Assets/StreamingAssets/Factions/ExampleFaction/faction.json` — Live template for custom faction packs.
- `Assets/Scripts/Networking/VpnNetworkSession.cs` — Direct TCP/IP lobby and session layer built for **Radmin VPN (`26.x.x.x`)**, **Hamachi (`25.x.x.x`)**, and **LAN** (zero cloud dependency). Auto-detects active VPN adapters, hosts on `IPAddress.Any:<port>`, syncs lobby players/factions/ready state + `worldSeed`/`biomePreset` over newline-delimited JSON, and broadcasts match launch.
- `Assets/Scripts/World/HexMath.cs` — Deterministic Minecraft-style 64-bit seed parser (text or numeric), pointy-top axial hex math, and infinite multi-octave FBM/ridged noise sampler (`Balanced`, `Archipelago`, `Highlands`, `DesertCanyon`, `FrozenPeaks`) producing Heroscape-style elevation (`Lv -3..10`), deep ravines (`Ravine`), rolling wind-carved `SandDune`, towering mountains & `SnowPeak`, ruined bunkers, cover bonuses, boulders, and strategic objectives.
- `Assets/Scripts/World/HexChunkBuilder.cs` — Fast 16-submesh procedural mesh builder for `10×10` beveled 3D hex chunks baking Blender-sculpted FBX tiles & props (`Assets/Resources/HexMeshes/` + PBR normal/albedo maps in `Assets/Resources/HexTextures/`), including ruined buildings with smog emitter anchors.
- `Assets/Scripts/World/HexOccupancyGrid.cs` — Multi-domain (`Ground`, `Air`, `Space`) & multi-hex (`1/2/3/7-Hex`) tile occupancy validator (Air/Space overlap Ground freely; Tanks block Infantry; Water/Ravines/`Lv 8+` peaks block Ground).
- `Assets/Scripts/Units/TacticalUnitController.cs` — Procedural 3D combined-arms units (`Infantry`, `Tank`, `Walker`, `Air` Gunship, `Space` Cruiser) with animated actions (`FireWeaponAt`, `InCover`, `ProneInCover`, `Braced`, `HoverOverwatch`, `SetFogVisibility`).
- `Assets/Scripts/Units/InfantryThirdPersonAimSystem.cs` — `[5] 3RD PERSON` manual-aim view for **every** friendly unit (per-class chase rigs: infantry over-the-shoulder, tank/walker/naval turret cam, air flight cam, orbital high cam that can look straight down). Reticle aim + `[LMB]` fire, `[TAB]` hops to the next unit, infantry `[G]` grenade arc, lifters `[E]` climb / `[Q]` descend a layer. Manual shots per Battle Round reset in `AdvanceBattleTurn`.
- `Assets/Scripts/Units/LayerCombatRules.cs` — Altitude-layer targeting (Orbit hits every layer; nothing below Orbit can hit Orbit; burrowed rigs can't shoot or be shot), per-class manual weapon specs (damage, splash, shots/round, reach), and Ground ⇄ Air ⇄ Orbit layer stepping. Values are **v1 design guesses** pending the owner's rules.
- Transatmospheric lifters: `UnitProfile.canTransitLayers` (e.g. showcase `Lancer Orbital Lifter`) spawn on the Ground and step one layer per Battle Round via `TacticalUnitController.TryShiftLayer` (a layer change uses the whole move for that round).
- `Assets/Scripts/World/WeatherAndWindSystem.cs` — Dynamic tabletop weather (`Clear`, `Rainstorm`, `Sandstorm`, `Blizzard`, `SmogHaze`), 4-season interaction (`Spring`, `Summer`, `Fall`, `Winter`), incremental turn-based wind direction shifting every Battle Round, downwind-bending building smog plumes, and angled 3D mesh precipitation using baked URP Lit materials.
- `Assets/Scripts/World/NaturalDisasterSystem.cs` — Live terrain-mutating Natural Disasters (`VolcanicEruption`, `Earthquake`, `Tsunami`, `Hurricane` with storm-surge flooding, `Wildfire`, `Tornado` that scours its scar hex-by-hex as the funnel travels) driven by wind direction and active season, mutating `HexMath.Mutations` and rebuilding affected 3D hex chunks + camera shake in real time.
- `Assets/Scripts/World/HexFogOfWarSystem.cs` — 3-state Fog of War (`Unexplored` shroud banks, `Explored` memory rings, `Visible` active recon) scaled by unit class (`Infantry`, `Tank`, `Walker`, `Naval`, `Underground`, `Air`, `Space`), high ground, and weather vision penalty, automatically hiding enemy units outside friendly vision.
- `Assets/Scripts/World/InfiniteHexWorld.cs` — Infinite chunk-streaming manager coordinating the 4-slot hex architecture, combined-arms unit orders, weather/smog emitters, and Fog of War refreshes.
- `Assets/Scripts/Menu/WarTableBackdrop.cs` — Halo & Universe-at-War inspired 3D orbital command vista (procedural rotating planet horizon, tilted glowing orbital megastructure ring, cruising fleet silhouettes, starfield, foreground tabletop diorama with bastion ruins, pulsing teal objective rings, starter squads, warm key light + URP Global Volume ACES/Bloom/Vignette/ColorAdjustments) with smooth per-screen cinematic camera swoops (`SetMenuCameraPreset`) and interactive WASD/RMB/scroll camera in Tabletop Staging.
- `Assets/Scripts/Menu/MenuUiKit.cs` — Code-built uGUI + TextMeshPro builders (`CreateHaloMenuWord` animated typographic buttons with hover scanlines & flanking chevrons, `MenuPageAnimator` cubic slide/fade page transitions, `MenuAudioSynth` procedural sci-fi chimes, `InputSystemUIInputModule` EventSystem).
- `Assets/Scripts/Menu/MenuMusicPlayer.cs` — Original orchestral soundtrack playlist streamed from `Assets/Resources/Music/` (opens with `MainMenuTheme`, then shuffled rounds of `IronVigil`, `SiegeLine`, `TheLongWatch`, `OrbitalDescent`, `OathOfTheAccord` with no back-to-back repeats; drop a new `.ogg` in that folder to add a track); follows Music Volume live, fades in, ducks to 35% in Tabletop Staging.
- `Assets/Scripts/Menu/MainMenuController.cs` — Iconic centered Main Menu (`CAMPAIGN` → `MULTIPLAYER` → `SKIRMISH` → `SETTINGS`), animated sub-pages (Campaign Operations with mission dossiers & faction rules, Hamachi/Radmin VPN Multiplayer lobby, Skirmish faction matchup & army points, Custom Factions browser, Settings + Esc Pause overlay), and 5-Phase Tabletop Staging HUD.
- `Assets/Editor/FactionCommandPublisher.cs` — `FactionCommand > Publish Update...` and `Capture Launcher Art`.
- `Assets/Editor/FactionCommandSceneSetup.cs` — Imports TMP Essentials non-interactively and rebuilds `Assets/Scenes/MainMenu.unity`.

## 5. Development Protocol
- Always run `git pull --rebase origin main` before starting work.
- Always commit every new `.cs` or asset file together with its Unity `.meta` file; never commit `Library/`, `Temp/`, `obj/`, `Builds/`, or `Launcher/bin/`.
- Use Unity 6 non-obsolete APIs (`FindFirstObjectByType<T>()`, `FindObjectsByType<T>()`, `UnityEngine.InputSystem`, fully qualified `UnityEngine.UI.*` types when writing uGUI code).
- Keep all UI text in TextMeshPro (`TextMeshProUGUI`) — never use legacy `OnGUI` for runtime menus or HUD.
- Next major milestones to build with the owner:
  1. Owner's custom **unit control system** (movement, squad coherency, line-of-sight, cover, targeting)
  2. Full **5-phase tabletop rules engine** (dice roller for Hit → Wound → Save → Damage, weapon traits, Battle-shock, Objective Control scoring)
  3. **Runtime `.glb`/`.gltf` model importer** (via `glTFast`) so custom `faction.json` packs spawn real 3D miniatures on the war table
  4. **Turn-state replication** over `VpnNetworkSession` for synchronized Hamachi / Radmin VPN multiplayer turns.
