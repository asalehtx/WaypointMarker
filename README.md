# WaypointMarker

A Decal plugin for Asheron's Call that floats a 3D marker over where you need to go: a quest icon over the target, its name and the distance, and an arrow over your own head that points the way.

Type a name and it knows the place. When the place is far away, it shows the fast way there by portal and recall. Pick a quest and it walks you through it, step by step. Take a quest from an NPC with a "!" over its head and chat shows what it pays, with a link that starts it. Its window lists your own quest timers and kill tasks and the rewards that pay the most experience at your level, and keeps your favorite spots. A map of the land, and of the dungeon you're in, shows your quests, their items and your marks, and a click on it marks a spot.

It shows you things, and that is all it does. It never moves your character, never presses a key and never casts a spell.

## Built on ACE

Everything WaypointMarker knows about the world comes from the [ACEmulator (ACE)](https://github.com/ACEmulator/ACE) project.

- Its place table and its quest table are worked out from ACE's world database: [ACE-World-16PY](https://github.com/ACEmulator/ACE-World-16PY) with [ACE-World-16PY-Patches](https://github.com/ACEmulator/ACE-World-16PY-Patches).
- How a server behaves (what it says in chat when a recall starts, how a quest flag counts, what `/myquests` prints) was read in ACE's server code.

ACE publishes that work under the GNU Affero General Public License, version 3, and this plugin is under the same license. Without the ACE team's years of work there would be nothing for the marker to point at. Thank you.

WaypointMarker is its own project. It is not part of ACE, and the ACE team has not reviewed or endorsed it. [NOTICE.md](NOTICE.md) lists every source and its terms.

## What it does

- **Marks a spot in the 3D world.** `/wp Emily Yarow`, `/wp blacksmith`, `/wp mage academy`, map coordinates, whatever you have selected, or where you stand. The marker is a quest icon (a gold "!" by default), a small gold diamond at the exact spot, the name, and under it the distance. An arrow over your own head points at it, for when it's behind you or behind a hill.
- **Shows the fast way.** When the target is far, it plans the trip over portals, recalls and lifestones, says it once in chat, and puts the marker on the next step.
- **Walks you through quests.** `/wp quest polar ursuin` finds the quest, lists its steps, and moves the marker from step to step as you do them. The marker says what stands under it: "!" over the NPC who has the quest for you, "?" over the NPC who waits for you to come back, and a diamond with no icon over monsters and things. On a step that has you kill something, the marker goes on the nearest one in sight, and every other one within reach gets a diamond of its own.
- **Shows who has a quest for you.** Every NPC around you with a quest you can take right now gets a "!" over its head. An NPC who waits for something you have (an item in your pack, a finished kill task) gets a "?". Both are yellow when the quest is about your level, green when it is somewhat below you, gray when it is far below you. The diamonds of the quest you follow have the same three colors.
- **Shows the quest you take.** When an NPC with a "!" hands you its quest, the "!" goes and chat shows the quest: the level it asks for, the experience it pays (worked out for your level where it is a share of one), the rest of the reward, and the step it goes on with. Its name is a link: click it and the quest starts there. Where one talk leads to several quests (an NPC with five kill tasks), they are listed for you to click. `/wp autostart on` starts such quests for you instead.
- **Keeps your favorite spots.** The Favorites tab keeps the marked spot, or the spot you stand on, under a name you type. A click on a favorite marks it again. They are shared by your characters on a server.
- **Shows it on a map.** `/wp map` opens a map window: the land with its roads and buildings, or the rooms of the dungeon you're in, level by level. On it are you, the marker, the places of the quest you follow (what to kill, what to pick up, who to talk to), every NPC within ten kilometers who has a quest for you (`/wp map near` changes that), towns, portals, dungeons' ways in, lifestones, landmarks and your favorites, each kind with a box of its own to take it off. Drag it to move, turn the wheel to zoom, click to mark: a spot, a place, or an NPC and the quests it has. The land and the rooms are drawn from your own game files.
- **Tracks your quests.** The Tracker tab lists your own quest flags the way the server reports them: timers that are still running and for how long, kill tasks and their counts, and what you have done for good. A quest that is ready again has a **Restart** button, a finished kill task has **Hand in**, and a kill task you are on has **Waypoint**, which marks where its monsters are.
- **Lists the best experience for your level.** Some rewards are a share of the level you are on, so they grow with you. `/wp xp` and the XP tab list the best of them with what each pays at your level: the ones open to you first, the best first. **Go** starts the quest. On the Tracker tab, a timer that belongs to one of them has a star and the figure.

[GUIDE.md](GUIDE.md) has the details. [CHANGELOG.md](CHANGELOG.md) has what each version added.

## Works on any server

WaypointMarker is not tied to one server. It is a Decal plugin, so it runs wherever your game runs with Decal. Start the game through ThwargLauncher with Decal turned on, and the plugin loads on whichever server you log in to.

Settings, saved places and learned portals are kept per server and per character, so several servers and several characters don't mix.

Three things depend on the server:

- **What it knows out of the box is the stock ACE world.** A server's own NPCs, portals and quests are not in its tables. Mark such an NPC once with `/wp sel`, keep it with `/wp save`, and it's yours from then on. A server's own portals are learned as you walk through them.
- **The quest tracker reads what the server prints for `/myquests`.** Where a server has that command switched off, the Tracker tab says so, and everything else works as usual.
- **The XP list has the stock rewards.** A server that changed a reward, a timer or a level limit, or switched a quest off, pays what it pays. `/wp xp hide <text>` takes a pick off your list, and `/wp xp bonus <percent>` adds what your server or your character adds to all quest experience.

It has been run in the game on an ACE server. Routes, quest steps and the tracker go by ACE's wording in chat.

## Install

You need the Asheron's Call client with [Decal](https://www.decaldev.com/) 2.9.7.x or 2.9.8.x. Virindi View Service is optional for everything but the map: the main window uses it when it's loaded, and a plain Decal window when it isn't. The map window needs it. No other plugin is needed, and it doesn't touch any other plugin.

1. Download the newest `WaypointMarker` zip from the [Releases](https://github.com/asalehtx/WaypointMarker/releases) page.
2. Right-click the zip > Properties > check **Unblock** > OK. Then extract it.
3. Put `WaypointMarker.dll` in a folder where it can stay.
4. Close the game. In the Decal agent: **Add** > **Browse** > pick `WaypointMarker.dll`. Leave the box next to it checked.
5. Start the game with Decal (ThwargLauncher does that for you) and log in.
6. Type `/wp help`.

To upgrade: close the game, put the new `WaypointMarker.dll` over the old one, start the game. Your settings, the marked spot, the quest you're on, saved places, recalls and learned portals carry over.

## First steps

```
/wp Emily Yarow          mark an NPC by name
/wp blacksmith           or by job
/wp mage academy         a town, a dungeon, a portal
/wp sel                  mark what you have selected
/wp clear                take the marker away

/wp quest polar ursuin   find a quest and start it
/wp quest next           this step is done, on to the next

/wp tracker              your quest timers and kill tasks, in short
/wp xp                   the best experience for your level
/wp map                  the map window, open or closed
/wp help                 everything else
```

The window (a "Waypoint" entry in Decal's bar, or in Virindi's) has the same things on five tabs: Main, Quests, Tracker, XP and Options. Its Map button opens the map.

## What it does to your game, and what it doesn't

- It never moves your character, never presses a key and casts nothing.
- **It sends one thing to the server, and only when you click for it:** the chat command `/myquests`, once, when you click Refresh on the Tracker tab or on the XP tab (or type `/wp tracker refresh`). Nothing at login, nothing on a timer, nothing else, ever. Untick "Quest tracker: Refresh sends /myquests for me" on the Options tab (or `/wp tracker send off`) and it sends nothing at all.
- It reads what the game shows you anyway: the chat lines going by, which spells you start casting, the portals, the NPCs and (on a step that has you kill something) the monsters Decal sees around you, and what Decal says is in your pack. Your chat is never changed. The only thing kept out of it is the answer to a `/myquests` the plugin sent itself, because the tracker shows that.
- It reads where the game's camera is from the client's own memory: one pointer and 256 bytes, read only. That is how the marker stands flat to your screen at any zoom. `/wp camera off` turns the reading off, and the marker then works without it.
- For the map it reads two of the game's own data files on your computer, `client_cell_1.dat` (the land and the rooms) and `client_portal.dat` (the rooms' shapes, the buildings' models and the table of heights). It reads them where they are and never writes to them. Nothing from them is inside the plugin, and nothing read from them leaves your computer. To find them it looks at the folder the game runs from, at two entries of the Windows registry (where Decal and the game's installer wrote the folder down), and at the folder the game installs to by default. It only reads there too. None of this happens before you first open the map or ask about the files (`/wp map status`, `dats` or `check`).
- It draws with Decal's D3DService, the same service other plugins draw with.

## Commands

```
/wp <name>                 mark the best match: NPC, vendor, town, dungeon, portal
                           or a place you saved. A job works too: /wp healer
/wp find <text>            list matches, best first. Click one to mark it.
/wp here [name]            mark where you stand
/wp sel                    mark what you have selected (works for anything the
                           table doesn't know, like a server's own NPCs)
/wp 24.9N 48.5E [height] [name]             mark map coordinates
/wp 0xBC9E0100 9.52 108.19 70.0 [name]      mark an exact spot (a pasted /loc works)
/wp clear                  remove the marker (a quest goes on hold). With
                           nothing marked: drop the quest that is left

/wp quest <text>           find a quest by name, NPC, item or monster. One match
                           starts; several are listed (click, or /wp quest 2)
/wp quest find <text>      only list
/wp quest                  show the quest you're on, or bring its marker back
/wp quest next | back      this step is done / one step back
/wp quest steps            the steps, with where you are
/wp quest where [n]        the places this step can be done at; n picks one
/wp quest again            put the marker back on the quest after marking
                           something else
/wp quest clear            drop the quest (/wp quest stop too). With no
                           quest picked: empty the list of quests found
                           (/wp q is short for /wp quest)

/wp tracker                how many of your quests are listed, how old the list
                           is, and which timer runs out next (/wp track too)
/wp tracker <text>         look quests up: every word in the name, the flag or
                           the description, or a status ("ready", "on timer")
/wp tracker refresh        what the Refresh button does: sends /myquests and
                           reads the answer (with sending switched off it
                           says how the list is filled instead)
/wp tracker send on | off  may Refresh send /myquests for you (on as it comes)
/wp tracker clear          forget the list (Refresh or /myquests brings it back)
/myquests                  not the plugin's command but the server's: it prints
                           your quest flags, and the tracker reads them

/wp xp                     the best experience for your level: the rewards that
                           are a share of a level, the ones open to you first,
                           the best first. Click one, or /wp xp 2, to start it
/wp xp all                 every one: also on a timer, done, not for your level
/wp xp <text>              one by its name. One match starts; several are listed
/wp xp hide <text>         take picks off your list (ones your server has
                           switched off, say). /wp xp hide alone: what is hidden
/wp xp show <text> | all   bring them back
/wp xp bonus <percent>     count that much on top of every figure: for what your
                           server or your character adds to all quest
                           experience. 0 = nothing (as it comes)

/wp save [name]            keep the marked spot under a name
/wp forget <name>          drop a saved place
/wp places                 list saved places (click one); /wp favorites does
                           the same. The window's Favorites tab has them too

/wp map                    open the map window, or close it (on | off too).
                           Needs Virindi View Service
/wp map me | mark          back to where you are (and follow you) / to the
                           marked spot, into its dungeon if it is in one
/wp map in | out           closer / further
/wp map up | down          a dungeon's next level up or down. Above the
                           highest: all levels at once
/wp map quests on | off    draw the quest you follow and the NPCs with a quest
                           for you (on as it comes)
/wp map npcs | vendors | towns | portals | dungeons | lifestones | landmarks |
        regions | favorites on | off
                           draw that kind of thing on the map, as its box over
                           the map does (all on as they come)
/wp map places on | off    every kind of place at once: NPCs, vendors, towns,
                           portals, dungeons, lifestones and landmarks
/wp map near <meters>      how far from you it looks for NPCs with a quest and
                           for NPCs and vendors (10000 as it comes).
                           /wp map near all looks as far as the world goes
/wp map dats               where the game's files were found
/wp map dats <folder>      say where they are: the folder acclient.exe is in.
                           /wp map dats auto looks for them again
/wp map check              read every file of rooms' shapes and say how many
                           read whole (the game stands still for a moment),
                           and how the buildings' models read
/wp map status             what the map looks at and what it reads from

/wp route                  say the fast way again, from the step you're on
/wp route on | off         fast routes for far targets (on), or always straight
                           at the target (off)
/wp route skip             leave out the step in front of you: a portal is taken
                           off the routes on this server, a recall until you
                           log off
/wp route unskip           put back everything you skipped
/wp recalls                where your recalls land, as far as the plugin saw
/wp recall <which> here    set one by hand to where you stand. <which> is ls,
                           house, market, hometown, mansion, spell (Lifestone
                           Recall), primary, secondary or portal
/wp recall <which> forget  drop one
/wp portals                the portals learned on this server
/wp portals forget <n>     drop one of them (or: all)

/wp icon bang | question | contract | off
                           the icon over a waypoint of your own. A quest's
                           steps pick theirs: ! where it begins, ? where you
                           come back to, none over monsters and things.
                           off = no icon on the marker
/wp diamond | arrow | label | shadow  on | off
/wp camera on | off        go by the game's real camera (on), or lay the marker
                           out without it (off)
/wp pin on | off           keep the marker on screen when the spot is off it
                           (needs the camera)
/wp size 50-300            size of everything, in percent
/wp range 20-200           how far out a far-away target is drawn, in meters
/wp yards | meters
/wp click on | off         clicking coordinates in chat marks them (the links
                           UtilityBelt and GoArrow make)
/wp snap on | off          a step that has you kill something: the marker goes
                           on the nearest one in sight (on), or stays on the
                           step's place (off)
/wp reach 0-300            on such a step, every other one of them within this
                           many meters of you gets a diamond of its own (75 as
                           it comes; 0 = only the nearest one is marked)
/wp npcs on | off          a ! over each NPC around you that has a quest you
                           can take, a ? over each one that waits for something
                           you have; yellow, green or gray by the quest's level
                           against yours
/wp autostart on | off     a quest that an NPC with a ! hands you is shown in
                           chat with a link that starts it (off, as it comes),
                           or starts by itself (on)
/wp test | test off        a row of samples of every part, 12 m ahead
/wp status                 what's marked, what's drawn, the quest, any errors
/wp about                  who made this, the license, where the source is
/wp help
```

## The window

- **Main:** what's marked and how far, Mark selected / Mark here / Clear / Map (which opens the map window), and under them two tabs of its own. **Find** has a search box and a list: click a row to mark it. **Favorites** has your saved places: type a name, then Save mark keeps the marked spot under it and Save here keeps the spot you stand on. Click a row to mark it. Forget, at the end of a row, asks before it forgets. On a route, the second line names the step: "1 of 3: Portal to Town Network, 86 m north".
- **Quests:** the quest and the step you're on, Back / Next / Steps / Resume / Clear, a search box, and a list of quests with their level and number of steps. Click a row to start it.
- **Tracker:** a search box and Refresh, then three tabs (Timed, KillTask, Once) with a list each: name, status, and time left or count. Green rows are the ones with something to do. Where the plugin knows the quest, such a row ends in a gold word: Restart, Hand in or Waypoint. Click that to start the quest. Click anywhere else on a row for its details in chat. A timer with "*" in front belongs to one of the XP tab's picks, and the figure after its name is what that pays at your level.
- **XP:** the best experience for your level: the pick, what it pays at your level, where it stands (Ready, In pack, "in 19h 0m", Once, No timer, Save for 274) and Go. Green rows are a timer that is off, or a hand-in you carry. Go starts the quest. A click on the name says in chat what the pick is. Refresh is the tracker's: the list goes by your quest list.
- **Options:** the same switches as the commands, Smaller / Bigger, "Show test row", "Status in chat", and the box that lets Refresh send `/myquests`.

## The map

A window of its own ("Waypoint Map") that you can move and resize. `/wp map` or the Map button on the Main tab opens it. Whether it was open is kept per character.

- **What it shows.** Out of doors: the land drawn as an atlas page, in the look of Mattekar's map: its ground washed into vellum, hills shaded and, close in, smoothed and ruled with contours, the coast inked, roads, every building in its own shape (read from its model in your game's files), and the regions' names from far out. In a dungeon: its rooms and walls, one level at a time (Up and Dn step through them, the line under the map says which). The map goes to the dungeon's by itself when you walk in, and back to the land's when you come out.
- **What is on it.** You are the gold arrow, turned the way you face. The marker is the yellow ring. Towns, dungeons' ways in, portals, lifestones and vendors each have their own symbol. The quest you follow has its places on it: a red diamond for something to kill or loot, a square for a thing to pick up or open, a "!" or "?" for a talk, the step you're on bright and named, later steps small and pale. Every NPC with a quest you can take has a "!", every NPC who waits for something you have a "?", in yellow, green or gray by the quest's level, all over the world. Towns, portals, lifestones, NPCs and vendors come in as you zoom in. The world's landmarks have theirs, Mattekar's. Your favorites are stars.
- **The mouse.** Drag to move the map. The wheel zooms on the spot under the mouse. Move over a mark and the line under the map says what it is. Click a mark to mark that place; click an NPC with a "!" and its quests are offered in chat, each with a link that starts it; click one of the places of the step you're on and the step's marker goes there. Click open ground, or a dungeon's floor, and that spot is marked.
- **The buttons.** "-" and "+" zoom. Me brings the map back to you and lets it follow you again. Mark goes to the marked spot. Up and Dn are a dungeon's levels. Close shuts the window, the same as `/wp map off`.
- **The boxes** under the buttons each take a kind of thing off the map or put it back: Quests, NPCs, Vendors, Towns, Portals, Dungeons, Lifestones, Landmarks, Regions and Favorites.

The land and the rooms come from your own game files, so the map draws the world as your game has it. Where the files can't be found, the map still has every mark on plain land and sea, and `/wp map dats <folder>` says where the files are. [GUIDE.md](GUIDE.md#the-map) has the details.

## What it knows

```
3,751 NPC and vendor spots (2,015 different names), with their jobs
4,484 portals, with the spot each one drops you on; 3,602 can be planned with
  255 lifestones
   50 recall spells that always land on the same spot
   50 towns
1,755 dungeons, 1,014 of them by name; a way in on record for 746
8,173 quests in 25,261 steps, with 11,334 places for them
2,405 of the server's quest flags tied to their quests
   54 picks of experience: the best of the 326 rewards that are a share
      of a level
```

All of it is worked out by program from the ACE world database (ACE-World-16PY plus its patches up to October 2026), the data stock ACE servers run on. So:

- It is stock Asheron's Call. A server's own additions and changes aren't in it.
- The quests are a program's reading of the data, not a walkthrough somebody wrote. It knows who, what and where. It doesn't know how to get through a dungeon, which lever opens which door, or that a boss needs a group.
- One quest has the order of its steps written down by hand: Dark Isle Flagging, which ends in a quest flag and not in a reward, so the program can't find it by itself. What its steps name and where those things stand is from the same data, and checked against it.
- Rewards and timers are the stock numbers. A server may have changed them. That goes for the XP list most of all: `/wp xp hide` and `/wp xp bonus` are there for it.

The map's ground is the one thing that isn't in these tables: the shape of the land, its roads and buildings and the rooms of the dungeons are read from your game's own files when the map is open. The marks on it are the tables'.

## Files it writes

In `Documents\Asheron's Call\WaypointMarker\`:

```
<Server>_<Character>.ini          settings, the current waypoint, where your recalls
                                  land, the quest you're on and its step
<Server>_places.txt               saved places, shared by your characters on a server
<Server>_travel.txt               portals learned on a server and portals you skipped
<Server>_<Character>_quests.txt   the tracker's list, as /myquests last printed it
icons\                            the nine pictures (written by the plugin)
map_folder.txt                    only after /wp map dats <folder>: that folder
errors.txt                        only if something went wrong
```

Nothing else is written, and the plugin makes no network connections of its own.

## If something's wrong

`/wp status` prints what's marked, what the camera reader found, what the routes go by, the quest and what it's waiting for, what the map reads from, and the last drawing error. `errors.txt` has the details. Open an [issue](https://github.com/asalehtx/WaypointMarker/issues) with both, and a screenshot if it's about how something looks. Leave out anything you'd rather not post: the plugin's own files name your server and your character.

## Build and test

```
./build.sh             builds out/WaypointMarker.dll
tests/run_all.sh 10    builds it and runs every offline check, ten runs in a row
./pack.sh              makes the release zip
```

The DLL targets the .NET 2.0 runtime (AnyCPU) and is built against Decal.Adapter 2.9.7.5 and VirindiViewService 1.0.0.47, so it loads on Decal 2.9.7.x and 2.9.8.x. The build is deterministic: the same source gives the same DLL, byte for byte. [deps/README.md](deps/README.md) says what the scripts need and where they look for it.

The tests run without the game: about 3,540 checks of the logic against a fake game, about 780 of the plugin's own code against a stand-in Decal and a stand-in Virindi View Service, a check of the built DLL (every Decal and Virindi call it makes exists in the real DLLs, the only thing it can make the game send is `/myquests`, and the map's code only reads), and a rebuild of both tables from the ACE database that must match the shipped ones byte for byte. The map is tested on data files made up by the tests: the game's own files are in no repository.

```
src/      the plugin (Engine.cs is the logic, EngineQuests.cs the quests,
          EngineTracker.cs and Tracker.cs the quest tracker, EngineXp.cs and
          Xp.cs the XP list, Route.cs the routes, DecalDrawer.cs draws,
          Camera.cs reads the camera, MainView.cs is the window; the map:
          Dat.cs reads a game data file, MapData.cs the land and the rooms
          in it, MapSource.cs finds the files, MapDraw.cs paints, EngineMap.cs
          is the map's logic, MapView.cs its window)
res/      the window layout, the nine pictures, the place table, the quest
          table, the map's letters and its pictures
tools/    build_places.py and build_quests.py make the tables from the ACE
          database (quests_by_hand.txt lists the quests whose steps are put in
          order by hand); make_icons.py draws the pictures, make_font.py the
          map's letters, make_mapart.py the map's pictures
tests/    the offline tests; run_all.sh runs them all
```

## Contributing

Ideas and bug reports are welcome as issues. The `main` branch is protected: changes come in through pull requests.

## License

Copyright (C) 2026 asalehtx

WaypointMarker is free software. You can redistribute it and modify it under the terms of the GNU Affero General Public License, version 3, as published by the Free Software Foundation. It is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. The full text is in [LICENSE](LICENSE).

In plain words, and the LICENSE file is what counts: you may use it, read it, change it and share it. If you pass it on, changed or not, you pass on the source too, under this same license, with the copyright and license notices left in.

From version 1.12.1 on, two terms are added under section 7 of that license, for WaypointMarker's own material. The author credit (the copyright line above and this repository's address) stays in the source, in the DLL's file properties and in what the plugin shows. And a changed version is marked as changed and is not passed off as the original. [NOTICE.md](NOTICE.md) has the exact wording under "Additional terms".

Some parts come from other people and keep their own terms: the place and quest data are derived from ACE's world database (AGPL-3.0), the window wrapper in `src/VirindiViews` is Virindi's (MIT), the map's look and its pictures are Mattekar's (MIT), and the map's letters are drawn from Fira Sans (the SIL Open Font License). [NOTICE.md](NOTICE.md) has the full list.

Asheron's Call is a trademark of its owner. This is a fan-made tool. It is not affiliated with or endorsed by the game's owners, the Decal developers, Virindi, ThwargLauncher, the ACE team or the Mattekar project.
