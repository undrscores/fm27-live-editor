# FM27 Live Editor (open source)

An open-source, real-time editor for **Football Manager 2027**: edit players, staff and clubs while the game is running.

> **Status:** Phase 0, a feasibility probe. Nothing can be edited yet.

## Disclaimer
- For single-player, personal use only. Not affiliated with Sports Interactive or SEGA.
- This repository never contains game code, assets or dumped metadata. It only contains our own code and offset/layout files.
- Always test on a **copy** of your save. Changes become permanent once you save in-game.

## Requirements
- Windows 10/11, FM27 (tested target: Xbox / PC Game Pass)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Run from an **Administrator** terminal (needed to read and write another process's memory)

## Layout
```
src/FmEditor.Memory     Win32 process/memory access (IMemory, ProcessHandle, scanners, RTTI)
src/FmEditor.Game       Game model: GameSession (attach + find players), Player, layouts
tools/FmEditor.Probe    Phase 0: checks that we can attach and which runtime FM27 uses
tools/FmEditor.Scanner  Phase 1: finds where a player's attributes live (scan / peek / poke)
tests/FmEditor.Tests    xUnit tests (run: dotnet test)
docs/                   Reverse-engineering guide
layouts/                Memory layout per game build (offsets as data, not code)
```
Coming next: `src/FmEditor.App` (WPF UI).

## Running the probe
1. Start FM27 and load a save.
2. Open **Terminal (Admin)** and run:
   ```powershell
   cd C:\Users\jremover\projects\fm27-live-editor
   dotnet run --project tools/FmEditor.Probe
   ```
   If it can't find the game, look up the process name or PID in Task Manager → Details and pass it in:
   `dotnet run --project tools/FmEditor.Probe -- <pid-or-name>`
