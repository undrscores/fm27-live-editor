# Reverse-engineering FM27: contributor guide

## What we know (FM27 Game Pass build 0.9.2562.0)
| Fact | Value |
|---|---|
| Process | `fm.exe`, 64-bit, MSIX-packaged (`SportsInteractive.FootballManager27_..._5w3tn6tb6stnm`) |
| Memory access | `OpenProcess` with read+write works from an Administrator process |
| Front end | Unity **6000.3.18f1-custom**, IL2CPP (`GameAssembly.dll`, metadata v39, not encrypted) |
| **Game engine** | **`fm_Data\Plugins\x86_64\game_plugin.dll`** (~392 MB), native C++ |

### Important: the player data is in native C++, not in Unity
The IL2CPP dump (made with Il2CppInspectorRedux) only describes the **Unity UI layer** (`FM.UI`, `FM.Match`, `SI.*`).
That layer talks to the real game through `FM.GamePlugin` (`EventToPlugin`, `ICppTranslatable`, `GameInteropSubsystem`).
The database, players, staff, clubs and match engine all live inside `game_plugin.dll`.

`game_plugin.dll` has MSVC RTTI class names (about 2,100 of them, e.g. `PLAYER_FILTER`, `CLUB_AWARD_DATA`), but the core
`PERSON` / `PLAYER` data structs are **not** polymorphic, so they have no names. We have to find them by scanning memory,
the same way older FM editors do.

The IL2CPP dump is still useful later: the `FM.GamePlugin.ActionID` enum and the `*Translatable` structs show
how the UI asks the engine for data.

## Status (2026-12-09): players are solved
- Every player is a **`db::ACTUAL_PLAYER`** object (0x3C8 bytes, stored in big arrays). `FmEditor.Game` finds
  its vtable **by RTTI name** inside `game_plugin.dll` at runtime, then scans the heap for it. That finds 56,994
  players in under a second.
- Field offsets live in `layouts/fm27-0.9.2562.0.json`: names, ID, birth date, nation, team, contract, the
  embedded `db::PLAYING_DATA` (15 positions + 54 attributes) and personality (not yet verified).
- Try it: `dotnet run -c Release --project tools/FmEditor.Scanner -- players --name "Angelica Rosa"`
- Useful RE commands: `rtti <addr>` names an object's class; `refs <addr>` finds who points to an address;
  `find <text>` searches for strings.
- Multiple inheritance: an object can contain several vtables. The RTTI CompleteObjectLocator's `offset` field
  tells you how far each one is from the real start of the object. Always use the one with offset 0.

## Step 1: Find one player's attribute block (scanner)
1. Load a save (use a **copy**). Open a player you know well and write down their **14 technical attributes**,
   in any order. Their mental and physical attributes work too.
2. From an **Administrator** terminal:
   ```powershell
   cd C:\Users\jremover\projects\fm27-live-editor
   dotnet run --project tools/FmEditor.Scanner -- scan --values 14,12,17,9,11,15,13,16,10,8,12,14,7,13
   ```
   The scanner looks for a small block of memory (64 bytes by default) that contains **exactly these values in any order**,
   stored either as 1–20 or as 1–100 (older FMs stored attributes ×5).
3. A good candidate has a **full score** (e.g. 14/14), and its "as 1-20" line looks like a neat run of attribute values.

## Step 2: Prove it with a test edit
1. In the candidate's raw bytes, pick the byte that should be one specific attribute. For example, if the
   player has one attribute at 17 and no other 17s, the byte decoding to 17 is probably that attribute.
2. Write a new value (×5 if the scale is 5):
   ```powershell
   dotnet run --project tools/FmEditor.Scanner -- poke 0x1A2B3C4D5E6F 20
   ```
3. Leave and re-open the player's profile in FM. If the attribute changed, **we've found the attribute block.**
   The `poke` output prints the undo command.
4. Repeat with the other bytes to map every offset to an attribute name.

## Step 3: Find the rest of the player (next session)
- `peek <address> 512` around the block to find CA/PA (probably 16-bit values, 1–200), personality and hidden
  attributes (1–20), and pointers back to the owning person object.
- Then find a path from a fixed location to the database's list of all players (a pointer scan in Cheat Engine,
  or a pattern in `game_plugin.dll`), so the editor can list every player.
- Record everything in `layouts/fm27-0.9.2562.0.json`.

## Rules
- `dumps/` (game binaries, metadata, IL2CPP output) is gitignored. **Never commit it.**
- Always experiment on a copy of the save.
