# Changelog

Version 1.8 is the first public release (December 1, 2026). The versions before it were private test builds. They are listed so the history of the code makes sense.

## 1.8

First public release.

- **Waypoint on kill tasks.** A kill task that is still being counted has a gold "Waypoint" at the end of its row on the Tracker's KillTask tab. A click starts the task's quest at its kill step: the marker goes to what the task has you kill, with the row's count on it ("Kill 6 Rynthid Crystal (0 of 6)"), by the fast way when it's far. The count moves with every kill. After the last kill the marker goes back to the NPC, and the button turns into "Hand in".
- The quest table ties 174 of the stock server's 181 kill counters to a kill step, and every one of those steps has a place for the marker.
- A quest's wait, where all the ways to its reward share a timer, is now that of its quickest way. 19 quests read differently for it.
- A wait under a minute and a half reads "Again after a minute." (or "a few seconds").
- The KillTask tab's name column is 275 px, to make room for the wider button.

Release file `WaypointMarker.dll`: 1,153,024 bytes, SHA-256 `88396bedd8c94469dde2a5fdf56d4aa93bb903979cb1f5e77653b33ab54491a9`.

## 1.7.1

- **Many more tracker rows have a button.** On the stock server data 1,863 of the 2,355 timers have a quest on record, about 8 in 10 (4 in 10 before): timers a quest's reward sets without anybody asking about them, timers on things a quest has you loot or take out of a chest, and timers on things that belong to no quest in particular.
- 342 short quests for things with a timer of their own (a boss's drop, a chest, a key on the ground), each named after the thing.
- Where the same errand exists in all three societies, the list offers the one for your own society.
- "Ready" is sharper: only a timer that every way to the reward sets holds a quest back.
- The Timed tab's name column is 305 px.
- At a chest that has a timer of its own, the plugin says that it can't tell when you opened it.

## 1.7

- The window is 520 px wide (440 before), and every list's columns grew with it.
- **A button on tracker rows that are ready.** A Timed row that says "Ready" gets "Restart"; a kill task whose kills are done gets "Hand in". A click starts that quest in the plugin. For that, the quest table now says which of the server's quest flags belong to which of its quests.
- Flags that are sets of marks and count nothing read as marks set, of marks there are ("4 of 21").

## 1.6.1

- The tracker's Refresh button sends `/myquests` for you (it was off in 1.6). This is the one thing the plugin sends to the server, and only on that click. A box on the Options tab, or `/wp tracker send off`, turns it off.

## 1.6

- **The quest tracker.** A Tracker tab with a search box and three tabs (Timed, KillTask, Once) that list your own quest flags, read from what the server prints for `/myquests`: name, status, and time left or count. Timers count down in their rows, kill counts keep up from the game's kill lines, and the list is kept per character.

## 1.5.1

- Clear clears quests too: the marker first, then the quest left on hold.
- The window is 440 px wide, its lists' columns stop short of the scroll bar, long names are cut with "..." and long steps go on two lines.
- The marker works with the camera zoomed all the way out.

## 1.5

- **Quests.** A quest table worked out from the ACE world database, and a quest mode on top of the marker and the routes: `/wp quest <text>` finds a quest, lists its steps, and the marker goes from step to step, ticking steps off from what the game shows in chat and what is in your pack. A Quests tab in the window.

## 1.4.1

- Stricter about what the routes learn by watching: a recall is called off only by the game's own words for it, counts only from where you called it, and a portal trip counts only if you walked in.

## 1.4

- **Fast routes.** For a far target the plugin plans the way over portals, recalls and lifestones, says it once in chat, and puts the marker on the next step. It learns where your recalls land and which portals a server has by watching.

## 1.3

- The marker reads the game's real camera (read only): it stands flat to the screen, keeps one size at any zoom, and waits at the edge of the screen when the spot is off it. The arrow sits above your head.

## 1.2

- A tighter dark edge around the label. The label is put away when you stand at the spot.

## 1.1

- A two-line label (the name over the distance) with a dark copy behind each line. The diamond is a flat picture. A marker that stands still sends nothing to Decal.

## 1.0

- First build: a quest icon, a diamond at the exact spot, the name and the distance, and an arrow over your head, for any NPC, vendor, portal, lifestone, town or dungeon of the stock world, by name. A window and the `/wp` commands.
