# FactionCommand

A standalone **Unity 6 URP** turn-based tabletop wargame engine designed around **custom faction importing** (`.glb` + JSON), **5-phase tactical battles**, an **auto-updating Warframe-style desktop launcher**, and **direct-IP multiplayer over Radmin VPN, Hamachi, or LAN**.

## Play It (Friends Start Here)
1. Download **`FactionCommand-Launcher.exe`** from the [Latest Release](https://github.com/a6407805-alt/FactionCommand/releases/latest).
2. Run it — it automatically downloads the latest Windows build, manages custom faction packs, displays your Radmin VPN / Hamachi IP, and keeps both itself and the game up to date.

## Features Built
- **Custom Auto-Updating Launcher (`Launcher/`):** WPF `.NET 8` single-file exe with `HOME`, `PATCH NOTES`, `FACTIONS` (import `.zip` faction packs), and `SETTINGS` (install folder, repair, desktop shortcut, live Radmin VPN / Hamachi / LAN IP readout). Built automatically by GitHub Actions (`.github/workflows/launcher.yml`).
- **Full In-Game Menu Suite:**
  - **Campaign** — 5-sector narrative operation selector, difficulty, and faction picker.
  - **Skirmish** — Pick any loaded factions (core or custom), army point limit (`500–2000 PTS`), battlefield table, and turn ruleset.
  - **Multiplayer (Hamachi / Radmin VPN / LAN)** — Auto-detects Radmin VPN (`26.x.x.x`), Hamachi (`25.x.x.x`), and LAN IPv4 addresses, lets the host open a direct TCP lobby (default port `7777`), and syncs player names, factions, ready states, and match launch with zero cloud accounts.
  - **Custom Factions Browser** — Scans `%LOCALAPPDATA%\FactionCommand\Factions\` and `StreamingAssets/Factions/` for `faction.json` packs.
  - **Settings Menu (`Esc` anywhere)** — Display mode, resolution + aspect ratio, graphics quality, V-Sync, frame cap, Master/Music/SFX audio sliders, camera sensitivity, edge scrolling, Commander Name, and default VPN port.
- **Unity Editor Publisher (`FactionCommand > Publish Update...`):** One-click build, zip, and upload straight to the GitHub `latest` release for friends' launchers.

## Adding Custom Factions
Drop a folder containing `faction.json` and standard `.glb`/`.gltf` models into:
```
%LOCALAPPDATA%\FactionCommand\Factions\<YourFaction>\
```
See [`Assets/StreamingAssets/Factions/ExampleFaction/faction.json`](Assets/StreamingAssets/Factions/ExampleFaction/faction.json) for the schema.

## Development & Claude Onboarding
- Read [`CLAUDE.md`](CLAUDE.md) for the art bible, architecture map, and Unity 6 conventions.
- Use [`Claude_Prompt.txt`](Claude_Prompt.txt) to onboard Claude directly onto this repository.
