#!/usr/bin/env python3
# WaypointMarker - Copyright (C) 2026 asalehtx
# SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
# Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
"""Builds the quest table that WaypointMarker embeds.

Reads the ACE world database as SQL files (ACE-World-16PY base + ACE-World-16PY-Patches) and works out,
for every reward an NPC or an object in the world hands out, what has to happen first and where:
who starts it, what to kill, what to pick up, loot, buy or make, and who takes it in the end.

It needs these folders of the two repositories: 1 RegionDescExtendedData, 4 CraftTable,
6 LandBlockExtendedData, 8 QuestDefDB, 9 WeenieDefaults (all of it), B GameEventDefDB.

usage:
  build_quests.py <base 3-Core dir> <patches dir> <out.tsv> [--cache file] [--report] [--stamp "text"] [--flags file]
                  [--by-hand file]
  build_quests.py --selftest          checks the SQL reader, the emote walk and the by-hand reader, needs no data

  --cache file   keeps the parsed database in a file (python pickle) so a second run starts in seconds.
                 Only ever point this at a file this script wrote itself.
  --flags file   also writes the server's quest flags, one to a line, tab separated: name, seconds between
                 solves, most solves (-1 = no limit), description, and K where creatures count their deaths
                 on the flag (- otherwise). Not part of the plugin: it is what the quest tracker's reading
                 of /myquests is checked against (tests/run_all.sh, step 6). The table itself is unchanged.
  --by-hand file the quests written down by hand (see below). Without it: quests_by_hand.txt next to this
                 script. "--by-hand none" leaves them out.

The table the plugin embeds is this file's output, gzipped:  gzip -9n < out.tsv > res/quests.tsv.gz

How a quest is found. The server runs "emotes": small scripts on NPCs and objects that start when you
use them, hand them something, kill them, pick them up or walk through them. A script can test things
(do you have this quest flag, this many kills, this item, this level) and branch. This tool walks every
script down every branch. A branch that ends in a reward (experience, luminance, a title, skill credits
or an item) is a quest; what the branch tested on the way is what the quest needs. A needed flag is
traced back to whatever sets it (another NPC, a kill, a thing in a dungeon), a needed item to where it
comes from (the ground, a chest, a monster, a shop, another NPC, a recipe), a few levels deep.

It is a program's reading of the data, not a walkthrough: it knows who, what and where, not how to get
through a dungeon. Where it can't tell, the step says so instead of guessing.

Since table version 3 there are also short quests for things that hand out no reward but have a timer of their
own: an item a monster drops once a day, a chest that opens once a week, a key lying in a dungeon. Each is
named after the thing ("Legendary Key from Geraine", "Runed Chest (Locked Mid Holtburg Ruin)") and is one to
four steps: the way to the thing. They exist so that the quest tracker has somewhere to send you when such a
timer runs out, and a search for the thing finds where it is.

Quests written down by hand. A quest that ends in a quest flag and not in a reward (getting flagged for a
portal, say) is nothing the walk above finds: no script hands anything out at its end. Such quests are
listed in quests_by_hand.txt, one line to a step, by the class ids of the things the steps are done at.
This tool turns them into steps like any other: the names, the places, the level and what the game says
come from the database, and every line is held against it (does that NPC stamp this flag, does this
monster drop that key, does the key fit that lock, does the portal ask for a flag an earlier step gives,
does everything stand where the portal before it leads). A line the database doesn't bear out stops the
build. The file's own top says how its lines are written.

The picks of experience (table version 4). Some rewards are a share of the level you are on: "30% of what
your next level takes, at most 1,017,135,420". They grow with you, so the best of them are the best
experience there is at a high level. This tool lists them (Builder.xp): every reward of that kind that an
NPC who stands in the world hands out for something given or shown to it, or for being talked to, with every
branch of it (the first time often pays more than the times after, a hundred of a thing more than ten), the
flags that say whether a branch is open to you, and the quests of this table that lead to it. One thing
handed to several NPCs for the same reward on the same flags is one pick, and so are several things one NPC
takes for the same reward. A reward gets on the list as one of five kinds, by what it pays and how often
(xp_tier has the numbers):
  D  a daily: its timer is a day or less, and it pays well at level 200 or at the top
  W  a weekly: its timer is a week or less, and it pays well at the top
  S  one to save: a thing to hand in, no timer, and it pays the more the higher your level, all the way up
  O  once: no timer, a flag that can be solved a single time holds it back after, and it pays well at 200
  F  one to farm: a thing to hand in, no timer, pays well at the top (the thing itself may be hard to come by)
The plugin shows them (/wp xp) with what each pays at your level. It is the database's reading: a server
that changed a reward, a timer or a level limit, or switched a quest off, pays what it pays.

Output lines (tab separated):
  #  comment / version line
  F  flag  role  quests
        a quest flag of the server's (the names /myquests prints, in lower case) and the quests it belongs to.
        These rows stand first, so that the plugin's quest tracker can read them without the rest.
        role t: the quest's own timer: every way to its reward stamps the flag. While the flag's wait runs the
                quest can't be done; when it is over, it can be done again. quests = quest ids, comma separated.
                (Stamped by the reward and asked about by the NPC that gives it, or stamped by the reward and
                with a wait of its own, or the own flag of an item the reward hands out.)
        role m: a mark: some ways to the quest's reward stamp the flag and others don't, so its wait holds
                nothing back by itself. When it is over the quest is still the one to look at. quests = quest ids.
        role k: the counter a kill step's kills are counted on. quests = id:step, the step counted from 1.
        role s: the flag of a thing a step is done at (an item to pick up, a chest, a portal) or of the item a
                step gets (looted, taken out of a chest): the server stamps it when you do, and its wait is
                over when you can again. quests = id:step. A thing more than eight quests pass by is tied to
                none of them, only to the short quest it gets for itself (see below).
        role n: a flag the quest needs you to have: the member flag of the society one of its steps asks a
                rank of. quests = quest ids.
        A flag names a quest once per role: the first of its steps that has to do with it.
  X  kind  timer  how  things  flags  name  search
        a pick of experience (see above). These rows and their B rows stand right after the F rows. kind = D, W,
        S, O or F. timer = the longest wait, in seconds, of the flags that hold a branch back (0 = none).
        how: g = you hand something over, t = you talk to the NPC. things = what to hand over, "class id:name"
        joined by ";" (empty for t). flags = the timers the reward itself starts: the plugin's tracker puts a
        star on them. name = what the plugin calls it.
        search = more lower-case words to find it by: its NPCs, its things, its flags, the quests that lead to it.
  B  share  most  least  need  level  maxlevel  open  stamp  held  quests
        one branch of the pick above, the best share first. share = the part of a level (0.3 = 30%), most and
        least = the bounds in experience points (0 = none), need = how many of the thing it takes at once (0
        for t), level / maxlevel = character level limits (0 = none).
        open = flags that must not be holding you back for this branch: its script asks. (A flag holds you
        back while it is on your list with its wait still running or its solves used up.)
        stamp = flags with a wait or a single solve that the branch stamps every time and doesn't ask about:
        they hold back the next time, by way of whatever gets you the thing to hand in.
        held = flags that must be holding you back: the mark of a first time already had. Only flags the
        server has a row for are listed (its /myquests shows no others).
        quests = ids of the quests that lead to this branch.
  O  id  name
        a thing in the world a step is done at: an NPC, a monster, a chest, a portal, an item on the ground.
  A  cell  x  y  z  n
        one place the thing above stands at. n = how many of it are around there (1 for an NPC).
        z is "?" when the height is not in the data (wilderness spawns).
        A monster gets its thickest places, a few landblocks apart; an NPC every spot it stands at.
  Q  id  name  kind  level  maxlevel  repeat  reward  search
        one quest. kind: k = kill task, g = hand-in, t = task from an NPC, o = an object in the world,
        f = one that ends in a quest flag (written down by hand, see above);
        followed by c when the chain was longer than this tool follows, h when a step has no known place.
        level / maxlevel = character level limits (0 = none). repeat = seconds until it can be done again
        (0 = any time, -1 = once): the longest wait of any flag a way to the reward stamps and asks about, or,
        where one such flag is common to all ways, the wait of the quickest way (Builder.waits).
        search = extra lower-case words to find it by.
  S  kind  count  item  itemname  text  say  things
        one step of the quest above, in order.
        kind: T talk to / use an NPC, G give or show, K kill for a kill task, L loot from a monster, P pick up,
        C open a chest, B buy, U use an object, E walk through a portal, D kill one monster, M make by
        combining, N nowhere to go (have something, be something).
        count = how many (0 = not counted). item = weenie class id to look for in the pack (0 = none).
        text = the step in words. say = a piece of what the game says when it is done ("" = not known);
        with @ in front it is said to you alone, as "<name> tells you, ...".
        things = ids of the O rows it can be done at, comma separated (the plugin goes to the nearest place).
"""
import os
import re
import sys
import time
import pickle
from collections import defaultdict

# ---------------------------------------------------------------------------------------------
# reading the SQL
# ---------------------------------------------------------------------------------------------

ESC = {"n": "\n", "r": "\r", "t": "\t", "0": "\0"}
INSERT = re.compile(r"INSERT INTO `(\w+)` \(([^)]*)\)\s*VALUES", re.S)
INT = re.compile(r"-?\d+\Z")
STRING = object()


def read(path):
    with open(path, "r", encoding="utf-8", errors="replace") as f:
        return f.read()


def value(parts):
    if parts and parts[-1] is STRING:
        return parts[0]
    s = "".join(parts).strip()
    if s == "" or s.upper() == "NULL":
        return None
    low = s.lower()
    if low == "true":
        return True
    if low == "false":
        return False
    try:
        if low.startswith("0x"):
            return int(s, 16)
        if INT.match(s):
            return int(s)
        return float(s)
    except ValueError:
        return s


def tuples(text, start):
    """The rows of one VALUES (...), (...); list beginning at text[start]. Comments are skipped,
    quotes may hold commas, brackets, doubled quotes and backslash escapes."""
    i, n = start, len(text)
    row, cur, depth = None, [], 0
    while i < n:
        c = text[i]
        if c == "/" and text.startswith("/*", i):
            j = text.find("*/", i + 2)
            i = n if j < 0 else j + 2
            continue
        if depth == 0:
            if c == "(":
                depth, row, cur = 1, [], []
            elif c == ";":
                return
            i += 1
            continue
        if c == "'":
            j, buf = i + 1, []
            while j < n:
                d = text[j]
                if d == "'":
                    if j + 1 < n and text[j + 1] == "'":
                        buf.append("'")
                        j += 2
                        continue
                    break
                if d == "\\" and j + 1 < n:
                    buf.append(ESC.get(text[j + 1], text[j + 1]))
                    j += 2
                    continue
                buf.append(d)
                j += 1
            cur = ["".join(buf), STRING]
            i = j + 1
            continue
        if c == "(":
            depth += 1
            cur.append(c)
        elif c == ")":
            depth -= 1
            if depth == 0:
                row.append(value(cur))
                yield row
                row = None
            else:
                cur.append(c)
        elif c == "," and depth == 1:
            row.append(value(cur))
            cur = []
        elif not (cur and cur[-1] is STRING):
            cur.append(c)
        i += 1


def statements(text):
    """(table, columns, rows) for every INSERT in the file, in order."""
    for m in INSERT.finditer(text):
        cols = [c.strip().strip("`") for c in m.group(2).split(",")]
        yield m.group(1), cols, list(tuples(text, m.end()))


def walk(top):
    if not os.path.isdir(top):
        return
    for dirpath, dirs, files in os.walk(top):
        dirs.sort()
        for fn in sorted(files):
            if fn.endswith(".sql"):
                yield os.path.join(dirpath, fn)


# what this tool reads of an emote action; the rest (motions, sounds, delays) is left out
ACTION_FIELDS = frozenset((
    "type", "message", "test_String", "min", "max", "min_64", "max_64", "stat", "amount", "amount_64", "hero_X_P_64",
    "percent", "spell_Id", "weenie_Class_Id", "stack_Size", "obj_Cell_Id", "origin_X", "origin_Y", "origin_Z"))


D_LINK_ONE, D_LINK_TWO = 31, 48          # LinkedPortalOne, LinkedPortalTwo: the portals a summon spell of the thing's opens
DATA_FORM = 2                            # the form of what load_world hands back: a cache of another form is read anew


def load_weenie(text):
    w = None
    last = None
    for table, cols, rows in statements(text):
        if table == "weenie":
            if not rows:
                return None
            r = dict(zip(cols, rows[0]))
            w = {"wcid": r["class_Id"], "cls": r.get("class_Name"), "type": r.get("type"), "name": None,
                 "ints": {}, "bools": {}, "strs": {}, "pos": {}, "links": {},
                 "emotes": [], "create": [], "gens": []}
        elif w is None:
            continue
        elif table == "weenie_properties_int":
            for r in rows:
                w["ints"][r[1]] = r[2]
        elif table == "weenie_properties_bool":
            for r in rows:
                w["bools"][r[1]] = r[2]
        elif table == "weenie_properties_string":
            for r in rows:
                w["strs"][r[1]] = r[2]
        elif table == "weenie_properties_d_i_d":
            for r in rows:
                if r[1] in (D_LINK_ONE, D_LINK_TWO):
                    w["links"][r[1]] = r[2]                # the portal a summon spell of this thing's opens
        elif table == "weenie_properties_position":
            for r in rows:
                d = dict(zip(cols, r))
                w["pos"][d["position_Type"]] = (d["obj_Cell_Id"], d["origin_X"], d["origin_Y"], d["origin_Z"])
        elif table == "weenie_properties_emote":
            for r in rows:
                d = dict(zip(cols, r))
                last = {"cat": d["category"], "prob": d["probability"], "wcid": d["weenie_Class_Id"],
                        "quest": d["quest"], "acts": []}
                w["emotes"].append(last)
        elif table == "weenie_properties_emote_action":
            for r in rows:
                d = dict(zip(cols, r))
                if last is not None:
                    last["acts"].append(dict((k, v) for k, v in d.items() if v is not None and k in ACTION_FIELDS))
        elif table == "weenie_properties_create_list":
            for r in rows:
                d = dict(zip(cols, r))
                w["create"].append((d.get("destination_Type") or 0, d.get("weenie_Class_Id") or 0,
                                    d.get("stack_Size") or 0, d.get("shade") or 0))
        elif table == "weenie_properties_generator":
            for r in rows:
                d = dict(zip(cols, r))
                w["gens"].append((d.get("weenie_Class_Id") or 0, d.get("where_Create") or 0, d.get("obj_Cell_Id") or 0,
                                  d.get("origin_X") or 0, d.get("origin_Y") or 0, d.get("origin_Z") or 0))
    if w is not None:
        name = w["strs"].get(1)
        w["name"] = name.strip() if isinstance(name, str) else None
    return w


def load_world(base, patches, say=None):
    """Everything this tool needs from the two repositories, the patches laid over the base."""
    t0 = time.time()
    weenies = {}
    for root in (os.path.join(base, "9 WeenieDefaults", "SQL"), os.path.join(patches, "9 WeenieDefaults")):
        for p in walk(root):
            if os.sep + "House" + os.sep in p:
                continue                                   # 6,275 houses: no quests in them
            w = load_weenie(read(p))
            if w is not None:
                weenies[w["wcid"]] = w
    quests = {}
    for root in (os.path.join(base, "8 QuestDefDB", "SQL"), os.path.join(patches, "8 QuestDefDB")):
        for p in walk(root):
            for table, cols, rows in statements(read(p)):
                if table == "quest":
                    for r in rows:
                        d = dict(zip(cols, r))
                        quests[str(d["name"]).lower()] = d
    recipes, cook = {}, {}
    for root in (os.path.join(base, "4 CraftTable", "SQL"), os.path.join(patches, "4 CraftTable")):
        for p in walk(root):
            mine = defaultdict(list)
            for table, cols, rows in statements(read(p)):
                if table == "recipe":
                    for r in rows:
                        d = dict(zip(cols, r))
                        recipes[d["id"]] = d
                elif table == "cook_book":
                    for r in rows:
                        d = dict(zip(cols, r))
                        mine[d["recipe_Id"]].append((d["source_W_C_I_D"], d["target_W_C_I_D"]))
            cook.update(mine)                              # a file replaces the pairs of the recipes it holds
    inst, links = {}, {}
    for root in (os.path.join(base, "6 LandBlockExtendedData", "SQL"), os.path.join(patches, "6 LandBlockExtendedData")):
        for p in walk(root):
            block, lk = [], {}
            for table, cols, rows in statements(read(p)):
                if table == "landblock_instance":
                    for r in rows:
                        d = dict(zip(cols, r))
                        block.append((d["guid"], d["weenie_Class_Id"], d["obj_Cell_Id"], d["origin_X"], d["origin_Y"],
                                      d["origin_Z"], d["angles_W"], d["angles_X"], d["angles_Y"], d["angles_Z"],
                                      bool(d.get("is_Link_Child"))))
                elif table == "landblock_instance_link":
                    for r in rows:
                        d = dict(zip(cols, r))
                        lk[d["child_GUID"]] = d["parent_GUID"]
            if block:
                inst[block[0][2] >> 16] = block            # a patch file replaces the whole landblock
                links[block[0][2] >> 16] = lk
    enc = {}
    for root in (os.path.join(base, "1 RegionDescExtendedData", "SQL"), os.path.join(patches, "1 RegionDescExtendedData")):
        mine = defaultdict(list)
        for p in walk(root):
            for table, cols, rows in statements(read(p)):
                if table == "encounter":
                    for r in rows:
                        d = dict(zip(cols, r))
                        mine[d["landblock"]].append((d["weenie_Class_Id"], d["cell_X"], d["cell_Y"]))
        enc.update(mine)
    events = {}
    for root in (os.path.join(base, "B GameEventDefDB", "SQL"), os.path.join(patches, "B GameEventDefDB")):
        for p in walk(root):
            for table, cols, rows in statements(read(p)):
                if table == "event":
                    for r in rows:
                        d = dict(zip(cols, r))
                        events[str(d["name"]).lower()] = d["state"]
    if say:
        say("read %d weenies, %d quest flags, %d recipes, %d landblocks, %d wilderness spawn rows, %d events in %.0f s"
            % (len(weenies), len(quests), len(recipes), len(inst), sum(len(v) for v in enc.values()), len(events),
               time.time() - t0))
    return {"weenies": weenies, "quests": quests, "recipes": recipes, "cook": cook, "inst": inst, "links": links,
            "enc": enc, "events": events, "form": DATA_FORM}


# ---------------------------------------------------------------------------------------------
# where things stand
# ---------------------------------------------------------------------------------------------

T_PORTAL, T_CREATURE, T_VENDOR, T_COW, T_CHEST, T_CONTAINER, T_KEY, T_DOOR = 7, 10, 12, 15, 20, 21, 22, 19
S_NAME, S_LOCK, S_KEY, S_QUEST, S_EVENT, S_QUEST_NEEDED, S_KILL, S_KILL2, S_KILL3 = 1, 12, 13, 33, 34, 37, 45, 49, 50
I_LEVEL, I_ITEM_USE, I_STACK_MAX, I_RADAR, I_PK, I_CONTRACT = 25, 16, 11, 95, 134, 349
B_ATTACKABLE, B_LOOKS_LIKE_OBJECT, B_LOCKED = 19, 83, 3


def rotate(q, v):
    """Turn vector v by quaternion q = (w, x, y, z), the way System.Numerics.Vector3.Transform does."""
    w, x, y, z = q
    n = (w * w + x * x + y * y + z * z) ** 0.5
    if n < 1e-9:
        return v
    w, x, y, z = w / n, x / n, y / n, z / n
    vx, vy, vz = v
    tx, ty, tz = 2 * (y * vz - z * vy), 2 * (z * vx - x * vz), 2 * (x * vy - y * vx)
    return (vx + w * tx + (y * tz - z * ty), vy + w * ty + (z * tx - x * tz), vz + w * tz + (x * ty - y * tx))


class World(object):
    """The database, turned into: where each thing stands, where each item comes from."""

    def __init__(self, data):
        self.W = data["weenies"]
        self.Q = data["quests"]
        self.recipes = data["recipes"]
        self.cook = data["cook"]
        self.events = data["events"]
        self.place = defaultdict(dict)       # wcid -> {spot key: [cell, x, y, z, how many]}: things with a fixed spot
        self.wild = defaultdict(dict)        # wcid -> {landblock: [sum x, sum y, how many]}: wilderness spawns
        self.held = defaultdict(set)         # item wcid -> wcids of chests and other things that hold it
        self.drops = defaultdict(dict)       # item wcid -> {creature wcid: chance}
        self.sold = defaultdict(set)         # item wcid -> vendor wcids
        self.made = defaultdict(list)        # item wcid -> [(source wcid, target wcid)] recipes that make it
        self.skipped_event = 0
        self.shown = {}                      # wcid -> the name the table shows it by, where that is not its own
        self._flat = {}
        self.started, self.stopped = set(), set()          # events some script switches on / off
        for w in self.W.values():
            for e in w["emotes"]:
                for a in e["acts"]:
                    if a.get("type") == 23 and a.get("message"):
                        self.started.add(str(a["message"]).lower())
                    elif a.get("type") == 24 and a.get("message"):
                        self.stopped.add(str(a["message"]).lower())
        self._places(data)
        self._sources()

    def active(self, w):
        """Is this generator running? One tied to a game event runs when the database has the event on for
        good, or when a script somewhere can start it (a lever that calls the boss)."""
        ev = w["strs"].get(S_EVENT)
        return not ev or self.can_be_on(str(ev).lower())

    def can_be_on(self, event):
        return self.events.get(event) == 4 or event in self.started

    def can_be_off(self, event):
        return self.events.get(event) != 4 or event in self.stopped

    def _put(self, wcid, cell, x, y, z):
        if (cell & 0xFFFF) == 0:
            # a few hundred rows give the landblock and no cell: outdoors, the cell follows from the spot
            cell |= min(7, max(0, int(x // 24))) * 8 + min(7, max(0, int(y // 24))) + 1
        key = (cell, int(round(x)), int(round(y)), None if z is None else int(round(z)))
        spot = self.place[wcid].get(key)
        if spot is None:
            self.place[wcid][key] = [cell, x, y, z, 1]
        else:
            spot[4] += 1

    def _spawn(self, gen, cell, x, y, z, rot, depth):
        """A generator standing at a known spot: puts what it spawns there (and what that spawns, three deep)."""
        if not self.active(gen):
            self.skipped_event += 1
            return
        for wcid, where, pcell, ox, oy, oz in gen["gens"]:
            if not wcid or (where & 0x78) or not (where & 0x07):
                continue                                   # empty slot, a treasure roll, or into a pack / hand / shop
            if pcell:
                c, px, py, pz = pcell, ox, oy, oz
            else:
                dx, dy, dz = rotate(rot, (ox, oy, oz))
                c, px, py, pz = cell, x + dx, y + dy, z + dz
            if (c & 0xFFFF) < 0x100 and not (0 <= px < 192 and 0 <= py < 192):
                # scattered over the edge of the landblock: the spot is in the neighbor
                bx, by = (c >> 24) + int(px // 192), ((c >> 16) & 0xFF) + int(py // 192)
                if not (0 <= bx <= 254 and 0 <= by <= 254):
                    continue
                px, py = px % 192, py % 192
                c = (bx << 24) | (by << 16) | (int(px // 24) * 8 + int(py // 24) + 1)
            w = self.W.get(wcid)
            if w is None:
                continue
            self._put(wcid, c, px, py, pz)
            if w["gens"] and depth < 3 and wcid != gen["wcid"]:
                self._spawn(w, c, px, py, pz, rot, depth + 1)

    def flat(self, wcid, depth=0):
        """Every weenie a wilderness generator can put in the world (and what those spawn, three deep)."""
        got = self._flat.get(wcid)
        if got is not None:
            return got
        out = set()
        gen = self.W.get(wcid)
        if gen is not None and self.active(gen):
            for sub, where, pcell, ox, oy, oz in gen["gens"]:
                if not sub or (where & 0x78) or not (where & 0x07) or sub not in self.W:
                    continue
                out.add(sub)
                if self.W[sub]["gens"] and depth < 3 and sub != wcid:
                    out |= self.flat(sub, depth + 1)
        if depth == 0:
            self._flat[wcid] = out
        return out

    def _places(self, data):
        W = self.W
        for lb in sorted(data["inst"]):
            rows = data["inst"][lb]
            by_guid = dict((r[0], r) for r in rows)
            parent = data["links"].get(lb, {})
            for guid, wcid, cell, x, y, z, rw, rx, ry, rz, child in rows:
                w = W.get(wcid)
                if w is None:
                    continue
                if child:
                    p = by_guid.get(parent.get(guid))
                    pw = W.get(p[1]) if p else None
                    if pw is not None and not self.active(pw):
                        self.skipped_event += 1
                        continue                           # its generator only runs during an event that is off
                self._put(wcid, cell, x, y, z)
                if w["gens"]:
                    self._spawn(w, cell, x, y, z, (rw, rx, ry, rz), 0)
        for lb in sorted(data["enc"]):
            for wcid, cx, cy in data["enc"][lb]:
                w = W.get(wcid)
                if w is None:
                    continue
                x, y = cx * 24 + 12.0, cy * 24 + 12.0
                for sub in (self.flat(wcid) if w["gens"] else (wcid,)):
                    spot = self.wild[sub].get(lb)
                    if spot is None:
                        self.wild[sub][lb] = [x, y, 1]
                    else:
                        spot[0] += x
                        spot[1] += y
                        spot[2] += 1

    def _sources(self):
        for w in self.W.values():
            kind = w["type"]
            for wcid, where, pcell, ox, oy, oz in w["gens"]:
                if wcid and (where & 0x38) and not (where & 0x40):
                    self.held[wcid].add(w["wcid"])         # a chest that makes its own contents
            for dest, item, stack, shade in w["create"]:
                if not item:
                    continue
                if kind == T_VENDOR:
                    if dest == 4:
                        self.sold[item].add(w["wcid"])
                elif kind in (T_CREATURE, T_COW):
                    if w["bools"].get(B_ATTACKABLE) is False:
                        continue                           # an NPC's own pack: what it hands out, not what it drops
                    if (dest & 1) or ((dest & 8) and not (dest & 2)):
                        chance = shade if (dest & 8) and shade else 1.0
                        old = self.drops[item].get(w["wcid"], 0)
                        self.drops[item][w["wcid"]] = min(1.0, old + chance)
                elif dest in (1, 9):
                    self.held[item].add(w["wcid"])
        for rid, pairs in self.cook.items():
            r = self.recipes.get(rid)
            if r is None or not r.get("success_W_C_I_D"):
                continue
            for src, tgt in pairs:
                self.made[r["success_W_C_I_D"]].append((src, tgt))

    def name(self, wcid):
        if wcid in self.shown:
            return self.shown[wcid]
        w = self.W.get(wcid)
        return (w["name"] if w and w["name"] else "thing %d" % wcid)


# ---------------------------------------------------------------------------------------------
# walking the emote scripts
# ---------------------------------------------------------------------------------------------

C_REFUSE, C_DEATH, C_PORTAL, C_GIVE, C_USE, C_ACTIVATION, C_PICKUP, C_WIELD = 1, 3, 4, 6, 7, 8, 10, 25
C_QUEST_OK, C_QUEST_NO, C_TEST_OK, C_TEST_NO, C_TEST_NONE = 12, 13, 22, 23, 29
C_EVENT_OK, C_EVENT_NO, C_NOFELLOW, C_GOTO = 27, 28, 30, 32
C_FELLOWS_OK, C_FELLOWS_NO, C_TITLES_OK, C_TITLES_NO, C_SIGNAL, C_TALK = 33, 34, 35, 36, 37, 38
ENTRY_CATS = (C_USE, C_GIVE, C_REFUSE, C_DEATH, C_PORTAL, C_PICKUP, C_ACTIVATION, C_SIGNAL, C_TALK, C_WIELD)

A_XP, A_GIVE, A_TELL, A_DIRECT, A_UPDATE, A_INQ, A_STAMP = 2, 3, 10, 18, 20, 21, 22
A_SKILL_XP, A_SKILL_POINTS, A_INQ_SOLVES, A_ERASE, A_DECREMENT, A_INCREMENT, A_TITLE = 28, 29, 30, 31, 32, 33, 34
A_CREDITS, A_PROP_XP, A_INQ_EVENT, A_INQ_FELLOW_QUEST, A_INQ_FELLOW_NUM, A_UPDATE_FELLOW, A_STAMP_FELLOW = 47, 49, 51, 58, 59, 60, 61
A_XP_NOSHARE, A_GOTO, A_SET_SOLVES, A_INQ_TITLES, A_TAKE, A_YESNO, A_OWNS = 62, 67, 70, 71, 74, 75, 76
A_TELEPORT, A_BITS_ON, A_BITS_OFF, A_SET_BITS, A_SPEND_LUM, A_LUM, A_CONTRACT = 99, 102, 103, 106, 112, 113, 119
# tests on the character (level, skills, attributes, pack space ...): TestSuccess / TestFailure
STAT_TESTS = (35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 89, 114, 121)
# tests on the NPC's or object's own memory (a puzzle's state): nothing to do with the character
OWN_TESTS = (80, 82, 104, 105)
OWN_UPDATE = 79


def flag(text):
    """A quest flag name as the server compares it: lower case, an optional @comment cut off."""
    s = str(text or "").strip().lower()
    i = s.find("@")
    return s[:i] if i >= 0 else s


class Leaf(object):
    """One way a script can run to its end: what was tested on the way, and everything it did."""
    __slots__ = ("owner", "cat", "item", "conds", "acts", "n")

    def __init__(self, owner, cat, item, conds, acts):
        self.owner, self.cat, self.item, self.conds, self.acts = owner, cat, item, conds, acts
        self.n = 0


def walk_entry(w, sets, max_leaves=4000):
    """All the ways the emote sets `sets` of weenie w (alternatives for one trigger) can run.
    Returns [(conds, acts)]: conds = tuples like ("quest", name, True), acts = the action rows in order.
    Shortest ways first: a few scripts fork at every step and have tens of thousands of ways through;
    past max_leaves the long ones are dropped."""
    by = defaultdict(list)
    for e in w["emotes"]:
        by[(e["cat"], str(e["quest"] or "").strip().lower())].append(e)
    out = []
    queue = [(sets, (), [], frozenset())]
    head = 0
    while head < len(queue) and len(out) < max_leaves and len(queue) < max_leaves * 4:
        es, conds, acts, path = queue[head]
        head += 1
        for e in es:
            plain = [a for a in e["acts"] if not branches(a)]
            forks = [a for a in e["acts"] if branches(a)]
            mine = acts + plain
            if not forks:
                out.append((conds, mine))
                continue
            for a in forks:
                for cat, cond, extra in branches(a):
                    key = (cat, str(a.get("message") or "").strip().lower())
                    nxt = by.get(key)
                    c2 = conds + (cond,) if cond else conds
                    if not nxt or key in path or len(path) > 40:
                        out.append((c2, mine + extra))
                    else:
                        queue.append((nxt, c2, mine + extra, path | set([key])))
    return out[:max_leaves]


def branches(a):
    """For an action that asks something: [(emote category that runs next, what that says, extra effects)]."""
    t = a.get("type")
    msg = a.get("message")
    if t == A_INQ:
        return [(C_QUEST_OK, ("quest", flag(msg), True), []), (C_QUEST_NO, ("quest", flag(msg), False), [])]
    if t == A_INQ_SOLVES:
        lo, hi = a.get("min"), a.get("max")
        return [(C_QUEST_OK, ("solves", flag(msg), lo, hi, True), []), (C_QUEST_NO, ("solves", flag(msg), lo, hi, False), [])]
    if t == A_UPDATE:
        return [(C_QUEST_OK, ("update", flag(msg), True), [{"type": A_STAMP, "message": msg}]),
                (C_QUEST_NO, ("update", flag(msg), False), [])]
    if t == A_INQ_FELLOW_QUEST:
        return [(C_QUEST_OK, ("fquest", flag(msg), True), []), (C_QUEST_NO, ("fquest", flag(msg), False), []),
                (C_NOFELLOW, ("fellow", False), [])]
    if t == A_UPDATE_FELLOW:
        return [(C_QUEST_OK, ("fupdate", flag(msg), True), [{"type": A_STAMP_FELLOW, "message": msg}]),
                (C_QUEST_NO, ("fupdate", flag(msg), False), [])]
    if t == A_BITS_ON or t == A_BITS_OFF:
        on = t == A_BITS_ON
        return [(C_QUEST_OK, ("bits", flag(msg), a.get("amount") or 0, on), []),
                (C_QUEST_NO, ("bits", flag(msg), a.get("amount") or 0, not on), [])]
    if t == A_OWNS:
        item, n = a.get("weenie_Class_Id") or 0, a.get("stack_Size") or 1
        return [(C_TEST_OK, ("owns", item, n, True), []), (C_TEST_NO, ("owns", item, n, False), [])]
    if t == A_YESNO:
        return [(C_TEST_OK, ("yes", True), []), (C_TEST_NO, ("yes", False), [])]
    if t == 36:                                             # InqIntStat
        c = ("int", a.get("stat"), a.get("min"), a.get("max"))
        return [(C_TEST_OK, c + (True,), []), (C_TEST_NO, c + (False,), []), (C_TEST_NONE, c + (False,), [])]
    if t in STAT_TESTS:
        c = ("test", t, a.get("stat"), a.get("min"), a.get("max"))
        return [(C_TEST_OK, c + (True,), []), (C_TEST_NO, c + (False,), []), (C_TEST_NONE, c + (False,), [])]
    if t in OWN_TESTS:
        return [(C_QUEST_OK, ("own", flag(msg), True), []), (C_QUEST_NO, ("own", flag(msg), False), [])]
    if t == OWN_UPDATE:
        return [(C_QUEST_OK, ("own", flag(msg), True), []), (C_QUEST_NO, ("own", flag(msg), False), [])]
    if t == A_INQ_EVENT:
        return [(C_EVENT_OK, ("event", str(msg or "").lower(), True), []), (C_EVENT_NO, ("event", str(msg or "").lower(), False), [])]
    if t == A_INQ_FELLOW_NUM:
        return [(C_FELLOWS_OK, ("fellows", a.get("min"), a.get("max"), True), []),
                (C_FELLOWS_NO, ("fellows", a.get("min"), a.get("max"), False), [])]
    if t == A_INQ_TITLES:
        return [(C_TITLES_OK, ("titles", True), []), (C_TITLES_NO, ("titles", False), [])]
    if t == A_GOTO:
        return [(C_GOTO, None, [])]
    return None


def all_leaves(world):
    """Every way every script in the database can run, one Leaf each."""
    leaves = []
    for wcid in sorted(world.W):
        w = world.W[wcid]
        if not w["emotes"]:
            continue
        entries = defaultdict(list)
        for e in w["emotes"]:
            if e["cat"] in ENTRY_CATS:
                item = e["wcid"] or 0 if e["cat"] in (C_GIVE, C_REFUSE) else 0
                entries[(e["cat"], item)].append(e)
        for (cat, item), sets in sorted(entries.items()):
            for conds, acts in walk_entry(w, sets):
                leaves.append(Leaf(wcid, cat, item, conds, acts))
    for i, l in enumerate(leaves):
        l.n = i
    return leaves


# ---------------------------------------------------------------------------------------------
# what a script run does, and what it needs
# ---------------------------------------------------------------------------------------------

class Fx(object):
    """What one script run hands out and changes."""
    __slots__ = ("xp", "pxp", "lum", "cost", "skill", "credits", "titles", "gives", "takes", "stamps", "starts",
                 "bits", "erases", "tele", "contract", "says")


def amount(a):
    v = a.get("amount_64")
    if v is None:
        v = a.get("amount")
    return v or 0


def effects(leaf):
    fx = Fx()
    fx.xp = fx.lum = fx.cost = fx.skill = fx.credits = fx.titles = 0
    fx.pxp = None
    fx.gives, fx.takes, fx.says, fx.bits = [], [], [], []
    fx.stamps, fx.starts, fx.erases = set(), set(), set()
    fx.tele = fx.contract = None
    for a in leaf.acts:
        t = a.get("type")
        if t == A_XP or t == A_XP_NOSHARE:
            fx.xp += max(0, amount(a))
        elif t == A_PROP_XP:
            top = a.get("max_64") or a.get("max") or 0
            if (a.get("percent") or 0) > 0:
                fx.pxp = (a.get("percent"), top)
        elif t == A_LUM:
            fx.lum += max(0, amount(a))
        elif t == A_SPEND_LUM:
            fx.cost += max(0, amount(a))
        elif t == A_SKILL_XP or t == 50:
            fx.skill += 1
        elif t == A_SKILL_POINTS or t == A_CREDITS:
            fx.credits += max(1, amount(a))
        elif t == A_TITLE:
            fx.titles += 1
        elif t == A_GIVE:
            item = a.get("weenie_Class_Id") or 0
            if item:
                fx.gives.append((item, max(1, a.get("stack_Size") or 1)))
        elif t == A_TAKE:
            item = a.get("weenie_Class_Id") or 0
            if item:
                n = a.get("stack_Size") or 1
                fx.takes.append((item, 1 if n < 1 else n))
        elif t in (A_STAMP, A_STAMP_FELLOW, A_INCREMENT):
            fx.stamps.add(flag(a.get("message")))
        elif t == A_SET_SOLVES:
            if (a.get("amount") or 0) > 0:
                fx.stamps.add(flag(a.get("message")))
            else:
                fx.starts.add(flag(a.get("message")))
        elif t == A_SET_BITS:
            fx.bits.append((flag(a.get("message")), a.get("amount") or 0))
        elif t in (A_ERASE, A_DECREMENT):
            fx.erases.add(flag(a.get("message")))
        elif t == A_TELEPORT:
            if a.get("obj_Cell_Id"):
                fx.tele = (a["obj_Cell_Id"], a.get("origin_X") or 0, a.get("origin_Y") or 0, a.get("origin_Z") or 0)
        elif t == A_CONTRACT:
            fx.contract = a.get("stat")
        elif t in (A_TELL, A_DIRECT, 8, 13, 17):
            # what ends up as a line of chat: Tell, DirectBroadcast, Say, TextDirect, LocalBroadcast. A PopUp (68)
            # opens a box on the screen and never passes through chat, so it is no use to a plugin that reads chat.
            if isinstance(a.get("message"), str) and a["message"].strip():
                fx.says.append((t == A_TELL, a["message"]))
    return fx


def needs(conds, fx):
    """What the character must have for this to happen: [("flag", name) | ("count", name, n) |
    ("bits", name, bits) | ("item", wcid, n)], and the level range. conds = what the script tested."""
    out, lo, hi = [], 0, 0
    owned = set()
    for c in conds:
        k = c[0]
        if k in ("quest", "fquest") and c[2] is True:
            out.append(("flag", c[1]))
        elif k == "solves" and c[4] is True and (c[2] or 0) >= 1:
            out.append(("count", c[1], c[2]))
        elif k == "bits" and c[3] is True and c[2]:
            out.append(("bits", c[1], c[2]))
        elif k == "owns" and c[3] is True and c[1]:
            out.append(("item", c[1], c[2]))
            owned.add(c[1])
        elif k == "int" and c[1] == I_LEVEL and c[4] is True:
            if c[2] is not None and c[2] > 1:
                lo = max(lo, c[2])
            if c[3] is not None and 0 < c[3] < 900:
                hi = c[3] if hi == 0 else min(hi, c[3])
    for item, n in fx.takes:
        if item not in owned:
            out.append(("item", item, n))
            owned.add(item)
    seen, uniq = set(), []
    for r in out:
        if r[:2] not in seen:
            seen.add(r[:2])
            uniq.append(r)
    return uniq, lo, hi


# ---------------------------------------------------------------------------------------------
# putting quests together
# ---------------------------------------------------------------------------------------------

SOCIETY = {287: "Celestial Hand", 288: "Eldrytch Web", 289: "Radiant Blood"}
MEMBER_FLAG = {"Celestial Hand": "celestialhandmember", "Eldrytch Web": "eldrytchwebmember", "Radiant Blood": "radiantbloodmember"}
RANKS = ((1, "an Initiate"), (101, "an Adept"), (301, "a Knight"), (601, "a Lord"), (1001, "a Master"))
PYREAL = 273
MAX_STEPS = 14
MAX_DEPTH = 6
PICKUP_STEPS = 4         # a thing with a timer of its own gets a quest of its own if this many steps get to it
TIE_MAX = 8              # a thing more quests than this pass by or hand out is nobody's own: its flag is not tied to them
JUNK = re.compile(r"(?i)(\bgen$|generator|event ?watcher|coordinator|controller|spawner|stop ?gap|\btest|invisible|watcher$"
                  r"|^human$|^something$|placeholder|\bbooter\b|hooker|\bdummy\b)")


class Step(object):
    __slots__ = ("kind", "count", "item", "text", "say", "objs", "flag")

    def __init__(self, kind, text, objs=(), count=0, item=0, say="", flag=""):
        self.kind, self.text, self.objs, self.count, self.item, self.say = kind, text, list(objs), count, item, say
        self.flag = flag         # a kill step: the quest flag the kills are counted on

    def key(self):
        return (self.kind, self.text, self.count, self.item)


class Ctx(object):
    """One quest being worked out."""

    def __init__(self):
        self.steps = []
        self.flags = set()       # flags an earlier step already sets
        self.items = set()       # items an earlier step already gets
        self.path = set()        # what is being worked out right now, against going in circles
        self.depth = 0
        self.lo = self.hi = 0
        self.root = None
        self.title = ""          # the name on a contract an NPC hands out on the way
        self.killed = set()      # kill counters already listed
        self.cut = False         # the chain was longer than this tool follows
        self.holes = 0           # steps with no place or no known way


def signatures(says):
    """Pieces of what the NPC or object says when this happens, one per line it says, in order.
    says = [(told, text)]: told = it is said to you alone ("X tells you, ..."), which the plugin then asks for:
    such a piece starts with @. A piece is the longest stretch of a line with no name filled in by the server,
    cut to 32 characters; lines with no stretch of 12 are left out."""
    out = []
    for told, text in says:
        best = ""
        for part in re.split(r"%[a-zA-Z]+|[\r\n]+", text):
            part = part.strip()
            if len(part) > len(best):
                best = part
        if len(best) >= 12:
            piece = ("@" if told else "") + best[:32].strip()
            if piece not in out:
                out.append(piece)
    return out


def signature(says):
    """The first of them, or ""."""
    got = signatures(says)
    return got[0] if got else ""


def join_names(names, limit=3):
    seen, out = set(), []
    for n in names:
        if n and n not in seen:
            seen.add(n)
            out.append(n)
    if len(out) > limit:
        return ", ".join(out[:limit]) + " or others"
    if len(out) > 1:
        return ", ".join(out[:-1]) + " or " + out[-1]
    return out[0] if out else "?"


def thousands(n):
    return "{:,}".format(int(n))


FLAG_WORD = re.compile(r"[A-Z]+(?![a-z])|[A-Z]?[a-z]+")
PLAIN_WORDS = frozenset("chest quest pickup pickedup picked pick up timer wait taken acquired obtained collected opened "
                        "the of a an for in at to from has have player you".split())
WHERE = re.compile(r" (?:in|at|from) (?:the )?([A-Z][A-Za-z' -]+?)\.?$")


def told_apart(thing, row):
    """What a quest flag says about its thing that the thing's own name doesn't: for things of one name.
    The description's place first ("Used Chorizite Chest in Fear Factory" gives "Fear Factory"), then the words
    of the flag's name ("ChestQuestLockedMidHoltburgRuin" gives "Locked Mid Holtburg Ruin"). "" if nothing."""
    m = WHERE.search(str(row.get("message") or "").strip())
    if m and m.group(1).lower() not in thing.lower():
        return m.group(1).strip()
    have = set(re.findall(r"[a-z]+", thing.lower()))
    words = [w for w in FLAG_WORD.findall(str(row.get("name") or "")) if w.lower() not in have and w.lower() not in PLAIN_WORDS]
    if len(words) == 1 and words[0].islower() and len(words[0]) > 12:
        return ""                                          # a name written as one lower-case run: no telling its words
    return " ".join(words)


# ---------------------------------------------------------------------------------------------
# quests written down by hand
# ---------------------------------------------------------------------------------------------

BY_HAND = "quests_by_hand.txt"
P_DESTINATION, P_SUMMON = 2, 12          # kinds of position: where a portal leads, where a summoned portal appears
I_MIN_LEVEL = 86
A_CAST, A_CAST_INSTANT = 14, 19
GATEWAY = 1955                           # what a summon spell puts in the world: a portal that shows as "Gateway"
# The spells that summon a portal, and which of its caster's two linked portals each of them opens
# (2 SpellTableExtendedData, the rows with a PortalSummonType: a folder this tool reads nothing else of).
SUMMONS = {157: D_LINK_ONE, 158: D_LINK_ONE, 1637: D_LINK_ONE, 2028: D_LINK_ONE, 2040: D_LINK_ONE, 2709: D_LINK_ONE,
           3592: D_LINK_ONE, 3764: D_LINK_ONE, 2648: D_LINK_TWO, 2649: D_LINK_TWO, 2650: D_LINK_TWO}
THING = re.compile(r"(\d+)\s+(\S.*)\Z")


class HandError(ValueError):
    """A line of the by-hand file that can't be read, or that the database doesn't bear out."""


class Hand(object):
    """One quest of the by-hand file while its lines are read."""

    def __init__(self, name, line):
        self.name, self.line = name, line
        self.final = ""          # the flag having done it stamps
        self.steps = []
        self.flags = set()       # flags the steps so far stamp
        self.items = set()       # items the steps so far get
        self.lo = 0              # the highest level a portal on the way asks for
        self.inside = None       # the landblock the last portal led into; None = out in the world
        self.led = ""            # that portal's name
        self.killed = 0          # the monster the step just before killed, else 0


def hand_lines(text):
    """The lines of the by-hand file that say something: [(line number, kind of line, fields)].
    A line that starts with # is a comment. Fields are set apart by |."""
    out = []
    for n, raw in enumerate(str(text or "").splitlines(), 1):
        line = raw.strip()
        if not line or line.startswith("#"):
            continue
        parts = [p.strip() for p in line.split("|")]
        out.append((n, parts[0].lower(), parts[1:]))
    return out


def map_text(cell, x, y):
    """Map coordinates the way the plugin writes them: "75.8N 70.2E"."""
    ns = (((cell >> 16) & 0xFF) * 192 + y) / 240.0 - 101.95
    ew = ((cell >> 24) * 192 + x) / 240.0 - 101.95
    return "%.1f%s %.1f%s" % (abs(ns), "N" if ns >= 0 else "S", abs(ew), "E" if ew >= 0 else "W")


class Builder(object):
    def __init__(self, world, leaves):
        self.world = world
        self.W = world.W
        self.leaves = leaves
        self.fx = [effects(l) for l in leaves]
        self.live = [self.reachable(l) for l in leaves]
        # A script often gets to the same reward along many branches ("is task 1 on its timer? in progress?
        # not begun?" and then on to task 2 either way). What all those branches have in common is what the
        # reward really needs; the rest is the state of other things and is left out.
        self.group = {}                      # (owner, trigger, item, what it does) -> leaves
        for i, l in enumerate(leaves):
            if self.live[i]:
                self.group.setdefault((l.owner, l.cat, l.item, self.does(i)), []).append(i)
        self.ess = [()] * len(leaves)
        for key, members in self.group.items():
            common = set(leaves[members[0]].conds)
            for i in members[1:]:
                common &= set(leaves[i].conds)
            # the shortest way stands for the group
            first = min(members, key=lambda i: (len(leaves[i].conds), i))
            kept = tuple(c for c in leaves[first].conds if c in common)
            if not needs(kept, self.fx[first])[0] and all(needs(leaves[i].conds, self.fx[i])[0] for i in members):
                kept = leaves[first].conds           # two different ways to the reward: take the shortest whole
            for i in members:
                self.ess[i] = kept
        self.first = dict((i, min(m, key=lambda j: (len(leaves[j].conds), j))) for m in self.group.values() for i in m)
        # An NPC often opens every answer with the same greeting. The piece of an answer the plugin waits for
        # should be one the NPC says in this case and in no other: said on every branch to this outcome, and on
        # as few branches to other outcomes as can be.
        heard = defaultdict(set)             # (owner, trigger, item, piece) -> the outcomes it is said on the way to
        for key, members in self.group.items():
            for i in members:
                for piece in signatures(self.fx[i].says):
                    heard[key[:3] + (piece,)].add(key[3])
        self.say = {}
        for key, members in self.group.items():
            mine = signatures(self.fx[self.first[members[0]]].says)
            for i in members:
                theirs = set(signatures(self.fx[i].says))
                mine = [p for p in mine if p in theirs]
            if not mine:
                mine = signatures(self.fx[self.first[members[0]]].says)
            best = ""
            if mine:
                best = min(mine, key=lambda p: (len(heard[key[:3] + (p,)]), mine.index(p)))
            for i in members:
                self.say[i] = best
        self.asked = defaultdict(set)        # an NPC's or thing's name -> the flags any of its scripts ask about
        for i, l in enumerate(leaves):
            if self.live[i]:
                self.asked[self.W[l.owner]["name"]].update(c[1] for c in l.conds if c[0] in ("quest", "update", "fquest", "fupdate"))
        self.setters = defaultdict(list)     # flag -> leaves that stamp it
        self.starters = defaultdict(list)    # flag -> leaves that set its counter to zero
        self.bitters = defaultdict(list)     # flag -> leaves that set bits on it
        self.givers = defaultdict(list)      # item -> leaves that hand it out
        self.props = defaultdict(list)       # flag -> things stamped by picking up, opening or walking through
        self.kills = defaultdict(list)       # flag -> creatures that count toward it
        self.keys = defaultdict(list)        # lock code -> key items
        for i, l in enumerate(leaves):
            if not self.live[i]:
                continue
            fx = self.fx[i]
            for f in fx.stamps:
                self.setters[f].append(i)
            for f in fx.starts:
                self.starters[f].append(i)
            for f, b in fx.bits:
                self.bitters[f].append(i)
            for item, n in fx.gives:
                if not (l.cat in (C_GIVE, C_REFUSE) and item == l.item):
                    self.givers[item].append(i)
        for w in self.W.values():
            q = w["strs"].get(S_QUEST)
            if q and w["type"] != T_CREATURE:
                self.props[flag(q)].append(w["wcid"])
            for k in (S_KILL, S_KILL2, S_KILL3):
                if w["strs"].get(k) and w["type"] == T_CREATURE:
                    self.kills[flag(w["strs"][k])].append(w["wcid"])
            code = w["strs"].get(S_KEY)
            if code:
                self.keys[str(code).lower()].append(w["wcid"])
        self.common = set()                  # flags of things too many quests pass by or hand out (see spread)
        self.stats = defaultdict(int)
        self._base = {}
        self._score = {}
        self.missing_items = defaultdict(int)
        self.missing_flags = defaultdict(int)
        self.summoned = set()                # (portal, monster): the portals by_hand gave a place, and whose death it is

    # --- small helpers -----------------------------------------------------------------------

    def does(self, i):
        """What a script run hands out and changes, as one comparable value."""
        fx = self.fx[i]
        return (fx.xp, fx.pxp, fx.lum, fx.cost, fx.skill, fx.credits, fx.titles, tuple(fx.gives), tuple(fx.takes),
                tuple(sorted(fx.stamps)), tuple(sorted(fx.starts)), tuple(fx.bits), tuple(sorted(fx.erases)), fx.tele)

    def reachable(self, leaf):
        for c in leaf.conds:
            if c[0] == "event":
                if c[2] and not self.world.can_be_on(c[1]):
                    return False
                if not c[2] and not self.world.can_be_off(c[1]):
                    return False
        return True

    def placed(self, wcid):
        return bool(self.world.place.get(wcid)) or bool(self.world.wild.get(wcid))

    def is_npc(self, w):
        return w["type"] in (T_CREATURE, T_VENDOR) and w["bools"].get(B_ATTACKABLE) is not True

    def twins(self, leaf):
        """The same script on every weenie that carries the same name (the same NPC in four towns)."""
        owner = self.W[leaf.owner]
        return self._twins.get((owner["name"], leaf.cat, leaf.item), [leaf.owner])

    def score(self, i, root_name):
        got = self._score.get((i, root_name))
        if got is None:
            got = self._score[(i, root_name)] = self.score_now(i, root_name)
        return got

    def score_now(self, i, root_name):
        l = self.leaves[i]
        w = self.W[l.owner]
        s = 0 if self.placed(l.owner) else 50
        if w["name"] != root_name:
            s += 20 if self.is_npc(w) else 10
        if l.cat in (C_SIGNAL, C_TALK):
            s += 5                                         # set off by another script or by something you say
        reqs, lo, hi = needs(self.ess[i], self.fx[i])
        if l.cat in (C_GIVE, C_REFUSE):
            s += 1 if self.base(l.item) else 30            # a swap for something that itself only comes from a swap
        return (s + len(reqs), i)

    def base(self, item):
        """Does the item come out of the world itself: the ground, a chest, a monster or a shop?"""
        got = self._base.get(item)
        if got is None:
            w = self.world
            got = self._base[item] = bool(
                self.placed(item) or any(self.placed(o) for o in w.held.get(item, ()))
                or any(self.placed(o) for o in w.drops.get(item, ())) or any(self.placed(o) for o in w.sold.get(item, ())))
        return got

    # --- steps -------------------------------------------------------------------------------

    def step_at(self, leaf, fx, ctx, role, want=0):
        """The step that sets this script run off: talk, give, use, kill, walk through."""
        w = self.W[leaf.owner]
        name = w["name"] or "?"
        objs = [o for o in self.twins(leaf) if self.placed(o)] or [leaf.owner]
        say = self.say.get(leaf.n, "")
        tail = ""
        if want:
            tail = " for %s" % self.world.name(want)
        elif role == "start":
            tail = " to start"
        if leaf.cat == C_GIVE:
            return Step("G", "Give %s to %s%s" % (self.world.name(leaf.item), name, tail), objs, 0, leaf.item, say)
        if leaf.cat == C_REFUSE:
            if any(item == leaf.item for item, n in fx.takes):
                return Step("G", "Give %s to %s%s" % (self.world.name(leaf.item), name, tail), objs, 0, leaf.item, say)
            return Step("G", "Show %s to %s%s (hand it over, you keep it)" % (self.world.name(leaf.item), name, tail),
                        objs, 0, leaf.item, say)
        if leaf.cat == C_DEATH:
            return Step("D", "Kill %s%s" % (name, tail), objs, 0, 0, say)
        if leaf.cat == C_PORTAL:
            return Step("E", "Go through %s%s" % (name, tail), objs, 0, 0, say)
        if leaf.cat == C_PICKUP:
            return Step("P", "Pick up %s%s" % (name, tail), objs, 0, leaf.owner, say)
        if leaf.cat == C_WIELD:
            return Step("N", "Hold %s in your hand%s" % (name, tail), (), 0, leaf.owner, say)
        if leaf.cat == C_TALK:
            return Step("T", "Talk to %s%s (it answers something you say to it)" % (name, tail), objs, 0, 0, say)
        if self.is_npc(w) and not w["bools"].get(B_LOOKS_LIKE_OBJECT):
            return Step("T", "Talk to %s%s" % (name, tail), objs, 0, 0, say)
        return Step("U", "Use %s%s" % (name, tail), objs, 0, 0, say)

    def add(self, ctx, step):
        if not any(self.placed(o) for o in step.objs) and step.kind not in "MN":
            ctx.holes += 1
        if ctx.steps:
            last = ctx.steps[-1]
            if step.kind in "TU" and last.kind == step.kind and last.objs == step.objs:
                # two talks in a row with the same NPC (or uses of the same thing): one visit, keep at it until
                # it has said its piece
                last.text = step.text
                last.say = step.say or last.say
                return
            if step.key() == last.key():
                for o in step.objs:                        # the same thing under another class id
                    if o not in last.objs:
                        last.objs.append(o)
                return
        ctx.steps.append(step)

    def do_leaf(self, i, ctx, role, want=0):
        leaf, fx = self.leaves[i], self.fx[i]
        if len(ctx.steps) >= MAX_STEPS or ctx.depth >= MAX_DEPTH:
            ctx.cut = True
            return
        ctx.path.add(("leaf", i))
        ctx.depth += 1
        reqs, lo, hi = needs(self.ess[i], fx)
        if role == "final":
            ctx.lo, ctx.hi = lo, (hi if hi >= lo else 0)   # the level the reward itself asks for
        for item, n in fx.gives:
            if self.contract(item) and not ctx.title:
                ctx.title = self.contract(item)
        asked = set(r[1] for r in reqs if r[0] == "flag")
        for r in reqs:
            if r[0] in ("flag", "count") and self.kills.get(r[1]):
                # "has at least one kill" plus "the counter is full" is the usual way to ask for a finished task
                n = r[2] if r[0] == "count" else 0
                if r[1] in asked and (n or 0) <= 1:
                    n = 0
                self.do_count(r[1], n, ctx, self.W[leaf.owner]["name"])
            elif r[0] == "flag":
                self.do_flag(r[1], ctx, self.W[leaf.owner]["name"])
            elif r[0] == "count":
                self.do_count(r[1], r[2], ctx, self.W[leaf.owner]["name"])
            elif r[0] == "bits":
                self.do_bits(r[1], ctx, self.W[leaf.owner]["name"])
            elif r[0] == "item":
                self.do_item(r[1], r[2], ctx, self.W[leaf.owner]["name"])
        if leaf.cat in (C_GIVE, C_REFUSE) and leaf.item:
            self.do_item(leaf.item, 1, ctx, self.W[leaf.owner]["name"])
        if leaf.cat == C_WIELD:
            self.do_item(leaf.owner, 1, ctx, self.W[leaf.owner]["name"])
        ctx.depth -= 1
        ctx.path.discard(("leaf", i))
        self.add(ctx, self.step_at(leaf, fx, ctx, role, want))
        ctx.flags |= fx.stamps | fx.starts | set(f for f, b in fx.bits)
        for item, n in fx.gives:
            ctx.items.add(item)

    def drop_repeat(self, ctx, before, i):
        """Some NPCs hand out a list of rewards one visit at a time ("have you had the sword? then the bow").
        To the script each is a quest that needs the one before. If getting the one before means nothing but
        one more visit to the same NPC, that visit is not listed."""
        if len(ctx.steps) != before + 1 or ctx.root is None or not self.rewarding(i):
            return
        l, r = self.leaves[i], self.leaves[ctx.root]
        if (self.W[l.owner]["name"], l.cat, l.item) == (self.W[r.owner]["name"], r.cat, r.item):
            ctx.steps.pop()

    def pick(self, cands, ctx, root_name):
        cands = set(self.first[i] for i in cands if self.live[i])
        cands = [i for i in cands if ("leaf", i) not in ctx.path]
        if not cands:
            return None
        return min(cands, key=lambda i: self.score(i, root_name))

    def do_flag(self, f, ctx, root_name):
        if f in ctx.flags or ("flag", f) in ctx.path:
            return
        if len(ctx.steps) >= MAX_STEPS or ctx.depth >= MAX_DEPTH:
            ctx.cut = True
            return
        ctx.path.add(("flag", f))
        if self.kills.get(f):
            self.do_count(f, 0, ctx, root_name)
        else:
            i = self.pick(self.setters.get(f, ()), ctx, root_name)
            props = [o for o in self.props.get(f, ()) if self.placed(o) or self.world.held.get(o) or self.world.drops.get(o)]
            if i is not None and not (props and self.score(i, root_name)[0] >= 50):
                before = len(ctx.steps)
                self.do_leaf(i, ctx, "mid")
                self.drop_repeat(ctx, before, i)
            elif props:
                self.do_prop(f, props, ctx, root_name)
            elif i is not None:
                self.do_leaf(i, ctx, "mid")
            else:
                q = self.world.Q.get(f)
                hint = (q.get("message") or "").strip() if q else ""
                ctx.holes += 1
                self.stats["flags nothing sets"] += 1
                self.missing_flags[f] += 1
                ctx.steps.append(Step("N", "Do first: %s (the data doesn't say what sets this)" % (hint or f)))
        ctx.path.discard(("flag", f))
        ctx.flags.add(f)

    def do_prop(self, f, props, ctx, root_name):
        """A flag you get by picking a thing up, opening a chest or walking through a portal."""
        w = self.W[props[0]]
        names = join_names(self.W[o]["name"] for o in props)
        if w["type"] == T_PORTAL:
            self.add(ctx, Step("E", "Go through %s" % names, props))
        elif w["type"] in (T_CHEST, T_CONTAINER):
            self.do_lock(w, ctx, root_name)
            self.add(ctx, Step("C", "Open %s" % names, props))
        elif any(self.placed(o) for o in props):
            self.add(ctx, Step("P", "Pick up %s" % names, props, 0, props[0]))
        else:
            self.do_item(props[0], 1, ctx, root_name)

    def do_bits(self, f, ctx, root_name):
        if f in ctx.flags or ("flag", f) in ctx.path:
            return
        ctx.path.add(("flag", f))
        i = self.pick(self.bitters.get(f, ()) or self.setters.get(f, ()), ctx, root_name)
        if i is not None:
            self.do_leaf(i, ctx, "mid")
        else:
            ctx.holes += 1
            ctx.steps.append(Step("N", "Do first: %s (the data doesn't say what sets this)" % f))
        ctx.path.discard(("flag", f))
        ctx.flags.add(f)

    def do_count(self, f, n, ctx, root_name):
        if f in ctx.flags and not self.kills.get(f):
            return
        q = self.world.Q.get(f)
        top = (q.get("max_Solves") or 0) if q else 0
        if not n or n > 100000:
            n = top if top > 0 else 1
        creatures = [o for o in self.kills.get(f, ())]
        if creatures:
            if ("kill", f) in ctx.path or f in ctx.killed:
                return
            ctx.killed.add(f)
            ctx.path.add(("kill", f))
            if f not in ctx.flags:
                i = self.pick(self.starters.get(f, ()) or self.setters.get(f, ()), ctx, root_name)
                if i is not None:
                    self.do_leaf(i, ctx, "start")
            placed = [o for o in creatures if self.placed(o)] or creatures
            names = join_names(self.W[o]["name"] for o in sorted(placed, key=lambda o: -self.spawns(o)))
            self.add(ctx, Step("K", "Kill %d %s" % (n, names), placed, n, flag=f))
            ctx.path.discard(("kill", f))
            ctx.flags.add(f)
            return
        i = self.pick(self.setters.get(f, ()), ctx, root_name)
        if i is None:
            ctx.holes += 1
            hint = (q.get("message") or "").strip() if q else ""
            ctx.steps.append(Step("N", "Do first, %d times: %s (the data doesn't say what counts)" % (n, hint or f)))
        else:
            before = len(ctx.steps)
            ctx.path.add(("flag", f))
            self.do_leaf(i, ctx, "mid")
            ctx.path.discard(("flag", f))
            if n > 1 and len(ctx.steps) > before:
                last = ctx.steps[-1]
                last.text += ", %d times" % n
                last.count = n if last.kind in "LPCB" else last.count
        ctx.flags.add(f)

    def spawns(self, wcid):
        return sum(s[4] for s in self.world.place.get(wcid, {}).values()) + sum(s[2] for s in self.world.wild.get(wcid, {}).values())

    def do_lock(self, w, ctx, root_name):
        code = w["strs"].get(S_LOCK)
        if not code or not w["bools"].get(B_LOCKED):
            return
        keys = [k for k in self.keys.get(str(code).lower(), ()) if k not in ctx.items]
        if not keys:
            return
        keys.sort(key=lambda k: (0 if self.sourced(k) else 1, k))
        self.do_item(keys[0], 1, ctx, root_name)

    def sourced(self, item):
        w = self.world
        return bool(self.placed(item) or w.held.get(item) or w.drops.get(item) or self.givers.get(item)
                    or w.sold.get(item) or w.made.get(item))

    def do_item(self, item, n, ctx, root_name):
        if item in ctx.items or ("item", item) in ctx.path:
            return
        if len(ctx.steps) >= MAX_STEPS or ctx.depth >= MAX_DEPTH:
            ctx.cut = True
            return
        world = self.world
        name = world.name(item)
        n = max(1, n or 1)
        many = " (%d of them)" % n if n > 1 else ""
        ctx.items.add(item)
        if item == PYREAL:
            ctx.steps.append(Step("N", "Have %s pyreals with you" % thousands(n), (), n, item))
            return
        ctx.path.add(("item", item))
        ctx.depth += 1
        try:
            shops = sorted(o for o in world.sold.get(item, ()) if self.placed(o))
            if len(shops) >= 3:
                # on sale all over: buying it is how anyone gets it, whatever else happens to hold one
                self.add(ctx, Step("B", "Buy %s from %s%s" % (name, join_names(self.W[o]["name"] for o in shops), many),
                                   shops, n, item))
                return
            if self.placed(item):
                self.add(ctx, Step("P", "Pick up %s%s" % (name, many), [item], n, item))
                return
            boxes = [o for o in world.held.get(item, ()) if self.placed(o)]
            if boxes:
                boxes.sort(key=lambda o: (self.W[o]["type"] not in (T_CHEST, T_CONTAINER), o))
                box = self.W[boxes[0]]
                self.do_lock(box, ctx, root_name)
                self.add(ctx, Step("C", "Open %s for %s%s" % (join_names(self.W[o]["name"] for o in boxes), name, many),
                                   boxes, n, item))
                return
            drops = [(c, o) for o, c in world.drops.get(item, {}).items() if self.placed(o)]
            if not drops and not self.givers.get(item) and not world.sold.get(item):
                drops = [(c, o) for o, c in world.drops.get(item, {}).items()]
            if drops:
                drops.sort(key=lambda d: (-d[0], -self.spawns(d[1]), d[1]))
                best = drops[0][0]
                keep = [o for c, o in drops if c >= best / 4.0][:8]
                odds = "" if best >= 0.5 else " (drops about 1 in %d)" % max(2, int(round(1.0 / best)))
                self.add(ctx, Step("L", "Loot %s from %s%s%s" % (name, join_names(self.W[o]["name"] for o in keep), many, odds),
                                   keep, n, item))
                return
            i = self.pick(self.givers.get(item, ()), ctx, root_name)
            if i is not None and self.score(i, root_name)[0] < 50:
                self.do_leaf(i, ctx, "mid", item)
                return
            for src, tgt in world.made.get(item, ()):
                if src == item or tgt == item or ("item", src) in ctx.path or ("item", tgt) in ctx.path:
                    continue
                if not (self.sourced(src) and self.sourced(tgt)):
                    continue
                self.do_item(src, 1, ctx, root_name)
                self.do_item(tgt, 1, ctx, root_name)
                ctx.steps.append(Step("M", "Make %s: use %s on %s" % (name, world.name(src), world.name(tgt)), (), n, item))
                return
            if shops:
                self.add(ctx, Step("B", "Buy %s from %s%s" % (name, join_names(self.W[o]["name"] for o in shops), many),
                                   shops, n, item))
                return
            if i is not None:
                self.do_leaf(i, ctx, "mid", item)
                return
            ctx.holes += 1
            self.stats["items from nowhere"] += 1
            self.missing_items[item] += 1
            ctx.steps.append(Step("N", "Have %s%s (the data doesn't say where it comes from)" % (name, many), (), n, item))
        finally:
            ctx.depth -= 1
            ctx.path.discard(("item", item))

    # --- quests ------------------------------------------------------------------------------

    def contract(self, item):
        """The quest name on a contract (the entry the game's own quest panel shows), or ""."""
        w = self.W.get(item)
        if w is None or not w["ints"].get(I_CONTRACT):
            return ""
        name = w["name"] or ""
        return name[13:].strip() if name.lower().startswith("contract for ") else name

    def prizes(self, i):
        """The items a script run hands out as a reward: not the thing you just showed it, not a contract."""
        l, fx = self.leaves[i], self.fx[i]
        return [(item, n) for item, n in fx.gives
                if not (l.cat in (C_GIVE, C_REFUSE) and item == l.item) and not self.contract(item)]

    def rewarding(self, i):
        fx = self.fx[i]
        if fx.xp > 0 or fx.pxp or fx.lum > 0 or fx.skill or fx.credits or fx.titles:
            return True
        return bool(self.prizes(i))

    def sig(self, i):
        l = self.leaves[i]
        return (self.W[l.owner]["name"], l.cat, l.item, self.ess[i], self.does(i))

    def twins(self, leaf):
        return self._twins.get(self.sig(leaf.n), [leaf.owner])

    def marks(self, leaf, fx):
        """The quest flags this reward stamps and its script asks about before handing it out: the quest's own
        "done" marks. Their timers are what decides when it can be had again."""
        tested = set(c[1] for i in self.group[(leaf.owner, leaf.cat, leaf.item, self.does(leaf.n))]
                     for c in self.leaves[i].conds if c[0] in ("quest", "update", "fquest", "fupdate"))
        return [f for f in sorted(fx.stamps) if f in tested and self.world.Q.get(f) is not None]

    def gates(self, leaf, fx):
        """For the quest tracker: the flags that say when this reward was last had.
        marks(), and the flags this reward stamps that the same NPC asks about anywhere in its scripts: a kill
        task's wait is asked about when the task is handed out, not when it is handed in, so marks() alone
        misses it. Any flag with a wait that this reward stamps, whoever asks about it: "Completed Defense of
        Zaikhal" is stamped by the NPC who gives the reward and asked about by nobody the data shows. And the
        own flag of an item the reward hands out: the server stamps it when the item lands in the pack, and
        while it runs the item can't be had again."""
        asked = self.asked[self.W[leaf.owner]["name"]]
        return sorted(set(f for f in fx.stamps if self.world.Q.get(f) is not None
                          and (f in asked or (self.world.Q[f].get("min_Delta") or 0) > 0)) | self.prize_flags(leaf))

    def prize_flags(self, leaf):
        """The own flags, with a wait, of the items a reward hands out."""
        out = set()
        for item, n in self.prizes(leaf.n):
            f = self.own_flag(item)
            if f and (self.world.Q[f].get("min_Delta") or 0) > 0:
                out.add(f)
        return out

    def own_flag(self, wcid):
        """The quest flag a thing carries itself (stamped by picking it up, opening it, walking through it), or ""."""
        w = self.W.get(wcid)
        if w is None or w["type"] == T_CREATURE:
            return ""
        f = flag(w["strs"].get(S_QUEST))
        return f if f and f in self.world.Q else ""

    def repeat(self, leaf, fx):
        """Seconds until the reward can be had again: 0 = any time, -1 = once."""
        rep = 0
        for f in self.marks(leaf, fx):
            q = self.world.Q[f]
            if (q.get("max_Solves") or 0) == 1:
                return -1
            rep = max(rep, q.get("min_Delta") or 0)
        return rep

    def build(self, hand=""):
        """Every quest. hand = the text of the by-hand file ("" = none)."""
        self._twins = defaultdict(list)
        for i, l in enumerate(self.leaves):
            if self.live[i]:
                owners = self._twins[self.sig(i)]
                if l.owner not in owners:
                    owners.append(l.owner)
        merged = {}
        order = []
        for i, l in enumerate(self.leaves):
            if not self.live[i] or self.first[i] != i or not self.rewarding(i):
                continue
            if l.cat not in (C_USE, C_GIVE, C_REFUSE, C_DEATH, C_PORTAL, C_PICKUP, C_ACTIVATION):
                continue
            w = self.W[l.owner]
            if not w["name"] or JUNK.search(w["name"]):
                self.stats["skipped: test and helper objects"] += 1
                continue
            if l.cat == C_DEATH and w["bools"].get(B_ATTACKABLE) is False:
                continue
            ctx = Ctx()
            ctx.root = i
            self.standing(i, ctx)
            self.begin(i, ctx)
            self.do_leaf(i, ctx, "final")
            self.wording(ctx)
            if not ctx.steps:
                continue
            last = ctx.steps[-1]
            if not any(self.placed(o) for o in last.objs):
                self.stats["skipped: not standing in the world"] += 1
                continue
            key = (w["name"], l.cat, l.item, tuple(s.key() for s in ctx.steps))
            q = merged.get(key)
            if q is None:
                q = merged[key] = {"leaves": [], "steps": ctx.steps, "lo": ctx.lo, "hi": ctx.hi, "cut": ctx.cut,
                                   "holes": ctx.holes, "owner": w["name"], "cat": l.cat, "item": l.item,
                                   "title": ctx.title}
                order.append(key)
            else:
                for a, b in zip(q["steps"], ctx.steps):
                    for o in b.objs:
                        if o not in a.objs:
                            a.objs.append(o)
                    if not a.say:
                        a.say = b.say
                q["lo"] = min(q["lo"], ctx.lo)
                q["hi"] = 0 if (q["hi"] == 0 or ctx.hi == 0) else max(q["hi"], ctx.hi)
            q["leaves"].append(i)
        quests = []
        best = {}
        for key in order:
            q = merged[key]
            self.finish(q)
            # Scripts that hand the same reward for any of many combinations (three of nine hearts, any
            # order) come out as dozens of quests that read alike. The shortest stands for all of them.
            same = (q["owner"], q["cat"], q["item"], q["reward"], q["lo"], q["hi"], q["name"])
            old = best.get(same)
            if old is None:
                best[same] = q
                q["tied"] = set(q["leaves"])         # every way this quest stands for, the folded ones too (see xp)
                quests.append(q)
            else:
                self.stats["variants folded into a shorter one"] += 1
                old["tied"] |= set(q["leaves"])
                marks, gates, prize = old["marks"] | q["marks"], old["gates"] & q["gates"], old["prize"] | q["prize"]
                if (len(q["steps"]), q["holes"]) < (len(old["steps"]), old["holes"]):
                    for k in ("steps", "cut", "holes", "leaves", "search", "repeat", "kind"):
                        old[k] = q[k]
                old["marks"], old["gates"], old["prize"] = marks, gates, prize
        self.rename(quests)
        self.spread(quests)
        self.waits(quests)
        quests.extend(self.pickups(quests))
        quests.extend(self.by_hand(hand, quests))
        return quests

    def xp(self, quests):
        """The picks of experience (see the top of this file): [{"tier", "timer", "give", "items", "names", "flags",
        "label", "top", "branches": [{"award", "need", "lo", "hi", "open", "stamp", "held", "timers", "quests"}]}].
        quests = the quests made so far; a branch names the ones that were made from its ways."""
        W, Q = self.W, self.world.Q
        tied = defaultdict(list)                 # a way's stand-in -> the quests it went into
        for q in quests:
            for i in sorted(q.get("tied", ())):
                tied[i].append(q)
        societies = set(f for f in MEMBER_FLAG.values() if f in Q)
        waits = lambda f: (Q[f].get("min_Delta") or 0) > 0
        single = lambda f: (Q[f].get("max_Solves") or 0) == 1

        raw = {}                                 # (NPC's name, handed over?, the thing) -> what it pays -> the ways there
        for i, l in enumerate(self.leaves):
            if not self.live[i] or l.cat not in (C_USE, C_GIVE, C_REFUSE):
                continue
            awards = set(award_of(a) for a in l.acts if a.get("type") == A_PROP_XP)
            awards = set(a for a in awards if a[0] > 0)
            if not awards:
                continue
            w = W[l.owner]
            if not w["name"] or JUNK.search(w["name"]) or not self.is_npc(w) or not self.placed(l.owner):
                continue
            give = l.cat in (C_GIVE, C_REFUSE)
            unit = raw.setdefault((w["name"], give, l.item if give else 0), defaultdict(list))
            for award in awards:
                unit[award].append(i)

        def branch(award, ways, item):
            # What every way to this award asked and stamped; the rest is the state of other things. Only flags
            # the server has a row for count: /myquests lists no others, so the plugin never sees them.
            common = set(self.leaves[ways[0]].conds)
            always = set(self.fx[ways[0]].stamps)
            los, his = [], []
            for i in ways:
                common &= set(self.leaves[i].conds)
                always &= self.fx[i].stamps
                lo, hi = needs(self.leaves[i].conds, self.fx[i])[1:]
                los.append(lo)
                his.append(hi)
            asked, held, need = set(), set(), 1 if item else 0
            for c in common:
                if c[0] in ("quest", "update") and c[1] in Q:
                    # InqQuest says yes when the flag holds you back (on its wait, or out of solves);
                    # UpdateQuest says yes when it could stamp the flag, which is the other way round
                    back = c[2] if c[0] == "quest" else not c[2]
                    (held if back else asked).add(c[1])
                elif c[0] == "owns" and c[3] is True and item and c[1] == item:
                    need = max(need, c[2] or 1)
            stamped = set(f for f in always if f in Q and (waits(f) or single(f)))
            if stamped & societies:
                asked |= societies               # a character joins one society: a member of any can't join another
            asked -= held
            made = []
            for i in ways:
                for q in tied.get(self.first[i], ()):
                    if not any(q is o for o in made):
                        made.append(q)
            lo, hi = xp_levels(los, his)
            return {"award": award, "need": need, "lo": lo, "hi": hi,
                    "open": tuple(sorted(asked)), "stamp": tuple(sorted(stamped - asked - held)), "held": tuple(sorted(held)),
                    "timers": tuple(sorted(f for f in stamped if waits(f))), "always": set(f for f in always if f in Q), "quests": made}

        def settled(branches):
            # A flag that must be holding you back is the mark of a first time already had where another branch
            # of the same reward asks about it the other way round and stamps it: that is the first time's own
            # branch. Any other such flag is the mark of a quest under way (it was started, a part of it is
            # done) and says nothing about what the reward pays the next time: it is left out.
            firsts = set(f for b in branches for f in b["open"] if f in b["always"])
            return [dict(b, held=tuple(f for f in b["held"] if f in firsts)) for b in branches]

        def face(b):
            # a branch as it looks from outside: all but the ways to it
            return (b["award"], b["need"], b["lo"], b["hi"], b["open"], b["stamp"], b["held"], b["timers"])

        def by_quest(branches):
            # what one NPC pays for being talked to can be several quests' ends: two branches belong together
            # when they have a flag in common
            groups = []
            for b in branches:
                flags = set(b["open"]) | set(b["stamp"]) | set(b["held"])
                mine = {"flags": flags, "branches": [b]}
                for g in [g for g in groups if g["flags"] & flags]:
                    mine["flags"] |= g["flags"]
                    mine["branches"] = g["branches"] + mine["branches"]
                    groups.remove(g)
                groups.append(mine)
            return [g["branches"] for g in groups]

        def joined(parts):
            # the units of one pick as one: a branch they share is one branch, with the quests of each
            branches = {}
            for u in parts:
                for b in u["branches"]:
                    mine = branches.setdefault(face(b), dict(b, quests=[]))
                    for q in b["quests"]:
                        if not any(q is o for o in mine["quests"]):
                            mine["quests"].append(q)
            return {"give": parts[0]["give"], "names": sorted(set(n for u in parts for n in u["names"])),
                    "items": sorted(set(i for u in parts for i in u["items"]), key=lambda i: (self.world.name(i).lower(), i)),
                    "branches": [branches[k] for k in sorted(branches, key=str)]}

        units = []
        for (name, give, item), by_award in sorted(raw.items()):
            branches = [branch(award, ways, item) for award, ways in sorted(by_award.items())]
            for part in ([branches] if give else by_quest(branches)):
                units.append({"give": give, "names": [name], "items": [item] if give else [], "branches": settled(part)})
        sig = lambda u: (u["give"], frozenset(face(b) for b in u["branches"]))
        # the same thing handed to several NPCs (or the same talk had with several) for the same reward on the
        # same flags: one pick. A talk that goes by no flag at all is each NPC's own.
        same = defaultdict(list)
        for n, u in enumerate(units):
            flagged = any(b["open"] or b["stamp"] or b["held"] for b in u["branches"])
            same[(tuple(u["items"]), sig(u), None if (u["give"] or flagged) else n)].append(u)
        wide = [joined(parts) for key, parts in sorted(same.items(), key=lambda kv: str(kv[0]))]
        # several things the same NPCs take for the same reward: one pick
        same = defaultdict(list)
        for n, u in enumerate(wide):
            same[(tuple(u["names"]), sig(u), None if u["give"] else n)].append(u)
        picks = []
        for key, parts in sorted(same.items(), key=lambda kv: str(kv[0])):
            u = joined(parts)
            # the flags that say whether a branch is open: a pick's timer is the longest wait among them
            gates = set(f for b in u["branches"] for f in b["open"] + b["stamp"])
            timer = max([Q[f].get("min_Delta") or 0 for f in gates] or [0])
            once = any(single(f) for f in gates)
            tier = xp_tier([b["award"] for b in u["branches"]], timer, once, u["give"])
            if not tier:
                continue
            for item in u["items"]:
                assert ";" not in self.world.name(item), item
            label = xp_label([self.world.name(i) for i in u["items"]], u["names"])
            found_by = xp_found_by(u["names"], [self.world.name(i) for i in u["items"]], u["branches"])
            picks.append({"tier": tier, "timer": timer, "give": u["give"], "items": u["items"], "names": u["names"],
                          # the timers a star goes on in the tracker: the ones the reward itself starts
                          "flags": sorted(set(f for b in u["branches"] for f in b["timers"])),
                          "label": label, "search": xp_words(found_by, label),
                          "top": max(share_xp(b["award"], XP_TOP - 1) for b in u["branches"]),
                          "branches": sorted(u["branches"], key=lambda b: (-b["award"][0], -b["award"][1], str(face(b))))})
        picks.sort(key=lambda p: ("DWSOF".index(p["tier"]), -p["top"], p["label"]))
        self.stats["picks of experience"] = len(picks)
        self.stats["rewards that are a share of a level, of which the picks are the best"] = len(same)
        return picks

    def waits(self, quests):
        """How long until a quest can be done again, where one timer is common to all its ways.
        repeat() takes the longest wait of any mark of any way to the reward. That is wrong where a way stamps
        a second flag now and then: Monroe's stipend stamps its six-day timer every time and its monthly timer
        only when a new month of four begins, and came out as "again after 27 days". So where a quest's own
        marks (stamped and asked about in the same script) include a gate, a flag every way stamps, the quest
        can be had again as soon as its quickest way can: each way waits for the longest of its own marks (or
        is to be had once only), and the shortest of those is the quest's wait. A way with a timer all to
        itself besides the common one still counts with that timer (five Viridian portals share a 20-second
        recharge, and each has its own day-long wait). Quests with no such common mark keep repeat()'s answer."""
        for q in quests:
            ways = [self.marks(self.leaves[i], self.fx[i]) for i in q["leaves"]]
            if not set(f for w in ways for f in w) & q["gates"]:
                continue
            best = None                     # None = no way looked at yet; -1 = once only
            for w in ways:
                if not w:
                    continue
                rep = 0
                for f in w:
                    row = self.world.Q[f]
                    if (row.get("max_Solves") or 0) == 1:
                        rep = -1
                        break
                    rep = max(rep, row.get("min_Delta") or 0)
                if best is None or best == -1 or (rep != -1 and rep < best):
                    best = rep
            if best is not None and best != q["repeat"]:
                self.stats["quests whose wait is their quickest way's"] += 1
                q["repeat"] = best

    def spread(self, quests):
        """A thing's own flag belongs to the quests that have a step at the thing or get it on the way, and an
        item's also to the quests that hand it out. Unless they are many: each of nine reliquary chests holds
        the item for 153 hand-ins, and the Blank Augmentation Gem is what 85 trades give and 1,644 quests use.
        Such a flag says nothing about any one of them. It is taken off them all (self.common), and the thing
        gets a quest of its own where the data says how to get to it."""
        at, won = defaultdict(set), defaultdict(set)
        for n, q in enumerate(quests):
            for st in q["steps"]:
                for o in list(st.objs) + ([st.item] if st.item else []):
                    f = self.own_flag(o)
                    if f:
                        at[f].add(n)
            for f in q["prize"]:
                won[f].add(n)
        self.common = set(f for f in at if len(at[f]) > TIE_MAX) | set(f for f in won if len(won[f]) > TIE_MAX)
        for q in quests:
            drop = q["prize"] & self.common
            q["marks"] -= drop
            q["gates"] -= drop
            q["prize"] -= drop

    def pickups(self, quests):
        """Timers that belong to no reward: a thing with a quest flag of its own and a wait (an item that can be
        looted or picked up once a day, a chest that opens once a week) that no quest above has a step at, gets
        on the way or hands out. Each becomes a short quest of its own, named after the thing, so that the quest
        tracker can say where to go when the timer has run out and a search for the thing finds it."""
        used = set()
        for q in quests:
            for st in q["steps"]:
                used.update(st.objs)
                if st.item:
                    used.add(st.item)
            for i in q["leaves"]:
                used.update(item for item, n in self.prizes(i))
        out = []
        for f in sorted(self.props):
            row = self.world.Q.get(f)
            if row is None or (row.get("min_Delta") or 0) <= 0:
                continue
            things = sorted(self.props[f])
            if f not in self.common and any(o in used for o in things):
                continue
            props = [o for o in things if self.placed(o) or self.world.held.get(o) or self.world.drops.get(o)]
            if not props:
                self.stats["timers of things with no place on record"] += 1
                continue
            w = self.W[props[0]]
            if not w["name"] or JUNK.search(w["name"]):
                continue
            ctx = Ctx()
            self.do_prop(f, props, ctx, w["name"])
            self.wording(ctx)
            last = ctx.steps[-1] if ctx.steps else None
            if last is None or ctx.cut or len(ctx.steps) > PICKUP_STEPS or not any(self.placed(o) for o in last.objs):
                self.stats["timers of things with no short way on record"] += 1
                continue
            thing = join_names(self.W[o]["name"] for o in props)
            if last.kind == "M" or all(o in props for o in last.objs):
                name = thing
            else:
                name = "%s from %s" % (thing, join_names(self.W[o]["name"] for o in last.objs))
            is_item = w["type"] not in (T_PORTAL, T_CHEST, T_CONTAINER)
            hint = str(row.get("message") or "").strip().lower()
            low = (name + " " + " ".join(s.text for s in ctx.steps)).lower()
            out.append({"leaves": [], "steps": ctx.steps, "lo": 0, "hi": 0, "cut": False, "holes": ctx.holes,
                        "owner": w["name"], "cat": C_PICKUP, "item": props[0], "title": "", "name": name,
                        "reward": thing if is_item else "", "items": [thing] if is_item else [],
                        "repeat": -1 if (row.get("max_Solves") or 0) == 1 else row.get("min_Delta") or 0,
                        "marks": set(), "gates": set(), "prize": set(), "kind": "o", "own": f, "thing": thing,
                        "search": hint if hint and hint not in low and len(hint) < 60 else ""})
            self.stats["timers of things made into a quest of their own"] += 1
        # Names of their own: the quests above keep theirs. Things that come out with the same name (72 Runed
        # Chests) are told apart by what their flags say about them, and numbered where a flag says nothing.
        count = defaultdict(int)
        for q in out:
            count[q["name"]] += 1
        taken = set(q["name"] for q in quests)
        for q in out:
            plain = name = q["name"]
            if count[plain] > 1 or plain in taken:
                apart = told_apart(q["thing"], self.world.Q[q["own"]])
                if apart:
                    name = "%s (%s)" % (plain, apart)
                n = 1
                while name in taken:
                    n += 1
                    name = "%s #%d" % (plain, n)
                q["name"] = name
            taken.add(name)
        return out

    def standing(self, i, ctx):
        """Things a script asks of the character that are not flags or items: society rank, player killer."""
        for c in self.ess[i]:
            if c[0] == "int" and c[-1] is True and c[1] in SOCIETY and (c[2] or 0) > 0:
                rank = [name for floor, name in RANKS if c[2] >= floor][-1]
                ctx.steps.append(Step("N", "Be %s of the %s" % (rank, SOCIETY[c[1]])))
            elif c[0] == "int" and c[-1] is True and c[1] == I_PK and c[2] == 4 and c[3] == 4:
                ctx.steps.append(Step("N", "Be a player killer"))

    def begin(self, i, ctx):
        """A reward that wipes a flag it never asked for: that flag is the usual "you have begun" mark, and
        whoever sets it is where the quest starts (often the one who tells you where to go)."""
        leaf, fx = self.leaves[i], self.fx[i]
        asked = set(r[1] for r in needs(self.ess[i], fx)[0] if r[0] in ("flag", "count", "bits"))
        for f in sorted(fx.erases - asked - fx.stamps):
            if self.kills.get(f):
                continue
            j = self.pick([k for k in self.setters.get(f, ()) if not self.rewarding(k) and self.leaves[k].cat == C_USE
                           and self.is_npc(self.W[self.leaves[k].owner])], ctx, self.W[leaf.owner]["name"])
            if j is None or self.score(j, self.W[leaf.owner]["name"])[0] >= 50:
                continue
            if self.W[self.leaves[j].owner]["name"] == self.W[leaf.owner]["name"]:
                continue                                   # the same NPC begins and ends it: one visit
            ctx.path.add(("flag", f))
            self.do_leaf(j, ctx, "start")
            ctx.path.discard(("flag", f))
            ctx.flags.add(f)
            return

    def wording(self, ctx):
        """A second visit to the same NPC reads "Go back to"."""
        seen = []
        for s in ctx.steps:
            if s.kind == "T" and s.text.startswith("Talk to ") and any(s.objs == o for o in seen):
                s.text = "Go back to " + s.text[8:]
            if s.kind in "TG":
                seen.append(s.objs)

    def finish(self, q):
        """Reward, repeat time, kind, name and search words of one quest."""
        W = self.W
        xp, lum, credits, titles, skill, pxp = [], 0, 0, 0, 0, None
        items, rep = [], 0
        words = set()
        marks, every, prize = set(), None, set()
        for i in q["leaves"]:
            l, fx = self.leaves[i], self.fx[i]
            if fx.xp:
                xp.append(fx.xp)
            lum = max(lum, fx.lum)
            credits = max(credits, fx.credits)
            titles = max(titles, fx.titles)
            skill = max(skill, fx.skill)
            pxp = pxp or fx.pxp
            for item, n in self.prizes(i):
                label = self.world.name(item) + (" x%d" % n if n > 1 else "")
                if label not in items:
                    items.append(label)
            r = self.repeat(l, fx)
            rep = r if r == -1 or rep == -1 else max(rep, r)
            mine = set(self.gates(l, fx))
            marks |= mine
            every = mine if every is None else every & mine
            prize |= self.prize_flags(l) - fx.stamps
            for f in fx.stamps:
                row = self.world.Q.get(f)
                if row and row.get("message"):
                    words.add(str(row["message"]).strip().lower())
        parts = []
        if xp:
            parts.append(("up to " if min(xp) != max(xp) else "") + thousands(max(xp)) + " xp")
        if pxp:
            parts.append("%g%% of a level in xp" % (pxp[0] * 100) + (" (at most %s)" % thousands(pxp[1]) if pxp[1] else ""))
        if lum:
            parts.append(thousands(lum) + " luminance")
        if credits:
            parts.append("%d skill credit%s" % (credits, "" if credits == 1 else "s"))
        if skill:
            parts.append("skill xp")
        if titles:
            parts.append("a title")
        if items:
            parts.append(", ".join(items[:3]) + (" or others" if len(items) > 3 else ""))
        q["reward"] = "; ".join(parts)
        q["items"] = items
        q["repeat"] = rep
        # marks: every flag some way to this reward stamps. gates: the ones every way stamps; while one of those
        # runs the reward can't be had, whichever way is taken. (Monroe's stipend stamps its six-day timer every
        # time and its monthly timer only when a new month of four begins: the monthly one holds nothing back.)
        q["marks"] = marks
        q["gates"] = every or set()
        q["prize"] = prize                   # the marks that are only there because of an item handed out
        steps = q["steps"]
        kills = [s for s in steps if s.kind == "K"]
        last = steps[-1]
        if kills:
            q["kind"] = "k"
        elif last.kind == "G":
            q["kind"] = "g"
        elif last.kind == "T":
            q["kind"] = "t"
        else:
            q["kind"] = "o"
        owner = q["owner"]
        if q["title"]:
            q["name"] = "%s (%s)" % (q["title"], owner)
        elif kills and steps[-1].kind == "T" and len(kills) == 1:
            names = join_names(W[o]["name"] for o in kills[0].objs)
            q["name"] = "%s kill task (%s)" % (names, owner)
        elif last.kind == "G":
            q["name"] = "%s for %s" % (self.world.name(q["item"]), owner)
        elif items:
            q["name"] = "%s: %s" % (owner, items[0])
        elif last.kind == "D":
            q["name"] = "Kill %s" % owner
        else:
            q["name"] = "%s: %s" % (owner, q["reward"] or "task")
        low = (q["name"] + " " + q["reward"] + " " + " ".join(s.text for s in steps)).lower()
        q["search"] = " | ".join(sorted(w for w in words if w and w not in low and len(w) < 60))[:160]

    def rename(self, quests):
        """Quests that ended up with the same name get told apart by level, then by number."""
        by = defaultdict(list)
        for q in quests:
            by[q["name"]].append(q)
        for name, group in by.items():
            if len(group) < 2:
                continue
            levels = set((q["lo"], q["hi"]) for q in group)
            if len(levels) == len(group):
                for q in group:
                    if q["lo"] or q["hi"]:
                        q["name"] = "%s (level %s)" % (name, level_text(q["lo"], q["hi"]))
                continue
            group.sort(key=lambda q: (len(q["steps"]), q["lo"]))
            for n, q in enumerate(group):
                if n:
                    q["name"] = "%s #%d" % (name, n + 1)

    # --- quests written down by hand ---------------------------------------------------------------

    def by_hand(self, text, built, source=BY_HAND):
        """The quests of the by-hand file (see the top of this file, and the file's own top), as quests like
        the others. built = the quests made so far. Every line is held against the database; HandError says
        which line it doesn't bear out. A gateway line gives its portal a place in the world (where its
        monster's death summons it) and a name to show it by; a known line gives a quest that is made
        already one more thing to be found by."""
        W, world = self.W, self.world
        quests, cur = [], [None]
        taken = set(q["name"] for q in built)

        def fail(n, why):
            raise HandError("%s, line %d: %s" % (source, n, why))

        def fields(n, f, counts, form):
            if len(f) not in counts or not all(f):
                fail(n, "this line reads: %s" % form)

        def thing(n, field):
            m = THING.match(field)
            if not m:
                fail(n, "\"%s\" should be a class id and the thing's name, like: 33542 Lanaith" % field)
            wcid, name = int(m.group(1)), m.group(2).strip()
            w = W.get(wcid)
            if w is None:
                fail(n, "the database has no class id %d" % wcid)
            if w["name"] != name:
                fail(n, "class id %d is \"%s\" in the database, not \"%s\"" % (wcid, w["name"], name))
            return wcid, w

        def stands(n, q, wcid, cells=None):
            """The thing has a place, and it is where the portal before it leads."""
            if cells is None:
                cells = [s[0] for s in places_of(world, wcid)]
            if not cells:
                fail(n, "%s stands nowhere in the database" % world.name(wcid))
            if q.inside is not None and not any(c >> 16 == q.inside for c in cells):
                fail(n, "%s doesn't stand where %s leads (landblock %04X)" % (world.name(wcid), q.led, q.inside))

        def asks(n, q, w):
            need = flag(w["strs"].get(S_QUEST_NEEDED))
            if need and need not in q.flags:
                fail(n, "%s asks for the flag %s, which no step before it gives" % (w["name"], need))

        def through(q, w):
            """A step goes through this portal: its level, its own flag, and where the next steps are."""
            q.lo = max(q.lo, w["ints"].get(I_MIN_LEVEL) or 0)
            own = flag(w["strs"].get(S_QUEST))
            if own:
                q.flags.add(own)
            dest = w["pos"].get(P_DESTINATION)
            q.inside = dest[0] >> 16 if dest and not outdoors(dest[0]) else None
            q.led = w["name"]

        def close():
            q, cur[0] = cur[0], None
            if q is None:
                return
            if not q.steps:
                fail(q.line, "the quest %s has no steps" % q.name)
            if not q.final:
                fail(q.line, "the quest %s has no flag line (the flag that having done it stamps)" % q.name)
            if q.final not in q.flags:
                fail(q.line, "no step of %s stamps its flag %s" % (q.name, q.final))
            if q.name in taken:
                fail(q.line, "the table has a quest called %s already" % q.name)
            taken.add(q.name)
            # what it is good for: the portals that ask for its flag
            row = world.Q[q.final]
            doors = sorted(o for o in W if W[o]["type"] == T_PORTAL and flag(W[o]["strs"].get(S_QUEST_NEEDED)) == q.final
                           and self.placed(o))
            if doors:
                reward = "use of the %s portal" % join_names(W[o]["name"] for o in doors)
                spots = [s for o in doors for s in places_of(world, o)]
                if len(spots) == 1 and outdoors(spots[0][0]):
                    reward += " at " + map_text(spots[0][0], spots[0][1], spots[0][2])
            else:
                reward = clean(row.get("message") or "")
            low = (q.name + " " + reward + " " + " ".join(s.text for s in q.steps)).lower()
            words = set(str(world.Q[f].get("message") or "").strip().lower() for f in q.flags if f in world.Q)
            # what write() reads of a quest, and no more: the rest of what the other quests carry is for putting
            # them together, which is done by now
            quests.append({"name": q.name, "kind": "f", "steps": q.steps, "lo": q.lo, "hi": 0, "cut": False, "holes": 0,
                           "reward": reward,
                           "repeat": -1 if (row.get("max_Solves") or 0) == 1 else row.get("min_Delta") or 0,
                           "marks": set([q.final]), "gates": set([q.final]),
                           "search": " | ".join(sorted(w for w in words if w and w not in low and len(w) < 60))[:160]})
            self.stats["quests written down by hand"] += 1

        for n, kind, f in hand_lines(text):
            if kind == "quest":
                close()
                fields(n, f, (1,), "quest | the quest's name")
                cur[0] = Hand(f[0], n)
                continue
            if kind == "known":
                # the name players know a quest by, where the table's own name for it is another: found by both
                close()
                fields(n, f, (2,), "known | the quest's own flag | the name players know the quest by")
                mine = [o for o in built + quests if flag(f[0]) in o["gates"]]
                if not mine:
                    fail(n, "no quest of the table has %s as its own flag" % f[0])
                for o in mine:
                    if f[1].lower() not in (o["name"] + " | " + o["search"]).lower():
                        o["search"] = (o["search"] + " | " if o["search"] else "") + f[1].lower()
                continue
            q = cur[0]
            if q is None:
                fail(n, "a quest line comes first")
            killed, q.killed = q.killed, 0
            if kind == "flag":
                fields(n, f, (1,), "flag | the quest flag that having done it stamps")
                if flag(f[0]) not in world.Q:
                    fail(n, "the database has no quest flag %s" % f[0])
                q.final = flag(f[0])
            elif kind == "talk":
                fields(n, f, (2,), "talk | class id and name of the NPC | the flag talking to it stamps")
                wcid, w = thing(n, f[0])
                runs = [i for i in self.setters.get(flag(f[1]), ()) if self.leaves[i].owner == wcid and self.leaves[i].cat == C_USE]
                if not runs:
                    fail(n, "using %s stamps no flag %s" % (w["name"], f[1]))
                st = self.step_at(self.leaves[min(runs)], self.fx[min(runs)], None, "mid")
                if st.kind != "T":
                    fail(n, "%s is no NPC to talk to" % w["name"])
                stands(n, q, wcid)
                q.steps.append(st)
                q.flags |= self.fx[min(runs)].stamps
            elif kind == "portal":
                fields(n, f, (1, 2), "portal | class id and name of the portal | a note for the step (may be left out)")
                wcid, w = thing(n, f[0])
                if w["type"] != T_PORTAL:
                    fail(n, "%s is no portal" % w["name"])
                stands(n, q, wcid)
                asks(n, q, w)
                q.steps.append(Step("E", "Go through %s%s" % (w["name"], " (%s)" % f[1] if len(f) == 2 else ""), [wcid]))
                through(q, w)
            elif kind == "loot":
                fields(n, f, (2,), "loot | class id and name of the item | class id and name of the monster that drops it")
                item, iw = thing(n, f[0])
                wcid, w = thing(n, f[1])
                chance = world.drops.get(item, {}).get(wcid)
                if not chance:
                    fail(n, "%s doesn't drop %s" % (w["name"], iw["name"]))
                stands(n, q, wcid)
                odds = "" if chance >= 0.5 else " (drops about 1 in %d)" % max(2, int(round(1.0 / chance)))
                q.steps.append(Step("L", "Loot %s from %s%s" % (iw["name"], w["name"], odds), [wcid], 1, item))
                q.items.add(item)
            elif kind == "unlock":
                fields(n, f, (2,), "unlock | class id and name of the door or chest | class id and name of the key")
                wcid, w = thing(n, f[0])
                key, kw = thing(n, f[1])
                if not w["bools"].get(B_LOCKED):
                    fail(n, "%s is not locked" % w["name"])
                code = str(w["strs"].get(S_LOCK) or "").lower()
                if not code or str(kw["strs"].get(S_KEY) or "").lower() != code:
                    fail(n, "%s doesn't fit the lock of %s" % (kw["name"], w["name"]))
                if key not in q.items:
                    fail(n, "no step before this one gets %s" % kw["name"])
                stands(n, q, wcid)
                # the server's words when a key opens a lock: "The <name> has been unlocked." (ACE, Lock.cs)
                q.steps.append(Step("U", "Unlock %s with %s" % (w["name"], kw["name"]), [wcid], 0, 0,
                                    ("%s has been unlocked" % w["name"])[-32:].strip()))
            elif kind == "kill":
                fields(n, f, (1,), "kill | class id and name of the monster")
                wcid, w = thing(n, f[0])
                if w["type"] not in (T_CREATURE, T_COW) or w["bools"].get(B_ATTACKABLE) is False:
                    fail(n, "%s can't be attacked" % w["name"])
                stands(n, q, wcid)
                q.steps.append(Step("D", "Kill %s" % w["name"], [wcid]))
                q.killed = wcid
            elif kind == "gateway":
                fields(n, f, (2,), "gateway | class id and name of the portal | class id and name of the monster whose death summons it")
                wcid, w = thing(n, f[0])
                by, bw = thing(n, f[1])
                if w["type"] != T_PORTAL:
                    fail(n, "%s is no portal" % w["name"])
                if by != killed:
                    fail(n, "the line before has to be: kill | %d %s" % (by, bw["name"]))
                links = [SUMMONS[a["spell_Id"]] for e in bw["emotes"] if e["cat"] == C_DEATH for a in e["acts"]
                         if a.get("type") in (A_CAST, A_CAST_INSTANT) and a.get("spell_Id") in SUMMONS]
                if not links:
                    fail(n, "%s summons no portal when it dies" % bw["name"])
                if not any(bw["links"].get(k) == wcid for k in links):
                    fail(n, "the portal %s summons when it dies is not %s" % (bw["name"], w["name"]))
                if self.placed(wcid) and not any(p == wcid for p, m in self.summoned):
                    fail(n, "%s stands in the world as it is: that is a portal line" % w["name"])
                asks(n, q, w)
                # where it appears: the spot its summoner names for it, else where the summoner stands
                cell, x, y, z = bw["pos"].get(P_SUMMON) or places_of(world, by)[0][:4]
                stands(n, q, wcid, [cell])
                if (wcid, by) not in self.summoned:        # two quests may end at the same one: it gets its place once
                    self.summoned.add((wcid, by))
                    world._put(wcid, cell, x, y, z)
                gate = world.name(GATEWAY)
                world.shown[wcid] = "%s to %s" % (gate, w["name"])
                # the Gateway's own words in the database: it has to be used, walking through it does nothing
                q.steps.append(Step("E", "Use the %s to %s that %s leaves behind (walking into it does nothing)"
                                    % (gate, w["name"], bw["name"]), [wcid]))
                through(q, w)
            else:
                fail(n, "\"%s\" is no kind of line this tool knows" % kind)
        close()
        return quests


XP_TOP = 275                # the highest level
XP_DAY, XP_WEEK = 86400, 7 * 86400


def award_of(a):
    """(share of a level, most, least) of an award of that kind, the bounds read as the server reads them
    (EmoteManager, AwardLevelProportionalXP: the 64-bit column where it has a value, else the other, else 0)."""
    def first(*keys):
        for k in keys:
            if a.get(k) is not None:
                return int(a[k])
        return 0
    return (a.get("percent") or 0, first("max_64", "max"), first("min_64", "min"))


def level_total(level):
    b = float(level + 5)
    return b * b * b * b * b / 9.0 - 864.0


def level_cost(level):
    """The experience it takes to get from this level to the next. The plugin does the same sum (LevelMath.Cost):
    what a character has in all at a level is (level + 5)^5 / 9 - 864, to within a point of the game's own table."""
    level = max(1, min(XP_TOP - 1, level))
    return level_total(level + 1) - level_total(level)


def share_xp(award, level):
    """What a share of a level comes to at a level: the server's own sum (Player.GrantLevelProportionalXp).
    (Python's round and C#'s Math.Round both send half a point to the even number.)"""
    pct, most, least = award
    v = int(round(level_cost(level) * pct))
    if most > 0:
        v = min(v, most)
    if least > 0:
        v = max(v, least)
    return v


def xp_levels(los, his):
    """The level limits of a branch that several ways lead to (each with its own, 0 = none): the widest range
    any of them allows. From the lowest level a way opens at; with no upper limit where one way has none."""
    return min(los), 0 if 0 in his else max(his)


def xp_found_by(names, things, branches):
    """Everything a pick can be found by: its NPCs (a name for three of them leaves two out), its things, the
    flags its branches go by, and the names of the quests that lead to it."""
    texts = list(names) + list(things)
    for b in branches:
        texts.extend(b["open"] + b["stamp"] + b["held"])
        texts.extend(q["name"] for q in b["quests"])
    return texts


def xp_tier(awards, timer, once, give):
    """The kind of pick a reward is, "" for one that is none. awards = [(share, most, least)], the branches: what
    counts is the best of them. timer = the longest wait of a flag the reward stamps, once = it stamps a flag
    that can be solved a single time, give = something is handed over for it.
    (A level takes 990 million at 200 and 3,390 million at 274.)"""
    best = lambda level: max(share_xp(a, level) for a in awards)
    at200, top = best(200), best(XP_TOP - 1)
    grows = max([level for level in range(2, XP_TOP) if best(level) > best(level - 1)] or [1])
    if 0 < timer <= XP_DAY and (at200 >= 250000000 or top >= 500000000):
        return "D"
    if XP_DAY < timer <= XP_WEEK and top >= 500000000:
        return "W"
    if give and timer == 0 and not once and grows >= 270 and top >= 200000000:
        return "S"
    if once and timer == 0 and at200 >= 100000000:
        return "O"
    if give and timer == 0 and not once and top >= 200000000:
        return "F"
    return ""


XP_NO_WORDS = frozenset(("and", "for", "level", "most", "the"))       # what a reward's own wording is made of ("30% of a level in xp (at most ...)")


def xp_words(texts, without):
    """The words of some texts, as the plugin's search has words (lower case, apostrophes dropped, letters and
    digits kept), each once, in order, less the ones a text the plugin has anyway is made of. Numbers and
    words of one or two letters say nothing: left out."""
    words = lambda text: re.sub(r"[\W_]+", " ", str(text).lower().replace("'", "").replace("\u2019", "")).split()
    have = set(words(without)) | XP_NO_WORDS
    return " ".join(sorted(set(w for text in texts for w in words(text) if len(w) > 2 and not w.isdigit()) - have))


def xp_label(items, names):
    """What the plugin calls a pick: "Old Medal for Quartermaster", "Shard or 2 others for A or B", or the NPC alone."""
    def some(words):
        if len(words) == 1:
            return words[0]
        if len(words) == 2:
            return "%s or %s" % (words[0], words[1])
        return "%s or %d others" % (words[0], len(words) - 1)
    return "%s for %s" % (some(items), some(names)) if items else some(names)


def level_text(lo, hi):
    if lo and hi:
        return "%d-%d" % (lo, hi)
    if lo:
        return "%d+" % lo
    return "up to %d" % hi


# ---------------------------------------------------------------------------------------------
# places, and writing it all down
# ---------------------------------------------------------------------------------------------

MAX_FIXED = 40      # spots listed for an NPC, a chest, a portal: things that stand where they stand
MAX_SPOTS = 6       # spawn points of a monster listed one by one; more than that become areas
MAX_AREAS = 8       # areas listed for a monster or a thing that is all over the map
AREA_GAP = 4        # landblocks (192 m each) between two listed areas outdoors


def fmt(v):
    s = ("%.1f" % v).rstrip("0").rstrip(".")
    return "0" if s in ("-0", "") else s


def outdoors(cell):
    return (cell & 0xFFFF) < 0x100


def places_of(world, wcid):
    """Where to go for this thing: [(cell, x, y, z or None, how many)]. The exact spots for an NPC or a
    chest; for monsters and things spread all over the map, the thickest places, a few landblocks apart."""
    spots = [tuple(v) for v in world.place.get(wcid, {}).values()]
    wild = world.wild.get(wcid, {})
    w = world.W.get(wcid)
    fixed = w is not None and (w["type"] not in (T_CREATURE, T_COW) or w["bools"].get(B_ATTACKABLE) is False)
    if not wild and len(spots) <= (MAX_FIXED if fixed else MAX_SPOTS):
        out = []
        for sp in sorted(spots, key=lambda v: (v[0], v[1], v[2])):
            if not any(o[0] >> 16 == sp[0] >> 16 and abs(o[1] - sp[1]) < 4 and abs(o[2] - sp[2]) < 4
                       and abs((o[3] or 0) - (sp[3] or 0)) < 4 for o in out):
                out.append(sp)
        return out
    # by landblock, outdoors and indoors apart: the spot nearest the middle of what is there, and how many
    blocks = {}
    by = defaultdict(list)
    for sp in spots:
        by[(sp[0] >> 16, outdoors(sp[0]))].append(sp)
    for key, group in by.items():
        n = sum(g[4] for g in group)
        mx, my = sum(g[1] * g[4] for g in group) / n, sum(g[2] * g[4] for g in group) / n
        mid = min(group, key=lambda g: ((g[1] - mx) ** 2 + (g[2] - my) ** 2, g[0]))
        blocks[key] = [mid[0], mid[1], mid[2], mid[3], n]
    for lb, (sx, sy, n) in wild.items():
        old = blocks.get((lb, True))
        if old is not None:
            old[4] += n                                    # a spot with a known height is there already
        else:
            x, y = sx / n, sy / n
            cell = (lb << 16) | (min(7, int(x // 24)) * 8 + min(7, int(y // 24)) + 1)
            blocks[(lb, True)] = [cell, x, y, None, n]

    def around(key, reach):
        lb, out = key
        x, y = lb >> 8, lb & 0xFF
        total = 0
        for dx in range(-reach, reach + 1):
            for dy in range(-reach, reach + 1):
                nb = blocks.get(((((x + dx) & 0xFF) << 8) | ((y + dy) & 0xFF), out))
                if nb is not None and 0 <= x + dx <= 255 and 0 <= y + dy <= 255:
                    total += nb[4]
        return total

    ranked = sorted(blocks, key=lambda k: (-around(k, 1), -blocks[k][4], k[0], k[1]))
    taken, out = [], []
    for key in ranked:
        lb, outside = key
        x, y = lb >> 8, lb & 0xFF
        gap = AREA_GAP if outside else 1
        if any(o == outside and max(abs(x - tx), abs(y - ty)) <= gap for tx, ty, o in taken):
            continue
        taken.append((x, y, outside))
        b = blocks[key]
        out.append((b[0], b[1], b[2], b[3], around(key, 1)))
        if len(out) >= MAX_AREAS:
            break
    return out


def clean(text):
    return re.sub(r"\s+", " ", str(text)).strip()


def write(world, quests, out_path, stamp, say, common=(), picks=()):
    objs = {}
    order = []
    for q in quests:
        for st in q["steps"]:
            for o in st.objs:
                if o not in objs:
                    objs[o] = places_of(world, o)
                    order.append(o)
    ids = dict((o, n + 1) for n, o in enumerate(order))
    ordered = sorted(quests, key=lambda q: (q["name"].lower(), q["lo"]))
    # Which quest flags belong to which quests, for the quest tracker (it reads the player's flags from the
    # server's /myquests). Role t: a mark the quest's reward stamps and its NPC asks about, so its timer says
    # when the quest can be done again. Role k: the counter a kill step's kills are counted on, with the
    # number of that step. Role s: the flag of a thing a step is done at (an item to pick up, a chest, a
    # portal: the server stamps it when you do, and its timer says when you can again), with the number of
    # that step. These rows stand first so that they can be read without the rest.
    ties = defaultdict(list)
    for n, q in enumerate(ordered):
        for f in sorted(q["marks"]):
            ties[(f, "t" if f in q["gates"] else "m")].append(str(n + 1))
        seen = set()                         # a flag names a quest once: its first step that has to do with it
        for k, st in enumerate(q["steps"]):
            own = set()
            if st.kind == "K" and st.flag:
                own.add((st.flag, "k"))
            for o in list(st.objs) + ([st.item] if st.item else []):
                w = world.W.get(o)
                f = flag(w["strs"].get(S_QUEST)) if w else ""
                if f and w["type"] != T_CREATURE and f in world.Q and f not in q["marks"] and (f not in common or q.get("own") == f):
                    own.add((f, "s"))
            for key in sorted(own - seen):
                ties[key].append("%d:%d" % (n + 1, k + 1))
            seen |= own
        # role n: a flag the quest needs you to have. So far the member flag of the society a step asks a rank
        # of: when a timer is shared by the same errand in all three societies, the tracker offers yours.
        for society, f in sorted(MEMBER_FLAG.items()):
            if f in world.Q and any(st.kind == "N" and st.text.endswith(" of the " + society) for st in q["steps"]):
                ties[(f, "n")].append(str(n + 1))
    lines = ["# WaypointMarker quests 4 | %s" % stamp,
             "# %d quests, %d things in the world, %d quest flags tied to quests, %d picks of experience. Made by tools/build_quests.py from the ACE world database (AGPL-3.0)."
             % (len(quests), len(order), len(set(f for f, role in ties if role != "n")), len(picks))]
    for f, role in sorted(ties):
        lines.append("F\t%s\t%s\t%s" % (clean(f), role, ",".join(ties[(f, role)])))
    number = dict((id(q), n + 1) for n, q in enumerate(ordered))
    for p in picks:
        lines.append("\t".join(("X", p["tier"], str(p["timer"]), "g" if p["give"] else "t",
                                 ";".join("%d:%s" % (i, clean(world.name(i))) for i in p["items"]),
                                 ",".join(clean(f) for f in p["flags"]), clean(p["label"]), clean(p["search"]))))
        for b in p["branches"]:
            pct, most, least = b["award"]
            lines.append("\t".join(("B", repr(pct), str(most), str(least), str(b["need"]), str(b["lo"]), str(b["hi"]),
                                     ",".join(b["open"]), ",".join(b["stamp"]), ",".join(b["held"]),
                                     ",".join(str(n) for n in sorted(number[id(q)] for q in b["quests"])))))
    for o in order:
        lines.append("O\t%d\t%s" % (ids[o], clean(world.name(o))))
        for cell, x, y, z, n in objs[o]:
            lines.append("A\t%08X\t%s\t%s\t%s\t%d" % (cell, fmt(x), fmt(y), "?" if z is None else fmt(z), n))
    for n, q in enumerate(ordered):
        lines.append("\t".join(("Q", str(n + 1), clean(q["name"]), q["kind"] + ("c" if q["cut"] else "") + ("h" if q["holes"] else ""),
                                 str(q["lo"]), str(q["hi"]), str(q["repeat"]), clean(q["reward"]), clean(q["search"]))))
        for st in q["steps"]:
            lines.append("\t".join(("S", st.kind, str(st.count), str(st.item), clean(world.name(st.item)) if st.item else "",
                                     clean(st.text), clean(st.say), ",".join(str(ids[o]) for o in st.objs))))
    with open(out_path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    say("wrote %s: %d quests, %d things, %d lines" % (out_path, len(quests), len(order), len(lines)))


def toy_world():
    """A world of a dozen things for the by-hand reader's checks: an NPC that stamps a flag, a portal that asks for
    it and leads underground, a monster with a key, the door the key fits, a pillar whose death summons a portal."""
    def thing(wcid, kind, name, **more):
        w = {"wcid": wcid, "cls": "toy", "type": kind, "name": name, "ints": {}, "bools": {}, "strs": {S_NAME: name},
             "pos": {}, "links": {}, "emotes": [], "create": [], "gens": []}
        w.update(more)
        return w

    def script(cat, acts, quest=None):
        return {"cat": cat, "prob": 1, "wcid": None, "quest": quest, "acts": acts}

    hello = {"type": A_TELL, "message": "Welcome, friend, the way is open now."}
    summon = lambda spell, how: [script(C_DEATH, [{"type": how, "spell_Id": spell}])]
    things = [
        thing(900, T_CREATURE, "Tess", bools={B_ATTACKABLE: False}, emotes=[
            script(C_USE, [{"type": A_INQ, "message": "Open"}]),
            script(C_QUEST_NO, [{"type": A_STAMP, "message": "Open"}, hello], "Open"),
            script(C_QUEST_OK, [hello], "Open")]),
        thing(901, T_PORTAL, "Deep Hole", strs={S_NAME: "Deep Hole", S_QUEST_NEEDED: "Open"}, ints={I_MIN_LEVEL: 80},
              pos={P_DESTINATION: (0x01020100, 10, -10, 0)}),
        thing(902, T_CREATURE, "Gate Keeper", bools={B_ATTACKABLE: True}, create=[(9, 903, 0, 0)]),
        thing(903, T_KEY, "Rusty Key", strs={S_NAME: "Rusty Key", S_KEY: "RustyCode"}),
        thing(904, T_DOOR, "Iron Door", strs={S_NAME: "Iron Door", S_LOCK: "rustycode"}, bools={B_LOCKED: True}),
        thing(905, T_CREATURE, "Black Pillar", emotes=summon(157, A_CAST_INSTANT), links={D_LINK_ONE: 906},
              pos={P_SUMMON: (0x01020107, 30, -40, -6)}),
        thing(906, T_PORTAL, "Far Shore", strs={S_NAME: "Far Shore", S_QUEST: "Done"}, ints={I_MIN_LEVEL: 60},
              pos={P_DESTINATION: (0x80800019, 50, 50, 0)}),
        thing(907, T_PORTAL, "Shore Gate", strs={S_NAME: "Shore Gate", S_QUEST_NEEDED: "Done"}),
        thing(908, T_CREATURE, "Stray Cat", bools={B_ATTACKABLE: True}),
        thing(909, T_KEY, "Wrong Key", strs={S_NAME: "Wrong Key", S_KEY: "Other"}),
        thing(910, T_DOOR, "Open Door", strs={S_NAME: "Open Door", S_LOCK: "rustycode"}, bools={B_LOCKED: False}),
        thing(911, T_CREATURE, "Ghost", bools={B_ATTACKABLE: True}),
        thing(912, T_CREATURE, "Twin Pillar", emotes=summon(157, A_CAST_INSTANT), links={D_LINK_ONE: 907}),
        thing(913, T_CREATURE, "Lone Pillar", emotes=summon(158, A_CAST), links={D_LINK_ONE: 914}),
        thing(914, T_PORTAL, "Lone Road", strs={S_NAME: "Lone Road", S_QUEST: "Other"}),
        thing(915, T_CREATURE, "Second Pillar", emotes=summon(2648, A_CAST_INSTANT), links={D_LINK_ONE: 906, D_LINK_TWO: 914}),
        thing(916, T_CREATURE, "Quiet Pillar", emotes=[script(C_DEATH, [{"type": A_CAST_INSTANT, "spell_Id": 1}]),
                                                         script(C_USE, [{"type": A_CAST_INSTANT, "spell_Id": 157}])],
              links={D_LINK_ONE: 914}),
        thing(917, T_CHEST, "Old Chest", emotes=[script(C_USE, [{"type": A_STAMP, "message": "Open"}])]),
        thing(918, T_CREATURE, "Rare Cat", bools={B_ATTACKABLE: True}, create=[(9, 903, 0, 0.25)]),
        thing(920, T_PORTAL, "Barred Road", strs={S_NAME: "Barred Road", S_QUEST: "Other", S_QUEST_NEEDED: "Open"}),
        thing(921, T_CREATURE, "Barred Pillar", emotes=summon(157, A_CAST_INSTANT), links={D_LINK_ONE: 920}),
        thing(922, T_CREATURE, "Odd Pillar", emotes=summon(157, A_CAST_INSTANT), links={D_LINK_ONE: 923},
              pos={P_SUMMON: (0x01030107, 30, -40, -6)}),
        thing(923, T_PORTAL, "Odd Road", strs={S_NAME: "Odd Road", S_QUEST: "Done"}),
        thing(924, T_CREATURE, "Dying Bell", bools={B_ATTACKABLE: True}, emotes=[script(C_DEATH, [{"type": A_STAMP, "message": "Open"}])]),
        thing(925, T_CHEST, "Sealed Chest", strs={S_NAME: "Sealed Chest", S_QUEST_NEEDED: "Done"}),     # asks for the flag, and is no portal
        thing(926, T_PORTAL, "Lost Gate", strs={S_NAME: "Lost Gate", S_QUEST_NEEDED: "Done"}),          # a portal that stands nowhere
        thing(927, T_PORTAL, "Inner Gate", strs={S_NAME: "Inner Gate", S_QUEST_NEEDED: "Third"}),       # one that stands indoors
        thing(928, T_PORTAL, "Third Road", strs={S_NAME: "Third Road", S_QUEST: "Third"}),
        thing(929, T_CREATURE, "Third Pillar", emotes=summon(157, A_CAST_INSTANT), links={D_LINK_ONE: 928}),
        thing(930, T_CREATURE, "Hidden Keeper", bools={B_ATTACKABLE: True}, create=[(9, 903, 0, 0)]),   # drops the key, stands nowhere
        thing(931, T_DOOR, "Barred Door", bools={B_LOCKED: True}),                                      # locked, and no key's code on it
        thing(932, T_KEY, "Blank Key"),
        thing(933, T_DOOR, "Far Door", strs={S_NAME: "Far Door", S_LOCK: "rustycode"}, bools={B_LOCKED: True}),
        thing(919, T_DOOR, "Great Bronze Door of the Deep", strs={S_NAME: "Great Bronze Door of the Deep", S_LOCK: "RUSTYCODE"},
              bools={B_LOCKED: True}),
        thing(GATEWAY, T_PORTAL, "Gateway"),
    ]
    still = (1, 0, 0, 0, False)
    inst = {0x7F7F: [(1, 900, 0x7F7F0019, 100, 100, 10) + still, (2, 901, 0x7F7F001A, 110, 100, 10) + still,
                     (3, 908, 0x7F7F0019, 90, 90, 10) + still, (4, 912, 0x7F7F0011, 60, 12, 10) + still,
                     (5, 913, 0x7F7F0012, 60, 30, 10) + still, (6, 915, 0x7F7F0013, 60, 60, 10) + still,
                     (7, 916, 0x7F7F0014, 60, 80, 10) + still, (8, 917, 0x7F7F0015, 60, 100, 10) + still,
                     (14, 918, 0x7F7F0016, 60, 120, 10) + still, (15, 919, 0x7F7F0017, 60, 150, 10) + still,
                     (16, 921, 0x7F7F0018, 60, 170, 10) + still, (17, 924, 0x7F7F0021, 100, 12, 10) + still,
                     (19, 925, 0x7F7F0022, 100, 30, 10) + still, (20, 929, 0x7F7F0023, 100, 60, 10) + still,
                     (22, 931, 0x7F7F0024, 100, 80, 10) + still],
            0x0102: [(9, 902, 0x01020105, 20, -20, 0) + still, (10, 904, 0x01020106, 25, -20, 0) + still,
                     (11, 905, 0x01020107, 30, -45, -6) + still, (12, 910, 0x01020108, 40, -20, 0) + still,
                     (18, 922, 0x01020109, 50, -45, -6) + still, (21, 927, 0x0102010A, 60, -45, -6) + still],
            0x8080: [(13, 907, 0x80800021, 108, 12, 3) + still]}
    flags = {"open": {"name": "Open", "min_Delta": 0, "max_Solves": 1, "message": "May use the Deep Hole"},
             "done": {"name": "Done", "min_Delta": 0, "max_Solves": 1, "message": "Reached the Far Shore"},
             "other": {"name": "Other", "min_Delta": 3600, "max_Solves": -1, "message": "Walked the Lone Road"},
             "third": {"name": "Third", "min_Delta": 0, "max_Solves": 1, "message": "Third Road"}}
    return World({"weenies": dict((w["wcid"], w) for w in things), "quests": flags, "recipes": {}, "cook": {},
                  "inst": inst, "links": {}, "enc": {}, "events": {}, "form": DATA_FORM})


FAR_SHORE = """# a comment, and an empty line after it

Quest   | Far Shore Flagging
flag    | Done
talk    | 900 Tess | Open
portal  | 901 Deep Hole | mind the drop # and this is no comment
loot    | 903 Rusty Key | 902 Gate Keeper
unlock  | 904 Iron Door | 903 Rusty Key
kill    | 905 Black Pillar
gateway | 906 Far Shore | 905 Black Pillar
"""


def selftest_by_hand():
    assert hand_lines("# x\n\n  Quest |  A  B \n kill|1 C|\n") == [(3, "quest", ["A  B"]), (4, "kill", ["1 C", ""])]
    assert hand_lines(None) == [] and hand_lines("") == []
    assert map_text(0xD7DE000A, 42.08, 35.96) == "75.8N 70.2E" and map_text(0x20300019, 100, 100) == "63.1S 75.9W"

    def build(text, taken=()):
        world = toy_world()
        b = Builder(world, all_leaves(world))
        b.build()
        return world, b, b.by_hand(text, [{"name": name, "gates": set(), "search": ""} for name in taken])

    lone_road = "quest | Lone Road\nflag | Other\nkill | 913 Lone Pillar\ngateway | 914 Lone Road | 913 Lone Pillar\n"
    world, b, quests = build(FAR_SHORE + lone_road)
    assert [q["name"] for q in quests] == ["Far Shore Flagging", "Lone Road"], quests
    q = quests[0]
    assert [(s.kind, s.text, s.count, s.item, s.say, s.objs) for s in q["steps"]] == [
        ("T", "Talk to Tess", 0, 0, "@Welcome, friend, the way is open", [900]),
        ("E", "Go through Deep Hole (mind the drop # and this is no comment)", 0, 0, "", [901]),
        ("L", "Loot Rusty Key from Gate Keeper", 1, 903, "", [902]),
        ("U", "Unlock Iron Door with Rusty Key", 0, 0, "Iron Door has been unlocked", [904]),
        ("D", "Kill Black Pillar", 0, 0, "", [905]),
        ("E", "Use the Gateway to Far Shore that Black Pillar leaves behind (walking into it does nothing)", 0, 0, "", [906]),
    ], [(s.kind, s.text, s.count, s.item, s.say, s.objs) for s in q["steps"]]
    assert (q["kind"], q["lo"], q["hi"], q["repeat"], q["cut"], q["holes"]) == ("f", 80, 0, -1, False, 0), q     # the highest level on the way
    assert q["reward"] == "use of the Shore Gate portal at 0.5N 0.9E", q["reward"]
    assert q["marks"] == set(["done"]) and q["gates"] == set(["done"])
    assert sorted(q) == ["cut", "gates", "hi", "holes", "kind", "lo", "marks", "name", "repeat", "reward", "search", "steps"], sorted(q)
    assert q["search"] == "may use the deep hole | reached the far shore", q["search"]
    # the summoned portal: it stands where its summoner says, and shows as what the game calls it
    assert places_of(world, 906) == [(0x01020107, 30, -40, -6, 1)], places_of(world, 906)
    assert world.name(906) == "Gateway to Far Shore" and world.name(905) == "Black Pillar" and world.name(4) == "thing 4"
    # ...or where the summoner stands, when it names no spot; a flag with a wait, and one no portal asks for
    lone = quests[1]
    assert places_of(world, 914) == [(0x7F7F0012, 60, 30, 10, 1)] and lone["lo"] == 0 and lone["repeat"] == 3600
    assert lone["reward"] == "Walked the Lone Road" and lone["search"] == "", lone
    assert b.stats["quests written down by hand"] == 2
    # the table's rows for them
    import tempfile
    fd, path = tempfile.mkstemp(suffix=".tsv")
    os.close(fd)
    try:
        write(world, quests[:1], path, "toy", lambda text: None)
        rows = open(path, encoding="utf-8").read().split("\n")
    finally:
        os.remove(path)
    assert rows[2] == "F\tdone\tt\t1" and "O\t6\tGateway to Far Shore" in rows and "A\t01020107\t30\t-40\t-6\t1" in rows, rows
    assert rows[rows.index("O\t1\tTess") + 1] == "A\t7F7F0019\t100\t100\t10\t1"
    assert "Q\t1\tFar Shore Flagging\tf\t80\t0\t-1\tuse of the Shore Gate portal at 0.5N 0.9E\tmay use the deep hole | reached the far shore" in rows
    assert "S\tU\t0\t0\t\tUnlock Iron Door with Rusty Key\tIron Door has been unlocked\t4" in rows
    assert "S\tL\t1\t903\tRusty Key\tLoot Rusty Key from Gate Keeper\t\t3" in rows and len([r for r in rows if r.startswith("F\t")]) == 1

    # a known line: the name players know a quest by is one more thing to find it by. A quest of the table's own,
    # by the flag that is its own; one of this file's, further up; a name that is there already changes nothing.
    world = toy_world()
    b = Builder(world, all_leaves(world))
    b.build()
    old = [{"name": "Tess: 5 xp", "gates": set(["open"]), "search": "may use the deep hole"},
           {"name": "The Opening", "gates": set(["open", "other"]), "search": ""},
           {"name": "Someone Else", "gates": set(["open"]), "search": "the opening"},
           {"name": "Plain", "gates": set(["open"]), "search": ""},
           {"name": "Another Flag's", "gates": set(["other"]), "search": ""}]
    made = b.by_hand("known | Open | The Opening\n" + FAR_SHORE + "known | Done | Shore Run\nknown | done | far shore\n", old)
    assert [o["search"] for o in old] == ["may use the deep hole | the opening", "", "the opening", "the opening", ""], old
    assert made[0]["search"] == "may use the deep hole | reached the far shore | shore run", made[0]["search"]
    # build() takes them in, after its own
    world = toy_world()
    b = Builder(world, all_leaves(world))
    assert [q["name"] for q in b.build(FAR_SHORE)] == ["Far Shore Flagging"] and b.stats["quests written down by hand"] == 1
    world = toy_world()
    assert Builder(world, all_leaves(world)).build() == []
    # the portal that asks for the flag stands indoors: named, with no map coordinates (and a flag's own words, when
    # they are in the quest already, are no search words)
    world, b, quests = build("quest | Third\nflag | Third\nkill | 929 Third Pillar\ngateway | 928 Third Road | 929 Third Pillar\n")
    assert quests[0]["reward"] == "use of the Inner Gate portal" and quests[0]["search"] == "", quests[0]

    # every line is held against the database: what it doesn't bear out stops the build, and says where
    def refused(text, line, why, taken=()):
        try:
            build(text, taken)
        except HandError as e:
            assert str(e).startswith("%s, line %d: " % (BY_HAND, line)) and why in str(e), (str(e), line, why)
            return
        raise AssertionError("not refused: %r" % text)

    def swap(old, new):
        assert FAR_SHORE.count(old) == 1, old
        return FAR_SHORE.replace(old, new)

    refused(swap("900 Tess", "900 Bess"), 5, 'class id 900 is "Tess" in the database, not "Bess"')
    refused(swap("905 Black Pillar\ngateway", "999 Nobody\ngateway"), 9, "the database has no class id 999")
    refused(swap("kill    | 905 Black Pillar", "kill    | Black Pillar"), 9, "should be a class id and the thing's name")
    refused(swap("| 900 Tess | Open", "| 900 Tess | Done"), 5, "using Tess stamps no flag Done")
    refused(swap("| 900 Tess | Open", "| 917 Old Chest | Open"), 5, "Old Chest is no NPC to talk to")
    refused(swap("| 900 Tess | Open", "| 908 Stray Cat | Open"), 5, "using Stray Cat stamps no flag Open")
    refused(swap("| 900 Tess | Open", "| 924 Dying Bell | Open"), 5, "using Dying Bell stamps no flag Open")
    refused(swap("talk    | 900 Tess | Open\n", ""), 5, "Deep Hole asks for the flag open, which no step before it gives")
    refused(swap("portal  | 901 Deep Hole", "portal  | 900 Tess"), 6, "Tess is no portal")
    refused(swap("902 Gate Keeper", "908 Stray Cat"), 7, "Stray Cat doesn't drop Rusty Key")
    refused(swap("loot    | 903 Rusty Key | 902 Gate Keeper", "kill    | 908 Stray Cat"), 7, "Stray Cat doesn't stand where Deep Hole leads (landblock 0102)")
    refused(swap("unlock  | 904 Iron Door | 903 Rusty Key", "unlock  | 904 Iron Door | 909 Wrong Key"), 8, "Wrong Key doesn't fit the lock of Iron Door")
    refused(swap("unlock  | 904 Iron Door", "unlock  | 910 Open Door"), 8, "Open Door is not locked")
    refused(swap("unlock  | 904 Iron Door", "unlock  | 902 Gate Keeper"), 8, "Gate Keeper is not locked")
    refused(swap("unlock  | 904 Iron Door", "unlock  | 931 Barred Door"), 8, "Rusty Key doesn't fit the lock of Barred Door")
    refused("quest | Q\nflag | Open\nunlock | 931 Barred Door | 932 Blank Key\n", 3, "Blank Key doesn't fit the lock of Barred Door")
    refused("quest | Q\nflag | Other\nloot | 903 Rusty Key | 918 Rare Cat\nunlock | 933 Far Door | 903 Rusty Key\n", 4, "Far Door stands nowhere in the database")
    refused("quest | Q\nflag | Other\nloot | 903 Rusty Key | 930 Hidden Keeper\n", 3, "Hidden Keeper stands nowhere in the database")
    refused("quest | Q\nflag | Done\nportal | 906 Far Shore\n", 3, "Far Shore stands nowhere in the database")
    refused("known | Done | Shore Run\n" + FAR_SHORE, 1, "no quest of the table has Done as its own flag")
    refused(FAR_SHORE + "known | Done\n", 11, "this line reads: known |")
    refused(swap("flag    | Done\n", "") + "known | Done | Shore Run\n", 3, "the quest Far Shore Flagging has no flag line")
    refused(swap("loot    | 903 Rusty Key | 902 Gate Keeper\n", ""), 7, "no step before this one gets Rusty Key")
    refused(swap("kill    | 905 Black Pillar\n", ""), 9, "the line before has to be: kill | 905 Black Pillar")
    refused(swap("kill    | 905 Black Pillar\n", "kill    | 905 Black Pillar\nflag | Done\n"), 11, "the line before has to be: kill | 905 Black Pillar")
    refused(swap("gateway | 906 Far Shore", "gateway | 901 Deep Hole"), 10, "the portal Black Pillar summons when it dies is not Deep Hole")
    refused(swap("gateway | 906 Far Shore", "gateway | 903 Rusty Key"), 10, "Rusty Key is no portal")
    refused(swap("kill    | 905 Black Pillar\ngateway | 906 Far Shore | 905 Black Pillar", "kill    | 902 Gate Keeper\ngateway | 906 Far Shore | 902 Gate Keeper"),
            10, "Gate Keeper summons no portal when it dies")
    refused(swap("flag    | Done\n", ""), 3, "the quest Far Shore Flagging has no flag line")
    refused(swap("flag    | Done", "flag    | Other"), 3, "no step of Far Shore Flagging stamps its flag other")
    refused(swap("flag    | Done", "flag    | Nope"), 4, "the database has no quest flag Nope")
    refused(swap("Quest   | Far Shore Flagging\n", ""), 3, "a quest line comes first")
    refused(swap("kill    | 905", "dance   | 905"), 9, '"dance" is no kind of line this tool knows')
    refused(FAR_SHORE, 3, "the table has a quest called Far Shore Flagging already", ["Far Shore Flagging"])
    refused(FAR_SHORE + FAR_SHORE, 13, "the table has a quest called Far Shore Flagging already")
    refused(swap("kill    | 905 Black Pillar", "kill"), 9, "this line reads: kill | class id and name of the monster")
    refused(swap("| 900 Tess | Open", "| 900 Tess"), 5, "this line reads: talk |")
    refused(swap("| 900 Tess | Open", "| 900 Tess |"), 5, "this line reads: talk |")
    refused(swap("| mind the drop # and this is no comment", "| a | b"), 6, "this line reads: portal |")
    refused(swap("Quest   | Far Shore Flagging", "quest"), 3, "this line reads: quest | the quest's name")
    refused(swap("flag    | Done", "flag    | Done | Open"), 4, "this line reads: flag |")
    refused(swap("loot    | 903 Rusty Key | 902 Gate Keeper", "loot    | 903 Rusty Key"), 7, "this line reads: loot |")
    refused(swap("unlock  | 904 Iron Door | 903 Rusty Key", "unlock  | 904 Iron Door"), 8, "this line reads: unlock |")
    refused(swap("gateway | 906 Far Shore | 905 Black Pillar", "gateway | 906 Far Shore"), 10, "this line reads: gateway |")
    refused("quest | Empty\nflag | Done\nquest | Next\n", 1, "the quest Empty has no steps")
    refused("quest | Empty\nflag | Done\n", 1, "the quest Empty has no steps")
    refused("quest | Q\nflag | Open\nkill | 900 Tess\n", 3, "Tess can't be attacked")
    refused("quest | Q\nflag | Open\nkill | 903 Rusty Key\n", 3, "Rusty Key can't be attacked")
    refused("quest | Q\nflag | Open\nkill | 911 Ghost\n", 3, "Ghost stands nowhere in the database")
    refused("quest | Q\nflag | Done\nkill | 912 Twin Pillar\ngateway | 907 Shore Gate | 912 Twin Pillar\n", 4, "Shore Gate stands in the world as it is: that is a portal line")
    refused("quest | Q\nflag | Other\nkill | 915 Second Pillar\ngateway | 906 Far Shore | 915 Second Pillar\n", 4, "the portal Second Pillar summons when it dies is not Far Shore")
    refused("quest | Q\nflag | Other\nkill | 916 Quiet Pillar\ngateway | 914 Lone Road | 916 Quiet Pillar\n", 4, "Quiet Pillar summons no portal when it dies")
    refused("quest | Q\nflag | Done\nkill | 915 Second Pillar\ngateway | 914 Lone Road | 915 Second Pillar\n", 1, "no step of Q stamps its flag done")
    # a portal line without a note; and past a portal that leads out into the open, a step can be anywhere
    world, b, quests = build(swap(" | mind the drop # and this is no comment", "") + "kill | 908 Stray Cat\n")
    assert [s.text for s in quests[0]["steps"]][1::5] == ["Go through Deep Hole", "Kill Stray Cat"], [s.text for s in quests[0]["steps"]]
    # a summoned portal that asks for a flag itself: an earlier step has to give it
    barred = "kill | 921 Barred Pillar\ngateway | 920 Barred Road | 921 Barred Pillar\n"
    refused("quest | Q\nflag | Other\n" + barred, 4, "Barred Road asks for the flag open, which no step before it gives")
    world, b, quests = build("quest | Q\nflag | Other\ntalk | 900 Tess | Open\n" + barred)
    assert len(quests[0]["steps"]) == 3 and world.name(920) == "Gateway to Barred Road"
    # ...and one whose summoner names a spot for it outside the dungeon the steps are in
    refused(swap("kill    | 905 Black Pillar\ngateway | 906 Far Shore | 905 Black Pillar", "kill    | 922 Odd Pillar\ngateway | 923 Odd Road | 922 Odd Pillar"),
            10, "Odd Road doesn't stand where Deep Hole leads (landblock 0102)")
    # a drop that is no sure thing says its odds; a long name leaves the end of the server's line about the lock
    world, b, quests = build("quest | Odds\nflag | Other\nloot | 903 Rusty Key | 918 Rare Cat\nunlock | 919 Great Bronze Door of the Deep | 903 Rusty Key\n"
                             "kill | 913 Lone Pillar\ngateway | 914 Lone Road | 913 Lone Pillar\n")
    assert [(s.kind, s.text, s.say) for s in quests[0]["steps"][:2]] == [
        ("L", "Loot Rusty Key from Rare Cat (drops about 1 in 4)", ""),
        ("U", "Unlock Great Bronze Door of the Deep with Rusty Key", "or of the Deep has been unlocked")], quests[0]["steps"][1].say
    assert quests[0]["steps"][0].item == 903 and quests[0]["steps"][0].count == 1 and quests[0]["steps"][1].item == 0
    # Two quests may end at the same summoned portal. By the same monster: it stands there once. By another one (here
    # by the second of that one's two linked portals, which its spell picks): it can appear at either's place.
    world, b, quests = build(lone_road + lone_road.replace("quest | Lone Road", "quest | Lone Road Again"))
    assert len(quests) == 2 and places_of(world, 914) == [(0x7F7F0012, 60, 30, 10, 1)], places_of(world, 914)
    world, b, quests = build(lone_road + "quest | Second Road\nflag | Other\nkill | 915 Second Pillar\ngateway | 914 Lone Road | 915 Second Pillar\n")
    assert quests[1]["steps"][1].objs == [914] and places_of(world, 914) == [(0x7F7F0012, 60, 30, 10, 1), (0x7F7F0013, 60, 60, 10, 1)]
    assert quests[1]["steps"][1].text == "Use the Gateway to Lone Road that Second Pillar leaves behind (walking into it does nothing)"
    # a loader's row of the two linked portals, and nothing else of that table
    w = load_weenie("INSERT INTO `weenie` (`class_Id`, `class_Name`, `type`, `last_Modified`)\nVALUES (7, 'toy', 10, '2021-11-01 00:00:00');\n"
                    "INSERT INTO `weenie_properties_d_i_d` (`object_Id`, `type`, `value`)\n"
                    "VALUES (7,   1, 0x020015CE) /* Setup */\n     , (7,  31,      70110) /* LinkedPortalOne */\n     , (7,  48, 5) /* LinkedPortalTwo */;\n")
    assert w["links"] == {D_LINK_ONE: 70110, D_LINK_TWO: 5}, w["links"]


def toy_xp_world():
    """A world for the checks of the picks of experience. Each NPC is there for a rule:
    two quartermasters who take the same medal on the same flags (the first time pays more); a sergeant and a
    corporal whose talk is the end of two quests (the same talk at two NPCs is one pick); a gambler who pays as
    the dice fall; a clerk whose reward is small; a recruiter for each of two societies, and an officer of one
    of them; a paymaster whose orders are a whole level at any level (one handed over, one only shown); a mayor
    who pays once a week from level 200 on; a crier whose script stamps and asks in one; a collector who pays by
    the hundred, the ten and the one; two bankers under one name whose scripts differ; and four that are no
    pick however well they pay: one that stands nowhere, one that is fought, one of the server's own helpers,
    and one whose reward waits for an event that is never on."""
    def thing(wcid, kind, name, **more):
        w = {"wcid": wcid, "cls": "toy", "type": kind, "name": name, "ints": {}, "bools": {}, "strs": {S_NAME: name},
             "pos": {}, "links": {}, "emotes": [], "create": [], "gens": []}
        w.update(more)
        return w

    def script(cat, acts, quest=None, item=None):
        return {"cat": cat, "prob": 1, "wcid": item, "quest": quest, "acts": acts}

    def share(pct, most=None, least=None):
        return {"type": A_PROP_XP, "percent": pct, "max_64": most, "min_64": least}

    ask = lambda f: {"type": A_INQ, "message": f}
    stamp = lambda f: {"type": A_STAMP, "message": f}
    level = lambda lo, hi, key: {"type": 36, "stat": I_LEVEL, "min": lo, "max": hi, "message": key}
    owns = lambda wcid, n, key: {"type": A_OWNS, "weenie_Class_Id": wcid, "stack_Size": n, "message": key}
    npc = lambda wcid, name, emotes: thing(wcid, T_CREATURE, name, bools={B_ATTACKABLE: False}, emotes=emotes)
    medal = [script(C_GIVE, [ask("MedalWait")], item=941),
             script(C_QUEST_OK, [{"type": A_TELL, "message": "Come back tomorrow."}], "MedalWait"),
             script(C_QUEST_NO, [stamp("MedalWait"), ask("MedalFirst")], "MedalWait"),
             script(C_QUEST_NO, [stamp("MedalFirst"), share(0.6, 1200000000)], "MedalFirst"),
             script(C_QUEST_OK, [share(0.5, 1000000000)], "MedalFirst")]
    # the talk: from level 100 on the drill (a pick), below that a chore (none): no flag in common. The drill
    # pays once it was started, which is the mark of a quest under way and no part of the pick; before that
    # there is a first drill on a timer of its own, which asks about that mark and doesn't stamp it.
    drill = [script(C_USE, [level(100, 999, "Grown")]),
             script(C_TEST_OK, [ask("DrillStarted")], "Grown"),
             script(C_QUEST_OK, [ask("DrillWait")], "DrillStarted"),
             script(C_QUEST_NO, [stamp("DrillWait"), share(0.3, 400000000)], "DrillWait"),
             script(C_QUEST_NO, [ask("FirstDrillWait")], "DrillStarted"),
             script(C_QUEST_NO, [stamp("FirstDrillWait"), share(0.2, 300000000)], "FirstDrillWait"),
             script(C_TEST_NO, [ask("ChoreWait")], "Grown"),
             script(C_QUEST_NO, [stamp("ChoreWait"), share(0.5, 1000)], "ChoreWait")]
    things = [
        npc(940, "Quartermaster", medal),
        thing(941, 1, "Old Medal"),
        npc(942, "Second Quartermaster", medal),
        npc(943, "Drill Sergeant", drill),
        # to be fought: no NPC, whatever it pays for a pay order
        thing(944, T_CREATURE, "Medal Thief", bools={B_ATTACKABLE: True}, emotes=[script(C_GIVE, [share(1)], item=953)],
              create=[(9, wcid, 0, 0) for wcid in (941, 946, 948, 951, 953, 955, 957, 963, 964, 966, 969)]),
        # two scripts for one hand-in: the server picks one by chance. Both count the hand-ins on a flag with no
        # wait and no end, which holds nothing back; and one has a share of nothing in it, which is no reward.
        npc(945, "Gambler", [script(C_GIVE, [stamp("GambleCount"), share(1, 250000000), share(0)], item=946),
                             script(C_GIVE, [stamp("GambleCount"), share(0.01, 250000000)], item=946)]),
        thing(946, 1, "Lucky Coin"),
        npc(947, "Clerk", [script(C_GIVE, [share(0.5, 1000)], item=948)]),
        thing(948, 1, "Form"),
        npc(949, "Hand Recruiter", [script(C_GIVE, [stamp("CelestialHandMember"), share(0.2, 198157237)], item=951)]),
        npc(950, "Web Recruiter", [script(C_GIVE, [stamp("EldrytchWebMember"), share(0.2, 198157237)], item=951)]),
        thing(951, 1, "Shard"),
        # one order is handed over, the other only shown (the NPC gives it back): a hand-in all the same
        npc(952, "Paymaster", [script(C_GIVE, [share(1)], item=953), script(C_REFUSE, [share(1)], item=957)]),
        thing(953, 1, "Pay Order"),
        # the mayor asks about a flag the server has no row for (the plugin could never see it), and about two
        # timers: the longer one is the pick's
        npc(954, "Mayor", [
            script(C_GIVE, [level(200, 999, "Old")], item=955),
            script(C_TEST_OK, [ask("NoSuchFlag")], "Old"),
            script(C_QUEST_NO, [ask("TokenWait")], "NoSuchFlag"),
            script(C_QUEST_NO, [ask("TokenDaily")], "TokenWait"),
            script(C_QUEST_NO, [stamp("TokenWait"), stamp("TokenDaily"), share(0.25, 0, 5)], "TokenDaily")]),
        thing(955, 1, "Token"),
        # stands nowhere: no pick, however well it pays
        npc(956, "Lost Paymaster", [script(C_GIVE, [share(1)], item=953)]),
        thing(957, 1, "Back Pay Order"),
        npc(958, "Drill Corporal", drill),
        # one of the server's own helpers, by its name: no pick
        npc(959, "Bonus Controller", [script(C_GIVE, [share(1)], item=953)]),
        # pays while an event is on that never is: no pick
        npc(960, "Festival Herald", [script(C_GIVE, [{"type": A_INQ_EVENT, "message": "Festival"}], item=953), script(C_EVENT_OK, [share(1)], "Festival")]),
        # the crier's script stamps the timer and asks whether it could, in one
        npc(961, "Crier", [script(C_USE, [{"type": A_UPDATE, "message": "CrierWait"}]), script(C_QUEST_OK, [share(0.5, 1000000000)], "CrierWait")]),
        # five permits in the pack (which are no part of the reward), then a hundred scales, ten or one; the
        # timer is stamped and never asked about
        npc(962, "Collector", [
            script(C_GIVE, [owns(964, 5, "Permits")], item=963),
            script(C_TEST_OK, [owns(963, 100, "Hundred")], "Permits"),
            script(C_TEST_OK, [stamp("ScaleWait"), share(4, 1600000000)], "Hundred"),
            script(C_TEST_NO, [owns(963, 10, "Ten")], "Hundred"),
            script(C_TEST_OK, [stamp("ScaleWait"), share(0.4, 160000000)], "Ten"),
            script(C_TEST_NO, [stamp("ScaleWait"), share(0.04, 16000000)], "Ten")]),
        thing(963, 1, "Scale"),
        thing(964, 1, "Permit"),
        # the officer takes a badge from members of his own society, and stamps their member flag again
        npc(965, "Hand Officer", [script(C_GIVE, [ask("CelestialHandMember")], item=966),
                                  script(C_QUEST_OK, [stamp("CelestialHandMember"), share(0.2, 198157237)], "CelestialHandMember")]),
        thing(966, 1, "Badge"),
        # two bankers under one name: the first asks about your level, the bond's timer and a second timer,
        # which it stamps as well; the other about the bond's timer and nothing else. What both ask and both
        # stamp is the pick's, and the first one's level limits don't hold for the other.
        npc(967, "Twin Banker", [
            script(C_GIVE, [level(150, 250, "Mid")], item=969),
            script(C_TEST_OK, [ask("BondWait")], "Mid"),
            script(C_QUEST_NO, [ask("BondExtra")], "BondWait"),
            script(C_QUEST_NO, [stamp("BondWait"), stamp("BondExtra"), share(0.5)], "BondExtra")]),
        npc(968, "Twin Banker", [script(C_GIVE, [ask("BondWait")], item=969), script(C_QUEST_NO, [stamp("BondWait"), share(0.5)], "BondWait")]),
        thing(969, 1, "Bond"),
    ]
    still = (1, 0, 0, 0, False)
    spots = [940, 942, 943, 944, 945, 947, 949, 950, 952, 954, 958, 959, 960, 961, 962, 965, 967, 968]
    inst = {0x7F7F: [(n + 1, wcid, 0x7F7F0019, 20 + 10 * n, 100, 10) + still for n, wcid in enumerate(spots)]}
    row = lambda name, wait, most: {"name": name, "min_Delta": wait, "max_Solves": most, "message": name}
    flags = {"medalwait": row("MedalWait", 72000, -1), "medalfirst": row("MedalFirst", 0, 1),
             "drillwait": row("DrillWait", 72000, -1), "chorewait": row("ChoreWait", 72000, -1), "drillstarted": row("DrillStarted", 0, 1),
             "firstdrillwait": row("FirstDrillWait", 72000, -1), "gamblecount": row("GambleCount", 0, -1),
             "celestialhandmember": row("CelestialHandMember", 0, 1), "eldrytchwebmember": row("EldrytchWebMember", 0, 1),
             "tokenwait": row("TokenWait", 604800, -1), "tokendaily": row("TokenDaily", 72000, -1), "crierwait": row("CrierWait", 72000, -1),
             "scalewait": row("ScaleWait", 72000, -1), "bondwait": row("BondWait", 72000, -1), "bondextra": row("BondExtra", 72000, -1)}
    return World({"weenies": dict((w["wcid"], w) for w in things), "quests": flags, "recipes": {}, "cook": {},
                  "inst": inst, "links": {}, "enc": {}, "events": {}, "form": DATA_FORM})


def selftest_xp():
    # the sums, against numbers worked out by hand (2,367,524,267 experience points take a character from 250 to 251)
    assert int(round(level_cost(250))) == 2367524267 and int(round(level_cost(1))) == 1003, (level_cost(250), level_cost(1))
    assert level_cost(274) == level_cost(275) == level_cost(900) and level_cost(0) == level_cost(1)
    assert int(round(level_cost(274))) == 3390451400 and level_cost(273) < level_cost(274)          # the last level is one to get through too
    assert share_xp((0.5, 0, 0), 250) == 1183762133 and share_xp((0.5, 1000000000, 0), 250) == 1000000000
    assert share_xp((0.5, 1000, 5000), 250) == 5000 and share_xp((0.0001, 0, 5000), 1) == 5000 and share_xp((4.0, 0, 0), 1) == 4014
    assert award_of({"percent": 0.3, "max_64": None, "max": 7, "min_64": 0, "min": 9}) == (0.3, 7, 0)       # 0 is a value, None is none
    assert award_of({"type": A_PROP_XP}) == (0, 0, 0)
    # a pick's kind: (the awards, the timer, a once-flag, handed over) -> kind
    kinds = [([(0.5, 0, 0)], 72000, False, False, "D"), ([(0.5, 0, 0)], 86400, False, False, "D"), ([(0.5, 0, 0)], 86401, False, False, "W"),
             ([(0.5, 0, 0)], 604800, False, True, "W"), ([(0.5, 0, 0)], 604801, False, True, ""),
             ([(0.25, 249999999, 0)], 72000, False, True, ""), ([(0.26, 250000000, 0)], 72000, True, True, "D"),
             ([(0.01, 0, 0), (0.15, 0, 0)], 3600, False, False, "D"),                    # too little at 200, enough at the top
             ([(0.2, 500000000, 0)], 3600, False, False, "D"), ([(0.2, 499999999, 0)], 3600, False, False, ""),     # ...to the point
             ([(0.14, 0, 0)], 86400, False, False, ""), ([(0.15, 0, 0)], 604800, False, False, "W"), ([(0.14, 0, 0)], 604800, False, False, ""),
             ([(0.2, 500000000, 0)], 604800, False, False, "W"), ([(0.2, 499999999, 0)], 604800, False, False, ""),
             ([(1, 0, 0)], 0, False, True, "S"), ([(1, 0, 0)], 0, False, False, ""), ([(1, 3000000000, 0)], 0, False, True, "F"),
             ([(0.06, 0, 0)], 0, False, True, "S"), ([(0.05, 0, 0)], 0, False, True, ""), ([(1, 0, 0)], 0, True, True, "O"),
             ([(0.2, 100000000, 0)], 0, True, False, "O"), ([(0.2, 99999999, 0)], 0, True, True, ""),
             ([(0.2, 100000000, 0)], 72000, True, False, ""),                            # once, and a timer that is not worth a daily: neither
             ([(0.06, 0, 0)], 0, True, True, ""),                                        # once, and too little at 200: not one to farm either
             ([(1, 200000000, 0)], 0, False, True, "F"), ([(1, 199999999, 0)], 0, False, True, ""), ([(1, 200000000, 0)], 0, False, False, "")]
    for awards, timer, once, give, want in kinds:
        assert xp_tier(awards, timer, once, give) == want, (awards, timer, once, give, want, xp_tier(awards, timer, once, give))
    assert xp_label(["Old Medal"], ["A"]) == "Old Medal for A" and xp_label([], ["A", "B"]) == "A or B"
    assert xp_label(["x", "y", "z"], ["A", "B", "C", "D"]) == "x or 2 others for A or 3 others"
    assert xp_words(["Bea's Old_Fang (x2)", "old fang", "bearwait_0507", 7, "30% of a level in xp (at most 5,000) for the two"], "Fang for Bea") == "bearwait beas old two"
    # the widest range of levels any way to a branch allows
    assert xp_levels([200, 150], [0, 250]) == (150, 0) and xp_levels([200, 150], [260, 250]) == (150, 260) and xp_levels([0, 150], [250, 250]) == (0, 250)
    assert xp_found_by(["A", "B"], ["x"], [{"open": ("o",), "stamp": ("s",), "held": ("h",), "quests": [{"name": "Q1"}, {"name": "Q2"}]},
                                           {"open": (), "stamp": (), "held": (), "quests": []}]) == ["A", "B", "x", "o", "s", "h", "Q1", "Q2"]

    world = toy_xp_world()
    b = Builder(world, all_leaves(world))
    quests = b.build()
    picks = b.xp(quests)
    seen = [(p["tier"], p["label"], p["timer"], p["give"], [world.name(i) for i in p["items"]], p["flags"]) for p in picks]
    # by kind, and within a kind by what they pay at the top. Not among them: the clerk's form and the chore
    # (too little), and what the thief, the controller, the festival's herald and the lost paymaster pay.
    assert seen == [
        ("D", "Bond for Twin Banker", 72000, True, ["Bond"], ["bondwait"]),
        ("D", "Scale for Collector", 72000, True, ["Scale"], ["scalewait"]),
        ("D", "Old Medal for Quartermaster or Second Quartermaster", 72000, True, ["Old Medal"], ["medalwait"]),
        ("D", "Crier", 72000, False, [], ["crierwait"]),
        ("D", "Drill Corporal or Drill Sergeant", 72000, False, [], ["drillwait", "firstdrillwait"]),
        ("W", "Token for Mayor", 604800, True, ["Token"], ["tokendaily", "tokenwait"]),
        ("S", "Back Pay Order or Pay Order for Paymaster", 0, True, ["Back Pay Order", "Pay Order"], []),
        ("O", "Badge for Hand Officer", 0, True, ["Badge"], []),
        ("O", "Shard for Hand Recruiter or Web Recruiter", 0, True, ["Shard"], []),
        ("F", "Lucky Coin for Gambler", 0, True, ["Lucky Coin"], []),
    ], seen
    faces = lambda p: [(br["award"], br["need"], br["lo"], br["hi"], br["open"], br["stamp"], br["held"], sorted(q["name"] for q in br["quests"]))
                       for br in p["branches"]]
    bond, scale, medals, crier, drills, token, orders, badge, shard, coin = picks
    # two bankers under one name: what both ask about and both stamp; the level limits of the one don't hold for the other
    assert faces(bond) == [((0.5, 0, 0), 1, 0, 0, ("bondwait",), (), (), ["Bond for Twin Banker"])], faces(bond)
    # how many of the thing each branch takes (the permits are another thing), and a timer that is stamped
    # and never asked about: it is the pick's timer all the same
    assert [f[:7] for f in faces(scale)] == [((4, 1600000000, 0), 100, 0, 0, (), ("scalewait",), ()), ((0.4, 160000000, 0), 10, 0, 0, (), ("scalewait",), ()),
                                             ((0.04, 16000000, 0), 1, 0, 0, (), ("scalewait",), ())], faces(scale)
    medal = ["Old Medal for Quartermaster", "Old Medal for Second Quartermaster"]
    assert faces(medals) == [((0.6, 1200000000, 0), 1, 0, 0, ("medalfirst", "medalwait"), (), (), medal),
                             ((0.5, 1000000000, 0), 1, 0, 0, ("medalwait",), (), ("medalfirst",), medal)], faces(medals)
    # a script that stamps and asks in one: open while it can stamp
    assert [f[:7] for f in faces(crier)] == [((0.5, 1000000000, 0), 0, 0, 0, ("crierwait",), (), ())], faces(crier)
    # the two drills belong together (both go by the mark of the quest's start); the chore is the same NPCs'
    # and no part of the pick. That the drill was started is asked of nobody: no branch stamps that mark.
    assert [f[:7] for f in faces(drills)] == [((0.3, 400000000, 0), 0, 100, 0, ("drillwait",), (), ()),
                                              ((0.2, 300000000, 0), 0, 100, 0, ("drillstarted", "firstdrillwait"), (), ())], faces(drills)
    assert len(faces(drills)[0][7]) == 2 and all(name.startswith("Drill ") for name in faces(drills)[0][7]), faces(drills)
    assert faces(token)[0][:7] == ((0.25, 0, 5), 1, 200, 0, ("tokendaily", "tokenwait"), (), ()), faces(token)
    assert [f[:7] for f in faces(orders)] == [((1, 0, 0), 1, 0, 0, (), (), ())], faces(orders)
    assert faces(orders)[0][7] == ["Back Pay Order for Paymaster", "Pay Order for Paymaster"], faces(orders)
    # the officer's own society is the one he asks for: only the other one's members are turned away
    assert [f[:7] for f in faces(badge)] == [((0.2, 198157237, 0), 1, 0, 0, ("eldrytchwebmember",), (), ())], faces(badge)
    # either society's shard: a member of one is no longer taken by the other
    assert [f[:7] for f in faces(shard)] == [((0.2, 198157237, 0), 1, 0, 0, ("celestialhandmember", "eldrytchwebmember"), (), ())], faces(shard)
    # a flag that counts hand-ins, with no wait and no end, is nothing to go by; a share of nothing is no branch
    assert [(f[0], f[4], f[5], f[6]) for f in faces(coin)] == [((1, 250000000, 0), (), (), ()), ((0.01, 250000000, 0), (), (), ())], faces(coin)
    assert b.stats["picks of experience"] == 10
    assert b.stats["rewards that are a share of a level, of which the picks are the best"] == 12       # with the chore and the clerk's form

    import tempfile
    with tempfile.TemporaryDirectory() as tmp:
        out = os.path.join(tmp, "toy.tsv")
        write(world, quests, out, "toy stamp", lambda text: None, b.common, picks)
        with open(out, encoding="utf-8") as f:
            lines = f.read().split("\n")
        bare = os.path.join(tmp, "bare.tsv")
        write(world, quests, bare, "toy stamp", lambda text: None, b.common)
        with open(bare, encoding="utf-8") as f:
            plain = f.read().split("\n")
    assert lines[0] == "# WaypointMarker quests 4 | toy stamp" and "%d quests" % len(quests) in lines[1] and ", 10 picks of experience." in lines[1], lines[:2]
    kinds = "".join(l[0] for l in lines if l and l[0] != "#")
    assert re.match(r"F+(XB+){10}(OA*)+(QS+)+\Z", kinds), kinds         # the picks stand between the flags and the things
    number = dict((l.split("\t")[2], l.split("\t")[1]) for l in lines if l.startswith("Q\t"))
    ids = lambda *names: ",".join(str(n) for n in sorted(int(number[name]) for name in names))
    rows = [l for l in lines if l[:2] in ("X\t", "B\t")]
    assert len(rows) == 25, len(rows)
    assert rows[:2] == ["X\tD\t72000\tg\t969:Bond\tbondwait\tBond for Twin Banker\tbondwait",
                        "B\t0.5\t0\t0\t1\t0\t0\tbondwait\t\t\t" + ids("Bond for Twin Banker")], rows[:2]
    assert rows[2:4] == ["X\tD\t72000\tg\t963:Scale\tscalewait\tScale for Collector\tscalewait",
                         "B\t4\t1600000000\t0\t100\t0\t0\t\tscalewait\t\t" + ids("Scale for Collector")], rows[2:4]
    assert rows[6:9] == [
        "X\tD\t72000\tg\t941:Old Medal\tmedalwait\tOld Medal for Quartermaster or Second Quartermaster\tmedalfirst medalwait",
        "B\t0.6\t1200000000\t0\t1\t0\t0\tmedalfirst,medalwait\t\t\t" + ids(*medal),
        "B\t0.5\t1000000000\t0\t1\t0\t0\tmedalwait\t\tmedalfirst\t" + ids(*medal)], rows[6:9]
    assert rows[9] == "X\tD\t72000\tt\t\tcrierwait\tCrier\tcrierwait" and rows[10].startswith("B\t0.5\t1000000000\t0\t0\t0\t0\tcrierwait\t\t\t"), rows[9:11]
    # found by its flags, and by the words of the quests that lead to it less the ones its name has
    assert rows[11] == "X\tD\t72000\tt\t\tdrillwait,firstdrillwait\tDrill Corporal or Drill Sergeant\tdrillstarted drillwait firstdrillwait", rows[11]
    assert rows[12].split("\t")[:10] == ["B", "0.3", "400000000", "0", "0", "100", "0", "drillwait", "", ""], rows[12]
    assert rows[14] == "X\tW\t604800\tg\t955:Token\ttokendaily,tokenwait\tToken for Mayor\ttokendaily tokenwait" \
        and rows[15] == "B\t0.25\t0\t5\t1\t200\t0\ttokendaily,tokenwait\t\t\t" + ids("Token for Mayor"), rows[14:16]
    assert rows[16] == "X\tS\t0\tg\t957:Back Pay Order;953:Pay Order\t\tBack Pay Order or Pay Order for Paymaster\t", rows[16]
    assert rows[17] == "B\t1\t0\t0\t1\t0\t0\t\t\t\t" + ids("Back Pay Order for Paymaster", "Pay Order for Paymaster"), rows[17]
    assert rows[22:] == ["X\tF\t0\tg\t946:Lucky Coin\t\tLucky Coin for Gambler\t", "B\t1\t250000000\t0\t1\t0\t0\t\t\t\t" + ids("Lucky Coin for Gambler"),
                         "B\t0.01\t250000000\t0\t1\t0\t0\t\t\t\t" + ids("Lucky Coin for Gambler")], rows[22:]
    # without the picks the rest of the table is the same, line for line
    assert [l for l in lines[2:] if l[:2] not in ("X\t", "B\t")] == plain[2:] and ", 0 picks of experience." in plain[1]


def selftest():
    text = ("INSERT INTO `weenie` (`class_Id`, `class_Name`, `type`, `last_Modified`)\n"
            "VALUES (900, 'test-npc', 10, '2005-02-09 10:00:00') /* Creature */;\n"
            "INSERT INTO `weenie_properties_string` (`object_Id`, `type`, `value`)\n"
            "VALUES (900,   1, 'Tess, the ''Tester'' (a, b)') /* Name */\n     , (900,   5, 'Line one\\nline two') /* Template */;\n"
            "INSERT INTO `weenie_properties_emote` (`object_Id`, `category`, `probability`, `weenie_Class_Id`, `style`, `substyle`, `quest`, `vendor_Type`, `min_Health`, `max_Health`)\n"
            "VALUES (900,  7 /* Use */,      1, NULL, NULL, NULL, NULL, NULL, NULL, NULL);\n"
            "SET @parent_id = LAST_INSERT_ID();\n"
            "INSERT INTO `weenie_properties_emote_action` (`emote_Id`, `order`, `type`, `message`, `min`, `max`)\n"
            "VALUES (@parent_id,  0,  21 /* InqQuest */, 'Done', NULL, NULL);\n"
            "INSERT INTO `weenie_properties_emote` (`object_Id`, `category`, `probability`, `weenie_Class_Id`, `style`, `substyle`, `quest`, `vendor_Type`, `min_Health`, `max_Health`)\n"
            "VALUES (900, 13 /* QuestFailure */,      1, NULL, NULL, NULL, 'Done', NULL, NULL, NULL);\n"
            "SET @parent_id = LAST_INSERT_ID();\n"
            "INSERT INTO `weenie_properties_emote_action` (`emote_Id`, `order`, `type`, `message`, `min`, `max`)\n"
            "VALUES (@parent_id,  0,  30 /* InqQuestSolves */, 'Count@5', 5, 0x7FFFFFFF);\n"
            "INSERT INTO `weenie_properties_emote` (`object_Id`, `category`, `probability`, `weenie_Class_Id`, `style`, `substyle`, `quest`, `vendor_Type`, `min_Health`, `max_Health`)\n"
            "VALUES (900, 12 /* QuestSuccess */,      1, NULL, NULL, NULL, 'Count@5', NULL, NULL, NULL);\n"
            "SET @parent_id = LAST_INSERT_ID();\n"
            "INSERT INTO `weenie_properties_emote_action` (`emote_Id`, `order`, `type`, `message`, `amount_64`)\n"
            "VALUES (@parent_id,  0,  22 /* StampQuest */, 'Done', NULL)\n     , (@parent_id,  1,  62 /* AwardNoShareXP */, NULL, 5000);\n")
    w = load_weenie(text)
    assert w["wcid"] == 900 and w["type"] == 10, w
    assert w["name"] == "Tess, the 'Tester' (a, b)", w["name"]
    assert w["strs"][5] == "Line one\nline two", repr(w["strs"][5])
    assert len(w["emotes"]) == 3 and w["emotes"][1]["quest"] == "Done"
    ways = walk_entry(w, [w["emotes"][0]])
    assert len(ways) == 3, ways
    paid = [c for c, a in ways if any(x.get("type") == 62 for x in a)]
    assert paid == [(("quest", "done", False), ("solves", "count", 5, 0x7FFFFFFF, True))], paid
    assert flag("KillCount@25") == "killcount" and flag(None) == ""
    assert list(tuples("(1, 'a,b', NULL), (0x10, 'it''s', -2.5);", 0)) == [[1, "a,b", None], [16, "it's", -2.5]]
    x, y, z = rotate((0.7071068, 0, 0, 0.7071068), (1, 0, 0))
    assert abs(x) < 1e-6 and abs(y - 1) < 1e-6 and abs(z) < 1e-6, (x, y, z)
    assert signature([(False, "Hello %s!"), (True, "Well done, you have slain many of the beasts")]) == "@Well done, you have slain many o"
    assert signature([(False, "You pick up a gem from underneath the rock."), (True, "Well done, you have slain")]) == "You pick up a gem from underneat"
    assert signatures([(True, "Greetings, traveler."), (True, "Hi"), (True, "Greetings, traveler."), (False, "The door creaks open.")]) == [
        "@Greetings, traveler.", "The door creaks open."]
    assert join_names(["A", "B", "A", "C", "D"]) == "A, B, C or others" and join_names(["A", "B"]) == "A or B"
    # what counts as words on record: lines that pass through chat, not a box that pops up
    heard = effects(Leaf(900, 7, 0, (), [{"type": 68, "message": "A box that pops up on the screen."},
                                        {"type": 10, "message": "Told to you alone, in chat."},
                                        {"type": 18, "message": "Shown to you alone, in chat."},
                                        {"type": 8, "message": "Said aloud for all to hear."},
                                        {"type": 10, "message": "   "}])).says
    assert heard == [(True, "Told to you alone, in chat."), (False, "Shown to you alone, in chat."),
                     (False, "Said aloud for all to hear.")], heard
    selftest_by_hand()
    selftest_xp()
    print("selftest ok")


def main():
    if "--selftest" in sys.argv:
        selftest()
        return
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    flags = sys.argv[1:]
    cache = flags[flags.index("--cache") + 1] if "--cache" in flags else None
    stamp = flags[flags.index("--stamp") + 1] if "--stamp" in flags else "no stamp"
    flags_out = flags[flags.index("--flags") + 1] if "--flags" in flags else None
    hand_path = flags[flags.index("--by-hand") + 1] if "--by-hand" in flags else None
    args = [a for a in args if a not in (cache, stamp, flags_out, hand_path)]
    base_dir, patch_dir, out_path = args[:3]
    if hand_path is None:
        hand_path = os.path.join(os.path.dirname(os.path.abspath(__file__)), BY_HAND)
    # a file that is not there is an error, not an empty list: the table would come out short and say nothing
    hand = "" if hand_path == "none" else read(hand_path)

    def say(text):
        sys.stderr.write(text + "\n")

    data = None
    if cache and os.path.isfile(cache):
        with open(cache, "rb") as f:
            data = pickle.load(f)
        if isinstance(data, dict) and data.get("form") == DATA_FORM:
            say("read the cache %s" % cache)
        else:
            say("the cache %s was written by another form of this tool: reading the database anew" % cache)
            data = None
    if data is None:
        data = load_world(base_dir, patch_dir, say)
        if cache:
            with open(cache, "wb") as f:
                pickle.dump(data, f, protocol=4)
    t0 = time.time()
    world = World(data)
    leaves = all_leaves(world)
    builder = Builder(world, leaves)
    try:
        quests = builder.build(hand)
    except HandError as e:
        sys.exit("build_quests: %s" % e)
    say("%d ways through %d scripts, %d quests in %.0f s, %d of them written down by hand (%s)"
        % (len(leaves), sum(1 for w in world.W.values() if w["emotes"]), len(quests), time.time() - t0,
           builder.stats["quests written down by hand"], os.path.basename(hand_path)))
    picks = builder.xp(quests)
    say("%d picks of experience (%s), out of %d rewards that are a share of a level"
        % (len(picks), ", ".join("%s %d" % (k, sum(1 for p in picks if p["tier"] == k)) for k in "DWSOF"),
           builder.stats["rewards that are a share of a level, of which the picks are the best"]))
    write(world, quests, out_path, stamp, say, builder.common, picks)
    if flags_out:
        with open(flags_out, "w", encoding="utf-8", newline="\n") as f:
            for key in sorted(world.Q):
                q = world.Q[key]
                words = " ".join(str(q.get("message") or "").split())
                f.write("%s\t%d\t%d\t%s\t%s\n" % (q["name"], q.get("min_Delta") or 0, q.get("max_Solves") or 0, words,
                                                 "K" if key in builder.kills else "-"))
        say("%d quest flags written to %s, %d of them kill counters" % (len(world.Q), flags_out,
                                                                        sum(1 for k in world.Q if k in builder.kills)))
    if "--report" in flags:
        kinds = defaultdict(int)
        for q in quests:
            kinds[q["kind"]] += 1
        say("kinds: %s" % ", ".join("%s %d" % kv for kv in sorted(kinds.items())))
        say("with a step the data can't place: %d; longer than this tool follows: %d"
            % (sum(1 for q in quests if q["holes"]), sum(1 for q in quests if q["cut"])))
        for k, v in sorted(builder.stats.items()):
            say("%s: %d" % (k, v))


if __name__ == "__main__":
    main()
