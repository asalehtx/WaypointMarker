// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// XpTests.cs - the picks of experience (1.13): the rows of the quest table they come from, the sums, what a pick
// is to a character (open, on a timer, done, not for its level), /wp xp and its list, hiding picks and the
// bonus, the window's XP list, the star on the tracker's timers, and the real table.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using WaypointMarker;

public static partial class Tests
{
    // Ten picks on the small world of the quest tests (MiniQuestText): one of every kind, and one of every way a
    // pick's branches can stand to each other.
    const string XpRowsText = "# mini quests 4 | test stamp\n"
        + "F\tbearwait\tt\t3\n"                                                              // flag rows come first, and are passed over
        // 1: a talk on a daily timer
        + "X\tD\t72000\tt\t\tbearwait\tBea\tbearwait cave hunt task\n"
        + "B\t0.5\t0\t0\t0\t0\t0\tbearwait\t\t\t3\n"
        // 2: a hundred of a thing, ten or one, from level 150 on; only the hundred is on the timer
        + "X\tD\t86400\tg\t501:Bear Fang\tfangwait\tBear Fang for Bea or Willa\n"
        + "B\t4\t1600000000\t0\t100\t150\t0\tfangwait\t\t\t1,2\n"
        + "B\t0.4\t160000000\t0\t10\t150\t0\t\t\t\t1,2\n"
        + "B\t0.04\t16000000\t0\t1\t150\t0\t\t\t\t1,2\n"
        // 3: the first time pays more; its timer is stamped, not asked about
        + "X\tD\t72000\tg\t503:Honey Cake\tzestwait\tHoney Cake for Willa\n"
        + "B\t0.4\t1000000000\t0\t1\t0\t0\tcakefirst\tcakeonce,zestwait\t\t6\n"
        + "B\t0.1\t250000000\t0\t1\t0\t0\t\tzestwait\tcakefirst\t6\n"
        // 4: a weekly, from level 200 on
        + "X\tW\t604800\tg\t506:Golden Apple\tapplewait\tGolden Apple for Digger\n"
        + "B\t0.25\t0\t0\t1\t200\t0\tapplewait\t\t\t10\n"
        // 5: one to save: a whole level at any level, for either of two things
        + "X\tS\t0\tg\t507:Gold Chunk;504:Ore Chunk\t\tGold Chunk or Ore Chunk for Digger\n"
        + "B\t1\t0\t0\t1\t0\t0\t\t\t\t4\n"
        // 6: once: the flag is stamped, not asked about
        + "X\tO\t0\tg\t505:Claw\t\tClaw for Nowhere Man\n"
        + "B\t0.2\t198000000\t0\t1\t0\t0\t\tclawdone\t\t9\n"
        // 7: the dice: two branches nothing tells apart
        + "X\tF\t0\tg\t508:Lucky Coin\t\tLucky Coin for Gambler\n"
        + "B\t1\t250000000\t0\t1\t0\t0\t\t\t\t8\n"
        + "B\t0.01\t250000000\t0\t1\t0\t0\t\t\t\t8\n"
        // 8: an arena: the lesser branch asks about all the better one asks about, and more
        + "X\tD\t3600\tt\t\t\tArena Master\n"
        + "B\t0.7\t328000000\t0\t0\t0\t0\tarenawait\t\t\t7\n"
        + "B\t0.65\t305000000\t0\t0\t0\t0\tarenawait,room18\t\t\t7\n"
        // 9: either guild's shard, and two quests that lead to it
        + "X\tO\t0\tg\t509:Shard\t\tShard for the Guilds\tblue bluemember red redmember willa\n"
        + "B\t0.2\t198157237\t0\t1\t0\t0\tbluemember,redmember\t\t\t2,8\n"
        // 10: only up to level 49
        + "X\tF\t0\tg\t510:Old Token\t\tOld Token for Bea\n"
        + "B\t0.5\t5000000\t0\t1\t0\t49\t\t\t\t1\n";

    static XpTable MiniPicks() { return XpTable.Parse(new StringReader(XpRowsText + MiniQuestText())); }

    static XpPick Pick(XpTable t, string name)
    {
        foreach (XpPick p in t.All) if (p.Name == name) return p;
        return null;
    }

    /// <summary>The engine on the small world with its quests and the ten picks, a level 250 character, and these /myquests lines read.</summary>
    static Engine XpEngine(out FakeGame g, out int now, params string[] lines)
    {
        FakeDrawer d;
        Engine e = QuestEngine(out g, out d);
        e.SetQuestTies(QuestTies.Parse(new StringReader(TieRows)));
        e.SetXp(MiniPicks());
        g.MyLevel = 250;
        utcNow = T0;
        now = Run(e, 1000, 100);
        if (lines.Length > 0)
        {
            Feed(e, lines);
            now = Run(e, now, Engine.TrackQuietMs + 200);
        }
        return e;
    }

    static XpRow XpRowOf(Engine e, string name)
    {
        foreach (XpRow r in e.XpRows) if (r.Pick.Name == name) return r;
        return null;
    }

    static string XpRowText(XpRow r) { return r == null ? "(no row)" : r.Name + " | " + r.Xp + " | " + r.Status + " | " + r.Action + " | " + r.Tone; }

    static string XpNames(Engine e)
    {
        StringBuilder b = new StringBuilder();
        foreach (XpRow r in e.XpRows) b.Append(b.Length > 0 ? ", " : "").Append(r.Pick.Name);
        return b.ToString();
    }

    static string XpLink(int id, string name) { return Engine.Link("X" + id.ToString(CultureInfo.InvariantCulture), name); }

    /// <summary>A flag list for XpRules.Look, made of /myquests lines.</summary>
    static XpRules.FlagSource Flags(params string[] lines)
    {
        Dictionary<string, QuestFlag> by = new Dictionary<string, QuestFlag>(StringComparer.Ordinal);
        foreach (string line in lines)
        {
            QuestFlag f;
            if (!TrackRules.Parse(line, out f)) throw new InvalidOperationException("not a /myquests line: " + line);
            by[f.Key] = f;
        }
        return delegate(string key) { QuestFlag f; return by.TryGetValue(key, out f) ? f : null; };
    }

    static void XpTests(string questTable)
    {
        Engine.UtcSource realClock = Engine.UtcClock;
        TrackRules.LocalTime realZone = TrackRules.Local;
        Engine.UtcClock = delegate { return utcNow; };
        TrackRules.Local = delegate(DateTime utc) { return utc.AddHours(-6); };
        try
        {
            XpTableTests();
            XpSumTests();
            XpLookTests();
            XpCommandTests();
            XpStartTests();
            XpHideTests();
            XpWindowTests();
            XpStarTests();
            XpFaultTests();
            RealXpTests(questTable);
        }
        finally
        {
            Engine.UtcClock = realClock;
            TrackRules.Local = realZone;
        }
    }

    // ============================================================================================
    static void XpTableTests()
    {
        section = "xp: the table's rows";
        XpTable t = MiniPicks();
        Check("ten picks read, numbered in the table's order", t.All.Count == 10 && t.All[0].Id == 1 && t.All[9].Id == 10 && t.All[9].Name == "Old Token for Bea", t.All.Count.ToString());
        XpPick bea = t.All[0], fang = t.All[1], cake = t.All[2], chunk = t.All[4];
        Check("a talk: its kind, its timer, nothing to hand over, the timer the tracker stars", bea.Tier == 'D' && bea.Timer == 72000 && !bea.Give && bea.Items.Length == 0
            && bea.Flags.Length == 1 && bea.Flags[0] == "bearwait" && bea.Name == "Bea");
        Check("...and its one branch: half a level, no bounds, the flag it asks about, the quest that leads to it", bea.Branches.Length == 1 && bea.Branches[0].Share == 0.5
            && bea.Branches[0].Most == 0 && bea.Branches[0].Least == 0 && bea.Branches[0].Need == 0 && bea.Branches[0].Open.Length == 1 && bea.Branches[0].Open[0] == "bearwait"
            && bea.Branches[0].Stamp.Length == 0 && bea.Branches[0].Held.Length == 0 && bea.Branches[0].Quests.Length == 1 && bea.Branches[0].Quests[0] == 3);
        Check("a hand-in: the thing by its class id and its name", fang.Give && fang.Items.Length == 1 && fang.Items[0] == 501 && fang.ItemNames[0] == "Bear Fang" && fang.Timer == 86400);
        Check("...three branches in the table's order, each with how many it takes, its bounds and its level", fang.Branches.Length == 3 && fang.Branches[0].Share == 4.0
            && fang.Branches[0].Most == 1600000000L && fang.Branches[0].Need == 100 && fang.Branches[0].MinLevel == 150 && fang.Branches[0].MaxLevel == 0
            && fang.Branches[1].Share == 0.4 && fang.Branches[1].Need == 10 && fang.Branches[2].Share == 0.04 && fang.Branches[2].Need == 1 && fang.Branches[2].Most == 16000000L
            && fang.Branches[0].Quests.Length == 2 && fang.Branches[0].Quests[1] == 2 && fang.Branches[1].Open.Length == 0);
        Check("what a branch asks about, what it stamps, and what must hold: three lists", cake.Branches[0].Open.Length == 1 && cake.Branches[0].Open[0] == "cakefirst"
            && cake.Branches[0].Stamp.Length == 2 && cake.Branches[0].Stamp[0] == "cakeonce" && cake.Branches[0].Stamp[1] == "zestwait" && cake.Branches[0].Held.Length == 0
            && cake.Branches[1].Open.Length == 0 && cake.Branches[1].Stamp.Length == 1 && cake.Branches[1].Held.Length == 1 && cake.Branches[1].Held[0] == "cakefirst");
        Check("two things one NPC takes for the same reward", chunk.Tier == 'S' && chunk.Items.Length == 2 && chunk.Items[0] == 507 && chunk.ItemNames[0] == "Gold Chunk"
            && chunk.Items[1] == 504 && chunk.ItemNames[1] == "Ore Chunk" && chunk.Flags.Length == 0 && chunk.Timer == 0);
        Check("a level a pick ends at", t.All[9].Branches[0].MaxLevel == 49 && t.All[9].Branches[0].MinLevel == 0);
        Check("the picks a timer belongs to", t.Starred("bearwait").Count == 1 && t.Starred("bearwait")[0] == bea && t.Starred("fangwait")[0] == fang
            && t.Starred("cakefirst").Count == 0 && t.Starred("nosuchflag").Count == 0 && t.Starred(null).Count == 0 && t.Starred("").Count == 0);
        List<XpPick> found = t.Find("bea", true);
        Check("found by a word of the name, in the table's order", found.Count == 3 && found[0] == bea && found[1] == fang && found[2] == t.All[9], found.Count.ToString());
        Check("...by several words in any order, whatever the case", t.Find("WILLA cake", true).Count == 1 && t.Find("WILLA cake", true)[0] == cake && t.Find("digger chunk gold", false)[0] == chunk);
        Check("...and not by nothing, or by a word that is nowhere", t.Find("", true).Count == 0 && t.Find("  ", true).Count == 0 && t.Find("zebra", true).Count == 0 && t.Find("bea zebra", true).Count == 0);
        // what else a pick is found by: the words its row has for that, and the things it takes
        Check("found by a word its name doesn't have: a flag, a quest", t.Find("redmember", true).Count == 1 && t.Find("redmember", true)[0] == t.All[8] && t.Find("hunt task", true)[0] == bea
            && t.Find("hunt", true).Count == 1);
        Check("...by a thing it takes, which the row doesn't have to repeat", t.Find("ore chunk gold chunk", true)[0] == chunk && t.Find("lucky coin", true).Count == 1 && t.Find("fang", true).Count == 1);
        Check("...by words that are partly in the name and partly elsewhere", t.Find("guilds red", true).Count == 1 && t.Find("bea hunt", true).Count == 1 && t.Find("bea hunt", true)[0] == bea);
        Check("where the name has the words, the picks that only have them elsewhere stay out", t.Find("willa", true).Count == 2 && t.Find("willa", true)[0] == fang && t.Find("willa", true)[1] == cake);
        Check("asked for by name only, nothing else counts", t.Find("redmember", false).Count == 0 && t.Find("hunt", false).Count == 0 && t.Find("willa", false).Count == 2 && t.Find("guilds red", false).Count == 0);
        XpTable bare = XpTable.Parse(new StringReader("X\tD\t60\tg\t7:Old Coin\t\tA Thing for Someone\nB\t0.5\t0\t0\t1\t0\t0\t\t\t\t1\n"));
        Check("a row with no such words (a table of another make) is read all the same", bare.All.Count == 1 && bare.Find("old coin", true).Count == 1 && bare.Find("someone", false).Count == 1);
        XpTable marks = XpTable.Parse(new StringReader("X\tD\t60\tt\t\t\tBea's Old-Token (x2)\nB\t0.5\t0\t0\t0\t0\t0\t\t\t\t1\n"));
        Check("a name is kept as it is written, and found (and kept, when hidden) without its punctuation, as a search has words", marks.All[0].Name == "Bea's Old-Token (x2)"
            && marks.All[0].Key == "beas old token x2" && marks.Find("beas token", false).Count == 1 && marks.Find("Bea's old-token", false).Count == 1, marks.All[0].Key);

        // the rows end where the things begin: what comes after is not read, even if it looks like a pick
        XpTable cut = XpTable.Parse(new StringReader("# c\nF\tx\tt\t1\nX\tD\t60\tt\t\t\tOne\nB\t0.5\t0\t0\t0\t0\t0\t\t\t\t1\nO\t1\tBea\nX\tD\t60\tt\t\t\tTwo\nB\t0.5\t0\t0\t0\t0\t0\t\t\t\t1\n"));
        Check("reading stops at the first row that is no flag and no pick", cut.All.Count == 1 && cut.All[0].Name == "One");
        Check("no picks at all is no error", XpTable.Parse(new StringReader("# c\nF\tx\tt\t1\nO\t1\tBea\n")).All.Count == 0 && XpTable.Parse(new StringReader("")).All.Count == 0);
        Check("a line that is no row ends it too", XpTable.Parse(new StringReader("X\tD\t60\tt\t\t\tOne\nB\t0.5\t0\t0\t0\t0\t0\t\t\t\t1\nXYZ\nX\tD\t60\tt\t\t\tTwo\nB\t0.5\t0\t0\t0\t0\t0\t\t\t\t1\n")).All.Count == 1);
        Check("an empty line is passed over, wherever it stands", XpTable.Parse(new StringReader("\nX\tD\t60\tt\t\t\tOne\nB\t0.5\t0\t0\t0\t0\t0\t\t\t\t1\n\n\nX\tD\t60\tt\t\t\tTwo\n\nB\t0.5\t0\t0\t0\t0\t0\t\t\t\t1\n")).All.Count == 2);

        // rows that can't be read are left out, with what hangs on them
        string good = "X\tD\t60\tt\t\t\tGood\nB\t0.5\t0\t0\t0\t0\t0\t\t\t\t1\n";
        string[] badPicks =
        {
            "X\tQ\t60\tt\t\t\tBad kind\n", "X\tDW\t60\tt\t\t\tTwo kinds\n", "X\tD\tsoon\tt\t\t\tBad timer\n", "X\tD\t-60\tt\t\t\tA timer below nothing\n",
            "X\tD\t60\tx\t\t\tBad how\n", "X\tD\t60\tt\t\t\t \n", "X\tD\t60\tg\t\t\tNothing to hand over\n", "X\tD\t60\tg\tBear Fang\t\tA thing with no id\n",
            "X\tD\t60\tt\t\tNo name\n",
        };
        bool dropped = true;
        string kept = "";
        foreach (string bad in badPicks)
        {
            XpTable one = XpTable.Parse(new StringReader(bad + "B\t0.5\t0\t0\t0\t0\t0\t\t\t\t1\n" + good));
            if (one.All.Count != 1 || one.All[0].Name != "Good" || one.All[0].Id != 1 || one.All[0].Branches.Length != 1) { dropped = false; kept += bad; }
        }
        Check("a pick's row that can't be read is left out with its branches, and the next one is read", dropped, kept);
        string[] badBranches =
        {
            "B\t0\t0\t0\t0\t0\t0\t\t\t\t1\n", "B\t-0.5\t0\t0\t0\t0\t0\t\t\t\t1\n", "B\thalf\t0\t0\t0\t0\t0\t\t\t\t1\n", "B\tNaN\t0\t0\t0\t0\t0\t\t\t\t1\n",
            "B\tInfinity\t0\t0\t0\t0\t0\t\t\t\t1\n", "B\t0.5\t-1\t0\t0\t0\t0\t\t\t\t1\n", "B\t0.5\t0\tx\t0\t0\t0\t\t\t\t1\n", "B\t0.5\t0\t0\t1.5\t0\t0\t\t\t\t1\n",
            "B\t0.5\t0\t0\t0\tx\t0\t\t\t\t1\n", "B\t0.5\t0\t0\t0\t0\tx\t\t\t\t1\n", "B\t0.5\t0\t0\t0\t0\t0\t\t\t1\n",
        };
        dropped = true;
        kept = "";
        foreach (string bad in badBranches)
        {
            XpTable one = XpTable.Parse(new StringReader("X\tD\t60\tt\t\t\tLame\n" + bad + "B\t0.25\t0\t0\t0\t0\t0\t\t\t\t1\n" + "X\tD\t60\tt\t\t\tEmpty\n" + bad + good));
            if (one.All.Count != 2 || one.All[0].Name != "Lame" || one.All[0].Branches.Length != 1 || one.All[0].Branches[0].Share != 0.25 || one.All[1].Name != "Good" || one.All[1].Id != 2)
            { dropped = false; kept += bad; }
        }
        Check("a branch that can't be read is left out; a pick left with none is too", dropped, kept);
        XpTable odd = XpTable.Parse(new StringReader("B\t0.5\t0\t0\t0\t0\t0\t\t\t\t1\nX\tD\t60\tg\t7:Coin;x:Bad;0:Nothing;8:\t A , a,,B \t  Spaced Out  \nB\t1e-1\t5\t3\t2\t0\t0\tB,b, a\t\t\t3,3,x,0,4\n"));
        Check("a branch before any pick belongs to none", odd.All.Count == 1);
        Check("flags: lower case, trimmed, each once; things: the ones with an id above 0; quests: numbers above 0, each once", odd.All[0].Flags.Length == 2 && odd.All[0].Flags[0] == "a"
            && odd.All[0].Flags[1] == "b" && odd.All[0].Items.Length == 2 && odd.All[0].Items[1] == 8 && odd.All[0].ItemNames[1] == "" && odd.All[0].Name == "Spaced Out"
            && odd.All[0].Branches[0].Open.Length == 2 && odd.All[0].Branches[0].Open[0] == "b" && odd.All[0].Branches[0].Quests.Length == 2 && odd.All[0].Branches[0].Quests[1] == 4
            && odd.All[0].Branches[0].Share == 0.1 && odd.All[0].Branches[0].Most == 5 && odd.All[0].Branches[0].Least == 3 && odd.All[0].Branches[0].Need == 2);

        // read from the packed table as the plugin does: the head alone
        MemoryStream packed = new MemoryStream();
        using (GZipStream z = new GZipStream(packed, CompressionMode.Compress, true))
        {
            byte[] raw = Encoding.UTF8.GetBytes(XpRowsText + MiniQuestText());
            z.Write(raw, 0, raw.Length);
        }
        packed.Position = 0;
        XpTable fromGz = XpTable.LoadGzipHead(packed);
        Check("the same picks from the packed table", fromGz.All.Count == 10 && fromGz.All[2].Branches[1].Held[0] == "cakefirst" && fromGz.Starred("zestwait").Count == 1);
        Check("the quest table reads past the picks' rows, and the flag rows' reader stops before them", QuestTable.Parse(new StringReader(XpRowsText + MiniQuestText())).All.Count == 11
            && QuestTies.Parse(new StringReader(XpRowsText + MiniQuestText())).Rows == 1);
    }

    // ============================================================================================
    static XpBranch Branch(double share, long most, long least)
    {
        XpBranch b = new XpBranch();
        b.Share = share;
        b.Most = most;
        b.Least = least;
        return b;
    }

    static void XpSumTests()
    {
        section = "xp: the sums";
        // the numbers the table's builder checks itself against (tools/build_quests.py, selftest_xp): 2,367,524,267 from 250 to 251
        Check("half of what level 250 takes", XpRules.At(Branch(0.5, 0, 0), 250, 0) == 1183762133L, XpRules.At(Branch(0.5, 0, 0), 250, 0).ToString());
        Check("a whole level, and four of them", XpRules.At(Branch(1, 0, 0), 250, 0) == 2367524267L && XpRules.At(Branch(4, 0, 0), 1, 0) == 4014);
        Check("at most", XpRules.At(Branch(0.5, 1000000000L, 0), 250, 0) == 1000000000L && XpRules.At(Branch(0.5, 1183762133L, 0), 250, 0) == 1183762133L
            && XpRules.At(Branch(0.5, 1183762132L, 0), 250, 0) == 1183762132L);
        Check("at least, which counts after at most", XpRules.At(Branch(0.0001, 0, 5000), 1, 0) == 5000 && XpRules.At(Branch(0.5, 1000, 5000), 250, 0) == 5000
            && XpRules.At(Branch(0.5, 0, 5000), 250, 0) == 1183762133L);
        Check("the level you are on: the top level takes what the one before it took, and a level not known counts as the first", XpRules.At(Branch(1, 0, 0), 275, 0) == XpRules.At(Branch(1, 0, 0), 274, 0)
            && XpRules.At(Branch(1, 0, 0), 274, 0) > 3390000000L && XpRules.At(Branch(1, 0, 0), 274, 0) < 3391000000L && XpRules.At(Branch(1, 0, 0), 0, 0) == 1003
            && XpRules.At(Branch(1, 0, 0), 999, 0) == XpRules.At(Branch(1, 0, 0), 274, 0));
        Check("a bonus is on top of the bounded figure, rounded", XpRules.At(Branch(0.5, 1000000000L, 0), 250, 12) == 1120000000L && XpRules.At(Branch(0.5, 0, 0), 250, 12) == 1325813589L
            && XpRules.At(Branch(1, 0, 0), 1, 50) == 1504 && XpRules.At(Branch(0.5, 0, 0), 250, 0) == XpRules.At(Branch(0.5, 0, 0), 250, -5), XpRules.At(Branch(0.5, 0, 0), 250, 12).ToString());
        Check("it grows with you up to its bound, and not past it", XpRules.Grows(Branch(0.5, 0, 0), 250) && !XpRules.Grows(Branch(0.5, 0, 0), 274) && !XpRules.Grows(Branch(0.5, 0, 0), 275)
            && !XpRules.Grows(Branch(0.5, 1000000000L, 0), 250) && XpRules.Grows(Branch(0.5, 1500000000L, 0), 250) && !XpRules.Grows(null, 250));

        string[,] shorts =
        {
            { "0", "0" }, { "512", "512" }, { "999", "999" }, { "1000", "1K" }, { "1499", "1K" }, { "1500", "2K" }, { "903479", "903K" }, { "999499", "999K" },
            { "999500", "1.00M" }, { "1488806", "1.49M" }, { "9994999", "9.99M" }, { "9995000", "10.0M" }, { "12549999", "12.5M" }, { "12550000", "12.6M" },
            { "99949999", "99.9M" }, { "99950000", "100M" }, { "344000000", "344M" }, { "999499999", "999M" }, { "999500000", "1.00B" }, { "1183762133", "1.18B" },
            { "1695225700", "1.70B" }, { "3390451400", "3.39B" }, { "20000000000", "20.00B" }, { "-5", "0" },
        };
        string wrong = "";
        for (int i = 0; i < shorts.GetLength(0); i++)
        {
            string got = XpRules.Short(long.Parse(shorts[i, 0], CultureInfo.InvariantCulture));
            if (got != shorts[i, 1]) wrong += shorts[i, 0] + " -> " + got + " (want " + shorts[i, 1] + "); ";
        }
        Check("three figures: thousands, millions, billions", wrong.Length == 0, wrong);
        Check("a share in words", XpRules.Percent(0.3) == "30%" && XpRules.Percent(0.125) == "12.5%" && XpRules.Percent(4) == "400%" && XpRules.Percent(0.035) == "3.5%" && XpRules.Percent(0.003) == "0.3%");
        XpLook sure = new XpLook(), unsure = new XpLook();
        sure.Low = sure.High = 596000000L;
        unsure.Low = 147000000L;
        unsure.High = 344000000L;
        Check("one figure, or from and to where the table can't tell", XpRules.Range(sure) == "596M" && XpRules.Brief(sure) == "596M" && XpRules.Range(unsure) == "147M to 344M" && XpRules.Brief(unsure) == "147M+");
        Check("a wait in words that change once a minute at the most", Engine.XpSpan(590000) == "6d 19h" && Engine.XpSpan(18720) == "5h 12m" && Engine.XpSpan(3600) == "1h 0m"
            && Engine.XpSpan(3599) == "59m" && Engine.XpSpan(60) == "1m" && Engine.XpSpan(59) == "under 1m" && Engine.XpSpan(0) == "under 1m");
    }

    // ============================================================================================
    static void XpLookTests()
    {
        section = "xp: what a pick is to you";
        XpTable t = MiniPicks();
        XpPick bea = t.All[0], fang = t.All[1], cake = t.All[2], apple = t.All[3], chunk = t.All[4], claw = t.All[5], coin = t.All[6], arena = t.All[7], shard = t.All[8], token = t.All[9];
        long now = T0;
        XpRules.FlagSource none = Flags();

        // ---- a timer
        XpLook look = XpRules.Look(bea, 250, 0, now, none, 0);
        Check("not on your list: open, and what it pays at your level", look.State == XpRules.Open && look.Branch == bea.Branches[0] && look.Low == 1183762133L && look.High == look.Low
            && !look.InPack && look.ReadyAt == 0 && look.Pick == bea);
        look = XpRules.Look(bea, 250, 0, now, Flags(QLine("bearwait", 3, now - 1000, "Bear wait", -1, 72000)), 0);
        Check("its timer running: waiting, until the timer ends", look.State == XpRules.Waiting && look.ReadyAt == now + 71000 && look.Low == 1183762133L && look.Branch == bea.Branches[0], look.State + " " + look.ReadyAt);
        Check("...to the second", XpRules.Look(bea, 250, 0, now, Flags(QLine("bearwait", 3, now - 71999, "Bear wait", -1, 72000)), 0).State == XpRules.Waiting
            && XpRules.Look(bea, 250, 0, now, Flags(QLine("bearwait", 3, now - 72000, "Bear wait", -1, 72000)), 0).State == XpRules.Open);
        Check("its solves used up: done", XpRules.Look(bea, 250, 0, now, Flags(QLine("bearwait", 5, now - 999999, "Bear wait", 5, 72000)), 0).State == XpRules.Done
            && XpRules.Look(bea, 250, 0, now, Flags(QLine("bearwait", 5, now - 999999, "Bear wait", 5, 72000)), 0).Branch == null);
        Check("solves left and the wait over: open", XpRules.Look(bea, 250, 0, now, Flags(QLine("bearwait", 4, now - 999999, "Bear wait", 5, 72000)), 0).State == XpRules.Open);
        Check("a flag of another quest says nothing", XpRules.Look(bea, 250, 0, now, Flags(QLine("fangwait", 1, now - 10, "Fang wait", -1, 86400)), 0).State == XpRules.Open);
        Check("the server's own test of a flag: on the list, and out of solves or on its wait", !XpRules.Holds(null, now)
            && XpRules.Holds(Flags(QLine("a", 1, now - 10, "x", 1, 0))("a"), now) && !XpRules.Holds(Flags(QLine("a", 0, now - 10, "x", 1, 0))("a"), now)
            && XpRules.Holds(Flags(QLine("a", 1, now - 10, "x", -1, 60))("a"), now) && !XpRules.Holds(Flags(QLine("a", 1, now - 60, "x", -1, 60))("a"), now)
            && !XpRules.Holds(Flags(QLine("a", 7, now - 10, "x", -1, 0))("a"), now) && XpRules.Holds(Flags(QLine("a", 0, now - 10, "x", 0, 0))("a"), now)
            && XpRules.Holds(Flags(QLine("a", 1, now - 10, "x", 1, 60))("a"), now + 999));

        // ---- how many of the thing
        look = XpRules.Look(fang, 250, 0, now, none, 0);
        Check("none of the thing in the pack: what a hundred pay", look.State == XpRules.Open && look.Branch == fang.Branches[0] && look.Low == 1600000000L && look.High == look.Low && !look.InPack);
        look = XpRules.Look(fang, 250, 0, now, none, 37);
        Check("37 in the pack: what ten pay, and it is in the pack", look.State == XpRules.Open && look.InPack && look.Branch == fang.Branches[1] && look.Low == 160000000L && look.High == look.Low && look.Have == 37);
        Check("...9: what one pays; 100: the hundred; 10: the ten", XpRules.Look(fang, 250, 0, now, none, 9).Branch == fang.Branches[2] && XpRules.Look(fang, 250, 0, now, none, 9).Low == 16000000L
            && XpRules.Look(fang, 250, 0, now, none, 100).Branch == fang.Branches[0] && XpRules.Look(fang, 250, 0, now, none, 99).Branch == fang.Branches[1]
            && XpRules.Look(fang, 250, 0, now, none, 10).Branch == fang.Branches[1] && XpRules.Look(fang, 250, 0, now, none, 1).Branch == fang.Branches[2]);
        XpRules.FlagSource fangRuns = Flags(QLine("fangwait", 1, now - 400, "Fang wait", -1, 86400));
        look = XpRules.Look(fang, 250, 0, now, fangRuns, 0);
        Check("the hundred's timer running and nothing in the pack: the lesser branches are open (they have no timer)", look.State == XpRules.Open && look.Branch == fang.Branches[1] && !look.InPack && look.Low == 160000000L);
        look = XpRules.Look(fang, 250, 0, now, fangRuns, 150);
        Check("...with 150 in the pack: ten of them pay now", look.State == XpRules.Open && look.InPack && look.Branch == fang.Branches[1]);
        Check("a talk has nothing to carry", !XpRules.Look(bea, 250, 0, now, none, 5).InPack);
        // a timer the hand-in itself starts holds back the next lot, unless that lot is in the pack already: all of it
        XpTable crate = XpTable.Parse(new StringReader("X\tD\t86400\tg\t601:Scale\tscalewait\tScales by the Hundred\nB\t4\t0\t0\t100\t0\t0\t\tscalewait\t\t1\n"));
        XpRules.FlagSource scaleRuns = Flags(QLine("scalewait", 1, now - 400, "Scale wait", -1, 86400));
        Check("a timer the hand-in starts, and too few of the thing in the pack to hand in: still waiting", XpRules.Look(crate.All[0], 250, 0, now, scaleRuns, 37).State == XpRules.Waiting
            && XpRules.Look(crate.All[0], 250, 0, now, scaleRuns, 0).State == XpRules.Waiting && !XpRules.Look(crate.All[0], 250, 0, now, scaleRuns, 37).InPack
            && XpRules.Look(crate.All[0], 250, 0, now, scaleRuns, 99).ReadyAt == now + 86000);
        Check("...with all it takes: open, for the timer was for getting them", XpRules.Look(crate.All[0], 250, 0, now, scaleRuns, 100).State == XpRules.Open
            && XpRules.Look(crate.All[0], 250, 0, now, scaleRuns, 100).InPack);

        // ---- the level
        look = XpRules.Look(fang, 149, 0, now, none, 100);
        Check("below its level: not for you yet, and from which level", look.State == XpRules.Level && look.FromLevel == 150 && look.Branch == null && !look.InPack);
        Check("at its level: open", XpRules.Look(fang, 150, 0, now, none, 0).State == XpRules.Open);
        XpTable steps = XpTable.Parse(new StringReader("X\tF\t0\tg\t7:Coin\t\tBy Steps\nB\t0.5\t0\t0\t1\t200\t0\t\t\t\t1\nB\t0.2\t0\t0\t1\t150\t0\t\t\t\t1\nB\t0.1\t0\t0\t1\t0\t90\t\t\t\t1\n"));
        look = XpRules.Look(steps.All[0], 100, 0, now, none, 0);
        Check("branches that open at different levels: it opens at the lowest of them", look.State == XpRules.Level && look.FromLevel == 150, look.FromLevel.ToString());
        Check("...and between two of them it is open, with what the branch for that level pays", XpRules.Look(steps.All[0], 150, 0, now, none, 0).Branch == steps.All[0].Branches[1]
            && XpRules.Look(steps.All[0], 90, 0, now, none, 0).Branch == steps.All[0].Branches[2] && XpRules.Look(steps.All[0], 200, 0, now, none, 0).Branch == steps.All[0].Branches[0]);
        look = XpRules.Look(token, 126, 0, now, none, 1);
        Check("past its level: not for you, with no level to wait for", look.State == XpRules.Level && look.FromLevel == 0);
        Check("...at its last level: open", XpRules.Look(token, 49, 0, now, none, 0).State == XpRules.Open && XpRules.Look(token, 49, 0, now, none, 0).Low == XpRules.At(token.Branches[0], 49, 0));
        look = XpRules.Look(fang, 0, 0, now, none, 0);
        Check("a level that isn't known holds nothing back, and counts as the first for the sums", look.State == XpRules.Open && look.Low == XpRules.At(fang.Branches[0], 1, 0)
            && XpRules.Look(token, 0, 0, now, none, 0).State == XpRules.Open);

        // ---- the first time, and the times after
        look = XpRules.Look(cake, 250, 0, now, none, 0);
        Check("the first time: the branch for it, and the one for later is not counted in", look.State == XpRules.Open && look.Branch == cake.Branches[0] && look.Low == 947009707L && look.High == look.Low, look.Low + " " + look.High);
        string first = QLine("cakefirst", 1, now - 500000, "First cake", 1, 0), once = QLine("cakeonce", 1, now - 500000, "Cake once", 1, 0);
        look = XpRules.Look(cake, 250, 0, now, Flags(first, once, QLine("zestwait", 2, now - 72000, "Zest wait", -1, 72000)), 0);
        Check("after it: the lesser branch, open when the timer is over", look.State == XpRules.Open && look.Branch == cake.Branches[1] && look.Low == 236752427L, look.State + " " + look.Low);
        look = XpRules.Look(cake, 250, 0, now, Flags(first, once, QLine("zestwait", 2, now - 100, "Zest wait", -1, 72000)), 0);
        Check("...waiting while it runs", look.State == XpRules.Waiting && look.Branch == cake.Branches[1] && look.ReadyAt == now + 71900 && look.Low == 236752427L);
        look = XpRules.Look(cake, 250, 0, now, Flags(first, once, QLine("zestwait", 2, now - 100, "Zest wait", -1, 72000)), 1);
        Check("...unless the cake is in the pack already: the timer was for getting one", look.State == XpRules.Open && look.InPack && look.Branch == cake.Branches[1]);
        look = XpRules.Look(cake, 250, 0, now, Flags(QLine("zestwait", 1, now - 100, "Zest wait", -1, 72000)), 0);
        Check("the timer running before any first time: the first-time branch waits", look.State == XpRules.Waiting && look.Branch == cake.Branches[0] && look.ReadyAt == now + 71900);
        look = XpRules.Look(cake, 250, 0, now, Flags(once), 0);
        Check("a flag the first time stamps, used up, with the mark of it missing: nothing is open", look.State == XpRules.Done);

        // ---- once
        Check("once: open until its flag is on the list", XpRules.Look(claw, 250, 0, now, none, 0).State == XpRules.Open && XpRules.Look(claw, 250, 0, now, none, 0).Low == 198000000L
            && XpRules.Look(claw, 250, 0, now, Flags(QLine("clawdone", 1, now - 50, "Claw done", 1, 0)), 0).State == XpRules.Done);
        Check("...and still worth handing in when another claw is in the pack: the server doesn't ask", XpRules.Look(claw, 250, 0, now, Flags(QLine("clawdone", 1, now - 50, "Claw done", 1, 0)), 1).State == XpRules.Open);
        Check("either guild's member is no longer taken by the other", XpRules.Look(shard, 250, 0, now, none, 0).State == XpRules.Open
            && XpRules.Look(shard, 250, 0, now, Flags(QLine("redmember", 1, now - 50, "Red", 1, 0)), 1).State == XpRules.Done
            && XpRules.Look(shard, 250, 0, now, Flags(QLine("bluemember", 1, now - 50, "Blue", 1, 0)), 0).State == XpRules.Done);

        // ---- two flags of one branch, each with a wait: open when the later one is over
        look = XpRules.Look(shard, 250, 0, now, Flags(QLine("bluemember", 1, now - 100, "Blue", -1, 1000), QLine("redmember", 1, now - 100, "Red", -1, 3000)), 0);
        Check("two waits on one branch: it is open when the later one is over", look.State == XpRules.Waiting && look.ReadyAt == now + 2900, look.State + " " + (look.ReadyAt - now));
        look = XpRules.Look(shard, 250, 0, now, Flags(QLine("bluemember", 1, now - 100, "Blue", -1, 3000), QLine("redmember", 1, now - 100, "Red", -1, 1000)), 0);
        Check("...whichever of the two the table names first", look.State == XpRules.Waiting && look.ReadyAt == now + 2900, look.State + " " + (look.ReadyAt - now));

        // ---- branches the table can't tell apart
        look = XpRules.Look(coin, 250, 0, now, none, 0);
        Check("the dice: from the least to the most", look.State == XpRules.Open && look.Branch == coin.Branches[0] && look.High == 250000000L && look.Low == 23675243L, look.Low + " " + look.High);
        look = XpRules.Look(arena, 250, 0, now, none, 0);
        Check("a lesser branch that asks about all the best one asks about, and more: it may be the one", look.State == XpRules.Open && look.Branch == arena.Branches[0] && look.High == 328000000L && look.Low == 305000000L);
        look = XpRules.Look(arena, 250, 0, now, Flags(QLine("room18", 1, now - 50, "Room 18", 1, 0)), 0);
        Check("...until a flag closes it: then the best one is sure", look.State == XpRules.Open && look.High == 328000000L && look.Low == 328000000L);
        look = XpRules.Look(arena, 250, 0, now, Flags(QLine("arenawait", 1, now - 600, "Arena wait", -1, 3600)), 0);
        Check("both waiting on the same flag: waiting, from the least to the most", look.State == XpRules.Waiting && look.ReadyAt == now + 3000 && look.High == 328000000L && look.Low == 305000000L);
        look = XpRules.Look(fang, 250, 0, now, none, 100);
        Check("a lesser branch that asks about less is what is left when the best is closed: no doubt about the best", look.Low == look.High && look.Low == 1600000000L);
        Check("the same with a bonus counted on both ends", XpRules.Look(coin, 250, 12, now, none, 0).High == 280000000L && XpRules.Look(coin, 250, 12, now, none, 0).Low == 26516272L,
            XpRules.Look(coin, 250, 12, now, none, 0).Low.ToString());

        // ---- two that wait: the better one; of two that pay the same, the sooner
        XpTable two = XpTable.Parse(new StringReader("X\tD\t60\tt\t\t\tTwo timers\nB\t0.5\t0\t0\t0\t0\t0\ta\t\t\t1\nB\t0.2\t0\t0\t0\t0\t0\tb\t\t\t1\n"
            + "X\tD\t60\tt\t\t\tTwins\nB\t0.5\t0\t0\t0\t0\t0\ta\t\t\t1\nB\t0.5\t0\t0\t0\t0\t0\tb\t\t\t1\n"));
        XpRules.FlagSource both = Flags(QLine("a", 1, now - 10, "A", -1, 500), QLine("b", 1, now - 10, "B", -1, 100));
        look = XpRules.Look(two.All[0], 250, 0, now, both, 0);
        Check("two branches waiting: it goes by the better one, however long that takes", look.State == XpRules.Waiting && look.Branch == two.All[0].Branches[0] && look.ReadyAt == now + 490 && look.Low == look.High);
        look = XpRules.Look(two.All[1], 250, 0, now, both, 0);
        Check("...and of two that pay the same, by the one that is ready first", look.State == XpRules.Waiting && look.Branch == two.All[1].Branches[1] && look.ReadyAt == now + 90);
        look = XpRules.Look(two.All[0], 250, 0, now, Flags(QLine("a", 1, now - 10, "A", -1, 500)), 0);
        Check("one open, one waiting: open, with what the open one pays", look.State == XpRules.Open && look.Branch == two.All[0].Branches[1] && look.Low == XpRules.At(two.All[0].Branches[1], 250, 0));
        Check("one done, one waiting: waiting", XpRules.Look(two.All[0], 250, 0, now, Flags(QLine("a", 1, now - 10, "A", 1, 500), QLine("b", 1, now - 10, "B", -1, 100)), 0).State == XpRules.Waiting);
        Check("both done: done", XpRules.Look(two.All[0], 250, 0, now, Flags(QLine("a", 1, now - 10, "A", 1, 500), QLine("b", 1, now - 10, "B", 1, 100)), 0).State == XpRules.Done);

        // ---- the status column, and the row's tone
        int tone;
        Check("a timer that is off: Ready, in green", Engine.XpStatus(XpRules.Look(bea, 250, 0, now, none, 0), 250, now, out tone) == "Ready" && tone == TrackRules.Good);
        Check("a weekly the same", Engine.XpStatus(XpRules.Look(apple, 250, 0, now, none, 0), 250, now, out tone) == "Ready" && tone == TrackRules.Good);
        Check("in the pack: said so, in green, whatever its kind", Engine.XpStatus(XpRules.Look(chunk, 250, 0, now, none, 2), 250, now, out tone) == "In pack" && tone == TrackRules.Good
            && Engine.XpStatus(XpRules.Look(fang, 250, 0, now, none, 3), 250, now, out tone) == "In pack" && tone == TrackRules.Good);
        Check("one to save, while it still grows", Engine.XpStatus(XpRules.Look(chunk, 250, 0, now, none, 0), 250, now, out tone) == "Save for 274" && tone == TrackRules.Plain
            && Engine.XpStatus(XpRules.Look(chunk, 273, 0, now, none, 0), 273, now, out tone) == "Save for 274");
        Check("...and at the level it was saved for, no longer", Engine.XpStatus(XpRules.Look(chunk, 274, 0, now, none, 0), 274, now, out tone) == "No timer"
            && Engine.XpStatus(XpRules.Look(chunk, 275, 0, now, none, 0), 275, now, out tone) == "No timer" && tone == TrackRules.Plain);
        Check("once, and one to farm: plain", Engine.XpStatus(XpRules.Look(claw, 250, 0, now, none, 0), 250, now, out tone) == "Once" && tone == TrackRules.Plain
            && Engine.XpStatus(XpRules.Look(coin, 250, 0, now, none, 0), 250, now, out tone) == "No timer" && tone == TrackRules.Plain);
        Check("waiting: how long, plain", Engine.XpStatus(XpRules.Look(bea, 250, 0, now, Flags(QLine("bearwait", 3, now - 1000, "Bear wait", -1, 72000)), 0), 250, now, out tone) == "in 19h 43m"
            && tone == TrackRules.Plain, Engine.XpStatus(XpRules.Look(bea, 250, 0, now, Flags(QLine("bearwait", 3, now - 1000, "Bear wait", -1, 72000)), 0), 250, now, out tone));

        // ---- all there is to say about a pick, in a line
        XpTable many = XpTable.Parse(new StringReader("X\tF\t0\tg\t7:Coin\t\tFive Ways\nB\t0.5\t0\t0\t5\t0\t0\t\t\t\t1\nB\t0.4\t0\t0\t4\t0\t0\t\t\t\t1\nB\t0.3\t0\t0\t3\t0\t0\t\t\t\t1\n"
            + "B\t0.2\t0\t0\t2\t0\t0\t\t\t\t1\nB\t0.1\t0\t0\t1\t0\t0\t\t\t\t1\n"));
        string five = Engine.XpAbout(XpRules.Look(many.All[0], 250, 0, now, none, 0), 250, now);
        Check("more ways than three: the three best, and how many there are in all", five == "Five Ways: 50% of a level for 5, or 40% for 4, or 30% for 3, or less (5 ways in all). No timer. At level 250: 1.18B.", five);
    }

    // ============================================================================================
    static void XpCommandTests()
    {
        section = "xp: /wp xp";
        FakeGame g; int now;
        Engine e = XpEngine(out g, out now);
        int mark = g.Chat.Count;
        e.Command("xp");
        string want = "[WP] Best XP at level 250: 9 open. No quest list yet, so timers aren't known: /wp tracker refresh, or type /myquests.\n"
            + "[WP] 1. " + XpLink(5, "Gold Chunk or Ore Chunk for Digger") + ": 2.37B. No timer. Save it for 274.\n"
            + "[WP] 2. " + XpLink(2, "Bear Fang for Bea or Willa") + ": 1.60B. Ready.\n"
            + "[WP] 3. " + XpLink(1, "Bea") + ": 1.18B. Ready.\n"
            + "[WP] 4. " + XpLink(3, "Honey Cake for Willa") + ": 947M. Ready.\n"
            + "[WP] 5. " + XpLink(4, "Golden Apple for Digger") + ": 592M. Ready.\n"
            + "[WP] 6. " + XpLink(8, "Arena Master") + ": 305M to 328M. Ready.\n"
            + "[WP] 7. " + XpLink(9, "Shard for the Guilds") + ": 198M. Once.\n"
            + "[WP] 8. " + XpLink(6, "Claw for Nowhere Man") + ": 198M. Once.\n"
            + "[WP] 1 more open. Click one, or /wp xp 1. /wp xp all lists every one.\n";
        Check("the list: what is open, the best first, eight of them, each a link", Said(g, mark) == want, Said(g, mark));
        Check("a link is ours, and names the pick by its number in the table", XpLink(5, "x") == "<Tell:IIDString:" + Engine.LinkId + ":X5>x</Tell>");
        Check("nothing was marked, no quest started, nothing sent", e.Target == null && e.Quest == null && g.Typed.Count == 0);

        // with a quest list: timers, a first time had, a thing done once
        string[] lines =
        {
            QLine("bearwait", 3, T0 - 1000, "Bear task wait", -1, 72000),                // 19h 43m to go
            QLine("fangwait", 1, T0 - 86400 + 90, "Fang wait", -1, 86400),               // a minute and a half
            QLine("cakefirst", 1, T0 - 500000, "First cake", 1, 0), QLine("cakeonce", 1, T0 - 500000, "Cake once", 1, 0),
            QLine("zestwait", 9, T0 - 80000, "Zest wait", -1, 72000),                    // over
            QLine("clawdone", 1, T0 - 50, "Claw done", 1, 0),
            QLine("filler1", 1, T0 - 50, "Filler one", 1, 0), QLine("filler2", 1, T0 - 50, "Filler two", 1, 0),
        };
        e = XpEngine(out g, out now, lines);
        g.Pack[504] = 2;                    // two Ore Chunks
        g.PackByName["Lucky Coin"] = 1;     // and a coin the game gives no class id for
        mark = g.Chat.Count;
        e.Command("xp");
        want = "[WP] Best XP at level 250: 7 open, 1 on a timer.\n"
            + "[WP] 1. " + XpLink(5, "Gold Chunk or Ore Chunk for Digger") + ": 2.37B. In your pack (2).\n"
            + "[WP] 2. " + XpLink(4, "Golden Apple for Digger") + ": 592M. Ready.\n"
            + "[WP] 3. " + XpLink(8, "Arena Master") + ": 305M to 328M. Ready.\n"
            + "[WP] 4. " + XpLink(3, "Honey Cake for Willa") + ": 237M. Ready.\n"
            + "[WP] 5. " + XpLink(9, "Shard for the Guilds") + ": 198M. Once.\n"
            + "[WP] 6. " + XpLink(2, "Bear Fang for Bea or Willa") + ": 160M. Ready.\n"
            + "[WP] 7. " + XpLink(7, "Lucky Coin for Gambler") + ": 23.7M to 250M. In your pack.\n"
            + "[WP] Next off its timer: Bea in 19h 43m. Click one, or /wp xp 1. /wp xp all lists every one.\n";
        Check("with your quest list and your pack: timers, a first time had, what you carry", Said(g, mark) == want, Said(g, mark));
        Check("the pack was read once for it, in one go", g.PackReads == 1 && g.PackLooks == 0, g.PackReads + " " + g.PackLooks);

        mark = g.Chat.Count;
        e.Command("xp all");
        want = "[WP] Best XP at level 250: 7 open, 1 on a timer.\n"
            + "[WP] 1. " + XpLink(5, "Gold Chunk or Ore Chunk for Digger") + ": 2.37B. In your pack (2).\n"
            + "[WP] 2. " + XpLink(4, "Golden Apple for Digger") + ": 592M. Ready.\n"
            + "[WP] 3. " + XpLink(8, "Arena Master") + ": 305M to 328M. Ready.\n"
            + "[WP] 4. " + XpLink(3, "Honey Cake for Willa") + ": 237M. Ready.\n"
            + "[WP] 5. " + XpLink(9, "Shard for the Guilds") + ": 198M. Once.\n"
            + "[WP] 6. " + XpLink(2, "Bear Fang for Bea or Willa") + ": 160M. Ready.\n"
            + "[WP] 7. " + XpLink(7, "Lucky Coin for Gambler") + ": 23.7M to 250M. In your pack.\n"
            + "[WP] 8. " + XpLink(1, "Bea") + ": 1.18B, in 19h 43m.\n"
            + "[WP] 9. " + XpLink(10, "Old Token for Bea") + ": you are past its level.\n"
            + "[WP] 10. " + XpLink(6, "Claw for Nowhere Man") + ": done.\n";
        Check("/wp xp all: every one, with the ones on a timer, not for your level, and done", Said(g, mark) == want, Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp list");
        Check("/wp xp list is the same", Said(g, mark) == want);
        mark = g.Chat.Count;
        e.Command("xp ALL");
        Check("...and so is /wp xp ALL: the command's words in any case", Said(g, mark) == want);
        mark = g.Chat.Count;
        e.Command("xp all gems");
        e.Command("xp help me");
        Check("with more words after it, all or help is a name to look for", Said(g, mark) == "[WP] No pick matches \"all gems\". /wp xp lists them; /wp quest all gems looks through every quest.\n"
            + "[WP] No pick matches \"help me\". /wp xp lists them; /wp quest help me looks through every quest.\n", Said(g, mark));

        // the fang's timer runs out: the hundred is open again
        utcNow = T0 + 91;
        mark = g.Chat.Count;
        e.Command("xp");
        Check("a timer that ran out since: its pick is back at what it pays in full", SaidIn(g, mark, "1. " + XpLink(5, "Gold Chunk or Ore Chunk for Digger"))
            && SaidIn(g, mark, "2. " + XpLink(2, "Bear Fang for Bea or Willa") + ": 1.60B. Ready.\n"), Said(g, mark));
        utcNow = T0;

        // a number picks from the last list, whichever list that was
        e.Command("xp");
        mark = g.Chat.Count;
        e.Command("xp 2");
        Check("/wp xp 2: the second of the last list is started", e.Quest != null && e.Quest.Name == "Golden Apple" && SaidIn(g, mark, "[WP] Golden Apple for Digger: 25% of a level."), Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp 8");
        Check("a number past the list's end: said, and nothing changes", Said(g, mark) == "[WP] The list has 7. /wp xp 1 picks the first.\n" && e.Quest.Name == "Golden Apple", Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp 0");
        Check("...and 0 the same", Said(g, mark) == "[WP] The list has 7. /wp xp 1 picks the first.\n");
        e.Command("xp all");
        e.Command("xp 8");
        Check("after /wp xp all the numbers are that list's", e.Quest.Name == "Cave Bear kill task (Bea)", e.Quest.Name);
        e.Command("quest clear");

        // by name
        mark = g.Chat.Count;
        e.Command("xp digger");
        want = "[WP] 2 picks match \"digger\". Click one, or /wp xp 1:\n"
            + "[WP] 1. " + XpLink(4, "Golden Apple for Digger") + ": 592M. Ready.\n"
            + "[WP] 2. " + XpLink(5, "Gold Chunk or Ore Chunk for Digger") + ": 2.37B. In your pack (2).\n";
        Check("/wp xp digger: the picks with that word, in the table's order", Said(g, mark) == want && e.Quest == null, Said(g, mark));
        e.Command("xp 2");
        Check("...and a number picks from them", e.Quest != null && e.Quest.Name == "Digger: Miner's Pick");
        e.Command("quest clear");
        mark = g.Chat.Count;
        e.Command("xp honey cake");
        Check("one match: it is started", e.Quest != null && e.Quest.Name == "Honey Cake for Willa" && SaidIn(g, mark, "[WP] Honey Cake for Willa: 40% of a level (at most 1,000,000,000), or 10% (at most 250,000,000)."), Said(g, mark));
        e.Command("quest clear");
        mark = g.Chat.Count;
        e.Command("xp redmember");
        Check("a word that is in no name but in a pick's flags: found, and started", e.Quest == null && e.QuestResults.Count == 2 && g.Chat[mark].StartsWith("[WP] Shard for the Guilds: 20% of a level", StringComparison.Ordinal), Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp ore chunk");
        Check("...or a thing it takes", e.Quest != null && e.Quest.Name == "Digger: Miner's Pick", Said(g, mark));
        e.Command("quest clear");
        mark = g.Chat.Count;
        e.Command("xp zebra crossing");
        Check("no match: said, with where else to look", Said(g, mark) == "[WP] No pick matches \"zebra crossing\". /wp xp lists them; /wp quest zebra crossing looks through every quest.\n" && e.Quest == null, Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp 1");
        Check("a number after a search that found nothing still picks from the last list there was", e.Quest != null && e.Quest.Name == "Golden Apple", Said(g, mark));
        e.Command("quest clear");

        // help, and the plugin's own
        mark = g.Chat.Count;
        e.Command("xp help");
        Check("/wp xp help: five lines that say what it goes by and what the table is", g.Chat.Count == mark + 5 && SaidIn(g, mark, "your quest list (the tracker's Refresh, or /myquests), your level and your pack")
            && SaidIn(g, mark, "The table is the stock game's.") && SaidIn(g, mark, "/wp xp bonus <percent>") && SaidIn(g, mark, "/wp xp hide <text>"), Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp ?");
        Check("/wp xp ? is the same", g.Chat.Count == mark + 5);
        mark = g.Chat.Count;
        e.Command("help");
        Check("/wp help has a line for it", SaidIn(g, mark, "[WP] /wp xp: the best experience for your level, what is open to you first. /wp xp all | <text> | hide <text> | bonus <percent> | help\n"), Said(g, mark));
        mark = g.Chat.Count;
        e.Command("status");
        Check("/wp status says how many picks there are", SaidIn(g, mark, "[WP] XP picks: 10 on record (/wp xp).\n"), Said(g, mark));
        Check("in all of it, nothing was sent to the server", g.Typed.Count == 0);

        // a level the game can't say, and one it says late
        e = XpEngine(out g, out now);
        g.MyLevel = 0;
        mark = g.Chat.Count;
        e.Command("xp");
        Check("level not known: said, and no list", Said(g, mark) == "[WP] Your level isn't known yet. Try again in a moment.\n", Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp bea");
        e.Command("xp all");
        e.Click("X1");
        Check("...the same for a name, for every one, and for a click", g.Chat.Count == mark + 3 && g.Count("Your level isn't known yet.") == 4 && e.Quest == null, Said(g, mark));
        g.WhoThrows = true;
        mark = g.Chat.Count;
        e.Command("xp");
        Check("a game that throws when asked who you are: the same line, nothing thrown", Said(g, mark) == "[WP] Your level isn't known yet. Try again in a moment.\n");
        g.WhoThrows = false;
        g.MyLevel = 100;
        mark = g.Chat.Count;
        e.Command("xp");
        Check("a lower level: less of everything, and the picks above it are left out", SaidIn(g, mark, "[WP] Best XP at level 100: 7 open.") && !SaidIn(g, mark, "Bear Fang") && !SaidIn(g, mark, "Golden Apple")
            && SaidIn(g, mark, "1. " + XpLink(5, "Gold Chunk or Ore Chunk for Digger") + ": 68.8M."), Said(g, mark));
        e.Command("xp all");
        Check("...and listed with the level they open at", g.Said(XpLink(2, "Bear Fang for Bea or Willa") + ": from level 150.") && g.Said(XpLink(4, "Golden Apple for Digger") + ": from level 200."));
        g.MyLevel = 274;
        mark = g.Chat.Count;
        e.Command("xp");
        Check("at the level it was saved for, the one to save is just one with no timer", SaidIn(g, mark, "1. " + XpLink(5, "Gold Chunk or Ore Chunk for Digger") + ": 3.39B. No timer.\n"), Said(g, mark));
        mark = g.Chat.Count;
        e.Click("X5");
        Check("...and what is said about it no longer says to keep it", g.Chat[mark] == "[WP] Gold Chunk or Ore Chunk for Digger: 100% of a level. No timer. At level 274: 3.39B.", g.Chat[mark]);
        e.Command("quest clear");

        // a search that lists several reads the pack for what it lists
        e = XpEngine(out g, out now);
        g.Pack[501] = 37;
        mark = g.Chat.Count;
        e.Command("xp bea");
        Check("a search that finds several looks into the pack for them", g.PackReads == 1 && g.Chat.Count == mark + 4
            && g.Chat[mark + 2] == "[WP] 2. " + XpLink(2, "Bear Fang for Bea or Willa") + ": 160M. In your pack (37).", Said(g, mark));
        g.Pack.Clear();
        g.Pack[507] = 2;
        g.Pack[504] = 3;
        mark = g.Chat.Count;
        e.Command("xp");
        Check("two things one pick takes, both in the pack: it counts the one there is most of", SaidIn(g, mark, XpLink(5, "Gold Chunk or Ore Chunk for Digger") + ": 2.37B. In your pack (3).\n"), Said(g, mark));

        // a pack the game can't read
        e = XpEngine(out g, out now);
        g.Pack[504] = 2;
        g.PackReadFails = true;
        mark = g.Chat.Count;
        e.Command("xp");
        Check("a pack that can't be read: nothing counts as carried", SaidIn(g, mark, XpLink(5, "Gold Chunk or Ore Chunk for Digger") + ": 2.37B. No timer. Save it") && !SaidIn(g, mark, "In your pack"), Said(g, mark));
        g.PackReadFails = false;
        g.PackThrows = true;
        mark = g.Chat.Count;
        e.Command("xp");
        Check("...a pack that throws: the same", SaidIn(g, mark, XpLink(5, "Gold Chunk or Ore Chunk for Digger") + ": 2.37B. No timer. Save it") && !SaidIn(g, mark, "In your pack"), Said(g, mark));
        g.PackThrows = false;
        mark = g.Chat.Count;
        e.Command("xp");
        Check("...and read again the next time", SaidIn(g, mark, "In your pack (2)."));

        // all of them on a timer or done: nothing to list, and it says when something will be
        e = XpEngine(out g, out now, QLine("bearwait", 3, T0 - 1000, "Bear task wait", -1, 72000), QLine("f1", 1, T0, "F1", 1, 0), QLine("f2", 1, T0, "F2", 1, 0),
            QLine("f3", 1, T0, "F3", 1, 0), QLine("f4", 1, T0, "F4", 1, 0), QLine("f5", 1, T0, "F5", 1, 0));
        e.SetXp(XpTable.Parse(new StringReader("X\tD\t72000\tt\t\tbearwait\tBea\nB\t0.5\t0\t0\t0\t0\t0\tbearwait\t\t\t3\n")));
        mark = g.Chat.Count;
        e.Command("xp");
        Check("nothing open: said, with what comes off its timer next", Said(g, mark) == "[WP] Best XP at level 250: 0 open, 1 on a timer.\n[WP] Next off its timer: Bea in 19h 43m. /wp xp all lists every one.\n", Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp 1");
        Check("...and a number has no list to pick from: it is taken for a name", Said(g, mark) == "[WP] No pick matches \"1\". /wp xp lists them; /wp quest 1 looks through every quest.\n", Said(g, mark));

        // several on a timer: the soonest first, in what comes next and in the list of every one
        e = XpEngine(out g, out now, QLine("arenawait", 1, T0 - 600, "Arena wait", -1, 3600), QLine("bearwait", 3, T0 - 1000, "Bear task wait", -1, 72000),
            QLine("applewait", 1, T0 - 345600, "Apple wait", -1, 604800), QLine("f1", 1, T0, "F1", 1, 0), QLine("f2", 1, T0, "F2", 1, 0));
        mark = g.Chat.Count;
        e.Command("xp");
        Check("three on a timer: the list says which of them comes off first", g.Chat[mark] == "[WP] Best XP at level 250: 6 open, 3 on a timer."
            && g.Last == "[WP] Next off its timer: Arena Master in 50m. Click one, or /wp xp 1. /wp xp all lists every one.", Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp all");
        Check("...and the list of every one has them soonest first, whatever they pay", g.Chat.Count == mark + 11 && g.Chat[mark + 7] == "[WP] 7. " + XpLink(8, "Arena Master") + ": 305M to 328M, in 50m."
            && g.Chat[mark + 8] == "[WP] 8. " + XpLink(1, "Bea") + ": 1.18B, in 19h 43m." && g.Chat[mark + 9] == "[WP] 9. " + XpLink(4, "Golden Apple for Digger") + ": 592M, in 3d 0h.", Said(g, mark));
        e = XpEngine(out g, out now, QLine("arenawait", 1, T0 - 600, "Arena wait", -1, 3600), QLine("bearwait", 3, T0 - 69000, "Bear task wait", -1, 72000),
            QLine("f1", 1, T0, "F1", 1, 0), QLine("f2", 1, T0, "F2", 1, 0), QLine("f3", 1, T0, "F3", 1, 0));
        mark = g.Chat.Count;
        e.Command("xp all");
        Check("two that come off their timers in the same second: the better one first", g.Chat.Count == mark + 11 && g.Chat[mark + 8] == "[WP] 8. " + XpLink(1, "Bea") + ": 1.18B, in 50m."
            && g.Chat[mark + 9] == "[WP] 9. " + XpLink(8, "Arena Master") + ": 305M to 328M, in 50m.", Said(g, mark));

        // two that are open and sure to pay the same: the one that may pay more first
        e = XpEngine(out g, out now);
        e.SetXp(XpTable.Parse(new StringReader("X\tF\t0\tg\t7:Coin\t\tAlpha Sure\nB\t0.01\t0\t0\t1\t0\t0\t\t\t\t1\n"
            + "X\tF\t0\tg\t8:Die\t\tZed Dice\nB\t1\t250000000\t0\t1\t0\t0\t\t\t\t1\nB\t0.01\t0\t0\t1\t0\t0\t\t\t\t1\n")));
        mark = g.Chat.Count;
        e.Command("xp");
        Check("two open ones that are sure of the same: the one that may pay more comes first", g.Chat[mark + 1] == "[WP] 1. " + XpLink(2, "Zed Dice") + ": 23.7M to 250M. No timer."
            && g.Chat[mark + 2] == "[WP] 2. " + XpLink(1, "Alpha Sure") + ": 23.7M. No timer.", Said(g, mark));
    }

    // ============================================================================================
    static void XpStartTests()
    {
        section = "xp: starting one";
        FakeGame g; int now;
        Engine e = XpEngine(out g, out now);
        int mark = g.Chat.Count;
        e.Click("X1");
        Check("a click on a pick's link: what it is, then its quest is started", e.Quest != null && e.Quest.Name == "Cave Bear kill task (Bea)" && e.QuestStepIndex == 0
            && g.Chat[mark] == "[WP] Bea: 50% of a level. Again after 20 hours. At level 250: 1.18B." && g.Chat[mark + 1].StartsWith("[WP] Quest: Cave Bear kill task (Bea).", StringComparison.Ordinal),
            Said(g, mark));
        Check("...and the marker is on its first step", e.Target != null && e.Target.Title == "Talk to Bea to start", e.Target == null ? "no target" : e.Target.Title);
        e.Command("quest clear");
        mark = g.Chat.Count;
        foreach (string bad in new string[] { "X0", "X11", "X-1", "Xone", "X", "X1.0", "X 1" }) e.Click(bad);
        Check("a link that names no pick does nothing", g.Chat.Count == mark && e.Quest == null, Said(g, mark));

        // what it says about a pick
        mark = g.Chat.Count;
        e.Click("X2");
        Check("three branches: each share, how many it takes, its bound; and how often", g.Chat[mark] == "[WP] Bear Fang for Bea or Willa: 400% of a level for 100 (at most 1,600,000,000), or 40% for 10 (at most 160,000,000), "
            + "or 4% (at most 16,000,000). Again after 1 day. At level 250: 1.60B.", g.Chat[mark]);
        Check("two quests lead to it: they are offered like a search's hits", e.Quest == null && e.QuestResults.Count == 2 && e.QuestResults[0].Quest.Name == "Bear Fang for Bea" && e.QuestResults[1].Quest.Name == "Bear Fang for Willa"
            && g.Chat[mark + 1] == "[WP] 2 quests on record lead to it. Click one, or /wp quest 1:" && g.Chat.Count == mark + 4, Said(g, mark));
        e.Command("quest 2");
        Check("...and picked like them", e.Quest != null && e.Quest.Name == "Bear Fang for Willa");
        e.Command("quest clear");
        mark = g.Chat.Count;
        e.Click("X7");
        Check("the dice: from the least to the most", g.Chat[mark] == "[WP] Lucky Coin for Gambler: 100% of a level (at most 250,000,000), or 1% (at most 250,000,000). No timer. At level 250: 23.7M to 250M.", g.Chat[mark]);
        e.Command("quest clear");
        mark = g.Chat.Count;
        e.Click("X5");
        Check("one to save says so", g.Chat[mark] == "[WP] Gold Chunk or Ore Chunk for Digger: 100% of a level. No timer. At level 250: 2.37B. It pays more the higher your level: one to keep for 274.", g.Chat[mark]);
        e.Command("quest clear");
        mark = g.Chat.Count;
        e.Click("X6");
        Check("once says so", g.Chat[mark] == "[WP] Claw for Nowhere Man: 20% of a level (at most 198,000,000). Once. At level 250: 198M.", g.Chat[mark]);
        e.Command("quest clear");
        g.Pack[501] = 37;
        mark = g.Chat.Count;
        e.Click("X2");
        Check("with the thing in the pack: what that many get, and that you carry them", g.Chat[mark].EndsWith(" Again after 1 day. At level 250: 160M, and you carry 37 of them.", StringComparison.Ordinal), g.Chat[mark]);
        g.Pack.Clear();
        g.Pack[503] = 1;
        mark = g.Chat.Count;
        e.Click("X3");
        Check("...one of them: you carry it", g.Chat[mark] == "[WP] Honey Cake for Willa: 40% of a level (at most 1,000,000,000), or 10% (at most 250,000,000). Again after 20 hours. At level 250: 947M, and you carry it.", g.Chat[mark]);
        Check("...and its quest starts at the hand-in: the steps that get the thing are behind you", e.Quest != null && e.Quest.Name == "Honey Cake for Willa" && e.QuestStepIndex == 2
            && e.Target != null && e.Target.Title == "Give Honey Cake to Willa", e.QuestStepIndex + " " + (e.Target == null ? "no target" : e.Target.Title));
        e.Command("quest clear");
        g.Pack.Clear();
        g.Pack[501] = 5;
        e.Click("X2");
        e.Command("quest 1");
        Check("fewer than the best branch takes, enough for a lesser one: still the hand-in", e.Quest != null && e.Quest.Name == "Bear Fang for Bea" && e.QuestStepIndex == 1, e.QuestStepIndex.ToString());
        e.Command("quest clear");
        g.Pack.Clear();
        g.Pack[504] = 3;
        mark = g.Chat.Count;
        e.Click("X5");
        Check("a quest that ends with a talk, with its things in the pack: the quest's own rule passes over the step that gets them", g.Chat[mark].EndsWith("At level 250: 2.37B, and you carry 3 of them.", StringComparison.Ordinal)
            && e.Quest != null && e.Quest.Name == "Digger: Miner's Pick" && e.QuestStepIndex == 1, g.Chat[mark] + " " + e.QuestStepIndex);
        e.Command("quest clear");
        g.Pack.Clear();

        // not to be started: done, not for your level
        e = XpEngine(out g, out now, QLine("clawdone", 1, T0 - 50, "Claw done", 1, 0), QLine("bearwait", 3, T0 - 1000, "Bear task wait", -1, 72000),
            QLine("f1", 1, T0, "F1", 1, 0), QLine("f2", 1, T0, "F2", 1, 0), QLine("f3", 1, T0, "F3", 1, 0));
        mark = g.Chat.Count;
        e.Click("X6");
        Check("done: one line, and nothing is started", Said(g, mark) == "[WP] Claw for Nowhere Man: 20% of a level (at most 198,000,000). Once. Done on this character, going by your quest list.\n" && e.Quest == null, Said(g, mark));
        mark = g.Chat.Count;
        e.Click("X10");
        Check("past its level: the same", Said(g, mark) == "[WP] Old Token for Bea: 50% of a level (at most 5,000,000). No timer. You're past its level.\n" && e.Quest == null, Said(g, mark));
        g.MyLevel = 120;
        mark = g.Chat.Count;
        e.Click("X4");
        Check("below its level: the level it opens at, and yours", Said(g, mark) == "[WP] Golden Apple for Digger: 25% of a level. Again after 7 days. It opens at level 200; you're 120.\n" && e.Quest == null, Said(g, mark));
        g.MyLevel = 250;
        mark = g.Chat.Count;
        e.Click("X1");
        Check("on its timer: it says how long, and the quest is started all the same (the way there may be long)", g.Chat[mark] == "[WP] Bea: 50% of a level. Again after 20 hours. At level 250: 1.18B, in 19h 43m."
            && e.Quest != null && e.Quest.Name == "Cave Bear kill task (Bea)", Said(g, mark));
        e.Command("quest clear");

        // several quests, and one of them ends with a thing you carry
        e = XpEngine(out g, out now);
        e.SetXp(XpTable.Parse(new StringReader("X\tF\t0\tg\t501:Bear Fang;503:Honey Cake;506:Golden Apple\t\tAnything for Anyone\nB\t0.5\t0\t0\t1\t0\t0\t\t\t\t1,6,10,99\n")));
        mark = g.Chat.Count;
        e.Command("xp anything");
        Check("three quests lead to it (a fourth the table doesn't have is passed over): offered", e.Quest == null && e.QuestResults.Count == 3 && SaidIn(g, mark, "[WP] 3 quests on record lead to it."), Said(g, mark));
        Check("...the plainest first: by how many steps they have, then in the table's order", e.QuestResults[0].Quest.Name == "Golden Apple" && e.QuestResults[1].Quest.Name == "Bear Fang for Bea"
            && e.QuestResults[2].Quest.Name == "Honey Cake for Willa", e.QuestResults[0].Quest.Name + ", " + e.QuestResults[1].Quest.Name + ", " + e.QuestResults[2].Quest.Name);
        g.Pack[503] = 1;
        mark = g.Chat.Count;
        e.Command("xp anything");
        Check("with a Honey Cake in the pack: the quest that ends with handing one in, at that step", e.Quest != null && e.Quest.Name == "Honey Cake for Willa" && e.QuestStepIndex == 2, e.Quest == null ? "none" : e.Quest.Name + " " + e.QuestStepIndex);
        e.Command("quest clear");
        g.Pack[506] = 1;
        mark = g.Chat.Count;
        e.Command("xp anything");
        Check("with two of its things in the pack: those two quests are offered", e.Quest == null && e.QuestResults.Count == 2 && e.QuestResults[0].Quest.Name == "Golden Apple" && e.QuestResults[1].Quest.Name == "Honey Cake for Willa", Said(g, mark));
        e.Command("quest 2");
        Check("...each to be started at its hand-in", e.Quest != null && e.Quest.Name == "Honey Cake for Willa" && e.QuestStepIndex == 2, e.QuestStepIndex.ToString());
        e.Command("quest clear");
        g.Pack.Clear();

        // a reward that takes ten of a thing: the hand-in is where to start only for the thing there are ten of
        e.SetXp(XpTable.Parse(new StringReader("X\tF\t0\tg\t501:Bear Fang;503:Honey Cake\t\tTen of Anything\nB\t0.5\t0\t0\t10\t0\t0\t\t\t\t1,6\n")));
        g.Pack[501] = 10;
        g.Pack[503] = 3;
        mark = g.Chat.Count;
        e.Command("xp ten");
        Check("ten of one thing and three of another: both quests are offered, the first at its hand-in, the other from its start", e.Quest == null && e.QuestResults.Count == 2
            && e.QuestResults[0].Quest.Name == "Bear Fang for Bea" && e.QuestResults[0].Step == 1 && e.QuestResults[1].Quest.Name == "Honey Cake for Willa" && e.QuestResults[1].Step == 0
            && g.Chat[mark].EndsWith("At level 250: 1.18B, and you carry 10 of them.", StringComparison.Ordinal), Said(g, mark));
        g.Pack.Clear();
        g.Pack[503] = 3;
        mark = g.Chat.Count;
        e.Command("xp ten");
        Check("three where it takes ten: the quest that gets them is started, from its first step", e.Quest != null && e.Quest.Name == "Honey Cake for Willa" && e.QuestStepIndex == 0
            && g.Chat[mark] == "[WP] Ten of Anything: 50% of a level for 10. No timer. At level 250: 1.18B.", e.QuestStepIndex + " " + Said(g, mark));
        e.Command("quest clear");
        g.Pack.Clear();
        e.SetXp(XpTable.Parse(new StringReader("X\tF\t0\tg\t501:Bear Fang\t\tNothing on Record\nB\t0.5\t0\t0\t1\t0\t0\t\t\t\t98,99\n")));
        mark = g.Chat.Count;
        e.Command("xp nothing");
        Check("no quest of the table leads to it after all: said", g.Chat.Count == mark + 2 && g.Last == "[WP] No quest on record for Nothing on Record after all." && e.Quest == null, Said(g, mark));

        // the quest table that won't load
        e = XpEngine(out g, out now);
        e.SetQuestLoader(delegate { throw new InvalidDataException("bad gzip"); });
        mark = g.Chat.Count;
        e.Click("X1");
        Check("the quests not loading: what the pick is, then why it can't be started", g.Chat.Count == mark + 2 && g.Chat[mark].StartsWith("[WP] Bea: 50% of a level.", StringComparison.Ordinal)
            && g.Last == "[WP] The quest table didn't load (InvalidDataException: bad gzip).", Said(g, mark));
    }

    // ============================================================================================
    static void XpHideTests()
    {
        section = "xp: hiding picks, and the bonus";
        FakeGame g; int now;
        Engine e = XpEngine(out g, out now);
        e.SettingsDirty = false;
        int mark = g.Chat.Count;
        e.Command("xp hide digger");
        Check("/wp xp hide digger: both of Digger's picks come off the list", Said(g, mark) == "[WP] Hidden: Golden Apple for Digger; Gold Chunk or Ore Chunk for Digger. /wp xp show digger brings them back.\n"
            && e.Settings.XpHidden.Count == 2 && e.SettingsDirty, Said(g, mark));
        Check("...kept by their names as the table keys them, in order", e.Settings.XpHidden[0] == "gold chunk or ore chunk for digger" && e.Settings.XpHidden[1] == "golden apple for digger", string.Join("|", e.Settings.XpHidden.ToArray()));
        mark = g.Chat.Count;
        e.Command("xp");
        Check("the list is without them, and says how many are hidden", SaidIn(g, mark, "[WP] Best XP at level 250: 7 open, 2 hidden.") && !SaidIn(g, mark, "Digger") && SaidIn(g, mark, "1. " + XpLink(2, "Bear Fang for Bea or Willa")), Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp all");
        Check("the list of every one has them last, as hidden", g.Chat.Count == mark + 11 && g.Chat[mark + 9] == "[WP] 9. " + XpLink(5, "Gold Chunk or Ore Chunk for Digger") + ": hidden (/wp xp show brings it back)."
            && g.Chat[mark + 10] == "[WP] 10. " + XpLink(4, "Golden Apple for Digger") + ": hidden (/wp xp show brings it back).", Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp golden apple");
        Check("a hidden pick can still be had by its name: started, with a word that it is hidden", e.Quest != null && e.Quest.Name == "Golden Apple"
            && g.Chat[mark] == "[WP] Golden Apple for Digger: 25% of a level. Again after 7 days. At level 250: 592M. (Hidden: /wp xp show brings it back.)", Said(g, mark));
        e.Command("quest clear");
        mark = g.Chat.Count;
        e.Click("X5");
        Check("...or by its link in the list of every one", e.Quest != null && e.Quest.Name == "Digger: Miner's Pick" && g.Chat[mark].EndsWith(" (Hidden: /wp xp show brings it back.)", StringComparison.Ordinal), Said(g, mark));
        e.Command("quest clear");
        mark = g.Chat.Count;
        e.Click("X1");
        Check("...and a pick that isn't hidden has no such word", g.Chat[mark] == "[WP] Bea: 50% of a level. Again after 20 hours. At level 250: 1.18B.", g.Chat[mark]);
        e.Command("quest clear");
        mark = g.Chat.Count;
        e.Command("xp hide apple");
        Check("hiding it again: said, nothing changes", Said(g, mark) == "[WP] Golden Apple for Digger is hidden already. /wp xp show apple brings it back.\n" && e.Settings.XpHidden.Count == 2, Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp hide digger");
        Check("...two of them: the same", Said(g, mark) == "[WP] Those are hidden already. /wp xp show digger brings them back.\n", Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp hide zebra");
        Check("no pick by that name: said", Said(g, mark) == "[WP] No pick has \"zebra\" in its name. /wp xp all lists every one.\n" && e.Settings.XpHidden.Count == 2);
        mark = g.Chat.Count;
        e.Command("xp hide redmember");
        Check("hiding goes by the name alone: a word that only finds a pick is not enough to take it off the list", Said(g, mark) == "[WP] No pick has \"redmember\" in its name. /wp xp all lists every one.\n"
            && e.Settings.XpHidden.Count == 2, Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp hide");
        Check("/wp xp hide alone: how it is used, and what is hidden now", Said(g, mark) == "[WP] Hide which pick? Example: /wp xp hide certificate. Hidden: Golden Apple for Digger; Gold Chunk or Ore Chunk for Digger.\n", Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp show");
        Check("/wp xp show alone: what is hidden, and how to bring all back", Said(g, mark) == "[WP] Hidden: Golden Apple for Digger; Gold Chunk or Ore Chunk for Digger. /wp xp show all brings them back.\n", Said(g, mark));

        // the settings file keeps them, with the bonus
        e.Command("xp bonus 12");
        Settings again = new Settings();
        again.FromLines(e.Settings.ToLines());
        Check("the settings file keeps the hidden picks and the bonus", again.XpHidden.Count == 2 && again.XpHidden[0] == "gold chunk or ore chunk for digger" && again.XpBonus == 12
            && Array.IndexOf(e.Settings.ToLines(), "XpHide=golden apple for digger") > 0 && Array.IndexOf(e.Settings.ToLines(), "XpBonus=12") > 0);
        again.Reset();
        Check("...and the defaults are none hidden, no bonus", again.XpHidden.Count == 0 && again.XpBonus == 0);
        again.FromLines(new string[] { "XpHide=  Some Pick ", "XpHide=some pick", "XpHide=", "XpHide=another", "XpBonus=9999", "XpBonus=x" });
        Check("the file's lines are tidied: each name once, lower case, in order; the bonus within its bounds", again.XpHidden.Count == 2 && again.XpHidden[0] == "another" && again.XpHidden[1] == "some pick"
            && again.XpBonus == Settings.MaxXpBonus, again.XpHidden.Count + " " + again.XpBonus);
        again.FromLines(new string[] { "XpBonus=-3" });
        Check("...and never below nothing", again.XpBonus == 0);
        e.Command("xp bonus 0");

        e.SettingsDirty = false;
        mark = g.Chat.Count;
        e.Command("xp show apple");
        Check("/wp xp show apple: that one is back", Said(g, mark) == "[WP] Back on the list: Golden Apple for Digger.\n" && e.Settings.XpHidden.Count == 1 && e.SettingsDirty, Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp unhide apple");
        Check("a pick that isn't hidden can't be brought back: said, with what is", Said(g, mark) == "[WP] No hidden pick matches \"apple\". Hidden: Gold Chunk or Ore Chunk for Digger.\n", Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp show all");
        Check("/wp xp show all: every one is back", Said(g, mark) == "[WP] 1 pick is back on the list.\n" && e.Settings.XpHidden.Count == 0, Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp show all");
        e.Command("xp show");
        e.Command("xp hide");
        Check("...and with none hidden, that is what it says", Said(g, mark) == "[WP] No pick is hidden.\n[WP] No pick is hidden.\n[WP] Hide which pick? Example: /wp xp hide certificate. No pick is hidden.\n", Said(g, mark));
        e.Command("xp hide bea");
        e.Command("xp show ALL");
        Check("three hidden at once, and back at once", e.Settings.XpHidden.Count == 0 && g.Said("[WP] Hidden: Bea; Bear Fang for Bea or Willa; Old Token for Bea. /wp xp show bea brings them back.")
            && g.Last == "[WP] 3 picks are back on the list.", g.Last);

        // ---- the bonus
        mark = g.Chat.Count;
        e.Command("xp bonus");
        Check("/wp xp bonus alone: none counted, and what it is for", Said(g, mark) == "[WP] No bonus counted. /wp xp bonus 12 adds 12% to every figure: for what your server or your character adds to all quest experience.\n", Said(g, mark));
        e.SettingsDirty = false;
        mark = g.Chat.Count;
        e.Command("xp bonus 12");
        Check("/wp xp bonus 12", Said(g, mark) == "[WP] Every figure now counts 12% on top.\n" && e.Settings.XpBonus == 12 && e.SettingsDirty, Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp");
        Check("every figure has it, bounded ones too, and the list says so", SaidIn(g, mark, "[WP] Best XP at level 250: 9 open, +12% counted.") && SaidIn(g, mark, XpLink(5, "Gold Chunk or Ore Chunk for Digger") + ": 2.65B.")
            && SaidIn(g, mark, XpLink(2, "Bear Fang for Bea or Willa") + ": 1.79B.") && SaidIn(g, mark, XpLink(1, "Bea") + ": 1.33B."), Said(g, mark));
        mark = g.Chat.Count;
        e.Click("X1");
        Check("...and so has what is said about one pick", g.Chat[mark] == "[WP] Bea: 50% of a level. Again after 20 hours. At level 250: 1.33B.", g.Chat[mark]);
        e.Command("quest clear");
        mark = g.Chat.Count;
        e.Command("xp bonus");
        Check("...and /wp xp bonus says what it is", Said(g, mark) == "[WP] The figures count 12% on top (/wp xp bonus 0 takes that off).\n", Said(g, mark));
        mark = g.Chat.Count;
        e.Command("status");
        Check("/wp status has it", SaidIn(g, mark, "[WP] XP picks: 10 on record, +12% counted (/wp xp).\n"), Said(g, mark));
        e.Command("xp bonus 50%");
        Check("a percent sign is fine", e.Settings.XpBonus == 50 && g.Last == "[WP] Every figure now counts 50% on top.");
        foreach (string bad in new string[] { "501", "-5", "lots", "1.5", "12 13" })
        {
            mark = g.Chat.Count;
            e.Command("xp bonus " + bad);
            Check("not a bonus: " + bad, Said(g, mark) == "[WP] A bonus is a percent from 0 to 500: /wp xp bonus 12.\n" && e.Settings.XpBonus == 50, Said(g, mark));
        }
        e.Command("xp bonus 500");
        Check("500 is the most", e.Settings.XpBonus == 500);
        e.Command("xp bonus off");
        Check("/wp xp bonus off", e.Settings.XpBonus == 0 && g.Last == "[WP] No bonus counted.");
        e.Command("xp bonus 7");
        e.Command("xp bonus NONE");
        Check("...or none, in any case", e.Settings.XpBonus == 0 && g.Last == "[WP] No bonus counted.", g.Last);
        e.Command("xp bonus 7");
        e.Command("xp bonus Off");
        Check("...and Off the same", e.Settings.XpBonus == 0);
        mark = g.Chat.Count;
        e.Command("xp HIDE Gambler");
        Check("one pick hidden: it, not them; the command's word in any case, and what was typed after it said back as it was typed",
            Said(g, mark) == "[WP] Hidden: Lucky Coin for Gambler. /wp xp show Gambler brings it back.\n", Said(g, mark));
        mark = g.Chat.Count;
        e.Command("xp Hide Zebra");
        Check("...the same when nothing has that name", Said(g, mark) == "[WP] No pick has \"Zebra\" in its name. /wp xp all lists every one.\n", Said(g, mark));
        mark = g.Chat.Count;
        e.Command("status");
        Check("/wp status counts the hidden ones", SaidIn(g, mark, "[WP] XP picks: 10 on record, 1 hidden (/wp xp).\n"), Said(g, mark));
        // bringing one back goes by its name alone, like hiding it
        e.Command("xp hide shard");
        mark = g.Chat.Count;
        e.Command("xp show redmember");
        Check("bringing one back goes by its name alone, like hiding it", Said(g, mark) == "[WP] No hidden pick matches \"redmember\". Hidden: Lucky Coin for Gambler; Shard for the Guilds.\n"
            && e.Settings.XpHidden.Count == 2, Said(g, mark));
        // a search that finds several says which of them are hidden
        e.Command("xp show all");
        e.Command("xp hide old token");
        mark = g.Chat.Count;
        e.Command("xp bea");
        Check("a search that finds several says which of them are hidden", g.Chat.Count == mark + 4
            && g.Chat[mark + 3] == "[WP] 3. " + XpLink(10, "Old Token for Bea") + ": hidden (/wp xp show brings it back).", Said(g, mark));
        e.Command("xp show all");
        Check("none of it sent anything", g.Typed.Count == 0);
    }

    // ============================================================================================
    static void XpWindowTests()
    {
        section = "xp: the window's list";
        FakeGame g; int now;
        string[] lines =
        {
            QLine("bearwait", 3, T0 - 1000, "Bear task wait", -1, 72000), QLine("fangwait", 1, T0 - 86400 + 90, "Fang wait", -1, 86400),
            QLine("clawdone", 1, T0 - 50, "Claw done", 1, 0), QLine("f1", 1, T0, "F1", 1, 0), QLine("f2", 1, T0, "F2", 1, 0),
        };
        Engine e = XpEngine(out g, out now, lines);
        g.Pack[504] = 2;
        int changes = 0;
        e.Changed += delegate { changes++; };
        List<XpRow> before = e.XpRows;
        now = Run(e, now, 5000);
        Check("nobody looking: no list is made, and the pack is left alone", e.XpRows.Count == 0 && ReferenceEquals(e.XpRows, before) && e.XpLine == "" && g.PackReads == 0);
        e.Command("xp bonus 12");
        e.Command("xp hide gambler");
        e.Command("xp show all");
        e.Command("xp bonus 0");
        Check("...not even when a setting of the picks changes", e.XpRows.Count == 0 && ReferenceEquals(e.XpRows, before) && e.XpLine == "" && g.PackReads == 0);
        changes = 0;
        e.XpWatch(true);
        Check("the list's tab opened: it is there at once, and the pack was read for it", e.XpRows.Count == 8 && g.PackReads == 1, e.XpRows.Count + " rows, " + g.PackReads + " reads");
        Check("what is open first, the best first; then what is on a timer",
            XpNames(e) == "Gold Chunk or Ore Chunk for Digger, Honey Cake for Willa, Golden Apple for Digger, Arena Master, Shard for the Guilds, Bear Fang for Bea or Willa, Lucky Coin for Gambler, Bea",
            XpNames(e));
        Check("a row: the pick, what it pays, where it stands, the button; green for what is in the pack", XpRowText(e.XpRows[0]) == "Gold Chunk or Ore Chunk for Digger | 2.37B | In pack | Go | 1", XpRowText(e.XpRows[0]));
        Check("...green for a timer that is off", XpRowText(XpRowOf(e, "Honey Cake for Willa")) == "Honey Cake for Willa | 947M | Ready | Go | 1", XpRowText(XpRowOf(e, "Honey Cake for Willa")));
        Check("...plain for once, with from-to cut short", XpRowText(XpRowOf(e, "Shard for the Guilds")) == "Shard for the Guilds | 198M | Once | Go | 0"
            && XpRowText(XpRowOf(e, "Arena Master")) == "Arena Master | 305M+ | Ready | Go | 1" && XpRowText(XpRowOf(e, "Lucky Coin for Gambler")) == "Lucky Coin for Gambler | 23.7M+ | No timer | Go | 0",
            XpRowText(XpRowOf(e, "Arena Master")));
        Check("...plain for one on its timer, with how long", XpRowText(XpRowOf(e, "Bea")) == "Bea | 1.18B | in 19h 43m | Go | 0", XpRowText(XpRowOf(e, "Bea")));
        Check("done and not for your level: not on the list", XpRowOf(e, "Claw for Nowhere Man") == null && XpRowOf(e, "Old Token for Bea") == null);
        Check("the line under it: your level, the counts, the quest list's age", e.XpLine == "Level 250: 7 open, 1 on a timer. Quest list from just now.", e.XpLine);
        Check("the button's word and its column", Engine.XpGoWord == "Go" && Engine.XpGoColumn == 3 && Engine.XpGoColumn == Engine.TrackGoColumn);

        // nothing changes: the same list object, so the window has nothing to paint
        List<XpRow> shown = e.XpRows;
        int was = changes;
        now = Run(e, now, 2500);
        Check("a few seconds on, nothing different: the same list, so the window has nothing to paint", ReferenceEquals(e.XpRows, shown));
        // a minute on, a wait in words has moved
        utcNow = T0 + 60;
        now = Run(e, now, 1100);
        Check("a minute on: a new list, and the window is told", !ReferenceEquals(e.XpRows, shown) && changes > was && XpRowOf(e, "Bea").Status == "in 19h 42m", XpRowOf(e, "Bea").Status);
        // the fang's timer runs out: the row moves up
        utcNow = T0 + 91;
        now = Run(e, now, 1100);
        Check("a timer runs out: its pick pays in full again and moves up", e.XpRows[1].Pick.Name == "Bear Fang for Bea or Willa" && e.XpRows[1].Xp == "1.60B" && e.XpRows[1].Status == "Ready", XpNames(e));
        utcNow = T0;
        now = Run(e, now, 1100);

        // the pack is looked at every few seconds while the list is open
        int reads = g.PackReads;
        g.Pack.Remove(504);
        g.Pack[503] = 1;
        now = Run(e, now, Engine.XpPackMs + 1100);
        Check("the pack is read again within a few seconds: what left it and what came", g.PackReads > reads && g.PackReads <= reads + 2 && XpRowOf(e, "Gold Chunk or Ore Chunk for Digger").Status == "Save for 274"
            && XpRowOf(e, "Honey Cake for Willa").Status == "In pack", g.PackReads - reads + " reads, " + XpRowOf(e, "Honey Cake for Willa").Status);
        reads = g.PackReads;
        now = Run(e, now, 3 * Engine.XpPackMs);
        Check("...and no more often than that", g.PackReads >= reads + 2 && g.PackReads <= reads + 4, (g.PackReads - reads).ToString());
        e.XpWatch(false);
        reads = g.PackReads;
        shown = e.XpRows;
        utcNow = T0 + 600;
        now = Run(e, now, 3 * Engine.XpPackMs);
        Check("the tab closed: the pack is left alone and the list stands as it was", g.PackReads == reads && ReferenceEquals(e.XpRows, shown));
        e.XpWatch(true);
        Check("opened again: up to date at once", g.PackReads == reads + 1 && XpRowOf(e, "Bea").Status == "in 19h 33m", XpRowOf(e, "Bea").Status);
        e.XpWatch(true);
        Check("told twice that it is open: nothing more happens", g.PackReads == reads + 1);
        e.XpWatch(false);
        g.Pack[503] = 1;
        e.XpWatch(true);
        Check("closed and opened again a moment later: the pack is read for it then, not when its turn comes", g.PackReads == reads + 2 && XpRowOf(e, "Honey Cake for Willa").Status == "In pack",
            (g.PackReads - reads) + " " + XpRowText(XpRowOf(e, "Honey Cake for Willa")));
        utcNow = T0;
        now = Run(e, now, 1100);
        g.Pack.Clear();

        // a new quest list comes in: the rows follow at once
        Feed(e, QLine("bearwait", 4, T0 - 72000, "Bear task wait", -1, 72000), QLine("applewait", 1, T0 - 5, "Apple wait", -1, 604800), QLine("clawdone", 1, T0 - 50, "Claw done", 1, 0),
            QLine("f1", 1, T0, "F1", 1, 0), QLine("f2", 1, T0, "F2", 1, 0));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("a new /myquests: the list goes by it", XpRowOf(e, "Bea").Status == "Ready" && XpRowOf(e, "Golden Apple for Digger").Status == "in 6d 23h" && e.XpRows[e.XpRows.Count - 1].Pick.Name == "Golden Apple for Digger",
            XpRowText(XpRowOf(e, "Golden Apple for Digger")));
        Check("...the fang's timer is off that list: open, as far as anyone knows", XpRowOf(e, "Bear Fang for Bea or Willa").Xp == "1.60B");

        // clicks
        int mark = g.Chat.Count;
        int row = e.XpRows.IndexOf(XpRowOf(e, "Bea"));
        e.XpClick(row, 0);
        Check("a click on a row's name: what the pick is, in chat, and nothing is started", Said(g, mark) == "[WP] Bea: 50% of a level. Again after 20 hours. At level 250: 1.18B.\n" && e.Quest == null, Said(g, mark));
        e.XpClick(row, 1);
        e.XpClick(row, 2);
        Check("...the same on what it pays and on where it stands", g.Chat.Count == mark + 3 && e.Quest == null);
        e.XpClick(row, Engine.XpGoColumn);
        Check("a click on Go: its quest is started", e.Quest != null && e.Quest.Name == "Cave Bear kill task (Bea)");
        e.Command("quest clear");
        mark = g.Chat.Count;
        e.XpClick(-1, 0);
        e.XpClick(e.XpRows.Count, Engine.XpGoColumn);
        e.XpClick(999, 3);
        Check("a click that is on no row does nothing", g.Chat.Count == mark && e.Quest == null);

        // hiding and the bonus reach the list at once
        e.Command("xp hide bea");
        Check("a pick hidden: off the list, and the line counts it", XpRowOf(e, "Bea") == null && XpRowOf(e, "Bear Fang for Bea or Willa") == null && e.XpLine == "Level 250: 5 open, 1 on a timer, 3 hidden. Quest list from just now.", e.XpLine);
        e.Command("xp show all");
        e.Command("xp bonus 12");
        Check("a bonus: on every row, and on the line", XpRowOf(e, "Bea").Xp == "1.33B" && e.XpLine == "Level 250: 7 open, 1 on a timer, +12% counted. Quest list from just now.", e.XpLine);
        e.Command("xp bonus 0");
        Check("...and off again", XpRowOf(e, "Bea").Xp == "1.18B");

        // the level moves
        g.MyLevel = 251;
        now = Run(e, now, 1100);
        Check("a new level: every figure moves with it", XpRowOf(e, "Bea").Xp == "1.20B" && e.XpLine.StartsWith("Level 251: ", StringComparison.Ordinal), XpRowOf(e, "Bea").Xp + " / " + e.XpLine);
        g.MyLevel = 0;
        now = Run(e, now, 1100);
        Check("a level the game can't say: no rows, and the line says why", e.XpRows.Count == 0 && e.XpLine == "Your level isn't known yet.", e.XpLine);
        g.MyLevel = 250;
        now = Run(e, now, 1100);
        Check("...and back when it can", e.XpRows.Count == 8);

        // no quest list yet: every pick looks open, and the line says so
        e = XpEngine(out g, out now);
        e.XpWatch(true);
        Check("no quest list yet: everything looks open, and the line says what to do", e.XpRows.Count == 9 && e.XpLine == "Level 250: 9 open. No quest list yet, so timers aren't known: click Refresh.", e.XpLine);
        Check("...the line fits the window", TextFit.Width(e.XpLine) <= WindowLayout.Inner - WindowLayout.Slack);
        e.Command("xp hide gambler");
        e.Command("xp bonus 125");
        Check("a line too long for the window gives up the last part first", e.XpLine == "Level 250: 8 open, 1 hidden, +125% counted." && TextFit.Width(e.XpLine) <= WindowLayout.Inner - WindowLayout.Slack, e.XpLine);

        // a pick the table has no quest for: no button, and a click where one would be only tells
        e.SetXp(XpTable.Parse(new StringReader("X\tF\t0\tg\t7:Shard\t\tNo Way There\nB\t0.5\t0\t0\t1\t0\t0\t\t\t\t\n")));
        e.Command("xp bonus 0");
        Check("a pick with no quest on record has no button", e.XpRows.Count == 1 && XpRowText(e.XpRows[0]) == "No Way There | 1.18B | No timer |  | 0", e.XpRows.Count == 1 ? XpRowText(e.XpRows[0]) : e.XpRows.Count + " rows");
        int tellMark = g.Chat.Count;
        e.XpClick(0, Engine.XpGoColumn);
        Check("...and a click where the button would be says what the pick is, like a click on its name", Said(g, tellMark) == "[WP] No Way There: 50% of a level. No timer. At level 250: 1.18B.\n" && e.Quest == null, Said(g, tellMark));
        e.Command("xp show all");

        // names too long for the column are cut, cleanly
        e.SetXp(XpTable.Parse(new StringReader("X\tF\t0\tg\t7:Shard\t\tShard of the Apostate Grand Director's Broken Mask for Emissary of Asheron\nB\t1\t0\t0\t1\t0\t0\t\t\t\t1\n")));
        e.Command("xp bonus 0");
        Check("a name too long for its column ends in three dots, within the column", e.XpRows.Count == 1 && e.XpRows[0].Name.EndsWith("...", StringComparison.Ordinal)
            && e.XpRows[0].Name.StartsWith("Shard of the Apostate Grand Director's Broken Mask", StringComparison.Ordinal)
            && TextFit.Width(e.XpRows[0].Name) <= WindowLayout.ColXp - WindowLayout.Slack, e.XpRows[0].Name);
        // what the columns have to hold
        string[] amounts = { "1.63B+", "20.00B", "999M+", "99.9M+", "9.99M+", "999K+" };
        string[] states = { "Ready", "In pack", "Once", "No timer", "Save for 274", "in 27d 23h", "in 23h 59m", "in 59m", "in under 1m" };
        bool fit = true;
        foreach (string s in amounts) if (TextFit.Width(s) > WindowLayout.ColXpAmount - WindowLayout.Slack) fit = false;
        foreach (string s in states) if (TextFit.Width(s) > WindowLayout.ColXpStatus - WindowLayout.Slack) fit = false;
        Check("every amount and every status fits its column, and Go its own", fit && TextFit.Width(Engine.XpGoWord) <= WindowLayout.ColXpGo - WindowLayout.Slack);
        Check("the four columns stay clear of the list's scroll bar",
            WindowLayout.ListNeeds(WindowLayout.ColXp, WindowLayout.ColXpAmount, WindowLayout.ColXpStatus, WindowLayout.ColXpGo) <= WindowLayout.Inner);

        // one thing moves in one row, with everything else and the line under the list as they were: a new list each time
        e = XpEngine(out g, out now);
        e.SetXp(XpTable.Parse(new StringReader(
              "X\tF\t0\tg\t601:Alpha Stone\t\tAlpha\nB\t0.5002\t0\t0\t2\t0\t0\t\t\t\t1\nB\t0.5\t0\t0\t1\t0\t0\t\t\t\t1\n"
            + "X\tF\t0\tg\t602:Beta Stone\t\tBeta\nB\t0.5001\t0\t0\t1\t0\t0\t\t\t\t1\n"
            + "X\tF\t0\tg\t603:Gamma Stone\t\tGamma\nB\t0.4\t0\t0\t2\t0\t0\t\t\t\t\nB\t0.4\t0\t0\t1\t0\t0\t\t\t\t1\n"
            + "X\tD\t60\tg\t604:Delta Stone\t\tDelta\nB\t0.3\t0\t0\t1\t0\t0\t\t\t\t1\n"
            + "X\tF\t0\tg\t605:Epsilon Stone\t\tEpsilon\nB\t0.2\t0\t0\t3\t0\t0\t\t\t\t1\nB\t0.1\t0\t0\t1\t0\t0\t\t\t\t1\n")));
        g.Pack[601] = 1;
        g.Pack[602] = 1;
        g.Pack[603] = 1;
        g.Pack[605] = 1;
        e.XpWatch(true);
        string under = e.XpLine;
        Check("(five picks, four of them in the pack)", XpNames(e) == "Beta, Alpha, Gamma, Delta, Epsilon" && XpRowText(e.XpRows[0]) == "Beta | 1.18B | In pack | Go | 1"
            && XpRowText(e.XpRows[1]) == "Alpha | 1.18B | In pack | Go | 1" && XpRowText(e.XpRows[2]) == "Gamma | 947M | In pack | Go | 1" && XpRowText(e.XpRows[3]) == "Delta | 710M | Ready | Go | 1"
            && XpRowText(e.XpRows[4]) == "Epsilon | 237M | In pack | Go | 1" && under == "Level 250: 5 open. No quest list yet, so timers aren't known: click Refresh.", XpNames(e) + " / " + under);
        shown = e.XpRows;
        g.Pack[601] = 2;                    // Alpha pays a hair more than Beta now: the two change places, and read the same
        now = Run(e, now, Engine.XpPackMs + 1100);
        Check("two rows change places, and every word in them reads as before: a new list", !ReferenceEquals(e.XpRows, shown) && XpNames(e) == "Alpha, Beta, Gamma, Delta, Epsilon"
            && XpRowText(e.XpRows[0]) == "Alpha | 1.18B | In pack | Go | 1" && e.XpLine == under, XpNames(e));
        shown = e.XpRows;
        g.Pack[603] = 2;                    // Gamma goes by a branch the table has no quest for
        now = Run(e, now, Engine.XpPackMs + 1100);
        Check("a row's button goes, and nothing else in it moves: a new list", !ReferenceEquals(e.XpRows, shown) && XpRowText(e.XpRows[2]) == "Gamma | 947M | In pack |  | 1" && e.XpLine == under,
            XpRowText(e.XpRows[2]));
        shown = e.XpRows;
        g.Pack[604] = 1;                    // Delta was ready; now it is in the pack as well
        now = Run(e, now, Engine.XpPackMs + 1100);
        Check("a row's status moves, and nothing else in it: a new list", !ReferenceEquals(e.XpRows, shown) && XpRowText(e.XpRows[3]) == "Delta | 710M | In pack | Go | 1" && e.XpLine == under,
            XpRowText(e.XpRows[3]));
        shown = e.XpRows;
        g.Pack[605] = 3;                    // three of Epsilon's thing get more than one did
        now = Run(e, now, Engine.XpPackMs + 1100);
        Check("a row's figure moves, and nothing else in it: a new list", !ReferenceEquals(e.XpRows, shown) && XpRowText(e.XpRows[4]) == "Epsilon | 474M | In pack | Go | 1" && e.XpLine == under,
            XpRowText(e.XpRows[4]));
        shown = e.XpRows;
        now = Run(e, now, 2 * Engine.XpPackMs + 1100);
        Check("...and with nothing moving, the list stands", ReferenceEquals(e.XpRows, shown));
    }

    // ============================================================================================
    static void XpStarTests()
    {
        section = "xp: the tracker's stars";
        FakeGame g; int now, mark4;
        string[] lines =
        {
            QLine("bearwait", 3, T0 - 1000, "Bear task wait", -1, 72000),             // Bea's timer, running
            QLine("zestwait", 9, T0 - 80000, "Zest wait", -1, 72000),                 // the cake's, over
            QLine("fangwait", 1, T0 - 400, "Fang wait", -1, 86400),                   // the hundred fangs', running
            QLine("applewait", 1, T0 - 5, "Apple wait", -1, 604800),
            QLine("honeytimer", 4, T0 - 700, "Honey timer", -1, 600),                 // a timer that is no pick's
            QLine("clawdone", 1, T0 - 50, "Claw done", 1, 0),
        };
        Engine e = XpEngine(out g, out now, lines);
        Check("a timer that is a pick's: a star in front, and what the pick pays at your level after", Row(e, "bearwait").Name == "* Bear task wait, 1.18B" && Engine.XpStar == "* ", Row(e, "bearwait").Name);
        Check("...whether it is running or over", Row(e, "zestwait").Name == "* Zest wait, 947M" && Row(e, "zestwait").Status == "Ready" && Row(e, "bearwait").Status == "On timer", Row(e, "zestwait").Name);
        Check("...what the pick is worth, not what the pack holds today: a hundred fangs", Row(e, "fangwait").Name == "* Fang wait, 1.60B", Row(e, "fangwait").Name);
        Check("a timer that is no pick's: as it was", Row(e, "honeytimer").Name == "Honey timer");
        Check("a flag on another tab is never starred", Row(e, "clawdone").Name == "Claw done");
        Check("the rest of the row is the tracker's own", Row(e, "bearwait").Detail == "19h 43m" && Row(e, "bearwait").Action == "" && Row(e, "zestwait").Action == "Restart" && Row(e, "honeytimer").Action == "Restart");
        Check("the pack wasn't read for any of it", g.PackReads == 0 && g.PackLooks == 0);

        // the first time had: the star has what the times after pay
        List<string> more = new List<string>(lines);
        more.Add(QLine("cakefirst", 1, T0 - 500000, "First cake", 1, 0));
        more.Add(QLine("cakeonce", 1, T0 - 500000, "Cake once", 1, 0));
        Feed(e, more.ToArray());
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("the first time had: the star has what the times after pay", Row(e, "zestwait").Name == "* Zest wait, 237M", Row(e, "zestwait").Name);

        // the level, the bonus and hiding move the stars
        List<TrackRow> rowsBefore = e.TrackRows(0);
        TrackRow firstBefore = rowsBefore[0];
        int plainStamp = Row(e, "honeytimer").Stamp, starStamp = Row(e, "bearwait").Stamp, serialBefore = e.TrackSerial;
        int told = 0;
        e.Changed += delegate { told++; };
        now = Run(e, now, 2200);
        Check("(with nothing moving, the window is told nothing)", told == 0, told.ToString());
        g.MyLevel = 251;
        now = Run(e, now, 1100);
        Check("a new level: the stars are worked out again within a second, and the window is told", Row(e, "bearwait").Name == "* Bear task wait, 1.20B" && told == 1, Row(e, "bearwait").Name + ", told " + told);
        Check("...in the rows as they stand: the list is not made anew, and nothing is sorted again", ReferenceEquals(e.TrackRows(0), rowsBefore) && e.TrackRows(0)[0] == firstBefore);
        Check("...the rows whose names moved are marked for the window, the others are not", Row(e, "bearwait").Stamp > starStamp && Row(e, "bearwait").Stamp > serialBefore
            && Row(e, "honeytimer").Stamp == plainStamp && e.TrackSerial > serialBefore, Row(e, "bearwait").Stamp + " " + Row(e, "honeytimer").Stamp);
        g.MyLevel = 199;
        now = Run(e, now, 1100);
        Check("a pick above your level has no star", Row(e, "applewait").Name == "Apple wait" && Row(e, "bearwait").Name == "* Bear task wait, 486M", Row(e, "applewait").Name + " / " + Row(e, "bearwait").Name);
        g.MyLevel = 0;
        now = Run(e, now, 1100);
        Check("a level the game can't say: no stars, rather than wrong figures", Row(e, "bearwait").Name == "Bear task wait" && Row(e, "zestwait").Name == "Zest wait");
        g.MyLevel = 250;
        now = Run(e, now, 1100);
        Check("...and back with the level", Row(e, "bearwait").Name == "* Bear task wait, 1.18B" && Row(e, "applewait").Name == "* Apple wait, 592M");
        now = Run(e, now, 3300);
        List<TrackRow> timed = e.TrackRows(0);
        int levelReads = g.LevelReads, serial = e.TrackSerial;
        now = Run(e, now, 10000);
        Check("with the level standing still the lists are left alone", ReferenceEquals(e.TrackRows(0), timed) && e.TrackSerial == serial);
        // (the level is looked at once a second; working the stars out again looks at it once more)
        Check("...and the stars are not worked out again: the level is looked at once a second, and that is all", g.LevelReads - levelReads >= 9 && g.LevelReads - levelReads <= 11,
            (g.LevelReads - levelReads) + " looks at the level in ten seconds");
        levelReads = g.LevelReads;
        g.MyLevel = 249;
        now = Run(e, now, 10000);
        g.MyLevel = 250;
        now = Run(e, now, 1100);
        Check("a level gained or lost: worked out again once, not every second after", g.LevelReads - levelReads >= 12 && g.LevelReads - levelReads <= 14 && Row(e, "bearwait").Name == "* Bear task wait, 1.18B",
            (g.LevelReads - levelReads) + " looks at the level in eleven seconds with two changes");
        e.Command("xp bonus 12");
        Check("a bonus is on the stars too", Row(e, "bearwait").Name == "* Bear task wait, 1.33B", Row(e, "bearwait").Name);
        e.Command("xp bonus 0");
        e.Command("xp hide bea");
        Check("a hidden pick has no star", Row(e, "bearwait").Name == "Bear task wait" && Row(e, "fangwait").Name == "Fang wait" && Row(e, "zestwait").Name == "* Zest wait, 237M");
        e.Command("xp show all");
        Check("...and has it back when shown", Row(e, "bearwait").Name == "* Bear task wait, 1.18B");

        // a pick that is done for good has no star, and one the table can't tell says so
        Engine e2 = XpEngine(out g, out now);
        e2.SetXp(XpTable.Parse(new StringReader("X\tD\t3600\tt\t\tarenadone\tArena\nB\t0.7\t328000000\t0\t0\t0\t0\t\tarenadone\t\t7\nB\t0.2\t100000000\t0\t0\t0\t0\t\tarenadone\t\t7\n"
            + "X\tO\t0\tt\t\tarenadone\tOnce Only\nB\t0.9\t0\t0\t0\t0\t0\tf1\tarenadone\t\t7\n"
            + "X\tD\t3600\tt\t\tarenadone\tElsewhere\nB\t0.95\t0\t0\t0\t0\t0\tf9\t\t\t7\n")));
        Feed(e2, QLine("arenadone", 2, T0 - 10, "Arena timer", -1, 3600), QLine("f1", 1, T0, "F1", 1, 0), QLine("f2", 1, T0, "F2", 1, 0), QLine("f3", 1, T0, "F3", 1, 0), QLine("f4", 1, T0, "F4", 1, 0));
        now = Run(e2, now, Engine.TrackQuietMs + 200);
        Check("three picks on one timer, one done for good, one with no branch that goes by it: the star has the third, and says where the table can't tell", Row(e2, "arenadone").Name == "* Arena timer, 100M+",
            Row(e2, "arenadone").Name);

        // two picks that are both to be had on one timer: the star has what the better one pays
        Engine e6 = XpEngine(out g, out now);
        e6.SetXp(XpTable.Parse(new StringReader("X\tD\t3600\tt\t\tsharedwait\tSmall One\nB\t0.1\t0\t0\t0\t0\t0\tsharedwait\t\t\t7\n"
            + "X\tD\t3600\tt\t\tsharedwait\tBig One\nB\t0.5\t0\t0\t0\t0\t0\tsharedwait\t\t\t7\n"
            + "X\tD\t3600\tt\t\tsharedwait\tMiddle One\nB\t0.3\t0\t0\t0\t0\t0\tsharedwait\t\t\t7\n")));
        Feed(e6, QLine("sharedwait", 2, T0 - 10, "Shared timer", -1, 3600), QLine("f1", 1, T0, "F1", 1, 0), QLine("f2", 1, T0, "F2", 1, 0), QLine("f3", 1, T0, "F3", 1, 0), QLine("f4", 1, T0, "F4", 1, 0));
        now = Run(e6, now, Engine.TrackQuietMs + 200);
        Check("three picks to be had on one timer: the star has what the best of them pays", Row(e6, "sharedwait").Name == "* Shared timer, 1.18B", Row(e6, "sharedwait").Name);

        // the star says what the timer's reward is worth, not what the pack holds today
        Engine e5 = XpEngine(out g, out now);
        e5.SetXp(XpTable.Parse(new StringReader("X\tD\t86400\tg\t501:Bear Fang\tpackwait\tFangs by the Pack\nB\t4\t1600000000\t0\t100\t0\t0\tpackwait\t\t\t1\n"
            + "B\t0.4\t160000000\t0\t10\t0\t0\tpackwait\t\t\t1\n")));
        g.Pack[501] = 37;
        e5.Command("xp");                   // the pack is read here: 37 fangs, which get what ten pay
        Feed(e5, QLine("packwait", 1, T0 - 86400, "Pack wait", -1, 86400), QLine("f1", 1, T0, "F1", 1, 0), QLine("f2", 1, T0, "F2", 1, 0), QLine("f3", 1, T0, "F3", 1, 0), QLine("f4", 1, T0, "F4", 1, 0));
        now = Run(e5, now, Engine.TrackQuietMs + 200);
        Check("37 of the thing in the pack: the list says what ten of them get, the star what the timer's hundred do", g.Said("[WP] 1. " + XpLink(1, "Fangs by the Pack") + ": 160M. In your pack (37).")
            && Row(e5, "packwait").Name == "* Pack wait, 1.60B", Row(e5, "packwait").Name);

        // a pick's flag that is no timer on this server: it is on another tab, and gets no star there
        Engine e4 = XpEngine(out g, out now, QLine("bearwait", 2, T0 - 1000, "Bear task wait", 5, 0), QLine("f1", 1, T0, "F1", 1, 0), QLine("f2", 1, T0, "F2", 1, 0),
            QLine("f3", 1, T0, "F3", 1, 0), QLine("f4", 1, T0, "F4", 1, 0));
        Check("a pick's flag that the server keeps without a wait is on the Once tab, and has no star there", Row(e4, "bearwait") != null && Row(e4, "bearwait").Flag.Kind == TrackKind.Once
            && Row(e4, "bearwait").Name == "Bear task wait", Row(e4, "bearwait") == null ? "no row" : Row(e4, "bearwait").Flag.Kind + " " + Row(e4, "bearwait").Name);
        mark4 = g.Chat.Count;
        e4.Command("xp all");
        Check("...while the pick itself is open: two of its five solves are used, and nothing waits", SaidIn(g, mark4, XpLink(1, "Bea") + ": 1.18B. Ready.\n"), Said(g, mark4));

        // a long name makes room for the star and the figure
        Engine e3 = XpEngine(out g, out now, QLine("bearwait", 3, T0 - 1000, "The wait between two of the bear tasks that Bea of the Northern Reaches hands out to hunters", -1, 72000),
            QLine("f1", 1, T0, "F1", 1, 0), QLine("f2", 1, T0, "F2", 1, 0), QLine("f3", 1, T0, "F3", 1, 0), QLine("f4", 1, T0, "F4", 1, 0));
        string name = Row(e3, "bearwait").Name;
        Check("a long name is cut to make room: the star and the figure stay whole, within the column", name.StartsWith("* The wait between two of the bear tasks", StringComparison.Ordinal)
            && name.EndsWith("..., 1.18B", StringComparison.Ordinal) && TextFit.Width(name) <= WindowLayout.ColTimed - WindowLayout.Slack, name + " " + TextFit.Width(name));

        // the tracker's own search is by the flag, not by the star
        e.TrackSearch("bear");
        now = Run(e, now, TypePause);
        Check("the search box still goes by the flag's own words", e.TrackRows(0).Count == 1 && e.TrackRows(0)[0].Name == "* Bear task wait, 1.18B");
        e.TrackSearch("");
        now = Run(e, now, TypePause);
        Check("starring sent nothing", g.Typed.Count == 0);
    }

    // ============================================================================================
    static void XpFaultTests()
    {
        section = "xp: when things go wrong";
        FakeGame g; int now;
        FakeDrawer d;
        // no picks to be had
        Engine e = QuestEngine(out g, out d);
        e.SetQuestTies(QuestTies.Parse(new StringReader(TieRows)));
        g.MyLevel = 250;
        utcNow = T0;
        now = Run(e, 1000, 100);
        int loads = 0;
        e.SetXpLoader(delegate { loads++; throw new InvalidDataException("bad gzip"); });
        Feed(e, QLine("bearwait", 3, T0 - 1000, "Bear task wait", -1, 72000), QLine("f1", 1, T0, "F1", 1, 0), QLine("f2", 1, T0, "F2", 1, 0), QLine("f3", 1, T0, "F3", 1, 0), QLine("f4", 1, T0, "F4", 1, 0));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("the picks not loading: the tracker's rows are plain, and nothing is thrown", Row(e, "bearwait").Name == "Bear task wait" && loads == 1, loads.ToString());
        int mark = g.Chat.Count;
        e.Command("xp");
        e.Command("xp all");
        e.Command("xp bea");
        e.Command("xp hide bea");
        e.Command("xp show bea");
        e.Click("X1");
        Check("...every command says why, and the click does nothing", g.Chat.Count == mark + 5 && g.Count("[WP] The picks didn't load (InvalidDataException: bad gzip).") == 5 && e.Quest == null, Said(g, mark));
        e.XpWatch(true);
        Check("...the window's list is empty, with the reason under it", e.XpRows.Count == 0 && e.XpLine == "The picks didn't load (InvalidDataException: bad gzip).", e.XpLine);
        now = Run(e, now, 5000);
        Check("...and it is not tried again and again", loads == 1);
        mark = g.Chat.Count;
        e.Command("status");
        Check("/wp status has the reason", SaidIn(g, mark, "[WP] XP picks: InvalidDataException: bad gzip.\n"), Said(g, mark));
        e.Command("xp bonus 12");
        Check("the bonus is a setting: it can be set all the same", e.Settings.XpBonus == 12);

        loads = 0;
        e.SetXpLoader(delegate { loads++; return null; });
        mark = g.Chat.Count;
        e.Command("xp");
        e.Command("xp");
        Check("a loader with nothing to give: said, once asked", Said(g, mark) == "[WP] The picks didn't load (the quest table is not in the DLL).\n[WP] The picks didn't load (the quest table is not in the DLL).\n" && loads == 1, Said(g, mark));
        e.SetXpLoader(null);
        mark = g.Chat.Count;
        e.Command("xp");
        Check("no loader at all: said", Said(g, mark) == "[WP] The picks didn't load.\n", Said(g, mark));
        e.SetXpLoader(delegate { throw new InvalidDataException("the table is cut short after its three hundred and eleventh row, where a quest of the Olthoi wars should have been and was not"); });
        now = Run(e, now, 1100);
        Check("a reason too long for the window is cut under the list, within the window", e.XpLine.StartsWith("The picks didn't load (InvalidDataException: the table is cut short", StringComparison.Ordinal)
            && e.XpLine.EndsWith("...", StringComparison.Ordinal) && TextFit.Width(e.XpLine) <= WindowLayout.Inner - WindowLayout.Slack, e.XpLine);
        e.SetXpLoader(delegate { loads++; return MiniPicks(); });
        mark = g.Chat.Count;
        e.Command("xp");
        Check("a loader that works is used, once", SaidIn(g, mark, "[WP] Best XP at level 250: ") && loads == 2);
        e.Command("xp");
        Check("...and not again", loads == 2);
        e.SetXpLoader(delegate { return XpTable.Parse(new StringReader("X\tD\t60\tt\t\t\tOnly One\nB\t0.5\t0\t0\t0\t0\t0\t\t\t\t1\n")); });
        mark = g.Chat.Count;
        e.Command("status");
        Check("another loader: its picks, not the ones that were read before", SaidIn(g, mark, "[WP] XP picks: 1 on record"), Said(g, mark));

        // logging off: the next character starts clean
        e = XpEngine(out g, out now);
        e.Command("xp");
        e.Logoff();
        mark = g.Chat.Count;
        e.Command("xp 1");
        Check("after logging off, a number has no list to pick from", Said(g, mark).StartsWith("[WP] No pick matches \"1\".", StringComparison.Ordinal) && e.Quest == null, Said(g, mark));
        e = XpEngine(out g, out now);
        e.XpWatch(true);
        e.XpWatch(false);
        e.XpWatch(true);                    // the pack was read this moment: its next turn is seconds away
        int packReads = g.PackReads;
        e.Logoff();
        g.Pack[503] = 1;
        now = Run(e, now, 1100);
        Check("...and the pack is the next character's: read with the next second, not when its turn comes", g.PackReads == packReads + 1 && XpRowOf(e, "Honey Cake for Willa") != null
            && XpRowOf(e, "Honey Cake for Willa").Status == "In pack", (g.PackReads - packReads) + " " + XpRowText(XpRowOf(e, "Honey Cake for Willa")));

        // random play: whatever the flags, the level and the pack, a look never throws and holds together
        XpTable t = MiniPicks();
        Random rnd = new Random(1313);
        string[] keys = { "bearwait", "fangwait", "cakefirst", "cakeonce", "zestwait", "applewait", "clawdone", "arenawait", "room18", "bluemember", "redmember" };
        int looks = 0;
        string broken = "";
        for (int round = 0; round < 4000 && broken.Length == 0; round++)
        {
            List<string> have = new List<string>();
            foreach (string key in keys)
            {
                int kind = rnd.Next(4);
                if (kind == 0) continue;
                have.Add(kind == 1 ? QLine(key, 1, T0 - rnd.Next(100000), key, 1, 0)
                       : kind == 2 ? QLine(key, rnd.Next(3), T0 - rnd.Next(100000), key, -1, 72000)
                       : QLine(key, rnd.Next(4), T0 - rnd.Next(700000), key, 3, 604800));
            }
            XpRules.FlagSource flags = Flags(have.ToArray());
            int level = rnd.Next(5) == 0 ? 0 : 1 + rnd.Next(275), bonus = rnd.Next(3) == 0 ? rnd.Next(501) : 0, pack = rnd.Next(3) == 0 ? rnd.Next(200) : 0;
            foreach (XpPick p in t.All)
            {
                XpLook look = XpRules.Look(p, level, bonus, T0, flags, pack);
                looks++;
                bool live = look.State == XpRules.Open || look.State == XpRules.Waiting;
                if (look.Pick != p || look.State < XpRules.Open || look.State > XpRules.Done) broken = "state";
                else if (live != (look.Branch != null)) broken = "a branch for what is open or waiting, and only then";
                else if (live && (look.Low < 0 || look.Low > look.High || look.High != XpRules.At(look.Branch, level, bonus))) broken = "from and to";
                else if ((look.State == XpRules.Waiting) != (look.ReadyAt > T0)) broken = "a time for what is waiting, and only then";
                else if (look.InPack && (look.State != XpRules.Open || !p.Give || pack < look.Branch.Need)) broken = "in the pack";
                else if (look.State == XpRules.Level && level == 0) broken = "a level limit with no level";
                else if (live && level > 0 && ((look.Branch.MinLevel > 0 && level < look.Branch.MinLevel) || (look.Branch.MaxLevel > 0 && level > look.Branch.MaxLevel))) broken = "a branch outside its level";
                if (broken.Length > 0) broken += ": " + p.Name + " at level " + level + ", pack " + pack + ", " + string.Join(" / ", have.ToArray());
                int tone;
                string status = Engine.XpStatus(look, level, T0, out tone), tell = Engine.XpTell(look, level, T0), about = Engine.XpAbout(look, level, T0);
                // (the status is for the window's list, which holds what is open or on a timer)
                if (broken.Length == 0 && (live != (status.Length > 0) || tell.Length == 0 || !about.StartsWith(p.Name + ": ", StringComparison.Ordinal))) broken = "words for " + p.Name;
            }
        }
        Check("random flags, levels, bonuses and packs: " + looks + " looks hold together", broken.Length == 0 && looks == 40000, broken);
    }

    // ============================================================================================
    static void RealXpTests(string path)
    {
        section = "xp: the real table";
        if (!File.Exists(path)) { Check("quest table file exists: " + path, false); return; }
        XpTable t;
        QuestTable quests;
        QuestTies ties;
        System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
        using (FileStream fs = File.OpenRead(path)) t = XpTable.LoadGzipHead(fs);
        long ms = sw.ElapsedMilliseconds;
        using (FileStream fs = File.OpenRead(path)) quests = QuestTable.LoadGzip(fs);
        using (FileStream fs = File.OpenRead(path)) ties = QuestTies.LoadGzipHead(fs);
        int branches = 0, noQuest = 0, badOrder = 0, starless = 0;
        int[] kinds = new int[5];
        Dictionary<string, bool> names = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (XpPick p in t.All)
        {
            kinds["DWSOF".IndexOf(p.Tier)]++;
            names[p.Key] = true;
            if ((p.Tier == 'D' || p.Tier == 'W') && p.Timer <= 0) badOrder++;
            if ((p.Tier == 'D' || p.Tier == 'W') && p.Flags.Length == 0) starless++;
            for (int i = 0; i < p.Branches.Length; i++)
            {
                XpBranch b = p.Branches[i];
                branches++;
                if (i > 0 && b.Share > p.Branches[i - 1].Share) badOrder++;
                if (p.Give != (b.Need >= 1)) badOrder++;
                if (b.Quests.Length == 0) noQuest++;
                foreach (int id in b.Quests)
                {
                    Quest q = quests.ById(id);
                    if (q == null) { noQuest++; continue; }
                    QuestStep last = q.Steps[q.Steps.Length - 1];
                    if (p.Give && (last.Kind != 'G' || Array.IndexOf(p.Items, last.Item) < 0)) noQuest++;
                }
            }
        }
        Console.WriteLine("  picks: " + t.All.Count + " (daily " + kinds[0] + ", weekly " + kinds[1] + ", to save " + kinds[2] + ", once " + kinds[3] + ", to farm " + kinds[4] + "), "
            + branches + " branches, read alone in " + ms + " ms");
        Check("the picks are there, some of every kind", t.All.Count >= 40 && kinds[0] >= 20 && kinds[1] >= 1 && kinds[2] >= 3 && kinds[3] >= 5 && kinds[4] >= 5, t.All.Count.ToString());
        Check("each has its own name", names.Count == t.All.Count);
        Check("every branch has a quest of the table that leads to it, ending with the hand-in of one of its things", noQuest == 0, noQuest.ToString());
        Check("a pick's branches come best share first; a hand-in takes at least one, a talk nothing; a daily has a timer", badOrder == 0, badOrder.ToString());
        Check("read alone, the head of the table takes a moment", ms < 500, ms + " ms");
        Console.WriteLine("  picks: " + starless + " on a timer the reward doesn't start itself (no star for those)");

        // picks every player of the game knows, as the stock data has them
        XpPick shade = Pick(t, "Shade of Antemy"), essence = Pick(t, "Corrupted Essence for Francois di Terli or 2 others"), trinket = Pick(t, "Falatacot Blood Prophetess Trinket for Roderick"),
               orders = Pick(t, "Experience Orders for Royal Guard"), token = Pick(t, "Olthoi Token of the Experience for Mayor Trenlach");
        Check("(they are in the table)", shade != null && essence != null && trinket != null && orders != null && token != null);
        if (shade == null || essence == null || trinket == null || orders == null || token == null) return;
        Check("Shade of Antemy: half a level every 20 hours, bounded by half of the last level", shade.Tier == 'D' && shade.Timer == 72000 && !shade.Give && shade.Branches.Length == 1
            && shade.Branches[0].Share == 0.5 && shade.Branches[0].Most == 1695225700L && shade.Flags.Length == 1 && shade.Flags[0] == "cleansingthethronewaiting_1209"
            && XpRules.Short(XpRules.At(shade.Branches[0], 250, 0)) == "1.18B" && XpRules.At(shade.Branches[0], 274, 0) == 1695225700L, XpRules.At(shade.Branches[0], 274, 0).ToString());
        Check("Corrupted Essence: a hundred, ten or one, from level 150, the hundred once a day, at any of three NPCs", essence.Tier == 'D' && essence.Timer == 86400 && essence.Give
            && essence.ItemNames.Length == 1 && essence.ItemNames[0] == "Corrupted Essence" && essence.Branches.Length == 3 && essence.Branches[0].Share == 4.0 && essence.Branches[0].Need == 100
            && essence.Branches[0].Most == 1627268100L && essence.Branches[0].MinLevel == 150 && essence.Branches[0].Open.Length == 1 && essence.Branches[0].Open[0] == "corruptedessenceturnintimer"
            && essence.Branches[1].Need == 10 && essence.Branches[1].Open.Length == 0 && essence.Branches[2].Need == 1 && essence.Branches[0].Quests.Length >= 3);
        Check("...its timer is the lesser essence's too: two picks under one star", t.Starred("corruptedessenceturnintimer").Count == 2);
        Check("Roderick's trinket: 30% the first time, 20% after, on a timer the hand-in starts", trinket.Branches.Length == 2 && trinket.Branches[0].Share == 0.3 && trinket.Branches[0].Most == 1017135420L
            && trinket.Branches[0].Open.Length == 2 && trinket.Branches[0].Stamp.Length == 1 && trinket.Branches[0].Stamp[0] == "chdsfalatacotcharm0608" && trinket.Branches[1].Share == 0.2
            && trinket.Branches[1].Open.Length == 0 && trinket.Branches[1].Stamp[0] == "chdsfalatacotcharm0608" && trinket.Flags[0] == "chdsfalatacotcharm0608");
        Check("Experience Orders: a whole level, no bound, no timer: one to save", orders.Tier == 'S' && orders.Timer == 0 && orders.Branches.Length == 1 && orders.Branches[0].Share == 1.0
            && orders.Branches[0].Most == 0 && XpRules.Grows(orders.Branches[0], 273) && !XpRules.Grows(orders.Branches[0], 274));
        Check("the Olthoi token: a quarter of a level once a week, from level 200", token.Tier == 'W' && token.Timer == 604800 && token.Branches[0].Share == 0.25 && token.Branches[0].MinLevel == 200);
        int tied = 0, stars = 0;
        foreach (XpPick p in t.All)
            foreach (string flag in p.Flags)
            {
                stars++;
                if (ties.Of(flag, QuestTies.Timer).Length > 0 || ties.Of(flag, QuestTies.Mark).Length > 0) tied++;
            }
        Console.WriteLine("  picks: " + stars + " timers get a star; " + tied + " of them are a timer or a mark of a quest of the table as well");
        Check("the starred timers are ones the tracker knows a quest for, nearly all", stars >= 25 && tied >= stars - 3, tied + " of " + stars);

        // the engine on the real table: a level 250 character with no quest list
        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        e.SetQuests(quests);
        e.SetQuestTies(ties);
        e.SetXp(t);
        g.MyLevel = 250;
        utcNow = T0;
        int now = Run(e, 1000, 100);
        int mark = g.Chat.Count;
        e.Command("xp all");
        int numbered = 0;
        for (int i = mark + 1; i < g.Chat.Count; i++) if (g.Chat[i].IndexOf(". <Tell:IIDString:", StringComparison.Ordinal) > 0) numbered++;
        Check("/wp xp all lists every pick of the table", numbered == t.All.Count && g.Chat.Count == mark + 1 + t.All.Count, numbered.ToString());
        Check("...the ones to save first at 250: a whole level", g.Chat[mark + 1].EndsWith(": 2.37B. No timer. Save it for 274.", StringComparison.Ordinal), g.Chat[mark + 1]);
        Check("found by what the names leave out: the arena's own name, a flag, the third NPC", t.Find("colosseum", true).Count == 1 && t.Find("colosseum", true)[0].Name == "Master Arbitrator"
            && t.Find("aerbax", true).Count == 1 && t.Find("aerbax", true)[0].Name == "Emissary of Asheron" && t.Find("tyrina", true).Count == 2 && t.Find("tyrina", false).Count == 0,
            t.Find("colosseum", true).Count + " " + t.Find("aerbax", true).Count + " " + t.Find("tyrina", true).Count);
        mark = g.Chat.Count;
        e.Command("xp shade");
        Check("/wp xp shade starts the Shade of Antemy's quest", e.Quest != null && e.Quest.Name.StartsWith("Shade of Antemy", StringComparison.Ordinal)
            && g.Chat[mark] == "[WP] Shade of Antemy: 50% of a level (at most 1,695,225,700). Again after 20 hours. At level 250: 1.18B.", g.Chat[mark]);
        e.Command("quest clear");
        e.XpWatch(true);
        int cut = 0;
        foreach (XpRow r in e.XpRows) if (r.Name.EndsWith("...", StringComparison.Ordinal)) cut++;
        Console.WriteLine("  window: " + e.XpRows.Count + " picks on the list of a level 250 character with no quest list, " + cut + " names cut; \"" + e.XpLine + "\"");
        bool fits = true, go = true;
        foreach (XpRow r in e.XpRows)
        {
            if (TextFit.Width(r.Name) > WindowLayout.ColXp - WindowLayout.Slack || TextFit.Width(r.Xp) > WindowLayout.ColXpAmount - WindowLayout.Slack
                || TextFit.Width(r.Status) > WindowLayout.ColXpStatus - WindowLayout.Slack) fits = false;
            if (r.Action != Engine.XpGoWord) go = false;
        }
        Check("every row of the real list fits its columns, and has its button", fits && go && e.XpRows.Count >= 40 && cut <= 8, cut.ToString());
        // every pick can be started, or says why not, at every level
        int started = 0, offered = 0, said = 0;
        string failed1 = "";
        foreach (int level in new int[] { 1, 80, 150, 200, 250, 275 })
        {
            g.MyLevel = level;
            foreach (XpPick p in t.All)
            {
                e.Command("quest clear");
                e.QuestResults = new List<QuestHit>();
                mark = g.Chat.Count;
                e.Click("X" + p.Id.ToString(CultureInfo.InvariantCulture));
                if (e.Quest != null) started++;
                else if (e.QuestResults.Count > 1) offered++;
                else if (g.Chat.Count == mark + 1 && (g.Last.IndexOf("It opens at level ", StringComparison.Ordinal) > 0 || g.Last.EndsWith("You're past its level.", StringComparison.Ordinal))) said++;
                else failed1 += p.Name + " at " + level + "; ";
            }
        }
        Console.WriteLine("  picks, clicked at six levels: " + started + " start a quest, " + offered + " offer several, " + said + " say they are not for that level");
        Check("every pick starts a quest, offers its quests, or says it is not for your level", failed1.Length == 0 && started + offered + said == 6 * t.All.Count, failed1);
        Check("none of it sent anything to the server", g.Typed.Count == 0);
    }
}
