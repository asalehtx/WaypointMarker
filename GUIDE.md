# WaypointMarker guide

The details behind [README.md](README.md): how quests, the quest tracker, the XP list, favorites, the marker and the routes work, what they go by, and where they stop.

- [Quests, start to finish](#quests-start-to-finish)
- [The quest tracker](#the-quest-tracker)
- [The best experience for your level](#the-best-experience-for-your-level)
- [Refresh, and the one thing this plugin sends](#refresh-and-the-one-thing-this-plugin-sends)
- [Favorites](#favorites)
- [How the marker behaves](#how-the-marker-behaves)
- [The fast way](#the-fast-way)
- [Dungeons](#dungeons)
- [What it knows](#what-it-knows)
- [If something's wrong](#if-somethings-wrong)

## Quests, start to finish

Type `/wp quest` and a word or two: part of the quest's name, the NPC, the item or the monster. One match starts right away. Several get listed; click one, or `/wp quest 2` for the second.

```
/wp quest polar ursuin kill

[WP] Quest: Polar Ursuin kill task (Mariabella Varanese). Level 50+. Reward:
     22,500,000 xp; a title; Polar Ursuin Pounder Plaque. Again after 20 hours.
[WP] 1. Talk to Mariabella Varanese to start
[WP] 2. Kill 25 Polar Ursuin
[WP] 3. Go back to Mariabella Varanese
[WP] Step 1 of 3: Talk to Mariabella Varanese to start. At 95.6N 56.3W.
```

The marker goes on the first step, with the fast way there like any waypoint. Its upper line is the step ("Talk to Mariabella Varanese to start"). When the step is done it moves to the next one and says so in chat, until the last step.

### What the marker says about a step

While you follow a quest, the marker shows what stands under it:

- **A diamond and no icon:** a monster or a thing. Something to kill, loot or pick up, a chest, a door or a lever, a shop, a portal. The same goes for whatever the marker stands on along the way: a step of the fast way, the way into a dungeon.
- **"!" over the diamond:** the NPC who has the quest for you. That is a talk the table words "... to start", or a talk that is the first thing the quest asks of you. A portal or a door on the way to that NPC doesn't change it.
- **"?" over the diamond:** the NPC who waits for you to come back. Every hand-in ("Give ... to ..."), every "Go back to ...", and any talk that comes after the quest has had you do something. Also a talk that is the quest's last step at the end of a way through portals or doors: the reward waits there.

The polar ursuin task above goes "!", diamond, "?". Of the table's 1,598 talk steps, 999 get the "!" and 599 the "?", and all 10,933 hand-ins get the "?".

The "!" and the "?" show with the marker on the NPC itself, not on the way there. Both are yellow, green or gray by the quest's level against yours (see "The NPCs around you"), and so are the quest's diamonds: the marker's own, the small one under an icon, and the ones over the monsters within reach. A quest far below you is gray all the way through. `/wp icon off` takes the marker's icon away, whatever it is. A waypoint of your own keeps the icon you chose on the Options tab, whether or not a quest is on hold behind it.

### What ticks a step off

Only ever something the game shows you anyway:

- **A hand-in:** the game's own line, "You give Ivory Crafter Ursuin Fang." (or "You allow ... to examine your ...").
- **Talking to an NPC:** the answer the server's data has for that step. "Come back tomorrow" is a different answer, so that doesn't count. Nearly every talk step has its answer on record (1,589 of 1,598). One without ticks off when that NPC tells you anything at all.
- **A kill task:** "You have killed 7 Polar Ursuins! You must kill 25 to complete your task." puts "(7 of 25)" on the marker, and "Your task is complete!" moves on. Other tasks' kills are not counted.
- **Getting an item** (loot it, pick it up, open a chest, buy it, make it): it's in your pack. The pack is looked at once a second while such a step is up. If you carry the item already when the step comes up, the step is passed over.
- **A portal step:** you went through it.
- **Unlocking a door with its key:** the server's line about the lock, "The Locked Gate has been unlocked."
- **Nothing to go by** (use a lever, kill a boss that says nothing, open a chest that has a timer of its own): the plugin says so when you get there. `/wp quest next` moves on. Where the step after it is a portal, going through that portal ticks off both: kill the spire, use the Gateway it leaves behind, and the quest moves on without a word from you.

And by hand, any time:

```
/wp quest next       this step is done, on to the next
/wp quest back       one step back
/wp quest steps      the list again, with where you are
/wp quest where      every place this step can be done at; "where 2" picks
                     the second instead of the nearest
/wp quest clear      drop the quest (/wp quest stop does the same)
/wp quest            with a quest picked: shows it, or brings its marker back
```

### A step that has you kill something

A kill task's step, a "Kill ..." step for a boss and a "Loot ... from ..." step start with the marker on the step's place: for a boss the spot where it stands, for monsters that spawn over a wide area the middle of where they spawn thickest.

Once one of the step's monsters is in sight, the marker goes on the nearest one instead. Chat says so once per step:

```
[WP] Rynthid Crystal in sight: the marker goes on the nearest one, a diamond on every
     other one within 75 m (/wp reach). /wp snap off keeps the marker on the step's place.
```

- It stays on that one until it is dead or gone, or until another is clearly nearer: under 0.6 of the distance, and at least 10 m nearer. So it doesn't hop between two that are about equally far.
- When none is in sight it goes back to the step's place. If that is far, the fast way there is shown as before.
- The marker's upper line stays the step and its count ("Kill 6 Rynthid Crystal (2 of 6)"). The lower line is the distance to that monster.
- "In sight" means that your game shows it: Decal lists the monsters around you, and the plugin reads that list once a second, out to 300 m. It knows nothing of walls and hills. It selects nothing and sends nothing.
- `/wp snap off` keeps the marker on the step's place. `/wp snap on` turns this back on.

Every other one of the step's monsters within reach of you gets a diamond of its own (since 1.11), in the color of the quest's level against yours (since 1.12):

- Reach is 75 m as it comes. On a stock server no spell goes farther than that, and an arrow stops at 85 yards, about 78 m. `/wp reach 40` sets it, to anything from 0 to 300 m. `/wp reach 0` marks only the nearest one.
- Up and down count. A monster 40 m off and 65 m below you is 76 m away, and out of a 75 m reach.
- At most 17 show at a time: the marker's own and the 16 nearest others.
- A diamond follows its monster ten times a second. It goes at once when the monster dies, leaves or walks out of reach. One that walks into reach gets its diamond at the next look around, within a second.
- A diamond farther off than 60 m is pulled in along your line of sight, like the marker itself (`/wp range`).
- The one with the name, the distance and the arrow is the marker's own. The others are diamonds and nothing else.
- `/wp snap off` takes the diamonds away with the rest. `/wp status` says how many monsters have one.

Marking something else puts the quest on hold. Nothing is lost: `/wp quest` puts the marker back on the step you were at. `/wp clear` takes the marker away and leaves the quest on hold; `/wp clear` again drops the quest. The quest and its step are kept per character and come back when you log in.

Drop rates are in the step when the data has them ("drops about 1 in 33"). "The nearest of 6 places" is nearest by straight line (to the way in, for a dungeon); the fast route is then worked out to that one place. `/wp quest where` lists the others.

### Where the quests come from

There are 8,173 of them. All but one are worked out by a program (`tools/build_quests.py`) from the same ACE world database the place table comes from: 6,908 hand-ins, 274 kill tasks, 368 tasks an NPC gives and rewards, 280 things in the world that hand something out when you use them, and 342 things with a timer of their own (a boss's drop, a chest, a key on the ground).

The server runs small scripts on every NPC and object: "if you have this flag and five of that item, take them, give 5,000 xp and that sword". The program walks every script down every branch. A branch that ends in a reward is a quest; what the branch asked for on the way is what the quest needs. A flag is traced back to whatever sets it (another NPC, a kill, a lever in a dungeon), an item to where it comes from (the ground, a chest and its key, a monster, a shop, another NPC, a recipe), a few levels deep. That gives the steps and their order. The places come from where the server puts things: an NPC's exact spot, and for monsters the thickest spawn areas, a few hundred meters apart.

So it is a program's reading of the data, not a walkthrough somebody wrote. What that means in practice:

- It knows who, what and where. It doesn't know how to get through a dungeon, which lever opens which door, or that a boss needs a group.
- A quest is named for what it is: "Ursuin Fang for Ivory Crafter", "Polar Ursuin kill task (Mariabella Varanese)", "Aun Akuarea: Tasty Pudding". Where an NPC hands out one of the game's quest contracts on the way, the quest carries the contract's name ("Kill: Rynthid Minions (Marcus)"). Search by the NPC, the item or the monster and you'll find it.
- Long story chains come out long, and sometimes in an odd order. 358 are longer than the program follows (14 steps): those say "This one is a long chain" and may start partway in. In 738 a step has no place or no known source; the step says so in words ("the data doesn't say where it comes from").
- "Again after 20 hours" is the quest's rule, not your clock. Your own timers are on the Tracker tab.
- A hand-in step ticks off when the NPC takes the item, before the NPC answers. If the answer is that you're too early and the item comes back, the plugin doesn't know.
- A few things scripts ask for aren't flags or items. Society rank and player killer status are listed as a step ("Be a Knight of the Radiant Blood"). Others (a trained skill, a title count) are not.
- Rewards are the stock numbers. A server may change them.
- It is stock Asheron's Call. A server's own quests and NPCs aren't in the data, so they aren't here. For those, `/wp sel` and `/wp save` still work.

### The one written down by hand

The program finds a quest by its reward. A quest that ends in a quest flag and nothing else, like getting flagged for a portal, is one it can't find. Such quests are listed by hand in `tools/quests_by_hand.txt`, one line to a step. So far there is one:

```
/wp quest dark isle flagging

[WP] Quest: Dark Isle Flagging. Level 150+. Reward: use of the Dark Isle portal
     at 75.8N 70.2E. Once per character.
[WP] 1. Talk to Lanaith
[WP] 2. Go through Deep Mukkir Nest (on Vissidal Island, which the Gateway to
     the Deep quest opens to you)
[WP] 3. Loot Locked Gate Key from Fanatical Mukkir Ward Guardian
[WP] 4. Unlock Locked Gate with Locked Gate Key
[WP] 5. Kill Dark Crystal Spire
[WP] 6. Use the Gateway to Dark Isle that Dark Crystal Spire leaves behind
     (walking into it does nothing)
```

By hand are the order of the steps, the note that Vissidal Island takes a quest of its own, and the name players know that quest by. Everything else is the database's, as for any other quest: what the things are called, where they stand, the level the portals ask for, Lanaith's words. When the table is built the program holds each line against the data: Lanaith stamps the flag the nest's portal asks for, the guardian drops the key, the key fits the gate, the spire's death summons the portal that stamps the last flag, and all of it stands where the nest's portal leads. If the data stops bearing a line out, the table doesn't build.

Things to know about this one:

- The plugin still doesn't know the way through the nest. The marker points straight at the guardian, the gate and the spire, walls or no walls. With the guardian or the spire in sight it goes on them, as on any step that has you kill something.
- The key is used up on the gate, and on a stock server the gate closes and locks itself again half a minute after it is opened. Go through while it is open.
- What the spire leaves behind is one of the game's Gateways: use it. Walking into it does nothing.
- Vissidal Island's own flag is from the Gateway to the Deep quest. The table has the end of that one under the name "Watery Token for Watcher of the Deep"; `/wp quest gateway to the deep` lists it. On the fast way the island's portal comes with "(it needs a quest flag)".

## The NPCs around you

You don't have to follow a quest to see who has one. Once a second the plugin looks at the NPCs your game shows around you, and puts an icon over each one that has something for you:

- **"!"**: a quest of the table begins here, and you can take it now.
- **"?"**: this NPC waits for something you have.

```
[WP] NPCs around you: a ! over one with a quest you can take, a ? over one that waits
     for something you have. Green or gray: that quest is below your level. /wp npcs off
     turns these off.
```

Chat says that once per login, when the first icon shows.

**"You can take it now"** means all of this:

- Your level is within what the NPC asks for. A quest "from level 50" shows from level 50; one "up to level 20" stops showing at 21.
- Your quest list doesn't say otherwise. The list is the Tracker tab's: kept from your last session, and brought up to date by Refresh. A quest shows no "!" while its timer runs, when it was a one-time quest and is done, or while its kill task is handed out and being counted.
- If the quest is for the members of a society, the member's flag is on your list.
- You aren't past that talk already on the quest you follow.
- The NPC hasn't handed it to you since your list was last read (see [Taking a quest from one of them](#taking-a-quest-from-one-of-them)).

A quest whose NPC keeps no flag for it can't be told from a new one by your quest list, so its "!" shows until that NPC hands it to you, and again after your next login. 398 of the 967 quests that begin at an NPC are like that; most of those can be had at any time anyway.

**The color of the "!" and of the "?"** goes by the quest's level against yours. For a "?" that is the quest you would hand in. The diamonds of the quest you follow go by the same table:

| Color | The quest's level | What it means |
|---|---|---|
| Yellow | 0.9 of your level or more, or not on record | about your level: an even match |
| Green | 0.7 to 0.9 of your level | somewhat below you |
| Gray | under 0.7 of your level | far below you: little experience in it for your level |

At level 126 that is: yellow from 114, green from 89 to 113, gray under 89. What a level takes grows with about the fourth power of the level, so a reward sized for 0.9 of your level is still worth about two thirds of what it was sized as, one sized for 0.7 of it about a quarter.

**A quest's level** is the higher of two numbers:

- the level its NPC asks for ("Level 50+"), and
- the level its experience is sized for. "25% of a level in xp (at most 903,479)" pays its full quarter of a level up to level 45, so it is sized for level 45. Plain experience is taken the same way: "22,500,000 xp" is a quarter of a level up to level 107. A share of a level with no cap pays at any level, and counts as your own level.

2,535 of the 8,173 quests have a level this way. The rest (a title, a key, a thing with no experience and no level asked for) stay yellow.

**The "?"** shows for two things:

- You carry what the NPC takes: the item of a "Give ... to ..." step, as many as the step asks for, and the hand-in isn't on its timer. Money doesn't count. An NPC who takes trade notes or pyreals is selling something, and you always carry some.
- A kill task's kills are all counted on your list: the "?" is over the NPC the task has you go back to.

An NPC with both has the "?", whatever its color. One with several quests has the best color among them.

Good to know:

- An NPC is the table's NPC when it has the name and stands within 8 m of where the table has it. Another NPC of the same name somewhere else gets nothing from it.
- It reaches 150 m around you, in the space you're in, and marks 24 NPCs at most: the nearest.
- An icon stands over the NPC's head, a little smaller than the marker's own. Past 60 m it is pulled in along your line of sight, like the marker (`/wp range`).
- The NPC your marker stands on with an icon of its own has that one icon, not two.
- The table is the stock server's. An NPC your server moved or added isn't in it.
- `/wp npcs off` turns the icons off and `/wp npcs on` turns them on again. `/wp status` says how many NPCs your game shows, how many have a "!" and how many a "?".
- It only reads: Decal's lists of the NPCs and vendors around you, and of what is in your pack. Nothing is selected, and nothing is sent.

### Taking a quest from one of them

Talk to an NPC with a "!", and when it hands you its quest, chat shows what you got:

```
Mariabella Varanese tells you, "So, you wish to prove your hunting prowess? ..."
[WP] Mariabella Varanese gave you a quest: Polar Ursuin kill task (Mariabella Varanese). Level 50+. XP: 22,500,000. Also: a title; Polar Ursuin Pounder Plaque. Again after 20 hours. Step 2 of 3: Kill 25 Polar Ursuin. Click the name to start it.
```

The quest's name is a link. Click it, and the quest starts at the step after the talk: chat lists its steps, the marker goes to the killing, and from there it is followed like one you picked with `/wp quest`. Leave it, and nothing changes: the marker stays where it was. The NPC's "!" goes either way, because the quest is yours in the game whatever the marker does.

What the line has, where the table has it:

- the level the quest asks for;
- the experience. A plain figure is the table's: "XP: 22,500,000". A share of a level is worked out for the level you are on, the way the server does it, with the share and its cap after it: "XP: 49,838,426 at level 126 (30% of a level, at most 60,000,000)". A bonus you set with `/wp xp bonus` is counted in, and the line says so: "+12% counted";
- the rest of the reward, after "Also:". A reward with no experience in it comes whole, after "Reward:";
- how soon the quest can be done again;
- the step it goes on with.

The first such line after you log in ends with a hint: "/wp autostart on: quests start by themselves."

**What it goes by** is the NPC's own answer as it hands the quest out: the same words that tick off the first step of a quest you follow. "Come back tomorrow" is a different answer and shows nothing. The same words from anybody else show nothing either: words an NPC tells you alone have to come from that NPC, and a line about what an NPC does ("... smiles at you gently.") has to be the game's own line, which begins with those words or with the NPC's name. What a player says or acts out comes with that player's name in front.

It only goes by the NPCs that have a "!" for you at that moment, so the same rules decide: your level, your quest list, and the place the NPC stands at.

**One talk, several quests.** The table often has more than one quest that begins with the same talk.

- Quests that the talk is all of (the NPC gives you something then and there) have nothing to start, so they get no line. The "!" goes, and that is it.
- Quests that go on with the same next step: the plainest one is shown, the one with the fewest steps, and the line says how many there are and how to find the others.
- Quests that go on in different ways (an NPC who hands out five kill tasks with one talk): they are listed, the plainest of each way, and a click starts one at the step after the talk:

```
[WP] That talk with Rand, Game Hunter begins 5 quests on record. Click one, or /wp quest 1:
[WP] 1. Abhorrent Eater kill task (Rand, Game Hunter) (3 steps: 2,000,000 xp)
...
```

Of the 579 such talks in the table, 275 show a quest (36 of those the plainest of several), 78 lead to a list, and 226 are all there is to their quest.

**The quest you follow** is left alone by a quest that is shown. Its own talk still moves it on:

- The quest you follow is the one being handed out, and you weren't at its talk yet (it begins with a way to the NPC): it goes on from the step after the talk. That is following, not starting. If you had put it on hold, it stays on hold and is shown like any other: the link takes it up at the step after the talk.
- The quest you follow goes on with those words (a talk in the middle of it): it goes on, and the line is its own. When the words end the quest you follow, a quest that begins with them is shown: the next one in a chain.
- The NPC of the quest you follow says its opening words again. Many say the same thing first, whatever you come for. Nothing is shown.

**The "!" stays away** once an NPC has handed its quest over, also when you never start it or drop it. It shows again when:

- your quest list holds the quest back and then lets it go: its timer has run out, or its kill task has been handed in (Refresh keeps the list up to date);
- you finish the quest through its steps and it is one that can be done again any time;
- you log in again. What was handed out is kept for the session, not in a file.

**`/wp autostart on`** starts the quest for you instead of showing it:

```
[WP] Mariabella Varanese gave you a quest. /wp autostart off: quests wait until you start them.
[WP] Quest: Polar Ursuin kill task (Mariabella Varanese). Level 50+. Reward: 22,500,000 xp; a title; Polar Ursuin Pounder Plaque. Again after 20 hours.
[WP] 1. Talk to Mariabella Varanese to start
[WP] 2. Kill 25 Polar Ursuin
[WP] 3. Go back to Mariabella Varanese
[WP] Step 2 of 3: Kill 25 Polar Ursuin. Around ...
```

The marker goes to the step after the talk. If you were following another quest, the new one takes over, and its line has the way back in it:

```
[WP] Leilah gave you a quest. You were on Polar Ursuin kill task (Mariabella Varanese), step 2 of 3: click it to go back.
```

A click on the name puts you back on that quest at the step you were at. `/wp autostart off` is how it comes. The switch is kept per character, and `/wp status` says which way it is.

Good to know:

- It needs the icons. With `/wp npcs off` no NPC has a "!", and nothing is shown or started.
- With a quest list that was never read or is old, an NPC may have a "!" for a quest you already carry, and its words then show that quest again. Refresh on the Tracker tab before you make the rounds.
- The words are the stock server's. A server that rewrote what an NPC says gets no line from it: `/wp quest <text>` works as ever.
- The figures are the stock rewards. A server that changed a reward pays what it pays.
- A few NPCs ask you yes or no before they hand a quest out: 16 of the 386 NPCs that quests begin with have such a question in their script. The plugin sees the NPC's words, not your answer. Where the words on record come before the question, a quest you turn down is shown all the same (and with `/wp autostart on` it starts: `/wp quest clear` drops it).
- Nothing is read or sent for this beyond what the icons read: it goes by the lines in your chat.

## The quest tracker

The window's Tracker tab has a search box, a Refresh button, and three tabs with your own quests on them.

```
Timed      everything you can do again. "Ready" in green, or "On timer"
           with the time left, counting down. What is waiting comes first,
           the soonest on top; then what is ready, by name.
KillTask   your kill tasks: "In progress, 12 of 50", or "Complete, 50 of
           50" in green (go hand it in), and plain kill counts.
Once       what you can do one time only, or a set number of times: "Done"
           and the day, or "3 of 7".
```

Every row is the quest's name, its status, and the time left or the count.

### Where the list comes from

The server has a command, `/myquests`, that prints every quest flag of your character in chat: its name, how often you solved it, when last, and its timer. Click Refresh (or type `/myquests` yourself) and the tracker reads the answer. One line says when it has it:

```
[WP] Tracker: 412 quests. Timed 38 (5 on timer), KillTask 2, Once 372.
```

If UtilityBelt is loaded you may never have to: UtilityBelt asks for `/myquests` by itself at every login (unless you turned that off) and hides the answer, and the tracker reads along all the same. The list is also kept in a file per character, so the next login has it at once, timers still counting.

### Search

Type in the box and all three tabs are filtered while you type. Every word has to be in the quest's name, its flag or the server's description. A status works too: "ready" shows what is ready, and so do "on timer", "done", "complete" and "in progress". The line under the tabs counts the hits on each tab and says how old the list is:

```
"drudge": Timed 0, KillTask 1, Once 1. Listed 12 min ago.
```

### Kill counts keep up on their own

When the game says "You have killed 13 Drudge Raveners! You must kill 50 to complete your task.", that task's row goes to 13 of 50. That only happens when exactly one kill task on your list can be meant (the number to kill is its own and the monster's name is in the flag). If two could be, the next Refresh sets it right.

### A click on a row

Chat says all there is to know about it:

```
[WP] Wait time to receive rewards for Aerbax Citadel [aerbaxcompletedwait]:
on a timer, 19h 0m left (ready Mar 3, 7:00 PM). Solved 3 times, last
Mar 2, 11:00 PM. Again after 20 hours.
```

### The buttons: Restart, Hand in, Waypoint

Where the plugin knows the quest a row belongs to, the row ends in a gold word. Click it and the quest starts in the plugin, the way `/wp quest` starts one: its steps in chat, the marker on the step. A click anywhere else on the row still only says the row's details.

- **Restart** (Timed tab): on a row that says "Ready". The quest starts at its first step.
- **Hand in** (KillTask tab): on a kill task whose kills are done ("Complete"). The quest starts at the step after the killing: back to the NPC.
- **Waypoint** (KillTask tab): on a kill task that is still under way ("In progress" or "Counting"). The marker goes to what the task has you kill, with your count on it: "Kill 6 Rynthid Crystal (0 of 6)". The count moves with every kill, on the marker and in the row. After the last kill the marker goes back to the NPC by itself, and the button turns into Hand in.

The plugin still presses nothing in the game. A button starts the quest in the plugin: it says the steps and points the marker. Talking to the NPC is yours.

Things to know:

- **Where Waypoint points.** A boss, or anything else that stands in one place: that place. Monsters that spawn over a wide area: the middle of where they spawn thickest. Within 60 m of it chat says "Rynthid Crystal spawn around here." Where a step has several places the marker takes the nearest, and `/wp quest where` lists them. As soon as one of the task's monsters is in sight, the marker goes on the nearest one instead (see "A step that has you kill something").
- **It is the task's quest, started at its kill step.** So it takes the place of a quest you were following, `/wp quest clear` drops it, and `/wp clear` takes the marker away and leaves the quest on hold.
- **"Ready" means the quest, not just the row.** There is no Restart when the quest has another timer of its own on your list that is still running, when it is done for good, or when you are on it already (a kill task you took again has its counter on the KillTask tab).
- **A timer that several quests share.** The click lists them, in chat and on the Quests tab, and you pick. Where the same errand exists in all three societies, the plugin looks on your list for "Is a member of ..." and offers yours.
- **A button comes and goes by itself:** when a timer runs out or the last kill is counted, and when the next list says the quest is on its timer again.

Which rows can have one, on the stock server data:

- 1,863 of the 2,355 timers have a quest on record, about 8 in 10. For 1,453 of them the button starts one quest, for 396 it lists up to eight, for 14 the list is longer.
- 174 of the 181 kill counters are tied to a kill step, and every one of those steps has a place. 145 start one task; 29 list the tasks that count on that counter (the same task from each society's NPC, mostly).
- No button: 492 timers that the data doesn't tie to anything a marker could point at, a server's own quests, and everything on the Once tab (done is done).

Things that have a timer and belong to no quest in particular (a boss's drop you can loot once a day, a chest that opens once a week, a key lying in a dungeon) each have a short quest of their own, named after the thing: "Legendary Key from Geraine", "Runed Chest (Locked Mid Holtburg Ruin)". Restart takes you there, and `/wp quest` finds them too.

### Names, and flags that count nothing

A row is called by the server's description of the flag, without the "Player has" that half of them start with. Where the description says nothing ("quest timer" is the description of 348 flags) or two of your flags share one, the row shows the flag's own name instead: the one metas and UtilityBelt go by. The click line always has both.

Some flags don't count anything: the server keeps one bit in them for each thing you have done, and their "limit" is every bit set. Those rows read "4 of 21": marks set, of marks there are. A click on the row says the server's own number too. A counter whose limit is in the millions reads "Counting, 3 times".

## The best experience for your level

Some rewards are not a fixed number but a share of the level you are on: "30% of what your next level takes, at most 1,017,135,420". They grow with you, so at a high level the best of them are the best experience there is. The plugin has a list of them, the picks, and shows what each one pays at your level: the ones open to you first, the best first.

```
/wp xp
[WP] Best XP at level 250: 51 open, 1 on a timer.
[WP] 1. Arbitrator's Augmentation Token for Master Arbitrator: 2.37B. No
timer. Save it for 274.
[WP] 2. Experience Certificate for Agent Dravos or Agent of the Arcanum:
2.37B. No timer. Save it for 274.
[WP] 3. Experience Orders for Royal Guard: 2.37B. No timer. Save it for 274.
[WP] 4. Monouga Experiment Log for Corporal Liao Chen: 947M. Ready.
 ... (eight in all)
[WP] 43 more open. Next off its timer: Shade of Antemy in 19h 0m. Click one,
or /wp xp 1. /wp xp all lists every one.
```

The window's XP tab has the same list, kept up to date while the tab is open: the pick, what it pays, where it stands, and **Go**.

A pick is named after what you do for it: "Shade of Antemy" is a talk with that NPC, "Corrupted Essence for Francois di Terli or 2 others" is a thing you hand in, at any of three NPCs.

### What it goes by

Three things the plugin has anyway. Nothing is asked of the server for it.

- **Your level,** as Decal has it.
- **Your quest list,** the tracker's: what `/myquests` last printed. It says which timers run and what you have done for good. With no list yet, every pick looks open, and the list says so: click Refresh.
- **Your pack,** as Decal has it, read every few seconds while the XP tab is open.

### Where a pick stands

```
Ready          on a timer, and the timer is off. Green.
In pack        you carry what it takes. Green: go hand it in.
in 19h 0m      on its timer for that long. These come last, the soonest first.
Once           it pays one time (or the first time pays more: see below).
No timer       hand in as many as you get.
Save for 274   no timer, and it pays more the higher your level, all the way
               up. One to keep until then.
```

Not on the list: what is done for good on this character, what is not for your level yet (or not any more), and what you hid. `/wp xp all` lists those too, each with the reason.

### What it pays

The figure is the server's own sum: the share, times what your level takes, held to the reward's bounds. "1.18B" is 1.18 billion, "344M" is 344 million.

- **The first time often pays more.** Roderick's trinket is 30% the first time and 20% after. The list has the one that is open to you now, going by the flags on your quest list.
- **A hundred of a thing pay more than ten.** With none in your pack, the figure is what the full hand-in pays. With some in your pack, it is what that many get you now.
- **"147M+", in chat "147M to 344M":** the table can't tell which of several rewards the server will pick. That happens where the server keeps no flag your list could show for a first time, where a reward goes by how far you got (the Colosseum's rooms), and where it is the luck of the draw (the Gamesmasters). Such a pick is sorted by the lower figure.
- **`/wp xp bonus 12`** counts 12% on top of every figure, here and on the tracker's stars. It is for whatever your server or your character adds to all quest experience: the plugin can see neither. `/wp xp bonus 0` takes it off.

### Go, and a click on the name

**Go** starts the pick's quest in the plugin, the way `/wp quest` starts one: one line that says what the pick is, then the steps in chat and the marker on the step. In chat, a click on a line of `/wp xp` does the same, and so does `/wp xp 3` or `/wp xp shade`.

```
[WP] Shade of Antemy: 50% of a level (at most 1,695,225,700). Again after
20 hours. At level 250: 1.18B, in 19h 0m.
```

- A click on the pick's name (anywhere but on Go) says only that line.
- With the thing in your pack, the quest starts at its last step: the way to the NPC.
- Where several quests lead to one pick (the same hand-in at three NPCs, any of twenty shards for one reward), they are listed for you to choose, the ones with the fewest steps first. If you carry one of the things, only its quests are listed.
- A pick on its timer can be started all the same: some have a long way to go.
- `/wp xp <text>` finds a pick by its name, and failing that by its NPCs, its things, its flags and the names of its quests: `/wp xp colosseum` finds the Master Arbitrator's.

The plugin still presses nothing in the game. Talking to the NPC and handing things over is yours.

### The star on the tracker

On the Tracker tab, a timer that one of the picks starts has a star in front and what the pick pays at your level after its name:

```
* Wait time to receive rewards for Aerbax Citadel, 400M   On timer   19h 0m
```

The figure is what that timer's own reward is worth to you, whatever is in your pack today. It moves when your level does.

### Which rewards are on the list

The table has 326 rewards that are a share of a level. 54 of them are picks, in five kinds:

```
31 dailies    a timer of a day or less; at least 250 million at level 200,
              or 500 million at the top level
 1 weekly     a timer of up to a week; at least 500 million at the top level
 5 to save    a thing to hand in, no timer, and it grows with you to the top
              levels; at least 200 million there
 8 once       no timer, and a flag that can be had one time holds it back
              after; at least 100 million at level 200
 9 to farm    a thing to hand in, no timer; at least 200 million at the top
              level. The thing itself may be rare.
```

One thing handed to several NPCs for the same reward on the same timer is one pick. So are several things one NPC takes for the same reward.

### It is the stock game's list

- **A server may have changed a reward, a timer or a level limit, or switched a quest off.** The plugin can't know. `/wp xp hide certificate` takes every pick with that word in its name off your list and off the tracker's stars; `/wp xp show certificate` or `/wp xp show all` brings them back, and `/wp xp hide` alone says what is hidden. A hidden pick is off the lists, not out of reach: `/wp xp all` still has it, marked as hidden, and asked for by its name (`/wp xp certificate`) it is started like any other, with a word that it is hidden. Hidden picks and the bonus are kept per character.
- **A server's own quests are not in it.**
- **"Ready" is as good as your quest list.** Hand something in and the pick shows as open until the next Refresh. The line under the list says how old the quest list is.
- **Some picks ask for more than the list can see:** a society rank, a quest already under way, a group. The pick's quest names the steps the table knows.
- The figures use a formula for what a level takes that is within a few points of the game's own table.

## Refresh, and the one thing this plugin sends

A click on Refresh (or `/wp tracker refresh`) sends `/myquests`, once. The answer is kept out of your chat window, because the tracker shows it. A second click while the answer is on its way sends nothing more. The XP tab has the same button, because its list goes by the same quest list.

That is all the plugin ever sends. Nothing at login, nothing on a timer, nothing without your click, and never anything but `/myquests`.

Don't want that? Untick "Quest tracker: Refresh sends /myquests for me" on the Options tab (or `/wp tracker send off`). Refresh then only tells you to type `/myquests` yourself, and the plugin sends nothing at all. The switch is kept per character.

What the tracker can't do:

- It knows what `/myquests` last printed. Hand in a quest and its timer shows after the next Refresh. The line under the tabs says how old the list is. (Kill counts are the exception, see above.)
- Some servers have `/myquests` switched off. The tab then says "This server has /myquests turned off", and there is nothing to list.
- Timers go by your PC's clock against the server's time stamps. A PC clock that is five minutes off moves every timer by five minutes.
- Which tab a flag lands on is a rule, not something the server says: Timed is anything you can do again, with a wait or without. KillTask is a flag with no wait whose name or description says it counts kills. Once is the rest. Run over all 4,237 quest flags of the stock server data, the rule puts 180 of the 181 real kill counters on the KillTask tab. A server's own flags may land oddly; an issue saying which helps.

## Favorites

Places of your own under names of your own: a hunting spot, a portal your server added, the way into a dungeon you keep going back to.

The window's Main tab has two tabs under the mark buttons. **Find** is the search box and its list. **Favorites** is the list of your saved places, with a box for a name and two buttons over it:

- **Save mark** keeps what is marked right now, under the name in the box. With the box empty, the place keeps the name it has ("Emily Yarow").
- **Save here** keeps the spot you stand on, under the name in the box. It needs a name. The marker is left alone, so a quest you follow stays marked.
- Only the two buttons save. Enter in the box does nothing.

Each favorite is a row: its name, where it is (map coordinates, or the dungeon it is in), and how far it is from you. The distances are kept up to date while the tab is open.

- A click on a row marks the place, like any other mark.
- **Forget**, at the end of a row, asks first: the button turns into "Sure?", and a second click on it forgets the place. A click anywhere else keeps it.
- The same name again moves the place. The line under the list says "Updated", and there is no second row.

The line under the list says what your last click came to, or how many favorites there are.

They are the saved places the commands have always had, in the same file (`<Server>_places.txt`):

```
/wp save [name]     keep the marked spot under a name
/wp forget <name>   drop one
/wp places          list them in chat, each a link (/wp favorites does the same)
/wp <name>          mark one
```

Good to know:

- They are shared by your characters on a server, and each server has its own. A second game window on the same PC sees a change within a second while its Favorites tab is open.
- A dungeon as such can't be kept: it has no single spot. Mark something inside it and keep that.
- Nothing is sent for any of it. It reads where you stand and what is marked.

## How the marker behaves

- Within 60 m of the camera the marker stands on the real spot, 2.2 m above the ground there (over an NPC's head).
- Farther away it would shrink to a dot, so it's pulled in to 60 m along the camera's line of sight to the target. It floats a little above the horizon so a rise in the ground doesn't bury it. The distance on the label is always the real one, from you. Within 200 m the label adds "12 m up" or "8 m down" when the spot is on another level.
- It keeps one size on screen, near or far, zoomed in or out, and stands flat to the screen. (Without the camera: sizes assume the camera sits 10 m behind you, and parts face the camera's position, which leans them a little when they're off to the side.)
- The camera can be anywhere: close behind you, or zoomed out hundreds of meters overhead looking straight down. The marker is laid out for the view you have.
- It stays on screen. A spot that is off the screen, or so close to the top or the side that the label would be cut off, gets its marker at the edge of the screen in that direction. Behind you counts as down. Low on the screen it stops above the chat and the bars. (Without the camera there is no way to know what's on screen, so the marker only shows when the spot does.)
- The marker is part of the 3D scene. Walls and hills can hide it. That's what the arrow over your head is for. A marker waiting at the edge of the screen stands short of the ground and, indoors, within 6 m of the camera, so less gets in front of it.
- "You're at <name>." shows once when you get within 3 m. Inside 4 m the name and the distance are put away; the icon and the diamond stay.
- A spawn area has no exact spot and no height on record. Its marker stands at your own height in the middle of the area, and chat says "<monster> spawn around here." when you're within 60 m of it.
- The waypoint, the quest and all settings are kept per character and come back at login.

Decal doesn't tell plugins where the camera is. The game client keeps it in memory, and the plugin reads it there: one pointer and 256 bytes, and it only reads. If what it reads doesn't add up, the marker works without the camera, and `/wp status` says which it is.

## The fast way

- Marked something far: the way is said once ("Fastest way to Emily Yarow: about 1 min"), the marker stands on the next step, the label counts the steps. Each step done gets one line in chat. A quest step gets the fast way like anything else you mark.
- The way is looked at again twice a second and after every trip through portal space. The marker only moves to another way when that one is clearly better (15% and 15 seconds), so it doesn't hop about while you run. When it does, chat says so in two lines: the new way in short, and its first step.
- If you never take the route and get close on foot, the marker goes back to the target: "From here it's quicker on foot."
- A recall step you don't want (no components, the PK timer): `/wp route skip`.
- The times are estimates: straight lines with a bit added, 8 seconds for a portal, 12 for a recall spell, 20 for /ls. They are there to pick the better route, not to time you.
- It doesn't know hills, walls or rivers, only land and sea by the landblock (192 m). It doesn't know quests you've done, your allegiance or your house.

The plugin learns where your recalls land and which portals a server has by watching: your /ls, your ties, the portals you walk through. `/wp route`, `/wp recalls` and `/wp portals` show what it has. It is strict about what it believes, so one odd moment can't teach it something wrong: a recall is called off only by the game's own words for it, counts only from where you called it, and a portal trip counts only if you walked in.

## Dungeons

A dungeon sits in its own corner of the map, so a marker can't point "into" it from outside. With routes on, the way into a dungeon is just a route: run to the portal, then to the target inside, through another dungeon first if need be. Inside a dungeon with the target outside, the first step is the way out (the dungeon's exit portal, or a recall).

Where there is no route to go by (routes off, or no portal that's open to you leads there: the only way in has a level limit you don't meet, say), it works like this:

- Target inside a dungeon, you outside: the marker goes on the way in (the portal on the surface) and chat says which portal, and what you pass through first if it's a dungeon inside a dungeon.
- You step inside: the marker moves onto the target.
- No way in on record: no marker until you're inside. Chat says so.
- You're in a different dungeon: no marker until you leave.

Inside a dungeon the marker points straight at the spot, through the walls. The corridors are yours to find.

## What it knows

```
3,751 NPC and vendor spots (2,015 different names), with their jobs
4,484 portals, with the spot each one drops you on. 3,602 can be planned
      with: 2,599 open to anyone, 883 with a level limit, 340 that need a
      quest flag (220 have both). The other 882 are no use for travel:
      destroyed town portals, floor traps, ones closed to ordinary players.
  255 lifestones
   50 recall spells that always land on the same spot
   50 towns
1,755 dungeons, 1,014 of them by name; a way in on record for 746
      which of the map's 65,025 landblocks are land (36,473), in 43 landmasses
8,173 quests, in 25,261 steps, done at 4,995 different NPCs, monsters,
      chests, portals and things on the ground, with 11,334 places for them.
      For 13,344 steps the table has a piece of what the game says when the
      step goes through.
   54 picks of experience in 90 branches (the first time or a later one, a
      hundred of a thing or ten), out of 326 rewards that are a share of a
      level
```

This comes from the ACE world database (ACE-World-16PY plus its patches up to October 2026), the same data stock ACE servers run on. Things to know:

- A server's own additions and changes aren't in it. Use `/wp sel` on an NPC once, then `/wp save`, and it's yours from then on. A server's own portals are learned as you walk through them.
- The database has no terrain. Land and sea come from its table of wilderness spawns: a landblock where something spawns, or where anything stands outdoors, is land. For the same reason wilderness spawn areas have no height.
- NPCs the server only spawns during an event (holidays, story events) are left out of the place table. For quests, an event that some script in the game can start (a lever that calls a boss) counts as possible.
- Town criers, collectors and a few others are spawned by the server near a fixed spot. They're listed at that spot and may stand a step or two away.

The quest table is 690 KB of the 1.3 MB DLL. It is only read the first time you ask for a quest or click a button that starts one, which takes a moment (about a quarter of a second on the PC it was measured on). The tracker and the XP list read only the table's first lines when they make their lists, which is quick.

## If something's wrong

`/wp status` prints what's marked, what the camera reader found, what the routes go by, the quest and what it's waiting for, which parts Decal made and how they're turned, and the last drawing error. `errors.txt` (in `Documents\Asheron's Call\WaypointMarker\`) has the details.

- If the route code itself ever trips over something, it switches itself off, says so once, and the marker carries on without routes. `/wp status` then starts its routes line with "Routes: off after an error". A new waypoint, any setting change or `/wp route on` makes it try again.
- If the quest table can't be read out of the DLL, `/wp quest` says so and everything else works as before.
- If the tracker stays empty: `/wp status` has a "Tracker:" line that says whether a list was ever read and whether the server refused. The server's own answer to `/myquests` in your chat window says the rest.
- If the XP list shows a pick as open that you did today: Refresh. If it shows one your server doesn't have, or a figure your server doesn't pay: `/wp xp hide` and `/wp xp bonus` are for that, and an issue that says which pick helps. `/wp status` has an "XP picks:" line with how many are on record, how many you hid and the bonus.
- If an NPC you expect a "!" over has none: `/wp status` has an "NPCs around you:" line. Is your level within what the quest asks for? Does the Tracker tab show the quest's timer still running, or its kill task under way? Refresh brings the list up to date. If the line says the NPCs aren't looked for after an error, `/wp npcs on` tries again.
- If monsters around you have no diamond on a kill step: `/wp status` says on its quest line how many have one and within how many meters, and has a "Monster diamonds:" line when Decal couldn't make one. A diamond that fails three times in a row is left off until the marker's parts are all made anew: after a portal, or after `/wp clear` and then `/wp quest`.

`/wp test` draws a row of samples of every part 12 m ahead of you. A screenshot of that row says the most about a drawing problem.
