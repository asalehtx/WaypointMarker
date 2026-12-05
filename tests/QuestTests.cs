// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// QuestTests.cs - the quest table and the engine walking a quest: finding one, the steps, what ticks a step off
// (chat, the pack, a portal), holding and dropping, coming back after a relog. On a small made-up table that
// sits on the small world of RouteTests.cs, then on the real table.
// Part of the test program in Tests.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using WaypointMarker;

public static partial class Tests
{
    static readonly AcPos BearsNear = Land(0x42, 0x31, 60, 60), BearsFar = Land(0x64, 0x25, 100, 100);
    static readonly AcPos OreChest = Inside(0x0102, 55, 12, 0), ElderBear = Inside(0x0103, 20, 5, 0);
    static readonly AcPos OldGate = East.Offset(60, 0, 0), Shrine = West.Offset(-40, 0, 0), HoneyJar = East.Offset(-30, 10, 0);

    static string Spot(AcPos p, bool hasZ, int n)
    {
        return "A\t" + p.Cell.ToString("X8") + "\t" + N(p.X) + "\t" + N(p.Y) + "\t" + (hasZ ? N(p.Z) : "?") + "\t" + n + "\n";
    }

    /// <summary>A handful of quests on the small world, as table text.</summary>
    static string MiniQuestText()
    {
        StringBuilder b = new StringBuilder("# mini quests 1 | test stamp\n# second comment\n");
        b.Append("O\t1\tBea\n").Append(Spot(Bea, true, 1));
        b.Append("O\t2\tCave Bear\n").Append(Spot(BearsFar, false, 90)).Append(Spot(BearsNear, false, 40));
        b.Append("O\t3\tDigger\n").Append(Spot(Digger, true, 1));
        b.Append("O\t4\tOre Chest\n").Append(Spot(OreChest, true, 1));
        b.Append("O\t5\tWilla\n").Append(Spot(West.Offset(30, 0, 0), true, 1));
        b.Append("O\t6\tOld Gate\n").Append(Spot(OldGate, true, 1));
        b.Append("O\t7\tShrine\n").Append(Spot(Shrine, true, 1));
        b.Append("O\t8\tHoney Jar\n").Append(Spot(HoneyJar, true, 1));
        b.Append("O\t9\tElder Bear\n").Append(Spot(ElderBear, true, 1));
        b.Append("O\t10\tGrizzly\n").Append(Spot(BearsNear.Offset(20, 0, 0), false, 12));
        b.Append("O\t11\tNowhere Man\n");
        b.Append("O\t12\tCave Bear\n").Append(Spot(OldGate, true, 1));        // the same name under another id

        b.Append("Q\t1\tBear Fang for Bea\tg\t0\t0\t0\t1,000 xp; Fang Mace\t\n");
        b.Append("S\tL\t1\t501\tBear Fang\tLoot Bear Fang from Cave Bear or Grizzly (drops about 1 in 20)\t\t2,10\n");
        b.Append("S\tG\t0\t501\tBear Fang\tGive Bear Fang to Bea\tHere you go, a fine mace\t1\n");

        b.Append("Q\t2\tBear Fang for Willa\tgch\t0\t0\t0\tPyreal x500\t\n");
        b.Append("S\tN\t1\t501\tBear Fang\tHave Bear Fang (the data doesn't say where it comes from)\t\t\n");
        b.Append("S\tG\t0\t501\tBear Fang\tShow Bear Fang to Willa (hand it over, you keep it)\t\t5\n");

        b.Append("Q\t3\tCave Bear kill task (Bea)\tk\t20\t0\t72000\t5,000 xp; a title\tbear kill counter\n");
        b.Append("S\tT\t0\t0\t\tTalk to Bea to start\t@So, you wish to hunt\t1\n");
        b.Append("S\tK\t5\t0\t\tKill 5 Cave Bear\t\t2\n");
        b.Append("S\tT\t0\t0\t\tGo back to Bea\t@Excellent work, friend\t1\n");

        b.Append("Q\t4\tDigger: Miner's Pick\tt\t0\t40\t-1\tMiner's Pick\t\n");
        b.Append("S\tC\t3\t504\tOre Chunk\tOpen Ore Chest for Ore Chunk (3 of them)\t\t4\n");
        b.Append("S\tT\t0\t0\t\tTalk to Digger\t\t3\n");

        b.Append("Q\t5\tHoney\tt\t0\t0\t600\tHoney Drop x3\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Willa\t\t5\n");

        b.Append("Q\t6\tHoney Cake for Willa\tg\t0\t0\t0\t250 xp\t\n");
        b.Append("S\tP\t1\t502\tHoney Jar\tPick up Honey Jar\t\t8\n");
        b.Append("S\tM\t1\t503\tHoney Cake\tMake Honey Cake: use Honey Jar on Flour\t\t\n");
        b.Append("S\tG\t0\t503\tHoney Cake\tGive Honey Cake to Willa\t\t5\n");

        b.Append("Q\t7\tShrine: Blessing\to\t0\t0\t0\t10,000 luminance\t\n");
        b.Append("S\tE\t0\t0\t\tGo through Old Gate\t\t6\n");
        b.Append("S\tN\t0\t0\t\tBe a Knight of the Radiant Blood\t\t\n");
        b.Append("S\tD\t0\t0\t\tKill Elder Bear\tThe Elder Bear falls\t9\n");
        b.Append("S\tU\t0\t0\t\tUse Shrine\t\t7\n");

        b.Append("Q\t8\tNowhere Man: 5 xp\tt\t0\t0\t0\t5 xp\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Nowhere Man\t\t11\n");

        b.Append("Q\t9\tTwo Hunts\tk\t0\t0\t0\t7 xp\t\n");
        b.Append("S\tK\t2\t0\t\tHunt 2 Grizzly\t\t2,10\n");
        b.Append("S\tL\t1\t505\tClaw\tLoot Claw from Cave Bear or Grizzly\t\t2,10\n");

        b.Append("Q\t10\tGolden Apple\to\t0\t0\t0\t9 xp\t\n");
        b.Append("S\tP\t1\t506\tGolden Apple\tPick up Golden Apple\t\t8\n");

        b.Append("Q\t11\tOdd | Name\tt\t0\t0\t0\t1 xp\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Cave Bear\t\t2,12\n");
        b.Append("S\tT\t0\t0\t\tTalk to Bea\t\t1\n");
        return b.ToString();
    }

    static QuestTable MiniQuests() { return QuestTable.Parse(new StringReader(MiniQuestText())); }

    static Engine QuestEngine(out FakeGame g, out FakeDrawer d)
    {
        Engine e = RouteEngine(MiniWorld(null), out g, out d);
        e.SetQuests(MiniQuests());
        e.Settings.Routes = false;            // straight markers: the fast way has its own tests
        g.Me = East;
        return e;
    }

    static bool SaidSince(FakeGame g, int from, string part) { return Since(g, from).IndexOf(part, StringComparison.Ordinal) >= 0; }

    static void QuestTableTests()
    {
        section = "quest table";
        QuestTable t = MiniQuests();
        Check("quests read", t.All.Count == 11, t.All.Count.ToString());
        Check("stamp is the first comment", t.Stamp == "mini quests 1 | test stamp", t.Stamp);
        Check("things counted", t.Things == 12);
        Check("two things with one name: named once, both their places", t.ById(11).Steps[0].Names.Length == 1 && t.ById(11).Steps[0].Names[0] == "Cave Bear"
            && t.ById(11).Steps[0].Spots.Length == 3);
        Quest fang = t.ByName("bear fang for bea");
        Check("by name, any case", fang != null && fang.Id == 1);
        Check("by id", ReferenceEquals(t.ById(1), fang) && t.ById(8).Name == "Nowhere Man: 5 xp" && t.ById(0) == null && t.ById(12) == null);
        Check("kind, reward", fang.Kind == 'g' && fang.Reward == "1,000 xp; Fang Mace" && !fang.Cut && !fang.Holes);
        Check("flags after the kind", t.ById(2).Kind == 'g' && t.ById(2).Cut && t.ById(2).Holes);
        Quest kill = t.ById(3);
        Check("levels, repeat", kill.MinLevel == 20 && kill.MaxLevel == 0 && kill.Repeat == 72000 && t.ById(4).MaxLevel == 40 && t.ById(4).Repeat == -1);
        Check("steps in order", kill.Steps.Length == 3 && kill.Steps[0].Kind == 'T' && kill.Steps[1].Kind == 'K' && kill.Steps[2].Kind == 'T');
        Check("step text, say, count", kill.Steps[1].Text == "Kill 5 Cave Bear" && kill.Steps[1].Count == 5 && kill.Steps[0].Say == "@So, you wish to hunt");
        QuestStep loot = fang.Steps[0];
        Check("item and its name", loot.Item == 501 && loot.ItemName == "Bear Fang" && loot.WantsItem && loot.Need == 1);
        Check("a give step doesn't wait for the pack", !fang.Steps[1].WantsItem && fang.Steps[1].Item == 501);
        Check("names of the things, once each", loot.Names.Length == 2 && loot.Names[0] == "Cave Bear" && loot.Names[1] == "Grizzly");
        Check("spots of every thing, in order", loot.Spots.Length == 3 && At(loot.Spots[0].Pos, BearsFar) && At(loot.Spots[2].Pos, BearsNear.Offset(20, 0, 0)));
        Check("a spot knows what stands there and how many", loot.Spots[0].Name == "Cave Bear" && loot.Spots[0].Count == 90 && loot.Spots[2].Name == "Grizzly" && loot.Spots[2].Count == 12);
        Check("? is no height", !loot.Spots[0].HasZ && loot.Spots[0].Pos.Z == 0 && fang.Steps[1].Spots[0].HasZ);
        Check("a step with no things has no spots", t.ById(6).Steps[1].Spots.Length == 0 && t.ById(6).Steps[1].Names.Length == 0);
        Check("a thing with no place gives a name and no spot", t.ById(8).Steps[0].Names.Length == 1 && t.ById(8).Steps[0].Spots.Length == 0);
        Check("need counts", t.ById(4).Steps[0].Need == 3 && t.ById(4).Steps[0].WantsItem);
        Check("kill and talk steps don't want an item", !kill.Steps[1].WantsItem && !kill.Steps[0].WantsItem);

        section = "quest search";
        int total;
        List<QuestHit> hits = t.Find("bear fang", 10, out total);
        Check("all words: two quests", total == 2 && hits.Count == 2 && hits[0].Quest.Id == 1 && hits[1].Quest.Id == 2, total.ToString());
        Check("both start with it", hits[0].Tier == 1 && hits[1].Tier == 1);
        hits = t.Find("Honey", 10, out total);
        Check("the name itself comes first", total == 2 && hits[0].Quest.Id == 5 && hits[0].Tier == 0 && hits[1].Quest.Id == 6 && hits[1].Tier == 1);
        hits = t.Find("willa", 10, out total);
        Check("words in the name", total == 3 && hits[0].Tier == 2 && hits[0].Quest.Name == "Bear Fang for Willa");
        Check("found by a step alone, after the names", hits[2].Quest.Id == 5 && hits[2].Tier == 3);
        hits = t.Find("grizzly", 10, out total);
        Check("found by a monster in a step", total == 2 && hits[0].Quest.Id == 1 && hits[0].Tier == 3 && hits[1].Quest.Id == 9);
        hits = t.Find("fang mace", 10, out total);
        Check("found by the reward", total == 1 && hits[0].Quest.Id == 1);
        hits = t.Find("kill counter", 10, out total);
        Check("found by the extra words", total == 1 && hits[0].Quest.Id == 3);
        hits = t.Find("miners pick", 10, out total);
        Check("punctuation doesn't matter", total == 1 && hits[0].Quest.Id == 4);
        hits = t.Find("bear willa", 10, out total);
        Check("every word has to be there", total == 1 && hits[0].Quest.Id == 2);
        hits = t.Find("dragon", 10, out total);
        Check("nothing found", total == 0 && hits.Count == 0);
        hits = t.Find("  ", 10, out total);
        Check("nothing asked", total == 0 && hits.Count == 0);
        hits = t.Find("a", 3, out total);
        Check("no more than asked for, the total says how many", hits.Count == 3 && total == 11, total.ToString());

        section = "quest table: bad rows";
        QuestTable odd = QuestTable.Parse(new StringReader(
            "O\t1\tBea\nA\tZZZZ\t1\t2\t3\t1\nA\t41300001\t104\t96\t0\t1\nA\tshort\n"
            + "Q\t1\tGood\tg\t0\t0\t0\tr\t\nS\tT\t0\t0\t\tTalk to Bea\t\t1,77,x\n"
            + "Q\tx\tBad number\tg\t0\t0\t0\tr\t\nS\tT\t0\t0\t\torphan\t\t1\n"
            + "Q\t3\tNo steps\tg\t0\t0\t0\tr\t\n"
            + "Q\t4\tShort row\n"
            + "S\tT\t0\t0\t\tafter a short row\t\t1\n"
            + "\n# late comment\nX\tunknown\trow\n"
            + "Q\t5\tLast\tk\t1\t2\t3\tr\twords\nS\tK\tmany\t0\t\tbad count\t\t1\nS\tK\t2\t0\t\tKill 2\t\t1\n"));
        Check("bad rows are left out, the rest is read", odd.All.Count == 2 && odd.All[0].Name == "Good" && odd.All[1].Name == "Last", odd.All.Count.ToString());
        Check("a bad place row costs that place only", odd.All[0].Steps[0].Spots.Length == 1 && At(odd.All[0].Steps[0].Spots[0].Pos, Bea));
        Check("a step that names an unknown thing keeps the known ones", odd.All[0].Steps[0].Names.Length == 1);
        Check("a bad step row costs that step only", odd.All[1].Steps.Length == 1 && odd.All[1].Steps[0].Text == "Kill 2");
        Check("an empty table", QuestTable.Parse(new StringReader("")).All.Count == 0);
    }

    static void QuestFollowTests()
    {
        section = "quest: finding and starting";
        FakeGame g; FakeDrawer d;
        Engine e = QuestEngine(out g, out d);
        int t = Run(e, 0, 300);
        e.Command("quest");
        Check("no quest: says how", SaidSince(g, 0, "/wp quest <text>: finds a quest") && SaidSince(g, 0, "(11 quests)"));
        int mark = g.Chat.Count;
        e.Command("quest dragon");
        Check("nothing found", SaidSince(g, mark, "No quest matches \"dragon\"") && e.Quest == null);
        mark = g.Chat.Count;
        e.Command("quest bear fang");
        Check("two found: listed, none started", SaidSince(g, mark, "2 quests for \"bear fang\"") && e.Quest == null && e.QuestResults.Count == 2);
        Check("the list is numbered and clickable", SaidSince(g, mark, "1. <Tell:IIDString:" + Engine.LinkId + ":Q1>Bear Fang for Bea</Tell>")
            && SaidSince(g, mark, "2. <Tell:IIDString:" + Engine.LinkId + ":Q2>Bear Fang for Willa</Tell>"));
        Check("the list says steps and reward", SaidSince(g, mark, "(2 steps: 1,000 xp; Fang Mace)"));
        mark = g.Chat.Count;
        e.Command("quest 3");
        Check("a number past the list", SaidSince(g, mark, "The list has 2.") && e.Quest == null);
        mark = g.Chat.Count;
        e.Command("quest 2");
        Check("a number picks from the list", e.Quest != null && e.Quest.Id == 2 && e.QuestFollowed);
        Check("a long chain says so", SaidSince(g, mark, "This one is a long chain."));
        e.Command("quest stop");
        Check("stop drops it", e.Quest == null && !e.HasTarget && SaidSince(g, mark, "Dropped Bear Fang for Willa."));
        mark = g.Chat.Count;
        e.Command("quest stop");
        Check("stop with nothing picked", SaidSince(g, mark, "No quest picked."));

        mark = g.Chat.Count;
        e.Command("quest cave bear kill");
        Check("one match starts", e.Quest != null && e.Quest.Id == 3 && e.QuestStepIndex == 0);
        Check("header: name, level, reward, repeat", SaidSince(g, mark, "Quest: Cave Bear kill task (Bea). Level 20+. Reward: 5,000 xp; a title. Again after 20 hours."));
        Check("the steps are listed", SaidSince(g, mark, "[WP] 1. Talk to Bea to start") && SaidSince(g, mark, "[WP] 2. Kill 5 Cave Bear") && SaidSince(g, mark, "[WP] 3. Go back to Bea"));
        Check("the first step is announced with its place", SaidSince(g, mark, "Step 1 of 3: Talk to Bea to start. At " + Bea.MapText));
        Check("no \"Marked\" line for a step", !SaidSince(g, mark, "Marked "));
        Check("the marker is on Bea", e.HasTarget && At(e.Target.Pos, Bea) && e.Target.Name == "Bea");
        t = Run(e, t + 16, 300);
        Check("the marker's upper line is the step", d.Last != null && d.Last.Title == "Talk to Bea to start", d.Last == null ? "" : d.Last.Title);
        Check("the window's lines", e.QuestLine == "Cave Bear kill task (Bea)" && e.QuestStepLine == "1 of 3: Talk to Bea to start", e.QuestStepLine);
        Check("the quest is in the settings", e.Settings.Quest == "Cave Bear kill task (Bea)|0|1" && e.SettingsDirty, e.Settings.Quest);

        g.MyLevel = 12;
        mark = g.Chat.Count;
        e.Command("quest cave bear kill");
        Check("too low: the header says your level", SaidSince(g, mark, "Level 20+ (you're 12)."));
        g.MyLevel = 126;
        mark = g.Chat.Count;
        e.Command("q digger");
        Check("q is short for quest; a level cap, once only", SaidSince(g, mark, "Quest: Digger: Miner's Pick. Level 1-40 (you're 126). Reward: Miner's Pick. Once per character."));
        mark = g.Chat.Count;
        e.Command("quest honey");
        Check("the name itself starts, whatever else matches", e.Quest.Id == 5 && SaidSince(g, mark, "Again after 10 minutes."));
        Check("one step: no list", !SaidSince(g, mark, "[WP] 1. "));
        mark = g.Chat.Count;
        e.Command("quest find honey");
        Check("find only lists", SaidSince(g, mark, "2 quests for \"honey\"") && e.Quest.Id == 5);
        mark = g.Chat.Count;
        e.Click("Q6");
        Check("a click on a listed quest starts it", e.Quest.Id == 6 && SaidSince(g, mark, "Quest: Honey Cake for Willa."));
        e.Click("Q99");
        e.Click("Qx");
        Check("a click on nothing changes nothing", e.Quest.Id == 6);

        section = "quest: a kill task, start to finish";
        e = QuestEngine(out g, out d);
        t = Run(e, 0, 300);
        e.Command("quest cave bear kill");
        g.Me = Bea.Offset(2, 0, 0);
        mark = g.Chat.Count;
        t = Run(e, t + 16, 300);
        Check("arriving says so", SaidSince(g, mark, "You're at Bea."));
        e.ChatLine("Bea tells you, \"You do not meet the requirements.\"");
        Check("an answer that isn't the one on record doesn't count", e.QuestStepIndex == 0);
        e.ChatLine("You say, \"So, you wish to hunt\"");
        e.ChatLine("You tell Bea, \"So, you wish to hunt\"");
        e.ChatLine("[WP] So, you wish to hunt");
        Check("your own words don't count", e.QuestStepIndex == 0);
        e.ChatLine("Willa tells you, \"So, you wish to hunt? Ask Bea.\"");
        e.ChatLine("Bea says, \"So, you wish to hunt?\"");
        e.ChatLine("So, you wish to hunt, says the sign.");
        Check("words she tells you alone don't count from anyone else, or said aloud", e.QuestStepIndex == 0);
        mark = g.Chat.Count;
        e.ChatLine("Bea tells you, \"So, you wish to hunt? Slay five of the bears of the eastern caves and I will reward you well, for they have "
                 + "eaten every loaf I set out to cool since the last new moon and I am at my wits' end with the lot of them.\"\n");
        Check("the answer on record moves on (a long line too)", e.QuestStepIndex == 1 && SaidSince(g, mark, "Step 2 of 3: Kill 5 Cave Bear."));
        Check("a spawn area: around, the nearest of two", SaidSince(g, mark, "Around " + BearsNear.MapText) && SaidSince(g, mark, "The nearest of 2 places (/wp quest where lists them)."));
        Check("the marker is on the near area", At(e.Target.Pos, BearsNear) && !e.Target.HasZ && e.Target.Name == "Cave Bear");
        Check("saved with the step", e.Settings.Quest == "Cave Bear kill task (Bea)|1|1");
        e.ChatLine("You have killed 3 Drudge Lurkers! You must kill 100 to complete your task.");
        Check("another task's kills aren't this one's", e.QuestStepLine == "2 of 3: Kill 5 Cave Bear", e.QuestStepLine);
        e.ChatLine("You have killed 2 Cave Bears! You must kill 5 to complete your task.");
        Check("the count shows", e.QuestStepLine == "2 of 3: Kill 5 Cave Bear (2 of 5)" && e.Target.Title == "Kill 5 Cave Bear (2 of 5)", e.Target.Title);
        t = Run(e, t + 16, 400);
        Check("and on the marker", d.Last.Title == "Kill 5 Cave Bear (2 of 5)", d.Last.Title);
        e.ChatLine("You have killed 4 Cave Bears! You must kill 6 to complete your task.");
        Check("the game's own number wins", e.QuestStepLine == "2 of 3: Kill 5 Cave Bear (4 of 6)", e.QuestStepLine);
        e.ChatLine("You have killed 5 Drudge Lurkers! Your task is complete!");
        Check("another task finishing isn't this one", e.QuestStepIndex == 1);
        g.Me = BearsNear.Offset(30, 0, 0);
        mark = g.Chat.Count;
        t = Run(e, t + 16, 300);
        Check("in the area: says so, once", SaidSince(g, mark, "Cave Bear spawn around here."));
        mark = g.Chat.Count;
        g.Me = BearsNear.Offset(1, 0, 0);
        t = Run(e, t + 16, 300);
        Check("the middle of an area isn't a place to be \"at\"", !SaidSince(g, mark, "You're at") && !SaidSince(g, mark, "spawn around here"));
        mark = g.Chat.Count;
        e.ChatLine("You have killed 6 Cave Bears! Your task is complete!");
        Check("task complete moves on", e.QuestStepIndex == 2 && SaidSince(g, mark, "Task complete.") && SaidSince(g, mark, "Step 3 of 3: Go back to Bea."));
        Check("the marker is back on Bea", At(e.Target.Pos, Bea));
        e.ChatLine("Bea tells you, \"So, you wish to hunt? I told you already.\"");
        Check("the first step's answer isn't the last step's", e.QuestStepIndex == 2 && e.Quest != null);
        mark = g.Chat.Count;
        e.ChatLine("Bea tells you, \"Excellent work, friend! Here is your reward.\"");
        Check("the last step ends the quest", e.Quest == null && !e.HasTarget && SaidSince(g, mark, "That was the last step of Cave Bear kill task (Bea)."));
        Check("nothing left in the settings", e.Settings.Quest == "" && e.Settings.LastTarget == "" && e.QuestLine == "No quest" && e.QuestStepLine == "");
        e.ChatLine("You have killed 6 Cave Bears! Your task is complete!");
        e.ChatLine("Bea tells you, \"Excellent work, friend!\"");
        Check("chat with no quest picked is nothing", e.Quest == null);

        section = "quest: a hand-in";
        e = QuestEngine(out g, out d);
        t = Run(e, 0, 300);
        mark = g.Chat.Count;
        e.Command("quest bear fang for bea");
        Check("the loot step picks the near area of three", e.QuestStepIndex == 0 && At(e.Target.Pos, BearsNear) && SaidSince(g, mark, "The nearest of 3 places"));
        t = Run(e, t + 16, 1200);
        Check("the pack is looked at", g.PackLooks >= 2 && g.PackLooks <= 4, g.PackLooks.ToString());
        Check("no fang yet", e.QuestStepIndex == 0);
        g.Pack[501] = 1;
        mark = g.Chat.Count;
        t = Run(e, t + 16, 1200);
        Check("the fang in the pack moves on", e.QuestStepIndex == 1 && SaidSince(g, mark, "Got Bear Fang.") && SaidSince(g, mark, "Step 2 of 2: Give Bear Fang to Bea."));
        int looks = g.PackLooks;
        t = Run(e, t + 16, 3000);
        Check("a give step leaves the pack alone", g.PackLooks == looks);
        e.ChatLine("You give Willa Bear Fang.");
        Check("giving it to someone else isn't the step", e.QuestStepIndex == 1 && e.Quest != null);
        e.ChatLine("You give Bea Honey Jar.");
        Check("giving her something else isn't the step", e.QuestStepIndex == 1 && e.Quest != null);
        mark = g.Chat.Count;
        e.ChatLine("You give Bea Bear Fang.\n");
        Check("the game's own line about the gift ends it", e.Quest == null && SaidSince(g, mark, "That was the last step of Bear Fang for Bea."));

        e.Command("quest bear fang for bea");
        e.Command("quest next");
        e.ChatLine("Bea tells you, \"Here you go, a fine mace for a fine hunter.\"");
        Check("or the answer on record does", e.Quest == null);
        g.Pack.Clear();
        g.PackByName["bear fang"] = 2;
        mark = g.Chat.Count;
        e.Command("quest bear fang for bea");
        Check("already carrying it (by name, on a server with its own copy): the step is passed over",
              e.QuestStepIndex == 1 && SaidSince(g, mark, "Step 1 of 2: Loot Bear Fang from Cave Bear or Grizzly (drops about 1 in 20). You have it already."));
        mark = g.Chat.Count;
        e.Command("quest back");
        t = Run(e, t + 16, 100);
        Check("stepping back by hand stays there for a moment", e.QuestStepIndex == 0 || SaidSince(g, mark, "Got Bear Fang."));
        e.Command("quest stop");
        g.PackByName.Clear();

        e.Command("quest bear fang for willa");
        Check("a step with no place: no marker", e.Quest.Id == 2 && e.QuestStepIndex == 0 && !e.HasTarget);
        Check("and it says what ticks it off", SaidSince(g, mark, "No place on record for it: the step ticks off when it's in your pack."));
        g.Pack[501] = 1;
        t = Run(e, t + 16, 1200);
        Check("the item arriving moves on, marker or not", e.QuestStepIndex == 1 && e.HasTarget && At(e.Target.Pos, West.Offset(30, 0, 0)));
        e.ChatLine("Willa tells you, \"What have you got there?\"");
        Check("her talking isn't the item shown", e.QuestStepIndex == 1 && e.Quest != null);
        mark = g.Chat.Count;
        e.ChatLine("You allow Willa to examine your Bear Fang.");
        Check("showing an item ends a show step", e.Quest == null);
        g.Pack.Clear();

        g.Pack[506] = 1;
        mark = g.Chat.Count;
        e.Command("quest golden apple");
        Check("the last step is never passed over, carried or not", e.Quest != null && e.Quest.Id == 10 && e.QuestStepIndex == 0 && !SaidSince(g, mark, "already"));
        t = Run(e, t + 16, 1200);
        Check("it ticks off like any step, and that ends the quest", e.Quest == null && SaidSince(g, mark, "Got Golden Apple. That was the last step of Golden Apple."), Since(g, mark));
        g.Pack.Clear();

        section = "quest: counting, chests, dungeons";
        e = QuestEngine(out g, out d);
        t = Run(e, 0, 300);
        mark = g.Chat.Count;
        e.Command("quest miner");
        Check("a step inside a dungeon says which", SaidSince(g, mark, "Step 1 of 2: Open Ore Chest for Ore Chunk (3 of them). Inside Mine."));
        Check("the marker's place is the chest", At(e.Target.Pos, OreChest) && e.Target.Name == "Ore Chest");
        t = Run(e, t + 16, 400);
        Check("from outside the marker is on the way in, named for the step", d.Last != null && d.Last.Title == "Open Ore Chest for.. via Mine Entrance", d.Last == null ? "" : d.Last.Title);
        g.Pack[504] = 2;
        t = Run(e, t + 16, 1200);
        Check("two of three: counted, not done", e.QuestStepIndex == 0 && e.QuestStepLine == "1 of 2: Open Ore Chest for Ore Chunk (3 of them) (2 of 3)", e.QuestStepLine);
        g.Pack[504] = 3;
        mark = g.Chat.Count;
        t = Run(e, t + 16, 1200);
        Check("three of three moves on", e.QuestStepIndex == 1 && SaidSince(g, mark, "You have 3 Ore Chunk."));
        e.ChatLine("Digger says, \"Mind the shaft.\"");
        Check("talk nearby isn't an answer", e.QuestStepIndex == 1 && e.Quest != null);
        e.ChatLine("Digger tells you, \"A fine haul. Take this pick.\"");
        Check("no answer on record: the NPC talking to you ends a talk step", e.Quest == null);
        g.Pack.Clear();
        g.PackThrows = true;
        e.Command("quest miner");
        t = Run(e, t + 16, 1500);
        Check("a pack that can't be read: the step waits, nothing breaks", e.QuestStepIndex == 0 && e.Quest != null);
        g.PackThrows = false;

        section = "quest: steps by hand";
        e = QuestEngine(out g, out d);
        t = Run(e, 0, 300);
        e.Command("quest next");
        e.Command("quest back");
        e.Command("quest steps");
        e.Command("quest again");
        e.Command("quest where");
        Check("no quest: every step command says so", Since(g, 0).Split(new string[] { "No quest picked." }, StringSplitOptions.None).Length == 6, Since(g, 0));
        e.Command("quest shrine");
        mark = g.Chat.Count;
        e.Command("quest back");
        Check("back at the first step", e.QuestStepIndex == 0 && SaidSince(g, mark, "That's the first step."));
        mark = g.Chat.Count;
        e.Command("quest next");
        Check("next moves on; a step with nowhere to go has no marker", e.QuestStepIndex == 1 && !e.HasTarget
            && SaidSince(g, mark, "Step 2 of 4: Be a Knight of the Radiant Blood. Nowhere to point the marker for this one. /wp quest next when it's done."));
        e.Command("quest next");
        Check("on to the boss, in the deep", e.QuestStepIndex == 2 && At(e.Target.Pos, ElderBear));
        mark = g.Chat.Count;
        e.Command("quest steps");
        Check("steps shows where you are", SaidSince(g, mark, "[WP] done 1. Go through Old Gate") && SaidSince(g, mark, "[WP] done 2. Be a Knight")
            && SaidSince(g, mark, "[WP] >> 3. Kill Elder Bear") && SaidSince(g, mark, "[WP] 4. Use Shrine") && SaidSince(g, mark, "Reward: 10,000 luminance."));
        mark = g.Chat.Count;
        e.Command("quest");
        Check("a bare /wp quest shows it too", SaidSince(g, mark, "[WP] >> 3. Kill Elder Bear"));
        e.ChatLine("You say, \"The Elder Bear falls\"");
        Check("words on record that anyone might say: not from you", e.QuestStepIndex == 2);
        e.ChatLine("You tell Bea, \"The Elder Bear falls\"");
        Check("nor told by you", e.QuestStepIndex == 2);
        e.ChatLine("You shout, \"The Elder Bear falls\"");
        Check("nor shouted by you", e.QuestStepIndex == 2);
        e.ChatLine("[WP] The Elder Bear falls");
        Check("nor in the plugin's own lines", e.QuestStepIndex == 2);
        e.ChatLine("The Elder Bear growls at you.");
        e.ChatLine("Elder Bear tells you, \"Grr.\"");
        Check("other lines about it aren't the one", e.QuestStepIndex == 2);
        e.ChatLine("The Elder Bear falls to the ground, dead.");
        Check("a line on record ends a kill step", e.QuestStepIndex == 3 && At(e.Target.Pos, Shrine));
        g.Me = Shrine.Offset(1, 0, 0);
        mark = g.Chat.Count;
        t = Run(e, t + 16, 300);
        Check("a use step nothing can tell is done: says how to move on", SaidSince(g, mark, "You're at Shrine. /wp quest next when that's done."));
        mark = g.Chat.Count;
        e.Command("quest back");
        Check("back to the boss", e.QuestStepIndex == 2 && SaidSince(g, mark, "Step 3 of 4: Kill Elder Bear."));
        e.Command("quest next");
        mark = g.Chat.Count;
        e.Command("quest next");
        Check("next on the last step ends it", e.Quest == null && SaidSince(g, mark, "That was the last step of Shrine: Blessing."));

        section = "quest: a portal step";
        e = QuestEngine(out g, out d);
        g.Portals.Add(new KeyValuePair<string, AcPos>("Old Gate", OldGate));
        t = Run(e, 0, 300);
        e.Command("quest shrine");
        Check("the marker is on the gate", At(e.Target.Pos, OldGate));
        t = Walk(e, g, t, West.Offset(0, 50, 0), HubDrop);
        Check("another portal isn't the step's", e.QuestStepIndex == 0);
        t = Jump(e, g, t, East.Offset(10, 0, 0));
        g.Me = OldGate.Offset(3, 0, 0);
        t = Run(e, t + 16, 300);
        e.PortalEnter();
        t = Run(e, t + 16, 100);
        e.PortalExit();
        t = Run(e, t + 16, 700);
        Check("into portal space and out where you were (a login, a refusal) isn't a trip", e.QuestStepIndex == 0);
        t = Walk(e, g, t, OldGate, Isle);
        Check("through the step's portal moves on", e.QuestStepIndex == 1);
        e.Command("quest back");
        g.Me = OldGate.Offset(40, 0, 0);
        t = Run(e, t + 16, 300);
        t = Jump(e, g, t, Isle);
        Check("a trip from 40 m off isn't through it", e.QuestStepIndex == 0);

        section = "quest: places";
        e = QuestEngine(out g, out d);
        g.Me = Isle;
        t = Run(e, 0, 300);
        e.Command("quest cave bear kill");
        e.Command("quest next");
        Check("from the island the far area is the near one", At(e.Target.Pos, BearsFar));
        mark = g.Chat.Count;
        e.Command("quest where");
        Check("where lists the places", SaidSince(g, mark, "Step 2 of 3, Kill 5 Cave Bear: 2 places. /wp quest where 2 picks the second.")
            && SaidSince(g, mark, "1. Cave Bear, " + BearsFar.MapText + ", about 90 spawn points around there")
            && SaidSince(g, mark, "2. Cave Bear, " + BearsNear.MapText + ", about 40 spawn points around there"));
        Check("and which one has the marker", Since(g, mark).IndexOf("<- the marker", StringComparison.Ordinal) > 0
            && Since(g, mark).IndexOf("<- the marker", StringComparison.Ordinal) < Since(g, mark).IndexOf("2. Cave Bear", StringComparison.Ordinal)
            && Since(g, mark).IndexOf("<- the marker", StringComparison.Ordinal) == Since(g, mark).LastIndexOf("<- the marker", StringComparison.Ordinal));
        mark = g.Chat.Count;
        e.Command("quest where 2");
        Check("where 2 picks the second", At(e.Target.Pos, BearsNear) && SaidSince(g, mark, "Your pick of 2 places"));
        g.Me = Isle.Offset(5, 0, 0);
        t = Run(e, t + 16, 600);
        Check("a pick by hand stays", At(e.Target.Pos, BearsNear));
        mark = g.Chat.Count;
        e.Command("quest where 3");
        Check("a place that isn't there", SaidSince(g, mark, "This step has 2 places.") && At(e.Target.Pos, BearsNear));
        e.Command("quest where x");
        e.Command("quest next");
        Check("the next step starts with the nearest again", e.QuestStepIndex == 2 && At(e.Target.Pos, Bea));
        mark = g.Chat.Count;
        e.Command("quest where");
        Check("one place", SaidSince(g, mark, "Go back to Bea: 1 place."));
        e.Command("quest stop");
        e.Command("quest two hunts");
        e.Command("quest where 2");
        Check("two steps with several places: the first, picked by hand", e.QuestStepIndex == 0 && At(e.Target.Pos, BearsNear));
        e.ChatLine("You have killed 2 Grizzlys! Your task is complete!");
        Check("the pick was for that step: the next one takes the nearest", e.QuestStepIndex == 1 && At(e.Target.Pos, BearsFar));
        e.Command("quest where 3");
        e.Command("quest back");
        Check("stepping back forgets a pick too", e.QuestStepIndex == 0 && At(e.Target.Pos, BearsFar));
        e.Command("quest stop");
        e.Command("quest nowhere man");
        Check("a step whose thing has no place on record: no marker, and it says so", e.Quest.Id == 8 && !e.HasTarget
            && SaidSince(g, mark, "Step 1 of 1: Talk to Nowhere Man. Nowhere to point the marker for this one."));
        mark = g.Chat.Count;
        e.Command("quest where");
        Check("where with no place", SaidSince(g, mark, "No place on record for this step: Talk to Nowhere Man."));
        e.ChatLine("Nowhere Man tells you, \"Hello.\"");
        Check("it still ticks off", e.Quest == null);
        // you're in a dungeon: a place in it beats any other
        g.Me = MineIn;
        t = Run(e, t + 16, 300);
        e.Command("quest miner");
        mark = g.Chat.Count;
        e.Command("quest where");
        Check("inside the dungeon the distance is known", SaidSince(g, mark, "1. Ore Chest, inside Mine, " + Geo.FormatDistance(Geo.Distance2D(MineIn, OreChest), false)));
        g.Me = HubDrop;
        t = Run(e, t + 16, 300);
        e.Command("quest bear fang for bea");
        Check("in another dungeon there's no telling: the first place on the list", At(e.Target.Pos, BearsFar));
        g.HavePlayer = false;
        e.Command("quest bear fang for bea");
        Check("position not known: the first place, nothing breaks", At(e.Target.Pos, BearsFar));
        g.HavePlayer = true;

        section = "quest: on hold";
        e = QuestEngine(out g, out d);
        t = Run(e, 0, 300);
        e.Command("quest cave bear kill");
        mark = g.Chat.Count;
        e.Command("Willa");
        Check("marking something else puts the quest on hold", e.Quest != null && !e.QuestFollowed && e.Target.Name == "Willa"
            && SaidSince(g, mark, "Your quest is on hold: Cave Bear kill task (Bea). /wp quest brings its marker back, /wp quest clear drops it."));
        Check("the hold is in the settings and the window", e.Settings.Quest == "Cave Bear kill task (Bea)|0|0" && e.QuestStepLine == "On hold. 1 of 3: Talk to Bea to start", e.QuestStepLine);
        mark = g.Chat.Count;
        e.Command("here");
        Check("said once, not at every mark", !SaidSince(g, mark, "on hold"));
        e.ChatLine("Bea tells you, \"So, you wish to hunt?\"");
        Check("on hold, chat doesn't move it", e.QuestStepIndex == 0);
        g.Pack[501] = 5;
        t = Run(e, t + 16, 1500);
        Check("on hold, the pack isn't looked at", g.PackLooks == 0);
        e.Command("quest stop");
        g.Pack.Clear();
        e.Command("quest bear fang for bea");
        t = Run(e, t + 16, 1200);
        e.Command("Willa");
        int looksHeld = g.PackLooks;
        g.Pack[501] = 1;
        t = Run(e, t + 16, 2500);
        Check("held on a step that waits for an item: the pack is left alone, the step stays", g.PackLooks == looksHeld && e.QuestStepIndex == 0 && e.Quest != null);
        e.SettingsDirty = false;
        e.Command("quest stop");
        Check("dropping a held quest is something to save", e.SettingsDirty && e.Settings.Quest == "");
        g.Pack.Clear();
        e.Command("quest cave bear kill");
        e.Command("Willa");
        mark = g.Chat.Count;
        e.Command("quest steps");
        Check("steps says it's on hold", SaidSince(g, mark, "(on hold: /wp quest brings the marker back, /wp quest clear drops it)"));
        mark = g.Chat.Count;
        e.Command("quest again");
        Check("again brings the marker back", e.QuestFollowed && At(e.Target.Pos, Bea) && SaidSince(g, mark, "Step 1 of 3: Talk to Bea to start."));
        mark = g.Chat.Count;
        e.Command("clear");
        Check("clear takes the marker and holds the quest", !e.HasTarget && e.Quest != null && !e.QuestFollowed
            && SaidSince(g, mark, "Cleared. Your quest is on hold: Cave Bear kill task (Bea). /wp clear again drops it, /wp quest brings its marker back."));
        Check("the main page says what Clear would drop next", e.TargetLine == "No waypoint"
            && e.DistanceLine == "Quest on hold (Clear drops it): Cave Bear kill task (Bea)", e.DistanceLine);
        mark = g.Chat.Count;
        e.Command("quest");
        Check("a bare /wp quest picks it up again", e.QuestFollowed && At(e.Target.Pos, Bea));
        Check("followed again: the main page is the marker's", e.TargetLine == "Bea" && !e.DistanceLine.Contains("hold"), e.TargetLine + " / " + e.DistanceLine);
        e.Command("Willa");
        mark = g.Chat.Count;
        e.Command("quest next");
        Check("next picks it up too, one step on", e.QuestFollowed && e.QuestStepIndex == 1);
        e.Command("Willa");
        e.Command("quest stop");
        Check("dropping a held quest leaves your own mark alone", e.Quest == null && e.HasTarget && e.Target.Name == "Willa");
        mark = g.Chat.Count;
        e.Command("clear");
        Check("clear with no quest says nothing about quests", !SaidSince(g, mark, "quest"));

        // 1.5.1: Clear didn't clear a quest that was on hold. The case: a quest picked, something else marked
        // (the quest went on hold), that cleared, and then Clear only said "Nothing was marked." while the quest
        // sat in the window. Now every Clear clears the next thing there is.
        section = "quest: clearing";
        e = QuestEngine(out g, out d);
        t = Run(e, 0, 300);
        e.Command("quest cave bear kill");
        e.Command("Willa");                     // your own mark: the quest waits
        mark = g.Chat.Count;
        e.Command("clear");
        Check("clear, your own mark up and a quest on hold: the mark goes, the quest is named", !e.HasTarget && e.Quest != null && !e.QuestFollowed
            && SaidSince(g, mark, "Cleared. Still on hold: Cave Bear kill task (Bea). /wp clear again drops it, /wp quest brings its marker back."), Since(g, mark));
        Check("held with nothing marked: the main page names it", e.DistanceLine == "Quest on hold (Clear drops it): Cave Bear kill task (Bea)", e.DistanceLine);
        e.SettingsDirty = false;
        int changed = 0;
        EventHandler onChange = delegate { changed++; };
        e.Changed += onChange;
        mark = g.Chat.Count;
        e.Command("clear");
        Check("clear again: the quest on hold is dropped", e.Quest == null && !e.HasTarget
            && SaidSince(g, mark, "Dropped the quest Cave Bear kill task (Bea).") && !SaidSince(g, mark, "Nothing was marked"), Since(g, mark));
        Check("and it is gone from the settings and both pages", e.Settings.Quest == "" && e.SettingsDirty && changed > 0
            && e.QuestLine == "No quest" && e.QuestStepLine == "" && e.TargetLine == "No waypoint" && e.DistanceLine == "", e.DistanceLine);
        e.Changed -= onChange;
        mark = g.Chat.Count;
        e.Command("clear");
        Check("a third clear has nothing left", SaidSince(g, mark, "Nothing was marked.") && g.Chat.Count == mark + 1);

        e.Command("quest cave bear kill");      // followed, marker on Bea
        mark = g.Chat.Count;
        e.Command("clear");
        e.Command("clear");
        Check("a quest you were following: two clears and it's gone", e.Quest == null && !e.HasTarget
            && SaidSince(g, mark, "Cleared. Your quest is on hold: Cave Bear kill task (Bea).") && SaidSince(g, mark, "Dropped the quest Cave Bear kill task (Bea)."), Since(g, mark));

        e.Command("quest nowhere man");         // a step with no place: nothing marked while it's followed
        Check("(a followed quest with no marker)", e.QuestFollowed && !e.HasTarget);
        mark = g.Chat.Count;
        e.Command("clear");
        Check("clear with only a quest and no marker: that quest goes", e.Quest == null && SaidSince(g, mark, "Dropped the quest Nowhere Man: 5 xp."), Since(g, mark));

        e.Command("quest cave bear kill");
        e.Command("Willa");
        mark = g.Chat.Count;
        e.Command("quest clear");
        Check("/wp quest clear drops the quest and leaves your mark", e.Quest == null && e.HasTarget && e.Target.Name == "Willa"
            && SaidSince(g, mark, "Dropped Cave Bear kill task (Bea)."), Since(g, mark));
        e.Command("clear");
        e.FindQuestsQuiet("bear");
        Check("(a list of quests found)", e.QuestResults.Count > 1 && e.Quest == null);
        e.Command("quest 1");
        int listed = e.QuestResults.Count;
        mark = g.Chat.Count;
        e.Command("quest clear");
        Check("the Quests page's Clear: the quest first, the list stays", e.Quest == null && e.QuestResults.Count == listed && SaidSince(g, mark, "Dropped "), Since(g, mark));
        changed = 0;
        e.Changed += onChange;
        mark = g.Chat.Count;
        e.Command("quest clear");
        Check("again, with no quest: the list is emptied", e.QuestResults.Count == 0 && changed > 0 && SaidSince(g, mark, "Quest list cleared."), Since(g, mark));
        e.Changed -= onChange;
        mark = g.Chat.Count;
        e.Command("quest clear");
        Check("and with nothing at all it says so", SaidSince(g, mark, "No quest picked.") && g.Chat.Count == mark + 1);
        e.Command("quest clear the cellar");
        Check("words after clear are a search, not a command", SaidSince(g, mark, "No quest matches \"clear the cellar\""), Since(g, mark));

        e.Command("quest cave bear kill");
        e.Command("Willa");
        e.Command("quest stop");
        Check("dropping a held quest by name of the command leaves the main page alone", e.TargetLine.StartsWith("Willa") && !e.DistanceLine.Contains("hold"), e.DistanceLine);
        e.Command("quest cave bear kill");
        e.Command("clear");
        e.Command("quest stop");
        Check("dropping a held quest with nothing marked takes its line off the main page", e.TargetLine == "No waypoint" && e.DistanceLine == "", e.DistanceLine);

        section = "quest: after a relog";
        e = QuestEngine(out g, out d);
        t = Run(e, 0, 300);
        e.Command("quest cave bear kill");
        e.Command("quest next");
        string[] saved = e.Settings.ToLines();
        FakeGame g2; FakeDrawer d2;
        Engine e2 = QuestEngine(out g2, out d2);
        e2.Settings.FromLines(saved);
        e2.Settings.Routes = false;
        g2.Me = Bea;
        mark = g2.Chat.Count;
        e2.RestoreTarget();
        Check("the quest and its step come back", e2.Quest != null && e2.Quest.Id == 3 && e2.QuestStepIndex == 1 && e2.QuestFollowed);
        Check("with one line", g2.Chat.Count == mark + 1 && SaidSince(g2, mark, "Step 2 of 3: Kill 5 Cave Bear."), Since(g2, mark));
        Check("the marker is on the step's nearest place from where you are now", At(e2.Target.Pos, BearsNear) && e2.Target.Title == "Kill 5 Cave Bear");
        e2.ChatLine("You have killed 5 Cave Bears! Your task is complete!");
        Check("and it goes on from there", e2.QuestStepIndex == 2);

        e.Command("Willa");
        saved = e.Settings.ToLines();
        e2 = QuestEngine(out g2, out d2);
        e2.Settings.FromLines(saved);
        mark = g2.Chat.Count;
        e2.RestoreTarget();
        Check("a held quest comes back held, your own mark with it", e2.Quest != null && !e2.QuestFollowed && e2.HasTarget && e2.Target.Name == "Willa"
            && SaidSince(g2, mark, "Quest on hold: Cave Bear kill task (Bea), step 2 of 3. /wp quest brings its marker back, /wp quest clear drops it."));

        // what 1.5 could leave in the settings: a quest on hold and nothing marked, which Clear couldn't reach
        e2 = QuestEngine(out g2, out d2);
        e2.Settings.Quest = "Cave Bear kill task (Bea)|0|0";
        mark = g2.Chat.Count;
        e2.RestoreTarget();
        Check("a quest left on hold with nothing marked: back on hold, and the main page names it", e2.Quest != null && !e2.QuestFollowed && !e2.HasTarget
            && e2.DistanceLine == "Quest on hold (Clear drops it): Cave Bear kill task (Bea)"
            && SaidSince(g2, mark, "Quest on hold: Cave Bear kill task (Bea), step 1 of 3."), e2.DistanceLine);
        e2.Command("clear");
        Check("one Clear drops it", e2.Quest == null && e2.Settings.Quest == "" && e2.DistanceLine == "");
        e2.Command("quest cave bear kill");
        e2.Command("clear");
        Check("(held again, nothing marked)", e2.Quest != null && e2.DistanceLine.StartsWith("Quest on hold"));
        e2.Settings.Reset();
        e2.RestoreTarget();
        Check("the next character doesn't see the last one's quest on the main page", e2.Quest == null && e2.TargetLine == "No waypoint" && e2.DistanceLine == "", e2.DistanceLine);

        e2 = QuestEngine(out g2, out d2);
        e2.Settings.Quest = "A quest that is gone|1|1";
        e2.RestoreTarget();
        Check("a quest the table no longer has is forgotten", e2.Quest == null && e2.Settings.Quest == "" && !e2.HasTarget);
        e2.Settings.Quest = "Cave Bear kill task (Bea)|7|1";
        e2.RestoreTarget();
        Check("a step past the end too", e2.Quest == null && e2.Settings.Quest == "");
        e2.Settings.Quest = "Cave Bear kill task (Bea)|x|1";
        e2.RestoreTarget();
        e2.Settings.Quest = "garbage";
        e2.RestoreTarget();
        Check("garbage is nothing", e2.Quest == null);
        // another character logs in on the same client
        e2.Command("quest honey");
        e2.Settings.Reset();
        e2.RestoreTarget();
        Check("the next character starts with no quest", e2.Quest == null && !e2.HasTarget && e2.QuestLine == "No quest");
        Settings rt = new Settings();
        rt.Quest = "Name | with bars|2|0";
        Settings back = new Settings();
        back.FromLines(rt.ToLines());
        Check("the settings keep the quest line", back.Quest == "Name | with bars|2|0");
        e2.Command("quest odd name");
        e2.Command("quest next");
        Check("a bar in a name can't break the saved line", e2.Quest != null && e2.Quest.Id == 11 && e2.Settings.Quest == "Odd / Name|1|1", e2.Settings.Quest);
        e2.RestoreTarget();
        Check("and such a quest still comes back", e2.Quest != null && e2.Quest.Id == 11 && e2.QuestStepIndex == 1);
        e2.Command("quest stop");

        section = "quest: the table, lazily";
        g = new FakeGame();
        d = new FakeDrawer();
        e = new Engine(g, d);
        e.SetTable(MiniWorld(null));
        int loads = 0;
        e.SetQuestLoader(delegate { loads++; return MiniQuests(); });
        t = Run(e, 0, 500);
        e.Command("status");
        Check("not read until asked for", loads == 0 && SaidSince(g, 0, "Quests: none picked; the quest table is read when you first ask for a quest."));
        e.Command("quest honey");
        e.Command("quest cave bear kill");
        Check("read once", loads == 1 && e.Quest != null);
        mark = g.Chat.Count;
        e.Command("status");
        Check("status says the quest and what it waits for", SaidSince(g, mark,
            "Quest: Cave Bear kill task (Bea), step 1 of 3 (Talk to Bea to start); waiting for \"So, you wish to hunt\" in chat. 11 quests on record (mini quests 1 | test stamp)."));
        e.Command("quest next");
        e.ChatLine("You have killed 1 Cave Bears! You must kill 5 to complete your task.");
        e.Command("Willa");
        mark = g.Chat.Count;
        e.Command("status");
        Check("status: the count, on hold", SaidSince(g, mark, "step 2 of 3 (Kill 5 Cave Bear (1 of 5)), on hold."));
        e.Command("quest stop");
        e.Command("quest bear fang for bea");
        mark = g.Chat.Count;
        e.Command("status");
        Check("status: waiting for the pack", SaidSince(g, mark, "; waiting for the item in your pack."));

        e = new Engine(g, d);
        e.SetTable(MiniWorld(null));
        loads = 0;
        e.SetQuestLoader(delegate { loads++; throw new InvalidDataException("bad gzip"); });
        mark = g.Chat.Count;
        e.Command("quest honey");
        e.Command("quest honey");
        Check("a table that won't load: says so, tries once", loads == 1 && SaidSince(g, mark, "The quest table didn't load (InvalidDataException: bad gzip)."));
        mark = g.Chat.Count;
        e.Command("status");
        Check("status says it too", SaidSince(g, mark, "Quests: none picked; the quest table didn't load (InvalidDataException: bad gzip)."));
        e.Settings.Quest = "Honey|0|1";
        e.RestoreTarget();
        e.Click("Q1");
        e.FindQuestsQuiet("honey");
        Check("and nothing else breaks", e.Quest == null && e.QuestResults.Count == 0);
        e = new Engine(g, d);
        e.SetTable(MiniWorld(null));
        mark = g.Chat.Count;
        e.Command("quest honey");
        Check("no loader at all", SaidSince(g, mark, "The quest table didn't load."));
        e.SetQuestLoader(delegate { return null; });
        mark = g.Chat.Count;
        e.Command("quest honey");
        Check("a loader that comes back with nothing", SaidSince(g, mark, "The quest table didn't load (the quest table is not in the DLL)."));

        section = "quest: the window";
        e = QuestEngine(out g, out d);
        int changes = 0;
        e.Changed += delegate { changes++; };
        mark = g.Chat.Count;
        e.FindQuestsQuiet("bear");
        Check("the window's search fills the list and says nothing", e.QuestResults.Count == 6 && g.Chat.Count == mark && changes > 0, e.QuestResults.Count.ToString());
        Check("the rows", e.QuestRowName(e.QuestResults[0]) == "Bear Fang for Bea" && e.QuestRowInfo(e.QuestResults[0]) == "2 steps"
            && e.QuestRowInfo(e.QuestResults[2]) == "L20+, 3 steps", e.QuestRowInfo(e.QuestResults[2]));
        e.FindQuestsQuiet("honey");
        Check("row info: one step", e.QuestRowInfo(e.QuestResults[0]) == "1 step");
        e.FindQuestsQuiet("miner");
        Check("row info: a level cap", e.QuestRowInfo(e.QuestResults[0]) == "L1-40, 2 steps");
        e.StartQuestResult(0);
        Check("a click on a row starts it", e.Quest != null && e.Quest.Id == 4);
        e.StartQuestResult(5);
        e.StartQuestResult(-1);
        Check("a click past the rows is nothing", e.Quest.Id == 4);
        e.FindQuestsQuiet("");
        Check("an empty search empties the list", e.QuestResults.Count == 0);
        e.Command("quest cave bear kill");
        e.Command("quest next");
        changes = 0;
        e.ChatLine("You have killed 1 Cave Bears! You must kill 5 to complete your task.");
        Check("the window hears of a new count", changes > 0 && e.QuestStepLine == "2 of 3: Kill 5 Cave Bear (1 of 5)");
        changes = 0;
        e.ChatLine("You have killed 1 Cave Bears! You must kill 5 to complete your task.");
        Check("and isn't told what it knows already", changes == 0);

        section = "quest: words";
        Check("repeat: once", Engine.RepeatText(-1) == "Once per character.");
        Check("repeat: any time", Engine.RepeatText(0) == "");
        Check("repeat: minutes", Engine.RepeatText(600) == "Again after 10 minutes." && Engine.RepeatText(90) == "Again after 2 minutes." && Engine.RepeatText(5399) == "Again after 90 minutes.");
        // 1.8: 1.5 to 1.7.1 said "Again after 1 minutes." of anything under a minute and a half (two quests of the table)
        Check("repeat: a minute, in words", Engine.RepeatText(60) == "Again after a minute." && Engine.RepeatText(89) == "Again after a minute." && Engine.RepeatText(45) == "Again after a minute.");
        Check("repeat: less than that", Engine.RepeatText(44) == "Again after a few seconds." && Engine.RepeatText(5) == "Again after a few seconds." && Engine.RepeatText(1) == "Again after a few seconds.");
        Check("repeat: hours", Engine.RepeatText(72000) == "Again after 20 hours." && Engine.RepeatText(5400) == "Again after 2 hours.");
        Check("repeat: days", Engine.RepeatText(2592000) == "Again after 30 days." && Engine.RepeatText(172800) == "Again after 2 days.");
        e = QuestEngine(out g, out d);
        mark = g.Chat.Count;
        e.Command("help");
        Check("help has a line about quests", SaidSince(g, mark, "/wp quest <text> finds a quest and walks you through it"));
        mark = g.Chat.Count;
        e.Command("quest help");
        Check("quest help", SaidSince(g, mark, "/wp quest next | back | steps | where | clear."));
        mark = g.Chat.Count;
        e.Command("quests");
        Check("quests is quest", SaidSince(g, mark, "/wp quest <text>: finds a quest"));
        mark = g.Chat.Count;
        e.Command("quest find");
        Check("find with nothing", SaidSince(g, mark, "Find which quest?"));
    }

    /// <summary>1.7.1: a thing with a timer of its own is a quest of one step. A chest with no item to wait for.</summary>
    static void QuestChestTests()
    {
        section = "quest: a chest with a timer of its own";
        StringBuilder b = new StringBuilder("# chest quests 3 | test stamp\n");
        b.Append("F\tchestquestlockedmidtest\ts\t2:1\n");
        b.Append("O\t1\tRuned Chest\n").Append(Spot(Bea, true, 1));
        b.Append("O\t2\tOre Chest\n").Append(Spot(Digger, true, 1));
        b.Append("Q\t1\tOre Chunk from Ore Chest\to\t0\t0\t72000\tOre Chunk\t\n");
        b.Append("S\tC\t1\t504\tOre Chunk\tOpen Ore Chest for Ore Chunk\t\t2\n");
        b.Append("Q\t2\tRuned Chest (Locked Mid Test)\to\t0\t0\t72000\t\topened a chestquestlockedmid.\n");
        b.Append("S\tC\t0\t0\t\tOpen Runed Chest\t\t1\n");
        FakeGame g; FakeDrawer d;
        Engine e = RouteEngine(MiniWorld(null), out g, out d);
        QuestTable table = QuestTable.Parse(new StringReader(b.ToString()));
        e.SetQuests(table);
        e.Settings.Routes = false;
        g.Me = East;
        int t = Run(e, 0, 300);
        int mark = g.Chat.Count;
        e.Command("quest runed chest");
        Check("found by the thing's name, said with its wait and no reward", e.Quest != null && e.Quest.Name == "Runed Chest (Locked Mid Test)" && e.Quest.Reward == ""
            && SaidSince(g, mark, "[WP] Quest: Runed Chest (Locked Mid Test). Again after 20 hours.") && !SaidSince(g, mark, "Reward:"), Since(g, mark));
        Check("its one step is the chest", e.QuestStepIndex == 0 && e.Quest.Steps.Length == 1 && SaidSince(g, mark, "Step 1 of 1: Open Runed Chest.") && At(e.Target.Pos, Bea));
        g.Me = Bea.Offset(1, 0, 0);
        mark = g.Chat.Count;
        t = Run(e, t + 16, 300);
        Check("at the chest: nothing will tell that it was opened, so it says how to move on", SaidSince(g, mark, "You're at Runed Chest. /wp quest next when that's done."), Since(g, mark));
        mark = g.Chat.Count;
        e.Command("quest next");
        Check("next ends it", e.Quest == null && SaidSince(g, mark, "That was the last step of Runed Chest (Locked Mid Test)."), Since(g, mark));
        mark = g.Chat.Count;
        e.Command("quest locked mid");
        Check("the flag's own words find it too", e.Quest != null && e.Quest.Name == "Runed Chest (Locked Mid Test)", Since(g, mark));
        // a chest opened for an item: the item in the pack tells, so no hint
        e.Command("quest ore chunk");
        g.Me = Digger.Offset(1, 0, 0);
        mark = g.Chat.Count;
        t = Run(e, t + 16, 300);
        Check("a chest opened for an item: the pack will tell, no hint", e.Quest != null && e.Quest.Name == "Ore Chunk from Ore Chest" && SaidSince(g, mark, "You're at Ore Chest.")
            && !SaidSince(g, mark, "quest next when"), Since(g, mark));
        g.Pack[504] = 1;
        t = Run(e, t + 16, 1200);
        Check("...and does: the quest is done when the item is there", e.Quest == null, e.Quest == null ? "" : e.QuestStepLine);
    }

    /// <summary>Does the frame's arrow aim at this spot? (The arrow aims at the real spot, however the marker is pulled in.)</summary>
    static bool AimedAt(MarkerFrame f, AcPos p)
    {
        return f != null && Math.Abs(f.PointerLat - p.NS) < 1e-4 && Math.Abs(f.PointerLng - p.EW) < 1e-4;
    }

    /// <summary>Runs the engine until the game has been asked for its monsters so many more times.</summary>
    static int RunLooks(Engine e, FakeGame g, int t, int more)
    {
        int until = g.CreatureLooks + more;
        for (int i = 0; i < 2000 && g.CreatureLooks < until; i++) t = Run(e, t + 16, 16);
        return t;
    }

    // ============================================================================================
    // 1.10: a step that nothing in chat or in your pack ticks off (a monster with no words on record, a thing to use,
    // a chest opened for whatever is in it) with a portal as the step after it: going through that portal says that
    // both are done. Kill the idol, and where it stood a rift opens.
    static readonly AcPos Idol = East.Offset(40, 20, 0), Rift = Idol.Offset(0, 5, 0), FarRift = East.Offset(-150, 60, 0);
    static readonly AcPos PairLever = East.Offset(-40, -30, 0), Hatch = PairLever.Offset(6, 0, 0), DeepRift = Inside(0x0102, 55, 30, 0);

    static string PairQuestText()
    {
        StringBuilder b = new StringBuilder("# pair quests | test stamp\n");
        b.Append("O\t1\tStone Idol\n").Append(Spot(Idol, true, 1));
        b.Append("O\t2\tRift\n").Append(Spot(Rift, true, 1));
        b.Append("O\t3\tLever\n").Append(Spot(PairLever, true, 1));
        b.Append("O\t4\tHatch\n").Append(Spot(Hatch, true, 1));
        b.Append("O\t5\tBea\n").Append(Spot(Bea, true, 1));
        b.Append("O\t6\tFar Rift\n").Append(Spot(FarRift, true, 1)).Append(Spot(Rift, true, 1));      // a portal in two places
        b.Append("O\t7\tDeep Rift\n").Append(Spot(DeepRift, true, 1));
        b.Append("O\t8\tLost Rift\n");                                                                // a portal with no place on record
        b.Append("O\t9\tAway Rift\n").Append(Spot(FarRift, true, 1));

        b.Append("Q\t1\tIdol\to\t0\t0\t0\t1 xp\t\n");
        b.Append("S\tD\t0\t0\t\tKill Stone Idol\t\t1\n");
        b.Append("S\tE\t0\t0\t\tGo through Rift\t\t2\n");
        b.Append("S\tT\t0\t0\t\tTalk to Bea\t\t5\n");

        b.Append("Q\t2\tLever\to\t0\t0\t0\t2 xp\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Bea\t\t5\n");
        b.Append("S\tU\t0\t0\t\tUse Lever\t\t3\n");
        b.Append("S\tE\t0\t0\t\tGo through Hatch\t\t4\n");

        b.Append("Q\t3\tChest\to\t0\t0\t0\t3 xp\t\n");
        b.Append("S\tC\t0\t0\t\tOpen Old Chest\t\t3\n");
        b.Append("S\tE\t0\t0\t\tGo through Hatch\t\t4\n");

        // steps with a sign of their own: the portal after them ticks nothing off but itself
        b.Append("Q\t4\tLoud\to\t0\t0\t0\t4 xp\t\n");
        b.Append("S\tD\t0\t0\t\tKill Stone Idol\tThe idol crumbles\t1\n");
        b.Append("S\tE\t0\t0\t\tGo through Rift\t\t2\n");

        b.Append("Q\t5\tTalker\to\t0\t0\t0\t5 xp\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Stone Idol\t\t1\n");
        b.Append("S\tE\t0\t0\t\tGo through Rift\t\t2\n");

        b.Append("Q\t6\tGem\to\t0\t0\t0\t6 xp\t\n");
        b.Append("S\tC\t1\t777\tGem\tOpen Old Chest for Gem\t\t3\n");
        b.Append("S\tE\t0\t0\t\tGo through Hatch\t\t4\n");

        // the step after is no portal; there is no step after
        b.Append("Q\t7\tTwice\to\t0\t0\t0\t7 xp\t\n");
        b.Append("S\tD\t0\t0\t\tKill Stone Idol\t\t1\n");
        b.Append("S\tD\t0\t0\t\tKill Stone Idol again\t\t1\n");
        b.Append("S\tE\t0\t0\t\tGo through Rift\t\t2\n");

        b.Append("Q\t8\tLast\to\t0\t0\t0\t8 xp\t\n");
        b.Append("S\tE\t0\t0\t\tGo through Hatch\t\t4\n");
        b.Append("S\tD\t0\t0\t\tKill Stone Idol\t\t1\n");

        // the portal after: in two places, away from the monster, inside a dungeon, with no place on record
        b.Append("Q\t9\tFar\to\t0\t0\t0\t9 xp\t\n");
        b.Append("S\tD\t0\t0\t\tKill Stone Idol\t\t1\n");
        b.Append("S\tE\t0\t0\t\tGo through Far Rift\t\t6\n");
        b.Append("S\tT\t0\t0\t\tTalk to Bea\t\t5\n");

        b.Append("Q\t10\tDeep\to\t0\t0\t0\t10 xp\t\n");
        b.Append("S\tD\t0\t0\t\tKill Stone Idol\t\t1\n");
        b.Append("S\tE\t0\t0\t\tGo through Deep Rift\t\t7\n");

        b.Append("Q\t11\tLost\to\t0\t0\t0\t11 xp\t\n");
        b.Append("S\tD\t0\t0\t\tKill Stone Idol\t\t1\n");
        b.Append("S\tE\t0\t0\t\tGo through Lost Rift\t\t8\n");

        b.Append("Q\t12\tAway\to\t0\t0\t0\t12 xp\t\n");
        b.Append("S\tD\t0\t0\t\tKill Stone Idol\t\t1\n");
        b.Append("S\tE\t0\t0\t\tGo through Away Rift\t\t9\n");
        return b.ToString();
    }

    /// <summary>A fresh engine on the small world with one of the pair quests started, you standing in Eastwick.</summary>
    static Engine PairEngine(string quest, out FakeGame g, out FakeDrawer d, out int t)
    {
        Engine e = RouteEngine(MiniWorld(null), out g, out d);
        QuestTable table = QuestTable.Parse(new StringReader(PairQuestText()));
        e.SetQuests(table);
        e.Settings.Routes = false;
        g.Me = East;
        t = Run(e, 0, 300);
        e.StartQuest(table.ByName(quest));
        t = Run(e, t + 16, 300);
        return e;
    }

    static void QuestPortalAfterTests()
    {
        section = "quest: the portal after a step with no sign (1.10)";
        FakeGame g; FakeDrawer d; int t, mark;
        Engine e = PairEngine("Idol", out g, out d, out t);
        Check("(a monster to kill, a portal after it, a talk after that)", e.Quest != null && e.Quest.Steps.Length == 3 && e.QuestStepIndex == 0 && At(e.Target.Pos, Idol));
        mark = g.Chat.Count;
        g.Me = Idol.Offset(1, 0, 0);
        t = Run(e, t + 16, 300);
        Check("at the monster: by hand, or by the portal after it", SaidSince(g, mark, "[WP] You're at Stone Idol. /wp quest next when that's done, or just go on through the next step's portal. | "),
              Since(g, mark));
        mark = g.Chat.Count;
        t = Walk(e, g, t, Rift, Isle);
        Check("through the portal of the step after: both are done, and it says so", e.Quest != null && e.QuestStepIndex == 2 && At(e.Target.Pos, Bea)
            && SaidSince(g, mark, "[WP] Through the portal: steps 1 and 2 are done. | [WP] Step 3 of 3: Talk to Bea."), Since(g, mark));
        Check("...and where you are in it is kept", e.Settings.Quest == "Idol|2|1", e.Settings.Quest);

        e = PairEngine("Idol", out g, out d, out t);
        g.Me = Rift.Offset(0, 14, 0);
        t = Run(e, t + 16, 300);
        t = Jump(e, g, t, Isle);
        Check("14 m from that portal is at it", e.QuestStepIndex == 2);
        e = PairEngine("Idol", out g, out d, out t);
        g.Me = Rift.Offset(0, 16, 0);
        t = Run(e, t + 16, 300);
        t = Jump(e, g, t, Isle);
        Check("16 m from it is not", e.QuestStepIndex == 0 && e.Quest != null);
        e = PairEngine("Idol", out g, out d, out t);
        g.Me = Rift.Offset(0.5, 0, 0);
        t = Run(e, t + 16, 300);
        e.PortalEnter();
        t = Run(e, t + 16, 100);
        e.PortalExit();
        t = Run(e, t + 16, 700);
        Check("into portal space and out where you were is no trip", e.QuestStepIndex == 0 && e.Quest != null);
        g.Me = Rift.Offset(0, 40, 0);
        t = Run(e, t + 16, 300);
        t = Jump(e, g, t, Isle);
        Check("...and a trip from somewhere else after it is not that one", e.QuestStepIndex == 0 && e.Quest != null);

        e = PairEngine("Lever", out g, out d, out t);
        mark = g.Chat.Count;
        t = Walk(e, g, t, Hatch, Isle);
        Check("a talk step has a sign of its own, and no portal after it: nothing", e.QuestStepIndex == 0 && g.Chat.Count == mark, Since(g, mark));
        e.Command("quest next");
        g.Me = PairLever.Offset(1, 0, 0);
        mark = g.Chat.Count;
        t = Run(e, t + 16, 300);
        Check("a thing to use, a portal after it: the same hint", SaidSince(g, mark, "[WP] You're at Lever. /wp quest next when that's done, or just go on through the next step's portal. | "), Since(g, mark));
        mark = g.Chat.Count;
        t = Walk(e, g, t, Hatch, Isle);
        Check("...and the portal ends the quest, counting the steps as the list does", e.Quest == null
            && SaidSince(g, mark, "[WP] Through the portal: steps 2 and 3 are done. That was the last step of Lever. | "), Since(g, mark));

        e = PairEngine("Chest", out g, out d, out t);
        t = Walk(e, g, t, Hatch, Isle);
        Check("a chest opened for whatever is in it: the portal after it ticks it off too", e.Quest == null);
        e = PairEngine("Gem", out g, out d, out t);
        t = Walk(e, g, t, Hatch, Isle);
        Check("a chest opened for an item waits for the item", e.QuestStepIndex == 0 && e.Quest != null);
        e = PairEngine("Talker", out g, out d, out t);
        t = Walk(e, g, t, Rift, Isle);
        Check("a talk step waits for the talk", e.QuestStepIndex == 0 && e.Quest != null);

        e = PairEngine("Loud", out g, out d, out t);
        g.Me = Idol.Offset(1, 0, 0);
        mark = g.Chat.Count;
        t = Run(e, t + 16, 300);
        Check("a kill with words on record: no hint, the words will say", SaidSince(g, mark, "[WP] You're at Stone Idol. | "), Since(g, mark));
        t = Walk(e, g, t, Rift, Isle);
        Check("...and the portal after it ticks nothing off", e.QuestStepIndex == 0 && e.Quest != null);
        e.ChatLine("The idol crumbles to dust.");
        Check("...the words do", e.QuestStepIndex == 1);
        mark = g.Chat.Count;
        t = Walk(e, g, t, Rift, Isle);
        Check("a portal step by itself: done, with nothing said about two steps", e.Quest == null && SaidSince(g, mark, "[WP] That was the last step of Loud. | ")
            && !SaidSince(g, mark, "Through the portal"), Since(g, mark));

        e = PairEngine("Twice", out g, out d, out t);
        g.Me = Idol.Offset(1, 0, 0);
        mark = g.Chat.Count;
        t = Run(e, t + 16, 300);
        Check("the step after is no portal: the plain hint", SaidSince(g, mark, "[WP] You're at Stone Idol. /wp quest next when that's done. | "), Since(g, mark));
        t = Walk(e, g, t, Rift, Isle);
        Check("...and a portal two steps on is not the step after", e.QuestStepIndex == 0 && e.Quest != null);
        e.Command("quest next");
        mark = g.Chat.Count;
        t = Walk(e, g, t, Rift, Isle);
        Check("...one step on it is", e.Quest == null && SaidSince(g, mark, "[WP] Through the portal: steps 2 and 3 are done. That was the last step of Twice. | "), Since(g, mark));

        e = PairEngine("Last", out g, out d, out t);
        e.Command("quest next");
        g.Me = Idol.Offset(1, 0, 0);
        mark = g.Chat.Count;
        t = Run(e, t + 16, 300);
        Check("the last step has no step after it: the plain hint", e.QuestStepIndex == 1 && SaidSince(g, mark, "[WP] You're at Stone Idol. /wp quest next when that's done. | "), Since(g, mark));
        t = Walk(e, g, t, Hatch, Isle);
        Check("...and the portal of the step before it ticks nothing off", e.QuestStepIndex == 1 && e.Quest != null);

        e = PairEngine("Far", out g, out d, out t);
        t = Walk(e, g, t, FarRift, Isle);
        Check("a portal with two places, far from the monster: the far one counts", e.QuestStepIndex == 2);
        e = PairEngine("Far", out g, out d, out t);
        t = Walk(e, g, t, Rift, Isle);
        Check("...and so does the other", e.QuestStepIndex == 2);
        e = PairEngine("Away", out g, out d, out t);
        g.Me = Idol.Offset(0.5, 0, 0);
        t = Run(e, t + 16, 300);
        t = Jump(e, g, t, Isle);
        Check("a trip from where the monster stands is not through a portal that stands elsewhere", e.QuestStepIndex == 0 && e.Quest != null);

        e = PairEngine("Deep", out g, out d, out t);
        g.Me = Land(0x01, 0x02, 55, 30);                 // the same spot on the map as the portal inside the mine, out in the open
        t = Run(e, t + 16, 300);
        t = Jump(e, g, t, Isle);
        Check("a portal inside a dungeon is not the spot above it", e.QuestStepIndex == 0 && e.Quest != null);
        t = Walk(e, g, t, DeepRift, Isle);
        Check("...inside, at it, it is", e.Quest == null);
        e = PairEngine("Lost", out g, out d, out t);
        t = Walk(e, g, t, Rift, Isle);
        Check("a portal with no place on record: nothing to go by, nothing breaks", e.QuestStepIndex == 0 && e.Quest != null);
        e.Command("quest next");
        t = Jump(e, g, t, East);
        Check("...nor when that portal is the step you're at", e.QuestStepIndex == 1 && e.Quest != null && !e.HasTarget);

        // what happens between going in and coming out
        e = PairEngine("Idol", out g, out d, out t);
        g.Me = Rift.Offset(0.5, 0, 0);
        t = Run(e, t + 16, 300);
        e.PortalEnter();
        e.Command("quest next");
        t = Run(e, t + 16, 100);
        g.Me = Isle;
        e.PortalExit();
        t = Run(e, t + 16, 700);
        Check("stepped on by hand while in portal space: one step on, not three", e.Quest != null && e.QuestStepIndex == 1);
        e = PairEngine("Idol", out g, out d, out t);
        g.Me = Rift.Offset(0.5, 0, 0);
        t = Run(e, t + 16, 300);
        e.PortalEnter();
        e.Command("Willa");
        t = Run(e, t + 16, 100);
        g.Me = Isle;
        e.PortalExit();
        t = Run(e, t + 16, 700);
        Check("put on hold while in portal space: it waits where it was", e.Quest != null && !e.QuestFollowed && e.QuestStepIndex == 0);
        e = PairEngine("Idol", out g, out d, out t);
        g.Me = Rift.Offset(0.5, 0, 0);
        t = Run(e, t + 16, 300);
        e.PortalEnter();
        e.Command("quest stop");
        t = Run(e, t + 16, 100);
        g.Me = Isle;
        e.PortalExit();
        t = Run(e, t + 16, 700);
        Check("dropped while in portal space: nothing breaks", e.Quest == null && e.Settings.Quest == "");
    }

    // ============================================================================================
    // 1.12: what a level takes and the level a quest is for; the color of a quest's "!"; and the icons over the
    // NPCs around you: the ! where there is a quest you can take now, the ? where something you have is waited for.

    static readonly AcPos NpcWilla = Bea.Offset(40, 0, 0), NpcGil = Bea.Offset(0, 30, 0);

    static string NpcQuestText()
    {
        StringBuilder b = new StringBuilder("# npc quests | test stamp\n");
        b.Append("F\tbluemember\tn\t3\n");
        b.Append("F\ttwinakillcount\tk\t11:2\n");
        b.Append("F\ttwinbkillcount\tk\t11:4\n");
        b.Append("F\tfangwait\tt\t2\n");
        b.Append("F\toncedone\tt\t4\n");
        b.Append("F\ttaskkillcount\tk\t1:2\n");
        b.Append("F\ttaskwait\tt\t1\n");
        b.Append("O\t1\tBea\n").Append(Spot(Bea, true, 1));
        b.Append("O\t2\tWilla\n").Append(Spot(NpcWilla, true, 1));
        b.Append("O\t3\tCave Bear\n").Append(Spot(BearsNear, false, 40));
        b.Append("O\t4\tGil\n").Append(Spot(NpcGil, true, 1));
        b.Append("O\t6\tHermit\n").Append(Spot(ElderBear.Offset(4, 0, 0), true, 1));
        b.Append("O\t5\tGuard\n");
        for (int i = 0; i < 30; i++) b.Append(Spot(Bea.Offset(-60 + 4 * i, -40, 0), true, 1));
        // a kill task: a quarter of a level up to 45
        b.Append("Q\t1\tBear task (Bea)\tk\t0\t0\t72000\t25% of a level in xp (at most 903,479); a title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Bea to start\t\t1\n");
        b.Append("S\tK\t5\t0\t\tKill 5 Cave Bear\t\t3\n");
        b.Append("S\tT\t0\t0\t\tGo back to Bea\t\t1\n");
        // money is no errand
        b.Append("Q\t8\tTrade Note (250,000) for Gil\tg\t0\t0\t0\tGil's Gem\t\n");
        b.Append("S\tG\t1\t20630\tTrade Note (250,000)\tGive Trade Note (250,000) to Gil\t\t4\n");
        b.Append("Q\t9\tPyreal for Gil\tg\t0\t0\t0\tGil's Gem\t\n");
        b.Append("S\tG\t500\t273\tPyreal\tGive 500 Pyreal to Gil\t\t4\n");
        // an item to hand in
        b.Append("Q\t2\tBear Fang for Willa\tg\t0\t0\t3600\t1,000 xp\t\n");
        b.Append("S\tL\t1\t601\tBear Fang\tLoot Bear Fang from Cave Bear\t\t3\n");
        b.Append("S\tG\t2\t601\tBear Fang\tGive 2 Bear Fang to Willa\t\t2\n");
        // for members of a guild
        b.Append("Q\t3\tGil: a blue ribbon\tt\t0\t0\t0\t5,000 xp\t\n");
        b.Append("S\tN\t0\t0\t\tBe a member of the blue guild\t\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Gil\t\t4\n");
        // once, from level 100
        b.Append("Q\t4\tWilla: a title\tt\t100\t0\t-1\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Willa\t\t2\n");
        // from level 200, and up to level 50
        b.Append("Q\t5\tGil: a key\tt\t200\t0\t0\tGil's Key\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Gil\t\t4\n");
        b.Append("Q\t6\tGil: a lesson\tt\t0\t50\t0\tLesson\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Gil\t\t4\n");
        // somebody in a dungeon
        b.Append("Q\t10\tHermit: a title\tt\t0\t0\t0\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Hermit\t\t6\n");
        // two kill steps, each with its own counter and its own NPC to go back to
        b.Append("Q\t11\tTwin hunt\tk\t0\t0\t0\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Hermit to start\t\t6\n");
        b.Append("S\tK\t3\t0\t\tKill 3 Cave Bear\t\t3\n");
        b.Append("S\tT\t0\t0\t\tGo back to Gil\t\t4\n");
        b.Append("S\tK\t3\t0\t\tKill 3 Cave Bear\t\t3\n");
        b.Append("S\tT\t0\t0\t\tGo back to Willa\t\t2\n");
        // a second thing Willa takes
        b.Append("Q\t12\tRope for Willa\tg\t0\t0\t0\ta title\t\n");
        b.Append("S\tG\t1\t602\tRope\tGive Rope to Willa\t\t2\n");
        // and a third, for next to nothing
        b.Append("Q\t15\tTwine for Willa\tg\t0\t0\t0\t10 xp\t\n");
        b.Append("S\tG\t1\t603\tTwine\tGive Twine to Willa\t\t2\n");
        // a second quest of Gil's for low levels, worth next to nothing
        b.Append("Q\t13\tGil: a penny\tt\t0\t46\t0\t100 xp\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Gil\t\t4\n");
        // a hand-in with no item on record
        b.Append("Q\t14\tGil: show yourself\tg\t0\t0\t0\ta title\t\n");
        b.Append("S\tG\t0\t0\t\tShow yourself to Gil\t\t4\n");
        // every guard has the same small errand
        b.Append("Q\t7\tGuard: a salute\tt\t0\t0\t0\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Guard\t\t5\n");
        return b.ToString();
    }

    /// <summary>The icons over NPCs in a frame, place by place up to the last one that is taken ("-" = empty).</summary>
    static string NpcKeysOf(MarkerFrame f)
    {
        if (f == null) return "none";
        int last = -1;
        for (int i = 0; i < MarkerFrame.MaxNpcs; i++) if (!string.IsNullOrEmpty(f.NpcKeys[i])) last = i;
        List<string> l = new List<string>();
        for (int i = 0; i <= last; i++) l.Add(string.IsNullOrEmpty(f.NpcKeys[i]) ? "-" : f.NpcKeys[i]);
        return string.Join(",", l.ToArray());
    }

    /// <summary>The icons over NPCs in a frame whatever their places: sorted, the empty places left out.</summary>
    static string NpcSet(MarkerFrame f)
    {
        if (f == null) return "none";
        List<string> l = new List<string>();
        for (int i = 0; i < MarkerFrame.MaxNpcs; i++) if (!string.IsNullOrEmpty(f.NpcKeys[i])) l.Add(f.NpcKeys[i]);
        l.Sort(StringComparer.Ordinal);
        return string.Join(",", l.ToArray());
    }

    /// <summary>The place an NPC has among the icons: -1 = none.</summary>
    static int PlaceOf(Engine e, int id)
    {
        for (int i = 0; i < e.NpcMarks.Length; i++) if (e.NpcMarks[i].Id == id) return i;
        return -1;
    }

    /// <summary>The icon a frame has over the NPC at this spot: "" = none.</summary>
    static string NpcAt(MarkerFrame f, AcPos p)
    {
        if (f == null) return "";
        for (int i = 0; i < MarkerFrame.MaxNpcs; i++)
            if (!string.IsNullOrEmpty(f.NpcKeys[i]) && Math.Abs(f.Npcs[i].Lat - p.NS) < 1e-4 && Math.Abs(f.Npcs[i].Lng - p.EW) < 1e-4) return f.NpcKeys[i];
        return "";
    }

    static void LevelTests()
    {
        section = "what a level takes (1.12)";
        Near("level 1 has nothing behind it", LevelMath.TotalXp(1), 0, 1e-6);
        Near("level 127: 4,452,737,184 in all", LevelMath.TotalXp(127), 4452737184.0, 0.5);
        Check("level 275: 191,226,310,247 in all (the number the server's code has for the top level)", Math.Floor(LevelMath.TotalXp(275)) == 191226310247.0,
            LevelMath.TotalXp(275).ToString("0.00", CultureInfo.InvariantCulture));
        Near("level 126 to 127 takes 166,128,087", LevelMath.Cost(126), 166128086.8, 0.5);
        Near("level 1 to 2 takes about a thousand", LevelMath.Cost(1), 16807 / 9.0 - 864, 1e-6);
        bool rising = true;
        for (int l = 1; l < 274; l++) if (LevelMath.Cost(l + 1) <= LevelMath.Cost(l)) rising = false;
        Check("every level takes more than the one before", rising);
        Check("the top level takes what the last one did; below level 1 is level 1", LevelMath.Cost(275) == LevelMath.Cost(274) && LevelMath.Cost(999) == LevelMath.Cost(274)
            && LevelMath.Cost(0) == LevelMath.Cost(1) && LevelMath.Cost(-5) == LevelMath.Cost(1));

        Check("903,479 is a quarter of a level up to level 45 (the server rounds the share to whole points)", LevelMath.LevelFor(903479, 0.25) == 45, LevelMath.LevelFor(903479, 0.25).ToString());
        Check("one point less: up to level 44", LevelMath.LevelFor(903478, 0.25) == 44, LevelMath.LevelFor(903478, 0.25).ToString());
        Check("next to nothing: level 1", LevelMath.LevelFor(1, 0.25) == 1 && LevelMath.LevelFor(0, 1.0) == 1);
        Check("a quarter of what level 2 takes, and not yet of what level 3 takes: level 2", LevelMath.LevelFor(500, 0.25) == 2 && LevelMath.LevelFor(730, 0.25) == 3
            && LevelMath.LevelFor(729, 0.25) == 2, LevelMath.LevelFor(500, 0.25) + " " + LevelMath.LevelFor(730, 0.25));
        Check("more than any level takes: the top level", LevelMath.LevelFor(1e15, 0.25) == 275 && LevelMath.Top == 275);
        Check("a smaller share of a level goes further up", LevelMath.LevelFor(903479, 0.10) > 45 && LevelMath.LevelFor(903479, 1.0) < 45,
            LevelMath.LevelFor(903479, 0.10) + " " + LevelMath.LevelFor(903479, 1.0));

        Check("a reward's words: a share of a level with a cap", LevelMath.OfReward("25% of a level in xp (at most 903,479); a title") == 45);
        Check("...a share with a fraction, and a cap no level reaches: the top level", LevelMath.OfReward("0.3% of a level in xp (at most 515,129,417)") == 275);
        Check("...a share with no cap pays at any level: the top level", LevelMath.OfReward("100% of a level in xp") == 275);
        Check("...plain experience: the highest level at which it is still a quarter of a level", LevelMath.OfReward("22,500,000 xp; a title; Polar Ursuin Pounder Plaque") == LevelMath.LevelFor(22500000, 0.25)
            && LevelMath.LevelFor(22500000, 0.25) == 107 && LevelMath.PlainShare == 0.25, LevelMath.OfReward("22,500,000 xp").ToString());
        Check("...\"up to\" so much", LevelMath.OfReward("up to 150,500,000 xp; a title") == LevelMath.LevelFor(150500000, 0.25) && LevelMath.OfReward("up to 150,500,000 xp") > 107);
        Check("...the highest of several", LevelMath.OfReward("a title; 1,000 xp; 25% of a level in xp (at most 903,479); 5,000 xp") == 45);
        Check("...things, skill experience, luminance, nothing at all: no level", LevelMath.OfReward("Pyreal x500, Fish Title Token") == 0 && LevelMath.OfReward("skill xp") == 0
            && LevelMath.OfReward("5,000 luminance; a title") == 0 && LevelMath.OfReward("") == 0 && LevelMath.OfReward(null) == 0);
        Check("...a cap with nothing in it: no level", LevelMath.OfReward("25% of a level in xp (at most )") == 0 && LevelMath.OfReward("25% of a level in xp (at most ,)") == 1);
        Check("...words that only look like it: no level", LevelMath.OfReward("% of a level in xp") == 0 && LevelMath.OfReward("x% of a level in xp (at most 5)") == 0
            && LevelMath.OfReward("25% of a level in xp (at most lots)") == 0 && LevelMath.OfReward("12a xp") == 0 && LevelMath.OfReward(" xp") == 0
            && LevelMath.OfReward("-5% of a level in xp") == 0 && LevelMath.OfReward("0% of a level in xp (at most 100)") == 0);

        QuestTable t = QuestTable.Parse(new StringReader(NpcQuestText()));
        Check("a quest's level: the level its experience is sized for", t.ByName("Bear task (Bea)").Level == 45 && t.ByName("Bear Fang for Willa").Level == 3,
            t.ByName("Bear task (Bea)").Level + " " + t.ByName("Bear Fang for Willa").Level);
        Check("...the level its NPC asks for, when that is higher or all there is", t.ByName("Willa: a title").Level == 100 && t.ByName("Gil: a key").Level == 200);
        Check("...nothing to go by: 0 (a level it may be taken up to says nothing about what it is for)", t.ByName("Gil: a lesson").Level == 0 && t.ByName("Guard: a salute").Level == 0);
        Quest both = new Quest();
        both.MinLevel = 60; both.Reward = "25% of a level in xp (at most 903,479)";
        Quest lower = new Quest();
        lower.MinLevel = 20; lower.Reward = "25% of a level in xp (at most 903,479)";
        Check("...the higher of the two", both.Level == 60 && lower.Level == 45);

        section = "the color of a quest's ! (1.12)";
        Quest q = new Quest();
        q.MinLevel = 90;
        Check("at 0.9 of your level or more: the ! as it comes", Engine.BangFor(q, 100) == "bang" && Engine.BangFor(q, 90) == "bang" && Engine.BangFor(q, 50) == "bang");
        Check("under that: green", Engine.BangFor(q, 101) == "bang_green" && Engine.BangFor(q, 128) == "bang_green", Engine.BangFor(q, 101));
        Check("under 0.7 of your level: gray", Engine.BangFor(q, 129) == "bang_gray" && Engine.BangFor(q, 275) == "bang_gray", Engine.BangFor(q, 129));
        q = new Quest();
        q.MinLevel = 70;
        Check("the edges are part of the better color (70 against 100 is green, 63 against 70 is the ! as it comes)", Engine.BangFor(q, 100) == "bang_green"
            && Engine.BangFor(q, 101) == "bang_gray" && Engine.LevelNear == 0.90 && Engine.LevelFar == 0.70);
        q = new Quest();
        q.MinLevel = 63;
        Check("...", Engine.BangFor(q, 70) == "bang" && Engine.BangFor(q, 71) == "bang_green" && Engine.BangFor(q, 90) == "bang_green" && Engine.BangFor(q, 91) == "bang_gray");
        Check("your level not known, or nothing on record about the quest's: the ! as it comes", Engine.BangFor(q, 0) == "bang" && Engine.BangFor(new Quest(), 275) == "bang");
        Check("the ? has the same three colors, by the level of the quest that is handed in", Engine.QuestionFor(q, 70) == "question" && Engine.QuestionFor(q, 71) == "question_green"
            && Engine.QuestionFor(q, 90) == "question_green" && Engine.QuestionFor(q, 91) == "question_gray" && Engine.QuestionFor(q, 0) == "question"
            && Engine.QuestionFor(new Quest(), 275) == "question" && Engine.Tint(q, 70) == "" && Engine.Tint(q, 71) == "_green" && Engine.Tint(q, 91) == "_gray");

        section = "the NPCs of a quest table by name (1.12)";
        Dictionary<string, List<Engine.NpcStep>> index = Engine.BuildNpcIndex(t);
        Check("Gil: four quests begin with him, one kill step has you go back to him; money and a hand-in with no item on record are not his",
            NpcKinds(index, "gil") == "b3 b5 b6 k11 b13", NpcKinds(index, "gil"));
        Check("Willa: a quest begins with her, two things are handed in to her, one kill step has you go back to her", NpcKinds(index, "willa") == "g2 b4 k11 g12 g15", NpcKinds(index, "willa"));
        Check("Bea: her task begins and ends with her; the hermit has two quests", NpcKinds(index, "bea") == "b1 k1" && NpcKinds(index, "hermit") == "b10 b11", NpcKinds(index, "bea"));
        Check("every guard's place is on record, each with the guards' errand; monsters and names as they are written are not in it", index.ContainsKey("guard") && index["guard"].Count == 30
            && index["guard"][0].Spot != index["guard"][29].Spot && !index.ContainsKey("cave bear") && !index.ContainsKey("Bea") && index.Count == 5, index.Count.ToString());
    }

    static void QuestNpcTests()
    {
        section = "quest: the NPCs around you (1.12)";
        Engine.UtcSource realClock = Engine.UtcClock;
        Engine.UtcClock = delegate { return utcNow; };
        try { QuestNpcBody(); }
        finally { Engine.UtcClock = realClock; }
    }

    static void QuestNpcBody()
    {
        FakeGame g; FakeDrawer d;
        Engine e = RouteEngine(MiniWorld(null), out g, out d);
        string text = NpcQuestText();
        int loads = 0, mark;
        e.SetQuestLoader(delegate { loads++; return QuestTable.Parse(new StringReader(text)); });
        e.SetQuestTies(QuestTies.Parse(new StringReader(text)));
        utcNow = T0;
        AcPos me = Bea.Offset(0, -20, 0);
        g.Me = me;
        int t = Run(e, 1000, 2500);
        Check("no NPC in sight: nothing drawn, and the quest table isn't read for it", d.Frames.Count == 0 && loads == 0 && g.NpcLooks >= 2 && g.NpcLooks <= 4, d.Frames.Count + " " + loads + " " + g.NpcLooks);

        g.Npc(14, "Stranger", Bea.Offset(5, 5, 0));
        g.Npc(13, "Gil", NpcGil);
        t = Run(e, t + 16, 2500);
        Check("a stranger and an NPC whose quests aren't for you: the table is read, nothing is drawn, and nothing is said", loads == 1 && d.Frames.Count == 0 && g.Chat.Count == 0
            && e.NpcMarks[0].Id == 0, Since(g, 0));
        mark = g.Chat.Count;
        e.Command("status");
        Check("...status counts who the game shows", SaidSince(g, mark, "[WP] NPCs around you: 2, 0 with a quest for you (!), 0 waiting for you (?)."), Since(g, mark));
        g.Chat.Clear();

        // who has a quest for a character of level 126
        g.Npc(11, "Bea", Bea);
        g.Npc(12, "Willa", NpcWilla);
        g.Npc(13, "Gil", NpcGil);
        g.Npc(14, "Stranger", Bea.Offset(5, 5, 0));
        t = Run(e, t + 16, 1200);
        MarkerFrame f = d.Last;
        Check("three NPCs of the table and a stranger: the table is read once, and there is something to draw without a waypoint", loads == 1 && f != null && !f.Visible && !e.HasTarget);
        Check("the first time an icon shows, chat says once what the icons are, how to turn them off, and that the quest list isn't read yet", g.Chat.Count == 1
            && g.Chat[0] == "[WP] NPCs around you: a ! over one with a quest you can take, a ? over one that waits for something you have. Green or gray: that quest is below your level. /wp npcs off turns these off. Refresh on the Tracker tab tells it which quests you have done or are waiting on.",
            Since(g, 0));
        Check("Bea has a kill task sized for level 45: a gray ! for you at 126", NpcAt(f, Bea) == "bang_gray", NpcKeysOf(f));
        Check("Willa has a quest from level 100: green", NpcAt(f, NpcWilla) == "bang_green", NpcKeysOf(f));
        Check("Gil's are for a guild's members, from level 200, and up to level 50: nothing for you; nor has the stranger anything",
            NpcAt(f, NpcGil) == "" && NpcAt(f, Bea.Offset(5, 5, 0)) == "" && NpcKeysOf(f) == "bang_gray,bang_green", NpcKeysOf(f));
        Check("the nearest got the first place", e.NpcMarks[0].Id == 11 && e.NpcMarks[1].Id == 12 && e.NpcMarks[2].Id == 0);
        // where the icon stands and how big it is, with no camera to go by
        double away = Math.Sqrt(20 * 20 + 0.7 * 0.7), size = (away + Engine.CameraBack) * Engine.NpcIconPerMeter;
        Near("the icon's size: one size on screen, a little smaller than the marker's own", f.NpcSizes[0], size, 1e-4);
        Check("...standing on the point the marker hovers at, over the NPC's head", Math.Abs(f.Npcs[0].Alt - (Bea.Z + Engine.Hover + size / 2)) < 1e-3
            && Engine.NpcIconPerMeter < Engine.IconPerMeter, f.Npcs[0].Alt.ToString());
        e.Command("size 200");
        t = Run(e, t + 16, 200);
        Near("twice the size set: twice the icon", d.Last.NpcSizes[0], 2 * size, 2e-4);
        e.Command("size 100");
        Check("(the icon over an NPC is 0.0446 of its depth across: 0.8 of the marker's own)", Engine.NpcIconPerMeter == 0.0446);
        int looks = g.NpcLooks, packs = g.PackReads;
        t = Run(e, t + 16, 3000);
        Check("the game is asked about once a second; Willa takes something, so the pack is read too: once for a look, in one go", g.NpcLooks - looks >= 2 && g.NpcLooks - looks <= 4
            && g.PackReads - packs == g.NpcLooks - looks && g.PackLooks == 0 && loads == 1, (g.NpcLooks - looks) + " " + (g.PackReads - packs));
        g.NpcGone(12);
        packs = g.PackReads;
        t = Run(e, t + 16, 2500);
        Check("...with Willa gone nobody around takes anything, and the pack isn't read", g.PackReads == packs, (g.PackReads - packs).ToString());
        g.Npc(12, "Willa", NpcWilla);
        t = Run(e, t + 16, 1200);
        mark = g.Chat.Count;
        e.Command("status");
        Check("status counts them, and says the quest list hasn't been read", SaidSince(g, mark, "[WP] NPCs around you: 4, 2 with a quest for you (!), 0 waiting for you (?). A quest one of them hands you is shown in chat with a link that starts it (/wp autostart on starts it for you). Your quest list hasn't been read yet (the Tracker tab's Refresh)"), Since(g, mark));

        // your level
        g.MyLevel = 45;
        t = Run(e, t + 16, 1200);
        Check("at level 45 Bea's ! is the ! as it comes; Willa's quest is not for you yet", NpcAt(d.Last, Bea) == "bang" && NpcAt(d.Last, NpcWilla) == "", NpcKeysOf(d.Last));
        Check("...and Gil's lesson is (up to level 50; nothing on record about its level: the ! as it comes)", NpcAt(d.Last, NpcGil) == "bang", NpcKeysOf(d.Last));
        Check("...Willa's place is empty, the others keep theirs, Gil has the next free one", NpcKeysOf(d.Last) == "bang,bang" && e.NpcMarks[0].Id == 11 && e.NpcMarks[1].Id == 13, NpcKeysOf(d.Last));
        Check("...Gil has a second quest at this level that is worth next to nothing (gray): the better icon of the two is his", Engine.BangFor(e.Quest ?? Parsed(text).ByName("Gil: a penny"), 45) == "bang_gray"
            && Engine.BangFor(Parsed(text).ByName("Gil: a lesson"), 45) == "bang");
        g.MyLevel = 50;
        t = Run(e, t + 16, 1200);
        Check("level 50 is still within \"up to level 50\"; the penny (up to 46) is over", NpcAt(d.Last, NpcGil) == "bang", NpcKeysOf(d.Last));
        g.MyLevel = 51;
        t = Run(e, t + 16, 1200);
        Check("level 51 is not", NpcAt(d.Last, NpcGil) == "", NpcKeysOf(d.Last));
        g.MyLevel = 47;
        t = Run(e, t + 16, 1200);
        g.MyLevel = 46;
        t = Run(e, t + 16, 1200);
        Check("at level 46 he has both again, the gray one found last: still the ! as it comes", NpcAt(d.Last, NpcGil) == "bang", NpcKeysOf(d.Last));
        g.MyLevel = 60;
        t = Run(e, t + 16, 1200);
        Check("at level 60 Bea's is green, and Gil's lesson is over", NpcAt(d.Last, Bea) == "bang_green" && NpcKeysOf(d.Last) == "bang_green", NpcKeysOf(d.Last));
        g.MyLevel = 100;
        t = Run(e, t + 16, 1200);
        Check("at level 100: Willa's quest, a match; Bea's gray", NpcAt(d.Last, NpcWilla) == "bang" && NpcAt(d.Last, Bea) == "bang_gray", NpcKeysOf(d.Last));
        g.MyLevel = 99;
        t = Run(e, t + 16, 1200);
        Check("at level 99: not yet", NpcAt(d.Last, NpcWilla) == "", NpcKeysOf(d.Last));
        g.MyLevel = 210;
        t = Run(e, t + 16, 1200);
        Check("at level 210: Gil's key (from level 200), a match", NpcAt(d.Last, NpcGil) == "bang" && NpcAt(d.Last, NpcWilla) == "bang_gray", NpcKeysOf(d.Last));
        g.MyLevel = 0;
        t = Run(e, t + 16, 1200);
        Check("your level not known: every quest the list doesn't rule out, each with the ! as it comes", NpcAt(d.Last, Bea) == "bang" && NpcAt(d.Last, NpcWilla) == "bang"
            && NpcAt(d.Last, NpcGil) == "bang", NpcKeysOf(d.Last));
        g.MyLevel = 126;
        t = Run(e, t + 16, 1200);

        int told = 0;
        foreach (string line in g.Chat) if (line.StartsWith("[WP] NPCs around you: a ! over one", StringComparison.Ordinal)) told++;
        Check("...said once, however often the icons changed since", told == 1, told.ToString());

        // something in your pack that one of them takes
        g.Pack[20630] = 40;
        g.Pack[273] = 25000;
        t = Run(e, t + 16, 1200);
        Check("trade notes and pyreals in your pack, and Gil takes both: money is no errand, no ? over him", NpcAt(d.Last, NpcGil) == ""
            && Engine.Money("Trade Note (250,000)") && Engine.Money("Trade Note (100)") && Engine.Money("Pyreal") && Engine.Money("Pyreals")
            && !Engine.Money("Pyreal Mote") && !Engine.Money("Bear Fang") && !Engine.Money("") && !Engine.Money("A Trade Note"), NpcKeysOf(d.Last));
        g.Pack.Clear();
        g.Pack[601] = 1;
        packs = g.PackReads;
        t = Run(e, t + 16, 1200);
        Check("one Bear Fang where Willa takes two: no ?; the pack is read once for a look", NpcAt(d.Last, NpcWilla) == "bang_green" && g.PackReads - packs >= 1 && g.PackReads - packs <= 2
            && g.PackLooks == 0, (g.PackReads - packs).ToString());
        g.Pack[601] = 2;
        t = Run(e, t + 16, 1200);
        Check("two of them: the ? over Willa, in place of her green ! (any ? before any !), gray like the 1,000 xp it is for",
            NpcAt(d.Last, NpcWilla) == "question_gray" && NpcAt(d.Last, Bea) == "bang_gray", NpcKeysOf(d.Last));
        g.MyLevel = 3;
        t = Run(e, t + 16, 1200);
        Check("at level 3 that ? is the ? as it comes", NpcAt(d.Last, NpcWilla) == "question", NpcKeysOf(d.Last));
        g.MyLevel = 4;
        t = Run(e, t + 16, 1200);
        Check("at level 4 it is green", NpcAt(d.Last, NpcWilla) == "question_green", NpcKeysOf(d.Last));
        g.Pack[602] = 1;
        t = Run(e, t + 16, 1200);
        Check("...and with a rope besides (a hand-in with nothing on record about its level): the ? as it comes, the better of the two", NpcAt(d.Last, NpcWilla) == "question", NpcKeysOf(d.Last));
        g.Pack.Remove(602);
        g.Pack[603] = 1;
        t = Run(e, t + 16, 1200);
        Check("...with twine instead (a hand-in for 10 xp, gray at level 4, and found after the fangs' green one): green stays", NpcAt(d.Last, NpcWilla) == "question_green", NpcKeysOf(d.Last));
        g.Pack.Remove(603);
        g.MyLevel = 5;
        t = Run(e, t + 16, 1200);
        Check("at level 5 gray", NpcAt(d.Last, NpcWilla) == "question_gray", NpcKeysOf(d.Last));
        g.MyLevel = 126;
        g.Pack[602] = 1;
        packs = g.PackReads; looks = g.NpcLooks;
        t = Run(e, t + 16, 2200);
        Check("a rope too, which she takes for a quest with nothing on record about its level: the better ? of the two; the pack was still read once for a look",
            NpcAt(d.Last, NpcWilla) == "question" && g.PackReads - packs == g.NpcLooks - looks && g.NpcLooks - looks >= 2, NpcKeysOf(d.Last) + " " + (g.PackReads - packs));
        g.Pack.Remove(602);
        t = Run(e, t + 16, 1200);
        mark = g.Chat.Count;
        e.Command("status");
        Check("status counts the ?", SaidSince(g, mark, "[WP] NPCs around you: 4, 1 with a quest for you (!), 1 waiting for you (?)."), Since(g, mark));
        g.Pack.Remove(601);
        g.PackByName["bear fang"] = 3;
        t = Run(e, t + 16, 1200);
        Check("the same thing known only by its name: the ? all the same", NpcAt(d.Last, NpcWilla) == "question_gray", NpcKeysOf(d.Last));
        g.PackReadFails = true;
        t = Run(e, t + 16, 1200);
        Check("the game can't say what you carry: no ?, the ! again", NpcAt(d.Last, NpcWilla) == "bang_green" && e.NpcError == "", NpcKeysOf(d.Last));
        g.PackReadFails = false;
        g.PackByName.Clear();
        Check("(counting the way the game's own count does: by class id, or failing that by name; a stack of none is one)", Engine.CountIn(Pack3(), 601, "Bear Fang") == 6
            && Engine.CountIn(Pack3(), 0, "bear fang") == 5 && Engine.CountIn(Pack3(), 601, "") == 3 && Engine.CountIn(Pack3(), 7, "nothing") == 0 && Engine.CountIn(Pack3(), 0, "") == 0);

        // your quest list (the tracker's): what is under way, done, or waiting
        Feed(e, QLine("taskkillcount", 3, utcNow - 60, "Bear Kill Task", 5, 0));
        t = Run(e, t + 16, Engine.TrackQuietMs + 1300);
        Check("Bea's task is under way (3 of 5 killed): no ! over her, and no ? yet", NpcAt(d.Last, Bea) == "" && NpcAt(d.Last, NpcWilla) == "bang_green", NpcKeysOf(d.Last));
        mark = g.Chat.Count;
        e.Command("status");
        Check("status: the list is read now", SaidSince(g, mark, "[WP] NPCs around you: 4, 1 with a quest for you (!), 0 waiting for you (?).")
            && !SaidSince(g, mark, "hasn't been read yet"), Since(g, mark));
        Feed(e, QLine("taskkillcount", 5, utcNow - 10, "Bear Kill Task", 5, 0));
        t = Run(e, t + 16, Engine.TrackQuietMs + 1300);
        Check("the kills are done: the ? over Bea, gray like her task", NpcAt(d.Last, Bea) == "question_gray", NpcKeysOf(d.Last));
        Feed(e, QLine("twinbkillcount", 3, utcNow - 10, "Twin Kill Hunt", 3, 0), QLine("twinakillcount", 1, utcNow - 10, "Twin Kill Hunt", 3, 0));
        t = Run(e, t + 16, Engine.TrackQuietMs + 1300);
        Check("a task with two kill steps, the second one's kills done and the first one's not: the ? over the NPC the second has you go back to, and not over the first's",
            NpcAt(d.Last, NpcWilla) == "question" && NpcAt(d.Last, NpcGil) == "", NpcKeysOf(d.Last));
        Feed(e, QLine("twinakillcount", 3, utcNow - 10, "Twin Kill Hunt", 3, 0));
        t = Run(e, t + 16, Engine.TrackQuietMs + 1300);
        Check("...the first one's done: over the first's", NpcAt(d.Last, NpcGil) == "question" && NpcAt(d.Last, NpcWilla) == "bang_green", NpcKeysOf(d.Last));
        Feed(e, QLine("taskwait", 1, utcNow - 100, "Bear task wait", -1, 72000), QLine("fangwait", 1, utcNow - 100, "Fang wait", -1, 3600));
        t = Run(e, t + 16, Engine.TrackQuietMs + 1300);
        Check("handed in, and its timer running: nothing over Bea", NpcAt(d.Last, Bea) == "", NpcKeysOf(d.Last));
        g.Pack[601] = 2;
        t = Run(e, t + 16, 1300);
        Check("Willa's hand-in is on its timer too: no ? for the fangs you carry, her other quest's ! stays", NpcAt(d.Last, NpcWilla) == "bang_green", NpcKeysOf(d.Last));
        utcNow += 3601;
        t = Run(e, t + 16, 1300);
        Check("an hour on: the ? over Willa", NpcAt(d.Last, NpcWilla) == "question_gray" && NpcAt(d.Last, Bea) == "", NpcKeysOf(d.Last));
        utcNow += 72000;
        t = Run(e, t + 16, 1300);
        Check("twenty hours on: Bea's task can be had again", NpcAt(d.Last, Bea) == "bang_gray", NpcKeysOf(d.Last));
        g.Pack.Clear();
        Feed(e, QLine("oncedone", 1, utcNow - 5, "Willa's title", 1, 0), QLine("bluemember", 1, utcNow - 5, "Member of the blue guild", 1, 0));
        t = Run(e, t + 16, Engine.TrackQuietMs + 1300);
        Check("Willa's once-only quest is done: nothing over her", NpcAt(d.Last, NpcWilla) == "", NpcKeysOf(d.Last));
        Check("a member of the blue guild now: Gil's ribbon, gray (5,000 xp)", NpcAt(d.Last, NpcGil) == "bang_gray", NpcKeysOf(d.Last));
        g.MyLevel = 250;
        t = Run(e, t + 16, 1300);
        Check("a member at level 250: Gil's ribbon is gray, his key (from level 200) green: the green one is his icon", NpcAt(d.Last, NpcGil) == "bang_green", NpcKeysOf(d.Last));
        g.MyLevel = 126;
        Feed(e, QLine("bluemember", 0, 0, "Member of the blue guild", 1, 0));
        t = Run(e, t + 16, Engine.TrackQuietMs + 1300);
        Check("the flag on the list with nothing solved: not a member", NpcAt(d.Last, NpcGil) == "" && NpcAt(d.Last, NpcWilla) == "bang_green", NpcKeysOf(d.Last));

        // which NPC it is: the name and the place
        g.Npc(15, "Bea", Bea.Offset(-30, 10, 0));
        g.Npc(16, "bea", Bea.Offset(0, 7.9, 0));
        g.Npc(17, "Bea", Bea.Offset(0, -8.1, 0));
        g.Npc(0, "Bea", Bea.Offset(1, 0, 0));
        g.Npc(18, "", Bea.Offset(2, 0, 0));
        t = Run(e, t + 16, 1300);
        Check("another Bea 30 m from where the table has her: nothing; one within 8 m, however she is spelled: hers; one with no id or no name: nothing",
            NpcAt(d.Last, Bea.Offset(-30, 10, 0)) == "" && NpcAt(d.Last, Bea.Offset(0, 7.9, 0)) == "bang_gray" && NpcAt(d.Last, Bea.Offset(0, -8.1, 0)) == ""
            && NpcAt(d.Last, Bea.Offset(1, 0, 0)) == "" && NpcAt(d.Last, Bea.Offset(2, 0, 0)) == "" && Engine.NpcSpotNear == 8.0, NpcKeysOf(d.Last));
        g.NpcGone(15); g.NpcGone(16); g.NpcGone(17); g.NpcGone(0); g.NpcGone(18);
        g.Me = Bea.Offset(0, -149, 0);
        t = Run(e, t + 16, 1300);
        Check("149 m from her: still", e.NpcMarks[0].Id == 11 && e.NpcMarks[0].Key == "bang_gray" && Engine.NpcRange == 150.0, NpcKeysOf(d.Last));
        {
            // farther off than markers are drawn: pulled in along the line of sight and lifted, exactly like the marker would be
            double px, py, pz;
            double far = Geo.Place(g.Me.GlobalX, g.Me.GlobalY, g.Me.Z + Engine.EyeHeight, Bea, Engine.Hover, e.Settings.MaxRange, Engine.FarLift, out px, out py, out pz);
            double fsize = (far + Engine.CameraBack) * Engine.NpcIconPerMeter;
            PartPose at = d.Last.Npcs[0];
            Check("...her icon is pulled in to 60 m and lifted the way the marker itself would be over her", Math.Abs(far - 60) < 1e-6
                && Math.Abs(((double)at.Lng + Geo.MapOffset) * 240.0 - px) < 0.02 && Math.Abs(((double)at.Lat + Geo.MapOffset) * 240.0 - py) < 0.02
                && Math.Abs(at.Alt - (pz + fsize / 2)) < 0.02 && Math.Abs(d.Last.NpcSizes[0] - fsize) < 1e-3, at.Alt + " " + (pz + fsize / 2));
        }
        int clears = d.Clears;
        g.Me = Bea.Offset(0, -151, 0);
        t = Run(e, t + 16, 1300);
        Check("151 m: none, and with nobody left nothing is drawn any more", e.NpcMarks[0].Id == 0 && e.NpcMarks[1].Id == 0 && d.Clears == clears + 1, d.Clears - clears + " clears");
        int drawn = d.Frames.Count;
        t = Run(e, t + 16, 1300);
        Check("...and stays so", d.Frames.Count == drawn && d.Clears == clears + 1);
        g.Me = ElderBear.Offset(3, 0, 0);
        g.Npc(19, "Bea", ElderBear.Offset(5, 0, 0));
        g.Npc(20, "Guard", Land(0x01, 0x03, 22, 5));
        t = Run(e, t + 16, 1300);
        Check("you in a dungeon: an NPC of that name there is not the table's; nor is one outdoors yours, however near its numbers are", e.NpcMarks[0].Id == 0 && d.Frames.Count == drawn);
        g.NpcGone(19); g.NpcGone(20);
        g.Me = Land(0x01, 0x03, 30, 5);
        g.Npc(22, "Hermit", Land(0x01, 0x03, 24, 5));
        t = Run(e, t + 16, 1300);
        Check("an NPC of the hermit's name outdoors, right where the numbers put the hermit's place in the dungeon: not the table's", e.NpcMarks[0].Id == 0
            && Geo.Distance(Land(0x01, 0x03, 24, 5), ElderBear.Offset(4, 0, 0)) < 0.01 && d.Frames.Count == drawn, e.NpcMarks[0].Id.ToString());
        g.NpcGone(22);
        g.Me = ElderBear.Offset(3, 0, 0);
        g.Npc(21, "Hermit", ElderBear.Offset(4, 0, 0));
        t = Run(e, t + 16, 1300);
        Check("the table's own NPC of that dungeon: the ! as it comes (nothing on record about its level)", e.NpcMarks[0].Id == 21 && NpcKeysOf(d.Last) == "bang" && !d.Last.Visible, NpcKeysOf(d.Last));
        e.Command("Bea");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.Command("status");
        Check("something marked that has no marker from in here (it is outdoors): the hermit's icon shows all the same", e.HasTarget && !d.Last.Visible && NpcKeysOf(d.Last) == "bang"
            && SaidSince(g, mark, "no marker (you're in another dungeon)"), Since(g, mark));
        drawn = d.Frames.Count;
        clears = d.Clears;
        t = Run(e, t + 16, 500);
        Check("...and goes on being drawn, pass after pass", d.Frames.Count >= drawn + 4 && d.Clears == clears && !d.Last.Visible, (d.Frames.Count - drawn) + " frames");
        e.Command("clear");
        g.NpcGone(21);
        t = Run(e, t + 16, 1300);
        drawn = d.Frames.Count;
        g.Me = me;
        t = Run(e, t + 16, 1300);

        // each keeps its place; a crowd: the nearest
        Check("(back: Bea and Willa)", NpcKeysOf(d.Last) == "bang_gray,bang_green" && e.NpcMarks[0].Id == 11 && e.NpcMarks[1].Id == 12, NpcKeysOf(d.Last));
        g.NpcGone(11);
        t = Run(e, t + 16, 1300);
        Check("Bea is gone: her place is empty, Willa keeps hers", NpcKeysOf(d.Last) == "-,bang_green" && e.NpcMarks[1].Id == 12, NpcKeysOf(d.Last));
        for (int i = 0; i < 30; i++) g.Npc(100 + i, "Guard", Bea.Offset(-60 + 4 * i, -40, 0));
        t = Run(e, t + 16, 1300);
        int taken = 0, guards = 0;
        bool nearest = true;
        foreach (Engine.NpcMark m in e.NpcMarks)
        {
            if (m.Id == 0) continue;
            taken++;
            if (m.Id >= 100) { guards++; if (Geo.Distance(me, m.Pos) > 50.5) nearest = false; }
        }
        Check("thirty guards walk up: twenty-four icons in all, Willa among them at 45 m, the guards the nearest ones", taken == MarkerFrame.MaxNpcs && MarkerFrame.MaxNpcs == 24
            && guards == 23 && nearest && e.NpcMarks[1].Id == 12 && e.NpcMarks[0].Id >= 100, taken + " " + guards);
        g.Me = NpcWilla.Offset(0, 60, 0);
        t = Run(e, t + 16, 1300);
        guards = 0;
        foreach (Engine.NpcMark m in e.NpcMarks) if (m.Id >= 100) guards++;
        Check("you walk off north of Willa: the guards nearest you there, and Willa in her old place", guards == 23 && e.NpcMarks[1].Id == 12, guards.ToString());
        g.Me = Bea.Offset(-60, -45, 0);
        t = Run(e, t + 16, 1300);
        guards = 0;
        foreach (Engine.NpcMark m in e.NpcMarks) if (m.Id >= 100) guards++;
        Check("you stand at the far end of the row: twenty-eight guards are nearer than Willa now, and her place goes to one of them", guards == 24 && e.NpcMarks[1].Id >= 100,
            guards + " " + e.NpcMarks[1].Id);
        for (int i = 0; i < 30; i++) g.NpcGone(100 + i);
        g.Npc(11, "Bea", Bea);
        g.Me = me;
        t = Run(e, t + 16, 1300);
        Check("the guards gone, Bea and Willa back: the first free places, the nearer one first", NpcKeysOf(d.Last) == "bang_gray,bang_green" && e.NpcMarks[0].Id == 11
            && e.NpcMarks[1].Id == 12, NpcKeysOf(d.Last));

        // with a marker of its own: both show; the NPC the marker stands on with an icon has one icon, not two
        e.Command("here");
        t = Run(e, t + 16, 1300);
        Check("a waypoint of your own: the marker, and the NPCs' icons with it", d.Last.Visible && d.Last.IconKey == "bang" && e.HasTarget
            && NpcKeysOf(d.Last) == "bang_gray,bang_green", NpcKeysOf(d.Last));
        Check("...its diamond is the diamond as it comes, whatever your level", d.Last.DiamondKey == "diamond" && new MarkerFrame().DiamondKey == "diamond", d.Last.DiamondKey);
        e.Command("Bea");
        t = Run(e, t + 16, 1300);
        Check("a waypoint of your own on Bea herself, with your icon: one icon over her, the marker's", AimedAt(d.Last, Bea) && d.Last.IconKey == "bang" && d.Last.IconSize > 0
            && NpcKeysOf(d.Last) == "-,bang_green", NpcKeysOf(d.Last));
        e.Command("quest bear task");
        t = Run(e, t + 16, 1300);
        Check("Bea's quest followed, the marker on her with the quest's own gray !: no second icon over her", e.QuestFollowed && AimedAt(d.Last, Bea)
            && d.Last.IconKey == "bang_gray" && d.Last.IconSize > 0 && NpcKeysOf(d.Last) == "-,bang_green", d.Last.IconKey + " / " + NpcKeysOf(d.Last));
        Check("...the small diamond under it is gray as well", d.Last.DiamondKey == "diamond_gray" && d.Last.DiamondSize > 0, d.Last.DiamondKey);
        g.MyLevel = 45;
        t = Run(e, t + 16, 1300);
        Check("...at level 45 the quest's ! is the ! as it comes, and so is its diamond", d.Last.IconKey == "bang" && d.Last.DiamondKey == "diamond" && NpcAt(d.Last, Bea) == "",
            d.Last.IconKey + " / " + d.Last.DiamondKey + " / " + NpcKeysOf(d.Last));
        g.MyLevel = 55;
        t = Run(e, t + 16, 1300);
        Check("...at level 55 green, both", d.Last.IconKey == "bang_green" && d.Last.DiamondKey == "diamond_green", d.Last.IconKey + " / " + d.Last.DiamondKey);
        g.MyLevel = 126;
        e.Command("icon off");
        t = Run(e, t + 16, 1300);
        Check("/wp icon off: the marker is a diamond alone, gray like the quest, and Bea has her own icon again", d.Last.IconSize == 0 && d.Last.IconKey == ""
            && d.Last.DiamondKey == "diamond_gray" && NpcKeysOf(d.Last) == "bang_gray,bang_green", NpcKeysOf(d.Last));
        e.Command("icon on");
        e.Command("quest next");
        t = Run(e, t + 16, 1300);
        Check("the kill step of the quest you follow: the marker far off on the bears' place, and no ! over Bea any more (the task is handed out, whatever the list says)",
            Look(d.Last) == "diamond" && e.QuestStepIndex == 1 && NpcKeysOf(d.Last) == "-,bang_green", NpcKeysOf(d.Last));
        Check("...its diamond is gray: the task is far below you, wherever its marker stands", d.Last.DiamondKey == "diamond_gray", d.Last.DiamondKey);
        e.Command("quest next");
        t = Run(e, t + 16, 1300);
        Check("its last step, back at her: the quest's own ? over her, gray like the task", e.QuestStepIndex == 2 && AimedAt(d.Last, Bea) && d.Last.IconKey == "question_gray"
            && d.Last.IconSize > 0 && NpcKeysOf(d.Last) == "-,bang_green", d.Last.IconKey + " / " + NpcKeysOf(d.Last));
        g.MyLevel = 45;
        t = Run(e, t + 16, 1300);
        Check("...at level 45 the ? as it comes", d.Last.IconKey == "question", d.Last.IconKey);
        g.MyLevel = 55;
        t = Run(e, t + 16, 1300);
        Check("...at level 55 green", d.Last.IconKey == "question_green", d.Last.IconKey);
        g.MyLevel = 126;
        e.Command("quest back");
        g.Monster(31, "Cave Bear", me.Offset(-12, 0, 0));
        g.Monster(32, "Cave Bear", me.Offset(-20, 5, 0));
        t = Run(e, t + 16, 1300);
        Check("(the kill step with two bears at hand: the marker on one, a diamond on the other, the arrow over your head)", d.Last.Visible && d.Last.MarkCount == 1 && d.Last.Pointer
            && e.PreyId == 31, d.Last.MarkCount + " " + e.PreyId);
        Check("...gray diamonds, the marker's and the other one's: one color for all of a quest's diamonds", d.Last.DiamondKey == "diamond_gray", d.Last.DiamondKey);
        g.MyLevel = 45;
        t = Run(e, t + 16, 300);
        Check("...at level 45 as they come, at level 55 green", d.Last.DiamondKey == "diamond", d.Last.DiamondKey);
        g.MyLevel = 55;
        t = Run(e, t + 16, 300);
        Check("...", d.Last.DiamondKey == "diamond_green" && d.Last.MarkCount == 1, d.Last.DiamondKey);
        g.MyLevel = 126;
        e.Command("here");
        t = Run(e, t + 16, 300);
        Check("the quest on hold behind a waypoint of your own: that one's diamond is as it comes", d.Last.DiamondKey == "diamond" && !e.QuestFollowed && d.Last.Visible, d.Last.DiamondKey);
        e.Command("quest clear");
        e.Command("clear");
        g.Gone(31); g.Gone(32);
        e.Command("quest bear task");
        e.Command("quest next");
        g.Monster(31, "Cave Bear", me.Offset(-12, 0, 0));
        g.Monster(32, "Cave Bear", me.Offset(-20, 5, 0));
        t = Run(e, t + 16, 1300);
        e.Command("quest clear");
        e.Command("clear");
        t = Run(e, t + 16, 200);
        Check("the quest dropped from there: the very next frame has the NPCs' icons and nothing of the marker, no diamonds on monsters, no arrow",
            !d.Last.Visible && d.Last.MarkCount == 0 && !d.Last.Pointer && d.Last.DiamondSize == 0 && NpcAt(d.Last, NpcWilla) == "bang_green", d.Last.MarkCount + " " + d.Last.Pointer + " " + NpcSet(d.Last));
        t = Run(e, t + 16, 1300);
        Check("...and a look later Bea has her own ! again", NpcSet(d.Last) == "bang_gray,bang_green", NpcSet(d.Last));
        g.Gone(31); g.Gone(32);
        e.Command("quest bear task");
        t = Run(e, t + 16, 1300);
        Check("...back on its first step: the marker's own ! on her again, and still one icon", d.Last.IconKey == "bang_gray" && NpcSet(d.Last) == "bang_green" && NpcAt(d.Last, Bea) == "", NpcKeysOf(d.Last));
        e.Command("here");
        t = Run(e, t + 16, 1300);
        Check("...the quest on hold at its first step: her own ! is back", !e.QuestFollowed && NpcSet(d.Last) == "bang_gray,bang_green" && NpcAt(d.Last, Bea) == "bang_gray", NpcKeysOf(d.Last));
        e.Command("quest clear");
        e.Command("clear");
        t = Run(e, t + 16, 1300);
        Check("nothing marked again: the NPCs' icons alone", !d.Last.Visible && d.Last.MarkCount == 0 && !d.Last.Pointer && d.Last.DiamondSize == 0 && d.Last.IconSize == 0
            && d.Last.TextSize == 0 && NpcSet(d.Last) == "bang_gray,bang_green", NpcKeysOf(d.Last));

        // with the game's camera: flat to the screen, sized by its own depth, standing up the screen from the hover point
        g.Cam = View(me.Offset(0, -12, 4), 0, 10);
        g.HaveCamera = true;
        t = Run(e, t + 16, 300);
        f = d.Last;
        double sx, sy, depth;
        Project(g.Cam, Bea.GlobalX, Bea.GlobalY, Bea.Z + Engine.Hover, out sx, out sy, out depth);
        int hers = PlaceOf(e, 11);
        Check("(Bea has a place)", hers >= 0);
        if (hers < 0) hers = 0;
        Near("with the camera: the icon's size goes by its depth into the screen", f.NpcSizes[hers], depth * Engine.NpcIconPerMeter, 1e-3);
        double ix, iy, idepth;
        Project(g.Cam, f.Npcs[hers], out ix, out iy, out idepth);
        Check("...drawn flat, half its height up the screen from the point over her head", f.Flat && Math.Abs(ix - sx) < 0.5
            && Math.Abs((iy - sy) - 1067.0 * Engine.NpcIconPerMeter / 2) < 1.0, (ix - sx) + " " + (iy - sy));
        g.HaveCamera = false;

        // the switch
        mark = g.Chat.Count;
        clears = d.Clears;
        e.Command("npcs off");
        t = Run(e, t + 16, 300);
        Check("/wp npcs off: said, no icons, nothing drawn", Said(g, mark) == "[WP] No icons over the NPCs around you.\n" && e.NpcMarks[0].Id == 0 && d.Clears > clears
            && !e.Settings.Npcs && e.SettingsDirty, Since(g, mark));
        looks = g.NpcLooks;
        t = Run(e, t + 16, 2500);
        mark = g.Chat.Count;
        e.Command("status");
        Check("...the game isn't asked any more, and status says so", g.NpcLooks == looks && SaidSince(g, mark, "[WP] NPCs around you: no icons, and a quest one of them hands you is neither shown nor started (/wp npcs on)."), Since(g, mark));
        mark = g.Chat.Count;
        e.Command("npcs on");
        t = Run(e, t + 16, 300);
        Check("/wp npcs on: said, and there again at once", Said(g, mark) == "[WP] NPCs around you: a ! over each one that has a quest you can take, a ? over each one that waits for something you have. Green or gray: that quest is below your level.\n"
            && NpcKeysOf(d.Last) == "bang_gray,bang_green", Since(g, mark) + NpcKeysOf(d.Last));
        Settings s2 = new Settings();
        e.Settings.Npcs = false;
        s2.FromLines(e.Settings.ToLines());
        Check("the switch is kept in the settings file, and is on as it comes", !s2.Npcs && Array.IndexOf(e.Settings.ToLines(), "Npcs=false") > 0 && new Settings().Npcs);
        e.Settings.Npcs = true;
        mark = g.Chat.Count;
        e.Command("help");
        Check("help has it", SaidSince(g, mark, "|pin|snap|npcs|autostart on|off"), Since(g, mark));

        // a game that won't say
        g.NpcLookFails = true;
        t = Run(e, t + 16, 1300);
        Check("the game can't say once: what was there stays", e.NpcMarks[0].Id == 11 && e.NpcMarks[1].Id == 12 && e.NpcError == "", e.NpcError);
        g.NpcLookFails = false;
        t = Run(e, t + 16, 1100);
        g.NpcLookFails = true;
        t = Run(e, t + 16, 1100);
        g.NpcLookFails = false;
        t = Run(e, t + 16, 1100);
        g.NpcLookFails = true;
        t = Run(e, t + 16, 1100);
        g.NpcLookFails = false;
        t = Run(e, t + 16, 1100);
        Check("...now and then, with good looks between: no harm done", e.NpcMarks[0].Id == 11 && e.NpcError == "", e.NpcError);
        g.NpcLookFails = true;
        t = Run(e, t + 16, 3600);
        looks = g.NpcLooks;
        Check("three times in a row: no icons, and a reason", e.NpcMarks[0].Id == 0 && e.NpcError == "the game didn't say which NPCs it shows", e.NpcError);
        t = Run(e, t + 16, 2500);
        mark = g.Chat.Count;
        e.Command("status");
        Check("...no more asking, and status says so", g.NpcLooks == looks
            && SaidSince(g, mark, "[WP] NPCs around you: not looked for after an error (the game didn't say which NPCs it shows); /wp npcs on tries again."), Since(g, mark));
        g.NpcLookFails = false;
        e.Command("npcs on");
        t = Run(e, t + 16, 300);
        Check("/wp npcs on tries again", NpcKeysOf(d.Last) == "bang_gray,bang_green" && e.NpcError == "", e.NpcError);
        g.NpcLookThrows = true;
        t = Run(e, t + 16, 1300);
        Check("the game throws: no icons from then on, and why", e.NpcMarks[0].Id == 0 && e.NpcError.StartsWith("InvalidOperationException: ", StringComparison.Ordinal), e.NpcError);
        g.NpcLookThrows = false;
        e.Command("size 100");
        t = Run(e, t + 16, 300);
        Check("any setting changed: asked again", NpcKeysOf(d.Last) == "bang_gray,bang_green" && e.NpcError == "", e.NpcError);
        g.PackThrows = true;
        g.Pack[601] = 2;
        utcNow += 3601;
        t = Run(e, t + 16, 1300);
        Check("the pack throws: the same", e.NpcMarks[0].Id == 0 && e.NpcError.Length > 0, e.NpcError);
        g.PackThrows = false;
        g.Pack.Clear();
        e.Command("npcs on");
        t = Run(e, t + 16, 300);

        // another quest table (the plugin reads one, once; a test can hand over another): the icons go by the one that is there
        e.SetQuests(QuestTable.Parse(new StringReader("# other | test stamp\nO\t1\tBea\n" + Spot(Bea, true, 1) + "Q\t1\tBea: a title\tt\t0\t0\t0\ta title\t\nS\tT\t0\t0\t\tTalk to Bea\t\t1\n")));
        t = Run(e, t + 16, 1300);
        Check("another table: its NPCs, with what it has on record about them", e.NpcMarks[0].Id == 11 && e.NpcMarks[0].Key == "bang" && e.NpcMarks[1].Id == 0, e.NpcMarks[0].Key);
        e.SetQuests(QuestTable.Parse(new StringReader(text)));
        t = Run(e, t + 16, 1300);
        Check("(the first table again)", e.NpcMarks[0].Key == "bang_gray" && e.NpcMarks[1].Id == 12, e.NpcMarks[0].Key);

        // a drawer that can't draw: it is asked a few times, chat says so once, and then it is left alone
        e.Command("clear");
        t = Run(e, t + 16, 300);
        mark = g.Chat.Count;
        d.AlwaysFail = true;
        t = Run(e, t + 16, 4000);
        int cant = 0;
        foreach (string line in g.Chat) if (line.StartsWith("[WP] Can't draw the marker: ", StringComparison.Ordinal)) cant++;
        Check("the drawer fails at every try, with only NPCs' icons to draw: said once, then no more trying", cant == 1 && g.Chat.Count == mark + 1, Since(g, mark));
        d.AlwaysFail = false;
        e.Command("size 100");
        t = Run(e, t + 16, 300);
        Check("...a setting changed: tried again", NpcKeysOf(d.Last) == "bang_gray,bang_green" && d.Frames.Count > 0, NpcKeysOf(d.Last));

        // portal space
        looks = g.NpcLooks;
        while (g.NpcLooks == looks) t = Run(e, t + 16, 50);          // (right after a look: the next one by the clock is a second off)
        clears = d.Clears;
        e.PortalEnter();
        Check("into portal space: the NPCs around are behind you", e.NpcMarks[0].Id == 0 && e.NpcMarks[1].Id == 0 && d.Clears == clears + 1);
        looks = g.NpcLooks;
        g.Me = me;
        e.PortalExit();
        t = Run(e, t + 16, 550);
        Check("out of it: a fresh look where you land, not a second after the last one", e.NpcMarks[0].Id == 11 && e.NpcMarks[1].Id == 12 && g.NpcLooks == looks + 1,
            (g.NpcLooks - looks) + " looks");
        looks = g.NpcLooks;
        while (g.NpcLooks == looks) t = Run(e, t + 16, 50);
        looks = g.NpcLooks;
        e.Command("size 100");
        t = Run(e, t + 16, 250);
        Check("a setting changed right after a look: another look at once", g.NpcLooks == looks + 1, (g.NpcLooks - looks) + " looks");
        mark = g.Chat.Count;
        e.Logoff();
        Check("logged off: none", e.NpcMarks[0].Id == 0 && e.NpcMarks[1].Id == 0);
        t = Run(e, t + 16, 1300);
        Check("the next character is told once as well, without the part about the list when one has been read", NpcKeysOf(d.Last) == "bang_gray,bang_green"
            && Said(g, mark) == "[WP] NPCs around you: a ! over one with a quest you can take, a ? over one that waits for something you have. Green or gray: that quest is below your level. /wp npcs off turns these off.\n",
            Since(g, mark));
    }

    // ============================================================================================
    // 1.14: a quest that an NPC around you hands out. The words it says as it does are in the table (the same
    // ones a followed quest's first step goes by). When they come from an NPC that has a ! for that quest, the !
    // goes, and the quest starts at the step after the talk; a talk that leads to several quests has them listed.

    static readonly AcPos TakeAnn = Bea.Offset(20, 0, 0), TakeBo = Bea.Offset(40, 0, 0), TakeCy = Bea.Offset(60, 0, 0), TakeDot = Bea.Offset(0, 20, 0),
        TakeEli = Bea.Offset(0, 40, 0), TakeFay = Bea.Offset(0, 60, 0), TakeGus = Bea.Offset(20, 60, 0), TakeHal = Bea.Offset(-20, 0, 0),
        TakeIda = Bea.Offset(-40, 0, 0), TakeJo = Bea.Offset(-60, 0, 0), TakeGuardN = Bea.Offset(-20, -30, 0), TakeGuardS = Bea.Offset(20, -30, 0),
        TakeKit = Bea.Offset(40, 20, 0), TakeLia = Bea.Offset(-40, 20, 0), TakeTwinA = Bea.Offset(40, 40, 0), TakeTwinB = Bea.Offset(46, 40, 0),
        TakeNed = Bea.Offset(60, 40, 0), TakeCrierA = Bea.Offset(-60, 50, 0), TakeCrierB = Bea.Offset(-30, 50, 0);

    const string AnnSays = "Ann tells you, \"Wolves have been at my sheep again. Kill five of the gray ones for me.\"\n";
    const string HalSays = "Hal tells you, \"Rats in the cellar again. Get rid of them, will you?\"\n";
    const string IdaSays = "Ida tells you, \"I need herbs, and I need hides. Bring me either.\"\n";
    const string TakeHint = " /wp autostart off: quests wait until you start them.";
    const string OfferHint = " /wp autostart on: quests start by themselves.";
    /// <summary>Every quest that can be had from the NPCs of the hand-out table, in the order of a look (Opens).</summary>
    const string AllOpen = "Ann:1 Bo:2 Dot:3 Eli:4 Fay:5 Fay:6 Hal:8 Hal:9 Hal:7 Ida:10 Ida:12 Ida:11 Jo:20 Jo:21 Jo:22 Jo:23 Jo:24 Jo:25 Jo:26 Jo:27 Jo:28 Guard:14 Guard:13 Lia:16 Twin:17"
        + " Ned:18 Ned:19 Ned:29 Crier:30 Crier:30";

    static string TakeQuestText()
    {
        StringBuilder b = new StringBuilder("# quests an NPC hands out | test stamp\n");
        b.Append("F\twolfkillcount\tk\t1:2\n");
        b.Append("F\twolfwait\tt\t1\n");
        b.Append("F\tratkillcount\tk\t7:2\n");
        b.Append("F\tnotewait\tt\t6\n");
        b.Append("O\t1\tAnn\n").Append(Spot(TakeAnn, true, 1));
        b.Append("O\t2\tGray Wolf\n").Append(Spot(Bea.Offset(20, 90, 0), false, 20));
        b.Append("O\t3\tBo\n").Append(Spot(TakeBo, true, 1));
        b.Append("O\t4\tCy\n").Append(Spot(TakeCy, true, 1));
        b.Append("O\t5\tDot\n").Append(Spot(TakeDot, true, 1));
        b.Append("O\t6\tOld Well\n").Append(Spot(TakeDot.Offset(9, 9, 0), true, 1));
        b.Append("O\t7\tEli\n").Append(Spot(TakeEli, true, 1));
        b.Append("O\t8\tFay\n").Append(Spot(TakeFay, true, 1));
        b.Append("O\t9\tGus\n").Append(Spot(TakeGus, true, 1));
        b.Append("O\t10\tHal\n").Append(Spot(TakeHal, true, 1));
        b.Append("O\t11\tCellar Rat\n").Append(Spot(TakeHal.Offset(0, -14, 0), false, 6));
        b.Append("O\t12\tCellar Spider\n").Append(Spot(TakeHal.Offset(-10, -14, 0), false, 4));
        b.Append("O\t13\tIda\n").Append(Spot(TakeIda, true, 1));
        b.Append("O\t14\tHerb\n").Append(Spot(TakeIda.Offset(0, 25, 0), true, 1));
        b.Append("O\t15\tJo\n").Append(Spot(TakeJo, true, 1));
        for (int i = 1; i <= 9; i++)
            b.Append("O\t" + (15 + i) + "\tCrate " + i + "\n").Append(Spot(TakeJo.Offset(-4 * i, 20, 0), true, 1));
        b.Append("O\t25\tGuard\n").Append(Spot(TakeGuardN, true, 1));
        b.Append("O\t26\tNorth Gate\n").Append(Spot(TakeGuardN.Offset(0, -10, 0), true, 1));
        b.Append("O\t27\tSouth Gate\n").Append(Spot(TakeGuardS.Offset(0, -10, 0), true, 1));
        b.Append("O\t28\tKit\n").Append(Spot(TakeKit, true, 1));
        b.Append("O\t29\tLia\n").Append(Spot(TakeLia, true, 1));
        b.Append("O\t30\tTrapdoor\n").Append(Spot(TakeLia.Offset(0, 12, 0), true, 1));
        b.Append("O\t31\tChest\n").Append(Spot(TakeLia.Offset(6, 6, 0), true, 1));
        b.Append("O\t32\tTwin\n").Append(Spot(TakeTwinA, true, 1)).Append(Spot(TakeTwinB, true, 1));
        b.Append("O\t33\tRiddle Stone\n").Append(Spot(TakeTwinA.Offset(0, 12, 0), true, 1));
        b.Append("O\t34\tGuard\n").Append(Spot(TakeGuardS, true, 1));
        b.Append("O\t35\tNed\n").Append(Spot(TakeNed, true, 1));
        b.Append("O\t36\tCrier\n").Append(Spot(TakeCrierA, true, 1)).Append(Spot(TakeCrierB, true, 1));
        // one NPC, one quest; the words are hers alone
        b.Append("Q\t1\tWolf task (Ann)\tk\t0\t0\t72000\t5,000 xp\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Ann to start\t@Wolves have been at my sheep ag\t1\n");
        b.Append("S\tK\t5\t0\t\tKill 5 Gray Wolf\t\t2\n");
        b.Append("S\tT\t0\t0\t\tGo back to Ann\t@You have my thanks, and this.\t1\n");
        // no words on record: whatever he tells you. It can be done again any time
        b.Append("Q\t2\tLetter for Cy\tg\t0\t0\t0\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Bo for Letter\t\t3\n");
        b.Append("S\tG\t1\t701\tLetter\tGive Letter to Cy\t@Ah, word from Bo at last.\t4\n");
        // words that are not told to you alone: something the game says she does
        b.Append("Q\t3\tDot: the lost ring\tt\t0\t0\t-1\tDot's Thanks\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Dot\tDot points at the old well and s\t5\n");
        b.Append("S\tU\t0\t0\t\tUse Old Well\t\t6\n");
        b.Append("S\tT\t0\t0\t\tGo back to Dot\t@My ring! Bless you.\t5\n");
        // the talk is all there is
        b.Append("Q\t4\tEli: a blessing\tt\t0\t0\t0\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Eli\tbows low and blesses you.\t7\n");
        // one talk, two quests on record: one that the talk is all of, one that goes on
        b.Append("Q\t5\tFay: a note\tt\t0\t0\t0\tNote\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Fay\t@Take this note to Gus for me.\t8\n");
        b.Append("Q\t6\tNote for Gus\tg\t0\t0\t3600\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Fay for Note\t@Take this note to Gus for me.\t8\n");
        b.Append("S\tG\t1\t702\tNote\tGive Note to Gus\t@From Fay? Give it here.\t9\n");
        // one talk, three quests that go on with the same step: a longer one first, then two of the same length
        b.Append("Q\t8\tHal: rats and spiders\tk\t0\t0\t72000\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Hal to start\t@Rats in the cellar again. Get r\t10\n");
        b.Append("S\tK\t3\t0\t\tKill 3 Cellar Rat\t\t11\n");
        b.Append("S\tK\t2\t0\t\tKill 2 Cellar Spider\t\t12\n");
        b.Append("S\tT\t0\t0\t\tGo back to Hal\t@Good riddance.\t10\n");
        b.Append("Q\t9\tHal: a rat's tail\tk\t0\t0\t72000\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Hal to start\t@Rats in the cellar again. Get r\t10\n");
        b.Append("S\tK\t3\t0\t\tKill 3 Cellar Rat\t\t11\n");
        b.Append("S\tT\t0\t0\t\tGo back to Hal\t@Good riddance.\t10\n");
        b.Append("Q\t7\tRat task (Hal)\tk\t0\t0\t72000\t1,000 xp\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Hal to start\t@Rats in the cellar again. Get r\t10\n");
        b.Append("S\tK\t3\t0\t\tKill 3 Cellar Rat\t\t11\n");
        b.Append("S\tT\t0\t0\t\tGo back to Hal\t@Good riddance.\t10\n");
        // one talk, quests that go on in two ways (the shorter one comes last)
        b.Append("Q\t10\tHerb for Ida\tg\t0\t0\t0\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Ida\t@I need herbs, and I need hides.\t13\n");
        b.Append("S\tP\t1\t703\tHerb\tPick up Herb\t\t14\n");
        b.Append("S\tG\t1\t703\tHerb\tGive Herb to Ida\t@Fresh. Good.\t13\n");
        b.Append("Q\t12\tHerb Tea for Ida\tg\t0\t0\t0\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Ida\t@I need herbs, and I need hides.\t13\n");
        b.Append("S\tP\t1\t703\tHerb\tPick up Herb\t\t14\n");
        b.Append("S\tM\t1\t705\tHerb Tea\tMake Herb Tea: use Kettle on Herb\t\t\n");
        b.Append("S\tG\t1\t705\tHerb Tea\tGive Herb Tea to Ida\t@Hot. Good.\t13\n");
        b.Append("Q\t11\tHide for Ida\tg\t0\t0\t0\t500 xp\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Ida\t@I need herbs, and I need hides.\t13\n");
        b.Append("S\tG\t1\t704\tHide\tGive Hide to Ida\t@That will do.\t13\n");
        // one talk, nine ways on
        for (int i = 1; i <= 9; i++)
        {
            b.Append("Q\t" + (19 + i) + "\tJo: crate " + i + "\tt\t0\t0\t0\ta title\t\n");
            b.Append("S\tT\t0\t0\t\tTalk to Jo\t@Nine crates, nine errands.\t15\n");
            b.Append("S\tU\t0\t0\t\tUse Crate " + i + "\t\t" + (15 + i) + "\n");
        }
        // two NPCs of one name, each with a quest of its own and no words on record
        b.Append("Q\t13\tGuard: the north gate\tt\t0\t0\t0\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Guard\t\t25\n");
        b.Append("S\tU\t0\t0\t\tUse North Gate\t\t26\n");
        b.Append("Q\t14\tGuard: the south gate\tt\t0\t0\t0\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Guard\t\t34\n");
        b.Append("S\tU\t0\t0\t\tUse South Gate\t\t27\n");
        // up to level 20
        b.Append("Q\t15\tKit: for the young\tt\t0\t20\t0\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Kit\t@Off you go, little one.\t28\n");
        b.Append("S\tU\t0\t0\t\tUse Old Well\t\t6\n");
        // a way to the NPC first
        b.Append("Q\t16\tLia: the cellar chest\tt\t0\t0\t0\ta title\t\n");
        b.Append("S\tU\t0\t0\t\tUse Trapdoor\t\t30\n");
        b.Append("S\tT\t0\t0\t\tTalk to Lia\t@You made it down here. Good.\t29\n");
        b.Append("S\tC\t0\t0\t\tOpen Chest\t\t31\n");
        // an NPC the table has at two places a few steps apart
        b.Append("Q\t17\tTwin: a riddle\tt\t0\t0\t0\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Twin\t@Answer me this, traveler.\t32\n");
        b.Append("S\tU\t0\t0\t\tUse Riddle Stone\t\t33\n");
        // the words that end one quest begin the next; and a longer quest has both in it
        b.Append("Q\t18\tNed: first errand\tt\t0\t0\t0\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Ned\t@I have two errands for you.\t35\n");
        b.Append("S\tU\t0\t0\t\tUse Crate 1\t\t16\n");
        b.Append("S\tT\t0\t0\t\tGo back to Ned\t@Well done. Now for the second.\t35\n");
        b.Append("Q\t19\tNed: second errand\tt\t0\t0\t0\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Ned\t@Well done. Now for the second.\t35\n");
        b.Append("S\tU\t0\t0\t\tUse Crate 2\t\t17\n");
        b.Append("Q\t29\tNed: both errands\tt\t0\t0\t0\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Ned\t@I have two errands for you.\t35\n");
        b.Append("S\tU\t0\t0\t\tUse Crate 1\t\t16\n");
        b.Append("S\tT\t0\t0\t\tGo back to Ned\t@Well done. Now for the second.\t35\n");
        b.Append("S\tU\t0\t0\t\tUse Crate 2\t\t17\n");
        b.Append("S\tT\t0\t0\t\tGo back to Ned\t@That is all. My thanks.\t35\n");
        // one quest, and two NPCs of one name who both have it
        b.Append("Q\t30\tCrier: the news\tt\t0\t0\t0\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Crier\t@Hear ye, hear ye! News from the\t36\n");
        b.Append("S\tU\t0\t0\t\tUse Crate 3\t\t18\n");
        // a quest that begins with something to get: no talk hands it out
        b.Append("Q\t31\tFang for Cy\tg\t0\t0\t0\ta title\t\n");
        b.Append("S\tL\t1\t706\tFang\tLoot Fang from Gray Wolf\t\t2\n");
        b.Append("S\tG\t1\t706\tFang\tGive Fang to Cy\t@A fine fang.\t4\n");
        return b.ToString();
    }

    /// <summary>
    /// An engine on the hand-out table, every one of its NPCs in sight, you among them, and one look taken:
    /// with /wp autostart on, the way 1.14 came. (As it comes since 1.15: OfferEngine.)
    /// </summary>
    static Engine TakeEngine(out FakeGame g, out FakeDrawer d, out int t, out QuestTable table)
    {
        Engine e = OfferEngine(out g, out d, out t, out table);
        e.Settings.AutoStart = true;
        return e;
    }

    /// <summary>The same engine as it comes: a quest that an NPC hands you is shown, and starts at a click.</summary>
    static Engine OfferEngine(out FakeGame g, out FakeDrawer d, out int t, out QuestTable table)
    {
        Engine e = RouteEngine(MiniWorld(null), out g, out d);
        string text = TakeQuestText();
        table = QuestTable.Parse(new StringReader(text));
        e.SetQuests(table);
        e.SetQuestTies(QuestTies.Parse(new StringReader(text)));
        e.Settings.Routes = false;          // straight markers: the fast way has its own tests
        utcNow = T0;
        g.Me = Bea.Offset(0, -6, 0);
        g.Npc(101, "Ann", TakeAnn);
        g.Npc(103, "Bo", TakeBo);
        g.Npc(104, "Cy", TakeCy);
        g.Npc(105, "Dot", TakeDot);
        g.Npc(107, "Eli", TakeEli);
        g.Npc(108, "Fay", TakeFay);
        g.Npc(109, "Gus", TakeGus);
        g.Npc(110, "Hal", TakeHal);
        g.Npc(113, "Ida", TakeIda);
        g.Npc(115, "Jo", TakeJo);
        g.Npc(134, "Guard", TakeGuardS);
        g.Npc(125, "Guard", TakeGuardN);
        g.Npc(128, "Kit", TakeKit);
        g.Npc(129, "Lia", TakeLia);
        g.Npc(132, "Twin", TakeTwinA.Offset(3, 0, 0));
        g.Npc(135, "Ned", TakeNed);
        g.Npc(136, "Crier", TakeCrierA);
        g.Npc(137, "Crier", TakeCrierB);
        t = Run(e, 1000, 1300);
        g.Chat.Clear();
        return e;
    }

    /// <summary>The quests that can be had from the NPCs in sight, as the last look has them: "Ann:1 Bo:2 ...", in the look's order.</summary>
    static string Opens(Engine e)
    {
        List<string> l = new List<string>();
        foreach (Engine.NpcOpen o in e.NpcOpens) l.Add(o.Name + ":" + o.Quest.Id.ToString(CultureInfo.InvariantCulture));
        return string.Join(" ", l.ToArray());
    }

    /// <summary>Runs on until the game has just been asked about the NPCs around: the next look by the clock is a second off.</summary>
    static int JustLooked(Engine e, FakeGame g, int t)
    {
        int looks = g.NpcLooks;
        while (g.NpcLooks == looks) t = Run(e, t + 16, 50);
        return t;
    }

    static void QuestTakeTests()
    {
        section = "quest: handed out by an NPC, /wp autostart on (1.14)";
        Engine.UtcSource realClock = Engine.UtcClock;
        Engine.UtcClock = delegate { return utcNow; };
        try { QuestTakeBody(); }
        finally { Engine.UtcClock = realClock; }
    }

    static void QuestTakeBody()
    {
        FakeGame g; FakeDrawer d; int t, mark;
        QuestTable table;
        Engine e = TakeEngine(out g, out d, out t, out table);
        Check("the talks a quest begins with: the first thing it asks of you, when that is a talk; a way there may come before it",
            Engine.TalkOf(table.ById(1)) == 0 && Engine.TalkOf(table.ById(16)) == 1 && Engine.TalkOf(table.ById(4)) == 0);
        Quest handIn = Parsed("O\t1\tBea\n" + Spot(Bea, true, 1) + "Q\t1\tFang for Bea\tg\t0\t0\t0\ta title\t\nS\tG\t1\t601\tFang\tGive Fang to Bea\t\t1\nS\tT\t0\t0\t\tTalk to Bea\t\t1\n").ById(1);
        Quest wayOnly = Parsed("O\t1\tBea\n" + Spot(Bea, true, 1) + "Q\t1\tA walk\to\t0\t0\t0\ta title\t\nS\tU\t0\t0\t\tUse Door\t\t1\n").ById(1);
        Quest comeBack = Parsed("O\t1\tBea\n" + Spot(Bea, true, 1) + "Q\t1\tBea at the end of the way\tt\t0\t0\t0\ta title\t\nS\tU\t0\t0\t\tUse Door\t\t1\nS\tT\t0\t0\t\tTalk to Bea\t\t1\n").ById(1);
        Check("...none where a quest begins with a hand-in, asks nothing of you, or has its one talk at the end of the way (that NPC is where the reward waits)",
            Engine.TalkOf(handIn) == -1 && Engine.TalkOf(wayOnly) == -1 && Engine.TalkOf(comeBack) == -1);
        Check("what can be had from the NPCs in sight: every quest that begins with a talk to one of them and is for you (not Kit's: up to level 20). An NPC the table has at two places has its quest once; two NPCs who have the same quest have it each",
            Opens(e) == AllOpen, Opens(e));
        Check("...a quest that begins with something to get is not among them", Engine.TalkOf(table.ById(31)) == -1);
        Check("...each with the NPC's id, its name as the game shows it, how far it stands, and the talk", e.NpcOpens[0].Id == 101 && e.NpcOpens[0].Name == "Ann" && e.NpcOpens[0].Step == 0
            && Math.Abs(e.NpcOpens[0].Away - Math.Sqrt(20 * 20 + 6 * 6)) < 1e-6 && e.NpcOpens[23].Id == 129 && e.NpcOpens[23].Step == 1, e.NpcOpens[0].Away.ToString());
        Check("a ! over each of them (Ann's gray: 5,000 xp is little at level 126)", NpcAt(d.Last, TakeAnn) == "bang_gray" && NpcAt(d.Last, TakeHal) == "bang" && NpcAt(d.Last, TakeKit) == ""
            && NpcAt(d.Last, TakeCy) == "", NpcKeysOf(d.Last));

        // ---- lines that are not the hand-over
        e.ChatLine("AnotherPlayer tells you, \"Wolves have been at my sheep again.\"\n");
        e.ChatLine("Ann tells you, \"Lovely weather.\"\n");
        e.ChatLine("Ann says, \"Wolves have been at my sheep again.\"\n");
        e.ChatLine("You say, \"Dot points at the old well and sighs.\"\n");
        e.ChatLine("You tell Dot, \"Dot points at the old well and sighs.\"\n");
        e.ChatLine("You shout, \"Dot points at the old well and sighs.\"\n");
        e.ChatLine("[WP] Dot points at the old well and sighs.\n");
        const string DotDoes = "Dot points at the old well and sighs.";
        e.ChatLine(DotDoes + new string('.', 4001 - DotDoes.Length));
        e.ChatLine("");
        e.ChatLine(null);
        e.ChatLine("Kit tells you, \"Off you go, little one.\"\n");
        e.ChatLine("AnotherPlayer says, \"Dot points at the old well and sighs.\"\n");
        e.ChatLine("AnotherPlayer tells you, \"Dot points at the old well and sighs.\"\n");
        e.ChatLine("AnotherPlayer Dot points at the old well and sighs.\n");
        e.ChatLine("[Trade] AnotherPlayer says, \"Eli bows low and blesses you.\"\n");
        e.ChatLine("AnotherPlayer bows low and blesses you.\n");
        e.ChatLine("Elite Guard bows low and blesses you.\n");
        e.ChatLine("Eli\tbows low and blesses you.\n");
        t = Run(e, t + 16, 1300);
        Check("her words from somebody else, other words from her, her words said aloud, what you say yourself, the plugin's own lines, a line too long to be one, the words of a quest that is not for you: nothing",
            e.Quest == null && g.Chat.Count == 0 && Opens(e) == AllOpen && !e.NpcTook(table.ById(1)) && !e.NpcTook(table.ById(3)) && !e.NpcTook(table.ById(15)), Since(g, 0) + Opens(e));
        Check("...words that are not told to you alone, when a player says them, tells them to you or acts them out (a line with that player's name in front): nothing",
            !e.NpcTook(table.ById(3)) && !e.NpcTook(table.ById(4)));

        // ---- one NPC, one quest
        t = JustLooked(e, g, t);
        int looks = g.NpcLooks;
        mark = g.Chat.Count;
        Check("the game's line stays the game's", !e.ChatLine(AnnSays));
        Check("Ann says what she says as she hands her task out: it starts, at the step after the talk", e.Quest != null && e.Quest.Id == 1 && e.QuestStepIndex == 1 && e.QuestFollowed
            && e.HasTarget && e.Target.Name == "Gray Wolf", e.Quest == null ? "none" : e.Quest.Id + " " + e.QuestStepIndex);
        Check("chat says who gave it (and, the first time, how to switch that off), then the quest as ever", g.Chat.Count == mark + 6
            && g.Chat[mark] == "[WP] Ann gave you a quest." + TakeHint
            && g.Chat[mark + 1] == "[WP] Quest: Wolf task (Ann). Reward: 5,000 xp. Again after 20 hours." && g.Chat[mark + 2] == "[WP] 1. Talk to Ann to start"
            && g.Chat[mark + 3] == "[WP] 2. Kill 5 Gray Wolf" && g.Chat[mark + 4] == "[WP] 3. Go back to Ann"
            && g.Chat[mark + 5].StartsWith("[WP] Step 2 of 3: Kill 5 Gray Wolf. Around ", StringComparison.Ordinal), Since(g, mark));
        Check("it is yours now: not one of the quests that can be had any more, at once", e.NpcTook(table.ById(1)) && Opens(e) == AllOpen.Substring(6), Opens(e));
        t = Run(e, t + 16, 300);
        Check("...and her ! goes at the next pass, not a second later", NpcAt(d.Last, TakeAnn) == "" && NpcAt(d.Last, TakeHal) == "bang" && g.NpcLooks == looks + 1, NpcKeysOf(d.Last) + " " + (g.NpcLooks - looks));
        mark = g.Chat.Count;
        e.ChatLine(AnnSays);
        Check("she says it again: nothing more", g.Chat.Count == mark && e.QuestStepIndex == 1);
        Check("nothing was sent to the server", g.Typed.Count == 0);

        // ---- another one while you follow that: the new one starts, with a way back
        mark = g.Chat.Count;
        e.ChatLine("Bo tells you, \"Morning.\"\n");
        Check("Bo's has no words on record: whatever he tells you starts it. No hint a second time; the quest you were on is a click away",
            e.Quest.Id == 2 && e.QuestStepIndex == 1 && g.Chat[mark] == "[WP] Bo gave you a quest. You were on <Tell:IIDString:" + Engine.LinkId + ":R1.1>Wolf task (Ann)</Tell>, step 2 of 3: click it to go back."
            && g.Chat[mark + 1] == "[WP] Quest: Letter for Cy. Reward: a title." && SaidSince(g, mark, "[WP] Step 2 of 2: Give Letter to Cy. At "), Since(g, mark));
        mark = g.Chat.Count;
        e.Click("R1.1");
        Check("a click on it: back on Ann's task where you were", e.Quest.Id == 1 && e.QuestStepIndex == 1 && SaidSince(g, mark, "[WP] Quest: Wolf task (Ann).")
            && SaidSince(g, mark, "[WP] Step 2 of 3: Kill 5 Gray Wolf."), Since(g, mark));
        mark = g.Chat.Count;
        e.Click("R1.2");
        Check("...the link has the step in it", e.QuestStepIndex == 2 && SaidSince(g, mark, "[WP] Step 3 of 3: Go back to Ann."), Since(g, mark));
        e.Click("R1.0");
        Check("...the first step too", e.Quest.Id == 1 && e.QuestStepIndex == 0);
        mark = g.Chat.Count;
        foreach (string bad in new string[] { "R", "R1", "R1.", "R.1", "R1.3", "R99.0", "R-1.0", "R1.-1", "R1.1x", "Rx.1", "R 1.1", "R1,1", "R0.0" }) e.Click(bad);
        Check("a link that names no quest, no step, or a step the quest doesn't have: nothing", e.Quest.Id == 1 && e.QuestStepIndex == 0 && g.Chat.Count == mark, Since(g, mark));
        e.Click("R2.1");
        Check("(back on Bo's letter)", e.Quest.Id == 2 && e.QuestStepIndex == 1);
        FakeGame g0; FakeDrawer d0;
        Engine e0 = RouteEngine(MiniWorld(null), out g0, out d0);
        e0.Click("R1.1");
        Check("with no quest table at all, such a link does nothing", e0.Quest == null && g0.Chat.Count == 0);

        // ---- finished: can it be had again any time?
        t = Run(e, t + 16, 1300);
        Check("Bo's ! is gone as well", NpcAt(d.Last, TakeBo) == "" && e.NpcTook(table.ById(2)));
        mark = g.Chat.Count;
        e.ChatLine("You give Cy Letter.\n");
        t = Run(e, t + 16, 1300);
        Check("the letter handed in: that quest can be done again any time, so Bo has his ! again", e.Quest == null && SaidSince(g, mark, "That was the last step of Letter for Cy.")
            && !e.NpcTook(table.ById(2)) && NpcAt(d.Last, TakeBo) == "bang", Since(g, mark) + NpcKeysOf(d.Last));
        e.Click("R1.2");
        mark = g.Chat.Count;
        e.ChatLine("Ann tells you, \"You have my thanks, and this.\"\n");
        t = Run(e, t + 16, 1300);
        Check("Ann's task done (again after 20 hours): it stays hers to give later, no ! until your quest list says more", e.Quest == null
            && SaidSince(g, mark, "That was the last step of Wolf task (Ann).") && e.NpcTook(table.ById(1)) && NpcAt(d.Last, TakeAnn) == "", Since(g, mark) + NpcKeysOf(d.Last));

        // ---- your quest list takes over where it can
        Feed(e, QLine("somethingelse", 1, utcNow - 50, "Something else", -1, 0));
        t = Run(e, t + 16, Engine.TrackQuietMs + 1300);
        Check("a quest list with nothing about her task: still no !", e.NpcTook(table.ById(1)) && NpcAt(d.Last, TakeAnn) == "");
        Feed(e, QLine("wolfwait", 1, utcNow - 50, "Wolf task wait", -1, 72000));
        t = Run(e, t + 16, Engine.TrackQuietMs + 1300);
        Check("the list has its timer running: from here on the list says when it is open again", !e.NpcTook(table.ById(1)) && NpcAt(d.Last, TakeAnn) == "");
        utcNow += 72001;
        t = Run(e, t + 16, 1300);
        Check("...twenty hours on: her ! again", NpcAt(d.Last, TakeAnn) == "bang_gray", NpcKeysOf(d.Last));
        e.ChatLine(AnnSays);
        Check("(taken again)", e.Quest.Id == 1 && e.NpcTook(table.ById(1)));
        Feed(e, QLine("wolfwait", 1, utcNow - 72100, "Wolf task wait", -1, 72000));
        t = Run(e, t + 16, Engine.TrackQuietMs + 1300);
        Check("a list read while it is under way, with the old timer run out: that says nothing about now, no !", e.NpcTook(table.ById(1)) && NpcAt(d.Last, TakeAnn) == "");
        Feed(e, QLine("wolfkillcount", 2, utcNow - 5, "Wolf Kill Task", 5, 0));
        t = Run(e, t + 16, Engine.TrackQuietMs + 1300);
        Check("the list has its kill count: the list's to tell", !e.NpcTook(table.ById(1)) && NpcAt(d.Last, TakeAnn) == "");
        e.Command("quest clear");
        Check("nothing was sent to the server", g.Typed.Count == 0);

        // ---- the next character
        e.ChatLine("Dot points at the old well and sighs.\n");
        Check("words the game says of an NPC, not told to you alone: taken as they come", e.Quest != null && e.Quest.Id == 3 && e.QuestStepIndex == 1 && e.NpcTook(table.ById(3)));
        e.Command("quest next");
        e.ChatLine("Dot tells you, \"My ring! Bless you.\"\n");
        t = Run(e, t + 16, 1300);
        Check("her quest done, and it is one to be done once: no ! again", e.Quest == null && e.NpcTook(table.ById(3)) && NpcAt(d.Last, TakeDot) == "", NpcKeysOf(d.Last));
        mark = g.Chat.Count;
        e.Logoff();
        e.Tracker.Set(new List<QuestFlag>(), utcNow);
        e.TrackerChanged();
        t = Run(e, t + 16, 1300);
        Check("logged off: what was handed out is forgotten with the character, every ! is back", !e.NpcTook(table.ById(3)) && Opens(e) == AllOpen && NpcAt(d.Last, TakeDot) == "bang", Opens(e));
        mark = g.Chat.Count;
        e.ChatLine("DOT POINTS AT THE OLD WELL AND SIGHS.\n");
        Check("the next character is told the hint once as well (capitals don't matter)", e.Quest.Id == 3 && g.Chat[mark] == "[WP] Dot gave you a quest." + TakeHint, Since(g, mark));
        e.Command("quest clear");
        e.Logoff();
        t = Run(e, t + 16, 1300);
        e.ChatLine(DotDoes + new string('.', 4000 - DotDoes.Length));
        Check("(a line of 4,000 letters is still a line)", e.Quest != null && e.Quest.Id == 3);
        e.Command("quest clear");

        // ---- the talk is all there is
        mark = g.Chat.Count;
        e.ChatLine("Eli bows low and blesses you.\n");
        t = Run(e, t + 16, 300);
        Check("a quest that the talk is all of: nothing to start, nothing said; its ! goes", e.Quest == null && g.Chat.Count == mark && e.NpcTook(table.ById(4)) && NpcAt(d.Last, TakeEli) == "", Since(g, mark));
        e.Logoff();
        t = Run(e, t + 16, 1300);
        e.ChatLine("BOWS low and blesses you.\n");
        Check("(the game's line may begin with the words themselves, with no name in front)", e.NpcTook(table.ById(4)));
        e.Logoff();
        t = Run(e, t + 16, 1300);
        e.Command("quest eli");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Eli bows low and blesses you.\n");
        t = Run(e, t + 16, 300);
        Check("the same quest picked and followed: the talk is its last step, and it stays handed out all the same (it can be done again any time, but the talk has just happened)",
            e.Quest == null && Said(g, mark) == "[WP] That was the last step of Eli: a blessing.\n" && e.NpcTook(table.ById(4)) && NpcAt(d.Last, TakeEli) == "", Said(g, mark));
        e.Logoff();
        t = Run(e, t + 16, 1300);
        e.Command("quest eli");
        e.Command("here");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Eli bows low and blesses you.\n");
        t = Run(e, t + 16, 300);
        Check("...and picked but on hold: the same", e.Quest == null && SaidSince(g, mark, "[WP] That was the last step of Eli: a blessing.") && e.NpcTook(table.ById(4))
            && NpcAt(d.Last, TakeEli) == "", Said(g, mark));
        e.Command("clear");

        // ---- one talk, two quests on record
        mark = g.Chat.Count;
        e.ChatLine("Fay tells you, \"Take this note to Gus for me.\"\n");
        Check("one that the talk is all of and one that goes on: the one that goes on starts, and it is the only one", e.Quest.Id == 6 && e.QuestStepIndex == 1
            && g.Chat[mark] == "[WP] Fay gave you a quest." + TakeHint && e.NpcTook(table.ById(5)) && e.NpcTook(table.ById(6)), Since(g, mark));
        e.Command("quest clear");

        // ---- one talk, three quests that go on the same way
        mark = g.Chat.Count;
        e.ChatLine(HalSays);
        Check("three quests begin with Hal's words and go on with the same step: the plainest starts (the fewest steps; of two with as many, the lower number), and chat says there are more",
            e.Quest.Id == 7 && e.QuestStepIndex == 1
            && g.Chat[mark] == "[WP] Hal gave you a quest. It is the plainest of 3 on record that begin with this talk (/wp quest hal finds the others)."
            && e.NpcTook(table.ById(7)) && e.NpcTook(table.ById(8)) && e.NpcTook(table.ById(9)), Since(g, mark));
        t = Run(e, t + 16, 300);
        Check("...his ! is gone: the talk has happened, whatever it handed out", NpcAt(d.Last, TakeHal) == "");
        e.Command("quest clear");

        // ---- one talk, two ways on
        mark = g.Chat.Count;
        e.ChatLine(IdaSays);
        Check("Ida's words begin three quests that go on in two ways: nothing starts; the plainest of each way is listed, the one with fewer steps first", e.Quest == null
            && g.Chat.Count == mark + 3 && g.Chat[mark] == "[WP] That talk with Ida begins 2 quests on record. Click one, or /wp quest 1:"
            && g.Chat[mark + 1] == "[WP] 1. <Tell:IIDString:" + Engine.LinkId + ":Q11>Hide for Ida</Tell> (2 steps: 500 xp)"
            && g.Chat[mark + 2] == "[WP] 2. <Tell:IIDString:" + Engine.LinkId + ":Q10>Herb for Ida</Tell> (3 steps: a title)", Since(g, mark));
        Check("...they are the window's list too, each with the step after the talk", e.QuestResults.Count == 2 && e.QuestResults[0].Quest.Id == 11 && e.QuestResults[0].Step == 1
            && e.QuestResults[1].Quest.Id == 10 && e.QuestResults[1].Step == 1 && e.QuestResults[0].Counter == "");
        Check("...all three are taken", e.NpcTook(table.ById(10)) && e.NpcTook(table.ById(11)) && e.NpcTook(table.ById(12)));
        mark = g.Chat.Count;
        e.Click("Q10");
        Check("a click on one: it starts at the step after the talk", e.Quest.Id == 10 && e.QuestStepIndex == 1 && SaidSince(g, mark, "[WP] Step 2 of 3: Pick up Herb. At "), Since(g, mark));
        e.Command("quest 1");
        Check("/wp quest 1 picks the first", e.Quest.Id == 11 && e.QuestStepIndex == 1);
        mark = g.Chat.Count;
        e.ChatLine(IdaSays);
        Check("she says it again: no second list", g.Chat.Count == mark && e.Quest.Id == 11);

        // ---- one talk, nine ways on, while you follow something else
        mark = g.Chat.Count;
        e.ChatLine("Jo tells you, \"Nine crates, nine errands. Pick one.\"\n");
        Check("nine ways on: the first eight listed; the quest you follow stays", e.Quest.Id == 11 && e.QuestStepIndex == 1 && g.Chat.Count == mark + 9
            && g.Chat[mark] == "[WP] That talk with Jo begins 9 quests on record. Here are the first 8. Click one, or /wp quest 1:"
            && g.Chat[mark + 1] == "[WP] 1. <Tell:IIDString:" + Engine.LinkId + ":Q20>Jo: crate 1</Tell> (2 steps: a title)"
            && g.Chat[mark + 8] == "[WP] 8. <Tell:IIDString:" + Engine.LinkId + ":Q27>Jo: crate 8</Tell> (2 steps: a title)" && e.NpcTook(table.ById(28)), Since(g, mark));
        mark = g.Chat.Count;
        e.ChatLine("Jo tells you, \"Nine crates, nine errands. Pick one.\"\n");
        Check("he says it again right away, before the NPCs are looked at again: no second list", g.Chat.Count == mark && Opens(e).IndexOf("Jo:", StringComparison.Ordinal) < 0, Since(g, mark));
        e.Command("quest clear");
        Check("nothing was sent to the server", g.Typed.Count == 0);

        // ---- two NPCs of one name
        g.Me = TakeGuardS.Offset(0, 3, 0);
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Guard tells you, \"Halt.\"\n");
        Check("two guards in sight, each with a quest of his own and no words on record: the one you stand next to is the one who spoke", e.Quest != null && e.Quest.Id == 14
            && g.Chat[mark] == "[WP] Guard gave you a quest." && e.NpcTook(table.ById(14)) && !e.NpcTook(table.ById(13)), Since(g, mark));
        e.Command("quest clear");
        e.Logoff();
        g.Me = TakeGuardN.Offset(20, 0, 0);
        t = Run(e, t + 16, 1300);
        Check("(you stand as far from the one as from the other, and both have their quests)", Opens(e).IndexOf("Guard:14 Guard:13", StringComparison.Ordinal) > 0
            && e.NpcOpens.Find(delegate(Engine.NpcOpen o) { return o.Id == 125; }).Away == e.NpcOpens.Find(delegate(Engine.NpcOpen o) { return o.Id == 134; }).Away, Opens(e));
        e.ChatLine("Guard tells you, \"Halt.\"\n");
        Check("...then the one with the lower id counts as the one who spoke, whichever the game lists first", e.Quest != null && e.Quest.Id == 13 && !e.NpcTook(table.ById(14)));
        e.Command("quest clear");

        // ---- two NPCs of one name who have the same quest
        g.Me = Bea.Offset(0, -6, 0);
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Crier tells you, \"Hear ye, hear ye! News from the capital.\"\n");
        Check("two criers who both have the one quest: it starts once, and neither has it to give any more", e.Quest != null && e.Quest.Id == 30
            && g.Chat[mark].StartsWith("[WP] Crier gave you a quest.", StringComparison.Ordinal) && g.Chat[mark].IndexOf("plainest", StringComparison.Ordinal) < 0
            && Opens(e).IndexOf("Crier", StringComparison.Ordinal) < 0, Since(g, mark) + Opens(e));
        t = Run(e, t + 16, 300);
        Check("...no ! over either", NpcAt(d.Last, TakeCrierA) == "" && NpcAt(d.Last, TakeCrierB) == "", NpcKeysOf(d.Last));
        e.Command("quest clear");

        // ---- an NPC the table has at two places
        g.Me = Bea.Offset(0, -6, 0);
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Twin tells you, \"Answer me this, traveler.\"\n");
        Check("an NPC standing between two of the table's places for it: one quest, not the plainest of two", e.Quest.Id == 17 && g.Chat[mark] == "[WP] Twin gave you a quest.", Since(g, mark));
        e.Command("quest clear");
        Check("nothing was sent to the server", g.Typed.Count == 0);
    }

    /// <summary>The quest you follow and what an NPC hands out: which of them a line belongs to.</summary>
    static void QuestTakeFollowTests()
    {
        section = "quest: handed out while you follow one, /wp autostart on (1.14)";
        Engine.UtcSource realClock = Engine.UtcClock;
        Engine.UtcClock = delegate { return utcNow; };
        try { QuestTakeFollowBody(); }
        finally { Engine.UtcClock = realClock; }
    }

    static void QuestTakeFollowBody()
    {
        FakeGame g; FakeDrawer d; int t, mark;
        QuestTable table;
        Engine e = TakeEngine(out g, out d, out t, out table);

        // ---- the quest you follow is at this very talk
        e.Command("quest wolf task");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine(AnnSays);
        Check("you follow Ann's task and stand at its first step: her words tick that step off, as ever, and that is all", e.Quest.Id == 1 && e.QuestStepIndex == 1
            && g.Chat.Count == mark + 1 && g.Chat[mark].StartsWith("[WP] Step 2 of 3: Kill 5 Gray Wolf.", StringComparison.Ordinal), Since(g, mark));
        Check("...the talk has happened all the same: taken", e.NpcTook(table.ById(1)));
        e.Command("quest clear");

        // ---- on your way to the talk
        e.Command("quest cellar chest");
        t = Run(e, t + 16, 1300);
        Check("(Lia's quest begins with a way down; you are at its first step)", e.Quest.Id == 16 && e.QuestStepIndex == 0);
        mark = g.Chat.Count;
        e.ChatLine("Lia tells you, \"You made it down here. Good.\"\n");
        Check("the quest you follow, and its talk comes before you ticked the way there off: it goes on from the talk, with nothing started anew", e.Quest.Id == 16 && e.QuestStepIndex == 2
            && g.Chat.Count == mark + 1 && g.Chat[mark].StartsWith("[WP] Step 3 of 3: Open Chest.", StringComparison.Ordinal), Since(g, mark));
        e.Command("quest clear");
        e.Logoff();
        t = Run(e, t + 16, 1300);

        // ---- on hold
        e.Command("quest cellar chest");
        e.Command("here");
        Check("(the quest on hold: you marked something of your own)", e.Quest.Id == 16 && !e.QuestFollowed && e.HasTarget && e.Target.Name == "Here");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Lia tells you, \"You made it down here. Good.\"\n");
        Check("a quest on hold whose talk happens: it is followed again, from the step after", e.Quest.Id == 16 && e.QuestFollowed && e.QuestStepIndex == 2 && e.Target.Name == "Chest"
            && !SaidSince(g, mark, "gave you a quest"), Since(g, mark));
        e.Command("quest clear");
        e.Logoff();
        t = Run(e, t + 16, 1300);

        // ---- past the talk by hand since the last look
        t = JustLooked(e, g, t);
        e.Command("quest cellar chest");
        e.Command("quest next");
        e.Command("quest next");
        Check("(stepped past Lia's talk by hand, with no look at the NPCs in between)", e.QuestStepIndex == 2 && Opens(e).IndexOf("Lia:16", StringComparison.Ordinal) > 0);
        e.Command("quest back");
        e.Command("quest next");
        mark = g.Chat.Count;
        e.ChatLine("Lia tells you, \"You made it down here. Good.\"\n");
        Check("her words after that: the quest stays where you put it", e.Quest.Id == 16 && e.QuestStepIndex == 2 && g.Chat.Count == mark, Since(g, mark));
        e.Command("quest clear");
        e.Logoff();
        t = Run(e, t + 16, 1300);

        // ---- the NPC of the quest you follow says its opening words again
        e.Command("quest rat task");
        e.Command("quest next");
        t = Run(e, t + 16, 1300);
        Check("(you follow Hal's rat task, past the talk, without his having said a word: his two other quests can still be had)", e.Quest.Id == 7 && e.QuestStepIndex == 1
            && Opens(e).IndexOf("Hal:8 Hal:9 Ida", StringComparison.Ordinal) > 0 && Opens(e).IndexOf("Hal:7", StringComparison.Ordinal) < 0, Opens(e));
        mark = g.Chat.Count;
        e.ChatLine(HalSays);
        Check("Hal says his opening words while you are on a quest that began with them: he is saying them again, nothing new starts", e.Quest.Id == 7 && e.QuestStepIndex == 1
            && g.Chat.Count == mark, Since(g, mark));
        Check("...the other two count as handed out", e.NpcTook(table.ById(8)) && e.NpcTook(table.ById(9)));
        e.Logoff();
        e.Command("quest rat task");
        t = Run(e, t + 16, 1300);
        e.Command("here");
        t = Run(e, t + 16, 1300);
        Check("(the same quest, at its talk and on hold)", e.Quest.Id == 7 && e.QuestStepIndex == 0 && !e.QuestFollowed);
        mark = g.Chat.Count;
        e.ChatLine(HalSays);
        Check("on hold at the talk: the quest you picked is the one, not the plainest", e.Quest.Id == 7 && e.QuestFollowed && e.QuestStepIndex == 1 && !SaidSince(g, mark, "gave you a quest"), Since(g, mark));
        e.Command("quest clear");
        e.Logoff();
        t = Run(e, t + 16, 1300);

        // the line that ends the quest you follow begins the next one
        e.Command("quest ned: first errand");
        e.Command("quest next");
        e.Command("quest next");
        t = Run(e, t + 16, 1300);
        Check("(you follow Ned's first errand, at its last step: back to Ned)", e.Quest.Id == 18 && e.QuestStepIndex == 2);
        mark = g.Chat.Count;
        e.ChatLine("Ned tells you, \"Well done. Now for the second.\"\n");
        Check("the words that end the quest you follow are the ones his next quest begins with: the one ends, the next starts", e.Quest != null && e.Quest.Id == 19 && e.QuestStepIndex == 1
            && g.Chat[mark] == "[WP] That was the last step of Ned: first errand." && g.Chat[mark + 1] == "[WP] Ned gave you a quest." + TakeHint, Since(g, mark));
        e.Command("quest clear");
        e.Logoff();
        t = Run(e, t + 16, 1300);
        // ...but a quest you follow that goes on with those words keeps the line to itself
        e.Command("quest ned: both errands");
        e.Command("quest next");
        e.Command("quest next");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Ned tells you, \"Well done. Now for the second.\"\n");
        Check("the same words in the middle of a longer quest you follow: it goes on, and his other quest that begins with them doesn't start over it", e.Quest.Id == 29 && e.QuestStepIndex == 3
            && g.Chat.Count == mark + 1 && g.Chat[mark].StartsWith("[WP] Step 4 of 5: Use Crate 2.", StringComparison.Ordinal), Since(g, mark));
        Check("...that one counts as handed out", e.NpcTook(table.ById(19)));
        e.Command("quest clear");
        e.Logoff();
        t = Run(e, t + 16, 1300);

        // a quest that no talk hands out, and somebody hands you another
        e.Command("quest fang for cy");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Bo tells you, \"Morning.\"\n");
        Check("you follow a quest that begins with something to get, and Bo hands his out: it starts", e.Quest.Id == 2
            && g.Chat[mark] == "[WP] Bo gave you a quest. You were on <Tell:IIDString:" + Engine.LinkId + ":R31.0>Fang for Cy</Tell>, step 1 of 2: click it to go back." + TakeHint, Since(g, mark));
        e.Command("quest clear");
        e.Logoff();
        t = Run(e, t + 16, 1300);

        // a quest of another NPC's, past its own talk: Hal's words are news
        e.Command("quest wolf task");
        e.Command("quest next");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine(HalSays);
        Check("on Ann's task, past her talk, and Hal hands his out: it starts", e.Quest.Id == 7 && g.Chat[mark].StartsWith("[WP] Hal gave you a quest. It is the plainest of 3", StringComparison.Ordinal)
            && g.Chat[mark].IndexOf("You were on <Tell:IIDString:" + Engine.LinkId + ":R1.1>Wolf task (Ann)</Tell>, step 2 of 3: click it to go back." + TakeHint, StringComparison.Ordinal) > 0, Since(g, mark));
        e.Command("quest clear");
        e.Logoff();
        t = Run(e, t + 16, 1300);
        // on hold, past its talk
        e.Command("quest rat task");
        e.Command("quest next");
        e.Command("here");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine(HalSays);
        Check("a quest on hold, past its talk, and its NPC says the opening words: you are not following it, so what he hands out starts", e.Quest.Id == 9 && e.QuestFollowed
            && g.Chat[mark].StartsWith("[WP] Hal gave you a quest. It is the plainest of 2 on record that begin with this talk (/wp quest hal finds the others). You were on <Tell:IIDString:" + Engine.LinkId + ":R7.1>Rat task (Hal)</Tell>, step 2 of 3", StringComparison.Ordinal),
            Since(g, mark));
        e.Command("quest clear");
        e.Logoff();
        t = Run(e, t + 16, 1300);
        Check("nothing was sent to the server", g.Typed.Count == 0);

        // ---- your quest list says a quest is under way or waiting: it can't be had, so its words start nothing
        Feed(e, QLine("wolfkillcount", 1, utcNow - 5, "Wolf Kill Task", 5, 0), QLine("notewait", 1, utcNow - 5, "Note wait", -1, 3600));
        t = Run(e, t + 16, Engine.TrackQuietMs + 1300);
        mark = g.Chat.Count;
        e.ChatLine(AnnSays);
        Check("Ann's task is under way by your quest list: no ! over her, and her words start nothing", e.Quest == null && g.Chat.Count == mark && NpcAt(d.Last, TakeAnn) == ""
            && Opens(e).IndexOf("Ann", StringComparison.Ordinal) < 0, Opens(e));
        e.ChatLine("Fay tells you, \"Take this note to Gus for me.\"\n");
        Check("the note for Gus is on its timer: Fay's words hand out her other quest alone, and that one is done with the talk", e.Quest == null && g.Chat.Count == mark
            && e.NpcTook(table.ById(5)) && !e.NpcTook(table.ById(6)), Since(g, mark));

        // ---- switched off: the way it comes since 1.15 (QuestOfferTests has the rest of it)
        mark = g.Chat.Count;
        e.Command("status");
        Check("status says that quests start by themselves", SaidSince(g, mark, " waiting for you (?). A quest one of them hands you starts by itself (/wp autostart off)."), Since(g, mark));
        mark = g.Chat.Count;
        e.Command("autostart off");
        Check("/wp autostart off", Said(g, mark) == "[WP] A quest that an NPC with a ! hands you is shown in chat with what it pays: click its name to start it.\n" && !e.Settings.AutoStart && e.SettingsDirty,
            Said(g, mark));
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Bo tells you, \"Morning.\"\n");
        t = Run(e, t + 16, 300);
        Check("off: Bo's quest doesn't start; it is shown, its name a link that starts it (the hint is the other way round now); his ! goes all the same", e.Quest == null && g.Chat.Count == mark + 1
            && g.Chat[mark] == "[WP] Bo gave you a quest: <Tell:IIDString:" + Engine.LinkId + ":R2.1>Letter for Cy</Tell>. Reward: a title. Step 2 of 2: Give Letter to Cy. Click the name to start it." + OfferHint
            && e.NpcTook(table.ById(2)) && NpcAt(d.Last, TakeBo) == "", Since(g, mark));
        List<QuestHit> listed = e.QuestResults;
        mark = g.Chat.Count;
        e.ChatLine(IdaSays);
        Check("...a talk that leads to several quests has them listed, as ever", e.Quest == null && g.Chat.Count == mark + 3
            && g.Chat[mark] == "[WP] That talk with Ida begins 2 quests on record. Click one, or /wp quest 1:" && !ReferenceEquals(e.QuestResults, listed) && e.QuestResults.Count == 2
            && e.NpcTook(table.ById(10)), Since(g, mark));
        e.Command("quest cellar chest");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Lia tells you, \"You made it down here. Good.\"\n");
        Check("...and the quest you follow goes on from its talk, as ever: that is no start", e.Quest.Id == 16 && e.QuestStepIndex == 2 && g.Chat.Count == mark + 1
            && g.Chat[mark].StartsWith("[WP] Step 3 of 3: Open Chest.", StringComparison.Ordinal), Since(g, mark));
        e.Command("quest clear");
        mark = g.Chat.Count;
        e.Command("status");
        Check("status says so", SaidSince(g, mark, " waiting for you (?). A quest one of them hands you is shown in chat with a link that starts it (/wp autostart on starts it for you)."), Since(g, mark));
        Settings on = new Settings(), s2 = new Settings();
        on.AutoStart = true;
        s2.FromLines(on.ToLines());
        Check("the switch is off as it comes, and kept in the settings file under a key of its own", !new Settings().AutoStart && Array.IndexOf(new Settings().ToLines(), "AutoStartQuests=false") > 0
            && s2.AutoStart && Array.IndexOf(on.ToLines(), "AutoStartQuests=true") > 0 && Array.IndexOf(e.Settings.ToLines(), "AutoStartQuests=false") > 0);
        s2.Reset();
        Check("...Reset puts it off", !s2.AutoStart);
        Settings s3 = new Settings();
        s3.FromLines(new string[] { "AutoStart=true" });
        Check("...the line 1.14 wrote into every settings file (on, the way it came) is not read: nobody chose that", !s3.AutoStart
            && Array.TrueForAll(s3.ToLines(), delegate(string l) { return !l.StartsWith("AutoStart=", StringComparison.Ordinal); }));
        Settings s4 = new Settings(), s5 = new Settings(), s6 = new Settings();
        s4.AutoStart = true;
        s4.FromLines(new string[] { "Npcs=false" });
        s5.FromLines(new string[] { "AutoStartQuests=true" });
        s6.AutoStart = true;
        s6.FromLines(new string[] { "AutoStartQuests=false" });
        Check("...it is a switch of its own: the icons' switch in a file leaves it alone, and it leaves the icons' alone", !s4.Npcs && s4.AutoStart && s5.Npcs && s5.AutoStart
            && s6.Npcs && !s6.AutoStart);
        mark = g.Chat.Count;
        e.Command("autostart on");
        Check("/wp autostart on", Said(g, mark) == "[WP] A quest that an NPC with a ! hands you starts by itself: the marker goes to its next step.\n" && e.Settings.AutoStart, Said(g, mark));
        mark = g.Chat.Count;
        e.Command("autostart");
        Check("/wp autostart with nothing after it is a search like any other", !SaidSince(g, mark, "A quest that an NPC") && e.Settings.AutoStart, Since(g, mark));
        e.Command("clear");
        mark = g.Chat.Count;
        e.ChatLine("Twin tells you, \"Answer me this, traveler.\"\n");
        Check("on again: the next one starts", e.Quest != null && e.Quest.Id == 17 && g.Chat[mark].StartsWith("[WP] Twin gave you a quest.", StringComparison.Ordinal), Since(g, mark));
        e.Command("quest clear");

        // ---- no icons, no hand-over
        e.Logoff();
        e.Command("npcs off");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Dot points at the old well and sighs.\n");
        Check("/wp npcs off: no ! anywhere, and nothing an NPC says is taken for a hand-over", e.Quest == null && g.Chat.Count == mark && Opens(e) == "" && !e.NpcTook(table.ById(3)), Opens(e));
        mark = g.Chat.Count;
        e.Command("status");
        Check("status says so", SaidSince(g, mark, "[WP] NPCs around you: no icons, and a quest one of them hands you is neither shown nor started (/wp npcs on)."), Since(g, mark));
        e.Command("npcs on");
        t = Run(e, t + 16, 1300);
        g.NpcLookFails = true;
        t = Run(e, t + 16, 3600);
        mark = g.Chat.Count;
        e.ChatLine("Dot points at the old well and sighs.\n");
        Check("the game won't say which NPCs it shows: the same", e.Quest == null && g.Chat.Count == mark && Opens(e) == "" && e.NpcError.Length > 0, Opens(e));
        g.NpcLookFails = false;
        e.Command("npcs on");
        t = Run(e, t + 16, 1300);
        e.ChatLine("Dot points at the old well and sighs.\n");
        Check("(icons again: Dot's quest starts)", e.Quest != null && e.Quest.Id == 3);
        e.Command("quest clear");

        // ---- out of sight
        e.Logoff();
        g.NpcGone(105);
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Dot points at the old well and sighs.\n");
        Check("an NPC the game doesn't show: its words start nothing", e.Quest == null && g.Chat.Count == mark);
        g.Npc(105, "Dot", TakeDot.Offset(30, 0, 0));
        t = Run(e, t + 16, 1300);
        e.ChatLine("Dot points at the old well and sighs.\n");
        Check("...nor those of somebody of that name who stands elsewhere", e.Quest == null && g.Chat.Count == mark);
        g.Npc(105, "Dot", TakeDot);
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.Command("help");
        Check("help has the switch", SaidSince(g, mark, "|pin|snap|npcs|autostart on|off"), Since(g, mark));
        Check("nothing was sent to the server", g.Typed.Count == 0);
    }

    // ============================================================================================
    // 1.15: as it comes, a quest that an NPC hands you is not started. It is shown in chat: who gave it, what
    // it is called (a link that starts it at the step after the talk), the level it asks for, what it pays
    // with the experience in figures for your level, how soon it can be done again, and the step it goes on
    // with. /wp autostart on brings 1.14's way back (the checks above).

    static void QuestOfferTests()
    {
        section = "quest: handed out by an NPC, shown with a link (1.15)";
        XpWordsTests();
        Engine.UtcSource realClock = Engine.UtcClock;
        Engine.UtcClock = delegate { return utcNow; };
        try
        {
            QuestOfferBody();
            QuestOfferPayBody();
        }
        finally { Engine.UtcClock = realClock; }
    }

    /// <summary>A reward's experience in figures, and the rest of the reward (LevelMath.XpWords).</summary>
    static void XpWordsTests()
    {
        section = "quest: what a reward pays in experience (1.15)";
        string rest;
        Check("plain experience: the figure, and nothing else left", LevelMath.XpWords("5,000 xp", 126, 0, out rest) == "5,000" && rest == "");
        Check("...with more in the reward: that is the rest, in the table's own words and order",
            LevelMath.XpWords("22,500,000 xp; a title; Polar Ursuin Pounder Plaque", 60, 0, out rest) == "22,500,000" && rest == "a title; Polar Ursuin Pounder Plaque", rest);
        Check("...wherever in the reward the experience stands", LevelMath.XpWords("a title; 300,000 xp; Nymph Maniac Plaque", 60, 0, out rest) == "300,000"
            && rest == "a title; Nymph Maniac Plaque", rest);
        string share = "25% of a level in xp (at most 164,500,000); 5,000 luminance";
        Check("a share of a level: what that comes to at your level, then the share and its cap", LevelMath.XpWords(share, 126, 0, out rest)
            == "41,532,022 at level 126 (25% of a level, at most 164,500,000)" && rest == "5,000 luminance", LevelMath.XpWords(share, 126, 0, out rest) + " | " + rest);
        Check("...at a level where the share is more than the cap: the cap", LevelMath.XpWords(share, 275, 0, out rest) == "164,500,000 at level 275 (25% of a level, at most 164,500,000)",
            LevelMath.XpWords(share, 275, 0, out rest));
        Check("...at level 1: 251 points", LevelMath.XpWords(share, 1, 0, out rest) == "251 at level 1 (25% of a level, at most 164,500,000)", LevelMath.XpWords(share, 1, 0, out rest));
        Check("...with your level not known: the share stays a share", LevelMath.XpWords(share, 0, 0, out rest) == "25% of a level, at most 164,500,000" && rest == "5,000 luminance"
            && LevelMath.XpWords(share, -3, 0, out rest) == "25% of a level, at most 164,500,000", LevelMath.XpWords(share, 0, 0, out rest));
        Check("a share with no cap", LevelMath.XpWords("0.5% of a level in xp", 126, 0, out rest) == "830,640 at level 126 (0.5% of a level)" && rest == ""
            && LevelMath.XpWords("0.5% of a level in xp", 0, 0, out rest) == "0.5% of a level", LevelMath.XpWords("0.5% of a level in xp", 126, 0, out rest));
        string both = "690,000 xp; 100% of a level in xp (at most 242,219,600); a title";
        Check("experience twice in one reward: both, joined by \"and\"", LevelMath.XpWords(both, 126, 0, out rest)
            == "690,000 and 166,128,087 at level 126 (100% of a level, at most 242,219,600)" && rest == "a title", LevelMath.XpWords(both, 126, 0, out rest));
        Check("\"up to\" stays; \"skill xp\" is no figure, and stays with the rest", LevelMath.XpWords("up to 5,000 xp; skill xp", 126, 0, out rest) == "up to 5,000" && rest == "skill xp", rest);
        Check("no experience that is a number: nothing, and the reward is all rest", LevelMath.XpWords("a title", 126, 0, out rest) == "" && rest == "a title"
            && LevelMath.XpWords("skill xp", 126, 0, out rest) == "" && rest == "skill xp" && LevelMath.XpWords("1,000 luminance", 126, 0, out rest) == "" && rest == "1,000 luminance");
        Check("no reward: nothing", LevelMath.XpWords("", 126, 0, out rest) == "" && rest == "" && LevelMath.XpWords(null, 126, 0, out rest) == "" && rest == "");
        Check("spaces and empty parts don't matter", LevelMath.XpWords(" 5,000 xp ;; a title ; ", 126, 0, out rest) == "5,000" && rest == "a title", rest);
        // a bonus on all quest experience (/wp xp bonus): counted into every figure, and said
        Check("a bonus of 12%: on top of the share after its cap, the server's way", LevelMath.XpWords(share, 126, 12, out rest)
            == "46,515,865 at level 126 (25% of a level, at most 164,500,000), +12% counted" && LevelMath.XpWords(share, 275, 12, out rest)
            == "184,240,000 at level 275 (25% of a level, at most 164,500,000), +12% counted", LevelMath.XpWords(share, 126, 12, out rest));
        Check("...on plain experience and on \"up to\" too", LevelMath.XpWords("5,000 xp", 126, 12, out rest) == "5,600, +12% counted"
            && LevelMath.XpWords("up to 5,000 xp; skill xp", 126, 12, out rest) == "up to 5,600, +12% counted" && rest == "skill xp"
            && LevelMath.XpWords(both, 126, 12, out rest) == "772,800 and 186,063,457 at level 126 (100% of a level, at most 242,219,600), +12% counted", LevelMath.XpWords(both, 126, 12, out rest));
        Check("...said once, after the last figure, and only where a figure was worked out", LevelMath.XpWords(share, 0, 12, out rest) == "25% of a level, at most 164,500,000"
            && LevelMath.XpWords(both, 0, 12, out rest) == "772,800 and 100% of a level, at most 242,219,600, +12% counted", LevelMath.XpWords(both, 0, 12, out rest));
        Check("...a bonus of nothing, or less, is none", LevelMath.XpWords("5,000 xp", 126, 0, out rest) == "5,000" && LevelMath.XpWords("5,000 xp", 126, -5, out rest) == "5,000"
            && LevelMath.XpWords(share, 126, -5, out rest) == "41,532,022 at level 126 (25% of a level, at most 164,500,000)");
        // what is no figure stays in the rest, untouched
        bool left = true;
        foreach (string odd in new string[] { "x% of a level in xp", "0% of a level in xp", "-5% of a level in xp", "25% of a level in xp (at most lots)", "% of a level in xp", "-5 xp", "up to xp",
            "5.5 xp", "xp", "1,000 xpx", "five xp", "up to lots xp" })
            if (LevelMath.XpWords(odd, 126, 0, out rest) != "" || rest != odd) { left = false; Console.WriteLine("      taken for experience: " + odd + " -> " + rest); }
        Check("words that only look like experience are left with the rest", left);
        Check("the figure is the one the picks of experience go by", LevelMath.XpWords("30% of a level in xp (at most 60,000,000)", 126, 7, out rest)
            == XpRules.At(new XpBranch { Share = 0.3, Most = 60000000 }, 126, 7).ToString("N0", CultureInfo.InvariantCulture) + " at level 126 (30% of a level, at most 60,000,000), +7% counted");
    }

    static void QuestOfferBody()
    {
        section = "quest: handed out by an NPC, shown with a link (1.15)";
        FakeGame g; FakeDrawer d; int t, mark;
        QuestTable table;
        Engine e = OfferEngine(out g, out d, out t, out table);
        string link = "<Tell:IIDString:" + Engine.LinkId + ":";
        Check("(as it comes: nothing starts by itself, and every one of these quests can be had)", !e.Settings.AutoStart && Opens(e) == AllOpen);

        // ---- one NPC, one quest
        t = JustLooked(e, g, t);
        int looks = g.NpcLooks;
        mark = g.Chat.Count;
        Check("the game's line stays the game's", !e.ChatLine(AnnSays));
        Check("Ann says what she says as she hands her task out: nothing starts, nothing is marked", e.Quest == null && !e.HasTarget && !e.QuestFollowed);
        Check("chat says who gave it, what it is called (a link), what it pays, how soon it can be done again, the step it goes on with, and the first time how to have such quests start by themselves",
            g.Chat.Count == mark + 1 && g.Chat[mark] == "[WP] Ann gave you a quest: " + link + "R1.1>Wolf task (Ann)</Tell>. XP: 5,000. Again after 20 hours. Step 2 of 3: Kill 5 Gray Wolf. Click the name to start it." + OfferHint,
            Since(g, mark));
        Check("it is yours all the same: not one of the quests that can be had any more, at once", e.NpcTook(table.ById(1)) && Opens(e) == AllOpen.Substring(6), Opens(e));
        t = Run(e, t + 16, 300);
        Check("...and her ! goes at the next pass, not a second later", NpcAt(d.Last, TakeAnn) == "" && NpcAt(d.Last, TakeHal) == "bang" && g.NpcLooks == looks + 1, NpcKeysOf(d.Last) + " " + (g.NpcLooks - looks));
        mark = g.Chat.Count;
        e.ChatLine(AnnSays);
        Check("she says it again: nothing more", g.Chat.Count == mark && e.Quest == null);
        mark = g.Chat.Count;
        e.Click("R1.1");
        Check("a click on the name: the quest starts at the step after the talk, like one picked by hand", e.Quest != null && e.Quest.Id == 1 && e.QuestStepIndex == 1 && e.QuestFollowed
            && e.HasTarget && e.Target.Name == "Gray Wolf" && g.Chat.Count == mark + 5 && g.Chat[mark] == "[WP] Quest: Wolf task (Ann). Reward: 5,000 xp. Again after 20 hours."
            && g.Chat[mark + 1] == "[WP] 1. Talk to Ann to start" && g.Chat[mark + 3] == "[WP] 3. Go back to Ann"
            && g.Chat[mark + 4].StartsWith("[WP] Step 2 of 3: Kill 5 Gray Wolf. Around ", StringComparison.Ordinal), Since(g, mark));
        Check("nothing was sent to the server", g.Typed.Count == 0);

        // ---- another one while you follow that: it is shown, and the quest you follow stays
        mark = g.Chat.Count;
        e.ChatLine("Bo tells you, \"Morning.\"\n");
        Check("Bo hands his out while you follow Ann's: his is shown (no hint a second time, no way back to offer), and yours stays where it is", e.Quest.Id == 1 && e.QuestStepIndex == 1
            && e.QuestFollowed && e.Target.Name == "Gray Wolf" && g.Chat.Count == mark + 1
            && g.Chat[mark] == "[WP] Bo gave you a quest: " + link + "R2.1>Letter for Cy</Tell>. Reward: a title. Step 2 of 2: Give Letter to Cy. Click the name to start it.", Since(g, mark));
        Check("...the list in the window is left alone", e.QuestResults.Count == 0);
        e.Click("R2.1");
        Check("a click on it: Bo's letter takes over", e.Quest.Id == 2 && e.QuestStepIndex == 1 && e.QuestFollowed);
        e.Command("quest clear");

        // ---- the talk is all there is; one talk, two quests on record
        mark = g.Chat.Count;
        e.ChatLine("Eli bows low and blesses you.\n");
        t = Run(e, t + 16, 300);
        Check("a quest that the talk is all of: nothing to start, so nothing is said; its ! goes", e.Quest == null && g.Chat.Count == mark && e.NpcTook(table.ById(4)) && NpcAt(d.Last, TakeEli) == "",
            Since(g, mark));
        e.ChatLine("Fay tells you, \"Take this note to Gus for me.\"\n");
        Check("one that the talk is all of and one that goes on: the one that goes on is shown, alone (again after an hour)", e.Quest == null && g.Chat.Count == mark + 1
            && g.Chat[mark] == "[WP] Fay gave you a quest: " + link + "R6.1>Note for Gus</Tell>. Reward: a title. Again after 60 minutes. Step 2 of 2: Give Note to Gus. Click the name to start it."
            && e.NpcTook(table.ById(5)) && e.NpcTook(table.ById(6)), Since(g, mark));

        // ---- three quests that go on the same way; two ways on
        mark = g.Chat.Count;
        e.ChatLine(HalSays);
        Check("three quests go on from Hal's words with the same step: the plainest is the one shown, and chat says there are more after what the line is for", e.Quest == null
            && g.Chat.Count == mark + 1 && g.Chat[mark] == "[WP] Hal gave you a quest: " + link + "R7.1>Rat task (Hal)</Tell>. XP: 1,000. Again after 20 hours. Step 2 of 3: Kill 3 Cellar Rat. "
                + "Click the name to start it. It is the plainest of 3 on record that begin with this talk (/wp quest hal finds the others)."
            && e.NpcTook(table.ById(7)) && e.NpcTook(table.ById(8)) && e.NpcTook(table.ById(9)), Since(g, mark));
        mark = g.Chat.Count;
        e.ChatLine(IdaSays);
        Check("two ways on from Ida's words: listed to pick from, as with the switch on", e.Quest == null && g.Chat.Count == mark + 3
            && g.Chat[mark] == "[WP] That talk with Ida begins 2 quests on record. Click one, or /wp quest 1:" && g.Chat[mark + 1] == "[WP] 1. " + link + "Q11>Hide for Ida</Tell> (2 steps: 500 xp)"
            && g.Chat[mark + 2] == "[WP] 2. " + link + "Q10>Herb for Ida</Tell> (3 steps: a title)" && e.QuestResults.Count == 2 && e.QuestResults[0].Step == 1, Since(g, mark));
        e.Command("quest 2");
        Check("...one picked from the list starts at the step after the talk", e.Quest.Id == 10 && e.QuestStepIndex == 1);
        e.Command("quest clear");
        Check("nothing was sent to the server", g.Typed.Count == 0);

        // ---- the hint: once for a character
        mark = g.Chat.Count;
        e.ChatLine("Twin tells you, \"Answer me this, traveler.\"\n");
        Check("(no hint again for this character)", g.Chat.Count == mark + 1
            && g.Chat[mark] == "[WP] Twin gave you a quest: " + link + "R17.1>Twin: a riddle</Tell>. Reward: a title. Step 2 of 2: Use Riddle Stone. Click the name to start it.", Since(g, mark));
        e.Logoff();
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Twin tells you, \"Answer me this, traveler.\"\n");
        Check("the next character is told the hint once as well", g.Chat.Count == mark + 1
            && g.Chat[mark] == "[WP] Twin gave you a quest: " + link + "R17.1>Twin: a riddle</Tell>. Reward: a title. Step 2 of 2: Use Riddle Stone. Click the name to start it." + OfferHint, Since(g, mark));
        mark = g.Chat.Count;
        e.Settings.AutoStart = true;
        e.ChatLine("Crier tells you, \"Hear ye, hear ye! News from the capital.\"\n");
        Check("...whichever way the switch stands: told one hint, not told the other", e.Quest != null && e.Quest.Id == 30 && g.Chat[mark] == "[WP] Crier gave you a quest.", Since(g, mark));
        e.Settings.AutoStart = false;
        e.Command("quest clear");
        e.Logoff();
        t = Run(e, t + 16, 1300);

        // ---- the quest you follow: its own talk moves it on, whatever the switch says. That is no start.
        e.Command("quest wolf task");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine(AnnSays);
        Check("you follow Ann's task and stand at its first step: her words tick that step off, as ever, and nothing is shown", e.Quest.Id == 1 && e.QuestStepIndex == 1
            && g.Chat.Count == mark + 1 && g.Chat[mark].StartsWith("[WP] Step 2 of 3: Kill 5 Gray Wolf.", StringComparison.Ordinal) && e.NpcTook(table.ById(1)), Since(g, mark));
        e.Command("quest clear");
        e.Command("quest cellar chest");
        t = Run(e, t + 16, 1300);
        Check("(Lia's quest begins with a way down; you are at its first step)", e.Quest.Id == 16 && e.QuestStepIndex == 0 && e.QuestFollowed);
        mark = g.Chat.Count;
        e.ChatLine("Lia tells you, \"You made it down here. Good.\"\n");
        Check("the quest you follow, and its talk comes before you ticked the way there off: it goes on from the talk, as with the switch on", e.Quest.Id == 16 && e.QuestStepIndex == 2
            && e.QuestFollowed && g.Chat.Count == mark + 1 && g.Chat[mark].StartsWith("[WP] Step 3 of 3: Open Chest.", StringComparison.Ordinal), Since(g, mark));
        e.Command("quest clear");
        e.Logoff();
        t = Run(e, t + 16, 1300);

        // ---- on hold: it is not brought back; it is shown like any other
        e.Command("quest cellar chest");
        e.Command("here");
        t = Run(e, t + 16, 1300);
        Check("(the quest on hold: you marked something of your own)", e.Quest.Id == 16 && !e.QuestFollowed && e.HasTarget && e.Target.Name == "Here");
        mark = g.Chat.Count;
        e.ChatLine("Lia tells you, \"You made it down here. Good.\"\n");
        Check("a quest on hold whose talk happens: your own mark stays, the quest stays on hold, and it is shown with the step to go on with", e.Quest.Id == 16 && !e.QuestFollowed
            && e.QuestStepIndex == 0 && e.Target.Name == "Here" && g.Chat.Count == mark + 1
            && g.Chat[mark] == "[WP] Lia gave you a quest: " + link + "R16.2>Lia: the cellar chest</Tell>. Reward: a title. Step 3 of 3: Open Chest. Click the name to start it." + OfferHint, Since(g, mark));
        e.Click("R16.2");
        Check("...a click on it: followed again, from the step after the talk", e.Quest.Id == 16 && e.QuestFollowed && e.QuestStepIndex == 2 && e.Target.Name == "Chest");
        e.Command("quest clear");
        e.Logoff();
        t = Run(e, t + 16, 1300);
        e.Command("quest eli");
        e.Command("here");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Eli bows low and blesses you.\n");
        Check("on hold, and the talk was all that was left of it: nothing to go on with, so nothing is said and nothing moves", e.Quest != null && e.Quest.Id == 4 && !e.QuestFollowed
            && e.HasTarget && e.Target.Name == "Here" && g.Chat.Count == mark && e.NpcTook(table.ById(4)), Since(g, mark));
        e.Command("quest clear");
        e.Command("clear");
        e.Logoff();
        t = Run(e, t + 16, 1300);
        e.Command("quest hal: a rat's tail");
        e.Command("here");
        t = Run(e, t + 16, 1300);
        Check("(one of Hal's three picked, at its talk and on hold: not the plainest of them)", e.Quest.Id == 9 && e.QuestStepIndex == 0 && !e.QuestFollowed);
        mark = g.Chat.Count;
        e.ChatLine(HalSays);
        Check("on hold at the talk: the quest you picked is the one shown, not the plainest", e.Quest.Id == 9 && !e.QuestFollowed && e.QuestStepIndex == 0 && g.Chat.Count == mark + 1
            && g.Chat[mark] == "[WP] Hal gave you a quest: " + link + "R9.1>Hal: a rat's tail</Tell>. Reward: a title. Again after 20 hours. Step 2 of 3: Kill 3 Cellar Rat. Click the name to start it." + OfferHint,
            Since(g, mark));
        e.Command("quest clear");
        e.Command("clear");
        e.Logoff();
        t = Run(e, t + 16, 1300);

        // ---- past the talk by hand since the last look; the opening words said again
        t = JustLooked(e, g, t);
        e.Command("quest cellar chest");
        e.Command("quest next");
        e.Command("quest next");
        mark = g.Chat.Count;
        e.ChatLine("Lia tells you, \"You made it down here. Good.\"\n");
        Check("stepped past Lia's talk by hand, and then her words: the quest stays where you put it, nothing is shown", e.Quest.Id == 16 && e.QuestStepIndex == 2 && g.Chat.Count == mark, Since(g, mark));
        e.Command("quest clear");
        e.Logoff();
        t = Run(e, t + 16, 1300);
        e.Command("quest rat task");
        e.Command("quest next");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine(HalSays);
        Check("Hal says his opening words while you follow a quest that began with them: he is saying them again, nothing is shown", e.Quest.Id == 7 && e.QuestStepIndex == 1
            && g.Chat.Count == mark && e.NpcTook(table.ById(8)) && e.NpcTook(table.ById(9)), Since(g, mark));
        e.Logoff();
        e.Command("quest rat task");
        e.Command("quest next");
        e.Command("here");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine(HalSays);
        Check("the same quest on hold, past its talk: you are not following it, so what he hands out is news and is shown; the quest on hold stays, and there is no way back to offer",
            e.Quest.Id == 7 && !e.QuestFollowed && e.QuestStepIndex == 1 && g.Chat.Count == mark + 1
            && g.Chat[mark] == "[WP] Hal gave you a quest: " + link + "R9.1>Hal: a rat's tail</Tell>. Reward: a title. Again after 20 hours. Step 2 of 3: Kill 3 Cellar Rat. Click the name to start it."
                + " It is the plainest of 2 on record that begin with this talk (/wp quest hal finds the others)." + OfferHint, Since(g, mark));
        e.Command("quest clear");
        e.Command("clear");
        e.Logoff();
        t = Run(e, t + 16, 1300);

        // ---- the line that ends the quest you follow begins the next one
        e.Command("quest ned: first errand");
        e.Command("quest next");
        e.Command("quest next");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Ned tells you, \"Well done. Now for the second.\"\n");
        Check("the words that end the quest you follow are the ones his next quest begins with: the one ends, the next is shown", e.Quest == null && g.Chat.Count == mark + 2
            && g.Chat[mark] == "[WP] That was the last step of Ned: first errand."
            && g.Chat[mark + 1] == "[WP] Ned gave you a quest: " + link + "R19.1>Ned: second errand</Tell>. Reward: a title. Step 2 of 2: Use Crate 2. Click the name to start it." + OfferHint, Since(g, mark));
        e.Logoff();
        t = Run(e, t + 16, 1300);
        e.Command("quest ned: both errands");
        e.Command("quest next");
        e.Command("quest next");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Ned tells you, \"Well done. Now for the second.\"\n");
        Check("the same words in the middle of a longer quest you follow: it goes on, and his other quest that begins with them isn't shown over it", e.Quest.Id == 29 && e.QuestStepIndex == 3
            && g.Chat.Count == mark + 1 && g.Chat[mark].StartsWith("[WP] Step 4 of 5: Use Crate 2.", StringComparison.Ordinal) && e.NpcTook(table.ById(19)), Since(g, mark));
        e.Command("quest clear");
        e.Logoff();
        t = Run(e, t + 16, 1300);

        // ---- two NPCs of one name; no icons
        g.Me = TakeGuardS.Offset(0, 3, 0);
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Guard tells you, \"Halt.\"\n");
        Check("two guards in sight, each with a quest of his own: the one you stand next to is the one whose quest is shown", e.Quest == null && g.Chat.Count == mark + 1
            && g.Chat[mark] == "[WP] Guard gave you a quest: " + link + "R14.1>Guard: the south gate</Tell>. Reward: a title. Step 2 of 2: Use South Gate. Click the name to start it." + OfferHint
            && e.NpcTook(table.ById(14)) && !e.NpcTook(table.ById(13)), Since(g, mark));
        g.Me = Bea.Offset(0, -6, 0);
        e.Logoff();
        e.Command("npcs off");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine(AnnSays);
        Check("/wp npcs off: no ! anywhere, and nothing an NPC says is shown as a quest", e.Quest == null && g.Chat.Count == mark && Opens(e) == "" && !e.NpcTook(table.ById(1)), Since(g, mark));
        e.Command("npcs on");
        Check("nothing was sent to the server", g.Typed.Count == 0);
    }

    /// <summary>What a quest pays, in the line that shows it: your level, a bonus, a level that isn't known.</summary>
    static void QuestOfferPayBody()
    {
        section = "quest: handed out by an NPC, what it pays (1.15)";
        FakeGame g; FakeDrawer d;
        Engine e = RouteEngine(MiniWorld(null), out g, out d);
        StringBuilder b = new StringBuilder("# what a quest pays | test stamp\n");
        b.Append("O\t1\tAnn\n").Append(Spot(TakeAnn, true, 1));
        b.Append("O\t2\tBo\n").Append(Spot(TakeBo, true, 1));
        b.Append("O\t3\tCy\n").Append(Spot(TakeCy, true, 1));
        b.Append("O\t4\tDot\n").Append(Spot(TakeDot, true, 1));
        b.Append("O\t5\tEli\n").Append(Spot(TakeEli, true, 1));
        b.Append("O\t6\tFay\n").Append(Spot(TakeFay, true, 1));
        b.Append("O\t7\tCrate\n").Append(Spot(TakeJo.Offset(-4, 20, 0), true, 1));
        b.Append("Q\t1\tAnn: a share of a level\tt\t100\t0\t518400\t25% of a level in xp (at most 164,500,000); 5,000 luminance\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Ann\t@A share for you.\t1\n").Append("S\tU\t0\t0\t\tUse Crate\t\t7\n");
        b.Append("Q\t2\tBo: a small share\tt\t0\t0\t-1\t0.5% of a level in xp\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Bo\t@A little for you.\t2\n").Append("S\tU\t0\t0\t\tUse Crate\t\t7\n");
        b.Append("Q\t3\tCy: twice over\tt\t0\t150\t0\t690,000 xp; 100% of a level in xp (at most 242,219,600); a title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Cy\t@Twice over, as promised.\t3\n").Append("S\tU\t0\t0\t\tUse Crate\t\t7\n");
        b.Append("Q\t4\tDot: as it comes\tt\t0\t0\t0\tup to 5,000 xp; skill xp\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Dot\t@As it comes, dear.\t4\n").Append("S\tU\t0\t0\t\tUse Crate\t\t7\n");
        b.Append("Q\t5\tEli: for nothing\tt\t0\t0\t0\t\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Eli\t@For nothing at all.\t5\n").Append("S\tU\t0\t0\t\tUse Crate\t\t7\n");
        b.Append("Q\t6\tFay: a message\tg\t0\t0\t0\ta title\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Fay for Message\t@Take this to Bo, quickly.\t6\n");
        b.Append("S\tG\t1\t801\tMessage from Fay to Bo.\tGive Message from Fay to Bo.\t@From Fay? Thank you.\t2\n");
        QuestTable table = QuestTable.Parse(new StringReader(b.ToString()));
        e.SetQuests(table);
        e.Settings.Routes = false;
        utcNow = T0;
        g.Me = Bea.Offset(0, -6, 0);
        g.Npc(101, "Ann", TakeAnn);
        g.Npc(102, "Bo", TakeBo);
        g.Npc(103, "Cy", TakeCy);
        g.Npc(104, "Dot", TakeDot);
        g.Npc(105, "Eli", TakeEli);
        g.Npc(106, "Fay", TakeFay);
        int t = Run(e, 1000, 1300);
        g.Chat.Clear();
        string link = "<Tell:IIDString:" + Engine.LinkId + ":";
        const string Ends = " Step 2 of 2: Use Crate. Click the name to start it.";
        Check("(you are level 126, and all six can be had)", g.MyLevel == 126 && Opens(e) == "Ann:1 Bo:2 Cy:3 Dot:4 Eli:5 Fay:6", Opens(e));

        e.ChatLine("Ann tells you, \"A share for you.\"\n");
        Check("a share of a level: the level the quest asks for, what the share comes to at yours, the rest of the reward after it, and the days until it can be done again",
            g.Chat.Count == 1 && g.Chat[0] == "[WP] Ann gave you a quest: " + link + "R1.1>Ann: a share of a level</Tell>. Level 100+. XP: 41,532,022 at level 126 (25% of a level, at most 164,500,000)."
                + " Also: 5,000 luminance. Again after 6 days." + Ends + OfferHint, Since(g, 0));
        e.ChatLine("Bo tells you, \"A little for you.\"\n");
        Check("a share with no cap, to be had once", g.Chat.Count == 2 && g.Chat[1] == "[WP] Bo gave you a quest: " + link + "R2.1>Bo: a small share</Tell>. XP: 830,640 at level 126 (0.5% of a level)."
            + " Once per character." + Ends, Since(g, 1));
        e.ChatLine("Cy tells you, \"Twice over, as promised.\"\n");
        Check("experience twice, and a level the quest ends at", g.Chat.Count == 3 && g.Chat[2] == "[WP] Cy gave you a quest: " + link + "R3.1>Cy: twice over</Tell>. Level 1-150."
            + " XP: 690,000 and 166,128,087 at level 126 (100% of a level, at most 242,219,600). Also: a title." + Ends, Since(g, 2));
        e.ChatLine("Dot tells you, \"As it comes, dear.\"\n");
        Check("\"up to\", and experience that is no figure", g.Chat.Count == 4 && g.Chat[3] == "[WP] Dot gave you a quest: " + link + "R4.1>Dot: as it comes</Tell>. XP: up to 5,000. Also: skill xp." + Ends,
            Since(g, 3));
        e.ChatLine("Eli tells you, \"For nothing at all.\"\n");
        Check("no reward on record: none is made up", g.Chat.Count == 5 && g.Chat[4] == "[WP] Eli gave you a quest: " + link + "R5.1>Eli: for nothing</Tell>." + Ends, Since(g, 4));
        e.ChatLine("Fay tells you, \"Take this to Bo, quickly.\"\n");
        Check("a reward with no experience in it; a step whose words end with a period gets no second one", g.Chat.Count == 6
            && g.Chat[5] == "[WP] Fay gave you a quest: " + link + "R6.1>Fay: a message</Tell>. Reward: a title. Step 2 of 2: Give Message from Fay to Bo. Click the name to start it.", Since(g, 5));
        int mark = g.Chat.Count;
        e.Click("R1.1");
        Check("started from the link, the quest's own header is as ever: the reward in the table's words", g.Chat[mark]
            == "[WP] Quest: Ann: a share of a level. Level 100+. Reward: 25% of a level in xp (at most 164,500,000); 5,000 luminance. Again after 6 days.", Since(g, mark));
        e.Command("quest clear");

        // a bonus on all quest experience
        e.Logoff();
        e.Command("xp bonus 12");
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Ann tells you, \"A share for you.\"\n");
        e.ChatLine("Dot tells you, \"As it comes, dear.\"\n");
        e.ChatLine("Fay tells you, \"Take this to Bo, quickly.\"\n");
        Check("/wp xp bonus 12: counted into the figures, and said; a reward with no experience is as it was", g.Chat.Count == mark + 3
            && g.Chat[mark] == "[WP] Ann gave you a quest: " + link + "R1.1>Ann: a share of a level</Tell>. Level 100+. XP: 46,515,865 at level 126 (25% of a level, at most 164,500,000), +12% counted."
                + " Also: 5,000 luminance. Again after 6 days." + Ends + OfferHint
            && g.Chat[mark + 1] == "[WP] Dot gave you a quest: " + link + "R4.1>Dot: as it comes</Tell>. XP: up to 5,600, +12% counted. Also: skill xp." + Ends
            && g.Chat[mark + 2] == "[WP] Fay gave you a quest: " + link + "R6.1>Fay: a message</Tell>. Reward: a title. Step 2 of 2: Give Message from Fay to Bo. Click the name to start it.", Since(g, mark));
        e.Command("xp bonus 0");

        // your level
        e.Logoff();
        g.MyLevel = 275;
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Ann tells you, \"A share for you.\"\n");
        Check("at level 275 the share is more than its cap: the cap", g.Chat.Count == mark + 1 && g.Chat[mark].IndexOf(" Level 100+. XP: 164,500,000 at level 275 (25% of a level, at most 164,500,000). Also: ", StringComparison.Ordinal) > 0,
            Since(g, mark));
        Check("...and Cy's quest, up to level 150, can't be had", Opens(e).IndexOf("Cy", StringComparison.Ordinal) < 0, Opens(e));
        e.Logoff();
        g.MyLevel = 150;
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Cy tells you, \"Twice over, as promised.\"\n");
        Check("at level 150, the last level it is for, it can: the level is not said to be outside it", g.Chat.Count == mark + 1
            && g.Chat[mark].IndexOf("</Tell>. Level 1-150. XP: 690,000 and ", StringComparison.Ordinal) > 0, Since(g, mark));
        e.Logoff();
        g.MyLevel = 100;
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Ann tells you, \"A share for you.\"\n");
        Check("...and at level 100 Ann's, from level 100, likewise", g.Chat.Count == mark + 1 && g.Chat[mark].IndexOf("</Tell>. Level 100+. XP: ", StringComparison.Ordinal) > 0, Since(g, mark));
        e.Logoff();
        g.MyLevel = 0;
        t = Run(e, t + 16, 1300);
        mark = g.Chat.Count;
        e.ChatLine("Ann tells you, \"A share for you.\"\n");
        e.ChatLine("Cy tells you, \"Twice over, as promised.\"\n");
        Check("your level not known: every quest counts as one for you, and a share stays a share", g.Chat.Count == mark + 2
            && g.Chat[mark].IndexOf("</Tell>. Level 100+. XP: 25% of a level, at most 164,500,000. Also: 5,000 luminance. Again after 6 days.", StringComparison.Ordinal) > 0
            && g.Chat[mark + 1].IndexOf("</Tell>. Level 1-150. XP: 690,000 and 100% of a level, at most 242,219,600. Also: a title.", StringComparison.Ordinal) > 0, Since(g, mark));
        Check("nothing was sent to the server", g.Typed.Count == 0);
    }

    static QuestTable Parsed(string text) { return QuestTable.Parse(new StringReader(text)); }

    /// <summary>What the index has under a name, in the order of the table: b = a quest begins, g = a hand-in, k = the way back from a kill step; then the quest's number.</summary>
    static string NpcKinds(Dictionary<string, List<Engine.NpcStep>> index, string name)
    {
        List<Engine.NpcStep> l;
        if (!index.TryGetValue(name, out l)) return "none";
        List<string> parts = new List<string>();
        foreach (Engine.NpcStep n in l)
            parts.Add((n.Begins ? "b" : n.Quest.Steps[n.Step].Kind == 'G' ? "g" : "k") + n.Quest.Id.ToString(CultureInfo.InvariantCulture));
        return string.Join(" ", parts.ToArray());
    }

    static List<PackItem> Pack3()
    {
        List<PackItem> l = new List<PackItem>();
        PackItem a = new PackItem(); a.ClassId = 601; a.Name = "Bear Fang"; a.Count = 2;
        PackItem b = new PackItem(); b.ClassId = 601; b.Name = ""; b.Count = 0;
        PackItem c = new PackItem(); c.ClassId = 0; c.Name = "BEAR FANG"; c.Count = 3;
        PackItem dd = new PackItem(); dd.ClassId = 9; dd.Name = "Rock"; dd.Count = 40;
        l.Add(a); l.Add(b); l.Add(c); l.Add(dd);
        return l;
    }

    // ============================================================================================
    // 1.11: the marker says what stands there (a diamond for monsters and things, the ! where a quest begins, the ?
    // where you come back to), and on a kill step every other one of its monsters within reach gets a diamond.

    /// <summary>What a frame's marker looks like: its icon's name, or "diamond" when a diamond stands alone.</summary>
    static string Look(MarkerFrame f)
    {
        if (f == null || !f.Visible) return "none";
        // (the ! and the ? in any color; 1.12's checks look at the color)
        if (f.IconSize > 0) return f.IconKey.StartsWith("bang_", StringComparison.Ordinal) ? "bang" : f.IconKey.StartsWith("question_", StringComparison.Ordinal) ? "question" : f.IconKey;
        return f.DiamondSize > 0 && f.IconKey == "" ? "diamond" : "odd: no icon, key \"" + f.IconKey + "\", diamond " + f.DiamondSize;
    }

    /// <summary>Is the frame's i-th extra diamond over this spot, as high as the marker hovers?</summary>
    static bool MarkOn(MarkerFrame f, int i, AcPos p)
    {
        return f != null && i < f.MarkCount && Math.Abs(f.Marks[i].Lat - p.NS) < 1e-4 && Math.Abs(f.Marks[i].Lng - p.EW) < 1e-4
            && Math.Abs(f.Marks[i].Alt - (p.Z + Engine.Hover)) < 1e-3;
    }

    static string Ids(Engine e)
    {
        List<string> l = new List<string>();
        foreach (int id in e.PreyMarks) l.Add(id.ToString(CultureInfo.InvariantCulture));
        return string.Join(",", l.ToArray());
    }

    /// <summary>Quests in shapes the small table lacks, for what their steps look like.</summary>
    static string LookQuestText()
    {
        StringBuilder b = new StringBuilder("# look quests | test stamp\n");
        b.Append("O\t1\tBea\n").Append(Spot(Bea, true, 1));
        b.Append("O\t2\tWilla\n").Append(Spot(East.Offset(30, 10, 0), true, 1));
        b.Append("O\t3\tShopkeeper\n").Append(Spot(East.Offset(15, 5, 0), true, 1));
        b.Append("Q\t1\tSworn\tt\t0\t0\t0\t1 xp\t\n");
        b.Append("S\tN\t0\t0\t\tBe a Knight of the Radiant Blood\t\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Bea\t\t1\n");
        b.Append("S\tT\t0\t0\t\tTalk to Willa to start\t\t2\n");
        b.Append("S\tB\t1\t601\tRope\tBuy Rope from Shopkeeper\t\t3\n");
        b.Append("S\tT\t0\t0\t\tTalk to Willa to start (it answers something you say to it)\t\t2\n");
        b.Append("S\tT\t0\t0\t\tGo back to Bea\t\t1\n");
        // a way to the NPC first, then the task (the shape of a kill task whose NPC stands behind a portal)
        b.Append("Q\t2\tCulled\tk\t0\t0\t0\t1 xp\t\n");
        b.Append("S\tU\t0\t0\t\tUse Shopkeeper\t\t3\n");
        b.Append("S\tT\t0\t0\t\tTalk to Bea\t\t1\n");
        b.Append("S\tU\t0\t0\t\tUse Shopkeeper\t\t3\n");
        b.Append("S\tT\t0\t0\t\tGo back to Bea\t\t1\n");
        // a way there, and the talk is all there is at its end
        b.Append("Q\t3\tPrize\tt\t0\t0\t0\t1 xp\t\n");
        b.Append("S\tU\t0\t0\t\tUse Shopkeeper\t\t3\n");
        b.Append("S\tT\t0\t0\t\tTalk to Willa\t\t2\n");
        // something to be, and one talk
        b.Append("Q\t4\tOath\tt\t0\t0\t0\t1 xp\t\n");
        b.Append("S\tN\t0\t0\t\tBe a Knight of the Radiant Blood\t\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Willa\t\t2\n");
        // a chest first, then the talk, and more after it
        b.Append("Q\t5\tKeyed\tt\t0\t0\t0\t1 xp\t\n");
        b.Append("S\tC\t0\t0\t\tOpen Shopkeeper\t\t3\n");
        b.Append("S\tT\t0\t0\t\tTalk to Bea\t\t1\n");
        b.Append("S\tU\t0\t0\t\tUse Shopkeeper\t\t3\n");
        // something to make first (nowhere to go for it), then the talk, and more after it
        b.Append("Q\t6\tForged\tt\t0\t0\t0\t1 xp\t\n");
        b.Append("S\tM\t1\t601\tRope\tMake Rope\t\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Bea\t\t1\n");
        b.Append("S\tU\t0\t0\t\tUse Shopkeeper\t\t3\n");
        return b.ToString();
    }

    static void QuestLookTests()
    {
        section = "quest: what a step's marker looks like (1.11)";
        FakeGame g; FakeDrawer d;
        Engine e = QuestEngine(out g, out d);
        int t = Run(e, 0, 300);
        e.Command("Bea");
        t = Run(e, t + 16, 300);
        Check("a mark of your own: the icon you chose (the ! as it comes), the small diamond under it", Look(d.Last) == "bang" && d.Last.DiamondSize > 0);
        double small = d.Last.DiamondSize / d.Last.IconSize;
        Near("(the small diamond's size goes with the icon's)", small, Engine.DiamondPerMeter / Engine.IconPerMeter, 1e-4);

        e.Command("quest cave bear kill");
        t = Run(e, t + 16, 300);
        Check("the talk a kill task begins with: the !", Look(d.Last) == "bang" && e.QuestStepIndex == 0, Look(d.Last));
        e.Command("icon question");
        t = Run(e, t + 16, 300);
        Check("...whatever icon you chose for your own marks", Look(d.Last) == "bang" && e.Settings.Icon == "question", Look(d.Last));
        e.Command("quest next");
        t = Run(e, t + 16, 300);
        Check("the kill step: a diamond and no icon", Look(d.Last) == "diamond" && d.Last.Title == "Kill 5 Cave Bear", Look(d.Last));
        Near("...as big as a diamond that stands alone", d.Last.DiamondSize, SizeAt(DrawnRange(g, d.Last, d.Last.Diamond.Alt), Engine.LoneDiamondPerMeter), 1e-3);
        e.Command("quest next");
        t = Run(e, t + 16, 300);
        Check("back to the NPC for the reward: the ?", Look(d.Last) == "question" && e.QuestStepIndex == 2, Look(d.Last));
        e.Command("icon contract");
        t = Run(e, t + 16, 300);
        Check("...also with another icon chosen", Look(d.Last) == "question", Look(d.Last));
        e.Command("icon off");
        t = Run(e, t + 16, 300);
        Check("icons off: no ? either, a diamond alone", Look(d.Last) == "diamond", Look(d.Last));
        e.Command("icon on");
        t = Run(e, t + 16, 300);
        Check("icons on again: the ?", Look(d.Last) == "question", Look(d.Last));
        e.Command("Willa");
        t = Run(e, t + 16, 300);
        Check("the quest on hold, a mark of your own: your icon", Look(d.Last) == "contract" && !e.QuestFollowed, Look(d.Last));
        e.Command("quest");
        t = Run(e, t + 16, 300);
        Check("the quest's marker back: the ? again", Look(d.Last) == "question" && e.QuestFollowed, Look(d.Last));
        e.Command("quest stop");

        // one quest after the other from the small table
        e.Command("quest bear fang for bea");
        t = Run(e, t + 16, 300);
        Check("loot from a monster: a diamond", Look(d.Last) == "diamond" && e.Quest.Steps[e.QuestStepIndex].Kind == 'L', Look(d.Last));
        e.Command("quest next");
        t = Run(e, t + 16, 300);
        Check("hand it in: the ?", Look(d.Last) == "question" && e.Quest.Steps[e.QuestStepIndex].Kind == 'G', Look(d.Last));
        e.Command("quest stop");
        e.Command("quest honey");
        t = Run(e, t + 16, 300);
        Check("a quest that is one talk: the !", Look(d.Last) == "bang" && e.Quest.Name == "Honey", Look(d.Last));
        e.Command("quest stop");
        e.Command("quest honey cake");
        t = Run(e, t + 16, 300);
        Check("pick a thing up: a diamond", Look(d.Last) == "diamond" && e.Quest.Steps[e.QuestStepIndex].Kind == 'P', Look(d.Last));
        e.Command("quest next");
        e.Command("quest next");
        t = Run(e, t + 16, 300);
        Check("...make something of it (nowhere to go), then hand that in: the ?", Look(d.Last) == "question" && e.QuestStepIndex == 2, Look(d.Last));
        e.Command("quest stop");
        e.Command("quest odd name");
        t = Run(e, t + 16, 300);
        Check("two talks: the first one the !", Look(d.Last) == "bang" && e.QuestStepIndex == 0, Look(d.Last));
        e.Command("quest next");
        t = Run(e, t + 16, 300);
        Check("...the second one the ?", Look(d.Last) == "question" && e.QuestStepIndex == 1, Look(d.Last));
        e.Command("quest stop");
        e.Command("quest bear fang for willa");
        e.Command("quest next");
        t = Run(e, t + 16, 300);
        Check("something to have, then show it: the ?", Look(d.Last) == "question" && e.Quest.Steps[e.QuestStepIndex].Kind == 'G', Look(d.Last));
        e.Command("quest stop");

        // a portal is a thing too; and so is the way into a dungeon, whoever waits inside
        e.Command("quest shrine");
        t = Run(e, t + 16, 300);
        Check("a portal to go through: a diamond", Look(d.Last) == "diamond" && e.Quest.Steps[e.QuestStepIndex].Kind == 'E', Look(d.Last));
        e.Command("icon bang");
        t = Run(e, t + 16, 300);
        Check("...whichever icon you chose", Look(d.Last) == "diamond", Look(d.Last));
        e.Command("icon question");
        e.Command("quest next");
        e.Command("quest next");
        t = Run(e, t + 16, 300);
        Check("a boss in a dungeon, you outside: the marker is on the way in, a diamond", Look(d.Last) == "diamond" && e.QuestStepIndex == 2
            && !At(e.Target.Pos, g.Me) && d.Last.Title.IndexOf(" via ", StringComparison.Ordinal) > 0, Look(d.Last) + " / " + d.Last.Title);
        AcPos outside = g.Me;
        g.Me = ElderBear.Offset(8, 0, 0);
        t = Run(e, t + 16, 300);
        Check("...inside, with the marker on the boss's own place: a diamond as well", Look(d.Last) == "diamond" && AimedAt(d.Last, ElderBear), Look(d.Last));
        g.Me = outside;
        e.Command("quest next");
        t = Run(e, t + 16, 300);
        Check("a thing to use: a diamond", Look(d.Last) == "diamond" && e.Quest.Steps[e.QuestStepIndex].Kind == 'U', Look(d.Last));
        e.Command("quest stop");
        e.Command("quest miner");
        g.Me = OreChest.Offset(6, 0, 0);
        t = Run(e, t + 16, 300);
        Check("a chest: a diamond", Look(d.Last) == "diamond" && e.Quest.Steps[e.QuestStepIndex].Kind == 'C', Look(d.Last));
        e.Command("quest next");
        t = Run(e, t + 16, 300);
        Check("...and the talk after it: the ?, though it is the quest's first talk", Look(d.Last) == "question" && e.Quest.Steps[e.QuestStepIndex].Kind == 'T', Look(d.Last));
        e.Command("quest stop");
        g.Me = outside;

        // shapes the small table lacks
        QuestTable looks = QuestTable.Parse(new StringReader(LookQuestText()));
        e.SetQuests(looks);
        e.StartQuest(looks.ByName("Sworn"));
        t = Run(e, t + 16, 300);
        Check("something to be: no marker", e.QuestStepIndex == 0 && !e.HasTarget);
        e.Command("quest next");
        t = Run(e, t + 16, 300);
        Check("the first place the quest sends you to is a talk: the !, whatever came before it", Look(d.Last) == "bang" && e.QuestStepIndex == 1, Look(d.Last));
        e.Command("quest next");
        t = Run(e, t + 16, 300);
        Check("a talk worded \"to start\", later on: the !", Look(d.Last) == "bang" && e.QuestStepIndex == 2, Look(d.Last));
        e.Command("quest next");
        t = Run(e, t + 16, 300);
        Check("buy a thing: a diamond", Look(d.Last) == "diamond" && e.Quest.Steps[e.QuestStepIndex].Kind == 'B', Look(d.Last));
        e.Command("quest next");
        t = Run(e, t + 16, 300);
        Check("\"to start\" with more words after it: the !", Look(d.Last) == "bang" && e.QuestStepIndex == 4, Look(d.Last));
        e.Command("quest next");
        t = Run(e, t + 16, 300);
        Check("and the talk at the end: the ?", Look(d.Last) == "question" && e.QuestStepIndex == 5, Look(d.Last));
        Check("the rule by itself: every kind of step", "" + LookChar(looks.ByName("Sworn"), 1) + LookChar(looks.ByName("Sworn"), 2) + LookChar(looks.ByName("Sworn"), 3)
            + LookChar(looks.ByName("Sworn"), 4) + LookChar(looks.ByName("Sworn"), 5) == "!!d!?");
        Check("a way to the NPC first (a door, a portal), then the task: the ! all the same; the second talk is the coming back",
            LookAll(looks.ByName("Culled")) == "d!d?", LookAll(looks.ByName("Culled")));
        Check("a way there with one talk at its end: the reward waits there, the ?", LookAll(looks.ByName("Prize")) == "d?", LookAll(looks.ByName("Prize")));
        Check("something to be, then one talk, and no way there on record: the !", LookAll(looks.ByName("Oath")) == "d!", LookAll(looks.ByName("Oath")));
        Check("a chest opened first, then a talk: that was asked of you, so the talk is the coming back", LookAll(looks.ByName("Keyed")) == "d?d", LookAll(looks.ByName("Keyed")));
        Check("something made first, then a talk: the same", LookAll(looks.ByName("Forged")) == "d?d", LookAll(looks.ByName("Forged")));
        e.StartQuest(looks.ByName("Culled"));
        e.Command("quest next");
        g.Me = Bea.Offset(12, 0, 0);
        t = Run(e, t + 16, 300);
        Check("...and so it is drawn: the ! on the NPC behind the door", Look(d.Last) == "bang" && e.QuestStepIndex == 1 && AimedAt(d.Last, Bea), Look(d.Last));
        g.Me = outside;

        // the fast way: a step of it is a thing on the way (a diamond); the ! waits on the NPC itself
        Engine r = RouteEngine(MiniWorld(null), out g, out d);
        r.SetQuests(MiniQuests());
        r.Command("icon contract");
        g.Me = West;
        t = Run(r, 0, 300);
        r.Command("Bea");
        t = Run(r, t + 16, 1500);
        Check("a mark of your own, far off: the marker on a step of the way there has your icon", Look(d.Last) == "contract"
            && d.Last.Title == "Portal to Town Network" && d.Last.DiamondKey == "diamond", Look(d.Last) + " / " + d.Last.Title);
        r.Command("quest cave bear kill");
        t = Run(r, t + 16, 1500);
        Check("a quest's NPC, far off: the marker on a step of the way there is a diamond", Look(d.Last) == "diamond"
            && d.Last.Title == "Portal to Town Network" && r.QuestStepIndex == 0, Look(d.Last) + " / " + d.Last.Title);
        Check("...in the color of the quest's level against yours (1.12): gray for a task that pays 1,000 xp, at level 126", d.Last.DiamondKey == "diamond" + Engine.Tint(r.Quest, g.MyLevel)
            && d.Last.DiamondKey == "diamond_gray" && g.MyLevel == 126, d.Last.DiamondKey + " / level " + r.Quest.Level);
        g.Me = Bea.Offset(20, 0, 0);
        t = Run(r, t + 16, 1500);
        Check("...at the NPC: the !", Look(d.Last) == "bang" && AimedAt(d.Last, Bea), Look(d.Last));
    }

    static string LookAll(Quest q)
    {
        string s = "";
        for (int i = 0; i < q.Steps.Length; i++) s += LookChar(q, i);
        return s;
    }

    static char LookChar(Quest q, int step)
    {
        switch (Engine.LookOf(q, step))
        {
            case Engine.StepLook.Bang: return '!';
            case Engine.StepLook.Question: return '?';
            default: return 'd';
        }
    }

    static void QuestMarksTests()
    {
        section = "quest: a diamond on each of the step's monsters within reach (1.11)";
        FakeGame g; FakeDrawer d;
        Engine e = QuestEngine(out g, out d);
        int t = Run(e, 0, 300);
        e.Command("quest cave bear kill");
        e.Command("quest next");
        t = Run(e, t + 16, 1200);
        AcPos me = g.Me;
        Check("(the reach as it comes: 75 m)", e.Settings.Reach == 75 && Settings.DefaultReach == 75);
        Check("none in sight: the marker on the step's place, no other diamonds", e.PreyId == 0 && Look(d.Last) == "diamond" && d.Last.MarkCount == 0 && Ids(e) == "");
        AcPos a = me.Offset(10, 0, 0), b = me.Offset(0, 30, 0), c = me.Offset(-50, 0, 0), f = me.Offset(0, -76, 0);
        g.Monster(801, "Cave Bear", b);
        g.Monster(802, "Cave Bear", a);
        g.Monster(803, "Cave Bear", c);
        g.Monster(804, "Cave Bear", f);
        int drawn = d.Frames.Count;
        t = Run(e, t + 16, 1200);
        bool steady = true;
        int both = 0;
        for (int i = drawn; i < d.Frames.Count; i++)
        {
            if (d.Frames[i].MarkCount > 2) steady = false;
            if (d.Frames[i].MarkCount == 2) both++;
        }
        Check("in no frame on the way there did the one out of reach have a diamond, not even until the next pass", steady && both > 0, both.ToString());
        Check("four in sight: the marker on the nearest, a diamond with its label and no icon", e.PreyId == 802 && AimedAt(d.Last, a) && Look(d.Last) == "diamond"
            && d.Last.Title == "Kill 5 Cave Bear", e.PreyId + " " + Look(d.Last));
        Check("...a diamond over each of the others within 75 m, nearest first; none on the one 76 m off", Ids(e) == "801,803" && d.Last.MarkCount == 2
            && MarkOn(d.Last, 0, b) && MarkOn(d.Last, 1, c), Ids(e) + " / " + d.Last.MarkCount);
        // sizes, with no camera to go by: each as big as a lone diamond that far from your eyes
        double eyeB = Math.Sqrt(30 * 30 + (Engine.Hover - Engine.EyeHeight) * (Engine.Hover - Engine.EyeHeight));
        double eyeC = Math.Sqrt(50 * 50 + (Engine.Hover - Engine.EyeHeight) * (Engine.Hover - Engine.EyeHeight));
        Near("...each the size of a diamond that stands alone, for how far it is (30 m)", d.Last.MarkSizes[0], SizeAt(eyeB, Engine.LoneDiamondPerMeter), 1e-4);
        Near("...(50 m)", d.Last.MarkSizes[1], SizeAt(eyeC, Engine.LoneDiamondPerMeter), 1e-4);
        Near("...like the marker's own", d.Last.DiamondSize, SizeAt(DrawnRange(g, d.Last, d.Last.Diamond.Alt), Engine.LoneDiamondPerMeter), 1e-3);
        int mark = g.Chat.Count;
        e.Command("status");
        Check("status counts them", SaidSince(g, mark, " The marker is on the nearest Cave Bear in sight; 2 more within 75 m have a diamond. "), Since(g, mark));
        Check("...and says the reach", SaidSince(g, mark, ", range 60 m, reach 75 m, meters."), Since(g, mark));
        e.Command("size 200");
        t = Run(e, t + 16, 300);
        Near("twice the marker's size: twice the diamonds'", d.Last.MarkSizes[0], 2 * SizeAt(eyeB, Engine.LoneDiamondPerMeter), 2e-4);
        e.Command("size 100");

        // the edge of the reach, up and down counted
        g.Monster(804, "Cave Bear", me.Offset(0, -74, 0));
        t = Run(e, t + 16, 1200);
        Check("74 m off: a diamond", Ids(e) == "801,803,804", Ids(e));
        g.Monster(804, "Cave Bear", me.Offset(0, -40, 65));
        t = Run(e, t + 16, 1200);
        Check("40 m off and 65 m up is 76 m: none", Ids(e) == "801,803", Ids(e));
        g.Monster(804, "Cave Bear", me.Offset(0, -40, 60));
        t = Run(e, t + 16, 1200);
        Check("40 m off and 60 m up is 72 m: a diamond", Ids(e) == "801,803,804", Ids(e));
        // past the range the marker is drawn at (60 m), a diamond is pulled in along the line of sight like the marker
        double mx = ((double)d.Last.Marks[2].Lng + Geo.MapOffset) * 240.0 - me.GlobalX, my = ((double)d.Last.Marks[2].Lat + Geo.MapOffset) * 240.0 - me.GlobalY,
               mz = d.Last.Marks[2].Alt - (me.Z + Engine.EyeHeight);
        Near("a diamond farther off than markers are drawn: pulled in to 60 m from your eyes", Math.Sqrt(mx * mx + my * my + mz * mz), 60, 0.02);
        Check("...in its own direction", Math.Abs(mx) < 0.05 && my < -30 && mz > 40, mx + " " + my + " " + mz);
        double px, py, pz;
        Geo.Place(me.GlobalX, me.GlobalY, me.Z + Engine.EyeHeight, me.Offset(0, -40, 60), Engine.Hover, e.Settings.MaxRange, Engine.FarLift, out px, out py, out pz);
        Check("...hovering, pulled in and lifted exactly the way the marker itself would be over that monster",
            Math.Abs(mx - (px - me.GlobalX)) < 0.02 && Math.Abs(my - (py - me.GlobalY)) < 0.02 && Math.Abs(mz - (pz - me.Z - Engine.EyeHeight)) < 0.02,
            (my - (py - me.GlobalY)) + " " + (mz - (pz - me.Z - Engine.EyeHeight)));
        Near("...and sized for there", d.Last.MarkSizes[2], SizeAt(60, Engine.LoneDiamondPerMeter), 1e-3);
        g.Gone(804);

        // which ones count
        g.Monster(805, "Grizzly", me.Offset(5, 5, 0));                  // another kind
        g.Monster(806, "Cave Bear", ElderBear);                         // the right kind, in a dungeon while you're outdoors
        g.Monster(0, "Cave Bear", me.Offset(6, 0, 0));                  // one the game has no id for
        g.CreaturesUnfiltered = true;                                   // a game that hands over every monster, asked for or not
        drawn = d.Frames.Count;
        t = Run(e, t + 16, 1200);
        Check("another kind, one in another space, one with no id: no diamond, and not the marker", Ids(e) == "801,803" && e.PreyId == 802, Ids(e) + " " + e.PreyId);
        steady = d.Frames.Count > drawn;
        for (int i = drawn; i < d.Frames.Count; i++) if (d.Frames[i].MarkCount != 2) steady = false;
        Check("...in no frame, not even until the next pass", steady);
        g.CreaturesUnfiltered = false;
        g.Gone(805); g.Gone(806); g.Gone(0);

        // another space is out of reach however near its numbers are: a dungeon's landblock lies "under" the land
        AcPos above = Land(0x01, 0x03, 30, 5);
        g.Me = above;
        g.Monster(820, "Cave Bear", above.Offset(15, 0, 0));
        g.Monster(821, "Cave Bear", above.Offset(0, 20, 0));
        g.Monster(822, "Cave Bear", ElderBear);                         // 10 m from you by the numbers, and in a dungeon
        t = Run(e, t + 16, 1200);
        Check("one in a dungeon whose numbers put it 10 m from you, with you outdoors: no diamond", e.PreyId == 820 && Ids(e) == "821"
            && Geo.Distance(above, ElderBear) < 11, e.PreyId + " / " + Ids(e));
        g.Gone(820); g.Gone(821); g.Gone(822);
        g.Me = me;
        t = Run(e, t + 16, 1200);
        Check("(back with the three)", e.PreyId == 802 && Ids(e) == "801,803", e.PreyId + " / " + Ids(e));

        // they move, die and wander off: their diamonds keep up at every pass, without a new look around
        t = RunLooks(e, g, t, 1);
        int looks = g.CreatureLooks;
        AcPos b2 = b.Offset(4, 0, 0);
        g.Monster(801, "Cave Bear", b2);
        t = Run(e, t + 16, 120);
        Check("one of them moves: its diamond follows at the next pass", MarkOn(d.Last, 0, b2) && g.CreatureLooks == looks, g.CreatureLooks - looks + " looks");
        g.Monster(803, "Cave Bear", me.Offset(-80, 0, 0));
        t = Run(e, t + 16, 120);
        Check("one walks out of reach: its diamond goes at the next pass", Ids(e) == "801" && d.Last.MarkCount == 1 && g.CreatureLooks == looks, Ids(e));
        g.Monster(803, "Cave Bear", c);
        t = Run(e, t + 16, 120);
        Check("...back in reach: not before the next look around", Ids(e) == "801" && g.CreatureLooks == looks, Ids(e));
        t = RunLooks(e, g, t, 1);
        t = Run(e, t + 16, 120);
        Check("...then it has its diamond again", Ids(e) == "801,803" && MarkOn(d.Last, 1, c), Ids(e));
        looks = g.CreatureLooks;
        g.ObjectName[803] = "Corpse of Cave Bear";
        t = Run(e, t + 16, 120);
        Check("one dies (the game's thing by that id is a corpse now): its diamond goes at the next pass", Ids(e) == "801" && g.CreatureLooks == looks, Ids(e));
        g.ObjectName[803] = "Cave Bear";
        t = RunLooks(e, g, t, 1);
        t = Run(e, t + 16, 120);
        g.Gone(803);
        looks = g.CreatureLooks;
        t = Run(e, t + 16, 120);
        Check("one is gone from what the game shows: the same", Ids(e) == "801" && d.Last.MarkCount == 1 && g.CreatureLooks == looks, Ids(e));

        // the marker's own one dies: the nearest of the others takes the marker and gives up its diamond
        g.Monster(803, "Cave Bear", c);
        t = RunLooks(e, g, t, 1);
        t = Run(e, t + 16, 120);
        Check("(two with a diamond again)", Ids(e) == "801,803" && e.PreyId == 802, Ids(e));
        g.Gone(802);
        t = Run(e, t + 16, 120);
        Check("the marker's own one is gone: the nearest of the others has the marker now, and no diamond besides", e.PreyId == 801 && AimedAt(d.Last, b2)
            && Ids(e) == "803" && d.Last.MarkCount == 1 && MarkOn(d.Last, 0, c), e.PreyId + " / " + Ids(e));
        mark = g.Chat.Count;
        e.Command("status");
        Check("status with one more", SaidSince(g, mark, " The marker is on the nearest Cave Bear in sight; 1 more within 75 m has a diamond. "), Since(g, mark));
        // one clearly nearer takes the marker: the one that had it keeps a diamond
        g.Monster(807, "Cave Bear", me.Offset(3, 0, 0));
        t = Run(e, t + 16, 1200);
        Check("a nearer one takes the marker: the one that had it gets a diamond instead", e.PreyId == 807 && Ids(e) == "801,803", e.PreyId + " / " + Ids(e));

        // many: the nearest sixteen, and two that are equally far in the order of their ids
        g.Gone(801); g.Gone(803);
        for (int i = 0; i < 20; i++) g.Monster(900 + i, "Cave Bear", me.Offset(0, 10 + (19 - i), 0));
        g.Monster(950, "Cave Bear", me.Offset(-10, 0, 0));
        g.Monster(940, "Cave Bear", me.Offset(0, -10, 0));
        t = Run(e, t + 16, 1200);
        Check("twenty-two of them: sixteen diamonds, on the nearest, and equally far ones by their ids",
            Ids(e) == "919,940,950,918,917,916,915,914,913,912,911,910,909,908,907,906" && d.Last.MarkCount == MarkerFrame.MaxMarks && MarkerFrame.MaxMarks == 16, Ids(e));
        for (int i = 0; i < 20; i++) g.Gone(900 + i);
        g.Gone(950); g.Gone(940);
        g.Monster(801, "Cave Bear", b);
        g.Monster(803, "Cave Bear", c);

        // the reach is yours to set
        mark = g.Chat.Count;
        e.Command("reach 40");
        t = Run(e, t + 16, 120);
        Check("/wp reach 40: said, and the diamonds go by it at once", Said(g, mark) == "[WP] A step that has you kill something: every one of them within 40 m of you gets a diamond.\n"
            && Ids(e) == "801" && e.Settings.Reach == 40 && e.SettingsDirty, Since(g, mark) + Ids(e));
        mark = g.Chat.Count;
        e.Command("reach 0");
        t = Run(e, t + 16, 120);
        Check("/wp reach 0: only the marker's own one", Said(g, mark) == "[WP] A step that has you kill something: only the nearest one in sight is marked.\n"
            && Ids(e) == "" && d.Last.MarkCount == 0 && e.PreyId == 807, Since(g, mark) + Ids(e));
        e.Command("reach 999");
        Check("no more than 300 m", e.Settings.Reach == 300 && Settings.MaxReach == 300, e.Settings.Reach.ToString());
        e.Command("reach -5");
        Check("no less than 0", e.Settings.Reach == 0, e.Settings.Reach.ToString());
        mark = g.Chat.Count;
        e.Command("help");
        Check("help has it", SaidSince(g, mark, " | /wp range 20-200 | /wp reach 0-300 | /wp yards"), Since(g, mark));
        e.Command("reach 75");
        t = Run(e, t + 16, 120);
        Check("back to 75 m: both again", Ids(e) == "801,803", Ids(e));
        // kept with the other settings
        Settings s2 = new Settings();
        e.Settings.Reach = 40;
        s2.FromLines(e.Settings.ToLines());
        Check("the reach is kept in the settings file", s2.Reach == 40 && Array.IndexOf(e.Settings.ToLines(), "Reach=40") > 0);
        s2 = new Settings();
        s2.FromLines(new string[] { "Snap=true", "Reach=nonsense" });
        Check("a file from before 1.11, or one with something else than a number: 75 m", s2.Reach == 75 && new Settings().Reach == 75);
        e.Settings.Reach = 75;

        // off with the rest of it
        e.Command("snap off");
        t = Run(e, t + 16, 300);
        Check("/wp snap off: the marker on the step's place, and no diamonds on monsters", e.PreyId == 0 && Ids(e) == "" && d.Last.MarkCount == 0 && AimedAt(d.Last, BearsNear), Ids(e));
        e.Command("snap on");
        t = Run(e, t + 16, 300);
        Check("/wp snap on: there again", e.PreyId == 807 && Ids(e) == "801,803" && d.Last.MarkCount == 2, Ids(e));
        e.Command("Willa");
        t = Run(e, t + 16, 300);
        Check("the quest on hold: your own mark, and no diamonds", !e.QuestFollowed && Ids(e) == "" && d.Last.MarkCount == 0 && Look(d.Last) == "bang", Ids(e));
        e.Command("quest");
        t = Run(e, t + 16, 300);
        Check("the quest's marker back: the diamonds too", e.PreyId == 807 && Ids(e) == "801,803" && d.Last.MarkCount == 2, Ids(e));
        g.CreatureLookThrows = true;
        t = Run(e, t + 16, 1500);
        Check("the game can't be asked any more: the marker back on the step's place, the diamonds gone", e.PreyId == 0 && Ids(e) == "" && d.Last.MarkCount == 0
            && e.PreyError.Length > 0, Ids(e));
        g.CreatureLookThrows = false;
        e.Command("snap on");
        t = Run(e, t + 16, 300);
        Check("...asked again: all back", e.PreyId == 807 && Ids(e) == "801,803", Ids(e));
        g.ObjectLookThrows = true;
        t = Run(e, t + 16, 300);
        Check("the game can't say where a monster is any more: the same", e.PreyId == 0 && Ids(e) == "" && d.Last.MarkCount == 0 && e.PreyError.Length > 0, Ids(e));
        g.ObjectLookThrows = false;
        e.Command("snap on");
        t = Run(e, t + 16, 300);

        // what chat says when one comes in sight goes by the reach that is set
        g.Gone(801); g.Gone(803); g.Gone(807);
        t = Run(e, t + 16, 300);
        e.Command("reach 40");
        e.Command("quest back");
        e.Command("quest next");
        mark = g.Chat.Count;
        g.Monster(801, "Cave Bear", b);
        t = Run(e, t + 16, 1200);
        Check("the line that says one is in sight names the reach that is set",
            SaidSince(g, mark, "[WP] Cave Bear in sight: the marker goes on the nearest one, a diamond on every other one within 40 m (/wp reach). /wp snap off keeps the marker on the step's place."), Since(g, mark));
        g.Gone(801);
        t = Run(e, t + 16, 300);
        e.Command("reach 0");
        e.Command("quest back");
        e.Command("quest next");
        mark = g.Chat.Count;
        g.Monster(801, "Cave Bear", b);
        t = Run(e, t + 16, 1200);
        Check("...and with a reach of 0 it says nothing of other diamonds",
            SaidSince(g, mark, "[WP] Cave Bear in sight: the marker goes on the nearest one. /wp snap off keeps the marker on the step's place."), Since(g, mark));
        e.Command("reach 75");
        g.Monster(803, "Cave Bear", c);
        g.Monster(807, "Cave Bear", me.Offset(3, 0, 0));
        t = Run(e, t + 16, 1200);
        Check("(the three again, for what follows)", e.PreyId == 807 && Ids(e) == "801,803", e.PreyId + " / " + Ids(e));

        // the step's place while none is in sight, and a step that isn't about monsters
        g.Gone(801); g.Gone(803); g.Gone(807);
        t = Run(e, t + 16, 300);
        Check("none left: no diamonds but the marker's, on the step's place", e.PreyId == 0 && d.Last.MarkCount == 0 && Look(d.Last) == "diamond" && AimedAt(d.Last, BearsNear));
        g.Monster(801, "Cave Bear", b);
        g.Monster(803, "Cave Bear", c);
        e.Command("quest next");
        t = Run(e, t + 16, 1200);
        Check("a talk step, bears all around: none of that", e.PreyId == 0 && Ids(e) == "" && d.Last.MarkCount == 0 && Look(d.Last) == "question", Ids(e));
        e.Command("quest back");
        t = Run(e, t + 16, 1200);
        Check("back on the kill step: the marker and a diamond", e.PreyId == 801 && Ids(e) == "803" && d.Last.MarkCount == 1, e.PreyId + " / " + Ids(e));

        // with the game's camera: each diamond flat to the screen, and sized by its own depth into it
        g.Cam = View(me.Offset(0, -12, 4), 0, 10);
        g.HaveCamera = true;
        t = Run(e, t + 16, 300);
        MarkerFrame fr = d.Last;
        double sx, sy, depth;
        Project(g.Cam, fr.Marks[0], out sx, out sy, out depth);
        Check("with the camera: drawn flat", fr.Flat && fr.MarkCount == 1 && MarkOn(fr, 0, c));
        Near("...the diamond's size goes by its own depth into the screen", fr.MarkSizes[0], depth * Engine.LoneDiamondPerMeter, 1e-3);
        double mainDepth;
        Project(g.Cam, fr.Diamond, out sx, out sy, out mainDepth);
        Check("...which is not the marker's (30 m ahead against 50 m to the side)", Math.Abs(depth - mainDepth) > 10, depth + " " + mainDepth);
        double fx = ((double)fr.Marks[0].FaceLng - fr.Marks[0].Lng) * 240.0, fy = ((double)fr.Marks[0].FaceLat - fr.Marks[0].Lat) * 240.0, fz = fr.Marks[0].FaceAlt - fr.Marks[0].Alt;
        Check("...and it is turned straight back along the camera's line of sight", Math.Abs(fx + g.Cam.Fx * Engine.FaceAway - g.Cam.Ry * Engine.FaceTurn) < 0.5
            && Math.Abs(fy + g.Cam.Fy * Engine.FaceAway + g.Cam.Rx * Engine.FaceTurn) < 0.5 && Math.Abs(fz + g.Cam.Fz * Engine.FaceAway) < 0.5, fx + " " + fy + " " + fz);
        AcPos behind = me.Offset(0, -30, 0);
        g.Monster(808, "Cave Bear", behind);
        t = Run(e, t + 16, 1200);
        fr = d.Last;
        Project(g.Cam, fr.Marks[0], out sx, out sy, out depth);
        Check("one behind the camera has its diamond all the same", fr.MarkCount == 2 && MarkOn(fr, 0, behind) && depth < 0, Ids(e) + " " + depth);
        Near("...with a size that is none the worse for it (as if 1 m deep into the screen)", fr.MarkSizes[0], Engine.MinDepth * Engine.LoneDiamondPerMeter, 1e-6);
        g.Gone(808);
        g.HaveCamera = false;
    }

    // ============================================================================================
    // 1.9: on a step that has you kill something, the marker goes on the nearest of its monsters in sight,
    // stays on that one until it is gone or another is clearly nearer, and goes back to the step's place
    // when none is in sight.
    static void QuestPreyTests()
    {
        section = "quest: a step's monsters in sight";
        FakeGame g; FakeDrawer d;
        Engine e = QuestEngine(out g, out d);
        int t = Run(e, 0, 300);
        e.Command("quest cave bear kill");
        t = Run(e, t + 16, 1500);
        Check("a talk step: the game isn't asked for monsters", g.CreatureLooks == 0 && e.PreyId == 0, g.CreatureLooks.ToString());
        e.Command("quest next");
        int looks = g.CreatureLooks;
        t = Run(e, t + 16, 3000);
        Check("none in sight: the marker is on the step's place", e.PreyId == 0 && AimedAt(d.Last, BearsNear) && d.Last.Title == "Kill 5 Cave Bear", d.Last.Title);
        Check("the game is asked about once a second, not at every pass", g.CreatureLooks - looks >= 3 && g.CreatureLooks - looks <= 5, (g.CreatureLooks - looks).ToString());

        int mark = g.Chat.Count;
        string kept = e.Settings.LastTarget;
        AcPos b1 = g.Me.Offset(100, 0, 0);
        g.Monster(701, "Cave Bear", b1);
        int drawn = d.Frames.Count;
        t = Run(e, t + 16, 1200);
        Check("one in sight: the marker goes on it", e.PreyId == 701 && AimedAt(d.Last, b1), e.PreyId.ToString());
        bool clean = d.Frames.Count > drawn;
        for (int i = drawn; i < d.Frames.Count; i++) if (!AimedAt(d.Frames[i], BearsNear) && !AimedAt(d.Frames[i], b1)) clean = false;
        Check("...and on the way there no frame stood anywhere but on the place or on the monster", clean);
        Check("...said once, with how to switch it off",
            Said(g, mark) == "[WP] Cave Bear in sight: the marker goes on the nearest one, a diamond on every other one within 75 m (/wp reach). /wp snap off keeps the marker on the step's place.\n", Since(g, mark));
        Check("...the label is the step, and how far that one is", d.Last.Title == "Kill 5 Cave Bear" && d.Last.Text == Geo.FormatDistance(100, false), d.Last.Text);
        Check("...the window says which is meant", e.TargetLine == "Cave Bear"
            && e.DistanceLine == Geo.FormatDistance(100, false) + " " + Geo.Compass(g.Me, b1) + " (the nearest one in sight)", e.DistanceLine);
        Check("...what is kept for the next login is the step's place, not the monster", e.Settings.LastTarget == kept && At(e.Target.Pos, BearsNear) && e.Target.Name == "Cave Bear");
        mark = g.Chat.Count;
        e.Command("status");
        Check("...status says where the marker is", SaidSince(g, mark, "marker on the nearest Cave Bear in sight.") && SaidSince(g, mark, " The marker is on the nearest Cave Bear in sight."), Since(g, mark));

        // it moves: the marker follows at every pass; the arrow over your head is aimed again only now and then
        int serial = d.Last.PointerSerial;
        b1 = b1.Offset(0, 2, 0);
        g.Monster(701, "Cave Bear", b1);
        looks = g.CreatureLooks;
        t = Run(e, t + 16, 200);
        Check("it moves a little: the marker follows at the next pass, with no new look around", AimedAt(d.Last, b1) && g.CreatureLooks == looks);
        Check("...and the arrow isn't made again for that", d.Last.PointerSerial == serial, (d.Last.PointerSerial - serial).ToString());
        b1 = b1.Offset(0, 2, 0);
        g.Monster(701, "Cave Bear", b1);
        t = Run(e, t + 16, 200);
        Check("it has moved more than " + Engine.PreyArrowMeters + " m: the arrow is aimed again, once", AimedAt(d.Last, b1) && d.Last.PointerSerial == serial + 1, (d.Last.PointerSerial - serial).ToString());

        // no hopping: another one has to be clearly nearer, by share and by meters
        mark = g.Chat.Count;
        AcPos b2 = g.Me.Offset(0, -90, 0), b3 = g.Me.Offset(-61, 0, 0);
        g.Monster(702, "Cave Bear", b2);
        g.Monster(703, "Cave Bear", b3);
        t = Run(e, t + 16, 1200);
        Check("others somewhat nearer (90 m and 61 m against 100): the marker stays", e.PreyId == 701 && AimedAt(d.Last, b1), e.PreyId.ToString());
        b3 = g.Me.Offset(-59, 0, 0);
        g.Monster(703, "Cave Bear", b3);
        t = Run(e, t + 16, 1200);
        Check("one under 0.6 of the way (59 m): it takes the marker", e.PreyId == 703 && AimedAt(d.Last, b3) && d.Last.PointerSerial == serial + 2, e.PreyId.ToString());
        Check("...without another line", g.Chat.Count == mark, Since(g, mark));
        b3 = g.Me.Offset(-20, 0, 0);
        g.Monster(703, "Cave Bear", b3);
        b2 = g.Me.Offset(0, -11, 0);
        g.Monster(702, "Cave Bear", b2);
        t = Run(e, t + 16, 1200);
        Check("under 0.6 of the way but only 9 m nearer (11 m against 20): the marker stays", e.PreyId == 703 && AimedAt(d.Last, b3), e.PreyId.ToString());
        b2 = g.Me.Offset(0, -9, 0);
        g.Monster(702, "Cave Bear", b2);
        t = Run(e, t + 16, 1200);
        Check("11 m nearer (9 m against 20): it takes the marker", e.PreyId == 702 && AimedAt(d.Last, b2), e.PreyId.ToString());

        // killed or gone: the next one, at once (the game was asked a moment ago, so the next look is a second off)
        t = RunLooks(e, g, t, 1);
        g.Gone(702);
        t = Run(e, t + 16, 120);
        Check("the one it was on is gone: the next nearest at the next pass, not a second later", e.PreyId == 703 && AimedAt(d.Last, b3), e.PreyId.ToString());
        t = RunLooks(e, g, t, 1);
        g.ObjectName[703] = "Corpse of Cave Bear";
        t = Run(e, t + 16, 120);
        Check("the game's thing by that id is something else now: the next one", e.PreyId == 701 && AimedAt(d.Last, b1), e.PreyId.ToString());
        mark = g.Chat.Count;
        g.Gone(703);
        g.Gone(701);
        t = Run(e, t + 16, 200);
        Check("none left in sight: back on the step's place, without a word", e.PreyId == 0 && AimedAt(d.Last, BearsNear) && g.Chat.Count == mark, Since(g, mark));
        mark = g.Chat.Count;
        e.Command("status");
        Check("...and status is back to the target", SaidSince(g, mark, "marker on the target.") && !SaidSince(g, mark, "in sight"), Since(g, mark));

        // how far "in sight" goes, and how long the marker's own one stays its own
        AcPos home = g.Me;
        g.Monster(704, "Cave Bear", home.Offset(301, 0, 0));
        t = Run(e, t + 16, 1200);
        Check("301 m off is not in sight", e.PreyId == 0);
        g.Monster(704, "Cave Bear", home.Offset(299, 0, 0));
        t = Run(e, t + 16, 1200);
        Check("299 m off is", e.PreyId == 704, e.PreyId.ToString());
        g.Me = home.Offset(-50, 0, 0);
        t = Run(e, t + 16, 300);
        Check("the marker's own one stays its own out to " + Engine.PreyKeep + " m (349 m)", e.PreyId == 704, e.PreyId.ToString());
        g.Me = home.Offset(-52, 0, 0);
        t = Run(e, t + 16, 300);
        Check("past that it is left behind (351 m)", e.PreyId == 0 && AimedAt(d.Last, BearsNear), e.PreyId.ToString());
        g.Me = home;
        g.Gone(704);

        // which monsters count
        g.Monster(705, "Grizzly", home.Offset(30, 0, 0));               // another kind
        g.Monster(707, "Cave Bear", ElderBear);                         // the right kind, in a dungeon while you're outdoors
        g.Monster(706, "", home.Offset(10, 0, 0));                      // something with no name
        t = Run(e, t + 16, 1200);
        Check("another kind, one in another space, one with no name: none of them", e.PreyId == 0, e.PreyId.ToString());
        g.CreaturesUnfiltered = true;
        t = Run(e, t + 16, 1200);
        Check("...also when the game hands over every monster it shows: the engine goes by the names itself", e.PreyId == 0, e.PreyId.ToString());
        g.CreaturesUnfiltered = false;
        AcPos b8 = home.Offset(0, 40, 0);
        g.Monster(708, "CAVE BEAR", b8);
        t = Run(e, t + 16, 1200);
        Check("names compare without case", e.PreyId == 708 && AimedAt(d.Last, b8), e.PreyId.ToString());
        g.Gone(705); g.Gone(706); g.Gone(707); g.Gone(708);
        Check("Wanted: no names, no name", !Engine.Wanted("Cave Bear", null) && !Engine.Wanted("Cave Bear", new string[0]) && !Engine.Wanted(null, new string[] { "Cave Bear" })
            && !Engine.Wanted("", new string[] { "" }) && Engine.Wanted("grizzly", new string[] { "Cave Bear", "Grizzly" }) && !Engine.Wanted("Cave Bears", new string[] { "Cave Bear" }));

        // the count, the label up close, a height
        AcPos b9 = home.Offset(50, 0, 0);
        g.Monster(709, "Cave Bear", b9);
        t = Run(e, t + 16, 1200);
        e.ChatLine("You have killed 1 Cave Bears! You must kill 5 to complete your task.");
        t = Run(e, t + 16, 400);
        Check("a kill counts on the marker while it stands on a monster", e.PreyId == 709 && d.Last.Title == "Kill 5 Cave Bear (1 of 5)", d.Last.Title);
        g.Monster(0, "Cave Bear", home.Offset(5, 0, 0));
        t = Run(e, t + 16, 1200);
        Check("a thing the game has no id for is nobody's target, however near", e.PreyId == 709, e.PreyId.ToString());
        g.Gone(0);
        mark = g.Chat.Count;
        g.Me = b9.Offset(-2, 0, 0);
        t = Run(e, t + 16, 400);
        Check("standing at it: no \"You're at\", nothing said", e.PreyId == 709 && g.Chat.Count == mark, Since(g, mark));
        Check("...and the label is put away up close, as at any spot", d.Last.TextSize == 0 && d.Last.Text == "" && !d.Last.Pointer);
        g.Me = home;
        AcPos up = home.Offset(30, 0, 12);
        g.Monster(709, "Cave Bear", up);
        t = Run(e, t + 16, 600);
        Check("one that stands higher: the label says how far up", d.Last.Text == Geo.FormatDistance(Geo.Distance(home, up), false) + "  (" + Geo.FormatDistance(12, false) + " up)", d.Last.Text);
        g.Monster(709, "Cave Bear", home.Offset(30, 0, 2));
        t = Run(e, t + 16, 600);
        Check("two meters up is not worth a word", d.Last.Text == Geo.FormatDistance(Geo.Distance(home, home.Offset(30, 0, 2)), false), d.Last.Text);
        // nearest is as the crow flies, height and all: a dungeon has floors
        g.Gone(709);
        g.Monster(710, "Cave Bear", home.Offset(30, 0, 40));            // 30 m off over the ground and 40 m up: 50 m away
        g.Monster(711, "Cave Bear", home.Offset(45, 0, 0));             // 45 m away, on your level
        t = Run(e, t + 16, 1200);
        Check("nearest counts the height: 45 m on your level beats 30 m off and 40 m up", e.PreyId == 711, e.PreyId.ToString());
        g.Gone(710);
        g.Gone(711);
        g.Monster(712, "Cave Bear", home.Offset(10, 0, 40));            // 41 m away, nearly straight up
        t = Run(e, t + 16, 1200);
        g.Monster(713, "Cave Bear", home.Offset(20, 0, 0));             // 20 m away: under 0.6 of 41 m, and 21 m nearer
        t = Run(e, t + 16, 1200);
        Check("...and so does the way to the marker's own one: 41 m off, nearly straight up, gives way to one 20 m off", e.PreyId == 713, e.PreyId.ToString());
        g.Gone(712);
        g.Gone(713);
        g.Monster(709, "Cave Bear", home.Offset(30, 0, 2));
        t = Run(e, t + 16, 1200);

        // your own mark puts the quest on hold: its monsters are nothing to the marker then
        mark = g.Chat.Count;
        e.Command("Willa");
        looks = g.CreatureLooks;
        t = Run(e, t + 16, 1500);
        Check("your own mark: the quest waits, and the game isn't asked for monsters", !e.QuestFollowed && e.PreyId == 0 && d.Last.Title == "Willa" && g.CreatureLooks == looks, d.Last.Title);
        mark = g.Chat.Count;
        e.Command("quest");
        t = Run(e, t + 16, 300);
        Check("picked up again: on the monster again, and said again for the step", e.QuestFollowed && e.PreyId == 709
            && SaidSince(g, mark, "Cave Bear in sight: the marker goes on the nearest one, a diamond on every other one within 75 m (/wp reach)."), Since(g, mark));

        // the last kill: on to the NPC
        e.ChatLine("You have killed 5 Cave Bears! Your task is complete!");
        looks = g.CreatureLooks;
        t = Run(e, t + 16, 2000);
        Check("the last kill: on to the NPC, monsters or not", e.QuestStepIndex == 2 && e.PreyId == 0 && AimedAt(d.Last, Bea) && d.Last.Title == "Go back to Bea", d.Last.Title);
        Check("...and the game isn't asked any more", g.CreatureLooks == looks, (g.CreatureLooks - looks).ToString());

        // ---- which steps
        section = "quest: which steps go by monsters in sight";
        e = QuestEngine(out g, out d);
        t = Run(e, 0, 300);
        home = g.Me;
        mark = g.Chat.Count;
        e.Command("quest bear fang for bea");
        AcPos gz = home.Offset(0, 70, 0);
        g.Monster(801, "Grizzly", gz);
        t = Run(e, t + 16, 1200);
        Check("a loot step: one of its monsters in sight takes the marker", e.Quest.Id == 1 && e.PreyId == 801 && AimedAt(d.Last, gz)
            && SaidSince(g, mark, "Grizzly in sight: the marker goes on the nearest one, a diamond on every other one within 75 m (/wp reach)."), Since(g, mark));
        AcPos cb = home.Offset(0, 20, 0);
        g.Monster(802, "Cave Bear", cb);
        t = Run(e, t + 16, 1200);
        Check("...whichever of its kinds is nearest", e.PreyId == 802 && AimedAt(d.Last, cb), e.PreyId.ToString());
        g.Pack[501] = 1;
        t = Run(e, t + 16, 1200);
        Check("the item is in the pack: the hand-in step's marker is on its NPC", e.QuestStepIndex == 1 && e.PreyId == 0 && AimedAt(d.Last, Bea), e.PreyId.ToString());
        g.Pack.Clear();
        e.Command("quest odd");
        looks = g.CreatureLooks;
        t = Run(e, t + 16, 1500);
        Check("a talk step whose NPC goes by a monster's name: not looked for", e.Quest.Id == 11 && e.QuestStepIndex == 0 && e.PreyId == 0 && g.CreatureLooks == looks,
            e.Quest.Id + " " + e.PreyId + " " + (g.CreatureLooks - looks));
        // a boss to kill, in a dungeon
        e.Command("quest shrine");
        e.Command("quest next");
        e.Command("quest next");
        g.Me = ElderBear.Offset(30, 0, 0);
        AcPos boss = ElderBear.Offset(12, 0, 4);
        g.Monster(803, "Elder Bear", boss);
        t = Run(e, t + 16, 1200);
        Check("a boss to kill, in a dungeon: the marker is on the boss", e.Quest.Id == 7 && e.QuestStepIndex == 2 && e.PreyId == 803 && AimedAt(d.Last, boss),
            e.QuestStepIndex + " " + e.PreyId);
        Check("...with the distance measured in the dungeon, height and all", d.Last.Text == Geo.FormatDistance(Geo.Distance(g.Me, boss), false) + "  (" + Geo.FormatDistance(4, false) + " up)", d.Last.Text);
        mark = g.Chat.Count;
        g.Gone(803);
        t = Run(e, t + 16, 600);
        Check("the boss gone while you stand in its dungeon: the marker is on its place, and being in the dungeon isn't news", e.PreyId == 0 && AimedAt(d.Last, ElderBear)
            && g.Chat.Count == mark, Since(g, mark));
        g.Monster(803, "Elder Bear", boss);
        g.Me = home;
        t = Run(e, t + 16, 600);
        Check("you outdoors, the boss in the dungeon: not the marker's", e.PreyId == 0, e.PreyId.ToString());
        g.Me = Land(0x01, 0x03, 32, 5);
        t = Run(e, t + 16, 1200);
        Check("on the ground right above the boss, the same spot on the map: another space, still not the marker's", e.PreyId == 0 && Geo.Distance2D(g.Me, boss) < 1,
            e.PreyId + " " + Geo.Distance2D(g.Me, boss));
        g.Me = home;
        t = Run(e, t + 16, 600);
        // the step's place is in a dungeon you are not in; one of them shows up out here, and goes again
        string outside = e.DistanceLine;
        mark = g.Chat.Count;
        AcPos stray = home.Offset(25, 0, 0);
        g.Monster(805, "Elder Bear", stray);
        t = Run(e, t + 16, 1200);
        Check("one of them out here while the step's place is in a dungeon: the marker is on it", e.PreyId == 805 && AimedAt(d.Last, stray) && d.Last.Title == "Kill Elder Bear", d.Last.Title);
        g.Gone(805);
        g.Gone(803);
        t = Run(e, t + 16, 600);
        Check("gone again: things are as before, and what was said about the way in isn't said twice", e.PreyId == 0 && e.DistanceLine == outside
            && outside.StartsWith("Way in: Mine Entrance", StringComparison.Ordinal) && g.Chat.Count == mark, Since(g, mark) + " | " + e.DistanceLine);

        // ---- the switch
        section = "quest: monsters in sight, switched off";
        e = QuestEngine(out g, out d);
        t = Run(e, 0, 300);
        Check("on as it comes", e.Settings.Snap);
        e.Command("quest cave bear kill");
        e.Command("quest next");
        AcPos sb = g.Me.Offset(60, 0, 0);
        g.Monster(901, "Cave Bear", sb);
        t = Run(e, t + 16, 600);
        Check("(the marker is on the bear)", e.PreyId == 901);
        mark = g.Chat.Count;
        e.SettingsDirty = false;
        e.Command("snap off");
        Check("snap off says what it means, and is a setting", Said(g, mark) == "[WP] The marker stays on a step's place, also when one of its monsters is in sight.\n"
            && !e.Settings.Snap && e.SettingsDirty, Since(g, mark));
        looks = g.CreatureLooks;
        t = Run(e, t + 16, 1500);
        Check("...the marker is back on the place, and the game isn't asked", e.PreyId == 0 && AimedAt(d.Last, BearsNear) && g.CreatureLooks == looks, (g.CreatureLooks - looks).ToString());
        mark = g.Chat.Count;
        e.Command("status");
        Check("...status says it is off", SaidSince(g, mark, " Monsters in sight: not looked for (/wp snap on)."), Since(g, mark));
        string[] lines = e.Settings.ToLines();
        Check("...kept in the settings file", Array.IndexOf(lines, "Snap=false") >= 0);
        Settings fresh = new Settings();
        Check("a settings file from before 1.9 has it on", fresh.Snap);
        fresh.FromLines(lines);
        Check("read back: off", !fresh.Snap);
        fresh.Reset();
        Check("reset: on", fresh.Snap);
        mark = g.Chat.Count;
        e.Command("snap on");
        t = Run(e, t + 16, 300);
        Check("snap on: on the monster again at once", e.Settings.Snap && e.PreyId == 901 && AimedAt(d.Last, sb)
            && Said(g, mark) == "[WP] A step that has you kill something: when one of them is in sight, the marker goes on the nearest.\n", Since(g, mark));
        mark = g.Chat.Count;
        e.Command("snap sideways");
        Check("snap with anything else is no switch", e.Settings.Snap && !SaidSince(g, mark, "The marker stays"));
        // a setting changed: the game is asked again right away, not at the next full second
        g.Gone(901);
        t = RunLooks(e, g, t, 1);
        g.Monster(902, "Cave Bear", sb);
        e.Command("size 104");
        t = Run(e, t + 16, 150);
        Check("a setting changed just after a look: asked again at once", e.PreyId == 902, e.PreyId.ToString());
        g.Gone(902);
        g.Monster(901, "Cave Bear", sb);
        e.Command("quest cave bear kill");
        e.Command("quest next");

        // ---- after a relog
        string[] saved = e.Settings.ToLines();
        FakeGame g2; FakeDrawer d2;
        Engine e2 = QuestEngine(out g2, out d2);
        e2.Settings.FromLines(saved);
        e2.Settings.Routes = false;
        g2.Monster(901, "Cave Bear", g2.Me.Offset(60, 0, 0));
        mark = g2.Chat.Count;
        e2.RestoreTarget();
        int t2 = Run(e2, 0, 600);
        Check("after a relog: the step comes back, and the marker is on the monster in sight", e2.QuestStepIndex == 1 && e2.PreyId == 901
            && SaidSince(g2, mark, "Step 2 of 3: Kill 5 Cave Bear.") && SaidSince(g2, mark, "Cave Bear in sight"), Since(g2, mark));

        // ---- with the fast way
        section = "quest: monsters in sight, and the fast way";
        e = RouteEngine(MiniWorld(null), out g, out d);
        e.SetQuests(MiniQuests());
        g.Me = West;
        t = Run(e, 0, 600);
        e.Command("quest cave bear kill");
        e.Command("quest next");
        t = Run(e, t + 16, 1200);
        Check("(a far kill step has its fast way)", d.Last != null && d.Last.Title == "Portal to Town Network", d.Last == null ? "" : d.Last.Title);
        string routeLine = e.DistanceLine;
        int plans = e.PlansMade;
        mark = g.Chat.Count;
        AcPos wb = g.Me.Offset(0, 80, 0);
        g.Monster(950, "Cave Bear", wb);
        t = Run(e, t + 16, 1200);
        Check("one of them in sight on the way: the marker is on it", e.PreyId == 950 && AimedAt(d.Last, wb) && d.Last.Title == "Kill 5 Cave Bear", d.Last.Title);
        for (int i = 0; i < 20; i++)
        {
            wb = wb.Offset(3, 0, 0);
            g.Monster(950, "Cave Bear", wb);
            t = Run(e, t + 16, 200);
        }
        Check("it runs about: followed, and no way is worked out for it", e.PreyId == 950 && AimedAt(d.Last, wb) && e.PlansMade == plans, (e.PlansMade - plans).ToString());
        Check("...nothing said but the one line", Said(g, mark) == "[WP] Cave Bear in sight: the marker goes on the nearest one, a diamond on every other one within 75 m (/wp reach). /wp snap off keeps the marker on the step's place.\n", Since(g, mark));
        mark = g.Chat.Count;
        g.Gone(950);
        t = Run(e, t + 16, 1200);
        Check("gone: the way is shown again where it was, without being said again", e.PreyId == 0 && d.Last.Title == "Portal to Town Network" && e.DistanceLine == routeLine
            && g.Chat.Count == mark, Since(g, mark) + " | " + e.DistanceLine);
        // the way is not followed while a monster holds the marker: what there is to say about it waits
        g.Monster(952, "Cave Bear", g.Me.Offset(0, 50, 0));
        t = Run(e, t + 16, 1200);
        mark = g.Chat.Count;
        g.Me = BearsNear.Offset(-100, 0, 0);
        AcPos along = g.Me.Offset(0, 30, 0);
        g.Monster(952, "Cave Bear", along);
        t = Run(e, t + 16, 1500);
        Check("walked nearly there with one of them in sight all the way: on it, and not a word about the way", e.PreyId == 952 && AimedAt(d.Last, along) && g.Chat.Count == mark, Since(g, mark));
        g.Gone(952);
        t = Run(e, t + 16, 1200);
        Check("it is gone: now the way is looked at, and running is what is left of it", e.PreyId == 0 && AimedAt(d.Last, BearsNear)
            && Said(g, mark) == "[WP] From here it's quicker on foot. The marker is on Cave Bear.\n", Since(g, mark));
        g.Me = West;
        t = Run(e, t + 16, 1200);
        // routes switched off while a monster holds the marker: nothing breaks, and the plain marker comes back
        g.Monster(951, "Cave Bear", g.Me.Offset(0, 50, 0));
        t = Run(e, t + 16, 1200);
        e.Command("route off");
        t = Run(e, t + 16, 600);
        Check("routes switched off meanwhile: still on the monster", e.PreyId == 951 && d.Last.Title == "Kill 5 Cave Bear");
        g.Gone(951);
        t = Run(e, t + 16, 600);
        Check("...and then straight at the step's place", e.PreyId == 0 && d.Last.Title == "Kill 5 Cave Bear" && AimedAt(d.Last, e.Target.Pos), d.Last.Title);

        // ---- a game that can't or won't say
        section = "quest: a game that won't say what it shows";
        e = QuestEngine(out g, out d);
        t = Run(e, 0, 300);
        e.Command("quest cave bear kill");
        e.Command("quest next");
        AcPos eb = g.Me.Offset(40, 0, 0);
        g.Monster(960, "Cave Bear", eb);
        t = Run(e, t + 16, 600);
        Check("(on the bear)", e.PreyId == 960 && e.PreyError == "");
        mark = g.Chat.Count;
        g.CreatureLookThrows = true;
        t = RunLooks(e, g, t, 1);
        t = Run(e, t + 16, 200);
        Check("the look around throws: the marker goes back to the step's place", e.PreyId == 0 && e.PreyError == "InvalidOperationException: the world went away"
            && AimedAt(d.Last, BearsNear), e.PreyError);
        Check("...nothing said in chat about it", g.Chat.Count == mark, Since(g, mark));
        looks = g.CreatureLooks;
        t = Run(e, t + 16, 3000);
        Check("...and the game isn't asked again", g.CreatureLooks == looks && e.PreyId == 0, (g.CreatureLooks - looks).ToString());
        mark = g.Chat.Count;
        e.Command("status");
        Check("...status says why", SaidSince(g, mark, " Monsters in sight: not looked for after an error (InvalidOperationException: the world went away); /wp snap on tries again."), Since(g, mark));
        g.CreatureLookThrows = false;
        e.Command("snap on");
        t = Run(e, t + 16, 300);
        Check("snap on tries again", e.PreyId == 960 && e.PreyError == "", e.PreyError);
        // the game answers "can't say": after three in a row the asking stops; an answer in between starts the count again
        g.CreatureLookFails = true;
        t = RunLooks(e, g, t, 2);
        Check("can't say, twice: still on the one it has, still asking", e.PreyId == 960 && e.PreyError == "", e.PreyError);
        g.CreatureLookFails = false;
        t = RunLooks(e, g, t, 1);
        g.CreatureLookFails = true;
        t = RunLooks(e, g, t, 2);
        Check("an answer in between: counted from the start again", e.PreyId == 960 && e.PreyError == "", e.PreyError);
        t = RunLooks(e, g, t, 1);
        t = Run(e, t + 16, 200);
        Check("can't say, three times in a row: the marker goes back to the place and the asking stops", e.PreyId == 0
            && e.PreyError == "the game didn't say which monsters it shows" && AimedAt(d.Last, BearsNear), e.PreyError);
        // a step coming up starts afresh: the game is asked again, and its misses are counted from the start
        e.Command("quest back");
        e.Command("quest next");
        t = RunLooks(e, g, t, 1);
        Check("the step coming up again asks afresh, and one more miss is one miss", e.PreyError == "", e.PreyError);
        g.CreatureLookFails = false;
        t = Run(e, t + 16, 1200);
        Check("...and with an answer the marker is on the monster", e.PreyId == 960 && e.PreyError == "", e.PreyError);
        g.ObjectLookThrows = true;
        t = Run(e, t + 16, 400);
        Check("the game throws when asked where the marker's own monster is: back to the place as well", e.PreyId == 0
            && e.PreyError == "InvalidOperationException: no such thing" && AimedAt(d.Last, BearsNear), e.PreyError);
        g.ObjectLookThrows = false;
        looks = g.CreatureLooks;
        e.Command("size 110");
        t = Run(e, t + 16, 300);
        Check("any setting changed tries again", e.PreyId == 960 && e.PreyError == "" && g.CreatureLooks > looks, e.PreyError);
    }

    static void QuestRouteTests()
    {
        section = "quest: with the fast routes";
        FakeGame g; FakeDrawer d;
        Engine e = RouteEngine(MiniWorld(null), out g, out d);
        e.SetQuests(MiniQuests());
        g.Me = West;
        int t = Run(e, 0, 600);
        int mark = g.Chat.Count;
        e.Command("quest cave bear kill");
        t = Run(e, t + 16, 1200);
        Check("a far step gets the fast way like any waypoint", SaidSince(g, mark, "Fastest way to Bea:") && SaidSince(g, mark, "Portal to Town Network"), Since(g, mark));
        Check("the marker is on the way's first step", d.Last != null && d.Last.Title == "Portal to Town Network", d.Last == null ? "" : d.Last.Title);
        mark = g.Chat.Count;
        e.Command("quest again");
        t = Run(e, t + 16, 1200);
        Check("marking the step again says the way in one line, not the list", SaidSince(g, mark, "The fast way there has 3 steps")
            && !SaidSince(g, mark, "Fastest way to Bea:") && !SaidSince(g, mark, "[WP] 1. "), Since(g, mark));
        e.ChatLine("Bea tells you, \"So, you wish to hunt?\"");
        t = Run(e, t + 16, 1200);
        Check("the next step plans from scratch", e.QuestStepIndex == 1 && e.Target.Name == "Cave Bear");
        // a step inside a dungeon you're not in: the marker goes to the way in
        e.Command("quest miner");
        g.Me = East.Offset(280, 280, 0);
        t = Run(e, t + 16, 1200);
        Check("a step in a dungeon: the marker is on the way in", d.Last != null && d.Last.Title == "Mine Entrance", d.Last == null ? "" : d.Last.Title);
        mark = g.Chat.Count;
        t = Walk(e, g, t, East.Offset(300, 300, 0), MineIn);
        Check("inside, the marker is on the step", d.Last.Title == "Open Ore Chest for Ore Chunk (3 of them)", d.Last.Title);
        g.Pack[504] = 1;
        t = Run(e, t + 16, 1200);
        Check("a long step makes room for its count", d.Last.Title == "Open Ore Chest for Ore Chunk.. (1 of 3)" && d.Last.Title.Length <= 40, d.Last.Title);
        g.Pack.Clear();
        e.Settings.Routes = true;
        e.Command("quest stop");
        Check("stopping takes the route with it", !e.HasTarget);
    }

    static void RealQuestTests(string path)
    {
        section = "the real quest table";
        if (!File.Exists(path))
        {
            Check("the quest table is there: " + path, false);
            return;
        }
        QuestTable q;
        DateTime t0 = DateTime.UtcNow;
        using (FileStream fs = File.OpenRead(path)) q = QuestTable.LoadGzip(fs);
        double ms = (DateTime.UtcNow - t0).TotalMilliseconds;
        Check("thousands of quests", q.All.Count > 7000 && q.All.Count < 12000, q.All.Count.ToString());
        Check("read in a moment", ms < 5000, ms.ToString("0") + " ms");
        Console.WriteLine("  quest table: " + q.All.Count + " quests read in " + ms.ToString("0") + " ms");
        Check("stamped with the database it came from", q.Stamp.StartsWith("WaypointMarker quests 4 | ACE-World-16PY", StringComparison.Ordinal), q.Stamp);
        // 1.7: the rows at its head say which quest flags belong to which quests. Read alone, for the tracker.
        QuestTies ties;
        t0 = DateTime.UtcNow;
        using (FileStream fs = File.OpenRead(path)) ties = QuestTies.LoadGzipHead(fs);
        double tieMs = (DateTime.UtcNow - t0).TotalMilliseconds;
        int lostQuest = 0, badStep = 0, notKill = 0, wholeWithStep = 0, twice = 0, both = 0;
        int[] rows = new int[5];                // timers, marks, kill counters, things' own flags, flags a quest needs
        int killTies = 0, killNoPlace = 0;
        const string Roles = "tmksn";
        foreach (KeyValuePair<string, QuestTie[]> row in ties.All)
        {
            char role = row.Key[0];
            rows[Roles.IndexOf(role)]++;
            Dictionary<int, bool> seenQuest = new Dictionary<int, bool>();
            foreach (QuestTie tie in row.Value)
            {
                Quest x = q.ById(tie.Quest);
                if (seenQuest.ContainsKey(tie.Quest)) twice++;
                seenQuest[tie.Quest] = true;
                if (x == null) { lostQuest++; continue; }
                if (role == QuestTies.Timer || role == QuestTies.Mark || role == QuestTies.Needs) { if (tie.Step != 0) wholeWithStep++; continue; }
                if (tie.Step < 1 || tie.Step > x.Steps.Length) { badStep++; continue; }
                if (role == QuestTies.Kills && x.Steps[tie.Step - 1].Kind != 'K') notKill++;
                if (role == QuestTies.Kills) { killTies++; if (x.Steps[tie.Step - 1].Spots.Length == 0) killNoPlace++; }
            }
            // a flag is a quest's timer or its mark, never both
            if (role == QuestTies.Mark)
                foreach (QuestTie tie in row.Value)
                    foreach (QuestTie other in ties.Of(row.Key.Substring(1), QuestTies.Timer))
                        if (other.Quest == tie.Quest) both++;
        }
        Console.WriteLine("  quest table: " + ties.Flags + " quest flags tied to quests (" + rows[0] + " timers, " + rows[1] + " marks, " + rows[2] + " kill counters, " + rows[3]
            + " things' own), " + rows[4] + " flags that quests need, read alone in " + tieMs.ToString("0") + " ms");
        Check("the rows at its head tie over two thousand quest flags to quests", ties.Flags > 2000 && ties.Rows == rows[0] + rows[1] + rows[2] + rows[3] + rows[4]
            && rows[0] > 800 && rows[1] > 100 && rows[2] > 150 && rows[3] > 900 && rows[4] == 3, ties.Flags + " flags, " + ties.Rows + " rows");
        Check("a flag is a quest's timer or its mark, not both", both == 0, both.ToString());
        Check("...they are read alone, without the rest of the table", tieMs < 2000, tieMs.ToString("0") + " ms");
        Check("every quest they name is in the table, once to a row", lostQuest == 0 && twice == 0, lostQuest + " missing, " + twice + " twice");
        Check("a timer, a mark and a needed flag name their quest as a whole; a kill counter and a thing's flag name a step the quest has", wholeWithStep == 0 && badStep == 0,
            wholeWithStep + " " + badStep);
        Check("a kill counter's step is a kill step", notKill == 0, notKill.ToString());
        // 1.8: the tracker's Waypoint button puts the marker on what a kill task under way has you kill
        Check("...and every one of those steps has a place for the marker", killTies > 300 && killNoPlace == 0, killNoPlace + " of " + killTies);
        // two kill tasks as a KillTask tab had them in the game, both "In progress" and without a button in 1.7.1
        QuestTie[] crystals = ties.Of("killtaskrynthidcrystals", QuestTies.Kills), commander = ties.Of("gearknightinvasionhighbosskill_1009", QuestTies.Kills);
        Check("the Rynthid Crystals counter is the kill step of Lohrn's task", crystals.Length == 1 && q.ById(crystals[0].Quest).Name == "Rynthid Crystal kill task (Lohrn)"
            && crystals[0].Step == 2 && q.ById(crystals[0].Quest).Steps[1].Text == "Kill 6 Rynthid Crystal" && q.ById(crystals[0].Quest).Steps[1].Count == 6
            && q.ById(crystals[0].Quest).Steps[1].Spots.Length >= 1, crystals.Length.ToString());
        Check("the Iron Blade Commander counter is the kill step of Dame Trielle's", commander.Length == 1
            && q.ById(commander[0].Quest).Name == "Invading Iron Blade Commander kill task (Dame Trielle)" && commander[0].Step == 2
            && q.ById(commander[0].Quest).Steps[1].Text == "Kill 1 Invading Iron Blade Commander" && q.ById(commander[0].Quest).Steps[1].Spots.Length == 1
            && q.ById(commander[0].Quest).Steps[1].Spots[0].HasZ, commander.Length.ToString());
        // ...and through the engine, on the real place table, from a spot among the crystals (61.6S 63.1W)
        {
            FakeGame kg; FakeDrawer kd;
            Engine ke = NewEngine(out kg, out kd);
            ke.SetQuests(q);
            ke.SetQuestTies(ties);
            ke.Settings.Routes = false;
            kg.Me = Land(0x30, 0x32, 108, 84);
            int kt = Run(ke, 1000, 100);
            long was = Engine.UtcClock();
            Feed(ke, QLine("gearknightinvasionhighbosskill_1009", 0, was - 80000, "Invading Iron Blade Commander kill task", 1, 0),
                     QLine("killtaskrynthidcrystals", 0, was - 79000, "kill counter", 6, 0));
            kt = Run(ke, kt, Engine.TrackQuietMs + 200);
            List<TrackRow> killRows = ke.TrackRows(1);
            Check("the two kill tasks, as the KillTask tab had them", killRows.Count == 2 && killRows[0].Name == "Invading Iron Blade Commander kill task" && killRows[0].Status == "In progress"
                && killRows[0].Detail == "0 of 1" && killRows[1].Name == "killtaskrynthidcrystals" && killRows[1].Detail == "0 of 6", killRows.Count.ToString());
            Check("...have Waypoint both (1.7.1 gave them nothing)", killRows.Count == 2 && killRows[0].Action == "Waypoint" && killRows[1].Action == "Waypoint");
            int km = kg.Chat.Count;
            ke.TrackClick(1, 1, Engine.TrackGoColumn);
            Check("Waypoint on the crystals: Lohrn's task at its kill step, none killed yet", ke.Quest != null && ke.Quest.Name == "Rynthid Crystal kill task (Lohrn)" && ke.QuestStepIndex == 1
                && ke.Target != null && ke.Target.Name == "Rynthid Crystal" && ke.Target.Title == "Kill 6 Rynthid Crystal (0 of 6)" && !ke.Target.HasZ,
                ke.Target == null ? Since(kg, km) : ke.Target.Name + " | " + ke.Target.Title);
            Check("...the marker on the middle of where they spawn thickest, some way off", ke.Target != null && ke.Target.Pos.MapText == "62.3S 65.6W"
                && SaidSince(kg, km, "[WP] Step 2 of 3: Kill 6 Rynthid Crystal (0 of 6). Around 62.3S 65.6W, ") && Geo.Distance2D(kg.Me, ke.Target.Pos) > 500
                && Geo.Distance2D(kg.Me, ke.Target.Pos) < 700, Since(kg, km));
            km = kg.Chat.Count;
            ke.TrackClick(1, 0, Engine.TrackGoColumn);
            Check("Waypoint on the commander: Dame Trielle's task at its kill step", ke.Quest != null && ke.Quest.Name == "Invading Iron Blade Commander kill task (Dame Trielle)"
                && ke.QuestStepIndex == 1 && ke.Target != null && ke.Target.Name == "Invading Iron Blade Commander" && ke.Target.HasZ && ke.Target.Pos.MapText == "10.3S 75.2W",
                ke.Target == null ? Since(kg, km) : ke.Target.Name + " | " + ke.Target.Pos.MapText);
            Check("...the count ends the marker's line, however long the monster's name", ke.Target != null && ke.Target.Title.EndsWith(" (0 of 1)", StringComparison.Ordinal)
                && ke.Target.Title.StartsWith("Kill 1 Invading Iron Blade", StringComparison.Ordinal) && ke.Target.Title.Length <= 40
                && ke.QuestStepLine == "2 of 3: Kill 1 Invading Iron Blade Commander (0 of 1)", ke.Target == null ? "" : ke.Target.Title + " | " + ke.QuestStepLine);
        }
        QuestTie[] stipend = ties.Of("stipendtimer_0812", QuestTies.Timer), ursuinKills = ties.Of("polarursuinkillcount", QuestTies.Kills), ursuin = ties.Of("polarursuin", QuestTies.Timer);
        Check("the stipend's timer is Monroe's stipend", stipend.Length == 1 && q.ById(stipend[0].Quest).Name == "Monroe: Stipend", stipend.Length.ToString());
        // 1.8: where one timer is common to all of a quest's ways, the quest's wait is its quickest way's. 1.7.1
        // and before said "Again after 27 days" of the stipend: the longest wait of any flag any way stamps.
        Check("...which can be had again after its six days, not after the month", q.ById(stipend[0].Quest).Repeat == 518400
            && Engine.RepeatText(q.ById(stipend[0].Quest).Repeat) == "Again after 6 days.", q.ById(stipend[0].Quest).Repeat.ToString());
        int tentacle = -2, anekshay = -2, viridian = -2, krank = -2;
        foreach (Quest x in q.All)
        {
            if (x.Name == "Tentacle of T'thuun kill task (Valerian McGreggor)") tentacle = x.Repeat;
            else if (x.Name == "A'nekshay Gem of Knowledge for Agent Dravos") anekshay = x.Repeat;
            else if (x.Name == "Viridian Portal: Viridian Key of the Second Portal") viridian = x.Repeat;
            else if (x.Name == "Captain K'rank: Armoredillo Hide Collection Bag") krank = x.Repeat;
        }
        Check("a task with a once-only extra on one of its ways is no once-only task", tentacle == 72000, tentacle.ToString());
        Check("a hand-in counted by the month has no wait between two of them", anekshay == 0, anekshay.ToString());
        Check("ways that each have a timer of their own keep it: five portals with a day's wait each, sharing a 20-second one", viridian == 86400, viridian.ToString());
        Check("ways that are each to be had once make a quest to be had once", krank == -1, krank.ToString());
        // the stipend stamps its six-day timer every time, its monthly timer only when a new month of four begins:
        // the first holds the stipend back while it runs, the second is a mark and holds nothing back
        QuestTie[] monthly = ties.Of("stipendtimer_monthly", QuestTies.Mark);
        Check("...its monthly timer is a mark of the same quest, and no timer of it", monthly.Length == 1 && monthly[0].Quest == stipend[0].Quest
            && ties.Of("stipendtimer_monthly", QuestTies.Timer).Length == 0 && ties.TimersOf(stipend[0].Quest).Count == 1 && ties.TimersOf(stipend[0].Quest)[0] == "stipendtimer_0812"
            && ties.MarksOf(stipend[0].Quest).Count == 2 && ties.MarksOf(stipend[0].Quest).Contains("stipendtimer_monthly") && ties.MarksOf(stipend[0].Quest).Contains("stipendtimer_0812"),
            string.Join(" ", new List<string>(ties.MarksOf(stipend[0].Quest)).ToArray()));
        // 1.7.1, from a Timed tab seen in the game: rows that were ready and had no button
        QuestTie[] zaikhal = ties.Of("zaikhaldefensecoppercomplete_0511", QuestTies.Timer);
        Check("a timer its quest's reward stamps and nobody is seen asking about (Defense of Zaikhal) is tied to that quest", zaikhal.Length == 1
            && q.ById(zaikhal[0].Quest).Name == "Copper Knight Medallion for Jun Sawashima", zaikhal.Length.ToString());
        QuestTie[] herren = ties.Of("acolyteherrenskey_pickup", QuestTies.Thing);
        Check("the own flag of an item a step gets (a key looted on the way) is tied to that step", herren.Length == 1 && q.ById(herren[0].Quest).Name == "Intercepted Note for Barsinni"
            && herren[0].Step >= 1 && q.ById(herren[0].Quest).Steps[herren[0].Step - 1].Text.IndexOf("Acolyte Herren's Key", StringComparison.Ordinal) >= 0,
            herren.Length == 1 ? q.ById(herren[0].Quest).Name + " step " + herren[0].Step : herren.Length.ToString());
        QuestTie[] geraine = ties.Of("gerainestudykeypickup", QuestTies.Thing);
        Quest key = geraine.Length == 1 ? q.ById(geraine[0].Quest) : null;
        Check("a thing with a timer that is no part of any quest has a short quest of its own", key != null && key.Name == "Legendary Key from Geraine" && key.Steps.Length == 1
            && key.Steps[0].Kind == 'L' && key.Steps[0].Text == "Loot Legendary Key from Geraine" && key.Repeat == 72000 && key.Reward == "Legendary Key" && key.Kind == 'o'
            && key.Steps[0].Spots.Length > 0, key == null ? geraine.Length.ToString() : key.Name + " / " + key.Steps[0].Text + " / " + key.Repeat);
        QuestTie[] reliquary = ties.Of("chestblackmarrowburningtower0205", QuestTies.Thing);
        Check("a chest that 153 hand-ins pass by is tied to none of them, only to its own short quest", reliquary.Length == 1
            && q.ById(reliquary[0].Quest).Name == "Black Marrow Reliquary (Burning Tower)" && q.ById(reliquary[0].Quest).Steps[q.ById(reliquary[0].Quest).Steps.Length - 1].Kind == 'C',
            reliquary.Length.ToString());
        QuestTie[] webNeeds = ties.Of("eldrytchwebmember", QuestTies.Needs), writ = ties.Of("societyarmorwritwait", QuestTies.Timer);
        int webWrits = 0, handWrits = 0;
        foreach (QuestTie tie in writ)
        {
            if (ties.NeedsOf(tie.Quest).Contains("eldrytchwebmember")) webWrits++;
            if (ties.NeedsOf(tie.Quest).Contains("celestialhandmember")) handWrits++;
        }
        Check("the quests that ask a society's rank need its member flag: a third of the armor writ hand-ins each", webNeeds.Length > 40 && writ.Length == 54 && webWrits == 18 && handWrits == 18
            && ties.Of("eldrytchwebmember", QuestTies.Timer).Length == 0, webNeeds.Length + " " + writ.Length + " " + webWrits + " " + handWrits);
        Check("the Polar Ursuin kill task: its timer, and its counter with the kill step", ursuin.Length == 1 && ursuinKills.Length == 1 && ursuin[0].Quest == ursuinKills[0].Quest
            && q.ById(ursuin[0].Quest).Name == "Polar Ursuin kill task (Mariabella Varanese)" && ursuinKills[0].Step == 2);
        Check("a kill task's wait, which its NPC only asks about when handing the task out, is tied to it", ties.Of("killtaskdrudgeravenerswait_0507", QuestTies.Timer).Length > 0
            && q.ById(ties.Of("killtaskdrudgeravenerswait_0507", QuestTies.Timer)[0].Quest).Name == "Drudge Ravener kill task (Jarvis Hammerstone)");
        IList<string> ursuinCounters = ties.CountersOf(ursuin[0].Quest), ravenerCounters = ties.CountersOf(ties.Of("killtaskdrudgeravenerswait_0507", QuestTies.Timer)[0].Quest);
        Check("a kill task's counters, by the quest: the flag the server makes when it hands the task out", ursuinCounters.Count == 1 && ursuinCounters[0] == "polarursuinkillcount"
            && ravenerCounters.Count == 1 && ravenerCounters[0] == "killtaskdrudgeraveners_0507" && ties.CountersOf(stipend[0].Quest).Count == 0,
            string.Join(" ", new List<string>(ursuinCounters).ToArray()) + " / " + string.Join(" ", new List<string>(ravenerCounters).ToArray()));
        QuestTie[] journal = ties.Of("pickedupjournalvitriaka", QuestTies.Thing);
        Check("a thing's own flag (a journal to pick up) is tied to the quests it is a step of", journal.Length == 2 && journal[0].Step == 1
            && q.ById(journal[0].Quest).Steps[0].Kind == 'P', journal.Length.ToString());
        Check("flags of the server's that no quest in the table goes by have none", ties.Of("blankaug", QuestTies.Timer).Length == 0 && ties.Of("blankaug", QuestTies.Thing).Length == 0
            && ties.Of("blankaug", QuestTies.Mark).Length == 0 && ties.Of("completedcolosseum", QuestTies.Timer).Length == 0 && ties.Of("completedcolosseum", QuestTies.Mark).Length == 0);

        int noSteps = 0, lastNoSpot = 0, badCell = 0, emptyText = 0, longTitle = 0, kills = 0, badKill = 0, noName = 0, ids = 0, dupes = 0, spots = 0;
        Dictionary<string, bool> names = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < q.All.Count; i++)
        {
            Quest x = q.All[i];
            if (x.Id != i + 1) ids++;
            if (x.Name.Length == 0) noName++;
            if (names.ContainsKey(x.Name)) dupes++;
            names[x.Name] = true;
            if (x.Steps.Length == 0) { noSteps++; continue; }
            if (x.Steps[x.Steps.Length - 1].Spots.Length == 0) lastNoSpot++;
            if (x.Kind == 'k') kills++;
            foreach (QuestStep s in x.Steps)
            {
                if (s.Text.Length == 0) emptyText++;
                if (s.Kind == 'K' && (s.Count < 1 || s.Names.Length == 0)) badKill++;
                foreach (QuestSpot sp in s.Spots)
                {
                    spots++;
                    uint cell = sp.Pos.Cell & 0xFFFF;
                    if (cell == 0 || (cell > 0x40 && cell < 0x100) || sp.Count < 1 || sp.Name.Length == 0) badCell++;
                    if (!sp.Pos.Indoors && (sp.Pos.X < -1 || sp.Pos.X > 193 || sp.Pos.Y < -1 || sp.Pos.Y > 193)) badCell++;
                }
            }
        }
        Check("ids run in the file's order", ids == 0, ids.ToString());
        Check("every quest has a name, and its own", noName == 0 && dupes == 0, noName + " / " + dupes);
        Check("every quest has steps", noSteps == 0, noSteps.ToString());
        Check("every quest ends somewhere the marker can go", lastNoSpot == 0, lastNoSpot.ToString());
        Check("every step says something", emptyText == 0, emptyText.ToString());
        Check("every place is a real cell, with a name and a count", badCell == 0 && spots > 20000, badCell + " of " + spots);
        Check("hundreds of kill tasks, each with a count and a monster", kills > 200 && badKill == 0, kills + " / " + badKill);

        Quest polar = q.ByName("Polar Ursuin kill task (Mariabella Varanese)");
        Check("a kill task everyone knows", polar != null && polar.Kind == 'k' && polar.MinLevel == 50 && polar.Repeat == 72000 && polar.Steps.Length == 3);
        if (polar != null && polar.Steps.Length == 3)
        {
            Check("talk, kill 25, go back", polar.Steps[0].Text == "Talk to Mariabella Varanese to start" && polar.Steps[1].Text == "Kill 25 Polar Ursuin"
                && polar.Steps[1].Count == 25 && polar.Steps[2].Text == "Go back to Mariabella Varanese");
            Check("its reward", polar.Reward == "22,500,000 xp; a title; Polar Ursuin Pounder Plaque", polar.Reward);
            Check("she answers with words the table knows", polar.Steps[0].Say.StartsWith("@So, you wish to prove", StringComparison.Ordinal) && polar.Steps[2].Say.StartsWith("@Excellent work", StringComparison.Ordinal));
            bool north = polar.Steps[1].Spots.Length >= 2;
            foreach (QuestSpot sp in polar.Steps[1].Spots) if (sp.Pos.NS < 75 || sp.HasZ) north = false;
            Check("polar ursuin live in the far north, in the open", north);
            Check("she stands in one place", polar.Steps[0].Spots.Length == 1 && polar.Steps[0].Spots[0].HasZ && polar.Steps[0].Spots[0].Pos.NS > 85);
        }
        int total;
        List<QuestHit> hits = q.Find("ursuin fang", 10, out total);
        Check("a hand-in found by its item", total >= 2 && hits[0].Quest.Name.StartsWith("Ursuin Fang for ", StringComparison.Ordinal), total.ToString());
        if (hits.Count > 0)
        {
            Quest fang = hits[0].Quest;
            Check("loot it, hand it in", fang.Steps.Length == 2 && fang.Steps[0].Kind == 'L' && fang.Steps[0].Item == 9261 && fang.Steps[0].ItemName == "Ursuin Fang"
                && fang.Steps[1].Kind == 'G' && fang.Steps[1].Item == 9261);
            Check("the drop rate is said", fang.Steps[0].Text.IndexOf("(drops about 1 in 33)", StringComparison.Ordinal) > 0, fang.Steps[0].Text);
        }
        hits = q.Find("stamped nanto lucky gold letter", 5, out total);
        Check("a quest with a key, a chest, a drop and a recipe", total >= 1 && hits[0].Quest.Steps.Length == 5, total.ToString());
        if (total >= 1 && hits[0].Quest.Steps.Length == 5)
        {
            QuestStep[] s = hits[0].Quest.Steps;
            Check("in the order you'd do them", s[0].Kind == 'T' && s[1].Kind == 'C' && s[2].Kind == 'L' && s[3].Kind == 'M' && s[4].Kind == 'G'
                && s[3].Spots.Length == 0 && s[3].Item != 0, s[0].Kind + "" + s[1].Kind + s[2].Kind + s[3].Kind + s[4].Kind);
        }

        section = "the real quest table: in the engine";
        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        e.SetQuests(q);
        g.Me = new AcPos(0xA9B40019, 100, 100, 60);            // Holtburg
        int t = Run(e, 0, 600);
        int mark = g.Chat.Count;
        e.Command("quest polar ursuin kill");
        t = Run(e, t + 16, 1500);
        Check("starts from one line", e.Quest != null && ReferenceEquals(e.Quest, polar), Since(g, mark));
        Check("the marker is set on her", e.HasTarget && e.Target.Name == "Mariabella Varanese" && e.Target.Pos.NS > 85);
        Check("and the fast way there is worked out", SaidSince(g, mark, "Fastest way to Mariabella Varanese:"), Since(g, mark));
        e.ChatLine("Mariabella Varanese tells you, \"So, you wish to prove your hunting prowess? Well then. Track down and slay 25 of the terrible Polar Ursuine for me, and I will reward you appropriately.\"");
        Check("her real line moves it on", e.QuestStepIndex == 1 && e.Target.Name == "Polar Ursuin" && !e.Target.HasZ);
        e.ChatLine("You have killed 25 Polar Ursuins! Your task is complete!");
        Check("the server's kill line moves it on", e.QuestStepIndex == 2);
        e.ChatLine("Mariabella Varanese tells you, \"Excellent work, friend! You have slain many of the terrible beasts! Allow me to reward you!\"");
        Check("and her thanks end it", e.Quest == null);
        mark = g.Chat.Count;
        e.Command("quest ursuin");
        Check("a broad word lists the best eight", e.QuestResults.Count == 8 && SaidSince(g, mark, ", best 8 first. Click one, or /wp quest 1:"), Since(g, mark));

        // ---- 1.12: the level each quest is for, and the NPCs that have something for you
        section = "the real quest table: levels and NPCs (1.12)";
        {
            int known = 0, byGate = 0, top = 0, odd = 0;
            foreach (Quest x in q.All)
            {
                int l = x.Level;
                if (l > 0) known++;
                if (l > 0 && l == x.MinLevel) byGate++;
                if (l == LevelMath.Top) top++;
                if (l < 0 || l > LevelMath.Top || l < x.MinLevel) odd++;
            }
            Console.WriteLine("  levels: " + known + " quests with a level, " + byGate + " by what the NPC asks for, " + top + " at the top level");
            Check("a level for every quest that pays experience or asks for a level: 2,535 of the 8,173; none below what its NPC asks for or past the top",
                known == 2535 && byGate == 144 && top == 36 && odd == 0, known + " " + byGate + " " + top + " " + odd);
            Dictionary<string, List<Engine.NpcStep>> index = Engine.BuildNpcIndex(q);
            int begins = 0, gives = 0, backs = 0, money = 0, bad = 0;
            Dictionary<int, bool> beginQuests = new Dictionary<int, bool>();
            foreach (KeyValuePair<string, List<Engine.NpcStep>> kv in index)
                foreach (Engine.NpcStep n in kv.Value)
                {
                    QuestStep st = n.Quest.Steps[n.Step];
                    if (n.Begins) { begins++; beginQuests[n.Quest.Id] = true; if (st.Kind != 'T' || Engine.LookOf(n.Quest, n.Step) != Engine.StepLook.Bang) bad++; }
                    else if (st.Kind == 'G') { gives++; if (Engine.Money(st.ItemName)) money++; if (st.Item == 0) bad++; }
                    else { backs++; if (st.Kind != 'T' || n.Step == 0 || n.Quest.Steps[n.Step - 1].Kind != 'K') bad++; }
                    if (kv.Key != n.Spot.Name.ToLowerInvariant() || !n.Spot.HasZ) bad++;
                }
            Console.WriteLine("  NPCs: " + index.Count + " names; " + beginQuests.Count + " quests begin at one (" + begins + " places), " + gives + " places to hand something in, "
                + backs + " to come back to after a kill task");
            QuestTies realTies;
            using (FileStream fs = File.OpenRead(path)) realTies = QuestTies.LoadGzipHead(fs);
            int noTimer = 0;
            foreach (int id in beginQuests.Keys) if (realTies.TimersOf(id).Count == 0) noTimer++;
            Console.WriteLine("  of the quests that begin at an NPC, " + noTimer + " have no timer the list could show");
            Check("of the quests that begin at an NPC, 398 have no timer on record: those always show", noTimer == 398, noTimer.ToString());
            Check("the NPCs by name: 1,054 of them; 967 quests begin at one; hand-ins that are no money; the way back after a kill step; each under its own name, at a place with a height",
                index.Count == 1054 && beginQuests.Count == 967 && begins == 1469 && gives == 18590 && backs == 258 && money == 0 && bad == 0,
                index.Count + " " + beginQuests.Count + " " + begins + " " + gives + " " + backs + " " + money + " " + bad);
        }
        Check("levels: Polar Ursuin (22,500,000 xp, from level 50) is for level 107; the Drudge Ravener task (a quarter of a level, 903,479 at most) for 45",
            polar != null && polar.Level == 107 && q.ByName("Drudge Ravener kill task (Jarvis Hammerstone)").Level == 45, polar == null ? "" : polar.Level.ToString());
        Check("...and Dark Isle Flagging for level 150, which Lanaith asks for", q.ByName("Dark Isle Flagging") != null && q.ByName("Dark Isle Flagging").Level == 150);

        // ---- 1.11: what each step's marker looks like, over the whole table
        section = "the real quest table: what the steps' markers look like (1.11)";
        {
            int bang = 0, question = 0, diamond = 0, talks = 0, gives = 0, givesAsk = 0, odd = 0;
            foreach (Quest x in q.All)
                for (int i = 0; i < x.Steps.Length; i++)
                {
                    Engine.StepLook l = Engine.LookOf(x, i);
                    char k = x.Steps[i].Kind;
                    if (l == Engine.StepLook.Bang) bang++; else if (l == Engine.StepLook.Question) question++; else diamond++;
                    if (k == 'T') talks++;
                    if (k == 'G') { gives++; if (l == Engine.StepLook.Question) givesAsk++; }
                    if (l == Engine.StepLook.Bang && k != 'T') odd++;                               // the ! is for a talk only
                    if (l == Engine.StepLook.Question && k != 'T' && k != 'G') odd++;               // the ? for an NPC only
                    if (l == Engine.StepLook.Diamond && (k == 'T' || k == 'G')) odd++;              // and an NPC of a quest never gets a bare diamond
                }
            Check("of the 1,598 talks, 999 hand a quest out (the !) and 599 are a coming back (the ?); every hand-in is a ?; all else is a diamond",
                talks == 1598 && bang == 999 && gives == 10933 && givesAsk == gives && question == 599 + gives && diamond == 25261 - talks - gives && odd == 0,
                talks + " talks, " + bang + " !, " + question + " ?, " + gives + " hand-ins, " + diamond + " diamonds, " + odd + " odd");
        }
        Quest jarvis = q.ByName("Drudge Ravener kill task (Jarvis Hammerstone)");
        Check("a kill task whose NPC stands behind a portal: a diamond on the portal, the ! on him, a diamond on the monsters, the ? on him",
            jarvis != null && LookAll(jarvis) == "d!d?", jarvis == null ? "" : LookAll(jarvis));
        Check("a kill task: the !, a diamond, the ?", polar != null && LookAll(polar) == "!d?", polar == null ? "" : LookAll(polar));
        hits = q.Find("ursuin fang", 10, out total);
        Check("an item to loot and hand in: a diamond, the ?", hits.Count > 0 && LookAll(hits[0].Quest) == "d?", hits.Count > 0 ? LookAll(hits[0].Quest) : "");
        hits = q.Find("stamped nanto lucky gold letter", 5, out total);
        Check("a quest with a key, a chest, a drop and a recipe: the ! where it begins, diamonds, the ? where it ends",
            total >= 1 && LookAll(hits[0].Quest) == "!ddd?", total >= 1 ? LookAll(hits[0].Quest) : "");

        // ---- 1.10: a quest written down by hand (tools/quests_by_hand.txt), every fact of it from the database
        section = "the real quest table: Dark Isle Flagging (1.10)";
        Quest isle = q.ByName("Dark Isle Flagging");
        Check("1.11: the ! on Lanaith, and a diamond on everything from there on", isle != null && LookAll(isle) == "!ddddd", isle == null ? "" : LookAll(isle));
        Check("it is in the table: from level 150, once per character, nothing missing", isle != null && isle.Kind == 'f' && isle.MinLevel == 150 && isle.MaxLevel == 0
            && isle.Repeat == -1 && !isle.Cut && !isle.Holes && isle.Steps.Length == 6);
        if (isle != null && isle.Steps.Length == 6)
        {
            QuestStep[] s = isle.Steps;
            Check("talk, portal, loot, unlock, kill, portal", "" + s[0].Kind + s[1].Kind + s[2].Kind + s[3].Kind + s[4].Kind + s[5].Kind == "TELUDE");
            Check("the steps in words", s[0].Text == "Talk to Lanaith"
                && s[1].Text == "Go through Deep Mukkir Nest (on Vissidal Island, which the Gateway to the Deep quest opens to you)"
                && s[2].Text == "Loot Locked Gate Key from Fanatical Mukkir Ward Guardian" && s[3].Text == "Unlock Locked Gate with Locked Gate Key"
                && s[4].Text == "Kill Dark Crystal Spire"
                && s[5].Text == "Use the Gateway to Dark Isle that Dark Crystal Spire leaves behind (walking into it does nothing)",
                s[0].Text + " / " + s[1].Text + " / " + s[2].Text + " / " + s[3].Text + " / " + s[4].Text + " / " + s[5].Text);
            Check("what the game says: Lanaith's own words, the server's line about the lock, and nothing for the rest", s[0].Say == "@As was promised, my Master has o"
                && s[3].Say == "Locked Gate has been unlocked" && s[1].Say == "" && s[2].Say == "" && s[4].Say == "" && s[5].Say == "", s[0].Say + " / " + s[3].Say);
            Check("the key is what the loot step waits for, and no other step waits for an item", s[2].Item == 33541 && s[2].ItemName == "Locked Gate Key" && s[2].Need == 1
                && s[2].WantsItem && s[0].Item == 0 && s[1].Item == 0 && s[3].Item == 0 && s[4].Item == 0 && s[5].Item == 0);
            bool one = true;
            foreach (QuestStep x in s) if (x.Spots.Length != 1 || x.Names.Length != 1 || !x.Spots[0].HasZ || x.Spots[0].Count != 1) one = false;
            Check("every step has its one place", one);
            if (one)
            {
                Check("the things by the names the game shows them by", s[0].Names[0] == "Lanaith" && s[1].Names[0] == "Deep Mukkir Nest" && s[2].Names[0] == "Fanatical Mukkir Ward Guardian"
                    && s[3].Names[0] == "Locked Gate" && s[4].Names[0] == "Dark Crystal Spire" && s[5].Names[0] == "Gateway to Dark Isle", s[5].Names[0]);
                Check("Lanaith stands at 70.4N 50.5E, the nest's portal at 81.0N 59.3E, out in the open", !s[0].Spots[0].Pos.Indoors && s[0].Spots[0].Pos.MapText == "70.4N 50.5E"
                    && !s[1].Spots[0].Pos.Indoors && s[1].Spots[0].Pos.MapText == "81.0N 59.3E", s[0].Spots[0].Pos.MapText + " / " + s[1].Spots[0].Pos.MapText);
                bool inside = true;
                for (int i = 2; i < 6; i++)
                {
                    AcPos p = s[i].Spots[0].Pos;
                    if (!p.Indoors || p.Block != 0x0054 || table.GroupName(table.GroupOf(p)) != "Deep Mukkir Nest") inside = false;
                }
                Check("the rest is inside the nest, which the place table knows by that name", inside);
                // the two tables are made by two programs: they have to agree on where the way in is
                Entrance door = table.NearestEntrance(table.GroupOf(s[2].Spots[0].Pos), s[0].Spots[0].Pos);
                Check("...and the place table's way into it is the portal of step 2", door != null && Geo.Distance(door.Pos, s[1].Spots[0].Pos) < 0.5,
                    door == null ? "no way in" : door.Pos.LocText);
                double apart = Geo.Distance(s[4].Spots[0].Pos, s[5].Spots[0].Pos), gate = Geo.Distance(s[2].Spots[0].Pos, s[3].Spots[0].Pos);
                Check("the Gateway appears 5 m from the spire, and the guardian stands 5 m from its gate", Math.Abs(apart - 5.0) < 0.2 && Math.Abs(gate - 5.0) < 0.2,
                    apart.ToString("0.00") + " / " + gate.ToString("0.00"));
            }
            // what it is good for: the portal that asks for its flag, where the place table has it
            Check("its reward is the use of the Dark Isle portal", isle.Reward == "use of the Dark Isle portal at 75.8N 70.2E", isle.Reward);
            int asking = 0;
            PortalLink nest = null, vissidal = null;
            foreach (PortalLink k in table.Links)
            {
                if (k.Name == "Dark Isle" && k.Quest && k.MinLevel == 150 && k.From.MapText == "75.8N 70.2E") asking++;
                if (k.Name == "Deep Mukkir Nest") nest = k;
                if (k.Name == "Vissidal Island" && k.From.MapText == "70.2N 65.6E") vissidal = k;
            }
            Check("...which the place table has at that spot, asking for a quest flag", asking == 1, asking.ToString());
            Check("...as it has the nest's portal (a flag, level 150, leading where the nest's things stand) and Vissidal Island's own", nest != null && nest.Quest
                && nest.MinLevel == 150 && nest.To.Indoors && nest.To.Block == 0x0054 && vissidal != null && vissidal.Quest && vissidal.MinLevel == 130);
            QuestTie[] done = ties.Of("darkisleflagged", QuestTies.Timer);
            Check("the flag it ends in is tied to it, as its own", done.Length == 1 && done[0].Quest == isle.Id && done[0].Step == 0 && ties.TimersOf(isle.Id).Count == 1
                && ties.TimersOf(isle.Id)[0] == "darkisleflagged" && ties.Of("darkisleflagged", QuestTies.Thing).Length == 0
                && ties.Of("startdarkisleflag", QuestTies.Timer).Length == 0, done.Length.ToString());
            int found;
            List<QuestHit> byName = q.Find("dark isle flagging", 10, out found);
            Check("found by its name", found == 1 && ReferenceEquals(byName[0].Quest, isle) && byName[0].Tier == 0, found.ToString());
            Check("...and first for the start of it", ReferenceEquals(q.Find("dark isle", 10, out found)[0].Quest, isle) && found > 1);
            Check("...by the NPC, the dungeon, the key, the spire, the quest before it, and what its flags are called", ReferenceEquals(q.Find("lanaith", 10, out found)[0].Quest, isle)
                && Finds(q, "deep mukkir nest", isle) && Finds(q, "locked gate key", isle) && Finds(q, "dark crystal spire", isle) && Finds(q, "gateway to the deep", isle)
                && Finds(q, "flagged to use dark isle portal", isle));
            // the quest that step 2 names is in the table under another name: the name players know it by finds both
            List<QuestHit> before = q.Find("gateway to the deep", 10, out found);
            Check("the quest before it is found by the name step 2 gives it", found == 2 && ReferenceEquals(before[0].Quest, isle)
                && before[1].Quest.Name == "Watery Token for Watcher of the Deep" && before[1].Tier == 3, found.ToString());
            QuestTie[] viss = ties.Of("vissflagcomplete", QuestTies.Timer);
            Check("...and that one is the quest whose own flag Vissidal Island's portal asks for", viss.Length == 1
                && q.ById(viss[0].Quest).Name == "Watery Token for Watcher of the Deep", viss.Length.ToString());

            // ---- and walked, on the real place table, by a character of level 160 in Holtburg
            FakeGame ig; FakeDrawer id;
            Engine ie = NewEngine(out ig, out id);
            ie.SetQuests(q);
            ig.MyLevel = 160;
            ig.Me = new AcPos(0xA9B40019, 100, 100, 60);
            int it = Run(ie, 0, 600);
            int im = ig.Chat.Count;
            ie.Command("quest dark isle flagging");
            it = Run(ie, it + 16, 1500);
            Check("it starts by its name, and says what it is good for", ReferenceEquals(ie.Quest, isle)
                && SaidSince(ig, im, "[WP] Quest: Dark Isle Flagging. Level 150+. Reward: use of the Dark Isle portal at 75.8N 70.2E. Once per character. | [WP] 1. Talk to Lanaith | "),
                Since(ig, im));
            Check("...with its six steps, and the marker on Lanaith", SaidSince(ig, im, "[WP] 6. Use the Gateway to Dark Isle that Dark Crystal Spire leaves behind (walking into it does nothing) | "
                + "[WP] Step 1 of 6: Talk to Lanaith. At 70.4N 50.5E, ") && ie.Target.Name == "Lanaith" && ie.Target.Pos.MapText == "70.4N 50.5E", Since(ig, im));
            ie.ChatLine("Lanaith says, \"As was promised, my Master has opened the path to the Dark Isle.\"");
            Check("her words said to all: not yet", ie.QuestStepIndex == 0);
            ig.Me = s[0].Spots[0].Pos.Offset(-2, -3, 0);
            it = Run(ie, it + 16, 600);
            im = ig.Chat.Count;
            ie.ChatLine("Lanaith tells you, \"As was promised, my Master has opened the path to the Dark Isle.\"");
            it = Run(ie, it + 16, 1500);
            Check("told to you: on to the nest's portal", ie.QuestStepIndex == 1 && ie.Target.Name == "Deep Mukkir Nest"
                && SaidSince(ig, im, "[WP] Step 2 of 6: Go through Deep Mukkir Nest (on Vissidal Island, which the Gateway to the Deep quest opens to you). At 81.0N 59.3E, 3.3 km from here."),
                Since(ig, im));
            Check("...and the fast way there goes by Vissidal Island's portal, which needs its own flag", SaidSince(ig, im, " to Vissidal Island at 70.2N 65.6E (it needs a quest flag). | "),
                Since(ig, im));
            im = ig.Chat.Count;
            it = Walk(ie, ig, it, s[1].Spots[0].Pos, new AcPos(0x005405C3, 59.9, -413.7, 0));
            Check("through it: on to the guardian, inside", ie.QuestStepIndex == 2 && ie.Target.Name == "Fanatical Mukkir Ward Guardian"
                && SaidSince(ig, im, "[WP] Step 3 of 6: Loot Locked Gate Key from Fanatical Mukkir Ward Guardian. Inside Deep Mukkir Nest, "), Since(ig, im));
            // 1.9 on this quest: the guardian in sight has the marker
            ig.Monster(9001, "Fanatical Mukkir Ward Guardian", s[2].Spots[0].Pos.Offset(6, 2, 0));
            it = Run(ie, it + 16, 1300);
            Check("...and with the guardian in sight the marker is on it", ie.PreyId == 9001);
            ig.Gone(9001);
            im = ig.Chat.Count;
            ig.Pack[33541] = 1;
            it = Run(ie, it + 16, 1300);
            Check("the key in your pack: on to the gate", ie.QuestStepIndex == 3 && ie.Target.Name == "Locked Gate" && ie.PreyId == 0
                && SaidSince(ig, im, "[WP] Got Locked Gate Key. | [WP] Step 4 of 6: Unlock Locked Gate with Locked Gate Key. Inside Deep Mukkir Nest, "), Since(ig, im));
            ig.Me = s[3].Spots[0].Pos.Offset(1.5, 0, 0);
            im = ig.Chat.Count;
            it = Run(ie, it + 16, 600);
            Check("at the gate: the server's line will say, so no hint", SaidSince(ig, im, "[WP] You're at Locked Gate. | "), Since(ig, im));
            ie.ChatLine("The Locked Gate is still locked.\n");
            ie.ChatLine("The Iron Door has been unlocked.\nYour key is used up.\n");
            Check("a key that didn't turn, another door: not yet", ie.QuestStepIndex == 3);
            ig.Pack.Remove(33541);
            im = ig.Chat.Count;
            ie.ChatLine("The Locked Gate has been unlocked.\nYour key is used up.\n");
            it = Run(ie, it + 16, 600);
            Check("the server's line about the lock, as it comes (two lines in one): on to the spire", ie.QuestStepIndex == 4 && ie.Target.Name == "Dark Crystal Spire"
                && SaidSince(ig, im, "[WP] Step 5 of 6: Kill Dark Crystal Spire. Inside Deep Mukkir Nest, "), Since(ig, im));
            ig.Me = s[4].Spots[0].Pos.Offset(0, -2, 0);
            im = ig.Chat.Count;
            it = Run(ie, it + 16, 600);
            Check("at the spire: nothing will say that it died, but the Gateway after it will do",
                SaidSince(ig, im, "[WP] You're at Dark Crystal Spire. /wp quest next when that's done, or just go on through the next step's portal. | "), Since(ig, im));
            im = ig.Chat.Count;
            it = Walk(ie, ig, it, s[5].Spots[0].Pos, new AcPos(0xC8E9000B, 38, 60, 0.3));
            Check("the Gateway used, out on Dark Isle: the kill is ticked off with it, and that was the quest", ie.Quest == null && !ie.HasTarget
                && SaidSince(ig, im, "[WP] Through the portal: steps 5 and 6 are done. That was the last step of Dark Isle Flagging. | "), Since(ig, im));
            Check("...from 84.7N 58.2E", ig.Me.MapText == "84.7N 58.2E", ig.Me.MapText);
            // the same end by hand: next at the spire, then the Gateway is a step like any other
            ie.StartQuest(isle, 4);
            ie.Command("quest next");
            Check("by hand at the spire: the Gateway is the last step, by the name it has on the marker", ie.QuestStepIndex == 5 && ie.Target.Name == "Gateway to Dark Isle");
            ig.Me = s[4].Spots[0].Pos;
            it = Run(ie, it + 16, 300);
            im = ig.Chat.Count;
            it = Walk(ie, ig, it, s[5].Spots[0].Pos, new AcPos(0xC8E9000B, 38, 60, 0.3));
            Check("...and using it ends the quest, with nothing said about two steps", ie.Quest == null && SaidSince(ig, im, "[WP] That was the last step of Dark Isle Flagging. | ")
                && !SaidSince(ig, im, "Through the portal"), Since(ig, im));
            // too low for it: said up front
            ig.MyLevel = 126;
            im = ig.Chat.Count;
            ie.Command("quest dark isle flagging");
            Check("a character under level 150 is told", SaidSince(ig, im, "[WP] Quest: Dark Isle Flagging. Level 150+ (you're 126). Reward: "), Since(ig, im));
            ie.Command("quest stop");
        }

        WindowRealFitTests(q);
        RealTakeTests(q, ties);
        QuestRandomPlay(q);
    }

    static readonly Regex XpTermRe = new Regex("^(up to )?[0-9][0-9,]* xp$|^[0-9.]+% of a level in xp( \\(at most [0-9,]+\\))?$");
    static readonly Regex StartLinkRe = new Regex(":(R([0-9]+)\\.([0-9]+))>");

    /// <summary>
    /// 1.14 and 1.15 against the real table: every talk that a quest begins with, said to you by its NPC where
    /// the table has it. Once with /wp autostart on (the quest starts) and once as it comes (the quest is shown).
    /// </summary>
    static void RealTakeTests(QuestTable q, QuestTies ties)
    {
        section = "the real quest table: handed out by an NPC (1.14, 1.15)";
        // what the table's rewards have of experience, read one way by the level a quest is sized for (1.12)
        // and another way by the words for it (1.15): both find it in the same rewards
        int withXp = 0, twice = 0;
        string unlike = "";
        foreach (Quest x in q.All)
        {
            string rest;
            string words = LevelMath.XpWords(x.Reward, 0, 0, out rest);
            List<string> others = new List<string>();
            int figures = 0;
            foreach (string term in x.Reward.Split(';'))
            {
                if (term.Trim().Length == 0) continue;
                if (XpTermRe.IsMatch(term.Trim())) figures++;
                else others.Add(term.Trim());
            }
            if (figures > 0) withXp++;
            if (figures > 1) twice++;
            if ((words.Length > 0) != (figures > 0) || (words.Length > 0) != (LevelMath.OfReward(x.Reward) > 0) || rest != string.Join("; ", others.ToArray())
                || (figures > 0 && words.Split(new string[] { " and " }, StringSplitOptions.None).Length != figures)) unlike += x.Name + "; ";
        }
        Console.WriteLine("  rewards with experience in figures: " + withXp + " of " + q.All.Count + " quests (" + twice + " of them have it twice)");
        Check("every reward: its experience is found where the level it is sized for finds it, each figure once, and the rest is the rest", unlike.Length == 0 && withXp > 2000 && twice > 10, unlike);

        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        e.SetQuests(q);
        e.Settings.Routes = false;
        g.MyLevel = 0;                      // (not known: every quest counts as one for you)
        int t = 1000;
        foreach (bool start in new bool[] { true, false })
        {
        e.Settings.AutoStart = start;
        Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
        int talks = 0, started = 0, plainest = 0, offered = 0, nothing = 0, most = 0;
        string wrong = "";
        foreach (Quest x in q.All)
        {
            int talk = Engine.TalkOf(x);
            if (talk < 0) continue;
            QuestStep s = x.Steps[talk];
            foreach (QuestSpot sp in s.Spots)
            {
                if (!sp.HasZ || sp.Name.Length == 0) continue;
                string key = sp.Name.ToLowerInvariant() + "|" + sp.Pos.LocText + "|" + s.Say;
                if (seen.ContainsKey(key)) continue;
                seen[key] = true;
                talks++;
                g.Npc(1, sp.Name, sp.Pos);
                g.Me = sp.Pos.Offset(1.5, 0, 0);
                t = Run(e, t + 16, 150);
                int mark = g.Chat.Count;
                e.ChatLine(s.Say.Length == 0 ? sp.Name + " tells you, \"Well met.\"\n"
                         : s.Say[0] == '@' ? sp.Name + " tells you, \"" + s.Say.Substring(1) + " and so on.\"\n" : s.Say + " and so on.\n");
                if (start && e.Quest != null)
                {
                    started++;
                    if (g.Chat[mark].IndexOf("It is the plainest of ", StringComparison.Ordinal) > 0) plainest++;
                    int at = Engine.TalkOf(e.Quest);
                    if (at < 0 || e.QuestStepIndex < at + 1 || !e.QuestFollowed || Array.IndexOf(e.Quest.Steps[at].Names, sp.Name) < 0
                        || !g.Chat[mark].StartsWith("[WP] " + sp.Name + " gave you a quest.", StringComparison.Ordinal)) wrong += x.Name + "; ";
                }
                else if (!start && g.Chat.Count == mark + 1 && g.Chat[mark].StartsWith("[WP] " + sp.Name + " gave you a quest: <Tell:IIDString:" + Engine.LinkId + ":R", StringComparison.Ordinal))
                {
                    // shown, not started: the line names a quest of this NPC's and the step after its talk, says
                    // what the table has of its reward, and its link starts just that
                    started++;
                    string line = g.Chat[mark];
                    if (line.IndexOf("It is the plainest of ", StringComparison.Ordinal) > 0) plainest++;
                    Match m = StartLinkRe.Match(line);
                    Quest shown = m.Success ? q.ById(int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)) : null;
                    int step = m.Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : -1;
                    int at = shown == null ? -1 : Engine.TalkOf(shown);
                    bool hasXp = shown != null && LevelMath.OfReward(shown.Reward) > 0;
                    if (e.Quest != null || shown == null || at < 0 || step != at + 1 || step >= shown.Steps.Length || Array.IndexOf(shown.Steps[at].Names, sp.Name) < 0
                        || line.IndexOf(">" + shown.Name + "</Tell>.", StringComparison.Ordinal) < 0
                        || line.IndexOf(" Step " + (step + 1) + " of " + shown.Steps.Length + ": " + shown.Steps[step].Text, StringComparison.Ordinal) < 0
                        || line.IndexOf(" Click the name to start it.", StringComparison.Ordinal) < 0 || !line.EndsWith(OfferHint, StringComparison.Ordinal)
                        || (line.IndexOf("</Tell>. XP: ", StringComparison.Ordinal) > 0 || line.IndexOf("+. XP: ", StringComparison.Ordinal) > 0 || line.IndexOf("0. XP: ", StringComparison.Ordinal) > 0) != hasXp
                        || (line.IndexOf(" Reward: " + shown.Reward + ".", StringComparison.Ordinal) > 0) != (!hasXp && shown.Reward.Length > 0)
                        || line.IndexOf("..", StringComparison.Ordinal) >= 0 && shown.Name.IndexOf("..", StringComparison.Ordinal) < 0 && shown.Steps[step].Text.IndexOf("..", StringComparison.Ordinal) < 0
                           && shown.Reward.IndexOf("..", StringComparison.Ordinal) < 0)
                        wrong += x.Name + " (shown); ";
                    else
                    {
                        e.Click(m.Groups[1].Value);
                        if (!ReferenceEquals(e.Quest, shown) || e.QuestStepIndex != step || !e.QuestFollowed) wrong += x.Name + " (clicked); ";
                    }
                }
                else if (g.Chat.Count > mark)
                {
                    offered++;
                    int n = e.QuestResults.Count;
                    if (n > most) most = n;
                    if (n < 2 || !g.Chat[mark].StartsWith("[WP] That talk with " + sp.Name + " begins ", StringComparison.Ordinal) || g.Chat.Count != mark + 1 + n) wrong += x.Name + " (list); ";
                    foreach (QuestHit h in e.QuestResults)
                        if (h.Step != Engine.TalkOf(h.Quest) + 1 || h.Step >= h.Quest.Steps.Length) wrong += h.Quest.Name + " (listed); ";
                }
                else nothing++;
                if (!e.NpcTook(x)) wrong += x.Name + " (not taken); ";
                e.Command("quest clear");
                e.QuestResults = new List<QuestHit>();
                e.Logoff();
                g.NpcGone(1);
                g.Chat.Clear();
            }
        }
        Console.WriteLine("  talks that begin a quest, said by their NPC where it stands (/wp autostart " + (start ? "on" : "off") + "): " + talks + "; " + started
            + (start ? " start a quest (" : " show a quest (") + plainest + " of them the plainest of several), "
            + offered + " offer several (at most " + most + "), " + nothing + " are all there is to their quest");
        string how = start ? "/wp autostart on: " : "as it comes: ";
        Check(how + (start ? "every talk that begins a quest starts it, offers the quests it leads to, or is all there is to it"
                           : "every talk that begins a quest shows it with a link that starts it, offers the quests it leads to, or is all there is to it"),
            wrong.Length == 0 && started + offered + nothing == talks, wrong);
        Check(how + "579 such talks in the stock data: 275 " + (start ? "start" : "show") + " a quest (36 the plainest of several), 78 offer several, 226 are all there is", talks == 579 && started == 275
            && plainest == 36 && offered == 78 && nothing == 226 && most == 8, talks + " " + started + " " + plainest + " " + offered + " " + nothing + " " + most);
        Check("none of it sent anything to the server", g.Typed.Count == 0);
        }

        // two of them as the game has them, with the flags' ties and a quest list
        Engine.UtcSource realClock = Engine.UtcClock;
        Engine.UtcClock = delegate { return utcNow; };
        try
        {
            utcNow = T0;
            e.SetQuestTies(ties);
            e.Settings.AutoStart = true;
            Quest polar = q.ByName("Polar Ursuin kill task (Mariabella Varanese)"), eater = q.ByName("Abhorrent Eater kill task (Rand, Game Hunter)");
            Check("(the two NPCs' tasks are in the table, each beginning with a talk at a place)", polar != null && eater != null && Engine.TalkOf(polar) == 0 && Engine.TalkOf(eater) == 0
                && polar.Steps[0].Spots.Length == 1 && eater.Steps[0].Spots.Length == 1);
            if (polar == null || eater == null || polar.Steps[0].Spots.Length == 0 || eater.Steps[0].Spots.Length == 0) return;
            const string HerWords = "Mariabella Varanese tells you, \"So, you wish to prove your hunting prowess? Well then.\"\n";
            g.MyLevel = 60;
            g.Npc(1, "Mariabella Varanese", polar.Steps[0].Spots[0].Pos);
            g.Me = polar.Steps[0].Spots[0].Pos.Offset(2, 0, 0);
            t = Run(e, t + 16, 150);
            int m = g.Chat.Count;
            e.ChatLine(HerWords);
            Check("Mariabella Varanese hands out her Polar Ursuin task: it starts at the killing", e.Quest == polar && e.QuestStepIndex == 1 && e.Target != null && e.Target.Name == "Polar Ursuin"
                && g.Chat[m] == "[WP] Mariabella Varanese gave you a quest. /wp autostart off: quests wait until you start them."
                && g.Chat[m + 1] == "[WP] Quest: Polar Ursuin kill task (Mariabella Varanese). Level 50+. Reward: 22,500,000 xp; a title; Polar Ursuin Pounder Plaque. Again after 20 hours.", Since(g, m));
            e.Command("quest clear");
            e.Logoff();
            g.MyLevel = 49;
            t = Run(e, t + 16, 150);
            m = g.Chat.Count;
            e.ChatLine(HerWords);
            Check("at level 49 it is not for you yet: no ! over her, and her words start nothing", e.Quest == null && g.Chat.Count == m && e.NpcOpens.Count == 0);
            g.MyLevel = 60;
            Feed(e, QLine("polarursuinkillcount", 4, utcNow - 30, "Polar Ursuin Kill Task", 25, 0));
            t = Run(e, t + 16, Engine.TrackQuietMs + 1300);
            m = g.Chat.Count;
            e.ChatLine(HerWords);
            Check("with its kill count on your quest list it is under way: her words start nothing", e.Quest == null && g.Chat.Count == m && e.NpcOpens.Count == 0);
            Feed(e, QLine("somethingelse", 1, utcNow - 30, "Something else", -1, 0));
            t = Run(e, t + 16, Engine.TrackQuietMs + 1300);
            g.NpcGone(1);
            e.Logoff();

            g.Npc(2, "Rand, Game Hunter", eater.Steps[0].Spots[0].Pos);
            g.Me = eater.Steps[0].Spots[0].Pos.Offset(2, 0, 0);
            t = Run(e, t + 16, 150);
            m = g.Chat.Count;
            e.ChatLine("Rand, Game Hunter tells you, \"This month I've tagged Voracious Eaters, Abhorrent Eaters and more.\"\n");
            List<string> names = new List<string>();
            foreach (QuestHit h in e.QuestResults) names.Add(h.Quest.Name);
            Check("Rand, Game Hunter hands out a month's five kill tasks with one talk: none starts, the five are listed, the plain tasks and not the longer quests made of them",
                e.Quest == null && g.Chat.Count == m + 6 && g.Chat[m] == "[WP] That talk with Rand, Game Hunter begins 5 quests on record. Click one, or /wp quest 1:"
                && names.Count == 5 && names.TrueForAll(delegate(string n) { return n.EndsWith(" kill task (Rand, Game Hunter)", StringComparison.Ordinal); })
                && names.Contains("Abhorrent Eater kill task (Rand, Game Hunter)") && names.Contains("Voracious Eater kill task (Rand, Game Hunter)"), string.Join(" / ", names.ToArray()));
            e.Command("quest 1");
            Check("...one picked from the list starts at its killing", e.Quest != null && e.QuestStepIndex == 1 && e.Quest.Steps[1].Kind == 'K');
            e.Command("quest clear");
            e.Logoff();

            // ---- as it comes (1.15): shown, with what it pays at your level
            e.Settings.AutoStart = false;
            string link = "<Tell:IIDString:" + Engine.LinkId + ":R";
            t = Run(e, t + 16, 150);
            m = g.Chat.Count;
            e.ChatLine("Rand, Game Hunter tells you, \"This month I've tagged Voracious Eaters, Abhorrent Eaters and more.\"\n");
            Check("as it comes, Rand's five are listed just the same", e.Quest == null && g.Chat.Count == m + 6
                && g.Chat[m] == "[WP] That talk with Rand, Game Hunter begins 5 quests on record. Click one, or /wp quest 1:" && e.QuestResults.Count == 5, Since(g, m));
            e.QuestResults = new List<QuestHit>();
            g.NpcGone(2);
            e.Logoff();
            Feed(e, QLine("somethingelse", 1, utcNow - 30, "Something else", -1, 0));
            g.MyLevel = 60;
            g.Npc(1, "Mariabella Varanese", polar.Steps[0].Spots[0].Pos);
            g.Me = polar.Steps[0].Spots[0].Pos.Offset(2, 0, 0);
            t = Run(e, t + 16, Engine.TrackQuietMs + 1300);
            m = g.Chat.Count;
            e.ChatLine(HerWords);
            Check("Mariabella Varanese's task is shown: its level, the experience, the rest of the reward, the twenty hours, and the killing it goes on with", e.Quest == null && g.Chat.Count == m + 1
                && g.Chat[m] == "[WP] Mariabella Varanese gave you a quest: " + link + polar.Id + ".1>Polar Ursuin kill task (Mariabella Varanese)</Tell>. Level 50+. XP: 22,500,000."
                    + " Also: a title; Polar Ursuin Pounder Plaque. Again after 20 hours. Step 2 of 3: Kill 25 Polar Ursuin. Click the name to start it." + OfferHint, Since(g, m));
            m = g.Chat.Count;
            e.Click("R" + polar.Id + ".1");
            Check("...a click on its name starts it at the killing", e.Quest == polar && e.QuestStepIndex == 1 && e.QuestFollowed && e.Target != null && e.Target.Name == "Polar Ursuin"
                && g.Chat[m] == "[WP] Quest: Polar Ursuin kill task (Mariabella Varanese). Level 50+. Reward: 22,500,000 xp; a title; Polar Ursuin Pounder Plaque. Again after 20 hours.", Since(g, m));
            e.Command("quest clear");
            g.NpcGone(1);
            e.Logoff();

            // two that pay a share of a level
            Quest niffis = q.ByName("Benek Niffis kill task (Colista Fluress)"), ripper = q.ByName("Olthoi Ripper kill task (Marcello)");
            Check("(two kill tasks that pay a share of a level, each beginning with a talk at a place; the second asks for level 130)", niffis != null && ripper != null
                && Engine.TalkOf(niffis) == 0 && Engine.TalkOf(ripper) == 0 && niffis.Steps[0].Spots.Length == 1 && ripper.Steps[0].Spots.Length == 1 && ripper.MinLevel == 130
                && niffis.Reward == "30% of a level in xp (at most 60,000,000); a title" && ripper.Reward == "72% of a level in xp (at most 200,000,000); a title; Olthoi Ripper Reducer Plaque",
                niffis == null || ripper == null ? "missing" : niffis.Reward + " | " + ripper.Reward);
            if (niffis == null || ripper == null || niffis.Steps[0].Spots.Length == 0 || ripper.Steps[0].Spots.Length == 0) return;
            g.MyLevel = 126;
            g.Npc(3, "Colista Fluress", niffis.Steps[0].Spots[0].Pos);
            g.Me = niffis.Steps[0].Spots[0].Pos.Offset(2, 0, 0);
            t = Run(e, t + 16, 1300);
            m = g.Chat.Count;
            e.ChatLine("Colista Fluress tells you, \"I can hear it. Can you?\"\n");
            Check("Colista Fluress's task pays 30% of a level, at most 60,000,000: at level 126 that is 49,838,426", e.Quest == null && g.Chat.Count == m + 1
                && g.Chat[m] == "[WP] Colista Fluress gave you a quest: " + link + niffis.Id + ".1>Benek Niffis kill task (Colista Fluress)</Tell>."
                    + " XP: 49,838,426 at level 126 (30% of a level, at most 60,000,000). Also: a title. Again after 20 hours. Step 2 of 3: Kill 50 Benek Niffis. Click the name to start it." + OfferHint,
                Since(g, m));
            e.Logoff();
            g.MyLevel = 60;
            t = Run(e, t + 16, 1300);
            m = g.Chat.Count;
            e.ChatLine("Colista Fluress tells you, \"I can hear it. Can you?\"\n");
            Check("...at level 60: 3,068,065", g.Chat.Count == m + 1 && g.Chat[m].IndexOf("</Tell>. XP: 3,068,065 at level 60 (30% of a level, at most 60,000,000). Also: a title.", StringComparison.Ordinal) > 0, Since(g, m));
            g.NpcGone(3);
            e.Logoff();
            g.MyLevel = 130;
            g.Npc(4, "Marcello", ripper.Steps[0].Spots[0].Pos);
            g.Me = ripper.Steps[0].Spots[0].Pos.Offset(2, 0, 0);
            t = Run(e, t + 16, 1300);
            m = g.Chat.Count;
            e.ChatLine("Marcello tells you, \"So, you wish to prove your hunting prowess? Well then.\"\n");
            Check("Marcello's task, from level 130: 72% of a level there is 134,843,184", e.Quest == null && g.Chat.Count == m + 1
                && g.Chat[m] == "[WP] Marcello gave you a quest: " + link + ripper.Id + ".1>Olthoi Ripper kill task (Marcello)</Tell>. Level 130+."
                    + " XP: 134,843,184 at level 130 (72% of a level, at most 200,000,000). Also: a title; Olthoi Ripper Reducer Plaque. Again after 20 hours. Step 2 of 3: Kill 250 Olthoi Ripper."
                    + " Click the name to start it." + OfferHint, Since(g, m));
            e.Logoff();
            g.MyLevel = 200;
            e.Command("xp bonus 12");
            t = Run(e, t + 16, 1300);
            m = g.Chat.Count;
            e.ChatLine("Marcello tells you, \"So, you wish to prove your hunting prowess? Well then.\"\n");
            Check("...at level 200 the cap, and with /wp xp bonus 12 that much on top of it", g.Chat.Count == m + 1
                && g.Chat[m].IndexOf(" Level 130+. XP: 224,000,000 at level 200 (72% of a level, at most 200,000,000), +12% counted. Also: a title; Olthoi Ripper Reducer Plaque.", StringComparison.Ordinal) > 0, Since(g, m));
            e.Command("xp bonus 0");
            e.Logoff();
            g.MyLevel = 129;
            t = Run(e, t + 16, 1300);
            m = g.Chat.Count;
            e.ChatLine("Marcello tells you, \"So, you wish to prove your hunting prowess? Well then.\"\n");
            Check("...at level 129 it is not for you yet: nothing is shown", e.Quest == null && g.Chat.Count == m && e.NpcOpens.Count == 0, Since(g, m));
            g.NpcGone(4);
            e.Logoff();
            Check("none of it sent anything to the server", g.Typed.Count == 0);
        }
        finally { Engine.UtcClock = realClock; }
    }

    /// <summary>Is a quest among the best ten for a search?</summary>
    static bool Finds(QuestTable q, string text, Quest want)
    {
        int total;
        foreach (QuestHit h in q.Find(text, 10, out total))
            if (ReferenceEquals(h.Quest, want)) return true;
        return false;
    }

    /// <summary>
    /// Thousands of things done in no sensible order, on the real tables: quests picked, stepped, held and dropped,
    /// the game's lines said (right ones and wrong ones), the pack filled and emptied, walks, portals, relogs.
    /// After every one of them the engine's state has to add up.
    /// </summary>
    static void QuestRandomPlay(QuestTable q)
    {
        section = "quests: random play";
        int actions = 0, starts = 0, finished = 0, advanced = 0, relogs = 0, cleared = 0, preyHeld = 0;
        double lineRoom = WindowLayout.Inner - WindowLayout.Slack;
        string broke = "";
        for (int seed = 1; seed <= 3 && broke.Length == 0; seed++)
        {
            Random rnd = new Random(seed * 7919);
            FakeGame g; FakeDrawer d;
            Engine e = NewEngine(out g, out d);
            e.SetQuests(q);
            // the fast routes cost a map of every portal per new target: one run in three has them on, a shorter one
            e.Settings.Routes = seed == 1;
            g.Me = new AcPos(0xA9B40019, 100, 100, 60);
            int t = Run(e, 0, 300);
            for (int i = 0; i < (seed == 1 ? 300 : 1500) && broke.Length == 0; i++)
            {
                actions++;
                Quest before = e.Quest;
                int stepBefore = e.QuestStepIndex;
                bool markedBefore = e.HasTarget;
                string did = "";
                try
                {
                    int what = rnd.Next(100);
                    QuestStep s = e.Quest != null ? e.Quest.Steps[e.QuestStepIndex] : null;
                    if (what < 12 || e.Quest == null)
                    {
                        Quest pick = q.All[rnd.Next(q.All.Count)];
                        did = "start " + pick.Name;
                        if (rnd.Next(3) == 0) e.Click("Q" + pick.Id.ToString(CultureInfo.InvariantCulture)); else e.StartQuest(pick);
                        starts++;
                    }
                    else if (what < 22) { did = "next"; e.Command("quest next"); }
                    else if (what < 27) { did = "back"; e.Command("quest back"); }
                    else if (what < 30) { did = "stop"; e.Command(rnd.Next(2) == 0 ? "quest stop" : "quest clear"); }
                    else if (what < 34) { did = "where"; e.Command("quest where " + (1 + rnd.Next(5)).ToString(CultureInfo.InvariantCulture)); }
                    else if (what < 37) { did = "clear"; e.Command("clear"); }
                    else if (what < 40) { did = "mark"; e.Command(rnd.Next(2) == 0 ? "Emily Yarow" : "here"); }
                    else if (what < 43) { did = "again"; e.Command(rnd.Next(2) == 0 ? "quest again" : "quest"); }
                    else if (what < 46) { did = "lists"; e.Command(rnd.Next(2) == 0 ? "quest steps" : "quest where"); e.Command("status"); }
                    else if (what < 52)
                    {
                        did = "kill line";
                        string who = s.Names.Length > 0 && rnd.Next(4) != 0 ? s.Names[rnd.Next(s.Names.Length)] : "Drudge Lurker";
                        e.ChatLine(rnd.Next(3) == 0 ? "You have killed " + rnd.Next(1, 400) + " " + who + "s! Your task is complete!"
                                                    : "You have killed " + rnd.Next(1, 400) + " " + who + "s! You must kill " + rnd.Next(1, 400) + " to complete your task.");
                    }
                    else if (what < 58)
                    {
                        did = "give line";
                        string who = s.Names.Length > 0 && rnd.Next(4) != 0 ? s.Names[rnd.Next(s.Names.Length)] : "Nobody";
                        e.ChatLine((rnd.Next(2) == 0 ? "You give " + who + " " : "You allow " + who + " to examine your ") + (rnd.Next(4) != 0 ? s.ItemName : "Rock") + ".");
                    }
                    else if (what < 66)
                    {
                        did = "tell";
                        string who = s.Names.Length > 0 ? s.Names[rnd.Next(s.Names.Length)] : "Nobody";
                        e.ChatLine(who + " tells you, \"" + (rnd.Next(3) != 0 ? s.Say : "Not now.") + " and so on\"");
                    }
                    else if (what < 72)
                    {
                        did = "pack";
                        if (rnd.Next(3) == 0) g.Pack.Clear();
                        else if (s.Item != 0) g.Pack[s.Item] = rnd.Next(0, s.Need + 2);
                        g.PackThrows = rnd.Next(25) == 0;
                    }
                    else if (what < 80)
                    {
                        did = "walk";
                        if (e.HasTarget && rnd.Next(4) != 0) g.Me = e.Target.Pos.Offset(rnd.Next(-70, 70), rnd.Next(-70, 70), 0);
                        else g.Me = g.Me.Offset(rnd.Next(-30, 30), rnd.Next(-30, 30), 0);
                        g.HavePlayer = rnd.Next(30) != 0;
                    }
                    else if (what < 86)
                    {
                        did = "portal";
                        AcPos to = e.HasTarget && rnd.Next(2) == 0 ? e.Target.Pos.Offset(5, 5, 0) : new AcPos(0xC6A90019, 100, 100, 20);
                        t = Jump(e, g, t, to);
                    }
                    else if (what < 90)
                    {
                        did = "relog";
                        relogs++;
                        string[] lines = e.Settings.ToLines();
                        e.Logoff();
                        bool routes = e.Settings.Routes;
                        if (rnd.Next(4) == 0) e.Settings.Reset(); else e.Settings.FromLines(lines);
                        e.Settings.Routes = routes;
                        e.RestoreTarget();
                    }
                    else if (what < 95)
                    {
                        // 1.9: the game shows monsters around you, the step's own kind or another, near and far, coming and going
                        did = "monsters";
                        for (int n = rnd.Next(1, 4); n > 0; n--)
                        {
                            int id = 5000 + rnd.Next(6);
                            if (rnd.Next(4) == 0) g.Gone(id);
                            else g.Monster(id, s != null && s.Names.Length > 0 && rnd.Next(4) != 0 ? s.Names[rnd.Next(s.Names.Length)] : "Drudge Lurker",
                                           g.Me.Offset(rnd.Next(-380, 380), rnd.Next(-380, 380), rnd.Next(-5, 15)));
                        }
                        g.CreatureLookThrows = rnd.Next(40) == 0;
                        g.CreatureLookFails = rnd.Next(40) == 0;
                        if (rnd.Next(12) == 0) e.Command(rnd.Next(3) == 0 ? "snap off" : "snap on");
                    }
                    else { did = "odd words"; e.Command("quest " + new string[] { "", "9", "0", "-3", "where x", "find", "zzzz", "next now", "ursuin", "a" }[rnd.Next(10)]); }
                    t = Run(e, t + 16, 16 * rnd.Next(1, 90));
                    // 1.9: a monster has the marker only where it has every reason to. (Looked at after a pass that
                    // drew: with no position, or in portal space, the engine doesn't get that far.)
                    int drawnBefore = d.Frames.Count;
                    t = Run(e, t + 16, 120);
                    if (d.Frames.Count > drawnBefore && e.PreyId != 0)
                    {
                        preyHeld++;
                        Quest pq = e.Quest;
                        char pk = pq == null ? ' ' : pq.Steps[e.QuestStepIndex].Kind;
                        AcPos pp;
                        if (pq == null || !e.QuestFollowed || !e.Settings.Snap || !e.HasTarget || (pk != 'K' && pk != 'L' && pk != 'D')
                            || !g.Monsters.Contains(e.PreyId) || !g.ObjectPos.TryGetValue(e.PreyId, out pp)
                            || !Engine.Wanted(g.ObjectName[e.PreyId], pq.Steps[e.QuestStepIndex].Names)
                            || !AimedAt(d.Last, pp) || Geo.Distance2D(g.Me, pp) > Engine.PreyKeep + 0.01)
                        {
                            broke = "the marker is on a monster it has no business with, after " + did;
                            break;
                        }
                    }
                }
                catch (Exception ex) { broke = "seed " + seed + " action " + i + " (" + did + "): " + ex.GetType().Name + ": " + ex.Message; break; }

                // ---- does it add up?
                Quest now = e.Quest;
                if (now != null && (e.QuestStepIndex < 0 || e.QuestStepIndex >= now.Steps.Length)) broke = "step out of range after " + did;
                else if (now == null && e.QuestFollowed) broke = "followed with no quest after " + did;
                else if (now == null && (e.Settings.Quest != "" || e.QuestLine != "No quest" || e.QuestStepLine != "")) broke = "leftovers of a quest after " + did;
                else if (now != null && e.Settings.Quest != now.Name.Replace('|', '/') + "|" + e.QuestStepIndex + "|" + (e.QuestFollowed ? "1" : "0"))
                    broke = "settings say " + e.Settings.Quest + " after " + did;
                else if (now != null && e.QuestLine != TextFit.Cut(now.Name, lineRoom)) broke = "the window's line is " + e.QuestLine + " after " + did;
                else if (TextFit.Width(e.QuestLine) > lineRoom || TextFit.Width(e.QuestStepLine) > lineRoom || TextFit.Width(e.QuestStepLine2) > lineRoom
                         || TextFit.Width(e.TargetLine) > lineRoom || TextFit.Width(e.DistanceLine) > lineRoom) broke = "a line wider than the window after " + did;
                else if (now == null && e.QuestStepLine2 != "") broke = "a second step line with no quest after " + did;
                // Clear clears the next thing there is: the marker, and with no marker the quest
                else if (did == "clear" && markedBefore && (e.HasTarget || !ReferenceEquals(now, before) || e.QuestFollowed)) broke = "clear with a marker up didn't just take the marker";
                else if (did == "clear" && !markedBefore && now != null) broke = "clear with nothing marked left the quest";
                // a quest on hold with nothing marked is named on the main page, where the Clear button is
                else if ((now != null && !e.QuestFollowed && !e.HasTarget) != e.DistanceLine.StartsWith("Quest on hold (Clear drops it): "))
                    broke = "the main page says \"" + e.DistanceLine + "\" after " + did;
                else if (now != null && e.QuestFollowed && now.Steps[e.QuestStepIndex].Spots.Length > 0 && !e.HasTarget) broke = "a followed step with a place and no marker after " + did;
                else if (now != null && e.QuestFollowed && now.Steps[e.QuestStepIndex].Spots.Length == 0 && e.HasTarget) broke = "a marker for a step with no place after " + did;
                else if (now != null && e.QuestFollowed && e.HasTarget)
                {
                    bool on = false;
                    foreach (QuestSpot sp in now.Steps[e.QuestStepIndex].Spots) if (At(sp.Pos, e.Target.Pos)) on = true;
                    if (!on) broke = "the marker isn't on any of the step's places after " + did;
                }
                if (broke.Length > 0) { broke = "seed " + seed + " action " + i + ": " + broke; break; }
                if (before != null && now == null && did == "clear") cleared++;
                else if (before != null && now == null && did != "stop" && did != "relog") finished++;
                if (before != null && ReferenceEquals(before, now) && e.QuestStepIndex > stepBefore) advanced++;
            }
        }
        Check("nothing broke and everything added up", broke.Length == 0, broke);
        Console.WriteLine("  quests, random play: " + actions + " actions, " + starts + " starts, " + advanced + " steps on, " + finished + " finished, "
                          + cleared + " cleared away, " + relogs + " relogs, " + preyHeld + " looks with the marker on a monster in sight");
        Check("it was a real workout", actions == 3300 && starts > 300 && advanced > 200 && finished > 20 && cleared > 5 && relogs > 80 && preyHeld > 30,
              actions + " actions, " + starts + " starts, " + advanced + " steps on, " + finished + " finished, " + cleared + " cleared away, " + relogs + " relogs, "
              + preyHeld + " with a monster");
    }
}
