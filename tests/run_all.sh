#!/bin/bash
# WaypointMarker - Copyright (C) 2026 asalehtx
# SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
# Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
# Builds WaypointMarker.dll and runs every offline check.
#
#   tests/run_all.sh [runs]        runs = how many times in a row each test program must pass (default 10)
#
# 1. build.sh                      the real plugin DLL (Microsoft's compiler, .NET 2.0 runtime, AnyCPU)
# 2. Tests.cs                      the engine with a fake game and a fake drawer: math, the place table, search,
#                                  settings, saved places, the marker, dungeons, every command, the window's data
#    RouteTests.cs                 the fast routes: the table's travel data, the planner on a small made-up world and
#                                  against a slow, plain way of finding the best route
#    RouteEngineTests.cs           the engine following a route, learning recalls and portals, the route commands,
#                                  and the real table (Emily Yarow from Holtburg)
#    QuestTests.cs                 the quest table and the engine walking a quest: finding one, what ticks a step
#                                  off (chat, the pack, a portal), holding, dropping, relogs, and the real table;
#                                  since 1.9 a step's monsters in sight: which one takes the marker, when another
#                                  does, when none does, and a game that won't say what it shows; since 1.10 the
#                                  portal after a step that has no sign of its own, and Dark Isle Flagging (the
#                                  quest written down by hand) fact by fact and walked from Lanaith to Dark Isle;
#                                  since 1.11 the diamonds on a kill step's other monsters within reach (which ones,
#                                  where, how big, /wp reach) and what a step's marker looks like: the !, the ?,
#                                  or a diamond alone, for every kind of step and over the whole real table;
#                                  since 1.12 what a level takes, the level a quest is for, the color of its !,
#                                  and the icons over the NPCs around you: who may take what, what is waited
#                                  for, each NPC's own place, /wp npcs, a game that won't say; since 1.14 a quest
#                                  that one of them hands out: which line of chat hands it over, the ! that goes
#                                  and when it shows again, the quest that starts or the list that is offered,
#                                  the quest you follow, /wp autostart, and every such talk of the real table;
#                                  since 1.15 the quest shown in chat with a link that starts it, off as it
#                                  comes, and what a reward pays in experience at your level
#    WindowTests.cs                the window's sizes and text fitted to them; res/mainView.xml held to both;
#                                  since 1.15 the Favorites list: Save mark, Save here, a click, Forget and its
#                                  question, the file shared with /wp save, a second game window
#    TrackerTests.cs               the quest tracker: reading /myquests lines, the three tabs, search, timers, kill
#                                  lines, Refresh (one /myquests per click, nothing with the switch off), the
#                                  character's file; and since 1.7 sets of marks, the flag rows at the head of the
#                                  quest table, and the Restart / Hand in button on a row: when it shows, what a
#                                  click starts; since 1.8 Waypoint on a kill task under way: the marker on what
#                                  it has you kill, with the row's count
#    XpTests.cs                    since 1.13 the picks of experience: their rows of the quest table, the sums, what
#                                  a pick is to a character (open, on a timer, done, not for its level; the first
#                                  time and the times after; a hundred of a thing or ten), /wp xp, starting one,
#                                  hiding picks and the bonus, the window's list, the star on the tracker's
#                                  timers, and the real table
#    MapFixture.cs                 since 1.16 the map, on files made here from nothing that are laid out like the
#    MapTests.cs                   game's two data files (a made-up world: the game's own files are not on the
#    MapEngineTests.cs             machine the tests run on): reading such a file (its tree of records, chains of
#                                  blocks, files that are damaged), the land and the buildings on it, rooms and
#                                  their shapes, a dungeon's map and its levels, finding and opening the files,
#                                  the land read in a thread of its own; the canvas, the letters, the land's
#                                  picture and a dungeon's, color by color; and the engine's side: opening and
#                                  closing, /wp map and its words, what is on the map (you, the marker, places,
#                                  favorites, the quest you follow, NPCs with a quest for you), a pull, the
#                                  wheel, a click, a dungeon's levels, three thousand things done in any order;
#                                  and that the game is sent nothing and its files are left as they were
# 3. DecalSim.cs + FakeDecal.cs    the real PluginCore.cs, DecalDrawer.cs and MainView.cs against a stand-in Decal: a
#    + FakeViews.cs                whole session (login, marker, icons, 3D objects that fail or go stale, portals,
#                                  logoff, relog, two characters, files that can't be written, a routes session with
#                                  the game's chat, spell casts, deaths and the portals Decal shows, a quests session)
#                                  and, since 1.6, the window itself: stand-in controls made from res/mainView.xml,
#                                  with buttons pressed, boxes typed in, tabs opened and rows clicked; a tracker
#                                  session from /myquests in chat to the three lists; since 1.11 the monsters'
#                                  diamonds as Decal objects (made, put away, used again, stale, not to be made);
#                                  since 1.12 the icons over NPCs from Decal's lists of NPCs, vendors and the pack;
#                                  since 1.13 the XP tab: its list from the table in the DLL, the level and the pack
#                                  as Decal has them, its Refresh, Go, the stars, two characters, and no window;
#                                  since 1.14 an NPC's own words in chat starting its quest, and /wp autostart;
#                                  since 1.15 the quest shown with its link, a settings file from 1.14, and the
#                                  Favorites tab through the real window code: the box, the buttons, the list;
#    + FakeVirindi.cs              since 1.16 the map's window: the real MapView.cs against stand-ins for the
#                                  classes of Virindi View Service it uses (a window, a layout that passes the
#                                  mouse on as Virindi's does, a picture box, buttons, boxes): the picture from
#                                  the made-up files, the mouse, the buttons, its size, closing and opening,
#                                  logoff and login, shutdown, no Virindi View Service, a window that can't be made
# 4. check_plugin.py               the built DLL itself: runtime, references, every Decal / VVS / framework call it
#                                  makes resolved in the real DLLs (Decal.Adapter 2.9.7.5 and 2.9.8.3), the short
#                                  list of Decal's actions it may use (writing to chat, and /myquests typed for you),
#                                  embedded files, the window layout, the icons, the place table, the quest table
#                                  (since 1.13 with the picks' rows held to what the plugin relies on); and one version
#                                  everywhere: the DLL's, src/Engine.cs's, and the newest entry of CHANGELOG.md;
#                                  since 1.12.1 whose it is, everywhere: the DLL's file properties, every license
#                                  header, and the added terms in NOTICE.md (/wp about and the lines in help,
#                                  status and the window are held by the engine tests and the simulation);
#                                  since 1.16 that the map only reads: one place opens the game's files (for
#                                  reading, shared with the game), one line keeps the folder you picked and
#                                  nothing else of the map's writes a file, the registry is only read, no
#                                  program is started, one thread is made; and the map's letters in the DLL
#
# 5. the place table            (only when the ACE world database is on this machine) rebuilt from the database
#                                  with tools/build_places.py and compared byte for byte with the embedded one
# 6. the quest table            the same for tools/build_quests.py (with tools/quests_by_hand.txt, whose reader the
#                                  tool's selftest checks line by line) and res/quests.tsv.gz (takes about two minutes),
#                                  and every quest flag of that database through the quest tracker's rules,
#                                  with a count of how many of them the table ties to a quest
#
# Needs: mono + mcs (apt: mono-devel), python3 with dnfile (pip install dnfile), and what build.sh needs.
# Everything is looked for under deps/ in the project folder. The same environment variables as build.sh
# point elsewhere, plus:
#   DECAL_NEW   folder with a newer Decal.Adapter.dll to check against as well (deps/Decal/2.9.8.3)
#   MONO_FW     a .NET 4.x framework folder, to prove the DLL also binds on the newer runtime
#   ACE_BASE    ACE-World-16PY/Database/3-Core            (git checkout 8bcf8f5; deps/ACE-World-16PY/...)
#   ACE_PATCHES ACE-World-16PY-Patches/Database/Patches   (git checkout f5edf9b; deps/ACE-World-16PY-Patches/...)
#               (the folders tools/build_places.py and tools/build_quests.py read are listed at their tops)
#   UB_DUNGEONS UtilityBelt/Resources/dungeons.csv        (dgarson/UtilityBelt 77c39a8; deps/UtilityBelt/...)
set -e
set -o pipefail
cd "$(dirname "$0")/.."

RUNS=${1:-10}
REF20=${REF20:-deps/dotnet20}
DECAL=${DECAL:-deps/Decal/2.9.7.5}
DECAL_NEW=${DECAL_NEW:-deps/Decal/2.9.8.3}
VVS=${VVS:-deps/VirindiViewService.dll}
MONO_FW=${MONO_FW:-/usr/lib/mono/4.5}
ACE_BASE=${ACE_BASE:-deps/ACE-World-16PY/Database/3-Core}
ACE_PATCHES=${ACE_PATCHES:-deps/ACE-World-16PY-Patches/Database/Patches}
UB_DUNGEONS=${UB_DUNGEONS:-deps/UtilityBelt/UtilityBelt/Resources/dungeons.csv}
STAMP="ACE-World-16PY 8bcf8f5 2025-10-04 + Patches f5edf9b 2026-10-08"
ENGINE="src/Geo.cs src/TextFit.cs src/Camera.cs src/Places.cs src/Route.cs src/Quests.cs src/Settings.cs src/Interfaces.cs src/Tracker.cs src/Xp.cs src/Engine.cs src/EngineQuests.cs src/EngineTracker.cs src/EngineXp.cs src/Dat.cs src/MapData.cs src/MapDraw.cs src/MapSource.cs src/EngineMap.cs"

echo "== 1. build"
./build.sh
mkdir -p build

echo "== 2. engine tests ($RUNS runs)"
mcs -nologo -warn:4 -nowarn:0219,0414 -out:build/tests.exe $ENGINE tests/Tests.cs tests/RouteTests.cs tests/RouteEngineTests.cs tests/QuestTests.cs tests/WindowTests.cs tests/TrackerTests.cs tests/XpTests.cs \
  tests/MapFixture.cs tests/MapTests.cs tests/MapEngineTests.cs
for i in $(seq "$RUNS"); do
  mono build/tests.exe res/places.tsv.gz res/quests.tsv.gz | tail -1
done

echo "== 3. plugin simulation ($RUNS runs)"
mcs -nologo -warn:4 -nowarn:0219,0414 -r:System.Xml.dll -out:build/sim.exe \
  -resource:res/places.tsv.gz,WaypointMarker.places.tsv.gz \
  -resource:res/quests.tsv.gz,WaypointMarker.quests.tsv.gz \
  -resource:res/bang.png,WaypointMarker.bang.png \
  -resource:res/question.png,WaypointMarker.question.png \
  -resource:res/bang_green.png,WaypointMarker.bang_green.png \
  -resource:res/bang_gray.png,WaypointMarker.bang_gray.png \
  -resource:res/question_green.png,WaypointMarker.question_green.png \
  -resource:res/question_gray.png,WaypointMarker.question_gray.png \
  -resource:res/diamond_green.png,WaypointMarker.diamond_green.png \
  -resource:res/diamond_gray.png,WaypointMarker.diamond_gray.png \
  -resource:res/diamond.png,WaypointMarker.diamond.png \
  -resource:res/mainView.xml,WaypointMarker.mainView.xml \
  -resource:res/mapfont.bin.gz,WaypointMarker.mapfont.bin.gz \
  -resource:res/mapart.bin.gz,WaypointMarker.mapart.bin.gz \
  -define:VVS_STANDIN \
  $ENGINE src/DecalDrawer.cs src/PluginCore.cs src/MainView.cs src/MapView.cs src/VirindiViews/Wrapper.cs \
  tests/FakeDecal.cs tests/FakeViews.cs tests/FakeVirindi.cs tests/MapFixture.cs tests/DecalSim.cs
for i in $(seq "$RUNS"); do
  T=$(mktemp -d)                      # the plugin writes under Documents: give each run an empty home
  HOME="$T" mono build/sim.exe | tail -1
  rm -rf "$T"
done

echo "== 4. the built DLL"
python3 -I tests/check_plugin.py out/WaypointMarker.dll . \
  --decal "$DECAL/Decal.Adapter.dll" --decal "$DECAL_NEW/Decal.Adapter.dll" \
  --vvs "$VVS" --framework "$REF20" --framework "$MONO_FW"

echo "== 5. the place table"
python3 -I tools/build_places.py --selftest
if [ -d "$ACE_BASE" ] && [ -d "$ACE_PATCHES" ] && [ -f "$UB_DUNGEONS" ]; then
  T=$(mktemp -d)
  python3 -I tools/build_places.py "$ACE_BASE" "$ACE_PATCHES" "$UB_DUNGEONS" "$T/places.tsv" --stamp "$STAMP"
  gzip -dc res/places.tsv.gz | cmp - "$T/places.tsv"
  gzip -9n < "$T/places.tsv" | cmp - res/places.tsv.gz
  echo "  rebuilt from the ACE world database: identical to res/places.tsv.gz ($(grep -vc '^#' "$T/places.tsv") rows)"
  rm -rf "$T"
else
  echo "  (ACE world database not found here: rebuild check skipped)"
fi

echo "== 6. the quest table"
python3 -I tools/build_quests.py --selftest
if [ -d "$ACE_BASE" ] && [ -d "$ACE_PATCHES" ]; then
  T=$(mktemp -d)
  python3 -I tools/build_quests.py "$ACE_BASE" "$ACE_PATCHES" "$T/quests.tsv" --stamp "$STAMP" --flags "$T/flags.tsv" 2>&1 | tail -3
  gzip -dc res/quests.tsv.gz | cmp - "$T/quests.tsv"
  gzip -9n < "$T/quests.tsv" | cmp - res/quests.tsv.gz
  echo "  rebuilt from the ACE world database: identical to res/quests.tsv.gz ($(grep -c '^Q' "$T/quests.tsv") quests)"
  # the quest tracker reads what the server prints about these same flags: every one of them through its rules
  mono build/tests.exe --stock "$T/flags.tsv" res/quests.tsv.gz | tail -5
  rm -rf "$T"
else
  echo "  (ACE world database not found here: rebuild check skipped)"
fi

echo "== all passed"
