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
  embedded `db::PLAYING_DATA` (15 positions + 54 attributes) and personality (order confirmed in game).
- Try it: `dotnet run -c Release --project tools/FmEditor.Scanner -- players --name "Angelica Rosa"`
- Useful RE commands: `rtti <addr>` names an object's class; `refs <addr>` finds who points to an address;
  `find <text>` searches for strings.
- Multiple inheritance: an object can contain several vtables. The RTTI CompleteObjectLocator's `offset` field
  tells you how far each one is from the real start of the object. Always use the one with offset 0.

### Techniques that worked (in order of usefulness)
1. **RTTI by name.** `objects ".?AVSOME_CLASS@db@@"` counts live objects and shows embedded vtables plus COL offsets.
   `strings <addr>` lists an object's pointers with their class names and any FM strings (`{int32 len; utf8}`).
2. **Statistics across all players.** `analyze` correlates every field with average attribute. That's how CA
   (r = 0.94) and PA (≥ CA for 100% of players) were found without any known value. `analyze --equals 169 --names
   "Angelica Rosa"` lists fields where a known value appears (that's how height was found).
3. **Value scans + test edits** (Step 1 and 2 below), for the first foothold.

### Staff (non-players)
- `db::ACTUAL_NON_PLAYER` is abstract (it has no primary vtable). Staff are 0x240-byte objects found through their
  embedded `db::NON_PLAYING_DATA` (55k objects), which sits at +0x8. The person part is at +0x100, with the same
  layout as a player's person part at +0x288. Confirmed with Paolo Maldini's birth date, 26 Jun 1968.
- The NON_PLAYING_DATA block (+0x8) holds 26 values that are mostly 1–20 ("tendencies"; byte 13 is 1–100),
  followed by 26 staff attributes stored ×5.
- **How the names were mapped** (two screenshot rounds, on Milou Lont): FM shows staff attributes as *words*
  (Unsuited < Reasonable < Competent < Average < Good < Very Good < Outstanding), so numbers can't be read directly.
  1. Round 1: write 7 well-separated levels (raw 5, 32, 36, 55, 65, 85, 95) cyclically over the 26 bytes. Each
     attribute's word then identifies which *group* of slots it is in.
  2. Compare "before" and "after" words and the original byte values to pick the slot inside each group.
  3. Round 2: write a tiny pattern for the few that stay ambiguous (two candidate slots each).
  4. Rounds 3 and 4: probe candidate bytes elsewhere with a distinct level per candidate, then verify.
  Result: 18 of the 26 attribute bytes are named (the other 8 never appear in the UI). Adaptability is in the
  staff personality block (+0x170); Authority and Working With Youngsters are in the 26 "tendency" bytes (indexes
  15 and 12, 1–20 scale). Determination is still not located.
  **Lesson:** an attribute that does *not* change in a round proves nothing. Its value may already map to the word
  you wrote (that is how Working With Youngsters was misplaced at first). Verify "unchanged" ones separately.
  The same word-encoding trick works for any attribute FM shows as text.

### Contracts (found and confirmed)
- `db::FULL_CONTRACT`: player +0x330, staff +0x1A8. Found by `contractstats` (correlates every field with CA over
  all contracts: the wage came out at r = 0.51, ranging 0–30,000). `objstats ... --summary` profiles every slot.
- Wage = u16 at +0x20, **per week in GBP**. Display currency comes from contract → TEAM (+0x10) → CLUB → NATION
  (+0xD8) → CURRENCY_RECORD (nation +0x100): a float rate at +0x38, symbol at +0x30, name at +0x20.
  Milou Lont: £129 × 1.164 = €150. FM rounds the displayed wage (£200 → 232.8 → "€230").
- Expiry = u16 day-of-year (low 9 bits) at +0x48 + u16 year at +0x4A. Confirmed by a live edit (30/06/2031).
  The start dates (+0x44, +0x4C) carry flag bits above the day.
- Unnamed contract slots worth probing next: +0x24, +0x26, +0x28, +0x30, +0x38, +0x54, +0x56, +0x5A, +0x5C, +0x68.
  `objstats ".?AVFULL_CONTRACT@db@@" --summary` shows how each one is distributed.

### Club finances (balance done, budgets open)
- Clubs: 24,022 `db::CLUB` objects, 0x170 bytes apart; ~364 (the loaded leagues) have a `db::CLUB_FINANCE` at +0x150.
  Men's and women's clubs are separate objects: the user's PEC Zwolle is the women's team, with small real numbers.
- **Overall balance = CLUB_FINANCE +0x0C**, int32, base currency (GBP), negative = debt. Confirmed in game: writing
  100,000 showed ~€115K (the game then moved it by −951 itself). Matched first by watching it change over days.
- The wage budget (£3,626 = €4,221) and wage total (£4,337 = €5,049) appear in the first record of each of the four
  blocks that CLUB_FINANCE +0x40/+0x48/+0x50/+0x58 point to (records are 0x30 bytes: `[x, 0, 985, wageBudget,
  wageTotal, ...]`), and again in two transient copies (a BASE_DATAPOINT and a static area). **Writing marker values
  into the block copies did not change the Finances screens**, so FM reads the budgets from somewhere else.
- **Cautions learned:** (1) the transient copies are recycled within minutes, so never write to an address found
  earlier without re-checking it; (2) the game advances time on its own if the user presses Continue, which changes
  income/expenditure, so tell them not to during an experiment; (3) always back up and restore.
- **Solved (transfer and wage):** they live in the `CLUB_FINANCE` object itself, int32 GBP: **+0x7C4 transfer budget**,
  **+0x808 wage budget per week**, +0x814 wages being spent per week. Confirmed by live edit. FM's Finances overview
  shows the *spare* wage budget (budget minus spend); the Adjust Budgets screen shows the full figure.
- The Adjust Budgets slider jumped once during testing; the user reports it is fine as long as the scouting budget is
  not touched, and the editor never writes it. If it recurs: +0x850 and +0x858 record what was moved this season.
- How they were found: `narrow <file> --value 2270` records every address near the number on screen. Move the
  transfer/wage slider in FM, then run it again with the new number. Two rounds cut ~40,000 matches to two.
- Scouting budget: still open. It is not stored in `CLUB_FINANCE` as a plain int or float of the shown amount. One address followed an in-game change, but
  writing to it did not change the screen (another copy). Parked.

### Injuries (found and confirmed)
- `db::INJURY` objects are the 136 injury *types* (0x78 bytes, name at +0x18), not people's injuries.
- player +0xF8 -> `{ begin, end, capacity }` of pointers to 0x38-byte records, one per current injury. The record has the
  type at +0x8, the date at +0x20 and two u16 day counts at +0x28 and +0x2A. Writing 3 and 1 healed a sprain; FM then
  emptied the list. Check with the scanner's `injuries` command.
- How it was found: search for references into the type table to learn the injured player's type, then
  `path <player> <typeTable> --interior 0x3FBF` to follow pointers from the player to it.

### Fitness and match sharpness (found and confirmed)
- u16, 0-10000, in ACTUAL_PLAYER: **+0x258 match sharpness**, **+0x25C fitness**. Found by comparing two players with
  different readings against their squad, then confirmed by writing 10000.
- Happiness is a **byte at +0x26C**, 1-20 (about 11-13 "Slightly Happy"/"Happy", 14-15 "Very Happy", 16+ "Delighted").
  Found with the scanner's `rank` command from six players' readings, then confirmed by writing 20.
- The byte at contract +0x5A tracks mood too, but FM overwrites it; it is not the value to edit.

### Tactical effectiveness (open)
- The Training > Tactical Effectiveness screen has per-player ratings (Player View): tactical areas, comprehension,
  ability, buy-in, next match. Where tactical learning is stored has **not** been found.
- Ruled out: the player object and what it points to (`rank`), and tables of the lineup by pointer or person ID
  (`table`: those hold ratings, appearances and shirt numbers). The records spaced 0x502D around a tactic's name hold
  copies of squad details, not familiarity.
- Next idea: train a brand-new tactic and look for values that rise across the whole squad.


### Club and staff reputation, facilities (found)
- Club reputation: u16 0-10000 at **club +0x168**. Found with the scanner's `clubcmp` (columns that rank clubs in a known
  order): Man City 9400, Newcastle 8250, Ajax 7000, Tenerife 6500, a tiny Swedish club 0.
- Staff reputation: three u16 at **staff +0xD4/+0xD6/+0xD8**, same trio as a player's (Guardiola 9500 x3, Ancelotti
  8400/8450/7975). Current vs home unverified.
- Facilities: club +0x100 -> a details block (no RTTI). Bytes, 1-20: **+0x120 Training**, **+0x12B Youth**,
  **+0x12C Academy Coaching**. Confirmed by writing 20/1/20 to Jitex BK (showed State of the art / Poor / Exceptional).
  Method: three clubs with known labels (`clubhop`, `clubblock`), then live writes.
- **Corporate and Youth Recruitment: not found.** Writing 1 to +0x126, +0x109, +0x11D, +0x10B, +0x11F and +0x12D changed
  neither (also not stadium +0xAC/+0x16C/+0x16E or the club +0x148 block +0x30), including after advancing time. They live elsewhere.
  `clubdeep` (pointer BFS ranking three clubs) gives hundreds of unrelated hits; it needs more clubs with known labels.
- Later finding (7 women's teams with known labels): club details **+0x12D** ranks clubs in exactly the Youth Recruitment
  order (Arsenal 20, Barcelona 19, Real Madrid 18, Sevilla 17, Jitex 15, Birmingham 14, Zenith 3), but writing it does
  not change the tile (the value sticks). Corporate follows no byte in that block; only wide-range values in the city and
  other objects rank in its order, so it is probably calculated. Untested idea: the women's team may inherit both tiles
  from the men's parent club.

### Affiliates (partly traced, not editable)
- Link records hang off **club +0x118 -> array**. Each record (~0x30 bytes) holds two club pointers: for Jitex BK's
  IK Zenith link `[Jitex][Zenith]`, and for Real Madrid `[Real Madrid][Jitex]` (order differs; direction/type
  not decoded). `03 32 32` bytes sit beside the pointers (maybe type and percentages). Swapping the other club's pointer
  looks feasible; adding or removing links means resizing an array the game owns, which has not been attempted.
### Open leads
- `db::STADIUM`, `db::COMP`, scouting budget (above).
- Reputation labels: work out which of +0x25E/+0x260 is current vs home.

## Step 1: Find one player's attribute block (scanner)
1. Load a save (use a **copy**). Open a player you know well and write down their **14 technical attributes**,
   in any order. Their mental and physical attributes work too.
2. From an **Administrator** terminal:
   ```powershell
   cd <the folder you cloned this repo into>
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
