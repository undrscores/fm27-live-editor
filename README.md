# FM27 Live Editor (open source)

An open-source, real-time editor for **Football Manager 2027**: find and edit players and staff while the game is running.
It's a free, open alternative to closed-source tools like FMRTE (editing) and FM Genie Scout (scouting).

## Disclaimer
- For single-player, personal use only. Not affiliated with Sports Interactive or SEGA.
- This repository never contains game code, assets or dumped metadata. It only contains our own code and offset/layout files.
- Always test on a **copy** of your save. Changes become permanent once you save in-game.

## Features
| Area | What you can do | Status |
|---|---|---|
| Attach | One click; finds the game and all classes by RTTI name (survives small patches) | ✅ |
| In-game date | Estimated from the newest contract signing, editable in the top bar; ages use it | ✅ matched the game |
| Finding people | Pick **your club** and show only it; **shortlist** players and staff; search ignores accents; minimum and maximum age; staff list has a Club column | ✅ |
| Compare | Pick one player, select another, and see every value side by side with the better one highlighted | ✅ |
| Change history | **Changes…** lists everything edited since you attached, with revert for one or all | ✅ |
| Auto-attach | Connects once a save has loaded, and again after you load another (can be turned off) | ✅ |
| Remembered setup | Filters, sort order, window size, currency, your club and shortlist are kept between runs | ✅ |
| Layout | Drag the divider; show or hide columns; fold the ability, contract and personality sections | ✅ |
| Shortcuts | **Ctrl+F** search, **Esc** clear filters, **F5** re-read the person, **Ctrl+Z** undo the last edit | ✅ |
| Several at once | Ctrl/Shift-click rows to shortlist or mass edit just those; right-click for the row menu | ✅ |
| Attribute filters | Only players with at least the values you set, e.g. Pace 15 and Finishing 14 | ✅ |
| Copy attributes | Copy a player's attributes, positions and personality onto others | ✅ |
| Squad overview | Your club's wage bill, average age, contracts running out and cover for each position | ✅ |
| Player list | ~56k players in under a second. Sort by name, age, club, best positions, CA, PA | ✅ |
| Search & filters | Name / club / nation search, position (15+), max age, min CA, min PA, **Wonderkids** preset | ✅ |
| Export | Filtered player or staff list to CSV with every named attribute (players: incl. hidden and position ratings) | ✅ |
| Player attributes | All 36 visible + 11 goalkeeping + 5 **hidden** attributes, left/right foot | ✅ |
| Positions | All 15 position ratings (1–20) | ✅ |
| Ability | **Current / Potential Ability** (CA/PA) | ✅ |
| Reputation | Three reputation values (0–10000) | ✅ (current/home labels unverified) |
| Height | Height in cm | ✅ |
| Personality | All 8 traits for players and staff (storage order confirmed in game), each with a plain-English hint. Players show an **estimated FM label** and a **Set personality type** dropdown for the 39 labels, built from the published label rules (FMScout guide) with the Determination or Leadership each label needs. Six labels were confirmed against the game; the rest are still being checked, and a few (Born Leader, Devoted) may be shown as a neighbouring label | ✅ / 🔶 labels being verified |
| Quick actions | Attributes ±1, PA 200, CA = PA, ideal hidden attributes | ✅ |
| Undo | Exact per-session revert of every player/staff you opened | ✅ |
| Staff | ~55k staff: list, search, edit 21 of 22 attributes (Coaching / Mental / Knowledge / Scouting / Medical tabs) and personality | ✅ Determination not located yet |
| Contracts | Weekly wage (in the currency you pick in the top bar, or the club's own) and expiry date, for players and staff. Wage and "Expires by" in the list and filters; CSV export | ✅ confirmed in game (FM rounds the wage it displays) |
| Bonuses, release clause, squad status | Fields are visible in `db::FULL_CONTRACT` (`+0x24`…`+0x60`) but not named yet | 🔜 |
| Clubs | Clubs tab: search all clubs, see and edit the **overall balance** in the club's own currency (+1M / +10M / +100M / clear debt, exact revert). Confirmed in game | ✅ |
| Transfer and wage budgets | Clubs tab: see and edit the **transfer budget** and **weekly wage budget**, with the current wage spend. Confirmed in game | ✅ |
| Scouting budget | Deliberately left alone | — |
| Injuries | The player editor shows each current injury with a **Heal** button that cuts it to a few days; FM clears it as days pass | ✅ |
| Fitness and match sharpness | Edit both in the player editor (0-10000) or with mass edit. Confirmed in game | ✅ |
| Happiness | Edit it (1-20) in the player editor or with mass edit. Confirmed in game | ✅ |
| Club and staff reputation | Edit a club's reputation (0-10000, offsets confirmed against the game by ranking clubs) and staff reputation (current/home/world, labels unverified). In the editors and mass edit | ✅ |
| Club facilities | Training, Youth and Academy Coaching (1-20) in the club editor and mass edit. Confirmed in game by live edits. **Corporate and Youth Recruitment are not located yet** | ✅ / 🔜 |
| Affiliates | Link records found (see docs/reverse-engineering.md) but not editable yet | 🔜 |
| Bans | Not located yet | 🔜 |
| Mass edit | "Mass edit…" on the Players, Staff and Clubs lists: change one thing for everyone in the list as filtered (add, subtract, set, multiply by %, raise to at least, cap at most). Two-click confirmation with a real before → after example, one-click undo. Confirmed in game | ✅ |
| Role ratings | 32 roles scored 0–100 from their key (3x) and preferable (1x) attributes. Every player gets a best role (among positions they can play); pick a role to rank everyone for it, filter by minimum rating, "needs the position (12+)" toggle; the editor lists a player's six best roles; CSV export. **An estimate**: FM and Genie Scout use their own internal formulas | ✅ |

## Safety
- Before every write the editor checks that the address still holds the same player, staff member, club or contract. If you load another save, it refuses to write until you click **Attach** again.
- If the game's version differs from the one the layout was made for, it asks before allowing any edit.
- **Revert changes** and mass-edit undo only cover the current attach.

## Requirements
- Windows 10/11 and FM27. The tested target is Xbox / PC Game Pass builds 0.9.2562.0 and 0.9.2667.0.
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Administrator rights, which are needed to read and write another process's memory. The app asks for them itself.

## Run it
Prebuilt zips will appear under Releases once a version is tagged. To build it yourself:

1. Start FM27 and load a save.
2. Build and start the editor (a UAC prompt appears):
   ```powershell
   cd <the folder you cloned this repo into>
   dotnet build -c Release
   .\src\FmEditor.App\bin\Release\net8.0-windows\FmEditor.exe
   ```
3. The editor attaches by itself (or click **Attach to FM27**); pick a player and move the sliders. Reopen the player's screen in FM to see changes.

## Continuous integration
GitHub Actions builds the solution and runs the test suite on Windows for every push and pull request.

## Project layout
```
src/FmEditor.Memory     Win32 process/memory access, RTTI class lookup, scanners
src/FmEditor.Game       Game model: GameSession, Player, Staff, indexes, layouts
src/FmEditor.App        WPF editor (MVVM, CommunityToolkit.Mvvm)
tools/FmEditor.Probe    Checks that we can attach and which runtime FM27 uses
tools/FmEditor.Scanner  Reverse-engineering toolkit: scan / peek / poke / rtti / refs / find /
                        strings / objects / analyze / players / staff
tests/FmEditor.Tests    xUnit tests on captured real bytes (run: dotnet test)
layouts/                Memory layout per game build (offsets as data, not code)
docs/                   Reverse-engineering guide: how everything was found, and how to help
```

## Contributing
The most valuable help is **mapping more fields**: staff Determination, contract bonuses
and clauses, and bans. `docs/reverse-engineering.md` explains the techniques: value scans, RTTI, statistics across all
players, and test edits. When FM updates, a new `layouts/fm27-<build>.json` is usually all that's needed.

## License
Released under the **GNU General Public License v3.0**. See [LICENSE](LICENSE). Forks must stay open source.
This project is not affiliated with Sports Interactive or SEGA; "Football Manager" is their trademark.
