# Changelog

Version 1.8 is the first public release (December 1, 2026). 1.12, 1.12.1 and 1.13 are the second, the third and the fourth (all three December 2, 2026), and 1.15 is the fifth (December 5, 2026). The versions between 1.8 and 1.12 (1.9 to 1.11), the one before 1.15 (1.14) and the ones before 1.8 were private test builds. They are listed so the history of the code makes sense.

## 1.15

Fifth public release. It has 1.14 in it. A quest you take from an NPC is shown in chat with what it pays and a link that starts it, and the window keeps your favorite spots.

- **A quest you take from an NPC is shown, not started.** When an NPC with a "!" hands you its quest, chat says who gave it and what it is: its name, the level it asks for, the experience it pays, the rest of the reward, how soon it can be done again, and the step it goes on with. The name is a link: click it, and the quest starts at the step after the talk. Until you do, the marker stays where it was. The "!" goes either way.
- **The experience is a figure for your level.** A reward that is a share of a level is worked out for the level you are on, the way the XP list does it: "XP: 49,838,426 at level 126 (30% of a level, at most 60,000,000)". `/wp xp bonus` counts here too.
- **`/wp autostart on`** brings back what 1.14 did: the quest starts by itself. It is off as it comes now. 1.14 wrote "on" into every settings file without being asked. That line is no longer read, so the "on" nobody chose doesn't stick.
- The quest you follow still goes on from its own talk, whichever way the switch stands: that is following, not starting. A quest you put on hold stays on hold and is shown like any other. A talk that leads to several quests lists them, as before.
- **Favorites.** The window's Main tab has two tabs of its own now, under the marked spot's lines and the mark buttons. **Find** is the search box and its list. **Favorites** is new: type a name, then **Save mark** keeps the marked spot under it, and **Save here** keeps the spot you stand on and leaves the marker alone. Each favorite is a row with its name, where it is and how far. A click on a row marks it. **Forget** asks first: the button turns into "Sure?", and a second click forgets the place.
- Favorites are the saved places that `/wp save`, `/wp forget` and `/wp places` have always kept: the same file, shared by your characters on a server. `/wp favorites` lists them in chat as well.
- Nothing more is read for any of this, and nothing is sent. The only thing the plugin sends is still `/myquests`, on a click on a Refresh button.

Release file `WaypointMarker.dll`: 1,270,784 bytes, SHA-256 `f07604f9c40e15f592ebb9ed9d9c5594e5a081b452836abdec56c1b95577128a`.

## 1.14

- **A quest you take from an NPC starts by itself.** When an NPC with a "!" over its head hands you its quest, the quest starts: chat says who gave it and lists the steps, and the marker goes to the step after the talk. No `/wp quest` needed.
- It goes by what the NPC says as it hands the quest out: the words that tick off the first step of a quest you follow. The same words from anybody else don't count, and "come back tomorrow" is a different answer.
- **The "!" goes** once an NPC has handed its quest over. It shows again when your quest list says the quest is open again, when you finish a quest that can be done again any time, or when you log in again.
- **One talk, several quests.** Where the quests a talk leads to go on with the same step, the plainest one starts, and chat says that there are more. Where they go on in different ways (an NPC with five kill tasks), nothing starts: they are listed, each a link that starts it at the step after the talk.
- **While you follow another quest,** the new one starts, and its line has a link back to the quest you were on, at the step you were at. A quest you follow that goes on with those words keeps the line to itself. Words that end the quest you follow and begin the next one start the next one.
- **`/wp autostart off`** makes quests wait until you start them (the "!" still goes). `/wp autostart on` is how it comes. It needs the icons: with `/wp npcs off` nothing starts by itself.
- Nothing more is read for this, and nothing is sent: it goes by the lines in your chat and by the NPCs the icons look at already. The only thing the plugin sends is still `/myquests`, on a click on a Refresh button.

## 1.13

Fourth public release. The plugin now knows the rewards that are a share of a level, and says which of them are the best for yours.

- **The best experience for your level.** Some rewards are a share of the level you are on ("30% of what your next level takes, at most 1,017,135,420"), so they grow with you. The quest table now lists the 54 best of them, the picks: 31 dailies, 1 weekly, 5 that are worth saving for the top levels, 8 that pay once, and 9 hand-ins with no timer.
- **`/wp xp`** lists the picks that are open to you, with what each pays at your level, the best first. Each line is a link: click it, or type `/wp xp 2`, and the pick's quest starts. `/wp xp all` lists every one, also the ones on a timer, done, or not for your level. `/wp xp <text>` finds one by its name, its NPCs, its things or its flags.
- **A new XP tab in the window** has the same list, kept up to date while it is open: the pick, what it pays, where it stands (Ready, In pack, "in 19h 0m", Once, No timer, Save for 274) and **Go**, which starts the quest. Green rows are a timer that is off, or a hand-in you carry. A click on the name says in chat what the pick is. The tab has a Refresh button, which is the tracker's.
- **A star on the tracker's timers.** On the Timed tab, a timer that one of the picks starts has "*" in front and the figure after its name: "* Wait time to receive rewards for Aerbax Citadel, 400M".
- What is open goes by your level, your quest list (the tracker's) and your pack. The first time often pays more than the times after, and a hundred of a thing more than ten: the list has what is open to you now. Where the table can't tell which of several rewards the server will pick, it says "147M+", in chat "147M to 344M".
- With the thing in your pack, the quest starts at its last step: the way to the NPC.
- **`/wp xp hide <text>`** takes picks off your list and off the tracker's stars, `/wp xp show <text>` (or `show all`) brings them back. **`/wp xp bonus <percent>`** counts that much on top of every figure. Both are for what a server does differently: the table is the stock game's, and a server may have changed a reward, a timer or a level limit, switched a quest off, or added to all quest experience. Both are kept per character.
- The quest table has two new kinds of rows for this, right after the flag rows at its head, and is version 4. The quests themselves are as in 1.12.
- For this the plugin reads your level and Decal's list of what is in your pack, as it did for the icons over NPCs. It selects nothing and sends nothing. The only thing it sends is still `/myquests`, on a click on a Refresh button.

Release file `WaypointMarker.dll`: 1,256,448 bytes, SHA-256 `1ef52f774c41b40954312629b20bbc5c1c244e82cd1228b7cd385867c2e2838c`.

## 1.12.1

Third public release. The plugin now says whose it is, and two terms about that are added to the license.

- **`/wp about`** says who made WaypointMarker, under what license, that there is no warranty, and where the license and the source are. `/wp help` starts with the copyright line and ends with that command, `/wp status` has the line second, and the window's Options tab has it as its last line.
- **The DLL's file properties** (in Windows: right-click, Properties, Details) carry the copyright line, the license and the address of this repository.
- **Two terms added under section 7 of the license**, for WaypointMarker's own material, from this version on: the author credit stays where it is (in the source headers, in the DLL's file properties and in what the plugin shows), and a changed version is marked as changed and is not passed off as the original. The exact wording is in NOTICE.md under "Additional terms", and every source file's header points there. The versions up to 1.12 were published without these terms and stay that way.
- Nothing else is different: the marker, the routes, the quests and both tables are as in 1.12.

Release file `WaypointMarker.dll`: 1,227,264 bytes, SHA-256 `a0706e15ebdab8344f702d741bf28b9fbd93af543b1247da5161c39d02f25779`.

## 1.12

Second public release. It has 1.9, 1.10 and 1.11 in it.

- **A "!" over every NPC around you that has a quest you can take.** No waypoint needed. Once a second the plugin looks at the NPCs your game shows within 150 m and marks the ones where a quest of the table begins. "Can take" means: your level is within what the NPC asks for, and your quest list (the Tracker tab's) doesn't show the quest as done for good, on its timer, or handed out already. A society's quests show for its members.
- **The "!" and the "?" have the color of the quest's level against yours.** Yellow: about your level or above it (at least 0.9 of yours), or nothing on record to go by. Green: somewhat below you (0.7 to 0.9). Gray: far below you, where there is little experience in it for your level. The quest you follow has the same colors on its own "!" and "?".
- **The diamonds of the quest you follow have that color too:** the marker's own diamond, the small one under a "!" or "?", and the ones over the monsters within reach. A waypoint of your own stays gold.
- A quest's level is the higher of two numbers: the level its NPC asks for, and the level its experience is sized for. "25% of a level in xp (at most 903,479)" is sized for level 45, the highest level at which 903,479 is still a quarter of a level. Plain experience is taken the same way: 22,500,000 xp is a quarter of a level up to level 107. 2,535 of the table's 8,173 quests have a level this way; 967 quests begin at an NPC.
- **A "?" over every NPC around you who waits for something you have:** an item in your pack that the NPC takes, as many as it asks for, or a kill task whose kills are all counted. Its color is that of the quest you would hand in. Money doesn't count: an NPC who takes trade notes or pyreals is selling something.
- `/wp npcs off` turns the icons over NPCs off, `/wp npcs on` turns them back on. Chat says once per login what they are, and `/wp status` counts them.
- What you have done comes from your quest list. The list is kept from your last session; Refresh on the Tracker tab brings it up to date. A quest whose NPC keeps no flag for it always shows.
- For this the plugin reads Decal's lists of the NPCs and vendors around you and of what is in your pack. It selects nothing and sends nothing.
- Six more pictures: the "!", the "?" and the diamond in green and in gray. Where one won't load, the diamond's stand-in cube has the color.

Release file `WaypointMarker.dll`: 1,225,216 bytes, SHA-256 `7ed9b8be4b90c81bda06d8c5a0fb391c6a99a29f2715108fc91fa2ff233f0625`.

## 1.11

- **A diamond on every monster within reach.** On a step that has you kill something, each of the step's monsters within 75 m of you gets a gold diamond of its own, up to 17 at a time. The nearest one in sight still carries the step's name, the distance and the arrow. The diamonds move with their monsters, go when one dies and come when more walk up.
- `/wp reach 0-300` sets how far out that goes, in meters. It is 75 as it comes: on a stock server no spell reaches farther than 75 m, and an arrow stops at 85 yards, about 78 m. `/wp reach 0` marks only the nearest one, the way 1.9 did.
- **The marker says what stands under it.** While you follow a quest it is a gold diamond with no icon over monsters and things: something to kill, loot or pick up, a chest, a door, a portal, and the steps of the fast way there. Over an NPC it has an icon: the "!" over the one who has the quest for you, the "?" over the one who waits for you to come back, to hand something in or to collect.
- A waypoint of your own looks as before, with the icon you chose. `/wp icon off` still means no icon anywhere.
- The line chat says once per step, when the first one comes in sight, now names the reach: "Rynthid Crystal in sight: the marker goes on the nearest one, a diamond on every other one within 75 m (/wp reach)." `/wp status` says how many monsters have a diamond.
- For this the plugin reads the same list as in 1.9, Decal's list of the monsters around you, and asks Decal where each marked one stands as it moves. It selects nothing and sends nothing.
- The checks now hold the version to one number: the DLL's, the one `/wp status` says, and the newest entry of this file.

## 1.10

- **Dark Isle Flagging is in Quests, from start to finish.** `/wp quest dark isle flagging` walks you through it: talk to Lanaith (70.4N 50.5E), go through the Deep Mukkir Nest's portal on Vissidal Island (81.0N 59.3E), loot the Locked Gate Key from the Fanatical Mukkir Ward Guardian, unlock the Locked Gate, kill the Dark Crystal Spire, and use the Gateway it leaves behind. That takes you to Dark Isle and opens the Dark Isle portal on Vissidal Island (75.8N 70.2E) to you. Level 150, once per character.
- Each of its steps ticks off by itself: Lanaith's answer, the trip through the nest's portal, the key in your pack, the server's line about the lock ("The Locked Gate has been unlocked."), and the Gateway.
- It is the first quest that is written down by hand (`tools/quests_by_hand.txt`). The table's program finds a quest by its reward, and this one ends in a quest flag and nothing else. Only the order of its steps is by hand. The names, the places, the level and what the game says come from the ACE world database like everything else, and the program holds every line against that data when it builds the table.
- **A step with nothing to go by is ticked off by the portal after it.** Kill a boss that says nothing, use a lever: such a step used to wait for `/wp quest next`. Where the step after it is a portal, going through that portal now ticks off both, and the plugin says so when you get to such a step. 19 other quests have such a pair of steps, the Colosseum's arenas among them.
- `/wp quest gateway to the deep` finds the quest that opens Vissidal Island, which the table has under the name "Watery Token for Watcher of the Deep".
- The quest table has 8,173 quests.

## 1.9

- **Kill steps go by what is in sight.** On a step that has you kill something (a kill task, a boss, a monster to loot), the marker goes on the nearest of the step's monsters that your game shows around you. It stays on that one until it is dead or gone, or until another is clearly nearer (under 0.6 of the distance and at least 10 m nearer), so it doesn't hop about. With none in sight it stands on the step's place, as before.
- Chat says so once per step: "Rynthid Crystal in sight: the marker goes on the nearest one."
- `/wp snap off` keeps the marker on the step's place, `/wp snap on` brings this back. It is on as it comes.
- For this the plugin reads Decal's list of the monsters around you, once a second while such a step is followed. It selects nothing and sends nothing.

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
