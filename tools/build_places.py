#!/usr/bin/env python3
# WaypointMarker - Copyright (C) 2026 asalehtx
# SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
# Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
"""Builds the place table that WaypointMarker embeds.

Reads the ACE world database as SQL files (ACE-World-16PY base + ACE-World-16PY-Patches)
and UtilityBelt's dungeon name list, and writes one tab-separated text file.

It needs these folders of the two repositories: 1 RegionDescExtendedData, 2 SpellTableExtendedData,
6 LandBlockExtendedData, 9 WeenieDefaults (Creature, Vendor, Portal, LifeStone, Generic), B GameEventDefDB,
and the patches' Z Misc.

usage:
  build_places.py <base 3-Core dir> <patches dir> <dungeons.csv> <out.tsv> [--report] [--stamp "text"]
  build_places.py --selftest          checks the row parsers and the rotation math, needs no data

The table the plugin embeds is this file's output, gzipped:  gzip -9n < out.tsv > res/places.tsv.gz

NPCs come from two places in the database:
  - landblock_instance rows: the NPC itself stands at a fixed spot;
  - generators: an invisible object stands there and the server spawns the NPC from it
    (weenie_properties_generator). The spot follows ACE's GeneratorProfile.cs: a profile with its own cell
    is an absolute position; otherwise it is the generator's position plus the profile's offset, turned by
    the generator's rotation (the server default use_generator_rotation_offset). Generators tied to a game
    event are only counted when the database has that event switched on for good (state On).

Output lines (tab separated):
  #  comment / version line
  N  name  role  cell  x  y  z          an NPC (role = its Template string, may be empty)
  V  name  role  cell  x  y  z          a vendor
  P  name  dest  cell  x  y  z  dx dy dz  flags  min  max
                                        a portal standing in the world. dest = the landcell it drops you in,
                                        dx dy dz = the spot there. flags: r = can't be tied or portal-recalled,
                                        q = needs a quest flag, x = not a portal to travel by (destroyed, a floor
                                        trap, Olthoi only, advocates only, player-killer status rules, or closed
                                        to players), - = none.
                                        min / max = character level limits, 0 = none
  L  -     -     cell  x  y  z          a lifestone
  S  id  name  cell  x  y  z            a recall spell that always lands on the same spot
  M  xx  255 characters                 which landmass each landblock of column xx (hex) belongs to, south to north:
                                        . = sea, any other character = one landmass (see LAND_CHARS)
  T  name  -     cell  x  y  z          a town or point of interest (ACE points_of_interest)
  D  block name  group                  a dungeon landblock, its name ("" if unknown) and dungeon group number
  E  group name  via  cell  x  y  z     a way into a dungeon group: a portal standing on the surface.
                                        via = the dungeon(s) you pass through first, empty if the portal leads straight in
"""
import os
import re
import sys
from collections import defaultdict

ROW = re.compile(
    r"\(0x([0-9A-Fa-f]{8}),\s*(\d+),\s*0x([0-9A-Fa-f]{8}),\s*(-?[\d.eE+-]+),\s*(-?[\d.eE+-]+),\s*(-?[\d.eE+-]+),"
    r"\s*(-?[\d.eE+-]+),\s*(-?[\d.eE+-]+),\s*(-?[\d.eE+-]+),\s*(-?[\d.eE+-]+),"
    r"\s*(True|False)\s*,\s*'[^']*'\)\s*;?\s*(?:/\*\s*(.*?)\s*\*/)?")
TUPLE = re.compile(r"\(([^()]*)\)")
EVENT = re.compile(r"VALUES\s*\('([^']+)'\s*,\s*-?\d+\s*,\s*-?\d+\s*,\s*(\d+)")
STR = re.compile(r"\(\s*\d+\s*,\s*(\d+)\s*,\s*'((?:[^']|'')*)'\s*\)")
NUM = re.compile(r"\(\s*\d+\s*,\s*(\d+)\s*,\s*(-?\d+)\s*\)")
BOOL = re.compile(r"\(\s*\d+\s*,\s*(\d+)\s*,\s*(True|False)\s*\)")
POS = re.compile(
    r"\(\s*\d+\s*,\s*(\d+)\s*,\s*0x([0-9A-Fa-f]{8})\s*,\s*(-?[\d.eE+-]+)\s*,\s*(-?[\d.eE+-]+)\s*,\s*(-?[\d.eE+-]+)")
WEENIE = re.compile(r"VALUES\s*\(\s*(\d+)\s*,\s*'([^']*)'\s*,\s*(\d+)")
POI = re.compile(r"VALUES\s*\('((?:[^']|'')*)'\s*,\s*(\d+)\)")
ENCOUNTER = re.compile(r"\(0x([0-9A-Fa-f]{4})\s*,\s*\d+\s*,\s*\d+\s*,\s*\d+\s*,")
SPELL_ID = re.compile(r"INSERT INTO `spell`[^;]*?VALUES\s*\(\s*(\d+)\s*,\s*'((?:[^']|'')*)'", re.S)
SPELL_POS = re.compile(
    r"INSERT INTO `spell`\s*\(([^)]*)\)\s*VALUES\s*\(\s*(\d+)\s*,\s*'((?:[^']|'')*)'\s*,\s*0x([0-9A-Fa-f]{8})\s*,"
    r"\s*(-?[\d.eE+-]+)\s*,\s*(-?[\d.eE+-]+)\s*,\s*(-?[\d.eE+-]+)", re.S)
# Recall spells a character can learn. Monsters, traps and NPCs have hundreds of other spells with a landing spot.
RECALL_NAME = re.compile(r"\bRecall\b|^Return to the Keep$|^Call of the Mhoire Forge$")
# One character per landmass in the M rows, biggest landmass first. '.' is sea.
LAND_CHARS = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz"


def read(path):
    with open(path, "r", encoding="utf-8", errors="replace") as f:
        return f.read()


def section(text, table):
    """Yield the text of every INSERT INTO `table` statement."""
    key = "INSERT INTO `%s`" % table
    i = 0
    while True:
        i = text.find(key, i)
        if i < 0:
            return
        j = text.find("INSERT INTO `", i + len(key))
        k = text.find("\n\n", i)
        end = min(x for x in (j, k, len(text)) if x >= 0)
        yield text[i:end]
        i = end


class Weenie(object):
    __slots__ = ("wcid", "kind", "sub", "name", "template", "attackable", "radar", "pk", "dest", "ctype", "fname", "obj",
                 "mask", "minlvl", "maxlvl", "quest", "advocate", "dead")


def load_weenies(root, sub_has_sql):
    out = {}
    base = os.path.join(root, "9 WeenieDefaults")
    if sub_has_sql:
        base = os.path.join(base, "SQL")
    for kind in ("Creature", "Vendor", "Portal", "LifeStone"):
        top = os.path.join(base, kind)
        if not os.path.isdir(top):
            continue
        for dirpath, dirs, files in os.walk(top):
            dirs.sort()
            for fn in sorted(files):
                if not fn.endswith(".sql"):
                    continue
                text = read(os.path.join(dirpath, fn))
                m = WEENIE.search(text)
                if not m:
                    continue
                w = Weenie()
                w.wcid = int(m.group(1))
                w.kind = kind
                w.sub = os.path.basename(dirpath)
                w.fname = fn[:-4].split(" ", 1)[1].strip() if " " in fn else fn[:-4]
                w.name = None
                w.template = ""
                w.attackable = None
                w.radar = None
                w.pk = None
                w.dest = None
                w.ctype = None
                w.obj = False
                w.mask = None                                  # PortalBitmask; none stored means unrestricted
                w.minlvl = 0
                w.maxlvl = 0
                w.quest = False
                w.advocate = False
                w.dead = False                                 # ItemUseable No: can't be used by hand
                for s in section(text, "weenie_properties_string"):
                    for t, v in STR.findall(s):
                        v = v.replace("''", "'").strip()
                        if t == "1":
                            w.name = v
                        elif t == "5":
                            w.template = v
                        elif t == "37" and v:
                            w.quest = True                     # QuestRestriction
                for s in section(text, "weenie_properties_bool"):
                    for t, v in BOOL.findall(s):
                        if t == "19":
                            w.attackable = (v == "True")
                        elif t == "83":
                            w.obj = (v == "True")            # NpcLooksLikeObject: a statue, a crystal, a flower you use
                        elif t == "43":
                            w.advocate = (v == "True")       # AdvocateQuest
                for s in section(text, "weenie_properties_int"):
                    for t, v in NUM.findall(s):
                        if t == "95":
                            w.radar = int(v)
                        elif t == "134":
                            w.pk = int(v)
                        elif t == "2":
                            w.ctype = int(v)
                        elif t == "111":
                            w.mask = int(v)
                        elif t == "16":
                            w.dead = (int(v) == 1)
                        elif t == "86":
                            w.minlvl = max(0, int(v))
                        elif t == "87":
                            w.maxlvl = max(0, int(v))
                for s in section(text, "weenie_properties_position"):
                    for t, cell, x, y, z in POS.findall(s):
                        if t == "2":
                            w.dest = (int(cell, 16), float(x), float(y), float(z))
                if not w.name:
                    w.name = w.fname
                out[w.wcid] = w
    return out


class Generator(object):
    __slots__ = ("wcid", "name", "event", "profiles")


def load_generators(root, sub_has_sql):
    """Every weenie that spawns things into the world: wcid -> Generator.
    profiles = [(spawned wcid, absolute cell or 0, x, y, z)], only the ones that put something in the world
    (OnTop, Scatter, Specific), not the ones that fill a pack, a hand, a shop or a treasure roll."""
    out = {}
    base = os.path.join(root, "9 WeenieDefaults")
    if sub_has_sql:
        base = os.path.join(base, "SQL")
    for kind in ("Generic", "Creature", "Vendor"):
        top = os.path.join(base, kind)
        if not os.path.isdir(top):
            continue
        for dirpath, dirs, files in os.walk(top):
            dirs.sort()
            for fn in sorted(files):
                if not fn.endswith(".sql"):
                    continue
                text = read(os.path.join(dirpath, fn))
                if "weenie_properties_generator" not in text:
                    continue
                m = WEENIE.search(text)
                if not m:
                    continue
                g = Generator()
                g.wcid = int(m.group(1))
                g.name = fn[:-4]
                g.event = ""
                g.profiles = []
                for s in section(text, "weenie_properties_string"):
                    for t, v in STR.findall(s):
                        if t == "34":
                            g.event = v.replace("''", "'").strip()
                for s in section(text, "weenie_properties_generator"):
                    for body in TUPLE.findall(s):
                        f = [x.strip() for x in body.split(",")]
                        if len(f) != 19:
                            continue                       # a "(3917)" inside a comment
                        try:
                            where = int(f[7])
                            if not (where & 0x07) or (where & 0x78):
                                continue
                            g.profiles.append((int(f[2]), int(f[11], 0), float(f[12]), float(f[13]), float(f[14])))
                        except ValueError:
                            continue
                if g.profiles:
                    out[g.wcid] = g
    return out


def load_events(d):
    """Game events: lower-case name -> state (4 = On, 3 = Off, 1 = on by date, 2 = disabled)."""
    out = {}
    if not os.path.isdir(d):
        return out
    for fn in sorted(os.listdir(d)):
        if fn.endswith(".sql"):
            m = EVENT.search(read(os.path.join(d, fn)))
            if m:
                out[m.group(1).lower()] = int(m.group(2))
    return out


def rotate(q, v):
    """Turn vector v by quaternion q = (w, x, y, z), the way System.Numerics.Vector3.Transform does."""
    w, x, y, z = q
    n = (w * w + x * x + y * y + z * z) ** 0.5
    if n < 1e-9:
        return v
    w, x, y, z = w / n, x / n, y / n, z / n
    vx, vy, vz = v
    # t = 2 q x v ;  v' = v + w t + q x t
    tx, ty, tz = 2 * (y * vz - z * vy), 2 * (z * vx - x * vz), 2 * (x * vy - y * vx)
    return (vx + w * tx + (y * tz - z * ty), vy + w * ty + (z * tx - x * tz), vz + w * tz + (x * ty - y * tx))


def load_landblocks(d):
    out = {}
    for fn in sorted(os.listdir(d)):
        if not fn.endswith(".sql"):
            continue
        try:
            lb = int(fn[:-4], 16)
        except ValueError:
            continue
        rows = []
        for line in read(os.path.join(d, fn)).splitlines():
            if "0x" not in line or "landblock_instance_link" in line:
                continue
            m = ROW.search(line)
            if m:
                # wcid, cell, x, y, z, link child, comment, rotation (w, x, y, z)
                rows.append((int(m.group(2)), int(m.group(3), 16), float(m.group(4)), float(m.group(5)),
                             float(m.group(6)), m.group(11) == "True", m.group(12) or "",
                             (float(m.group(7)), float(m.group(8)), float(m.group(9)), float(m.group(10)))))
        out[lb] = rows
    return out


def load_encounters(d):
    """Landblocks (0xXXYY) the wilderness spawn table has anything for. Spawns only stand on land."""
    out = set()
    if not os.path.isdir(d):
        return out
    for fn in sorted(os.listdir(d)):
        if not fn.endswith(".sql"):
            continue
        for m in ENCOUNTER.finditer(read(os.path.join(d, fn))):
            out.add(int(m.group(1), 16))
    return out


def landmasses(land):
    """land = set of landblocks. Returns {landblock: number}, 1 = the biggest landmass, 2 the next ...
    Blocks that share an edge are the same landmass. Sharing only a corner doesn't count: Asheron's island
    touches the mainland that way across a channel one landblock wide, and nobody runs there."""
    comp = {}
    groups = []
    for lb in sorted(land):
        if lb in comp:
            continue
        idx = len(groups)
        members = [lb]
        comp[lb] = idx
        i = 0
        while i < len(members):
            cur = members[i]
            i += 1
            x, y = cur >> 8, cur & 0xFF
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                nx, ny = x + dx, y + dy
                if 0 <= nx <= 254 and 0 <= ny <= 254:
                    nb = (nx << 8) | ny
                    if nb in land and nb not in comp:
                        comp[nb] = idx
                        members.append(nb)
        groups.append(members)
    order = sorted(range(len(groups)), key=lambda i: (-len(groups[i]), groups[i][0]))
    out = {}
    for rank, i in enumerate(order):
        for lb in groups[i]:
            out[lb] = rank + 1
    return out


def load_spells(d):
    """Spell rows: id -> (name, position or None). A row without a position is a spell that lands nowhere fixed."""
    out = {}
    if not os.path.isdir(d):
        return out
    for fn in sorted(os.listdir(d)):
        if not fn.endswith(".sql"):
            continue
        text = read(os.path.join(d, fn))
        m = SPELL_POS.search(text)
        if m and "position_Obj_Cell_ID" in m.group(1):
            out[int(m.group(2))] = (m.group(3).replace("''", "'"),
                                    (int(m.group(4), 16), float(m.group(5)), float(m.group(6)), float(m.group(7))))
            continue
        m = SPELL_ID.search(text)
        if m:
            out[int(m.group(1))] = (m.group(2).replace("''", "'"), None)
    return out


def portal_flags(w):
    """The letters of a P row's flags column."""
    mask = 1 if w.mask is None else w.mask                 # PortalBitmask: 1 unrestricted, 2 no PKs, 4 no PK-lites,
    f = ""                                                 # 8 no non-PKs, 0x10 no summon, 0x20 no recall, 0x40 Olthoi only
    if mask & 0x20:
        f += "r"
    if w.quest:
        f += "q"
    # ItemUseable No: the town portals that were destroyed (rubble you walk through) and the floor traps and
    # conveyances inside dungeons, which only fire when you step on them. Neither is a portal to plan a trip around.
    if mask == 0 or (mask & 0x4E) or w.advocate or w.dead:
        f += "x"
    return f or "-"


def selftest():
    def near(a, b):
        return all(abs(x - y) < 1e-6 for x, y in zip(a, b))

    h = 0.5 ** 0.5
    assert near(rotate((1, 0, 0, 0), (1, 2, 3)), (1, 2, 3)), "no rotation"
    assert near(rotate((h, 0, 0, h), (1, 0, 0)), (0, 1, 0)), "a quarter turn about z takes east to north"
    assert near(rotate((0, 0, 0, 1), (1, 2, 3)), (-1, -2, 3)), "a half turn about z"
    assert near(rotate((h, h, 0, 0), (0, 1, 0)), (0, 0, 1)), "a quarter turn about x takes north to up"
    assert near(rotate((0, 0, 0, 0), (1, 2, 3)), (1, 2, 3)), "a zero quaternion leaves the offset alone"

    m = ROW.search("VALUES (0x7A9B4034,  4769, 0xA9B40000, 87.2695, 156.115, 66.005, -0.402981, 0, 0, 0.915208, False, "
                   "'2024-05-26 19:09:10'); /* Collector Aluvian Gen */")
    assert m and int(m.group(2)) == 4769 and m.group(3) == "A9B40000" and float(m.group(5)) == 156.115, "landblock row"
    assert float(m.group(7)) == -0.402981 and float(m.group(10)) == 0.915208 and m.group(11) == "False", "rotation and link flag"
    assert m.group(12) == "Collector Aluvian Gen", "comment"

    body = ("VALUES (4769, 1, 3917, 120, 1, 1, 1, 4, -1, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0) /* Generate Collector (3917) "
            "(x1 up to max of 1) - Regenerate upon Destruction - Location to (re)Generate: Specific */;")
    tuples = [t for t in TUPLE.findall(body) if len(t.split(",")) == 19]
    assert len(tuples) == 1 and tuples[0].split(",")[2].strip() == "3917", "generator row, not the (3917) in its comment"

    m = EVENT.search("INSERT INTO `event` (`name`, `start_Time`, `end_Time`, `state`, `last_Modified`)\n"
                     "VALUES ('AerfalleExtremeGen', -1, -1, 3 /* GameEventState.Off */, '2021-11-07 08:12:46');")
    assert m and m.group(1) == "AerfalleExtremeGen" and m.group(2) == "3", "event row"
    m = ENCOUNTER.search("VALUES (0x1F71, 70340, 6, 6, '2023-04-09 17:44:47') /* Direlands Invasion Master Gen */")
    assert m and m.group(1) == "1F71", "encounter row"

    # blocks that share an edge are one landmass; a corner or a gap makes another; the biggest one is number 1
    lm = landmasses(set([0x1010, 0x1111, 0x1112, 0x1113, 0x2020, 0x2021]))
    assert lm[0x1111] == 1 and lm[0x1112] == 1 and lm[0x1113] == 1, "landmasses: the biggest is 1"
    assert lm[0x2020] == 2 and lm[0x2021] == 2 and lm[0x1010] == 3, "landmasses: a corner doesn't join"

    m = SPELL_POS.search("INSERT INTO `spell` (`id`, `name`, `position_Obj_Cell_ID`, `position_Origin_X`, `position_Origin_Y`, "
                         "`position_Origin_Z`, `position_Angles_W`, `position_Angles_X`, `position_Angles_Y`, `position_Angles_Z`, "
                         "`last_Modified`)\nVALUES (2931, 'Recall Aphus Lassel', 0xF6820033, 145.7, 49.855, 58.005, -0.467544, 0, 0, "
                         "-0.88397, '2005-02-09 10:00:00');")
    assert m and m.group(2) == "2931" and m.group(4) == "F6820033" and float(m.group(6)) == 49.855, "spell row with a position"
    assert SPELL_POS.search("INSERT INTO `spell` (`id`, `name`, `index`, `last_Modified`)\nVALUES (48, 'Primary Portal Recall', "
                            "4 /* PortalRecallType.LinkedPortalOne */, '2005-02-09 10:00:00');") is None, "spell row without one"
    assert RECALL_NAME.search("Aerlinthe Recall") and RECALL_NAME.search("Return to the Keep"), "recall names"
    assert not RECALL_NAME.search("Portal Sending") and not RECALL_NAME.search("RecallAsmolum 3"), "not recall names"

    w = Weenie()
    w.mask, w.quest, w.advocate, w.dead = None, False, False, False
    assert portal_flags(w) == "-", "no bitmask stored: unrestricted"
    w.mask = 49
    assert portal_flags(w) == "r", "no summon + no recall"
    w.mask, w.quest = 1, True
    assert portal_flags(w) == "q", "quest flag"
    for closed in (0, 9, 61, 65, 829):
        w.mask, w.quest = closed, False
        assert "x" in portal_flags(w), "closed to ordinary players: %d" % closed
    w.mask, w.dead = 49, True
    assert portal_flags(w) == "rx", "a destroyed town portal"
    print("build_places self-test passed")


def main():
    if "--selftest" in sys.argv:
        selftest()
        return
    base_dir, patch_dir, dungeons_csv, out_path = sys.argv[1:5]
    report = "--report" in sys.argv

    weenies = load_weenies(base_dir, True)
    n_base = len(weenies)
    weenies.update(load_weenies(patch_dir, False))

    blocks = load_landblocks(os.path.join(base_dir, "6 LandBlockExtendedData", "SQL"))
    n_base_blocks = len(blocks)
    patched = load_landblocks(os.path.join(patch_dir, "6 LandBlockExtendedData"))
    blocks.update(patched)

    generators = load_generators(base_dir, True)
    generators.update(load_generators(patch_dir, False))
    events = load_events(os.path.join(base_dir, "B GameEventDefDB", "SQL"))
    events.update(load_events(os.path.join(patch_dir, "B GameEventDefDB")))

    names = {}
    for line in read(dungeons_csv).splitlines():
        if "," in line:
            k, v = line.split(",", 1)
            try:
                names[int(k.strip(), 16)] = v.strip()
            except ValueError:
                pass

    # --- which landblocks are dungeons -------------------------------------------------
    # A dungeon sits in its own landblock, away from the land: its coordinates say nothing about
    # where its portal stands. A building's inside (a shop, a windmill, a tower) is in the same
    # landblock as its outside. The database has no terrain, so the test is what stands nearby:
    #   ring = how many landblocks to the nearest one with anything standing outdoors (0 = this one).
    outdoor = set()
    for lb, rows in blocks.items():
        for r in rows:
            if (r[1] & 0xFFFF) < 0x100:
                outdoor.add(lb)
                break
    portal_into = defaultdict(list)   # landblock -> portals whose destination is an indoor cell there
    for w in weenies.values():
        if w.kind == "Portal" and w.dest and (w.dest[0] & 0xFFFF) >= 0x100:
            portal_into[w.dest[0] >> 16].append(w.wcid)

    def ring(lb):
        x, y = lb >> 8, lb & 0xFF
        for rad in range(0, 4):
            for dx in range(-rad, rad + 1):
                for dy in range(-rad, rad + 1):
                    if max(abs(dx), abs(dy)) == rad and (((x + dx) << 8) | (y + dy)) in outdoor:
                        return rad
        return 9

    dungeon = set()
    rings = {}
    for lb in set(blocks) | set(names) | set(portal_into):
        r = rings[lb] = ring(lb)
        if r == 0:
            continue                                  # something stands outdoors here: it's land
        if lb in names:
            dungeon.add(lb)                           # on UtilityBelt's dungeon list
        elif r >= 3:
            dungeon.add(lb)                           # indoor only and far from anything outdoors
        elif r >= 2 and lb in portal_into:
            dungeon.add(lb)                           # indoor only, a portal leads in, nothing outdoors next door

    # Dungeon groups. Dungeon landblocks are packed side by side in the far corner of the map,
    # so touching means nothing by itself. Only blocks that touch AND carry the same name are one dungeon.
    group = {}
    gid = 0
    for lb in sorted(dungeon):
        if lb in group:
            continue
        gid += 1
        stack = [lb]
        group[lb] = gid
        nm = names.get(lb, "")
        while stack and nm:
            cur = stack.pop()
            cx, cy = cur >> 8, cur & 0xFF
            for dx in (-1, 0, 1):
                for dy in (-1, 0, 1):
                    nx, ny = cx + dx, cy + dy
                    if not (0 <= nx <= 255 and 0 <= ny <= 255):
                        continue
                    nb = (nx << 8) | ny
                    if nb in dungeon and nb not in group and names.get(nb, "") == nm:
                        group[nb] = gid
                        stack.append(nb)

    def fmt(v):
        s = ("%.2f" % v).rstrip("0").rstrip(".")
        return "0" if s in ("-0", "") else s

    lines = []
    seen = set()
    counts = defaultdict(int)
    entrances = defaultdict(list)
    inner = defaultdict(set)      # dungeon group -> dungeon groups that hold a portal into it

    junk_name = re.compile(r"(?i)(\bgen$|generator|event watcher|controller|spawner|stop ?gap|\btest\b|invisible|watcher$|^human$|^something$|placeholder|\bbooter\b|\btrap$|\bcaster$)")
    junk_role = re.compile(r"(?i)(controller|booter|invisible|stop ?gap)")

    def is_npc(w):
        if w.kind == "Vendor":
            return True
        if w.kind != "Creature" or w.attackable is True:
            return False
        if w.radar == 8:                                   # yellow dot: NPCs and things you talk to or use
            return True
        if w.radar == 3 and w.pk == 16 and w.ctype == 31:  # white dot humans (the skill-forgetting servants and wardens)
            return w.attackable is False
        return False

    spots = defaultdict(list)     # (kind, name, landblock) -> positions already listed

    def add_npc(w, cell, x, y, z, spawned):
        kind = "V" if w.kind == "Vendor" else "N"
        name = w.name
        if not name or junk_name.search(name) or junk_role.search(w.template or ""):
            return False
        key = (kind, name, cell >> 16, round(x), round(y), round(z))
        if key in seen:
            return False
        if spawned:
            # the same NPC already standing within a few steps: one row is enough
            for px, py, pz in spots[(kind, name, cell >> 16)]:
                if abs(px - x) < 5 and abs(py - y) < 5 and abs(pz - z) < 5:
                    return False
        seen.add(key)
        spots[(kind, name, cell >> 16)].append((x, y, z))
        lines.append("\t".join((kind, name, w.template or "", "%08X" % cell, fmt(x), fmt(y), fmt(z))))
        counts[kind] += 1
        return True

    def spawn(gen, cell, x, y, z, rot, depth):
        """Follows a generator (and generators it spawns, three deep) to the NPCs it puts in the world."""
        if gen.event and events.get(gen.event.lower()) != 4:
            counts["skipped: event not switched on"] += 1
            return
        for wcid, pcell, ox, oy, oz in gen.profiles:
            if pcell:
                c, px, py, pz = pcell, ox, oy, oz
            else:
                dx, dy, dz = rotate(rot, (ox, oy, oz))
                c, px, py, pz = cell, x + dx, y + dy, z + dz
            w = weenies.get(wcid)
            if w is not None and is_npc(w):
                # Only people. Spawned objects (crystals, flowers, arena pedestals) come and go by chance
                # and by timer, so a marker on one would often point at nothing.
                if w.obj:
                    counts["skipped: spawned objects"] += 1
                elif (c >> 16) == (cell >> 16) or pcell:
                    if add_npc(w, c, px, py, pz, True):
                        counts["from generators"] += 1
            elif wcid in generators and depth < 3 and wcid != gen.wcid:
                spawn(generators[wcid], c, px, py, pz, rot, depth + 1)

    for lb in sorted(blocks):
        for wcid, cell, x, y, z, link, comment, rot in blocks[lb]:
            w = weenies.get(wcid)
            if w is None:
                continue
            if is_npc(w):
                add_npc(w, cell, x, y, z, False)
            elif w.kind == "Portal" and w.dest:
                dest_lb = w.dest[0] >> 16
                name = w.name or "Portal"
                key = ("P", name, cell >> 16, round(x), round(y), round(z))
                if key in seen:
                    continue
                seen.add(key)
                lines.append("\t".join(("P", name, "%08X" % w.dest[0], "%08X" % cell, fmt(x), fmt(y), fmt(z),
                                        fmt(w.dest[1]), fmt(w.dest[2]), fmt(w.dest[3]),
                                        portal_flags(w), str(w.minlvl), str(w.maxlvl))))
                counts["P"] += 1
                # a way in: the portal stands outside any dungeon and leads into one
                if dest_lb in dungeon and (cell >> 16) not in dungeon:
                    entrances[group[dest_lb]].append((name, "", cell, x, y, z))
                elif dest_lb in dungeon and (cell >> 16) in dungeon and group[cell >> 16] != group[dest_lb]:
                    inner[group[dest_lb]].add(group[cell >> 16])

    # lifestones
    for lb in sorted(blocks):
        for wcid, cell, x, y, z, link, comment, rot in blocks[lb]:
            w = weenies.get(wcid)
            if w is None or w.kind != "LifeStone":
                continue
            key = ("L", cell >> 16, round(x), round(y), round(z))
            if key in seen:
                continue
            seen.add(key)
            lines.append("\t".join(("L", "-", "-", "%08X" % cell, fmt(x), fmt(y), fmt(z))))
            counts["L"] += 1

    # NPCs the server spawns from generators standing in the world (after the fixed ones, so those win)
    for lb in sorted(blocks):
        for wcid, cell, x, y, z, link, comment, rot in blocks[lb]:
            gen = generators.get(wcid)
            if gen is not None:
                spawn(gen, cell, x, y, z, rot, 0)

    # towns / points of interest
    for fn in ("POIs.sql", "TN POIs.sql"):
        p = os.path.join(patch_dir, "Z Misc", fn)
        if not os.path.isfile(p):
            continue
        for name, wcid in POI.findall(read(p)):
            w = weenies.get(int(wcid))
            if w is None or not w.dest:
                continue
            cell, x, y, z = w.dest
            if (cell >> 16) in dungeon:
                continue
            name = name.replace("''", "'")
            key = ("T", name.lower())
            if key in seen:
                continue
            seen.add(key)
            lines.append("\t".join(("T", name, "-", "%08X" % cell, fmt(x), fmt(y), fmt(z))))
            counts["T"] += 1

    portal_names = defaultdict(lambda: defaultdict(int))
    for wobj in weenies.values():
        if wobj.kind == "Portal" and wobj.dest and (wobj.dest[0] >> 16) in dungeon and wobj.name:
            portal_names[wobj.dest[0] >> 16][wobj.name] += 1
    for lb in sorted(dungeon):
        nm = names.get(lb, "")
        if not nm and lb in portal_names:
            nm = sorted(portal_names[lb].items(), key=lambda kv: (-kv[1], kv[0]))[0][0]
        lines.append("\t".join(("D", "%04X" % lb, nm, str(group[lb]))))
        counts["D"] += 1
    # Dungeons you only reach through another dungeon inherit that dungeon's ways in.
    group_name = {}
    for lb in sorted(dungeon):
        nm = names.get(lb, "")
        if not nm and lb in portal_names:
            nm = sorted(portal_names[lb].items(), key=lambda kv: (-kv[1], kv[0]))[0][0]
        group_name.setdefault(group[lb], nm)
    for _ in range(3):
        added = {}
        for g, froms in inner.items():
            if g in entrances:
                continue
            got = []
            for h in sorted(froms):
                for name, via, cell, x, y, z in entrances.get(h, ()):
                    hop = group_name.get(h, "") or "another dungeon"
                    got.append((name, (via + " > " if via else "") + hop, cell, x, y, z))
            if got:
                added[g] = got
        if not added:
            break
        for g, got in added.items():
            entrances[g] = got

    for g in sorted(entrances):
        done = set()
        for name, via, cell, x, y, z in entrances[g]:
            key = (cell >> 16, round(x), round(y))
            if key in done or len(done) >= 8:
                continue
            done.add(key)
            lines.append("\t".join(("E", str(g), name, via, "%08X" % cell, fmt(x), fmt(y), fmt(z))))
            counts["E"] += 1

    # recall spells that always land on the same spot
    spells = load_spells(os.path.join(base_dir, "2 SpellTableExtendedData", "SQL"))
    spells.update(load_spells(os.path.join(patch_dir, "2 SpellTableExtendedData")))
    for sid in sorted(spells):
        name, pos = spells[sid]
        if pos is None or not RECALL_NAME.search(name):
            continue
        lines.append("\t".join(("S", str(sid), name, "%08X" % pos[0], fmt(pos[1]), fmt(pos[2]), fmt(pos[3]))))
        counts["S"] += 1

    # Which landmass each landblock is on. The database has no terrain, but it has the wilderness spawn table,
    # and spawns only stand on land: a landblock with a spawn, or with anything standing outdoors, is land.
    land = load_encounters(os.path.join(base_dir, "1 RegionDescExtendedData", "SQL"))
    land |= load_encounters(os.path.join(patch_dir, "1 RegionDescExtendedData"))
    n_spawn_blocks = len(land)
    land |= outdoor
    masses = landmasses(land)
    for x in range(255):
        col = []
        for y in range(255):
            n = masses.get((x << 8) | y, 0)
            col.append(LAND_CHARS[n] if 0 < n < len(LAND_CHARS) else ".")
        col = "".join(col)
        if col.strip("."):
            lines.append("M\t%02X\t%s" % (x, col))
            counts["M"] += 1

    with open(out_path, "w", encoding="utf-8", newline="\n") as f:
        stamp = ""
        if "--stamp" in sys.argv:
            stamp = " | " + sys.argv[sys.argv.index("--stamp") + 1]
        f.write("# WaypointMarker places 3" + stamp + "\n")
        f.write("\n".join(lines))
        f.write("\n")

    if report:
        print("weenies: base %d, with patches %d" % (n_base, len(weenies)))
        print("landblocks: base %d, patched %d, total %d" % (n_base_blocks, len(patched), len(blocks)))
        print("dungeon landblocks: %d in %d groups (named %d); groups with a way in: %d"
              % (len(dungeon), gid, sum(1 for d in dungeon if d in names), len(entrances)))
        import collections
        print("  by ring:", dict(sorted(collections.Counter(rings[d] for d in dungeon).items())),
              "| indoor-only blocks left as land:", sum(1 for lb in blocks if lb not in outdoor and lb not in dungeon))
        print("generators: %d definitions that spawn into the world, %d game events (%d switched on)"
              % (len(generators), len(events), sum(1 for v in events.values() if v == 4)))
        sizes = collections.Counter(masses.values())
        print("land: %d landblocks with spawns, %d with either spawns or something outdoors, %d landmasses; biggest: %s"
              % (n_spawn_blocks, len(land), len(sizes), [sizes[i] for i in sorted(sizes)[:12]]))
        pf = collections.Counter()
        for line in lines:
            if line.startswith("P\t"):
                f = line.split("\t")
                pf["closed" if "x" in f[10] else "needs a quest flag" if "q" in f[10] else "level limit" if (f[11] != "0" or f[12] != "0") else "open"] += 1
                if "r" in f[10]:
                    pf["(no tie or recall)"] += 1
        print("portals:", dict(pf))
        print("rows:", dict(counts), "| file bytes:", os.path.getsize(out_path))


if __name__ == "__main__":
    main()
