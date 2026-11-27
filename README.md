# Persona 5 Royal Discord Rich Presence (`p5rpc.rpc`)

A customizable [Reloaded-II](https://github.com/Reloaded-Project/Reloaded-II) Discord Rich Presence mod for **Persona 5 Royal (PC / Steam)** (`p5r.exe`), architecturally ported from [AnimatedSwine37/p4gpc.rpc](https://github.com/AnimatedSwine37/p4gpc.rpc).

## Features
- **Live Game State via `p5rpc.lib`:** Displays Tokyo overworld locations, Velvet Room, Palaces, Safe Rooms, Mementos paths/floors, active battles, calendar date/day of week, time of day, weather, Joker's level, and Yen.
- **Full Reloaded-II Mod Menu Customizability:** Configure everything live in-game via Reloaded-II's **Configure Mod** UI without restarting `P5R.exe`.
- **Privacy & Spoiler Protection:**
  - `Hide Spoilers` masks late-game Palaces, 3rd Semester dates/areas, Path of Da'at, and story bosses with spoiler-free generic text.
  - Individual toggles for Date/Time, Weather, Overworld Location, Palace/Mementos Floor, Battle Status, Player Level, and Yen.
- **Custom Format Tokens:** Edit **Details**, **State**, Palace, Battle, and tooltip formats using `{Date}`, `{DayOfWeek}`, `{TimeOfDay}`, `{Weather}`, `{Location}`, `{Palace}`, `{Floor}`, `{Level}`, `{Yen}`, and `{Activity}` — hidden tokens collapse cleanly without dangling separators.
- **GameBanana 1-Click Install Compatible:** Automatically resolves Reloaded-II dependencies (`reloaded.sharedlib.hooks`, `Reloaded.Memory.SigScan.ReloadedII`, `SharedScans.Reloaded`, `p5rpc.lib`).

## Installation
1. Install [Reloaded-II](https://github.com/Reloaded-Project/Reloaded-II) and add **Persona 5 Royal** (`P5R.exe`).
2. Install this mod via **GameBanana 1-Click Install** or download the latest release zip and drag it onto Reloaded-II.
3. Enable **Persona 5 Royal Rich Presence** (Reloaded-II will automatically download required dependencies) and launch P5R.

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
