# Notices: where WaypointMarker's parts come from

This is a plain list of sources and their terms, not legal advice.

## WaypointMarker itself

Copyright (C) 2026 asalehtx

Licensed under the GNU Affero General Public License, version 3 (SPDX: AGPL-3.0-only). The full text is in [LICENSE](LICENSE). That covers everything in this repository that the sections below don't attribute to someone else: the code in `src/` (except `src/VirindiViews/`), `tools/`, `tests/`, the build scripts, the window layout, the pictures and the documentation.

The plugin exists because of the ACEmulator (ACE) project. Its two tables are derived from ACE's world database, and what it knows about how a server behaves was read in ACE's server code. See sections 1, 2 and 8.

### Additional terms (section 7 of the license), from version 1.12.1 on

Section 7 of the GNU Affero General Public License, version 3, lets a copyright holder add a few kinds of terms to their own material. Two are added here. They apply to WaypointMarker's own material as described above, from version 1.12.1 on.

1. **The author credit stays (section 7(b)).** The notice "Copyright (C) 2026 asalehtx" and the address of this repository, https://github.com/asalehtx/WaypointMarker, must be kept, readable and unchanged, wherever WaypointMarker has them: in the headers of the source files, in the assembly information that becomes the DLL's file properties, and in the legal notices the plugin shows (`/wp about`, `/wp help`, `/wp status` and the last line of the window's Options tab). A work that contains this material keeps showing them. You may put a notice of your own next to them.

2. **Where it comes from is not misrepresented, and a changed version is marked (section 7(c)).** You may not present this material, or a work based on it, as written by someone else, or present a changed version as the original WaypointMarker. A changed version must be marked in a reasonable way as different from the original: for example by a different name, or by a line in the notices it shows that says who changed it and when.

These two terms add to what the license asks anyway (its sections 4 and 5: keep the notices, and say that you changed the work and when). They take none of its permissions away. They do not apply to what the sections below attribute to someone else, such as the two tables derived from ACE's data and the window code in `src/VirindiViews/`. Versions 1.8 and 1.12 were published without them and stay that way.

## 1. The place table (`res/places.tsv.gz`, also inside `WaypointMarker.dll`)

Names, jobs and positions of NPCs, vendors, portals, lifestones, towns and dungeons; where each portal drops you and who may use it; the recall spells with a fixed landing spot; and which landblocks are land (worked out from the table of wilderness spawns). All taken from the ACE world database:

| Source | Where | Commit |
| --- | --- | --- |
| ACE-World-16PY | https://github.com/ACEmulator/ACE-World-16PY | 8bcf8f5 (October 4, 2025) |
| ACE-World-16PY-Patches | https://github.com/ACEmulator/ACE-World-16PY-Patches | f5edf9b (October 8, 2026) |

Both are published by the ACEmulator project under the GNU Affero General Public License, version 3. The table is a changed, cut-down form of that data. `tools/build_places.py` is the program that makes it, and `tests/run_all.sh` checks that it reproduces the shipped table byte for byte from those two commits.

What that means in practice: if you pass the plugin on, changed or not, pass on its source as well (this repository, or a copy of it), and keep `LICENSE` and this file with it.

How spawned NPCs are placed follows the rules in ACE's server code (`Source/ACE.Server/Entity/GeneratorProfile.cs`, https://github.com/ACEmulator/ACE). No ACE code is in the plugin.

The fast routes go by a few more facts read out of that server code, at commit 65aed57 (November 25, 2026): the lines the server puts in chat when a recall starts, a tie takes or you attune to a lifestone; where it sets you down when you die; what a portal checks before it lets you through (level, the portal's restriction flags, a quest flag); which portals Portal Recall and the tie spells accept; and how running speed follows from the Run skill. The files: `Source/ACE.Server/WorldObjects/Portal.cs`, `Portal_Properties.cs`, `Lifestone.cs`, `Player_Location.cs`, `Player_Death.cs`, `Player_Magic.cs`, `WorldObject_Magic.cs`, `Source/ACE.Server/Physics/Animation/MovementSystem.cs`, `Source/ACE.Entity/Enum/PortalBitmask.cs` and, for the game's own words when a recall, a tie or a cast is refused, `Source/ACE.Entity/Enum/WeenieError.cs`. Again facts, not code.

## 2. The quest table (`res/quests.tsv.gz`, also inside `WaypointMarker.dll`)

Quests as lists of steps: who starts one, what to kill, loot, pick up, buy or make, who takes it in the end, what the reward is, and where each of those stands. Worked out by `tools/build_quests.py` from the same two commits of the ACE world database as the place table (its folders 1 RegionDescExtendedData, 4 CraftTable, 6 LandBlockExtendedData, 8 QuestDefDB, 9 WeenieDefaults and B GameEventDefDB), so the same license applies: GNU Affero General Public License, version 3. The table is a changed, cut-down form of that data. `tests/run_all.sh` checks that the program reproduces the shipped table byte for byte.

What the table holds of the game's own words: the names of NPCs, monsters and items, and for about half the steps a piece of what an NPC or object says when the step goes through, 32 characters at most, so the plugin can tell that answer from the NPC's other answers when it comes up in your chat.

The table also says which of the server's quest flags belong to which of its quests (the rows at its head: 2,405 flags, by the names the database gives them). Worked out by the same program from the same data: which flag a reward stamps, which flag a kill task counts on, which flag an item or chest of a step carries, which quests ask for a society's rank. It also has 342 short quests for things that have a timer of their own (a monster's drop, a chest, an item on the ground): the thing's name, what drops or holds it, and where that stands. Same source, same license.

How the server runs those scripts, what counts as a quest flag being set, which of a monster's items land on its corpse, and the lines the server puts in chat when you give an item or score a kill for a task were read out of ACE's server code at commit 65aed57 (November 25, 2026): `Source/ACE.Server/WorldObjects/Managers/EmoteManager.cs`, `Source/ACE.Server/Managers/QuestManager.cs`, `Source/ACE.Server/WorldObjects/Player_Inventory.cs`, `Creature_Death.cs`, `Creature_Equipment.cs`, `Container.cs`, `Vendor.cs`, and from `Source/ACE.Entity/Enum`: `EmoteType.cs`, `EmoteCategory.cs`, `DestinationType.cs`, `RegenLocationType.cs`, `WeenieType.cs` and the `Property*.cs` files. Facts, not code: no ACE code is in the plugin or in the tool.

One quest in the table has the order of its steps written down by hand, in `tools/quests_by_hand.txt`: Dark Isle Flagging (since 1.10). That order, the note that Vissidal Island takes a quest of its own, and the name that quest goes by among players (Gateway to the Deep, which the table can now be searched by) follow the quest's walkthrough on the Asheron's Call Community Wiki, https://asheron.fandom.com/wiki/Dark_Isle_Flagging, as read on December 1, 2026. No text of that page is in the table or in the plugin. The steps are in this project's own words, and everything they name (the NPC, the portals, the monster, its key, the gate, the spire, where each stands, the level, the quest flags) is read from the ACE world database by the same program, which checks each line of that file against the data. For it the program goes by a few more facts of ACE's server code at the same commit: the line the server puts in chat when a key opens a lock (`Source/ACE.Server/WorldObjects/Lock.cs`; that a door closes and locks itself again after half a minute, which the guide mentions, is `Door.cs`), and how a creature's death summons a portal, where that portal appears, what it is called and that it carries the quest flag of the portal it stands for (`WorldObject_Magic.cs`, `Managers/EmoteManager.cs`). Which spells summon which of a creature's two linked portals is from the database's folder 2 SpellTableExtendedData: eleven rows, written into the program as a list.

The picks of experience (since 1.13: 54 rewards that are a share of a level, in the rows after the flag rows) are worked out by the same program from the same data: what an NPC's script pays for a thing handed over or for being talked to, which flags it asks about and which it stamps, and which quests of the table lead to it. Which of those rewards are picks is this project's own rule (`xp_tier` in `tools/build_quests.py`). The server's sum for such a reward (the share of what the level takes, rounded, then its bounds) and its test of whether a flag holds a quest back were read in ACE's server code at the same commit: `Source/ACE.Server/WorldObjects/Player_Xp.cs`, `Managers/EmoteManager.cs` and `Source/ACE.Server/Managers/QuestManager.cs`. No ACE code is in the plugin.

The level a quest is for (since 1.12) is worked out from what a level takes: the experience a character has in all at a level is (level + 5)^5 / 9 - 864. That is a fact about the game's own table, not code or text from anywhere. It was checked at both ends: level 275 comes to 191,226,310,247, the number ACE's server code has for the top level (`Source/ACE.Server/Command/Handlers/AdminCommands.cs`, same commit), and level 127 to 4,452,737,184, as in the level table of the Asheron's Call wiki at https://loresraat.org/wiki/Xp (read December 1, 2026). How the server sizes a reward that is a share of a level, and that it holds the rounded share against the cap, is `Source/ACE.Server/WorldObjects/Player_Xp.cs`.

How far out a kill step's monsters get a diamond of their own (since 1.11) starts at 75 m. That number is a fact of ACE's server code at the same commit, not code from it: a spell reaches 75 m at most (`Source/ACE.Server/WorldObjects/Player_Magic.cs`, with the number in `Player.cs`), and a missile 85 yards, about 78 m (`Creature_Missile.cs`).

## 3. Dungeon names

The list of dungeon landblocks and their names is UtilityBelt's `Resources/dungeons.csv`, from https://github.com/dgarson/UtilityBelt at commit 77c39a8 (November 22, 2021). That repository has no license file. The names themselves are the game's. The file is not in this repository; `tools/build_places.py` reads it when the place table is made.

## 4. The window code (`src/VirindiViews/*.cs`)

Virindi's MetaViewWrappers, the standard way for a Decal plugin to use Virindi View Service when it's loaded and Decal's own views when it isn't. Copied unchanged from https://github.com/Mag-nus/DecalPluginTemplates (commit 5246e71, MIT License). Each file carries this notice, which also covers the copy compiled into `WaypointMarker.dll`:

```
Copyright (c) 2009 VirindiPlugins

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```

## 5. The pictures (`res/bang.png`, `res/question.png`, `res/diamond.png`, and since 1.12 the same three in green and in gray)

Drawn for this plugin by `tools/make_icons.py` from plain shapes. The "?" uses the outline of the question mark in the DejaVu Sans Bold font, which is free to use. The game's own contract icon (`/wp icon contract`) is read from the game's files by Decal at run time. It is not in this repository or in the release.

## 6. Where the game keeps its camera (`src/Camera.cs`)

The plugin reads the camera from the game client's memory: one pointer and the first 256 bytes of the object it points to. Where that is, and how those bytes are laid out, are facts about acclient.exe 11.6096 (the 2015 end-of-retail client). They were looked up in, and agree across, three public sources:

| Source | Where | Commit |
| --- | --- | --- |
| Chorizite ACBindings | https://github.com/Chorizite/ACBindings | 68016d2 (January 16, 2026) |
| CameraDolly | https://github.com/trevis/CameraDolly | c1f4c8d (January 20, 2026) |
| acclient reverse-engineering notes (MIT License, Copyright (c) 2026 Mag-nus) | https://github.com/Mag-nus/acclient-AI-RE | 62da601 (November 28, 2026) |

Used from them: the address of the SmartBox pointer, the offsets of the camera position, rotation, field of view and player id inside it, and how the client's renderer reads the rotation. No code from any of them is in the plugin, and the game client itself is not in this repository or in the release.

## 7. How wide letters are in the window (`src/TextFit.cs`)

The sizes of the window's lists and the widths of its letters were measured in two screenshots of the window as Virindi View Service draws it. The table of letter widths was then filled in from the advance widths of Liberation Serif (SIL Open Font License 1.1, https://github.com/liberationfonts), a font with the metrics of Times New Roman, scaled until fourteen lines in the screenshots came out within 3 px. Numbers only: no font is in the plugin.

## 8. The quest tracker (`src/Tracker.cs`, `src/EngineTracker.cs`)

What the tracker lists is not the plugin's data: it reads what the server prints for `/myquests` in your chat window. (It also looks a flag up in the quest table, to tell which quest it belongs to: see 2.) How those lines are laid out (the flag's name, solves, the time of the last one, the description, the most solves and the wait between them), what the two numbers mean for whether a quest can be solved again, and how a kill task counts were read out of ACE's server code at commit 65aed57 (November 25, 2026): `Source/ACE.Server/Command/Handlers/PlayerCommands.cs` (the `/myquests` command, which says it follows GDLE's format so that plugins can read both) and `Source/ACE.Server/Managers/QuestManager.cs`. Facts, not code.

The three tabs are named the way UtilityBelt names its quest tracker's (Timed, KillTask, Once), so that anyone who knows that one finds their way here. That UtilityBelt asks for `/myquests` at login and hides the answer was read in its `Tools/QuestTracker.cs` (https://github.com/dgarson/UtilityBelt, commit 77c39a8). No UtilityBelt code is in the plugin, and which flag goes on which tab is this plugin's own rule.

That rule was tried on every quest flag of the ACE world database (the two commits named under 1). `tools/build_quests.py --flags` lists them, and `tests/run_all.sh` puts each one through the rule when the database is on the machine. The list itself is not in this repository.

That some flags are sets of marks and no counts is told from the flags' own limits and descriptions in that same list: a limit of all ones, and from 1,023 down the word "bit" in the name or the description.

## 9. Used to build and check it, not included

- `Decal.Adapter.dll` 2.9.7.5 and 2.9.8.3, `VirindiViewService.dll` 1.0.0.47: reference copies from https://github.com/Mag-nus/Mag-Plugins (lib folder)
- `Decal.Interop.D3DService.dll`: Decal's interop assembly, compile-time only
- .NET 2.0 reference assemblies: https://github.com/mono/reference-assemblies (v2.0)
- Microsoft's C# compiler from the .NET 8 SDK, Mono for running the tests, Python with dnfile and Pillow for the checker and the icons

## Names

Asheron's Call is a trademark of its owner. Decal, Virindi View Service, UtilityBelt, ThwargLauncher and ACE belong to their own authors. WaypointMarker is not affiliated with or endorsed by any of them.
