# Notices: where WaypointMarker's parts come from

This is a plain list of sources and their terms, not legal advice.

## WaypointMarker itself

Copyright (C) 2026 asalehtx

Licensed under the GNU Affero General Public License, version 3 (SPDX: AGPL-3.0-only). The full text is in [LICENSE](LICENSE). That covers everything in this repository that the sections below don't attribute to someone else: the code in `src/` (except `src/VirindiViews/`), `tools/`, `tests/`, the build scripts, the window layout, the pictures and the documentation.

The plugin exists because of the ACEmulator (ACE) project. Its two tables are derived from ACE's world database, what it knows about how a server behaves was read in ACE's server code, and how the game's data files are laid out was read in ACE's reader for them. See sections 1, 2, 8 and 9.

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

The license of DejaVu Sans Bold, for that outline:

```
Fonts are (c) Bitstream (see below). DejaVu changes are in public domain. Glyphs imported from Arev fonts are (c) Tavmjung Bah (see below)

Bitstream Vera Fonts Copyright
------------------------------

Copyright (c) 2003 by Bitstream, Inc. All Rights Reserved. Bitstream Vera is
a trademark of Bitstream, Inc.

Permission is hereby granted, free of charge, to any person obtaining a copy
of the fonts accompanying this license ("Fonts") and associated
documentation files (the "Font Software"), to reproduce and distribute the
Font Software, including without limitation the rights to use, copy, merge,
publish, distribute, and/or sell copies of the Font Software, and to permit
persons to whom the Font Software is furnished to do so, subject to the
following conditions:

The above copyright and trademark notices and this permission notice shall
be included in all copies of one or more of the Font Software typefaces.

The Font Software may be modified, altered, or added to, and in particular
the designs of glyphs or characters in the Fonts may be modified and
additional glyphs or characters may be added to the Fonts, only if the fonts
are renamed to names not containing either the words "Bitstream" or the word
"Vera".

This License becomes null and void to the extent applicable to Fonts or Font
Software that has been modified and is distributed under the "Bitstream
Vera" names.

The Font Software may be sold as part of a larger software package but no
copy of one or more of the Font Software typefaces may be sold by itself.

THE FONT SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS
OR IMPLIED, INCLUDING BUT NOT LIMITED TO ANY WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT OF COPYRIGHT, PATENT,
TRADEMARK, OR OTHER RIGHT. IN NO EVENT SHALL BITSTREAM OR THE GNOME
FOUNDATION BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, INCLUDING
ANY GENERAL, SPECIAL, INDIRECT, INCIDENTAL, OR CONSEQUENTIAL DAMAGES,
WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF
THE USE OR INABILITY TO USE THE FONT SOFTWARE OR FROM OTHER DEALINGS IN THE
FONT SOFTWARE.

Except as contained in this notice, the names of Gnome, the Gnome
Foundation, and Bitstream Inc., shall not be used in advertising or
otherwise to promote the sale, use or other dealings in this Font Software
without prior written authorization from the Gnome Foundation or Bitstream
Inc., respectively. For further information, contact: fonts at gnome dot
org.

Arev Fonts Copyright
------------------------------

Copyright (c) 2006 by Tavmjong Bah. All Rights Reserved.

Permission is hereby granted, free of charge, to any person obtaining
a copy of the fonts accompanying this license ("Fonts") and
associated documentation files (the "Font Software"), to reproduce
and distribute the modifications to the Bitstream Vera Font Software,
including without limitation the rights to use, copy, merge, publish,
distribute, and/or sell copies of the Font Software, and to permit
persons to whom the Font Software is furnished to do so, subject to
the following conditions:

The above copyright and trademark notices and this permission notice
shall be included in all copies of one or more of the Font Software
typefaces.

The Font Software may be modified, altered, or added to, and in
particular the designs of glyphs or characters in the Fonts may be
modified and additional glyphs or characters may be added to the
Fonts, only if the fonts are renamed to names not containing either
the words "Tavmjong Bah" or the word "Arev".

This License becomes null and void to the extent applicable to Fonts
or Font Software that has been modified and is distributed under the
"Tavmjong Bah Arev" names.

The Font Software may be sold as part of a larger software package but
no copy of one or more of the Font Software typefaces may be sold by
itself.

THE FONT SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO ANY WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT
OF COPYRIGHT, PATENT, TRADEMARK, OR OTHER RIGHT. IN NO EVENT SHALL
TAVMJONG BAH BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
INCLUDING ANY GENERAL, SPECIAL, INDIRECT, INCIDENTAL, OR CONSEQUENTIAL
DAMAGES, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
FROM, OUT OF THE USE OR INABILITY TO USE THE FONT SOFTWARE OR FROM
OTHER DEALINGS IN THE FONT SOFTWARE.

Except as contained in this notice, the name of Tavmjong Bah shall not
be used in advertising or otherwise to promote the sale, use or other
dealings in this Font Software without prior written authorization
from Tavmjong Bah. For further information, contact: tavmjong @ free
. fr.
```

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

## 9. The map's ground: your game's own files (`src/Dat.cs`, `src/MapData.cs`, `src/MapSource.cs`)

The land and the rooms the map draws are not in this repository and not in the plugin. The plugin reads them, while it runs, from two data files of your own game installation (`client_cell_1.dat` and `client_portal.dat`), where they are, and only reads. Those files are their owner's. Nothing from them is copied into the plugin, shipped with it, or sent anywhere.

How those files are laid out was read in ACE's `ACE.DatLoader` (https://github.com/ACEmulator/ACE, `Source/ACE.DatLoader`, at commit 65aed57, November 25, 2026; AGPL-3.0): the header, the tree of records by id, a record as a chain of blocks; a landblock's 81 kinds of ground and 81 heights; where its buildings stand and each one's model; a room's record; a file of rooms' shapes with its corners, faces and three trees; the region's table of heights; and since 1.18 a building's model (`FileTypes/GfxObj.cs`: its pictures, its corners, the faces that stop you and the faces it draws, each with its tree) and the way the game packs a count into one, two or four bytes (`ReadCompressedUInt32` in `BinaryReaderExtensions.cs`). Which way a face's corners run, and so which faces are floors, is from ACE's physics code at the same commit (`Source/ACE.Server/Physics/Polygon.cs`). The readers here are written for this plugin, in its own words and for the old C# it is built with, but they follow ACE's readers field by field. Take them as derived from ACE's code: ACE's license is this plugin's license.

Two things were checked against a second reader, the one in Mattekar's source (see 10; its `datpipe/Dat/` and its notes in `re/wire/physics-dat.md`): the names of the tree nodes that have no branches, and the layout of the region's record.

The tests' data files are made up by the tests themselves (`tests/MapFixture.cs`): files laid out the same way, with a small invented world in them.

## 10. The map's look (`src/MapDraw.cs`, `src/EngineMap.cs`, `src/MapView.cs`, the levels in `src/MapData.cs`, and since 1.17 `res/mapart.bin.gz`)

The map is drawn after the map of Mattekar, a fan-made client for Asheron's Call (https://github.com/lack435/mattekar-project; MIT License). Taken from its source, at commit 341c4ab (December 13, 2026):

- the colors of the 32 kinds of ground, of roads and of buildings (`ue/Plugins/AcBridge/Source/AcBridge/Private/MattekarMapRuntimeShared.h`), and the way a hill's slope is turned into light from the north-west (`MattekarMapRuntimeTerrain.cpp` and `tools/map/` there);
- the rules of a dungeon's map (`AcDungeonMap.cpp` and `AcDungeonMap.h` in that folder): which faces of a room are floors and which are walls, that a wall counts when it stands at walking height (its foot no more than 2 m above the floor, its top at least 0.3 m above it), and how floors are sorted into levels: a grid of 6 m bands from the height with the most floor, a level for each band with 20 square meters or more of level floor in it, half a step joining the side of the main floor;
- which sides of a room's face are drawn at all (`datpipe/Exporter.cs`).

And since 1.17, at commit c0689d3 (December 14, 2026), its atlas look:

- the page: the land's colors washed into vellum (#e6dac0) by how light they are, 0.88 of the way close in and 0.76 far out, a color as light as 205 of 255 or lighter being bare page; the coastline's ink (58, 46, 34); the page's fibre, 22% of the rule's color, tiled at 512 to 1024 pixels in two layers that change places as you zoom; the aged edge, a frame whose corners are 100 pixels each way, in the rule's color darkened to 0.8 at three quarters of its strength; the rule a pixel and a half in; the compass rose in the lower right, 18 pixels in, a sixth of the picture's smaller side from 64 to 112 pixels, on pictures of 420 x 315 and more (`AcMapAtlas.cpp`, `AcMapAtlas.h`);
- close in, the land and the water each smoothed over about 24 m, the coast cut where the water's share passes a half and inked, the slope's light, contours every 10 m with every fifth heavier (`MattekarMapRuntimeTerrain.cpp`);
- the page's colors: ground #e6dac0, ink #2a2017, muted ink #5a4630, rule #8a6a2e, red ink #8e2a1e (`ue/Content/Mattekar/UI/Theme/theme.json`, `assets/brand/README.md`);
- the names: a place's in ink with a rim of the page, a town's bigger; a region's in bold muted ink, at 0.6, 0.8 and 0.9 of its strength by the zoom, with a rim of the page (`AcMapSurfaceLabels.cpp`, `AcTextStyle.cpp`);
- the zoom's levels (`AcMapInteraction.h`), and the size of a symbol from the overview to the detail (`AcMapInteraction.cpp`);
- you as a gold arrow edged in black on a dark disc 13 pixels round (`AcMapPlayerArrow.cpp`, `AcMapPlayerArrow.h`);
- where the names of the world's 24 regions sit and at which levels each is written (`ue/Plugins/AcBridge/Resources/Map/canonical_pois_v1.json`). Mattekar's own notice says those names are placed where the Asheron's Call Community Wiki's map of Dereth names them (https://asheron.fandom.com/wiki/Ingame_Map; the wiki's content is under CC BY-SA). What is taken here are facts only: each region's name, where on the map it lies, and at which zooms Mattekar writes it.

And since 1.19, at the same commit c0689d3:

- a filter for each kind of thing on the map, after the row of filters in Mattekar's map window (`ue/Plugins/AcBridge/Source/AcBridge/Private/AcMapWindow.cpp`: cities, outposts, portals, landmarks, dungeons, settlements, lifestones, vendors, regions and the player's own markers). The plugin's set is its own, by the kinds its place table has: quests, NPCs, vendors, towns, portals, dungeons, lifestones, landmarks, regions and favorites;
- the world's eight landmarks, the records of the kind "landmark" in `canonical_pois_v1.json` (Aerlinthe Island, Caulcano, Fumarole Plain, Mount Esper, Obsidian Plains, Obsidian Span, Singularity Caul Island, Ulgrim's Island): their names, where they lie, and that they are drawn from Mattekar's level 5 inward. Mattekar's notice says its records that were not read from the game were placed with reference to the same wiki's maps (CC BY-SA, as above); here too only those facts are taken;
- the landmark's symbol (in the table below).

And since 1.18, at the same commit c0689d3, a building drawn as its own outline (`datpipe/BuildingFootprints.cs` and `ue/Plugins/AcBridge/Source/AcBridge/Private/MattekarMapRuntimeFootprints.cpp`): the outline is the convex hull of the corners the model's drawn faces use, put on a grid of a sixteenth of a meter first, counter-clockwise from its lowest x (then lowest y), with no corner twice and none on a straight side, and cut down to 32 corners by leaving out, again and again, the corner whose triangle with its two neighbors is the smallest (the first of equals); it is turned as the building stands and drawn in the building colors above, a pale middle and a dark rim; a building whose model gives none is a square. The rim's width going by the zoom, a wall kept at least a pixel wide from afar, and the outline from all of a model's corners when its faces can't be read are this plugin's own.

A dungeon drawn as ink on pale paper is its idea too; those colors are this plugin's own. The code is this plugin's: it was written for a map that stands still (Mattekar's turns around the player and goes by the height of the player's feet), so a wall here goes by the floor beside it, which is this plugin's own rule. The roads' rounded bends, the ground moved along instead of painted again, and the sizes of the letters as measured off Mattekar's screen are this plugin's own as well.

Mattekar's pictures in `res/mapart.bin.gz` (1.17; the landmark's symbol since 1.19): made smaller by `tools/make_mapart.py` from its source art (`ue/SourceArt/Mattekar/UI/`, at commit c0689d3), which its own records give as the project's own work ("ProjectAuthored", made without anything of the game's, "Mattekar project contributors", MIT):

| In the plugin | From | SHA-256 of the source picture |
|---|---|---|
| `symbol_city`, 48 x 48 | `MapSymbols/map_symbol_city_128.png` | c8381d7fe0bd88e2f65183aeb142e1c06b035a1e961a399fef5751fa1d3a677f |
| `symbol_dungeon`, 48 x 48 | `MapSymbols/map_symbol_dungeon_128.png` | 369659991a67a00474ff258fed975c7fd44399d2e4edaa61d38a61bf8f5bcfd8 |
| `symbol_landmark`, 48 x 48 (1.19) | `MapSymbols/map_symbol_landmark_128.png` | bdb5f581d1e500d4fe67732c67356e109796e65f6a51e7c0bca13a1cb983c585 |
| `symbol_lifestone`, 48 x 48 | `MapSymbols/map_symbol_lifestone_128.png` | f3f8150137bb58a84f57aac8b73ae9c56d715f0864f6d5f6a47216916bc2b92a |
| `symbol_outpost`, 48 x 48 | `MapSymbols/map_symbol_outpost_128.png` | a8babe6e094fdff3886db3b809ad0a7e9a262799361c7fac4e0c18f2d484f5b4 |
| `symbol_portal`, 48 x 48 | `MapSymbols/map_symbol_portal_128.png` | ccc747dbfc6b4e764b0a2998cf3159e3aa160233fbd72256f7b58590de7f2cee |
| `symbol_settlement`, 48 x 48 | `MapSymbols/map_symbol_settlement_128.png` | e2683a51713b662f25e81b0f9a31d13e37c62238dfa1b0499543aebf98896a08 |
| `symbol_star`, 48 x 48 | `MapSymbols/map_symbol_star_128.png` | d9f769335392d4278826887bae46c4ae64479efeb6cebb146ea71b6f0112fc45 |
| `symbol_vendor`, 48 x 48 | `MapSymbols/map_symbol_vendor_128.png` | 50d369200beeea2c1ee849f29e12b82586eea19982a091fbf3e48944f0fbce3b |
| `rose_ink`, 112 x 117 | `MapOrnaments/map_rose_ink_256.png` | 924ca80a2c7e0c88914dd6de4ba68d2c58bdf69ce71858a43a3db134e5350adf |
| `rose_fill`, 112 x 117 | `MapOrnaments/map_rose_fill_256.png` | 5f12382f559933688b98b1273dc4b9f85613e4d17efd62693083a867b41f5fab |
| `fibre`, 192 x 192 | `MapVellum/map_vellum_fibre_512.png` | 5cf447a69a514708ae82216aee04443f08819f8bf81df07f6385d4747dd643fb |
| `edge`, 200 x 200 | `MapVellum/map_vellum_edge_1024.png` | bfac08de64f205d88409e34ab2a40e11c5ff5105720411ffeb4386abd3d8fa7a |

Other than these pictures, none of Mattekar's own map files are in the plugin or in this repository. Its notice, for what was taken:

```
MIT License

Copyright (c) 2026 Dan Wellman

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## 11. The map's letters (`res/mapfont.bin.gz`, also inside `WaypointMarker.dll`), since 1.17

The names on the map are written with small pictures of letters: every character of Fira Sans 4.203 (Regular at 12 and 15 pixels, Bold at 19, 16 and 14), each as a grid of how much ink a pixel has. These are the sizes and the faces Mattekar's map writes its names in (see 10). `tools/make_font.py` makes the file from the font as Google Fonts has it (https://github.com/google/fonts, `ofl/firasans`; `FiraSans-Regular.ttf` SHA-256 c29556a2719bf613ef3d5e070e40d903a8965d9c081beca1375dc1e6e0f93c23, `FiraSans-Bold.ttf` a4d8e149ecdd4874a0726eb0af894488b3b31c423d6b0017c8f415ed1b795b45; the same files as in Mattekar's source). The font itself is not in the plugin or in this repository; these pictures of its letters are, and they are under the font's own license, the SIL Open Font License 1.1, not the license of the rest of WaypointMarker. The font has no Reserved Font Name. Its license:

```
Copyright (c) 2012-2015, The Mozilla Foundation and Telefonica S.A.

This Font Software is licensed under the SIL Open Font License, Version 1.1.
This license is copied below, and is also available with a FAQ at:
http://scripts.sil.org/OFL


-----------------------------------------------------------
SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007
-----------------------------------------------------------

PREAMBLE
The goals of the Open Font License (OFL) are to stimulate worldwide
development of collaborative font projects, to support the font creation
efforts of academic and linguistic communities, and to provide a free and
open framework in which fonts may be shared and improved in partnership
with others.

The OFL allows the licensed fonts to be used, studied, modified and
redistributed freely as long as they are not sold by themselves. The
fonts, including any derivative works, can be bundled, embedded,
redistributed and/or sold with any software provided that any reserved
names are not used by derivative works. The fonts and derivatives,
however, cannot be released under any other type of license. The
requirement for fonts to remain under this license does not apply
to any document created using the fonts or their derivatives.

DEFINITIONS
"Font Software" refers to the set of files released by the Copyright
Holder(s) under this license and clearly marked as such. This may
include source files, build scripts and documentation.

"Reserved Font Name" refers to any names specified as such after the
copyright statement(s).

"Original Version" refers to the collection of Font Software components as
distributed by the Copyright Holder(s).

"Modified Version" refers to any derivative made by adding to, deleting,
or substituting -- in part or in whole -- any of the components of the
Original Version, by changing formats or by porting the Font Software to a
new environment.

"Author" refers to any designer, engineer, programmer, technical
writer or other person who contributed to the Font Software.

PERMISSION & CONDITIONS
Permission is hereby granted, free of charge, to any person obtaining
a copy of the Font Software, to use, study, copy, merge, embed, modify,
redistribute, and sell modified and unmodified copies of the Font
Software, subject to the following conditions:

1) Neither the Font Software nor any of its individual components,
in Original or Modified Versions, may be sold by itself.

2) Original or Modified Versions of the Font Software may be bundled,
redistributed and/or sold with any software, provided that each copy
contains the above copyright notice and this license. These can be
included either as stand-alone text files, human-readable headers or
in the appropriate machine-readable metadata fields within text or
binary files as long as those fields can be easily viewed by the user.

3) No Modified Version of the Font Software may use the Reserved Font
Name(s) unless explicit written permission is granted by the corresponding
Copyright Holder. This restriction only applies to the primary font name as
presented to the users.

4) The name(s) of the Copyright Holder(s) or the Author(s) of the Font
Software shall not be used to promote, endorse or advertise any
Modified Version, except to acknowledge the contribution(s) of the
Copyright Holder(s) and the Author(s) or with their explicit written
permission.

5) The Font Software, modified or unmodified, in part or in whole,
must be distributed entirely under this license, and must not be
distributed under any other license. The requirement for fonts to
remain under this license does not apply to any document created
using the Font Software.

TERMINATION
This license becomes null and void if any of the above conditions are
not met.

DISCLAIMER
THE FONT SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO ANY WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT
OF COPYRIGHT, PATENT, TRADEMARK, OR OTHER RIGHT. IN NO EVENT SHALL THE
COPYRIGHT HOLDER BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
INCLUDING ANY GENERAL, SPECIAL, INDIRECT, INCIDENTAL, OR CONSEQUENTIAL
DAMAGES, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
FROM, OUT OF THE USE OR INABILITY TO USE THE FONT SOFTWARE OR FROM
OTHER DEALINGS IN THE FONT SOFTWARE.
```

(1.16 wrote its names with DejaVu Sans Bold. That font is no longer in the map's letters; its license is under 5, for the icons' question mark.)

## 12. Used to build and check it, not included

- `Decal.Adapter.dll` 2.9.7.5 and 2.9.8.3, `VirindiViewService.dll` 1.0.0.47: reference copies from https://github.com/Mag-nus/Mag-Plugins (lib folder)
- `Decal.Interop.D3DService.dll`: Decal's interop assembly, compile-time only
- .NET 2.0 reference assemblies: https://github.com/mono/reference-assemblies (v2.0)
- Microsoft's C# compiler from the .NET 8 SDK, Mono for running the tests, Python with dnfile and Pillow for the checker, the icons, the map's letters and its pictures
- The game's own data files. The map's readers were tried on a player's own copy of the cell file. Nothing of those files is in this repository

## Names

Asheron's Call is a trademark of its owner. Decal, Virindi View Service, UtilityBelt, ThwargLauncher, ACE and Mattekar belong to their own authors. WaypointMarker is not affiliated with or endorsed by any of them.
