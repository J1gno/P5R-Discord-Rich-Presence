# Persona 5 Royal Discord Rich Presence (`p5rpc.rpc`)

A simple, customizable [Reloaded-II](https://github.com/Reloaded-Project/Reloaded-II) Discord Rich Presence mod for **Persona 5 Royal (PC / Steam)** (`p5r.exe`), architecturally ported from [AnimatedSwine37/p4gpc.rpc](https://github.com/AnimatedSwine37/p4gpc.rpc).

## Features
- **Works Out of the Box:** Just install via Reloaded-II / GameBanana 1-Click Install and play — no Discord setup required.
- **Beginner-Friendly Configuration Menu:** Customize everything live in-game inside Reloaded-II's **Configure Mod** UI with plain-English checkboxes and dropdowns (no editing code or format strings required):
  - **Display Style Presets:** `Standard` (respects every checkbox cleanly), `Detailed` (adds Weather in Palaces/Mementos & Date/Time in Battles), `Minimal` (location + date/time only), or `Custom` (optional `{Token}` templates for power users).
  - **Date Format Dropdown:** Pick `06/23 (Thu)`, `23/06 (Thu)`, `Jun 23 (Thu)`, or `06/23`.
  - **Hide Story Spoilers:** Masks late-game Palaces, 3rd Semester dates/areas, Path of Da'at, and story bosses.
  - **One-Click Toggles:** Show or hide Tokyo locations, Palace/Mementos details, Date & Time, Weather, Battle Status, Joker's Level, Yen (`¥`), Playtime Timer, and Logo.
- **Live Game State via `p5rpc.lib`:** Tracks Shibuya, Shujin Academy, Café Leblanc, Yongen-Jaya, Kichijoji, Shinjuku, Akihabara, Aoyama-Itchome, Velvet Room, Thieves Den, Palaces, Safe Rooms, Mementos paths/floors, Story Events, Battles, Level, and Yen.
- **GameBanana 1-Click Install Compatible:** Automatically downloads required dependencies (`reloaded.sharedlib.hooks`, `Reloaded.Memory.SigScan.ReloadedII`, `SharedScans.Reloaded`, `p5rpc.lib`).

## Installation
1. Install [Reloaded-II](https://github.com/Reloaded-Project/Reloaded-II) and add **Persona 5 Royal** (`P5R.exe`).
2. Install this mod via **GameBanana 1-Click Install** or drag the latest release `.7z` onto Reloaded-II.
3. Enable **Persona 5 Royal Rich Presence** (Reloaded-II downloads dependencies automatically) and launch P5R.

## Building from Source
Requires the **.NET 8+ SDK** and `RELOADEDIIMODS` pointing to your Reloaded-II `Mods` folder.

```powershell
# Build & deploy straight to $(RELOADEDIIMODS)/p5rpc.rpc
dotnet build p5rpc.rpc\p5rpc.rpc.csproj -c Release

# Run unit tests
dotnet test p5rpc.rpc.sln

# Build a GameBanana 1-Click Install release package
.\Publish.ps1
```

## Credits
- [AnimatedSwine37/p4gpc.rpc](https://github.com/AnimatedSwine37/p4gpc.rpc) — architectural reference
- [AnimatedSwine37/p5rpc.lib](https://github.com/AnimatedSwine37/p5rpc.lib) — P5R Sequencer & FlowCaller library
- [Lachee/discord-rpc-csharp](https://github.com/Lachee/discord-rpc-csharp) — managed Discord IPC client
- [Sewer56/Reloaded-II](https://github.com/Reloaded-Project/Reloaded-II) — mod loader framework
