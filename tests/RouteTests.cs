// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// RouteTests.cs - the fast routes. The planner on a small made-up world (where every number can be worked out by
// hand) and against a slow, obviously right way of finding the best route; then the engine following a route,
// learning recalls and portals from what happens in the game; then the real table.
// Part of the test program in Tests.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using WaypointMarker;

public static partial class Tests
{
    // ============================================================================================
    // A small world. One landblock is 192 m.
    //   The mainland: landblocks 0x10-0x4F both ways, with a bay cut in from the south: x 0x2C-0x33, y 0x10-0x47.
    //   Westham stands west of the bay, Eastwick east of it, both at y 0x30: the straight line between them
    //   crosses the bay. An island (x 0x60-0x67, y 0x20-0x27) has the town of Isle. An islet at 0x70,0x70 has nothing.
    //   Dungeons: the Town Network (0007), a cave that leads from Westham to Eastwick (0101), a mine near Eastwick
    //   (0102) with a deeper level (0103), and an indoor landblock nobody has a name for (0150).

    static AcPos Land(int bx, int by, double x, double y)
    {
        return new AcPos(((uint)bx << 24) | ((uint)by << 16) | 1u, x, y, 0);
    }

    static AcPos Inside(int block, double x, double y, double z)
    {
        return new AcPos(((uint)block << 16) | 0x0100u, x, y, z);
    }

    static readonly AcPos West = Land(0x20, 0x30, 96, 96), East = Land(0x40, 0x30, 96, 96), Isle = Land(0x64, 0x24, 96, 96);
    static readonly AcPos Islet = Land(0x70, 0x70, 96, 96);
    static readonly AcPos Bea = Land(0x41, 0x30, 104, 96);                       // 200 m east of Eastwick
    static readonly AcPos HubDrop = Inside(0x0007, 70, -80, 0);
    static readonly AcPos HubToWest = Inside(0x0007, 53, -30, 0), HubToEast = Inside(0x0007, 53, -40, 0), HubToIsle = Inside(0x0007, 86, -30, 0);
    static readonly AcPos MineIn = Inside(0x0102, 10, 10, 0), Digger = Inside(0x0102, 50, 10, 0), DeepShaft = Inside(0x0102, 60, 10, 0);
    static readonly AcPos DeepIn = Inside(0x0103, 5, 5, 0), Lurker = Inside(0x0103, 25, 5, 0);

    static string N(double v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }

    static string PosCols(AcPos p) { return p.Cell.ToString("X8") + "\t" + N(p.X) + "\t" + N(p.Y) + "\t" + N(p.Z); }

    static string PortalRow(string name, AcPos from, AcPos to, string flags, int min, int max)
    {
        return "P\t" + name + "\t" + to.Cell.ToString("X8") + "\t" + PosCols(from) + "\t" + N(to.X) + "\t" + N(to.Y) + "\t" + N(to.Z)
             + "\t" + flags + "\t" + min + "\t" + max + "\n";
    }

    /// <summary>The small world as table text. extra = more rows; without = portal names to leave out.</summary>
    static string MiniWorldText(string extra, params string[] without)
    {
        StringBuilder b = new StringBuilder("# mini world\n");
        b.Append("D\t0007\tTown Network\t7\nD\t0101\tCave\t11\nD\t0102\tMine\t12\nD\t0103\tDeep\t13\n");
        List<string> rows = new List<string>();
        rows.Add(PortalRow("Portal to Town Network", West.Offset(0, 50, 0), HubDrop, "-", 0, 0));
        rows.Add(PortalRow("Portal to Town Network", East.Offset(0, 50, 0), HubDrop, "-", 0, 0));
        rows.Add(PortalRow("Portal to Town Network", Isle.Offset(0, 50, 0), HubDrop, "-", 0, 0));
        rows.Add(PortalRow("Portal to Westham", HubToWest, West.Offset(10, 0, 0), "-", 0, 0));
        rows.Add(PortalRow("Portal to Eastwick", HubToEast, East.Offset(10, 0, 0), "-", 0, 0));
        rows.Add(PortalRow("Portal to Isle", HubToIsle, Isle.Offset(10, 0, 0), "-", 0, 0));
        // a cave that is the shorter trip on paper: its mouth is 5 m from Westham's middle, its exit drops you 20 m from Bea
        rows.Add(PortalRow("Cave Mouth", West.Offset(0, -5, 0), Inside(0x0101, 10, 10, 0), "r", 0, 0));
        rows.Add(PortalRow("Cave Exit", Inside(0x0101, 30, 10, 0), Bea.Offset(-20, 0, 0), "r", 0, 0));
        // doors that land right next to Bea, each with a catch
        rows.Add(PortalRow("Secret Door", West.Offset(5, 5, 0), Bea.Offset(1, 0, 0), "q", 0, 0));
        rows.Add(PortalRow("Elders' Gate", West.Offset(-5, 5, 0), Bea.Offset(0, 1, 0), "-", 200, 0));
        rows.Add(PortalRow("Novices' Gate", West.Offset(-5, -5, 0), Bea.Offset(0, -1, 0), "-", 0, 50));
        rows.Add(PortalRow("Destroyed Portal to Eastwick", West.Offset(3, -3, 0), Bea.Offset(-1, 0, 0), "rx", 0, 0));
        // the mine near Eastwick and the level below it
        rows.Add(PortalRow("Mine Entrance", East.Offset(300, 300, 0), MineIn, "r", 0, 0));
        rows.Add(PortalRow("Deep Shaft", DeepShaft, DeepIn, "r", 0, 0));
        rows.Add(PortalRow("Mine Exit", Inside(0x0102, 12, 10, 0), East.Offset(300, 290, 0), "r", 0, 0));
        // an indoor landblock the table has no name for: a door into it at Westham, one out of it near Eastwick
        rows.Add(PortalRow("Odd Door", West.Offset(40, 0, 0), Inside(0x0150, 5, 5, 0), "-", 0, 0));
        rows.Add(PortalRow("Odd Exit", Inside(0x0150, 9, 5, 0), East.Offset(50, 50, 0), "-", 0, 0));
        foreach (string row in rows)
        {
            bool skip = false;
            foreach (string name in without) if (row.StartsWith("P\t" + name + "\t", StringComparison.Ordinal)) skip = true;
            if (!skip) b.Append(row);
        }
        b.Append("N\tBea\tBaker\t" + PosCols(Bea) + "\n");
        b.Append("N\tDigger\tMiner\t" + PosCols(Digger) + "\n");
        b.Append("N\tLurker\t\t" + PosCols(Lurker) + "\n");
        b.Append("N\tWilla\tWeaver\t" + PosCols(West.Offset(30, 0, 0)) + "\n");
        b.Append("N\tIda\tFisher\t" + PosCols(Isle.Offset(150, 0, 0)) + "\n");
        b.Append("T\tWestham\t-\t" + PosCols(West) + "\nT\tEastwick\t-\t" + PosCols(East) + "\nT\tIsle\t-\t" + PosCols(Isle) + "\n");
        b.Append("L\t-\t-\t" + PosCols(West.Offset(20, 20, 0)) + "\nL\t-\t-\t" + PosCols(East.Offset(20, 20, 0)) + "\n");
        b.Append("S\t2041\tAerlinthe Recall\t" + PosCols(Islet) + "\n");
        b.Append("S\t4213\tColosseum Recall\t" + PosCols(Isle.Offset(30, 0, 0)) + "\n");
        b.Append("E\t12\tMine Entrance\t\t" + PosCols(East.Offset(300, 300, 0)) + "\n");
        b.Append("E\t13\tMine Entrance\tMine\t" + PosCols(East.Offset(300, 300, 0)) + "\n");
        // the land
        for (int x = 0; x < 255; x++)
        {
            char[] col = new char[255];
            bool any = false;
            for (int y = 0; y < 255; y++)
            {
                char c = '.';
                if (x >= 0x10 && x < 0x50 && y >= 0x10 && y < 0x50 && !(x >= 0x2C && x < 0x34 && y < 0x48)) c = '1';
                else if (x >= 0x60 && x < 0x68 && y >= 0x20 && y < 0x28) c = '2';
                else if (x == 0x70 && y == 0x70) c = '3';
                col[y] = c;
                if (c != '.') any = true;
            }
            if (any) b.Append("M\t" + x.ToString("X2") + "\t" + new string(col) + "\n");
        }
        b.Append(extra ?? "");
        return b.ToString();
    }

    static PlaceTable MiniWorld(string extra, params string[] without)
    {
        return PlaceTable.Parse(new StringReader(MiniWorldText(extra, without)));
    }

    static PortalLink LinkNamed(PlaceTable t, string name, AcPos near)
    {
        PortalLink best = null;
        foreach (PortalLink k in t.Links)
            if (k.Name == name && (best == null || Straight(k.From, near) < Straight(best.From, near))) best = k;
        return best;
    }

    static double Straight(AcPos a, AcPos b)
    {
        double dx = b.GlobalX - a.GlobalX, dy = b.GlobalY - a.GlobalY, dz = b.Z - a.Z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    static List<PortalLink> Open(PlaceTable t, int level)
    {
        List<PortalLink> l = new List<PortalLink>();
        foreach (PortalLink k in t.Links)
            if (!k.Closed && level >= k.MinLevel && (k.MaxLevel == 0 || level <= k.MaxLevel)) l.Add(k);
        return l;
    }

    static string Names(Route r)
    {
        if (r == null) return "(none)";
        List<string> n = new List<string>();
        foreach (RouteStep s in r.Steps) n.Add((s.Kind == StepKind.Run ? "run:" : s.Kind == StepKind.Recall ? "recall:" : "") + s.Name);
        return string.Join(" > ", n.ToArray());
    }

    static Recall MakeRecall(string key, string name, AcPos to, double seconds)
    {
        Recall r = new Recall();
        r.Key = key; r.Name = name; r.How = "cast it"; r.To = to; r.Seconds = seconds;
        return r;
    }

    // ---- the slow, plain way of finding the best time: relax every pair of portals until nothing changes

    static double SlowToGoal(PlaceTable t, RoutePlanner p, AcPos from, AcPos goal, int goalZone, bool whole)
    {
        if (whole) return t.ZoneOf(from) == goalZone ? 0 : double.PositiveInfinity;
        return p.RunSeconds(from, goal);
    }

    /// <summary>Zones where a portal was seen in the game: no doubt about the way through those.</summary>
    static Dictionary<int, bool> slowFamiliar = new Dictionary<int, bool>();

    static double SlowThrough(PlaceTable t, int zone) { return zone != 0 && zone != t.Hub && !slowFamiliar.ContainsKey(zone) ? RoutePlanner.Through : 0; }

    /// <summary>between[i, j] = seconds to run from where portal i drops you to where portal j stands.</summary>
    static double[,] SlowRuns(RoutePlanner p, IList<PortalLink> links)
    {
        int n = links.Count;
        double[,] between = new double[n, n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                between[i, j] = p.RunSeconds(links[i].To, links[j].From);
        return between;
    }

    static double[] SlowCosts(PlaceTable t, RoutePlanner p, IList<PortalLink> links, double[,] between, AcPos goal, int goalZone, bool whole)
    {
        int n = links.Count;
        double[] cost = new double[n];
        for (int i = 0; i < n; i++)
            cost[i] = RoutePlanner.Hop + (links[i].Quest ? RoutePlanner.QuestWait : 0) + SlowToGoal(t, p, links[i].To, goal, goalZone, whole);
        bool changed = true;
        for (int round = 0; changed && round < n + 2; round++)
        {
            changed = false;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    if (i == j || double.IsPositiveInfinity(cost[j])) continue;
                    double c = RoutePlanner.Hop + (links[i].Quest ? RoutePlanner.QuestWait : 0) + SlowThrough(t, links[j].FromZone)
                             + between[i, j] + cost[j];
                    if (c < cost[i] - 1e-9) { cost[i] = c; changed = true; }
                }
        }
        return cost;
    }

    static double SlowBest(PlaceTable t, RoutePlanner p, IList<PortalLink> links, double[] cost, AcPos goal, int goalZone, bool whole,
                           AcPos me, IList<Recall> recalls)
    {
        double best = SlowToGoal(t, p, me, goal, goalZone, whole);
        for (int i = 0; i < links.Count; i++) best = Math.Min(best, p.RunSeconds(me, links[i].From) + cost[i]);
        if (recalls != null)
            foreach (Recall r in recalls)
            {
                double rest = SlowToGoal(t, p, r.To, goal, goalZone, whole);
                for (int i = 0; i < links.Count; i++)
                    rest = Math.Min(rest, SlowThrough(t, t.ZoneOf(r.To)) + p.RunSeconds(r.To, links[i].From) + cost[i]);
                best = Math.Min(best, r.Seconds + rest);
            }
        return best;
    }

    // ============================================================================================
    static void RouteTableTests()
    {
        section = "route table";
        PlaceTable t = MiniWorld(null);
        Check("mini world: portals with a landing spot", t.Links.Count == 17, t.Links.Count.ToString());
        Check("mini world: the Town Network is the hub", t.Hub == 7);
        Check("mini world: land is known", t.HasLand);
        Check("spells read", t.Spells.Count == 2 && t.Spells[0].Id == 2041 && t.Spells[0].Name == "Aerlinthe Recall" && t.Spells[1].To.Cell == Isle.Cell);
        int stones = 0;
        foreach (Place p in t.All) if (p.Kind == PlaceKind.Lifestone) { stones++; Check("a lifestone is called Lifestone", p.Name == "Lifestone" && p.KindWord == "lifestone" && p.Role == ""); }
        Check("lifestones read", stones == 2);

        PortalLink tn = LinkNamed(t, "Portal to Town Network", West);
        Check("portal row: where it stands and lands", Straight(tn.From, West.Offset(0, 50, 0)) < 0.01 && Straight(tn.To, HubDrop) < 0.01);
        Check("portal row: zones", tn.FromZone == 0 && tn.ToZone == 7);
        Check("portal row: no flags", !tn.NoRecall && !tn.Quest && !tn.Closed && tn.MinLevel == 0 && tn.MaxLevel == 0);
        Check("portal row: flag r", LinkNamed(t, "Cave Mouth", West).NoRecall && !LinkNamed(t, "Cave Mouth", West).Closed);
        Check("portal row: flag q", LinkNamed(t, "Secret Door", West).Quest);
        Check("portal row: flags rx", LinkNamed(t, "Destroyed Portal to Eastwick", West).Closed && LinkNamed(t, "Destroyed Portal to Eastwick", West).NoRecall);
        Check("portal row: level limits", LinkNamed(t, "Elders' Gate", West).MinLevel == 200 && LinkNamed(t, "Novices' Gate", West).MaxLevel == 50);
        Place tnPlace = null;
        foreach (Place p in t.All) if (p.Kind == PlaceKind.Portal && p.Name == "Portal to Town Network") { tnPlace = p; break; }
        Check("a portal's place carries its link, and its role is where it leads", tnPlace != null && tnPlace.Link != null && tnPlace.Role == "Town Network", tnPlace == null ? "" : tnPlace.Role);

        // zones: 0 outdoors and inside buildings on land, the dungeon's number, or a number of its own for an unknown indoor landblock
        Check("zone: outdoors", t.ZoneOf(West) == 0 && t.ZoneOf(Islet) == 0);
        Check("zone: a dungeon", t.ZoneOf(HubDrop) == 7 && t.ZoneOf(Digger) == 12 && t.ZoneOf(Lurker) == 13);
        Check("zone: a building on land is the outdoors", t.ZoneOf(new AcPos(0x20300100, 96, 96, 0)) == 0);
        Check("zone: an unknown indoor landblock is its own", t.ZoneOf(Inside(0x0150, 5, 5, 0)) == -0x0150 - 1 && t.ZoneOf(Inside(0x0151, 5, 5, 0)) == -0x0151 - 1);
        Check("mass: mainland, island, islet, sea", t.MassOf(West) == 1 && t.MassOf(East) == 1 && t.MassOf(Isle) == 2 && t.MassOf(Islet) == 3
            && t.MassOf(Land(0x30, 0x20, 96, 96)) == 0 && t.MassOf(Land(0x05, 0x05, 1, 1)) == 0);
        Check("mass: north of the bay is land", t.MassOf(Land(0x30, 0x48, 96, 96)) == 1 && t.MassOf(Land(0x30, 0x47, 96, 96)) == 0);

        // water on the straight line: Westham to Eastwick crosses the bay, 8 of 32 landblocks. The line is looked
        // at in 16 places, 4 of them over the bay.
        Near("water fraction across the bay", t.WaterFraction(West.GlobalX, West.GlobalY, East.GlobalX, East.GlobalY), 4.0 / 16.0, 1e-9);
        // a line just under 5 landblocks long is looked at in 4 places: two on land west of the bay, two in it
        Near("water fraction of a short line: a look per landblock", t.WaterFraction(0x29 * 192.0 + 1, West.GlobalY, 0x2E * 192.0 - 1, West.GlobalY), 2.0 / 4.0, 1e-9);
        // and however long the line, 16 looks: from Westham 9 km east, the bay is 3 of them
        Near("water fraction of a long line: 16 looks", t.WaterFraction(West.GlobalX, West.GlobalY, West.GlobalX + 9000, West.GlobalY), 3.0 / 16.0, 1e-9);
        Near("water fraction over land", t.WaterFraction(West.GlobalX, West.GlobalY, West.GlobalX, West.GlobalY + 3000), 0, 1e-12);
        Near("water fraction: a short hop has none to speak of", t.WaterFraction(West.GlobalX, West.GlobalY, West.GlobalX + 150, West.GlobalY), 0, 1e-12);
        Near("water fraction: off the map counts as water", t.WaterFraction(100, 100, -5000, 100), 1.0, 1e-12);

        Check("portal at a spot", ReferenceEquals(t.LinkAt(West.Offset(1, 51, 0), 6), tn) && t.LinkAt(West.Offset(0, 60, 0), 6) == null);
        Check("portal at a spot: the nearest of two", t.LinkAt(West.Offset(4, 4, 0), 6).Name == "Secret Door" && t.LinkAt(West.Offset(2, -2, 0), 6).Name == "Destroyed Portal to Eastwick");
        Check("portal at a spot: not through a dungeon wall", t.LinkAt(Inside(0x0101, 30, 10, 0), 6).Name == "Cave Exit" && t.LinkAt(Inside(0x0102, 30, 10, 0), 6) == null);
        // the cave's landblock number is also a spot on the map (far out at sea): standing there is not standing in the cave
        Check("portal at a spot: a dungeon's portal isn't found from the map spot with its numbers", t.LinkAt(Land(0x01, 0x01, 30, 10), 6) == null);
        Check("lifestone near", t.LifestoneNear(West, 80) != null && Straight(t.LifestoneNear(West, 80).Pos, West.Offset(20, 20, 0)) < 0.01 && t.LifestoneNear(West, 10) == null);

        // a table without the new columns still reads: its portals are places, with no link to plan with
        PlaceTable old = PlaceTable.Parse(new StringReader("D\t0101\tCave\t11\nP\tCave Mouth\t0101\t20300001\t96\t91\t0\nN\tBea\tBaker\t41300001\t104\t96\t0\n"));
        Check("old portal rows still read", old.All.Count == 3 && old.Links.Count == 0 && !old.HasLand, old.All.Count + " " + old.Links.Count);
        Place oldPortal = null;
        foreach (Place p in old.All) if (p.Kind == PlaceKind.Portal) oldPortal = p;
        Check("old portal row: role is the dungeon it leads to", oldPortal != null && oldPortal.Role == "Cave" && oldPortal.Link == null);
        Check("no land map: the outdoors is one landmass, unknown indoors is the outdoors", old.MassOf(West) == 1 && old.ZoneOf(Inside(0x0150, 5, 5, 0)) == 0);
        // rows that are broken don't take the table down
        PlaceTable broken = PlaceTable.Parse(new StringReader(
            "P\tBad\tZZZZZZZZ\t20300001\t96\t91\t0\t1\t2\t3\t-\t0\t0\nP\tHalf\t01010100\t20300001\t96\t91\t0\t1\t2\nS\tabc\tX\t20300001\t1\t2\t3\n"
          + "S\t99999999999\tX\t20300001\t1\t2\t3\nM\tGG\t111\nM\t20\nL\t-\t-\t20300001\tx\t2\t3\nP\tGood\t41300001\t20300001\t96\t91\t0\t1\t2\t3\tq\t5\t9\n"
          + "P\tShort\t0101\t20300001\t96\t91\t0\t1\t2\t3\t-\t0\t0\n"));           // a landblock where a landcell should be: no landing spot to trust
        Check("broken rows are skipped, good ones kept", broken.Links.Count == 1 && broken.Links[0].Name == "Good" && broken.Links[0].Quest
            && broken.Links[0].MinLevel == 5 && broken.Links[0].MaxLevel == 9 && broken.Spells.Count == 0, broken.Links.Count + " links, " + broken.Spells.Count + " spells, " + broken.All.Count + " places");

        // the real table
        Check("real table: portals with landing spots", table.Links.Count > 4000, table.Links.Count.ToString());
        Check("real table: the Town Network", table.Hub != 0 && table.GroupName(table.Hub) == "Town Network");
        Check("real table: land", table.HasLand && table.MassOf(new AcPos(0xA9B40019, 84, 7, 94)) == 1);
        int closed = 0, quest = 0, norecall = 0, leveled = 0, life = 0;
        foreach (PortalLink k in table.Links)
        {
            if (k.Closed) closed++;
            if (k.Quest) quest++;
            if (k.NoRecall) norecall++;
            if (k.MinLevel > 0 || k.MaxLevel > 0) leveled++;
        }
        foreach (Place p in table.All) if (p.Kind == PlaceKind.Lifestone) life++;
        Check("real table: closed, quest, no-recall and level portals are told apart", closed > 500 && quest > 200 && norecall > 2000 && leveled > 500,
            closed + " " + quest + " " + norecall + " " + leveled);
        Check("real table: lifestones", life > 200, life.ToString());
        Check("real table: recall spells", table.Spells.Count >= 40 && table.Spells.Exists(delegate(RecallSpell sp) { return sp.Id == 2041 && sp.Name == "Aerlinthe Recall"; }));
        bool destroyedOpen = false;
        foreach (PortalLink k in table.Links) if (k.Name.StartsWith("Destroyed ", StringComparison.Ordinal) && !k.Closed) destroyedOpen = true;
        Check("real table: no destroyed town portal is open", !destroyedOpen);
        // Asheron's island touches the mainland at a corner: it must still be another landmass
        Check("real table: Asheron's island is not the mainland", table.MassOf(new AcPos(0xD5990040, 100, 100, 0)) > 1, table.MassOf(new AcPos(0xD5990040, 100, 100, 0)).ToString());
        PortalLink tnCrag = null;
        foreach (PortalLink k in table.Links) if (k.Name == "Portal to Cragstone" && k.FromZone == table.Hub) tnCrag = k;
        Check("real table: the Town Network's portal to Cragstone", tnCrag != null && tnCrag.ToZone == 0 && !tnCrag.Closed);
        AcPos emily = new AcPos(0xBC9E0100, 9.52482, 108.187, 70.005);
        if (tnCrag != null) Near("real table: it lands 255 m from Emily Yarow", Geo.Distance2D(tnCrag.To, emily), 255, 3);
        Check("real table: Emily's house is the outdoors for running", table.ZoneOf(emily) == 0);
    }

    // ============================================================================================
    static void PlannerTests()
    {
        section = "planner";
        PlaceTable t = MiniWorld(null);
        RoutePlanner p = new RoutePlanner(t);
        p.Speed = 10;
        Near("speed set", p.Speed, 10, 1e-12);
        Check("no goal: no route", p.Plan(West, null) == null && !p.HasGoal);

        // ---- running
        Near("run: over land", p.RunSeconds(West, West.Offset(0, 500, 0)), 500 * 1.2 / 10, 1e-9);
        Near("run: height doesn't count outdoors", p.RunSeconds(West, new AcPos(West.Cell, West.X + 300, West.Y + 400, 250)), 500 * 1.2 / 10, 1e-9);
        Near("run: in a dungeon, height and all", p.RunSeconds(Inside(0x0102, 0, 0, 0), Inside(0x0102, 30, 0, 40)), 50 * 1.5 / 10, 1e-9);
        Near("run: across the bay counts for more", p.RunSeconds(West, East), 6144 * 1.2 / 10 * (1 + 2 * 4.0 / 16.0), 1e-6);
        Check("run: not to an island", double.IsPositiveInfinity(p.RunSeconds(East, Isle)) && double.IsPositiveInfinity(p.RunSeconds(Isle, Islet)));
        Check("run: not between zones", double.IsPositiveInfinity(p.RunSeconds(West, HubDrop)) && double.IsPositiveInfinity(p.RunSeconds(Digger, Lurker))
            && double.IsPositiveInfinity(p.RunSeconds(Inside(0x0150, 1, 1, 0), Inside(0x0151, 1, 1, 0))));
        Near("run: inside an unknown indoor landblock", p.RunSeconds(Inside(0x0150, 5, 5, 0), Inside(0x0150, 9, 5, 0)), 4 * 1.5 / 10, 1e-9);
        // a spot whose landblock isn't known to be land: reachable from close by, not from far
        AcPos pier = Land(0x2C, 0x30, 10, 96);                                          // just inside the bay
        Check("the pier is not on any landmass", t.MassOf(pier) == 0);
        Near("run: to a pier nearby", p.RunSeconds(Land(0x2B, 0x30, 100, 96), pier), 102 * 1.2 / 10, 1e-9);
        Check("run: not to a pier from far", double.IsPositiveInfinity(p.RunSeconds(West, pier)));
        Near("run: a short hop takes no water count", p.RunSeconds(Land(0x2B, 0x30, 100, 96), Land(0x2B, 0x30, 190, 96)), 90 * 1.2 / 10, 1e-9);

        // ---- the hub route, by hand: 50 m to the portal, 43.46 m in the hub, 190 m to Bea, two hops
        List<PortalLink> open = Open(t, 126);
        Check("who may use what at level 126", open.Count == 14, open.Count.ToString());
        p.SetLinks(open);
        p.SetGoal("Bea", Bea, 0, false);
        Route r = p.Plan(West, null);
        Check("Westham to Bea: through the Town Network", Names(r) == "Portal to Town Network > Portal to Eastwick > run:Bea", Names(r));
        double hub = Math.Sqrt(17 * 17 + 40 * 40);
        Near("hub route: seconds", r.Seconds, 50 * 0.12 + 8 + hub * 0.15 + 8 + 190 * 0.12, 1e-6);
        Near("hub route: on foot instead", r.Direct, 6344 * 0.12 * (1 + 2 * 3.0 / 16.0), 1e-6);
        Near("hub route: first run", r.Steps[0].Meters, 50, 1e-6);
        Near("hub route: the run in the hub", r.Steps[1].Meters, hub, 1e-6);
        Near("hub route: last run", r.Steps[2].Meters, 190, 1e-6);
        Check("hub route: steps carry what they are", r.Steps[0].Kind == StepKind.Portal && r.Steps[0].Link == LinkNamed(t, "Portal to Town Network", West)
            && r.Steps[0].Zone == 0 && r.Steps[1].Zone == 7 && r.Steps[2].Kind == StepKind.Run && Straight(r.Steps[2].Spot, Bea) < 1e-9);
        Check("worked the map out once", p.Plans == 1);
        Near("Via: the first step from where you are is the whole route", p.Via(West, r.Steps[0]), r.Seconds, 1e-9);
        Near("Via: running", p.Via(West, r.Steps[2]), r.Direct, 1e-9);
        Check("Via: a portal you can't run to", double.IsPositiveInfinity(p.Via(Isle, r.Steps[0])));
        Check("asking again doesn't work the map out again", p.Plan(West.Offset(10, 0, 0), null) != null && p.Plans == 1);

        // near the target nothing beats running
        r = p.Plan(Bea.Offset(-150, 0, 0), null);
        Check("150 m away: just run", Names(r) == "run:Bea" && Math.Abs(r.Seconds - r.Direct) < 1e-9, Names(r));
        Near("150 m away: seconds", r.Seconds, 150 * 0.12, 1e-9);
        // in the hub: straight to the right portal
        r = p.Plan(HubDrop, null);
        Check("from inside the Town Network", Names(r) == "Portal to Eastwick > run:Bea" && double.IsPositiveInfinity(r.Direct), Names(r));
        // from the island: no running, but the portals lead there
        r = p.Plan(Isle, null);
        Check("from the island", Names(r) == "Portal to Town Network > Portal to Eastwick > run:Bea" && double.IsPositiveInfinity(r.Direct), Names(r));
        Check("from the islet: no way", p.Plan(Islet, null) == null);

        // ---- the cave is shorter on paper (5 m + 20 m + 20 m), but going through a dungeon costs three minutes of doubt
        Near("the cave would take", 5 * 0.12 + 8 + 20 * 0.15 + 8 + 20 * 0.12, 22.0, 1e-9);
        Check("the hub still wins over the cave", r.Steps[0].Name == "Portal to Town Network");
        RoutePlanner noHub = new RoutePlanner(MiniWorld(null, "Portal to Eastwick"));
        noHub.Speed = 10;
        PlaceTable tNoHub = MiniWorld(null, "Portal to Eastwick");
        noHub = new RoutePlanner(tNoHub);
        noHub.Speed = 10;
        noHub.SetLinks(Open(tNoHub, 126));
        noHub.SetGoal("Bea", Bea, 0, false);
        r = noHub.Plan(West, null);
        Check("without the hub portal: through the cave", Names(r) == "Cave Mouth > Cave Exit > run:Bea", Names(r));
        Near("cave route: seconds, with the dungeon's three minutes", r.Seconds, 22.0 + 180, 1e-6);
        // a portal seen in the game inside the cave makes the cave a place you know: no doubt counted
        List<PortalLink> withSeen = Open(tNoHub, 126);
        PortalLink seenInCave = new PortalLink();
        seenInCave.Name = "Crack in the Wall";
        seenInCave.From = Inside(0x0101, 80, 80, 0);
        seenInCave.To = Islet;
        seenInCave.FromZone = tNoHub.ZoneOf(seenInCave.From);
        seenInCave.ToZone = 0;
        seenInCave.Learned = true;
        withSeen.Add(seenInCave);
        noHub.SetLinks(withSeen);
        r = noHub.Plan(West, null);
        Check("the cave, familiar now", Names(r) == "Cave Mouth > Cave Exit > run:Bea", Names(r));
        Near("familiar cave: no doubt counted", r.Seconds, 22.0, 1e-6);
        // an unknown indoor landblock is a dungeon too, as far as doubt goes
        PlaceTable tOdd = MiniWorld(null, "Portal to Eastwick", "Cave Exit");
        RoutePlanner odd = new RoutePlanner(tOdd);
        odd.Speed = 10;
        odd.SetLinks(Open(tOdd, 126));
        odd.SetGoal("Bea", Bea, 0, false);
        r = odd.Plan(West, null);
        Check("through the unnamed indoor landblock", Names(r) == "Odd Door > Odd Exit > run:Bea", Names(r));
        Near("odd route: seconds", r.Seconds, 40 * 0.12 + 8 + 4 * 0.15 + 180 + 8 + Math.Sqrt(150 * 150 + 50 * 50) * 0.12, 1e-6);

        // ---- a quest portal is a last resort; a level limit and a closed portal are not for the planner to see
        PlaceTable tQuest = MiniWorld(null, "Portal to Eastwick", "Cave Exit", "Odd Exit");
        RoutePlanner q = new RoutePlanner(tQuest);
        q.Speed = 10;
        q.SetLinks(Open(tQuest, 126));
        q.SetGoal("Bea", Bea, 0, false);
        r = q.Plan(West, null);
        Check("nothing else left: the quest door", Names(r) == "Secret Door > run:Bea" && r.Steps[0].Link.Quest, Names(r));
        Near("quest door: counted as ten minutes more", r.Seconds, Math.Sqrt(50) * 0.12 + 8 + 600 + 1 * 0.12, 1e-6);
        // on foot is 19 minutes: the quest door at 10 still wins. From closer, running wins.
        r = q.Plan(Land(0x3C, 0x30, 96, 96), null);
        Check("closer in, running beats the quest door", Names(r) == "run:Bea", Names(r));
        p.SetLinks(Open(t, 250));
        r = p.Plan(West, null);
        Check("level 250 may use the Elders' Gate", Names(r) == "Elders' Gate > run:Bea" && p.Plans == 2, Names(r));
        p.SetLinks(Open(t, 30));
        r = p.Plan(West, null);
        Check("level 30 may use the Novices' Gate", Names(r) == "Novices' Gate > run:Bea", Names(r));
        p.SetLinks(Open(t, 126));

        // ---- recalls: only from where you stand, and only when they help
        List<Recall> recalls = new List<Recall>();
        recalls.Add(MakeRecall("ls", "Lifestone recall", East.Offset(20, 20, 0), 20));
        r = p.Plan(West, recalls);
        Check("a lifestone in Eastwick beats the portals", Names(r) == "recall:Lifestone recall > run:Bea", Names(r));
        Near("recall route: seconds", r.Seconds, 20 + Math.Sqrt(180 * 180 + 20 * 20) * 0.12, 1e-6);
        Check("recall step carries the recall", r.Steps[0].Recall == recalls[0] && Straight(r.Steps[0].Spot, East.Offset(20, 20, 0)) < 1e-9);
        Near("Via: a recall step", p.Via(West, r.Steps[0]), r.Seconds, 1e-9);
        r = p.Plan(Islet, recalls);
        Check("the recall gets you off the islet", Names(r) == "recall:Lifestone recall > run:Bea", Names(r));
        r = p.Plan(Bea.Offset(-100, 0, 0), recalls);
        Check("100 m out the recall is no use", Names(r) == "run:Bea", Names(r));
        recalls.Clear();
        recalls.Add(MakeRecall("48", "Primary Portal Recall", HubDrop, 12));
        r = p.Plan(Islet, recalls);
        Check("a tie on the Town Network", Names(r) == "recall:Primary Portal Recall > Portal to Eastwick > run:Bea", Names(r));
        Near("tie route: seconds (the hub is no dungeon to doubt)", r.Seconds, 12 + hub * 0.15 + 8 + 190 * 0.12, 1e-6);
        recalls.Clear();
        recalls.Add(MakeRecall("48", "Primary Portal Recall", Inside(0x0101, 12, 10, 0), 12));
        r = p.Plan(Islet, recalls);
        Check("a tie into the cave: out by its exit", Names(r) == "recall:Primary Portal Recall > Cave Exit > run:Bea", Names(r));
        Near("cave tie: seconds, doubt included", r.Seconds, 12 + 180 + 18 * 0.15 + 8 + 20 * 0.12, 1e-6);
        recalls.Clear();
        recalls.Add(MakeRecall("2041", "Aerlinthe Recall", Islet, 12));
        Check("a recall to nowhere useful is left out", Names(p.Plan(West, recalls)) == "Portal to Town Network > Portal to Eastwick > run:Bea");

        // ---- goals in dungeons
        p.SetGoal("Digger", Digger, 12, false);
        r = p.Plan(East, null);
        Check("into the mine", Names(r) == "Mine Entrance > run:Digger" && double.IsPositiveInfinity(r.Direct), Names(r));
        Near("mine: seconds (the goal's own dungeon is not doubted)", r.Seconds, Math.Sqrt(2) * 300 * 0.12 + 8 + 40 * 0.15, 1e-6);
        Check("worked the map out again for the new goal", p.Plans == 5, p.Plans.ToString());
        r = p.Plan(MineIn, null);
        Check("in the mine: run", Names(r) == "run:Digger", Names(r));
        Near("in the mine: seconds", r.Seconds, 40 * 0.15, 1e-9);
        p.SetGoal("Lurker", Lurker, 13, false);
        r = p.Plan(East, null);
        Check("to the level below: through the mine", Names(r) == "Mine Entrance > Deep Shaft > run:Lurker", Names(r));
        Near("deep: seconds", r.Seconds, Math.Sqrt(2) * 300 * 0.12 + 8 + 50 * 0.15 + 180 + 8 + 20 * 0.15, 1e-6);
        r = p.Plan(West, null);
        Check("to the level below from Westham", Names(r) == "Portal to Town Network > Portal to Eastwick > Mine Entrance > Deep Shaft > run:Lurker", Names(r));
        // a dungeon as the goal: getting in is the whole trip
        p.SetGoal("Mine", new AcPos(0x01020100, 0, 0, 0), 12, true);
        r = p.Plan(East, null);
        Check("the mine itself: its entrance is the last step", Names(r) == "Mine Entrance", Names(r));
        Near("the mine itself: seconds", r.Seconds, Math.Sqrt(2) * 300 * 0.12 + 8, 1e-6);
        r = p.Plan(Digger, null);
        Check("already in it: nothing to do", r != null && r.Steps.Count == 0 && r.Seconds == 0);
        r = p.Plan(Lurker, null);
        Check("below it: no way back up on record", r == null);

        // ---- from a dungeon to the surface: its exit, with no doubt added (you have to get out anyway)
        p.SetGoal("Bea", Bea, 0, false);
        r = p.Plan(Digger, null);
        Check("out of the mine", Names(r) == "Mine Exit > run:Bea", Names(r));
        Near("out of the mine: seconds", r.Seconds, 38 * 0.15 + 8 + Math.Sqrt(100 * 100 + 290 * 290) * 0.12, 1e-6);

        // ---- speed: runs scale, hops don't
        p.Speed = 20;
        r = p.Plan(West, null);
        Near("twice as fast: seconds", r.Seconds, (50 * 0.12 + hub * 0.15 + 190 * 0.12) / 2 + 16, 1e-6);
        p.Speed = 20.5;
        Near("a 2% change in speed is let go", p.Speed, 20, 1e-12);
        p.Speed = 0;
        Near("no speed: the default", p.Speed, RoutePlanner.DefaultSpeed, 1e-12);
        Near("speed for Run 300", RoutePlanner.SpeedForRunSkill(300), 4 + 11 * 0.6, 1e-12);
        Near("speed for Run 800 and up", RoutePlanner.SpeedForRunSkill(900), 18, 1e-12);
        Near("speed for an unknown Run skill", RoutePlanner.SpeedForRunSkill(0), 10, 1e-12);
        p.ClearGoal();
        Check("goal cleared", p.Plan(West, null) == null && !p.HasGoal);
        Check("Via with no goal", double.IsPositiveInfinity(p.Via(West, r.Steps[0])));
    }

    // ============================================================================================
    /// <summary>Random worlds of portals: the planner must find the same best time as trying everything.</summary>
    static void PlannerAgainstSlowTests()
    {
        section = "planner vs slow";
        PlaceTable t = MiniWorld(null);
        Random rng = new Random(20261129);
        int[] dungeons = { 0x0007, 0x0101, 0x0102, 0x0103, 0x0150 };
        int compared = 0, mismatches = 0, routesFound = 0, withRecall = 0;
        string firstBad = "";
        const int Worlds = 30, Goals = 4, Starts = 10;
        for (int world = 0; world < Worlds; world++)
        {
            // a random spot: mostly on the mainland, sometimes the island, a dungeon, the pier or the islet
            Func<AcPos> spot = delegate
            {
                int kind = rng.Next(100);
                if (kind < 55)
                {
                    for (;;)
                    {
                        AcPos q = Land(0x10 + rng.Next(0x40), 0x10 + rng.Next(0x40), rng.NextDouble() * 192, rng.NextDouble() * 192);
                        if (t.MassOf(q) == 1) return q;
                    }
                }
                if (kind < 67) return Land(0x60 + rng.Next(8), 0x20 + rng.Next(8), rng.NextDouble() * 192, rng.NextDouble() * 192);
                if (kind < 95) return Inside(dungeons[rng.Next(dungeons.Length)], rng.NextDouble() * 120, rng.NextDouble() * 120, rng.Next(3) * 6);
                if (kind < 98) return Land(0x2C + rng.Next(8), 0x40 + rng.Next(8), rng.NextDouble() * 192, rng.NextDouble() * 192);
                return Islet.Offset(rng.Next(-90, 90), rng.Next(-90, 90), 0);
            };
            int n = 6 + rng.Next(30);
            List<PortalLink> links = new List<PortalLink>();
            for (int i = 0; i < n; i++)
            {
                PortalLink k = new PortalLink();
                k.Name = "P" + i;
                k.From = spot();
                k.To = spot();
                k.FromZone = t.ZoneOf(k.From);
                k.ToZone = t.ZoneOf(k.To);
                k.Quest = rng.Next(8) == 0;
                k.Learned = rng.Next(12) == 0;
                links.Add(k);
            }
            slowFamiliar.Clear();
            foreach (PortalLink k in links) if (k.Learned) slowFamiliar[k.FromZone] = true;
            RoutePlanner p = new RoutePlanner(t);
            p.Speed = 6 + rng.NextDouble() * 12;
            p.SetLinks(links);
            double[,] between = SlowRuns(p, links);
            for (int g = 0; g < Goals; g++)
            {
                AcPos goal = spot();
                bool whole = rng.Next(5) == 0 && t.ZoneOf(goal) != 0;
                int goalZone = t.ZoneOf(goal);
                p.SetGoal("goal", goal, goalZone, whole);
                double[] cost = SlowCosts(t, p, links, between, goal, goalZone, whole);
                List<Recall> recalls = new List<Recall>();
                int nr = rng.Next(3);
                for (int i = 0; i < nr; i++) recalls.Add(MakeRecall("r" + i, "R" + i, spot(), 5 + rng.NextDouble() * 20));
                for (int s = 0; s < Starts; s++)
                {
                    AcPos me = spot();
                    double want = SlowBest(t, p, links, cost, goal, goalZone, whole, me, recalls);
                    Route r = p.Plan(me, recalls);
                    double got = r == null ? double.PositiveInfinity : r.Seconds;
                    compared++;
                    bool same = double.IsPositiveInfinity(want) ? double.IsPositiveInfinity(got) : Math.Abs(got - want) <= 1e-6 * Math.Max(1, want);
                    if (!same)
                    {
                        mismatches++;
                        if (firstBad.Length == 0) firstBad = "world " + world + " goal " + g + " start " + s + ": got " + got + " want " + want + " route " + Names(r);
                    }
                    if (r == null) continue;
                    routesFound++;
                    if (r.Steps.Count > 0 && r.Steps[0].Kind == StepKind.Recall) withRecall++;
                    // the steps add up: each portal step's portal stands where the step before leaves you, in zone terms
                    AcPos at = me;
                    bool chain = true;
                    foreach (RouteStep st in r.Steps)
                    {
                        if (st.Kind == StepKind.Recall) { at = st.Recall.To; continue; }
                        if (t.ZoneOf(at) != t.ZoneOf(st.Spot)) chain = false;
                        if (st.Kind == StepKind.Portal) at = st.Link.To;
                    }
                    if (!whole && r.Steps.Count > 0 && r.Steps[r.Steps.Count - 1].Kind != StepKind.Run) chain = false;
                    if (whole && r.Steps.Count > 0 && t.ZoneOf(at) != goalZone) chain = false;
                    if (!chain) { mismatches++; if (firstBad.Length == 0) firstBad = "broken chain: " + Names(r); }
                    // and the first step, taken from here, costs what the route says
                    if (r.Steps.Count > 0 && Math.Abs(p.Via(me, r.Steps[0]) - r.Seconds) > 1e-6 * Math.Max(1, r.Seconds))
                    { mismatches++; if (firstBad.Length == 0) firstBad = "Via disagrees: " + p.Via(me, r.Steps[0]) + " vs " + r.Seconds; }
                }
            }
        }
        slowFamiliar.Clear();
        Check("the planner agrees with trying everything", mismatches == 0, mismatches + " of " + compared + ": " + firstBad);
        Check("and that was a real test", compared == Worlds * Goals * Starts && routesFound > 500 && withRecall > 20, compared + " compared, " + routesFound + " routes, " + withRecall + " with a recall");
    }
}
