// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// QuestTests.cs - the quest table and the engine walking a quest: finding one, the steps, what ticks a step off
// (chat, the pack, a portal), holding and dropping, coming back after a relog. On a small made-up table that
// sits on the small world of RouteTests.cs, then on the real table.
// Part of the test program in Tests.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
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
        Check("stamped with the database it came from", q.Stamp.StartsWith("WaypointMarker quests 3 | ACE-World-16PY", StringComparison.Ordinal), q.Stamp);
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

        WindowRealFitTests(q);
        QuestRandomPlay(q);
    }

    /// <summary>
    /// Thousands of things done in no sensible order, on the real tables: quests picked, stepped, held and dropped,
    /// the game's lines said (right ones and wrong ones), the pack filled and emptied, walks, portals, relogs.
    /// After every one of them the engine's state has to add up.
    /// </summary>
    static void QuestRandomPlay(QuestTable q)
    {
        section = "quests: random play";
        int actions = 0, starts = 0, finished = 0, advanced = 0, relogs = 0, cleared = 0;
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
                    else { did = "odd words"; e.Command("quest " + new string[] { "", "9", "0", "-3", "where x", "find", "zzzz", "next now", "ursuin", "a" }[rnd.Next(10)]); }
                    t = Run(e, t + 16, 16 * rnd.Next(1, 90));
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
                          + cleared + " cleared away, " + relogs + " relogs");
        Check("it was a real workout", actions == 3300 && starts > 300 && advanced > 200 && finished > 20 && cleared > 10 && relogs > 80,
              actions + " actions, " + starts + " starts, " + advanced + " steps on, " + finished + " finished, " + cleared + " cleared away, " + relogs + " relogs");
    }
}
