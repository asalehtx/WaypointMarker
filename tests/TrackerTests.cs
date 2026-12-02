// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// TrackerTests.cs - the quest tracker (1.6): reading /myquests lines, the three tabs, search, timers, kill
// counts, the Refresh rule (nothing is sent unless you switched that on), and the character's file.
//
// The lines are in the format ACE prints (Source/ACE.Server/Command/Handlers/PlayerCommands.cs, HandleQuests):
//     name - N solves (last)"description" maxSolves minDelta
// and the flags used here are real ones from the stock database, with made-up counts and times.
// Part of the test program in Tests.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using WaypointMarker;

public static partial class Tests
{
    // Midnight on a clock six hours behind UTC, as November 30, 2026 begins: 6:00 AM UTC.
    static readonly long T0 = (long)(new DateTime(2026, 11, 30, 6, 0, 0, DateTimeKind.Utc) - TrackRules.Epoch).TotalSeconds;
    static long utcNow;

    static string QLine(string key, int solves, long last, string message, int max, long delta)
    {
        return key + " - " + solves.ToString(CultureInfo.InvariantCulture) + " solves (" + last.ToString(CultureInfo.InvariantCulture) + ")\""
            + message + "\" " + max.ToString(CultureInfo.InvariantCulture) + " " + delta.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Seventeen flags of a character who has been around: seven timed, four kill counters, six one-time.</summary>
    static string[] SampleQuests()
    {
        return new string[]
        {
            QLine("aerbaxcompletedwait", 3, T0 - 3600, "Players wait time to receive rewards for Aerbax Citadel", -1, 72000),
            QLine("acolyteherrenskey_pickup", 1, T0 - 80000, "Player has picked up Acolyte Herrens Key", -1, 72000),
            QLine("stipendtimer_0812", 5, T0 - 172800, "Stipend Timer", -1, 2592000),
            QLine("abductedcompleted_0313", 1, T0 - 100, "quest timer", -1, 72000),
            QLine("killtasktormentedshadowswait", 2, T0 - 71990, "quest timer", -1, 72000),
            QLine("completedcolosseum", 12, T0 - 999999, "Completed Colosseum", -1, 0),
            QLine("goldletterinprogress", 100, T0 - 5000, "Turn in Timer/Counter for Lucky Gold Letters", 100, 604800),
            QLine("killtaskdrudgeraveners_0507", 12, T0 - 60, "Drudge Raveners Kill Task", 50, 0),
            QLine("tumerokkillcount", 25, T0 - 7000, "Tumerok Kill Counter", 25, 0),
            QLine("colocritterskilled", 37, T0 - 90000, "Player has killed a creature found in a Colo Arena", -1, 0),
            QLine("killtaskengineer1", 0, T0 - 40, "kill counter", 1, 0),
            QLine("accessatlanslaboratory", 1, T0 - 1512000, "Access granted to the Atlan's Laboratory", 1, 0),
            QLine("eventgolemkiller", 1, T0 - 2000000, "Player has killed this event boss", 1, 0),
            QLine("eventdrudgekiller", 1, T0 - 2100000, "Player has killed this event boss", 1, 0),
            QLine("explorationmarkersthemes", 23, T0 - 3000000, "Theme Group of Exploration Markers found.", 63, 0),
            QLine("killtasksoldiercompleted", 1, T0 - 4000000, "quest timer", 1, 0),
            QLine("bellowsstarted", 0, T0 - 50, "Player has started Bellows", 1, 0),
        };
    }

    /// <summary>The game prints the lines one after another; Decal hands each over with a line feed on its end.</summary>
    static int Feed(Engine e, params string[] lines)
    {
        int hidden = 0;
        foreach (string line in lines) if (e.ChatLine(line + "\n")) hidden++;
        return hidden;
    }

    /// <summary>What the plugin said in chat since a mark, each line with a line feed after it.</summary>
    static string Said(FakeGame g, int from)
    {
        System.Text.StringBuilder b = new System.Text.StringBuilder();
        for (int i = from; i < g.Chat.Count; i++) b.Append(g.Chat[i]).Append('\n');
        return b.ToString();
    }

    static bool SaidIn(FakeGame g, int from, string part) { return Said(g, from).IndexOf(part, StringComparison.Ordinal) >= 0; }

    // The lists follow the search box a fifth of a second after the last key, at the engine's next look (it
    // takes ten a second): a third of a second covers it.
    const int TypePause = Engine.TrackTypeMs + 160;

    static QuestFlag Flag(string line)
    {
        QuestFlag f;
        return TrackRules.Parse(line, out f) ? f : null;
    }

    static TrackKind KindOf(string key, long delta, int max, string message)
    {
        QuestFlag f = Flag(QLine(key, 1, T0, message, max, delta));
        return f == null ? (TrackKind)(-1) : f.Kind;
    }

    static string Words(QuestFlag f, long now)
    {
        string status, detail; int tone;
        TrackRules.Describe(f, now, out status, out detail, out tone);
        return status + "|" + detail + "|" + tone;
    }

    static string Names(List<TrackRow> rows)
    {
        List<string> n = new List<string>();
        foreach (TrackRow r in rows) n.Add(r.Flag.Key);
        return string.Join(" ", n.ToArray());
    }

    static TrackRow Row(Engine e, string key)
    {
        for (int t = 0; t < 3; t++)
            foreach (TrackRow r in e.TrackRows(t)) if (r.Flag.Key == key) return r;
        return null;
    }

    /// <summary>A fresh engine with the seventeen sample flags in it, as if another plugin had asked for them at login.</summary>
    static Engine TrackerEngine(out FakeGame g, out int now)
    {
        FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        utcNow = T0;
        now = Run(e, 1000, 100);
        Feed(e, SampleQuests());
        now = Run(e, now, Engine.TrackQuietMs + 200);
        return e;
    }

    static void TrackerTests()
    {
        Engine.UtcSource realClock = Engine.UtcClock;
        TrackRules.LocalTime realZone = TrackRules.Local;
        Engine.UtcClock = delegate { return utcNow; };
        TrackRules.Local = delegate(DateTime utc) { return utc.AddHours(-6); };       // a clock six hours behind UTC
        try
        {
            TrackLineTests();
            TrackKindTests();
            TrackNameTests();
            TrackWordTests();
            TrackListingTests();
            TrackSearchTests();
            TrackTimerTests();
            TrackRefreshTests();
            TrackKillTests();
            TrackFileTests();
            TrackCommandTests();
            TrackFitTests();
            TrackMarkTests();
            TrackTieTests();
            TrackButtonTests();
            TrackWaypointTests();
        }
        finally
        {
            Engine.UtcClock = realClock;
            TrackRules.Local = realZone;
        }
        Check("the real clock is back, and it is after this was written", Engine.UtcClock() > T0 - 86400L * 30);
    }

    /// <summary>
    /// Every quest flag of the stock server data through the tracker's reader and its tab rule. The flags come
    /// from tools/build_quests.py --flags (run_all.sh, step 6, when the ACE world database is on the machine):
    /// name, wait, most solves, description, K where creatures count their deaths on it.
    /// </summary>
    static void StockFlagTests(string path, string questTable)
    {
        section = "tracker: the stock quest flags";
        int[] tab = new int[3];
        int total = 0, same = 0, counters = 0, onTab = 0;
        string elsewhere = "", notRead = "";
        // with the quest table: how many of the server's timers and kill counters have a quest on record
        QuestTies ties = null;
        if (questTable != null)
            using (FileStream fs = File.OpenRead(questTable)) ties = QuestTies.LoadGzipHead(fs);
        int timers = 0, own = 0, marked = 0, byThing = 0, countersTied = 0, sets = 0, smallSets = 0, noLimit = 0;
        int[] timerLeads = new int[3], counterLeads = new int[3];          // to one quest, to a list of up to eight, to a longer one
        foreach (string line in File.ReadAllLines(path))
        {
            string[] f = line.Split('\t');
            if (f.Length != 5) continue;
            total++;
            // the way the server prints it: the name in lower case, three solves, the last one a while ago
            QuestFlag q = Flag(f[0].ToLowerInvariant() + " - 3 solves (1764470000)\"" + f[3] + "\" " + f[2] + " " + f[1] + "\n");
            if (q == null) { notRead += " " + f[0]; continue; }
            if (q.Key == f[0].ToLowerInvariant() && q.Message == f[3] && q.Max.ToString(CultureInfo.InvariantCulture) == f[2]
                && q.Delta.ToString(CultureInfo.InvariantCulture) == f[1] && q.Solves == 3 && q.Last == 1764470000L) same++;
            tab[(int)q.Kind]++;
            if (f[4] == "K")
            {
                counters++;
                if (q.Kind == TrackKind.KillTask) onTab++; else elsewhere += " " + q.Key;
                if (ties != null && ties.Of(q.Key, QuestTies.Kills).Length > 0) countersTied++;
                int handIn = ties == null ? 0 : Engine.TrackCounted(q, ties).Count;
                if (handIn > 0) counterLeads[handIn == 1 ? 0 : handIn <= 8 ? 1 : 2]++;
            }
            if (TrackRules.MarkRoom(q) > 0) { sets++; if (q.Max < 1023) smallSets++; }
            else if (q.Max >= TrackRules.NoLimitFrom) noLimit++;
            if (ties != null && q.Delta > 0)
            {
                timers++;
                if (ties.Of(q.Key, QuestTies.Timer).Length > 0) own++;
                else if (ties.Of(q.Key, QuestTies.Mark).Length > 0) marked++;
                else if (ties.Of(q.Key, QuestTies.Thing).Length > 0) byThing++;
                int restart = Engine.TrackQuestsOf(q, ties).Count;
                if (restart > 0) timerLeads[restart == 1 ? 0 : restart <= 8 ? 1 : 2]++;
            }
        }
        Console.WriteLine("  stock quest flags: " + sets + " are sets of marks (" + smallSets + " of them small ones that say \"bit\"), " + noLimit + " count to a limit of millions");
        Check("the flags whose limit is all ones: 22 from 1,023 up, and the small ones that say they hold bits", sets - smallSets == 22 && smallSets > 5 && smallSets < 40 && noLimit == 2,
            sets + " sets, " + smallSets + " small, " + noLimit + " without a real limit");
        if (ties != null)
        {
            Console.WriteLine("  stock quest flags: of " + timers + " with a wait, " + (own + marked + byThing) + " have a quest on record (" + own + " as the quest's own timer, "
                + marked + " as a mark of it, " + byThing + " through a thing a step is done at or gets); " + countersTied + " of " + counters + " kill counters");
            Check("eight timers in ten have a quest on record: 741 as a quest's own, 63 as a mark, 1,059 through a thing a step is done at or gets",
                timers == 2355 && own == 741 && marked == 63 && byThing == 1059, timers + " " + own + " " + marked + " " + byThing);
            Check("...and 174 of the 181 kill counters", countersTied == 174 && counters == 181, countersTied + " of " + counters);
            Console.WriteLine("  stock quest flags: a timer's button leads to one quest for " + timerLeads[0] + ", to a list of up to eight for " + timerLeads[1] + ", to a longer list for "
                + timerLeads[2] + "; a kill counter's to one quest for " + counterLeads[0] + ", to a list for " + (counterLeads[1] + counterLeads[2]));
            Check("of those 1,863 timers, 1,453 lead to one quest, 396 to a list of up to eight, 14 to a longer one", timerLeads[0] == 1453 && timerLeads[1] == 396 && timerLeads[2] == 14
                && timerLeads[0] + timerLeads[1] + timerLeads[2] == own + marked + byThing, timerLeads[0] + " " + timerLeads[1] + " " + timerLeads[2]);
            Check("...of the 174 kill counters, 145 lead to one quest and 29 to a list of up to eight", counterLeads[0] == 145 && counterLeads[1] == 29 && counterLeads[2] == 0,
                counterLeads[0] + " " + counterLeads[1] + " " + counterLeads[2]);
        }
        Console.WriteLine("  stock quest flags: " + total + " read, Timed " + tab[0] + ", KillTask " + tab[1] + ", Once " + tab[2] + "; "
            + onTab + " of " + counters + " kill counters on the KillTask tab");
        Check("every flag's line is read", total > 4000 && notRead.Length == 0, total + notRead);
        Check("...and read back as the server has it", same == total, same + " of " + total);
        Check("the three tabs hold them all: 2,370 timed, 300 kill counters, 1,567 one-time", tab[0] == 2370 && tab[1] == 300 && tab[2] == 1567 && total == 4237,
            tab[0] + " " + tab[1] + " " + tab[2]);
        // The one not there: taskgrave1bosskillstarted, one kill of the Shambling Archivist. Its name ends like
        // the marks of other kill tasks ("...started"), and with one solve to make it reads as done either way.
        Check("180 of the 181 flags that creatures count their deaths on are on the KillTask tab", counters == 181 && onTab == 180 && elsewhere == " taskgrave1bosskillstarted",
            onTab + " of " + counters + elsewhere);
    }

    // ============================================================================================
    static void TrackLineTests()
    {
        section = "tracker: reading a line";
        QuestFlag f = Flag("aerbaxcompletedwait - 3 solves (1764470000)\"Players wait time to receive rewards for Aerbax Citadel\" -1 72000");
        Check("the server's line is read", f != null);
        if (f == null) return;
        Check("key, solves, when", f.Key == "aerbaxcompletedwait" && f.Solves == 3 && f.Last == 1764470000L);
        Check("description, limit, wait", f.Message == "Players wait time to receive rewards for Aerbax Citadel" && f.Max == -1 && f.Delta == 72000);
        Check("with the line feed Decal leaves on it", Flag("aercyno - 1 solves (5)\"Aerlinthe Cynosure\" -1 72000\n") != null
            && Flag("  aercyno - 1 solves (5)\"Aerlinthe Cynosure\" -1 72000 \r\n") != null);
        Check("a key in capitals comes out lower case", Flag("AerCyno - 1 solves (5)\"Aerlinthe Cynosure\" -1 72000").Key == "aercyno");
        f = Flag("riddle1 - 1 solves (77)\"He said \"come back\" and left\" 1 0");
        Check("quote marks inside the description", f != null && f.Message == "He said \"come back\" and left" && f.Max == 1 && f.Delta == 0);
        f = Flag("spaced - 1 solves (5)\"  spaced out  \" 1 0");
        Check("spaces around a description go", f != null && f.Message == "spaced out");
        f = Flag("nothing - 0 solves (0)\"\" 1 0");
        Check("an empty description, no solves, never", f != null && f.Message == "" && f.Solves == 0 && f.Last == 0);
        f = Flag("crystallinemarkersfound - 33554431 solves (1700000000)\"Crystalline Markers Found by Player\" 33554431 0");
        Check("big numbers", f != null && f.Solves == 33554431 && f.Max == 33554431);
        f = Flag("odd - 99999999999 solves (1700000000)\"x\" -1 4294967295");
        Check("a count past what an int holds stops at the top; the wait is as long as it says", f != null && f.Solves == int.MaxValue && f.Delta == 4294967295L);
        f = Flag("kill-task_0407 - 2 solves (9)\"Tab\there\" 5 0");
        Check("dashes and underscores in a key, a tab in a description", f != null && f.Key == "kill-task_0407" && f.Message == "Tab\there");

        string[] not =
        {
            null, "", "hello", "You have killed 12 Drudge Raveners! You must kill 50 to complete your task.",
            "AnotherPlayer says, \"aercyno - 1 solves (5)\"Aerlinthe Cynosure\" -1 72000\"",
            "AnotherPlayer tells you, \"aercyno - 1 solves (5)\"x\" -1 72000\"",
            "[Allegiance] AnotherPlayer says, \"aercyno - 1 solves (5)\"x\" -1 72000\"",
            "[WP] aercyno - 1 solves (5)\"x\" -1 72000",
            "[aercyno - 1 solves (5)\"x\" -1 72000",
            "aercyno] - 1 solves (5)\"x\" -1 72000",
            "aer\tcyno - 1 solves (5)\"x\" -1 72000",
            "two words - 1 solves (5)\"x\" -1 72000",
            "aercyno - 1 solves (5)",                                // no description, no limits
            "aercyno - 1 solves (5)\"x\"",
            "aercyno - 1 solves (5)\"x\" -1",
            "aercyno - 1 solves (5)\"x\" -1 72000 9",
            "aercyno - 1 solves (5)\"x\" -1 -5",
            "aercyno - 1 solves (5)\"x\" many 72000",
            "aercyno - 1 solves (5)\"x -1 72000",                      // the description never closes
            "aercyno - 1 solves (5) \"x\" -1 72000",
            "aercyno - x solves (5)\"x\" -1 72000",
            "aercyno - 1 solves ()\"x\" -1 72000",
            "aercyno - 1 solves (5\"x\" -1 72000",
            "aercyno - -1 solves (5)\"x\" -1 72000",
            "aercyno - 1 solved (5)\"x\" -1 72000",
            "aercyno 1 solves (5)\"x\" -1 72000",
            " - 1 solves (5)\"x\" -1 72000",
            "\"aercyno\" - 1 solves (5)\"x\" -1 72000",
        };
        string wrong = "";
        foreach (string line in not) if (Flag(line) != null) wrong += " <" + line + ">";
        Check("lines that are no quest line", wrong.Length == 0, wrong);
        // what a player can make: an emote, which the game shows as the player's name and then the words
        f = Flag("AnotherPlayer - 5 solves (1764470000)\"Fake\" 1 0");
        Check("an emote can look like a flag named after its player (the listing rule keeps it from doing harm)", f != null && f.Key == "anotherplayer");
    }

    // ============================================================================================
    static void TrackKindTests()
    {
        section = "tracker: which tab";
        // key, wait, limit, description: from the stock database (ACE-World-16PY)
        Check("a wait and no limit: Timed", KindOf("aerbaxcompletedwait", 72000, -1, "Players wait time to receive rewards for Aerbax Citadel") == TrackKind.Timed
            && KindOf("stipendtimer_0812", 2592000, -1, "Stipend Timer") == TrackKind.Timed);
        Check("a kill task's own wait is a timer", KindOf("heawindreavekilltask", 72000, -1, "Hea Windreave Kill Task") == TrackKind.Timed
            && KindOf("killtasktormentedshadowswait", 72000, -1, "quest timer") == TrackKind.Timed
            && KindOf("killtaskmcgreggortentaclewait_0908", 72000, -1, "Tentacle of Tthuun Kill Task for Valerian McGreggor wait timer") == TrackKind.Timed);
        Check("no wait and no limit: Timed (it can always be done again)", KindOf("completedcolosseum", 0, -1, "Completed Colosseum") == TrackKind.Timed
            && KindOf("carenziracewins", 0, -1, "Total Carenzi Race Wins") == TrackKind.Timed);
        Check("a wait up to a limit: Timed", KindOf("goldletterinprogress", 604800, 100, "Turn in Timer/Counter for Lucky Gold Letters") == TrackKind.Timed);

        Check("a kill counter by its name", KindOf("killtaskdrudgeraveners_0507", 0, 50, "Drudge Raveners Kill Task") == TrackKind.KillTask
            && KindOf("killtaskshadowvortex", 0, 3, "kill counter") == TrackKind.KillTask
            && KindOf("gurukmonstrositykillcount", 0, 10, "Guruk Monstrosity Kill Counter") == TrackKind.KillTask
            && KindOf("sarcophaguskillcount", 0, 4, "SarcophagusKillCount") == TrackKind.KillTask);
        Check("each of the names alone is enough: killtask, killcount, bosskill, with a description that says nothing of kills",
            KindOf("killtaskolthoi_0407", 0, 50, "Olthoi hunt") == TrackKind.KillTask && KindOf("olthoikillcount", 0, 50, "Olthoi hunt") == TrackKind.KillTask
            && KindOf("taskqueenbosskill", 0, 1, "The queen") == TrackKind.KillTask && KindOf("killtaskqueen", 0, 1, "The queen") == TrackKind.KillTask
            && KindOf("queenkillcount", 0, 1, "The queen") == TrackKind.KillTask);
        Check("a kill counter by its description", KindOf("startedfiregolems", 0, 30, "Fire Golem Kill Task") == TrackKind.KillTask
            && KindOf("hunt_tusker", 0, 25, "Tusker kill count") == TrackKind.KillTask);
        Check("...kills, ...killed, ...killer, slayer quests and the golem lords", KindOf("glendeninvaderskills", 0, 20, "x") == TrackKind.KillTask
            && KindOf("glendeninvaderskills_0911", 0, 20, "x") == TrackKind.KillTask
            && KindOf("mfcritterkilled", 0, 7, "Counter for Monster Fights") == TrackKind.KillTask
            && KindOf("golemcoralviceroyslayerquest", 0, 11, "You are on the Mud Golem Sludge Lord Slayer Quest") == TrackKind.KillTask
            && KindOf("totalgolemmudsludgelorddead", 0, 10, "You have killed some Mud Golem SLudge Lords") == TrackKind.KillTask);
        Check("...killer with more than one to count", KindOf("arenakiller", 0, 5, "Waves") == TrackKind.KillTask);
        Check("totalgolem is only a kill count when it ends in dead", KindOf("totalgolemsseen", 0, 10, "x") == TrackKind.Once);
        Check("kills counted with no end to them", KindOf("colocritterskilled", 0, -1, "Player has killed a creature found in a Colo Arena") == TrackKind.KillTask
            && KindOf("rynthidgenesiskillcount", 0, -1, "Player has killed a creature in Rynthid Genesis.") == TrackKind.KillTask);
        Check("one kill to make is a kill task too", KindOf("killtaskengineer1", 0, 1, "kill counter") == TrackKind.KillTask
            && KindOf("freebooterkilltaskboss10809", 0, 1, "Large Ardant Moarsman Kill Task") == TrackKind.KillTask
            && KindOf("taskfreebooterbanditbosskill", 0, 1, "Mana Hunter Boss Kill Task") == TrackKind.KillTask
            && KindOf("rynthidrarebosskillcount", 0, 1, "Rynthid Rare Boss Kill Counter") == TrackKind.KillTask);
        Check("a kill task's marks are not its counter", KindOf("killtasksoldiercompleted", 0, 1, "quest timer") == TrackKind.Once
            && KindOf("killtaskputridmoarstarted_0307", 0, 1, "Putrid Moar Kill Task Started") == TrackKind.Once
            && KindOf("killtaskintensewispsshivolwait", 0, 1, "Crystalline Intense Wisp Kill Task Shivering and Voltaic") == TrackKind.Once
            && KindOf("sanctumguardiankilltask_completed", 0, 1, "Sanctum Guardian Spirit KillTask completed.") == TrackKind.Once);
        string notMarks = "";
        foreach (string mark in new string[] { "completed", "complete", "done", "finished", "started", "start", "wait", "timer", "flag", "access" })
            if (KindOf("killtaskgolem" + mark, 0, 1, "x") != TrackKind.Once || KindOf("killtaskgolem" + mark + "_0407", 0, 1, "x") != TrackKind.Once
                || KindOf("killtaskgolem" + mark + "2", 0, 1, "x") != TrackKind.Once) notMarks += " " + mark;
        Check("every ending that marks a kill task's state, with a date or a number after it or without", notMarks.Length == 0, notMarks);
        Check("an ending is an ending: the same word elsewhere in the name is no mark", KindOf("startedkilltaskgolem", 0, 1, "x") == TrackKind.KillTask
            && KindOf("killtaskwaitinggolem", 0, 1, "x") == TrackKind.KillTask);
        Check("with more than one kill to make, an ending changes nothing", KindOf("killtaskgolemstarted", 0, 25, "x") == TrackKind.KillTask);
        Check("one-time flags with kill in them are one-time flags", KindOf("eventgolemkiller", 0, 1, "Player has killed this event boss") == TrackKind.Once
            && KindOf("keerikkilled", 0, 1, "You killed Keerik.") == TrackKind.Once
            && KindOf("ongolemplatinumkingslayerquest", 0, 1, "You are on the Mud Golem Sludge Lord Slayer Quest") == TrackKind.Once);
        Check("skill is not kill", KindOf("usedskillreset", 0, -1, "Used skill reset at Asheron's Castle") == TrackKind.Timed
            && KindOf("arcaneloreskillquest", 0, 1, "I want to raise this skill.") == TrackKind.Once
            && KindOf("skillsellbackalchemy", 0, 3, "Skill sellback quest.") == TrackKind.Once);

        Check("one solve: Once", KindOf("accessatlanslaboratory", 0, 1, "Access granted to the Atlan's Laboratory") == TrackKind.Once
            && KindOf("krystnpcmoving", 10, 1, "Kryst NPC is in motion") == TrackKind.Once);
        Check("a counter with a top and no wait: Once", KindOf("explorationmarkersthemes", 0, 63, "Theme Group of Exploration Markers found.") == TrackKind.Once
            && KindOf("splintersgivenulgrim", 0, 9, "Number of splinters handed to Ulgrim.") == TrackKind.Once);
        Check("no solves allowed at all: Once", KindOf("deadend", 0, 0, "x") == TrackKind.Once && KindOf("deadend", 72000, 0, "x") == TrackKind.Once);
        Check("the tabs are named as asked", Engine.TrackTabs.Length == 3 && Engine.TrackTabs[(int)TrackKind.Timed] == "Timed"
            && Engine.TrackTabs[(int)TrackKind.KillTask] == "KillTask" && Engine.TrackTabs[(int)TrackKind.Once] == "Once");
    }

    // ============================================================================================
    static void TrackNameTests()
    {
        section = "tracker: names";
        Check("Player has ... goes", TrackRules.Tidy("Player has picked up Acolyte Herrens Key") == "Picked up Acolyte Herrens Key");
        Check("Players ..., Player ..., You have ..., You've ...", TrackRules.Tidy("Players wait time to receive rewards for Aerbax Citadel") == "Wait time to receive rewards for Aerbax Citadel"
            && TrackRules.Tidy("Player flag to use the Shrine of Black Water") == "Flag to use the Shrine of Black Water"
            && TrackRules.Tidy("You have turned in this item already.") == "Turned in this item already."
            && TrackRules.Tidy("You've completed the Keerik quest.") == "Completed the Keerik quest.");
        Check("any case, and spaces around it", TrackRules.Tidy("  player has started Bellows ") == "Started Bellows");
        Check("the rest is left as the server wrote it", TrackRules.Tidy("You killed Keerik.") == "You killed Keerik."
            && TrackRules.Tidy("Aerlinthe Cynosure") == "Aerlinthe Cynosure" && TrackRules.Tidy("Player's own notes") == "Player's own notes"
            && TrackRules.Tidy("") == "" && TrackRules.Tidy(null) == "");
        Check("nothing is cut down to a stub", TrackRules.Tidy("Player has it") == "Player has it" && TrackRules.Tidy("Player has") == "Player has"
            && TrackRules.Tidy("Player has keys") == "Keys");
        Check("descriptions that say nothing", TrackRules.SaysNothing("quest timer") && TrackRules.SaysNothing("Quest Timer ") && TrackRules.SaysNothing("kill counter")
            && TrackRules.SaysNothing("") && TrackRules.SaysNothing(null) && TrackRules.SaysNothing("This quest flag is obsolete.") && TrackRules.SaysNothing("TBD"));
        string says = "";
        foreach (string d in new string[] { "quest timer", "quest counter", "kill counter", "kill count", "kill task timer", "timer", "counter", "tbd",
                                            "this quest flag is obsolete.", "unused questflag" })
            if (!TrackRules.SaysNothing(d) || !TrackRules.SaysNothing(d.ToUpperInvariant())) says += " <" + d + ">";
        Check("every one of the empty descriptions, in any case", says.Length == 0, says);
        Check("descriptions that say something", !TrackRules.SaysNothing("Stipend Timer") && !TrackRules.SaysNothing("Tumerok Kill Counter")
            && !TrackRules.SaysNothing("quest timer for Aerbax"));

        Tracker t = new Tracker();
        List<QuestFlag> all = new List<QuestFlag>();
        foreach (string line in SampleQuests()) all.Add(Flag(line));
        t.Set(all, T0);
        Check("the description is the name, tidied", t.Find("aerbaxcompletedwait").Name == "Wait time to receive rewards for Aerbax Citadel"
            && t.Find("stipendtimer_0812").Name == "Stipend Timer" && t.Find("bellowsstarted").Name == "Started Bellows");
        Check("a description that says nothing: the key", t.Find("abductedcompleted_0313").Name == "abductedcompleted_0313"
            && t.Find("killtaskengineer1").Name == "killtaskengineer1" && t.Find("killtasksoldiercompleted").Name == "killtasksoldiercompleted");
        Check("two flags with one description: their keys", t.Find("eventgolemkiller").Name == "eventgolemkiller" && t.Find("eventdrudgekiller").Name == "eventdrudgekiller");
        Check("counted by tab", t.Count(TrackKind.Timed) == 7 && t.Count(TrackKind.KillTask) == 4 && t.Count(TrackKind.Once) == 6 && t.Flags.Count == 17);
        // the same flag twice in one listing: the later line counts, and it keeps its place
        List<QuestFlag> twice = new List<QuestFlag>();
        twice.Add(Flag(QLine("aercyno", 1, 5, "Aerlinthe Cynosure", -1, 72000)));
        twice.Add(Flag(QLine("other", 1, 5, "Other", 1, 0)));
        twice.Add(Flag(QLine("aercyno", 2, 9, "Aerlinthe Cynosure", -1, 72000)));
        t.Set(twice, T0);
        Check("the same flag twice: once, as the later line has it", t.Flags.Count == 2 && t.Flags[0].Key == "aercyno" && t.Flags[0].Solves == 2
            && t.Flags[0].Name == "Aerlinthe Cynosure");
        // once the twin is gone, the description is a name again
        List<QuestFlag> one = new List<QuestFlag>();
        one.Add(Flag(QLine("eventgolemkiller", 1, 5, "Player has killed this event boss", 1, 0)));
        t.Set(one, T0);
        Check("alone with its description: that is its name", t.Flags[0].Name == "Killed this event boss");
        List<QuestFlag> more = new List<QuestFlag>();
        more.Add(Flag(QLine("eventdrudgekiller", 1, 5, "Player has killed this event boss", 1, 0)));
        t.Add(more);
        Check("a twin added later: both go by their keys", t.Flags.Count == 2 && t.Flags[0].Name == "eventgolemkiller" && t.Flags[1].Name == "eventdrudgekiller");
        Check("search text holds key and description, lower case", t.Flags[0].Hay == "eventgolemkiller player has killed this event boss");
    }

    // ============================================================================================
    static void TrackWordTests()
    {
        section = "tracker: status in words";
        QuestFlag f = Flag(QLine("aerbaxcompletedwait", 3, T0 - 3600, "x", -1, 72000));
        Check("on a timer: the time left", Words(f, T0) == "On timer|19h 0m|0", Words(f, T0));
        Check("a second before it runs out", Words(f, T0 + 68399) == "On timer|1s|0", Words(f, T0 + 68399));
        Check("ready the second it runs out", Words(f, T0 + 68400) == "Ready||1" && Words(f, T0 + 999999) == "Ready||1", Words(f, T0 + 68400));
        Check("when it is ready, and how long is left", TrackRules.ReadyAt(f) == T0 + 68400 && TrackRules.Left(f, T0) == 68400 && TrackRules.Left(f, T0 + 68400) == 0);
        Check("long after it ran out there is still nothing left, not less than nothing", TrackRules.Left(f, T0 + 999999) == 0 && TrackRules.Left(f, T0 + 68401) == 0);
        f = Flag(QLine("completedcolosseum", 12, T0 - 5, "x", -1, 0));
        Check("no wait: always ready", Words(f, T0) == "Ready||1" && TrackRules.ReadyAt(f) == 0 && TrackRules.Left(f, T0) == 0, Words(f, T0));
        f = Flag(QLine("krystnpcmoving", 1, T0, "Kryst NPC is in motion", 1, 10));
        Check("a one-time flag with a wait on it is not a timer: nothing left to wait for", f.Kind == TrackKind.Once && TrackRules.Left(f, T0) == 0 && Words(f, T0) == "Done|Nov 30, 2026|0", Words(f, T0));
        // a flag for one solve, set down with none made yet and a wait on it: rare, and on the Once tab it never counts down
        f = Flag(QLine("krystnpcmoving", 0, T0, "Kryst NPC is in motion", 1, 10));
        Check("a one-time flag not solved yet doesn't wait either", f.Kind == TrackKind.Once && !TrackRules.Spent(f) && TrackRules.Left(f, T0) == 0 && Words(f, T0) == "Not yet||0", Words(f, T0));
        f = Flag(QLine("goldletterinprogress", 100, T0 - 5, "x", 100, 604800));
        Check("a timed flag at its limit is done, whatever its timer says", Words(f, T0) == "Done|100 of 100|0" && TrackRules.Left(f, T0) == 0 && TrackRules.Spent(f), Words(f, T0));
        f = Flag(QLine("goldletterinprogress", 99, T0 - 5, "x", 100, 604800));
        Check("one short of its limit it waits like any other", Words(f, T0) == "On timer|6d 23h|0" && !TrackRules.Spent(f), Words(f, T0));

        f = Flag(QLine("killtaskdrudgeraveners_0507", 12, T0, "Drudge Raveners Kill Task", 50, 0));
        Check("a kill task under way", Words(f, T0) == "In progress|12 of 50|0", Words(f, T0));
        f.Solves = 50;
        Check("a kill task complete: good news", Words(f, T0) == "Complete|50 of 50|1", Words(f, T0));
        f.Solves = 51;
        Check("past the number is complete too", Words(f, T0) == "Complete|51 of 50|1");
        f = Flag(QLine("colocritterskilled", 1234, T0, "x", -1, 0));
        Check("kills with no end to them are counted", Words(f, T0) == "Counting|1,234 kills|0", Words(f, T0));
        f.Solves = 1;
        Check("one kill", Words(f, T0) == "Counting|1 kill|0");

        f = Flag(QLine("accessatlanslaboratory", 1, T0 - 1512000, "x", 1, 0));
        Check("done once: the day", Words(f, T0) == "Done|Nov 12, 2026|0", Words(f, T0));
        f = Flag(QLine("bellowsstarted", 0, T0, "x", 1, 0));
        Check("a one-time flag with no solve yet", Words(f, T0) == "Not yet||0", Words(f, T0));
        f = Flag(QLine("explorationmarkersthemes", 23, T0, "x", 63, 0));
        Check("a counter with a top", Words(f, T0) == "In progress|23 of 63|0", Words(f, T0));
        f.Solves = 63;
        Check("a counter at its top", Words(f, T0) == "Done|63 of 63|0", Words(f, T0));
        f = Flag(QLine("deadend", 0, 0, "x", 0, 0));
        Check("no solves allowed and no date: done, and nothing more to say", Words(f, T0) == "Done||0", Words(f, T0));

        Check("time left in two units", TrackRules.Span(0) == "0s" && TrackRules.Span(45) == "45s" && TrackRules.Span(59) == "59s" && TrackRules.Span(60) == "1m 0s"
            && TrackRules.Span(750) == "12m 30s" && TrackRules.Span(3599) == "59m 59s" && TrackRules.Span(3600) == "1h 0m" && TrackRules.Span(69120) == "19h 12m"
            && TrackRules.Span(86399) == "23h 59m" && TrackRules.Span(86400) == "1d 0h" && TrackRules.Span(590400) == "6d 20h" && TrackRules.Span(-5) == "0s");
        Check("a wait in words", TrackRules.Wait(72000) == "20 hours" && TrackRules.Wait(590400) == "6 days 20 hours" && TrackRules.Wait(1800) == "30 minutes"
            && TrackRules.Wait(3600) == "1 hour" && TrackRules.Wait(86400) == "1 day" && TrackRules.Wait(90) == "1 minute 30 seconds" && TrackRules.Wait(1) == "1 second"
            && TrackRules.Wait(5400) == "1 hour 30 minutes" && TrackRules.Wait(2592000) == "30 days");
        Check("...at the edges of each unit", TrackRules.Wait(59) == "59 seconds" && TrackRules.Wait(60) == "1 minute" && TrackRules.Wait(3599) == "59 minutes 59 seconds"
            && TrackRules.Wait(86399) == "23 hours 59 minutes" && TrackRules.Wait(0) == "0 seconds");
        Check("how old the list is", TrackRules.Ago(0) == "just now" && TrackRules.Ago(59) == "just now" && TrackRules.Ago(60) == "1 min ago" && TrackRules.Ago(3599) == "59 min ago"
            && TrackRules.Ago(3600) == "1 h ago" && TrackRules.Ago(172799) == "47 h ago" && TrackRules.Ago(172800) == "2 days ago" && TrackRules.Ago(864000) == "10 days ago");
        Check("a day, on the wall clock", TrackRules.Day(T0) == "Nov 30, 2026" && TrackRules.Day(T0 - 1) == "Nov 29, 2026");
        Check("a moment this year, a day in another", TrackRules.Moment(T0 + 68400, T0) == "Nov 30, 7:00 PM" && TrackRules.Moment(T0 - 3600, T0) == "Nov 29, 11:00 PM"
            && TrackRules.Moment(T0 - 86400L * 400, T0) == "Oct 26, 2025" && TrackRules.Moment(T0 + 86400L * 40, T0) == "Jan 9, 2027");
        Check("a time no calendar holds doesn't throw", TrackRules.Day(-5) == "Dec 31, 1969" && TrackRules.Day(long.MaxValue) == "Dec 31, 1969");
        Check("...before 1970 or past the year 9999: taken for no time at all", TrackRules.Day(long.MinValue) == "Dec 31, 1969" && TrackRules.Day(-86400L * 400) == "Dec 31, 1969"
            && TrackRules.Day(253402300800L) == "Dec 31, 1969" && TrackRules.Day(253402300799L - 86400) == "Dec 30, 9999");
        Check("counts with commas", TrackRules.Count(0) == "0" && TrackRules.Count(999) == "999" && TrackRules.Count(1234567) == "1,234,567");
        Check("names squeezed for comparing", TrackRules.Squeeze("Drudge Raveners") == "drudgeraveners" && TrackRules.Squeeze("killtaskdrudgeraveners_0507") == "killtaskdrudgeraveners0507"
            && TrackRules.Squeeze(null) == "" && TrackRules.Squeeze("A'nekshay Sh'ou-jen") == "anekshayshoujen");
    }

    // ============================================================================================
    static void TrackListingTests()
    {
        section = "tracker: a listing";
        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        utcNow = T0;
        int changes = 0;
        e.Changed += delegate { changes++; };
        Check("nothing listed yet", e.Tracker.Flags.Count == 0 && e.Tracker.Listed == 0 && e.TrackRows(0).Count == 0 && e.TrackRows(1).Count == 0 && e.TrackRows(2).Count == 0);
        Check("the line under the lists says how to fill them", e.TrackLine == "No list yet: click Refresh, or type /myquests in chat.", e.TrackLine);
        int now = Run(e, 1000, 100);
        Check("...and still does once the clock runs", e.TrackLine == Engine.TrackNoList);

        // another plugin asked at login (UtilityBelt does): the lines come by without a word from us
        string[] lines = SampleQuests();
        int mark = g.Chat.Count;
        int hidden = Feed(e, lines);
        Check("lines nobody asked this plugin for stay in chat", hidden == 0);
        Check("not the list yet: more may be coming", e.Tracker.Flags.Count == 0 && e.TrackRows(0).Count == 0);
        now = Run(e, now, 100);
        Check("while it comes in, the line counts", e.TrackLine == "Reading the list: 17 quests so far...", e.TrackLine);
        now = Run(e, now, Engine.TrackQuietMs - 300);
        Check("still waiting a second after the last line", e.Tracker.Flags.Count == 0);
        now = Run(e, now, 400);
        Check("quiet for a second and a half: that was the list", e.Tracker.Flags.Count == 17 && e.Tracker.Listed == T0);
        Check("nothing said in chat about a list nobody asked us for", g.Chat.Count == mark, Since(g, mark));
        Check("the window was told", changes > 0);

        Check("Timed: what is waiting, soonest first; then what is ready, by name; then what is done",
            Names(e.TrackRows(0)) == "killtasktormentedshadowswait aerbaxcompletedwait abductedcompleted_0313 stipendtimer_0812 completedcolosseum acolyteherrenskey_pickup goldletterinprogress",
            Names(e.TrackRows(0)));
        Check("KillTask: complete first, then under way by name, then plain counts",
            Names(e.TrackRows(1)) == "tumerokkillcount killtaskdrudgeraveners_0507 killtaskengineer1 colocritterskilled", Names(e.TrackRows(1)));
        Check("Once: by name",
            Names(e.TrackRows(2)) == "accessatlanslaboratory eventdrudgekiller eventgolemkiller killtasksoldiercompleted bellowsstarted explorationmarkersthemes", Names(e.TrackRows(2)));

        TrackRow r = e.TrackRows(0)[0];
        Check("a row: name, status, time left", r.Name == "killtasktormentedshadowswait" && r.Status == "On timer" && r.Detail == "10s" && r.Tone == TrackRules.Plain, r.Name + "|" + r.Status + "|" + r.Detail);
        r = e.TrackRows(0)[1];
        Check("a timer in hours", r.Name == "Wait time to receive rewards for Aerbax Citadel" && r.Status == "On timer" && r.Detail == "19h 0m", r.Name + "|" + r.Detail);
        r = Row(e, "stipendtimer_0812");
        Check("a timer in days", r.Status == "On timer" && r.Detail == "28d 0h", r.Detail);
        r = Row(e, "acolyteherrenskey_pickup");
        Check("a timer that ran out: ready, good news, nothing left to count", r.Name == "Picked up Acolyte Herrens Key" && r.Status == "Ready" && r.Detail == "" && r.Tone == TrackRules.Good);
        r = Row(e, "goldletterinprogress");
        Check("a timed flag at its limit", r.Status == "Done" && r.Detail == "100 of 100" && r.Tone == TrackRules.Plain);
        r = e.TrackRows(1)[0];
        Check("a kill task that is complete", r.Name == "Tumerok Kill Counter" && r.Status == "Complete" && r.Detail == "25 of 25" && r.Tone == TrackRules.Good);
        r = e.TrackRows(1)[1];
        Check("a kill task under way: the count", r.Name == "Drudge Raveners Kill Task" && r.Status == "In progress" && r.Detail == "12 of 50" && r.Tone == TrackRules.Plain);
        r = Row(e, "colocritterskilled");
        Check("a plain kill count", r.Name == "Killed a creature found in a Colo Arena" && r.Status == "Counting" && r.Detail == "37 kills");
        r = e.TrackRows(2)[0];
        Check("a one-time quest: done, and the day", r.Name == "Access granted to the Atlan's Laboratory" && r.Status == "Done" && r.Detail == "Nov 12, 2026");
        r = Row(e, "bellowsstarted");
        Check("a one-time flag not solved yet", r.Name == "Started Bellows" && r.Status == "Not yet" && r.Detail == "");
        Check("the line under the lists: each tab's count, and how old", e.TrackLine == "Timed 7 (4 on timer), KillTask 4, Once 6. Listed just now.", e.TrackLine);

        // a click on a row says all there is, in chat
        mark = g.Chat.Count;
        e.TrackClick(0, 1);
        Check("a click on a timer", Said(g, mark) == "[WP] Wait time to receive rewards for Aerbax Citadel [aerbaxcompletedwait]: on a timer, 19h 0m left (ready Nov 30, 7:00 PM). "
            + "Solved 3 times, last Nov 29, 11:00 PM. Again after 20 hours.\n", Since(g, mark));
        mark = g.Chat.Count;
        e.TrackClick(0, 2);
        Check("a flag that goes by its key, with a description that says nothing", Said(g, mark) == "[WP] abductedcompleted_0313: on a timer, 19h 58m left (ready Nov 30, 7:58 PM). "
            + "Solved once, last Nov 29, 11:58 PM. Again after 20 hours.\n", Since(g, mark));
        mark = g.Chat.Count;
        e.TrackClick(0, 4);
        Check("a click on one with no wait", Said(g, mark) == "[WP] Completed Colosseum [completedcolosseum]: ready. Solved 12 times, last Nov 18, 10:13 AM. No wait between solves.\n", Since(g, mark));
        mark = g.Chat.Count;
        e.TrackClick(0, 6);
        Check("a click on a timed one that is used up", Said(g, mark) == "[WP] Turn in Timer/Counter for Lucky Gold Letters [goldletterinprogress]: done, 100 of 100.\n", Since(g, mark));
        mark = g.Chat.Count;
        e.TrackClick(1, 1);
        Check("a click on a kill task", Said(g, mark) == "[WP] Drudge Raveners Kill Task [killtaskdrudgeraveners_0507]: 12 of 50 killed. Last kill Nov 29, 11:59 PM.\n", Since(g, mark));
        mark = g.Chat.Count;
        e.TrackClick(1, 0);
        Check("a click on a complete one", Said(g, mark) == "[WP] Tumerok Kill Counter [tumerokkillcount]: 25 of 25 killed, complete. Last kill Nov 29, 10:03 PM.\n", Since(g, mark));
        mark = g.Chat.Count;
        e.TrackClick(1, 2);
        Check("a kill task just taken", Said(g, mark) == "[WP] killtaskengineer1: 0 of 1 killed. Started Nov 29, 11:59 PM.\n", Since(g, mark));
        mark = g.Chat.Count;
        e.TrackClick(1, 3);
        Check("a plain count", Said(g, mark) == "[WP] Killed a creature found in a Colo Arena [colocritterskilled]: 37 kills counted. Last kill Nov 28, 11:00 PM.\n", Since(g, mark));
        mark = g.Chat.Count;
        e.TrackClick(2, 0);
        Check("a click on a one-time quest", Said(g, mark) == "[WP] Access granted to the Atlan's Laboratory [accessatlanslaboratory]: done Nov 12, 12:00 PM.\n", Since(g, mark));
        mark = g.Chat.Count;
        e.TrackClick(2, 2);
        Check("one that goes by its key says what the server calls it", Said(g, mark) == "[WP] eventgolemkiller: done Nov 6, 8:26 PM. (\"Player has killed this event boss\")\n", Since(g, mark));
        mark = g.Chat.Count;
        e.TrackClick(2, 4);
        Check("one not done", Said(g, mark) == "[WP] Started Bellows [bellowsstarted]: not done yet.\n", Since(g, mark));
        mark = g.Chat.Count;
        e.TrackClick(2, 5);
        Check("a counter", Said(g, mark) == "[WP] Theme Group of Exploration Markers found. [explorationmarkersthemes]: 23 of 63.\n", Since(g, mark));
        mark = g.Chat.Count;
        e.TrackClick(0, 7); e.TrackClick(1, -1); e.TrackClick(2, 99); e.TrackClick(5, 0); e.TrackClick(-3, 0);
        Check("a click off the end of a list says nothing (a tab that isn't there is taken for the nearest)", g.Chat.Count == mark + 2, Since(g, mark));

        // the next listing replaces this one: flags the server no longer lists are gone
        utcNow = T0 + 600;
        List<TrackRow> before = e.TrackRows(1);
        List<string> fewer = new List<string>(lines);
        fewer.RemoveAt(8);                                                       // the complete kill task was handed in
        fewer[7] = QLine("killtaskdrudgeraveners_0507", 30, T0 + 590, "Drudge Raveners Kill Task", 50, 0);
        Feed(e, fewer.ToArray());
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("a new listing is the whole truth", e.Tracker.Flags.Count == 16 && e.Tracker.Find("tumerokkillcount") == null
            && e.Tracker.Find("killtaskdrudgeraveners_0507").Solves == 30 && e.Tracker.Listed == T0 + 600);
        Check("the lists are new ones", !ReferenceEquals(before, e.TrackRows(1)) && Names(e.TrackRows(1)) == "killtaskdrudgeraveners_0507 killtaskengineer1 colocritterskilled");
        Check("a timer that ran out in the meantime is listed with the ready ones", Names(e.TrackRows(0)).StartsWith("aerbaxcompletedwait abductedcompleted_0313 stipendtimer_0812 completedcolosseum killtasktormentedshadowswait", StringComparison.Ordinal),
            Names(e.TrackRows(0)));

        // a line or two can't be the whole of a long list: an emote made to look like one adds a row, no more
        utcNow = T0 + 700;
        mark = g.Chat.Count;
        hidden = Feed(e, "AnotherPlayer - 5 solves (1764470000)\"Fake\" 1 0");
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("one stray line doesn't replace sixteen", e.Tracker.Flags.Count == 17 && e.Tracker.Find("anotherplayer") != null && e.Tracker.Find("aerbaxcompletedwait") != null
            && e.Tracker.Listed == T0 + 600 && hidden == 0 && g.Chat.Count == mark);
        Feed(e, QLine("killtaskdrudgeraveners_0507", 31, T0 + 690, "Drudge Raveners Kill Task", 50, 0), QLine("aercyno", 1, T0, "Aerlinthe Cynosure", -1, 72000),
             QLine("a1", 1, T0, "A one", 1, 0), QLine("a2", 1, T0, "A two", 1, 0));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("four lines against seventeen: those flags change, the rest stays", e.Tracker.Flags.Count == 20 && e.Tracker.Find("killtaskdrudgeraveners_0507").Solves == 31
            && e.Tracker.Listed == T0 + 600);
        Feed(e, QLine("a9", 1, T0, "A nine", 1, 0));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("one more: twenty-one on the list", e.Tracker.Flags.Count == 21);
        string[] five = { QLine("a1", 1, T0, "A one", 1, 0), QLine("a2", 1, T0, "A two", 1, 0), QLine("a3", 1, T0, "A three", 1, 0), QLine("a4", 1, T0, "A four", 1, 0),
                          QLine("a5", 1, T0, "A five", 1, 0) };
        Feed(e, five);
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("five lines are a listing", e.Tracker.Flags.Count == 5 && e.Tracker.Listed == T0 + 700);
        Feed(e, QLine("a1", 2, T0, "A one", 1, 0), QLine("a2", 2, T0, "A two", 1, 0));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("two lines against five are a listing too (a quarter is the mark)", e.Tracker.Flags.Count == 2);
        Feed(e, QLine("a1", 3, T0, "A one", 1, 0));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("one line against two: the list", e.Tracker.Flags.Count == 1 && e.Tracker.Flags[0].Solves == 3);

        // exactly a quarter: a listing
        e = NewEngine(out g, out d);
        utcNow = T0;
        now = Run(e, 1000, 100);
        List<string> eight = new List<string>();
        for (int i = 0; i < 8; i++) eight.Add(lines[i]);
        Feed(e, eight.ToArray());
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Feed(e, lines[8], lines[9]);
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("two lines against eight are a listing: a quarter is enough", e.Tracker.Flags.Count == 2 && e.Tracker.Find("tumerokkillcount") != null);

        // a listing that stops for a second on its way (a slow line) is still one listing
        e = NewEngine(out g, out d);
        now = Run(e, 1000, 100);
        Feed(e, eight.ToArray());
        now = Run(e, now, 1000);
        Check("a second without a line: still waiting for more", e.Tracker.Flags.Count == 0);
        List<string> nine = new List<string>();
        for (int i = 8; i < 17; i++) nine.Add(lines[i]);
        Feed(e, nine.ToArray());
        now = Run(e, now, 1000);
        Check("...and still", e.Tracker.Flags.Count == 0);
        now = Run(e, now, 800);
        Check("both halves are one list", e.Tracker.Flags.Count == 17);

        // what is used up comes after what is ready, whatever it is called
        e = NewEngine(out g, out d);
        now = Run(e, 1000, 100);
        Feed(e, QLine("zebrarun", 1, T0 - 99999, "Zebra run", -1, 72000), QLine("appleletters", 3, T0 - 99999, "Apple letters", 3, 72000),
             QLine("mangowait", 1, T0 - 10, "Mango wait", -1, 72000));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("waiting, then ready, then used up", Names(e.TrackRows(0)) == "mangowait zebrarun appleletters", Names(e.TrackRows(0)));

        // two listings run together (typed twice in a hurry) are one
        e = NewEngine(out g, out d);
        utcNow = T0;
        now = Run(e, 1000, 100);
        Feed(e, lines);
        now = Run(e, now, 500);
        Feed(e, lines);
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("two listings on each other's heels: every flag once", e.Tracker.Flags.Count == 17 && e.TrackRows(0).Count == 7);

        // the character with no quests at all
        e = NewEngine(out g, out d);
        now = Run(e, 1000, 100);
        Feed(e, lines);
        now = Run(e, now, Engine.TrackQuietMs + 200);
        utcNow = T0 + 50;
        mark = g.Chat.Count;
        Check("the server's line for an empty list isn't hidden", !e.ChatLine("Quest list is empty.\n"));
        Check("an empty list is a list", e.Tracker.Flags.Count == 0 && e.Tracker.Listed == T0 + 50 && e.TrackRows(0).Count == 0 && g.Chat.Count == mark);
        Check("...and the line says so in numbers", e.TrackLine == "Timed 0, KillTask 0, Once 0. Listed just now.", e.TrackLine);
        Check("a player saying it is not the server saying it", !e.ChatLine("AnotherPlayer says, \"Quest list is empty.\"\n") && e.Tracker.Listed == T0 + 50);

        // a server with the command switched off
        e = NewEngine(out g, out d);
        now = Run(e, 1000, 100);
        mark = g.Chat.Count;
        Check("the server's refusal isn't hidden", !e.ChatLine("The command \"myquests\" is not currently enabled on this server.\n"));
        Check("the line under the lists says why they are empty", e.TrackLine == "This server has /myquests turned off: nothing to list." && g.Chat.Count == mark, e.TrackLine);
        // the refusal is the server's: the next character on it is told the same
        e.Tracker.Load(Path.Combine(tmpDir, "nobody_quests.txt"));
        e.TrackerChanged();
        Check("a refusal stands for the next character on that server", e.TrackLine == "This server has /myquests turned off: nothing to list.", e.TrackLine);
        Feed(e, lines);
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("lines that come after all are taken", e.Tracker.Flags.Count == 17 && e.TrackLine.StartsWith("Timed 7", StringComparison.Ordinal));
        e.Command("tracker clear");
        Check("...and with them the refusal is forgotten: an emptied list says how to fill it", e.TrackLine == Engine.TrackNoList, e.TrackLine);
        e.ChatLine("The command \"myquests\" is not currently enabled on this server.\n");
        e.Command("tracker clear");
        Check("clearing the list doesn't make the server any more willing", e.TrackLine == "This server has /myquests turned off: nothing to list.", e.TrackLine);
        e.ChatLine("Quest list is empty.\n");
        e.Command("tracker clear");
        Check("an empty list is an answer too", e.TrackLine == Engine.TrackNoList, e.TrackLine);

        // what chat is full of
        e = NewEngine(out g, out d);
        now = Run(e, 1000, 100);
        string[] chatter =
        {
            "You say, \"hello\"", "AnotherPlayer says, \"aercyno - 1 solves (5)\"x\" -1 72000\"", "[WP] aercyno - 1 solves (5)\"x\" -1 72000",
            "You have killed 12 Drudge Raveners! You must kill 50 to complete your task.", "", "x", null,
            "You cast Incantation of Strength Self on yourself, surpassing Strength Self VII", "YourCharacter is recalling to the lifestone.",
        };
        hidden = 0;
        foreach (string c in chatter) if (e.ChatLine(c)) hidden++;
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("other chat is no listing, and none of it is hidden", e.Tracker.Flags.Count == 0 && e.Tracker.Listed == 0 && hidden == 0 && e.TrackLine == Engine.TrackNoList);
        Check("a line as long as a book is not looked at", !e.ChatLine("aercyno - 1 solves (5)\"" + new string('x', 3000) + "\" -1 72000"));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("...and makes no list", e.Tracker.Listed == 0);
    }

    // ============================================================================================
    static void TrackSearchTests()
    {
        section = "tracker: search";
        FakeGame g; int now;
        Engine e = TrackerEngine(out g, out now);
        int changes = 0;
        e.Changed += delegate { changes++; };
        List<TrackRow> timed = e.TrackRows(0), kill = e.TrackRows(1), once = e.TrackRows(2);

        e.TrackSearch("kill");
        Check("the search text is taken at once", e.TrackFilter == "kill");
        Check("the lists wait for the typing to pause", ReferenceEquals(timed, e.TrackRows(0)) && e.TrackRows(0).Count == 7 && changes == 0);
        now = Run(e, now, Engine.TrackTypeMs - 80);
        Check("...not yet", e.TrackRows(0).Count == 7);
        now = Run(e, now, 240);
        Check("a moment later all three tabs are filtered", Names(e.TrackRows(0)) == "killtasktormentedshadowswait"
            && Names(e.TrackRows(1)) == "tumerokkillcount killtaskdrudgeraveners_0507 killtaskengineer1 colocritterskilled"
            && Names(e.TrackRows(2)) == "eventdrudgekiller eventgolemkiller killtasksoldiercompleted", Names(e.TrackRows(0)) + " / " + Names(e.TrackRows(1)) + " / " + Names(e.TrackRows(2)));
        Check("the lists are new ones, and the window was told", !ReferenceEquals(timed, e.TrackRows(0)) && !ReferenceEquals(kill, e.TrackRows(1)) && !ReferenceEquals(once, e.TrackRows(2)) && changes > 0);
        Check("the line counts the hits on each tab", e.TrackLine == "\"kill\": Timed 1 (1 on timer), KillTask 4, Once 3. Listed just now.", e.TrackLine);

        // typing on: only the last text counts
        e.TrackSearch("kill d");
        now = Run(e, now, 100);
        e.TrackSearch("kill dr");
        now = Run(e, now, 100);
        e.TrackSearch("kill dru");
        now = Run(e, now, 100);
        Check("keys in quick succession: the lists stay as they were", e.TrackRows(1).Count == 4);
        now = Run(e, now, TypePause);
        Check("every word has to be there, in the key or the description", Names(e.TrackRows(0)) == "" && Names(e.TrackRows(1)) == "killtaskdrudgeraveners_0507" && Names(e.TrackRows(2)) == "eventdrudgekiller",
            Names(e.TrackRows(1)) + " / " + Names(e.TrackRows(2)));
        Check("the hits per tab", e.TrackLine == "\"kill dru\": Timed 0, KillTask 1, Once 1. Listed just now.", e.TrackLine);

        e.TrackSearch("AERBAX citadel");
        now = Run(e, now, TypePause);
        Check("capitals don't matter; words from the description", Names(e.TrackRows(0)) == "aerbaxcompletedwait" && e.TrackRows(1).Count == 0 && e.TrackRows(2).Count == 0);
        e.TrackSearch("ready");
        now = Run(e, now, TypePause);
        Check("a status as the search: what is ready", Names(e.TrackRows(0)) == "completedcolosseum acolyteherrenskey_pickup" && e.TrackRows(1).Count == 0 && e.TrackRows(2).Count == 0, Names(e.TrackRows(0)));
        e.TrackSearch("on timer");
        now = Run(e, now, TypePause);
        Check("what is on a timer: those four, and nothing that merely has \"on\" and \"timer\" in it somewhere",
            Names(e.TrackRows(0)) == "killtasktormentedshadowswait aerbaxcompletedwait abductedcompleted_0313 stipendtimer_0812" && e.TrackRows(1).Count == 0 && e.TrackRows(2).Count == 0,
            Names(e.TrackRows(0)) + " / " + Names(e.TrackRows(2)));
        e.TrackSearch("On");
        now = Run(e, now, TypePause);
        Check("the beginning of a status is enough, two letters on; names with those letters come too", e.TrackRows(0).Count >= 4 && Row(e, "aerbaxcompletedwait") != null
            && Row(e, "completedcolosseum") == null && Row(e, "explorationmarkersthemes") != null, Names(e.TrackRows(0)) + " / " + Names(e.TrackRows(2)));
        e.TrackSearch("r");
        now = Run(e, now, TypePause);
        Check("one letter is no status yet: only names with an r", Row(e, "acolyteherrenskey_pickup") != null && Row(e, "completedcolosseum") == null, Names(e.TrackRows(0)));
        e.TrackSearch("re");
        now = Run(e, now, TypePause);
        Check("two letters are: what is ready comes, whatever it is called", Row(e, "acolyteherrenskey_pickup") != null && Row(e, "completedcolosseum") != null, Names(e.TrackRows(0)));
        e.TrackSearch("done");
        now = Run(e, now, TypePause);
        Check("what is done: on the Once tab, and the used-up one on Timed", Names(e.TrackRows(0)) == "goldletterinprogress"
            && Names(e.TrackRows(2)) == "accessatlanslaboratory eventdrudgekiller eventgolemkiller killtasksoldiercompleted" && e.TrackRows(1).Count == 0,
            Names(e.TrackRows(0)) + " / " + Names(e.TrackRows(2)));
        e.TrackSearch("timer");
        now = Run(e, now, TypePause);
        Check("a status is how the text begins: \"timer\" finds names with timer in them, not everything on a timer",
            Names(e.TrackRows(0)) == "killtasktormentedshadowswait abductedcompleted_0313 stipendtimer_0812 goldletterinprogress" && Row(e, "aerbaxcompletedwait") == null,
            Names(e.TrackRows(0)));
        e.TrackSearch("complete");
        now = Run(e, now, TypePause);
        Check("status and names alike: complete kill tasks, completed quests", Names(e.TrackRows(1)) == "tumerokkillcount"
            && Names(e.TrackRows(0)) == "aerbaxcompletedwait abductedcompleted_0313 completedcolosseum" && Names(e.TrackRows(2)) == "killtasksoldiercompleted",
            Names(e.TrackRows(0)) + " / " + Names(e.TrackRows(1)) + " / " + Names(e.TrackRows(2)));
        e.TrackSearch("zzz");
        now = Run(e, now, TypePause);
        Check("nothing found: three empty lists and a line that says so", e.TrackRows(0).Count == 0 && e.TrackRows(1).Count == 0 && e.TrackRows(2).Count == 0
            && e.TrackLine == "\"zzz\": Timed 0, KillTask 0, Once 0. Listed just now.", e.TrackLine);
        List<TrackRow> empty = e.TrackRows(0);
        e.TrackSearch(" zzz ");
        now = Run(e, now, TypePause);
        Check("the same text again (spaces aside) does nothing", ReferenceEquals(empty, e.TrackRows(0)));
        e.TrackSearch("");
        now = Run(e, now, TypePause);
        Check("an empty box shows everything again", e.TrackRows(0).Count == 7 && e.TrackRows(1).Count == 4 && e.TrackRows(2).Count == 6
            && e.TrackLine == "Timed 7 (4 on timer), KillTask 4, Once 6. Listed just now.", e.TrackLine);
        e.TrackSearch(null);
        Check("no text at all is an empty box", e.TrackFilter == "");

        // a new listing keeps the search
        e.TrackSearch("drudge");
        now = Run(e, now, TypePause);
        utcNow = T0 + 120;
        e.TypedMyQuests();
        int said = g.Chat.Count;
        Feed(e, SampleQuests());
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("the chat line counts the whole list, whatever the search box shows", Said(g, said) == "[WP] Tracker: 17 quests. Timed 7 (3 on timer), KillTask 4, Once 6.\n", Said(g, said));
        Check("a new listing is filtered by the same text", Names(e.TrackRows(1)) == "killtaskdrudgeraveners_0507" && Names(e.TrackRows(2)) == "eventdrudgekiller" && e.TrackRows(0).Count == 0
            && e.TrackLine == "\"drudge\": Timed 0, KillTask 1, Once 1. Listed just now.", e.TrackLine);

        // before the clock has ever run (the window is up before login), a search is done on the spot
        FakeDrawer d;
        Engine fresh = NewEngine(out g, out d);
        List<QuestFlag> sample = new List<QuestFlag>();
        foreach (string l in SampleQuests()) sample.Add(Flag(l));
        fresh.Tracker.Set(sample, T0);
        fresh.TrackerChanged();
        Check("a list from the file shows before the clock runs", fresh.TrackRows(0).Count == 7);
        fresh.TrackSearch("kill");
        Check("no clock yet: the search is done on the spot", fresh.TrackFilter == "kill" && fresh.TrackRows(0).Count == 1 && fresh.TrackRows(1).Count == 4 && fresh.TrackRows(2).Count == 3);
    }

    // ============================================================================================
    static void TrackTimerTests()
    {
        section = "tracker: timers";
        FakeGame g; int now;
        Engine e = TrackerEngine(out g, out now);
        List<TrackRow> timed = e.TrackRows(0), kill = e.TrackRows(1), once = e.TrackRows(2);
        TrackRow soon = timed[0], aerbax = timed[1], stipend = timed[3], ready = timed[4];
        int serial = e.TrackSerial, stampSoon = soon.Stamp, stampReady = ready.Stamp, stampStipend = stipend.Stamp;
        Check("ten seconds to go", soon.Flag.Key == "killtasktormentedshadowswait" && soon.Detail == "10s" && soon.Status == "On timer");

        int ticks = 0;
        string lineBefore = e.TrackLine;
        EventHandler onTick = delegate { ticks++; };
        e.Changed += onTick;
        utcNow = T0 + 4;
        now = Run(e, now, 1100);
        e.Changed -= onTick;
        Check("the seconds count down", soon.Detail == "6s" && soon.Status == "On timer", soon.Detail);
        Check("the window is told, though the line under the lists hasn't moved", ticks > 0 && e.TrackLine == lineBefore);
        Check("a row whose words changed is stamped; the serial moved", soon.Stamp > stampSoon && e.TrackSerial > serial && soon.Stamp <= e.TrackSerial);
        Check("a row whose words didn't change keeps its stamp", ready.Stamp == stampReady && ready.Status == "Ready");
        Check("days and hours move with the hour: four seconds under 28 days", stipend.Detail == "27d 23h" && stipend.Stamp > stampStipend, stipend.Detail);
        Check("hours and minutes move with the minute", aerbax.Detail == "18h 59m", aerbax.Detail);
        Check("the lists themselves are the same ones: nothing is re-sorted under the mouse", ReferenceEquals(timed, e.TrackRows(0)) && ReferenceEquals(kill, e.TrackRows(1)) && ReferenceEquals(once, e.TrackRows(2)));

        int changes = 0;
        e.Changed += delegate { changes++; };
        int stamp = soon.Stamp;
        utcNow = T0 + 10;
        now = Run(e, now, 1100);
        Check("the timer runs out: ready, in place, good news", soon.Status == "Ready" && soon.Detail == "" && soon.Tone == TrackRules.Good && ReferenceEquals(e.TrackRows(0)[0], soon));
        Check("...stamped, and the window told", soon.Stamp > stamp && changes > 0);
        Check("one fewer on a timer", e.TrackLine == "Timed 7 (3 on timer), KillTask 4, Once 6. Listed just now.", e.TrackLine);

        changes = 0;
        serial = e.TrackSerial;
        now = Run(e, now, 3000);
        Check("a clock that stands still changes nothing and tells nobody", e.TrackSerial == serial && changes == 0);

        utcNow = T0 + 300;
        now = Run(e, now, 1100);
        Check("the list gets older", e.TrackLine == "Timed 7 (3 on timer), KillTask 4, Once 6. Listed 5 min ago.", e.TrackLine);
        utcNow = T0 + 7300;
        now = Run(e, now, 1100);
        Check("...by the hour", e.TrackLine == "Timed 7 (3 on timer), KillTask 4, Once 6. Listed 2 h ago.", e.TrackLine);
        utcNow = T0 + 86400L * 3;
        now = Run(e, now, 1100);
        Check("three days on: the day-long timers are out, the month-long one runs", aerbax.Status == "Ready" && Row(e, "abductedcompleted_0313").Status == "Ready"
            && stipend.Status == "On timer" && stipend.Detail == "25d 0h" && e.TrackLine == "Timed 7 (1 on timer), KillTask 4, Once 6. Listed 3 days ago.", e.TrackLine);
        Check("kill tasks and one-time quests don't change with the clock", Row(e, "killtaskdrudgeraveners_0507").Detail == "12 of 50" && Row(e, "accessatlanslaboratory").Detail == "Nov 12, 2026");

        // the clock runs without a marker, in portal space, and without a position
        FakeDrawer d;
        e = NewEngine(out g, out d);
        utcNow = T0;
        g.HavePlayer = false;
        now = Run(e, 1000, 100);
        Feed(e, SampleQuests());
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("a listing is taken while the game can't say where you are", e.Tracker.Flags.Count == 17);
        e.PortalEnter();
        utcNow = T0 + 10;
        now = Run(e, now, 1100);
        Check("timers run in portal space", Row(e, "killtasktormentedshadowswait").Status == "Ready");

        // a PC clock that is behind the server's: a solve "in the future" just means the full wait
        e = NewEngine(out g, out d);
        utcNow = T0;
        now = Run(e, 1000, 100);
        Feed(e, QLine("aercyno", 1, T0 + 500, "Aerlinthe Cynosure", -1, 72000), QLine("x1", 1, 0, "One", 1, 0), QLine("x2", 1, 0, "Two", 1, 0),
             QLine("x3", 1, 0, "Three", 1, 0), QLine("x4", 1, 0, "Four", 1, 0));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("a solve stamped after now", Row(e, "aercyno").Detail == "20h 8m", Row(e, "aercyno").Detail);
    }

    // ============================================================================================
    static void TrackRefreshTests()
    {
        section = "tracker: Refresh";
        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        utcNow = T0;
        int now = Run(e, 1000, 100);
        string[] lines = SampleQuests();

        // as it comes Refresh sends (since 1.6.1; 1.6 came with it off)
        Check("sending is on as it comes", e.Settings.TrackSend && new Settings().TrackSend);

        // switched off: a setting like any other, and Refresh then sends nothing
        int mark = g.Chat.Count;
        e.SettingsDirty = false;
        e.Command("tracker send off");
        Check("switching it off is a setting, saved", !e.Settings.TrackSend && e.SettingsDirty
            && Said(g, mark) == "[WP] Refresh sends nothing. Type /myquests yourself and the tracker reads the answer.\n", Since(g, mark));
        Settings back = new Settings();
        back.FromLines(e.Settings.ToLines());
        Check("...and comes back from the settings file", !back.TrackSend && Array.IndexOf(e.Settings.ToLines(), "TrackerRefreshSends=false") >= 0);
        back.Load(Path.Combine(tmpDir, "no such character.ini"));
        Check("the next character doesn't inherit it", back.TrackSend && Array.IndexOf(back.ToLines(), "TrackerRefreshSends=true") >= 0);
        back.FromLines(new string[] { "TrackerRefreshSends=perhaps" });
        Check("a value that makes no sense leaves it on", back.TrackSend);
        back.FromLines(new string[] { "TrackerRefreshSends=off" });
        Check("off is off", !back.TrackSend);
        back.FromLines(new string[] { "TrackerRefreshSends=perhaps" });
        Check("...and a value that makes no sense leaves that as well", !back.TrackSend);
        back.FromLines(new string[] { "TrackerRefreshSends=on" });
        Check("on is on", back.TrackSend);
        // 1.6 wrote "TrackerSend=false" into every settings file, chosen or not: that line no longer counts
        Settings from16 = new Settings();
        from16.FromLines(new string[] { "TrackerSend=false", "Yards=true" });
        Check("1.6's line for it is not read: that \"off\" was nobody's choice", from16.TrackSend && from16.Yards);
        string[] written = from16.ToLines();
        bool oldKey = false;
        foreach (string l in written) if (l.StartsWith("TrackerSend", StringComparison.Ordinal)) oldKey = true;
        Check("...and is not written any more", !oldKey && Array.IndexOf(written, "TrackerRefreshSends=true") >= 0);

        mark = g.Chat.Count;
        e.Command("tracker refresh");
        Check("Refresh with sending off sends nothing", g.Typed.Count == 0);
        Check("...and says how the tracker is filled, and how to switch sending back on", Said(g, mark) == "[WP] Refresh is set to send nothing. Type /myquests in chat and the tracker reads the answer.\n"
            + "[WP] To have Refresh type it for you again, tick \"Refresh sends /myquests\" on the Options tab (or /wp tracker send on).\n", Since(g, mark));
        Check("the line under the lists is unmoved", e.TrackLine == Engine.TrackNoList);
        mark = g.Chat.Count;
        e.Command("tracker send");
        Check("asked how it stands while off", Said(g, mark) == "[WP] Refresh sends nothing: you type /myquests, the tracker reads the answer (/wp tracker send on changes that).\n", Since(g, mark));

        // typed by you: the lines stay in chat, and one line says when the tracker has them
        e.TypedMyQuests();
        mark = g.Chat.Count;
        int hidden = Feed(e, lines);
        Check("typed by you: the answer stays in chat", hidden == 0 && g.Typed.Count == 0);
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("...and one line says the tracker has it", Said(g, mark) == "[WP] Tracker: 17 quests. Timed 7 (4 on timer), KillTask 4, Once 6.\n", Since(g, mark));
        mark = g.Chat.Count;
        Feed(e, lines);
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("a listing after that, not asked for, is taken without a word", g.Chat.Count == mark);

        // switched back on
        mark = g.Chat.Count;
        e.SettingsDirty = false;
        e.Command("tracker send on");
        Check("switching it on is a setting, saved", e.Settings.TrackSend && e.SettingsDirty
            && Said(g, mark) == "[WP] Refresh sends /myquests for you from now on: once per click, and only that. /wp tracker send off stops it.\n", Since(g, mark));
        back = new Settings();
        back.FromLines(new string[] { "TrackerRefreshSends=false" });
        back.FromLines(e.Settings.ToLines());
        Check("...and comes back from the settings file", back.TrackSend && Array.IndexOf(e.Settings.ToLines(), "TrackerRefreshSends=true") >= 0);
        mark = g.Chat.Count;
        e.Command("tracker send");
        Check("asking how it stands", Said(g, mark) == "[WP] Refresh sends /myquests for you (/wp tracker send off stops that).\n", Since(g, mark));

        utcNow = T0 + 900;
        mark = g.Chat.Count;
        e.Command("tracker refresh");
        Check("Refresh with sending on: /myquests, once, and nothing else", g.Typed.Count == 1 && g.Typed[0] == "/myquests" && Engine.MyQuests == "/myquests");
        Check("nothing said yet; the window says it asked", g.Chat.Count == mark && e.TrackLine == "Asked the server for /myquests...", e.TrackLine);
        e.Command("tracker refresh");
        Check("a second click while waiting sends nothing more", g.Typed.Count == 1 && Said(g, mark) == "[WP] Still waiting for the last /myquests.\n", Since(g, mark));
        now = Run(e, now, 300);
        mark = g.Chat.Count;
        hidden = Feed(e, lines);
        Check("the answer to our own question is kept out of chat, every line", hidden == 17);
        e.Command("tracker refresh");
        Check("a click while the answer comes in sends nothing", g.Typed.Count == 1);
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("...and one line says what came (the ten-second timer has run out by now)", Said(g, mark) == "[WP] Still waiting for the last /myquests.\n[WP] Tracker: 17 quests. Timed 7 (3 on timer), KillTask 4, Once 6.\n", Since(g, mark));
        Check("the list is from now", e.Tracker.Listed == T0 + 900);
        mark = g.Chat.Count;
        now = Run(e, now, Engine.TrackAskMs + 1000);
        Check("an answered question is not waited for any longer", g.Chat.Count == mark && e.TrackLine.StartsWith("Timed 7", StringComparison.Ordinal), Said(g, mark));
        hidden = Feed(e, lines);
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("the next listing, not ours, is not hidden", hidden == 0);
        e.Command("tracker Update");
        Check("/wp tracker update is refresh by another name, in any case", g.Typed.Count == 2 && g.Typed[1] == "/myquests");
        hidden = Feed(e, lines);
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("...and its answer is ours too", hidden == 17);

        // a server that takes five seconds over it: still the answer to our question
        e.Command("tracker refresh");
        now = Run(e, now, 5000);
        mark = g.Chat.Count;
        hidden = Feed(e, lines);
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("an answer five seconds late is still ours: hidden, and said", hidden == 17 && g.Typed.Count == 3 && Said(g, mark).StartsWith("[WP] Tracker: 17 quests.", StringComparison.Ordinal), Said(g, mark));

        // again, and the server's two short answers
        e.Command("tracker refresh");
        Check("a click after the answer sends again", g.Typed.Count == 4 && g.Typed[3] == "/myquests");
        mark = g.Chat.Count;
        Check("an empty list answered to us: not hidden", !e.ChatLine("Quest list is empty.\n"));
        Check("...and said", Said(g, mark) == "[WP] Tracker: the server says your quest list is empty.\n" && e.Tracker.Flags.Count == 0, Since(g, mark));
        e.Command("tracker refresh");
        mark = g.Chat.Count;
        Check("the command switched off on the server: not hidden", !e.ChatLine("The command \"myquests\" is not currently enabled on this server.\n") && g.Typed.Count == 5);
        Check("...and said, once", Said(g, mark) == "[WP] This server has /myquests turned off, so the tracker has nothing to read.\n", Since(g, mark));
        Check("the line under the lists keeps the list it has", e.TrackLine == "Timed 0, KillTask 0, Once 0. Listed just now.", e.TrackLine);
        mark = g.Chat.Count;
        e.Command("tracker refresh");
        Check("no waiting after a refusal: the next click asks again", g.Typed.Count == 6);

        // no answer at all
        now = Run(e, now, Engine.TrackAskMs - 500);
        Check("nine seconds without an answer: still asking", e.TrackLine == "Asked the server for /myquests..." && g.Chat.Count == mark, e.TrackLine);
        now = Run(e, now, 700);
        Check("ten seconds: no answer, said once", Said(g, mark) == "[WP] No answer to /myquests. If this server doesn't have the command, the tracker has nothing to read.\n", Since(g, mark));
        now = Run(e, now, 3000);
        Check("...and only once", Said(g, mark).Split('\n').Length == 2);
        mark = g.Chat.Count;
        hidden = Feed(e, lines);
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("an answer that comes too late is the game's to show, and no line is said", hidden == 0 && g.Chat.Count == mark && e.Tracker.Flags.Count == 17);

        // with no list at all, the line says the server never answered (a new engine: Refresh sends, as it comes)
        e = NewEngine(out g, out d);
        now = Run(e, 1000, 100);
        e.Command("tracker refresh");
        now = Run(e, now, Engine.TrackAskMs + 300);
        Check("no list and no answer", e.TrackLine == "No answer to /myquests. Does this server have it?" && g.Typed.Count == 1, e.TrackLine);
        mark = g.Chat.Count;
        e.TypedMyQuests();
        Check("typed by you: the window doesn't claim to have asked", e.TrackLine == Engine.TrackNoList, e.TrackLine);
        now = Run(e, now, Engine.TrackAskMs + 300);
        Check("typed by you and never answered: nothing said in chat, the window's line says it", g.Chat.Count == mark && e.TrackLine == "No answer to /myquests. Does this server have it?", e.TrackLine);
        Check("...and nothing was sent for it", g.Typed.Count == 1);

        // typed by you and refused by the server: the server's own line says it, the plugin adds nothing
        e = NewEngine(out g, out d);
        now = Run(e, 1000, 100);
        e.TypedMyQuests();
        mark = g.Chat.Count;
        e.ChatLine("The command \"myquests\" is not currently enabled on this server.\n");
        now = Run(e, now, Engine.TrackAskMs + 500);
        Check("typed by you, refused by the server: not a word from the plugin, then or later", g.Chat.Count == mark
            && e.TrackLine == "This server has /myquests turned off: nothing to list.", Said(g, mark) + e.TrackLine);

        // the chat line can't be had
        e = NewEngine(out g, out d);
        g.TypeThrows = true;
        now = Run(e, 1000, 100);
        mark = g.Chat.Count;
        e.Command("tracker refresh");
        Check("a send that fails says so, and isn't waited for", Said(g, mark) == "[WP] Couldn't send /myquests (the chat line is busy). Type it yourself and the tracker reads the answer.\n"
            && e.TrackLine == Engine.TrackNoList, Since(g, mark));
        g.TypeThrows = false;
        e.Command("tracker refresh");
        Check("the next click goes through", g.Typed.Count == 1);

        // switched off again
        mark = g.Chat.Count;
        e.Command("tracker SEND OFF");
        Check("switching it off", !e.Settings.TrackSend && Said(g, mark) == "[WP] Refresh sends nothing. Type /myquests yourself and the tracker reads the answer.\n", Since(g, mark));
        mark = g.Chat.Count;
        e.Command("tracker send");
        Check("...and how it stands", Said(g, mark) == "[WP] Refresh sends nothing: you type /myquests, the tracker reads the answer (/wp tracker send on changes that).\n", Since(g, mark));
        e.Command("tracker refresh");
        e.Command("tracker update");
        Check("off: nothing more is sent", g.Typed.Count == 1);

        // nothing else the engine does ever types anything
        FakeGame g2; int n2;
        Engine all = TrackerEngine(out g2, out n2);
        all.Settings.TrackSend = true;
        foreach (string c in new string[] { "tracker", "tracker drudge", "tracker help", "tracker clear", "tracker send", "status", "help", "quest drudge", "track", "clear" })
            all.Command(c);
        all.TrackSearch("kill");
        all.TrackClick(0, 0);
        all.TypedMyQuests();
        n2 = Run(all, n2, 15000);
        all.Logoff();
        Check("no other command, click or search sends anything", g2.Typed.Count == 0);
    }

    // ============================================================================================
    static void TrackKillTests()
    {
        section = "tracker: kill lines";
        FakeGame g; int now;
        Engine e = TrackerEngine(out g, out now);
        List<TrackRow> kill = e.TrackRows(1);
        TrackRow drudge = kill[1];
        int stamp = drudge.Stamp, changes = 0, mark = g.Chat.Count;
        e.Changed += delegate { changes++; };
        utcNow = T0 + 30;
        Check("the game's kill line is the game's to show", !e.ChatLine("You have killed 13 Drudge Raveners! You must kill 50 to complete your task.\n"));
        Check("the count follows the game", drudge.Flag.Solves == 13 && drudge.Detail == "13 of 50" && drudge.Status == "In progress" && drudge.Flag.Last == T0 + 30);
        Check("in place, stamped, the window told, not a word in chat", ReferenceEquals(kill, e.TrackRows(1)) && drudge.Stamp > stamp && changes == 1 && g.Chat.Count == mark);
        changes = 0;
        e.ChatLine("You have killed 13 Drudge Raveners! You must kill 50 to complete your task.");
        Check("the same count again changes nothing", changes == 0);
        e.ChatLine("You have killed 49 Drudge Raveners! You must kill 50 to complete your task.");
        e.ChatLine("You have killed 50 Drudge Raveners! Your task is complete!");
        Check("the last kill: complete", drudge.Flag.Solves == 50 && drudge.Status == "Complete" && drudge.Detail == "50 of 50" && drudge.Tone == TrackRules.Good);

        // which task is meant has to be beyond doubt
        e = TrackerEngine(out g, out now);
        drudge = Row(e, "killtaskdrudgeraveners_0507");
        e.ChatLine("You have killed 13 Drudge Raveners! You must kill 40 to complete your task.");
        Check("another number to kill: another task, not on the list", drudge.Flag.Solves == 12);
        e.ChatLine("You have killed 13 Olthoi Rippers! You must kill 50 to complete your task.");
        Check("another monster", drudge.Flag.Solves == 12);
        e.ChatLine("You have killed 25 Drudge Raveners! Your task is complete!");
        Check("complete at a number that isn't this task's", drudge.Flag.Solves == 12);
        e.ChatLine("AnotherPlayer says, \"You have killed 20 Drudge Raveners! You must kill 50 to complete your task.\"");
        e.ChatLine("You say, \"You have killed 20 Drudge Raveners! You must kill 50 to complete your task.\"");
        Check("said by a player, or by you", drudge.Flag.Solves == 12);
        e.ChatLine("You have killed 1 Tumeroks! You must kill 25 to complete your task.");
        Check("the plural the game makes is matched in the flag's name", Row(e, "tumerokkillcount").Flag.Solves == 1 && Row(e, "tumerokkillcount").Status == "In progress");
        e.ChatLine("You have killed 2 Tumerok! You must kill 25 to complete your task.");
        Check("...and a name that has no s to lose", Row(e, "tumerokkillcount").Flag.Solves == 2);
        e.ChatLine("You have killed 3 Us! You must kill 25 to complete your task.");
        Check("a name too short to go by", Row(e, "tumerokkillcount").Flag.Solves == 2);
        e.ChatLine("You have killed 38 Colo! You must kill -1 to complete your task.");
        Check("a count with no number to reach is left to the next listing", Row(e, "colocritterskilled").Flag.Solves == 37);
        e.ChatLine("You have killed 5 Exploration Markers! You must kill 63 to complete your task.");
        Check("a counter that isn't a kill counter is not moved by a kill line, whatever its name", Row(e, "explorationmarkersthemes").Flag.Solves == 23);
        e.ChatLine("You have killed 1 Shadow Engineers! Your task is complete!");
        Check("the monster has to be in the flag's name or description", Row(e, "killtaskengineer1").Flag.Solves == 0);
        e.ChatLine("You have killed 1 Engineers! Your task is complete!");
        Check("a one-kill task, complete", Row(e, "killtaskengineer1").Flag.Solves == 1 && Row(e, "killtaskengineer1").Status == "Complete");

        // two tasks it could be: neither moves
        e = TrackerEngine(out g, out now);
        List<string> two = new List<string>(SampleQuests());
        two.Add(QLine("drudgeravenerkillcount", 3, T0, "Drudge Ravener Kill Counter", 50, 0));
        Feed(e, two.ToArray());
        now = Run(e, now, Engine.TrackQuietMs + 200);
        e.ChatLine("You have killed 13 Drudge Raveners! You must kill 50 to complete your task.");
        Check("two kill tasks it could be: the next listing will tell", Row(e, "killtaskdrudgeraveners_0507").Flag.Solves == 12 && Row(e, "drudgeravenerkillcount").Flag.Solves == 3);

        // the monster named in the description only
        e = TrackerEngine(out g, out now);
        two = new List<string>(SampleQuests());
        two.Add(QLine("hunt0407", 3, T0, "Olthoi Ripper Kill Task", 30, 0));
        Feed(e, two.ToArray());
        now = Run(e, now, Engine.TrackQuietMs + 200);
        e.ChatLine("You have killed 4 Olthoi Rippers! You must kill 30 to complete your task.");
        Check("the monster's name in the description is enough", Row(e, "hunt0407").Flag.Solves == 4 && Row(e, "hunt0407").Detail == "4 of 30");

        // a search that hides the row: the flag still counts
        e.TrackSearch("zzz");
        now = Run(e, now, TypePause);
        e.ChatLine("You have killed 5 Olthoi Rippers! You must kill 30 to complete your task.");
        Check("a row that isn't shown still counts", e.Tracker.Find("hunt0407").Solves == 5 && e.TrackRows(1).Count == 0);
        e.TrackSearch("");
        now = Run(e, now, TypePause);
        Check("...and shows its count when it is back", Row(e, "hunt0407").Detail == "5 of 30");

        // no list: nothing to do, nothing breaks
        FakeDrawer d;
        e = NewEngine(out g, out d);
        Check("a kill line with no list", !e.ChatLine("You have killed 13 Drudge Raveners! You must kill 50 to complete your task."));

        // a kill task that the quest guide is following counts in both
        e = QuestEngine(out g, out d);
        utcNow = T0;
        now = Run(e, 1000, 100);
        Feed(e, QLine("cavebearkilltask", 1, T0, "Cave Bear Kill Task", 5, 0), QLine("x1", 1, 0, "One", 1, 0));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        e.Command("quest cave bear kill");
        e.Command("quest next");
        e.ChatLine("You have killed 2 Cave Bears! You must kill 5 to complete your task.");
        Check("the guide's kill step and the tracker both count the line", e.Tracker.Find("cavebearkilltask").Solves == 2 && e.QuestStepLine.IndexOf("2 of 5", StringComparison.Ordinal) >= 0,
            e.QuestLine + " | " + e.QuestStepLine);
    }

    // ============================================================================================
    static void TrackFileTests()
    {
        section = "tracker: the file";
        string file = Path.Combine(tmpDir, "YourServer_YourCharacter_quests.txt");
        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        utcNow = T0;
        e.Tracker.Load(file);
        e.TrackerChanged();
        Check("no file: an empty tracker, and no file made", e.Tracker.Flags.Count == 0 && !File.Exists(file) && e.Tracker.Path == file);
        int now = Run(e, 1000, 100);
        Feed(e, SampleQuests());
        Check("nothing written while the listing comes in", !File.Exists(file));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("the listing is written down when it is in", File.Exists(file));
        string[] text = File.ReadAllLines(file);
        Check("the file: two comments, when, and a line per flag", text.Length == 20 && text[0].StartsWith("#", StringComparison.Ordinal) && text[1].StartsWith("#", StringComparison.Ordinal)
            && text[2] == "L\t" + T0, text.Length + " lines");
        Check("a flag's line", text[3] == "Q\taerbaxcompletedwait\t3\t" + (T0 - 3600) + "\t-1\t72000\tPlayers wait time to receive rewards for Aerbax Citadel", text[3]);

        // the next session
        utcNow = T0 + 7200;
        Engine next = NewEngine(out g, out d);
        next.Tracker.Load(file);
        next.TrackerChanged();
        Check("the next login has the list, before the clock has run", next.Tracker.Flags.Count == 17 && next.Tracker.Listed == T0 && next.TrackRows(0).Count == 7
            && next.TrackRows(1).Count == 4 && next.TrackRows(2).Count == 6);
        Check("names, tabs and times are worked out again", Row(next, "aerbaxcompletedwait").Name == "Wait time to receive rewards for Aerbax Citadel"
            && Row(next, "aerbaxcompletedwait").Detail == "17h 0m" && Row(next, "eventgolemkiller").Name == "eventgolemkiller"
            && Row(next, "killtasktormentedshadowswait").Status == "Ready", Row(next, "aerbaxcompletedwait").Detail);
        Check("...and the line says how old it is", next.TrackLine == "Timed 7 (3 on timer), KillTask 4, Once 6. Listed 2 h ago.", next.TrackLine);

        // kill counts that moved are written a little later, or at logoff
        now = Run(next, 1000, 100);
        DateTime stamp = File.GetLastWriteTimeUtc(file);
        string old = File.ReadAllText(file);
        next.ChatLine("You have killed 13 Drudge Raveners! You must kill 50 to complete your task.");
        now = Run(next, now, Engine.TrackSaveMs - 2000);
        Check("a kill doesn't write the file at once", File.ReadAllText(file) == old);
        now = Run(next, now, 2500);
        Check("half a minute later it does", File.ReadAllText(file).IndexOf("Q\tkilltaskdrudgeraveners_0507\t13\t" + (T0 + 7200) + "\t50\t0\tDrudge Raveners Kill Task", StringComparison.Ordinal) > 0);
        old = File.ReadAllText(file);
        File.Delete(file);
        now = Run(next, now, Engine.TrackSaveMs + 2000);
        Check("nothing moved: nothing is written, not even the same again", !File.Exists(file));
        next.ChatLine("You have killed 14 Drudge Raveners! You must kill 50 to complete your task.");
        next.Logoff();
        Check("logoff writes what moved", File.Exists(file) && File.ReadAllText(file).IndexOf("killtaskdrudgeraveners_0507\t14\t", StringComparison.Ordinal) > 0);
        old = File.ReadAllText(file);
        File.Delete(file);
        next.Logoff();
        Check("a second logoff writes nothing", !File.Exists(file));
        File.WriteAllText(file, old);

        // another character: its own file, and nothing of the first
        string other = Path.Combine(tmpDir, "YourServer_YourOtherCharacter_quests.txt");
        next.Tracker.Load(other);
        next.TrackerChanged();
        Check("another character starts empty", next.Tracker.Flags.Count == 0 && next.TrackRows(0).Count == 0 && next.TrackLine == Engine.TrackNoList && next.Tracker.Path == other);
        Feed(next, QLine("aercyno", 1, T0, "Aerlinthe Cynosure", -1, 72000));
        now = Run(next, now, Engine.TrackQuietMs + 200);
        Check("its listing goes to its own file", File.Exists(other) && File.ReadAllText(file) == old && File.ReadAllLines(other).Length == 4);
        // a listing half in when the character changes belongs to nobody
        Feed(next, SampleQuests());
        next.Tracker.Load(file);
        next.TrackerChanged();
        now = Run(next, now, Engine.TrackQuietMs + 200);
        Check("a listing cut off by a relog is dropped", next.Tracker.Flags.Count == 17 && next.Tracker.Find("killtaskdrudgeraveners_0507").Solves == 14 && File.ReadAllText(file) == old);

        // forgetting
        int mark = g.Chat.Count;
        next.Command("tracker clear");
        Check("clear forgets the list, in the file too", next.Tracker.Flags.Count == 0 && next.Tracker.Listed == 0 && next.TrackRows(0).Count == 0 && File.ReadAllLines(file).Length == 3
            && Said(g, mark) == "[WP] Tracker list forgotten. Refresh or /myquests fills it again.\n" && next.TrackLine == Engine.TrackNoList, Since(g, mark));

        // the server's word that there are no quests at all is written down like any listing
        next.Tracker.Load(other);
        next.TrackerChanged();
        Check("a file with one flag in it", next.Tracker.Flags.Count == 1 && File.ReadAllLines(other).Length == 4);
        next.ChatLine("Quest list is empty.\n");
        Check("an empty list goes into the file", File.ReadAllLines(other).Length == 3 && File.ReadAllLines(other)[2] == "L\t" + utcNow);

        // a file somebody has been at
        File.WriteAllLines(file, new string[]
        {
            "# comment", "", "L\t" + T0, "rubbish", "Q\ttoo\tfew", "Q\tshort\t1\t1\t1\t0", "Q\t\t1\t1\t1\t0\tno key", "Q\ttwo words\t1\t1\t1\t0\tx", "Q\tbad\tone\t1\t1\t0\tx", "Q\tbad2\t1\t1\tmany\t0\tx",
            "Q\tGood\t2\t" + (T0 - 5) + "\t-1\t60\tA good one\twith a tab in it", "L\tnot a number", "Q\tgood\t3\t" + (T0 - 5) + "\t-1\t60\tA good one",
        });
        next.Tracker.Load(file);
        next.TrackerChanged();
        Check("broken lines are passed over; the last line for a flag counts", next.Tracker.Flags.Count == 1 && next.Tracker.Flags[0].Key == "good" && next.Tracker.Flags[0].Solves == 3
            && next.Tracker.Flags[0].Message == "A good one", next.Tracker.Flags.Count.ToString());
        Check("a date that can't be read doesn't wipe the one before it", next.Tracker.Listed == T0);
        File.WriteAllText(file, "");
        next.Tracker.Load(file);
        Check("an empty file", next.Tracker.Flags.Count == 0 && next.Tracker.Listed == 0);

        // a description with a tab or a line break in it can't break the file
        Tracker t = new Tracker();
        t.Load(Path.Combine(tmpDir, "tabs_quests.txt"));
        List<QuestFlag> odd = new List<QuestFlag>();
        QuestFlag f = Flag(QLine("odd", 1, 5, "one\ttwo", 1, 0));
        f.Message = "one\ttwo\nthree\rfour";
        odd.Add(f);
        t.Set(odd, 77);
        t.Save();
        Tracker read = new Tracker();
        read.Load(Path.Combine(tmpDir, "tabs_quests.txt"));
        Check("tabs and line breaks in a description are written as spaces", read.Flags.Count == 1 && read.Flags[0].Message == "one two three four" && read.Listed == 77);

        // a folder that isn't there yet is made; a file that can't be written doesn't stop the tracker
        Tracker deep = new Tracker();
        string deepFile = Path.Combine(Path.Combine(tmpDir, "new folder"), "x_quests.txt");
        deep.Load(deepFile);
        deep.Set(odd, 5);
        deep.Save();
        Check("the folder is made with the file", File.Exists(deepFile));
        Tracker none = new Tracker();
        none.Set(odd, 5);
        none.Save();
        Check("no path: nothing to save, nothing breaks", none.Path == null);
        e = NewEngine(out g, out d);
        string blocked = Path.Combine(tmpDir, "blocked");
        File.WriteAllText(blocked, "a file where a folder is wanted");
        e.Tracker.Load(Path.Combine(blocked, "x_quests.txt"));
        e.TrackerChanged();
        now = Run(e, 1000, 100);
        Feed(e, SampleQuests());
        now = Run(e, now, Engine.TrackQuietMs + 200);
        mark = g.Chat.Count;
        e.Command("status");
        Check("a file that can't be written: the list is there all the same, and status names the trouble", e.Tracker.Flags.Count == 17 && e.TrackRows(0).Count == 7
            && SaidIn(g, mark, "tracker file: "), Since(g, mark));
    }

    // ============================================================================================
    static void TrackCommandTests()
    {
        section = "tracker: commands";
        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        utcNow = T0;
        int now = Run(e, 1000, 100);
        int mark = g.Chat.Count;
        e.Command("tracker");
        Check("/wp tracker with no list says how to get one", Said(g, mark) == "[WP] No quest list yet. Click Refresh on the window's Tracker tab, or type /myquests, and the tracker reads the answer.\n", Since(g, mark));
        mark = g.Chat.Count;
        e.Command("tracker drudge");
        Check("a search with no list says the same", Said(g, mark) == "[WP] No quest list yet. Click Refresh on the window's Tracker tab, or type /myquests, and the tracker reads the answer.\n", Since(g, mark));
        e.ChatLine("The command \"myquests\" is not currently enabled on this server.");
        mark = g.Chat.Count;
        e.Command("tracker");
        Check("...or why there is none", Said(g, mark) == "[WP] This server has /myquests turned off, so the tracker has nothing to read.\n", Since(g, mark));
        mark = g.Chat.Count;
        e.Command("status");
        Check("status has a tracker line", SaidIn(g, mark, "[WP] Tracker: the server has /myquests turned off. Refresh sends /myquests.\n"), Since(g, mark));

        e = TrackerEngine(out g, out now);
        utcNow = T0 + 720;
        mark = g.Chat.Count;
        e.Command("tracker");
        Check("/wp tracker: how many, how old, what comes off its timer next", Said(g, mark) == "[WP] Tracker: 17 quests, listed 12 min ago. Timed 7 (3 on timer), KillTask 4, Once 6.\n"
            + "[WP] Next off its timer: Wait time to receive rewards for Aerbax Citadel in 18h 48m. /wp tracker <text> looks one up.\n", Since(g, mark));
        mark = g.Chat.Count;
        e.Command("track");
        Check("/wp track is the same", SaidIn(g, mark, "[WP] Tracker: 17 quests, listed 12 min ago."));
        mark = g.Chat.Count;
        e.Command("tracker drudge");
        Check("/wp tracker <text>: the matches, by name, each in a line", Said(g, mark) == "[WP] 2 quests match \"drudge\":\n"
            + "[WP] Drudge Raveners Kill Task [killtaskdrudgeraveners_0507]: 12 of 50 killed. Last kill Nov 29, 11:59 PM.\n"
            + "[WP] eventdrudgekiller: done Nov 5, 4:40 PM. (\"Player has killed this event boss\")\n", Since(g, mark));
        mark = g.Chat.Count;
        e.Command("tracker event");
        Check("matches come by name, whatever their order on the server's list", Said(g, mark) == "[WP] 2 quests match \"event\":\n"
            + "[WP] eventdrudgekiller: done Nov 5, 4:40 PM. (\"Player has killed this event boss\")\n"
            + "[WP] eventgolemkiller: done Nov 6, 8:26 PM. (\"Player has killed this event boss\")\n", Said(g, mark));
        QuestFlag top = Flag(QLine("splintersgivenulgrim", 9, T0 - 3600, "Number of splinters handed to Ulgrim.", 9, 0));
        top.Name = "Number of splinters handed to Ulgrim.";
        Check("a counter at its top is done, and its line says so", Engine.TrackTell(top, T0) == "Number of splinters handed to Ulgrim. [splintersgivenulgrim]: 9 of 9, done.", Engine.TrackTell(top, T0));
        top.Solves = 8;
        Check("...one short of it is not", Engine.TrackTell(top, T0) == "Number of splinters handed to Ulgrim. [splintersgivenulgrim]: 8 of 9.", Engine.TrackTell(top, T0));
        mark = g.Chat.Count;
        e.Command("tracker stipend");
        Check("one match: just its line", Said(g, mark) == "[WP] Stipend Timer [stipendtimer_0812]: on a timer, 27d 23h left (ready Dec 28, 12:00 AM). Solved 5 times, last Nov 28, 12:00 AM. Again after 30 days.\n", Since(g, mark));
        mark = g.Chat.Count;
        e.Command("tracker zzz");
        Check("no match", Said(g, mark) == "[WP] None of your 17 quests matches \"zzz\".\n", Since(g, mark));
        mark = g.Chat.Count;
        e.Command("tracker e");
        string said = Said(g, mark);
        Check("many matches: the first eight, and it says so", said.StartsWith("[WP] 17 quests match \"e\", the first 8:\n", StringComparison.Ordinal) && said.Split('\n').Length == 10, said);
        Check("the window's own search is left alone by the command", e.TrackFilter == "" && e.TrackRows(0).Count == 7);
        mark = g.Chat.Count;
        e.Command("tracker ready");
        Check("a status works in the command's search too (a third timer has run out by now)", SaidIn(g, mark, "[WP] 3 quests match \"ready\":") && SaidIn(g, mark, "Completed Colosseum")
            && SaidIn(g, mark, "Picked up Acolyte Herrens Key") && SaidIn(g, mark, "[WP] killtasktormentedshadowswait: ready."), Since(g, mark));
        mark = g.Chat.Count;
        e.Command("tracker help");
        Check("help: five lines", Said(g, mark).Split('\n').Length == 6 && SaidIn(g, mark, "/wp tracker refresh | send on|off | clear")
            && SaidIn(g, mark, "Restart for a timer that ran out, Hand in for a kill task whose kills are done.")
            && SaidIn(g, mark, "A kill task that is still being counted has Waypoint: the marker goes to what it has you kill"), Since(g, mark));
        mark = g.Chat.Count;
        e.Command("tracker ?");
        Check("? is help", SaidIn(g, mark, "Refresh on the window's Tracker tab asks the server for it and reads the answer; typing /myquests yourself works too."));
        mark = g.Chat.Count;
        e.Command("help");
        Check("/wp help names the tracker", SaidIn(g, mark, "/wp tracker: your quest timers, kill counts and one-time quests"), Since(g, mark));
        mark = g.Chat.Count;
        e.Command("status");
        Check("status: how many, how old, and whether Refresh sends", SaidIn(g, mark, "[WP] Tracker: 17 quests listed 12 min ago, Timed 7 (3 on timer), KillTask 4, Once 6. Refresh sends /myquests.\n"), Since(g, mark));
        e.Settings.TrackSend = false;
        mark = g.Chat.Count;
        e.Command("status");
        Check("...with sending off", SaidIn(g, mark, "Once 6. Refresh sends nothing.\n"), Since(g, mark));
        e.Settings.TrackSend = true;
        mark = g.Chat.Count;
        e.Command("tracker forget");
        Check("forget is clear", e.Tracker.Flags.Count == 0 && SaidIn(g, mark, "Tracker list forgotten."));
        mark = g.Chat.Count;
        e.Command("status");
        Check("status with no list", SaidIn(g, mark, "[WP] Tracker: no list yet (Refresh, or type /myquests). Refresh sends /myquests.\n"), Since(g, mark));

        // nothing on a timer: the second line is only the hint
        e = NewEngine(out g, out d);
        utcNow = T0;
        now = Run(e, 1000, 100);
        Feed(e, QLine("x1", 1, 0, "One", 1, 0));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        utcNow = T0 + 59;
        mark = g.Chat.Count;
        e.Command("tracker");
        Check("one quest, nothing on a timer", Said(g, mark) == "[WP] Tracker: 1 quest, listed just now. Timed 0, KillTask 0, Once 1.\n[WP] /wp tracker <text> looks one up.\n", Since(g, mark));
        mark = g.Chat.Count;
        e.Command("tracker x1");
        Check("found by its key; a flag with no date has none to show", Said(g, mark) == "[WP] One [x1]: done.\n", Since(g, mark));
        utcNow = T0;
    }

    // ============================================================================================
    // The rows that stand at the head of the quest table: which quest flags belong to which quests.
    const string TieRows = "# mini quests 3 | test stamp\n# second comment\n"
        + "F\tbearkillcount\tk\t3:2\n"
        + "F\tbearwait\tt\t3\n"
        + "F\tbluemember\tn\t8\n"                  // the nowhere man's errand is for members of the blue guild
        + "F\tcubkillcount\tk\t7:3,3:2\n"          // the shrine's only counter, and one of the bear task's three
        + "F\tdiggerdone\tt\t4\n"
        + "F\tfangwait\tt\t1,7\n"                  // the only timer of two quests
        + "F\tguildkillcount\tk\t2:1,8:1\n"        // a counter and a timer two quests share, one for each guild
        + "F\tguildwait\tt\t2,8\n"
        + "F\thoneytimer\tt\t5\n"
        + "F\thunt2killcount\tk\t9:1\n"
        + "F\thuntwait\tt\t9,3\n"                  // the hunts' only timer, and one of the bear task's two
        + "F\tmoonwait\tm\t5\n"                    // a mark of the honey: stamped on some ways to it, holds nothing back
        + "F\torechestopened\ts\t4:1\n"
        + "F\towlmark\tm\t11\n"                    // with it the odd quest goes by two flags, the apple by owlwait alone
        + "F\towlwait\tt\t10,11\n"
        + "F\tredmember\tn\t2\n"
        + "F\tsharedkillcount\tk\t9:1,3:2\n"       // nobody's only counter
        + "F\twillawait\tt\t5,6\n"                // nobody's only timer: the first of the cake's two, the second of the honey's
        + "F\tzestwait\tt\t6\n";

    static void TrackTieTests()
    {
        section = "tracker: flags and their quests";
        QuestTies t = QuestTies.Parse(new StringReader(TieRows + MiniQuestText()));
        Check("the rows at the head of the table are read", t.Rows == 19, t.Rows + " rows");
        Check("...17 flags have a quest; the two that quests only ask for are not counted", t.Flags == 17, t.Flags + " flags");
        Check("a counter two quests count on, in the row's own order", t.Of("sharedkillcount", QuestTies.Kills).Length == 2 && t.Of("sharedkillcount", QuestTies.Kills)[0].Quest == 9
            && t.Of("sharedkillcount", QuestTies.Kills)[0].Step == 1 && t.Of("sharedkillcount", QuestTies.Kills)[1].Quest == 3 && t.Of("sharedkillcount", QuestTies.Kills)[1].Step == 2);
        QuestTie[] kill = t.Of("bearkillcount", QuestTies.Kills);
        Check("a kill counter: its quest, and the number of the kill step", kill.Length == 1 && kill[0].Quest == 3 && kill[0].Step == 2);
        Check("a timer: its quest as a whole", t.Of("bearwait", QuestTies.Timer).Length == 1 && t.Of("bearwait", QuestTies.Timer)[0].Quest == 3 && t.Of("bearwait", QuestTies.Timer)[0].Step == 0);
        Check("a thing's own flag: the quest and the step done there", t.Of("orechestopened", QuestTies.Thing).Length == 1 && t.Of("orechestopened", QuestTies.Thing)[0].Quest == 4
            && t.Of("orechestopened", QuestTies.Thing)[0].Step == 1);
        Check("a timer two quests go by", t.Of("willawait", QuestTies.Timer).Length == 2 && t.Of("willawait", QuestTies.Timer)[0].Quest == 5 && t.Of("willawait", QuestTies.Timer)[1].Quest == 6);
        Check("a role is its own: a timer is no kill counter", t.Of("bearwait", QuestTies.Kills).Length == 0 && t.Of("bearkillcount", QuestTies.Timer).Length == 0
            && t.Of("orechestopened", QuestTies.Timer).Length == 0);
        Check("a flag nobody heard of, and no flag at all", t.Of("nosuchflag", QuestTies.Timer).Length == 0 && t.Of(null, QuestTies.Timer).Length == 0 && t.Of("", QuestTies.Kills).Length == 0);
        Check("a quest's own timers", t.TimersOf(5).Count == 2 && t.TimersOf(5)[0] == "honeytimer" && t.TimersOf(5)[1] == "willawait" && t.TimersOf(3).Count == 2
            && t.TimersOf(3)[0] == "bearwait" && t.TimersOf(3)[1] == "huntwait" && t.TimersOf(6).Count == 2 && t.TimersOf(7).Count == 1 && t.TimersOf(7)[0] == "fangwait",
            string.Join(" ", new List<string>(t.TimersOf(5)).ToArray()));
        Check("...kill counters and things' flags are not among them", t.TimersOf(4).Count == 1 && t.TimersOf(4)[0] == "diggerdone" && t.TimersOf(9).Count == 1
            && t.TimersOf(9)[0] == "huntwait" && t.TimersOf(77).Count == 0);
        Check("a quest's kill counters", t.CountersOf(3).Count == 3 && t.CountersOf(3)[0] == "bearkillcount" && t.CountersOf(3)[1] == "cubkillcount" && t.CountersOf(3)[2] == "sharedkillcount"
            && t.CountersOf(9).Count == 2 && t.CountersOf(9)[0] == "hunt2killcount" && t.CountersOf(9)[1] == "sharedkillcount" && t.CountersOf(7).Count == 1
            && t.CountersOf(7)[0] == "cubkillcount", string.Join(" ", new List<string>(t.CountersOf(3)).ToArray()));
        Check("...timers and things' flags are not among them", t.CountersOf(5).Count == 0 && t.CountersOf(4).Count == 0 && t.CountersOf(77).Count == 0);
        // 1.7.1: marks (stamped on some ways to the reward only) and flags a quest needs you to have
        Check("a mark names its quest as a whole, and is no timer", t.Of("moonwait", QuestTies.Mark).Length == 1 && t.Of("moonwait", QuestTies.Mark)[0].Quest == 5
            && t.Of("moonwait", QuestTies.Mark)[0].Step == 0 && t.Of("moonwait", QuestTies.Timer).Length == 0 && t.Of("honeytimer", QuestTies.Mark).Length == 0);
        Check("a quest's timers don't count its marks", t.TimersOf(5).Count == 2 && !t.TimersOf(5).Contains("moonwait") && t.TimersOf(11).Count == 1 && t.TimersOf(11)[0] == "owlwait");
        Check("a quest's marks are its timers and its marks, in the rows' order", t.MarksOf(5).Count == 3 && t.MarksOf(5)[0] == "honeytimer" && t.MarksOf(5)[1] == "moonwait"
            && t.MarksOf(5)[2] == "willawait" && t.MarksOf(11).Count == 2 && t.MarksOf(11)[0] == "owlmark" && t.MarksOf(11)[1] == "owlwait" && t.MarksOf(10).Count == 1
            && t.MarksOf(3).Count == 2 && t.MarksOf(77).Count == 0, string.Join(" ", new List<string>(t.MarksOf(5)).ToArray()));
        Check("...kill counters, things' flags and needed flags are not among them", t.MarksOf(4).Count == 1 && t.MarksOf(4)[0] == "diggerdone" && t.MarksOf(9).Count == 1
            && t.MarksOf(2).Count == 1 && t.MarksOf(2)[0] == "guildwait");
        Check("a flag a quest needs", t.Of("redmember", QuestTies.Needs).Length == 1 && t.Of("redmember", QuestTies.Needs)[0].Quest == 2 && t.NeedsOf(2).Count == 1
            && t.NeedsOf(2)[0] == "redmember" && t.NeedsOf(8).Count == 1 && t.NeedsOf(8)[0] == "bluemember" && t.NeedsOf(5).Count == 0 && t.NeedsOf(77).Count == 0);
        Check("...is no timer, mark or counter of it", t.TimersOf(2).Count == 1 && t.TimersOf(2)[0] == "guildwait" && t.CountersOf(2).Count == 1 && t.CountersOf(2)[0] == "guildkillcount"
            && t.Of("redmember", QuestTies.Timer).Length == 0 && t.Of("redmember", QuestTies.Mark).Length == 0);
        Check("timers, marks and counters are not needed flags", t.NeedsOf(3).Count == 0 && t.NeedsOf(11).Count == 0 && t.NeedsOf(9).Count == 0);

        // reading stops where the flag rows end: the rest of the table is not looked at
        QuestTies stop = QuestTies.Parse(new StringReader("# head\nF\ta\tt\t1\nO\t1\tBea\nF\tb\tt\t2\n"));
        Check("reading stops at the first row that is no flag row", stop.Rows == 1 && stop.Of("a", QuestTies.Timer).Length == 1 && stop.Of("b", QuestTies.Timer).Length == 0);
        Check("a row that only starts with an F is no flag row", QuestTies.Parse(new StringReader("Fx\ta\tt\t1\nF\tb\tt\t2\n")).Rows == 0
            && QuestTies.Parse(new StringReader("F\n")).Rows == 0);
        Check("comments and empty lines among them are passed over", QuestTies.Parse(new StringReader("# one\n\nF\ta\tt\t1\n# two\n\nF\tb\tt\t2\n")).Rows == 2);
        Check("no rows at all", QuestTies.Parse(new StringReader("")).Rows == 0 && QuestTies.Parse(new StringReader(MiniQuestText())).Rows == 0
            && QuestTies.Parse(new StringReader(MiniQuestText())).Of("bearwait", QuestTies.Timer).Length == 0);
        // rows that can't be read are left out, the rest stays
        QuestTies odd = QuestTies.Parse(new StringReader(
            "F\tshort\tt\n"                                 // no quests
            + "F\t\tt\t1\n"                                 // no name
            + "F\tbadrole\tx\t1\n"
            + "F\tlongrole\ttk\t1\n"
            + "F\tnoquests\tt\t\n"
            + "F\tletters\tt\tone,two\n"
            + "F\tzero\tt\t0\n"
            + "F\tminus\tt\t-4\n"
            + "F\tmixed\tk\t7:2,x:1,8:y,9:0,10:3,7:5,:4,11\n"   // of these, 7:2, 10:3 and 11 can be read
            + "F\tMixedCase\tt\t12\n"
            + "F\ttwice\tt\t1\n"
            + "F\ttwice\tt\t2\n"
            + "F\ttwice\tk\t3:1\n"
            + "F\tbig\tt\t99999999999\n"
            + "F\tgood\tt\t5\n"));
        Check("rows that can't be read are left out", odd.Of("short", QuestTies.Timer).Length == 0 && odd.Of("", QuestTies.Timer).Length == 0 && odd.Of("badrole", 'x').Length == 0
            && odd.Of("longrole", QuestTies.Timer).Length == 0 && odd.Of("noquests", QuestTies.Timer).Length == 0 && odd.Of("letters", QuestTies.Timer).Length == 0
            && odd.Of("zero", QuestTies.Timer).Length == 0 && odd.Of("minus", QuestTies.Timer).Length == 0 && odd.Of("big", QuestTies.Timer).Length == 0);
        QuestTie[] mixed = odd.Of("mixed", QuestTies.Kills);
        Check("...and of a row's quests, the ones that can't; a quest named twice counts once", mixed.Length == 3 && mixed[0].Quest == 7 && mixed[0].Step == 2 && mixed[1].Quest == 10
            && mixed[1].Step == 3 && mixed[2].Quest == 11 && mixed[2].Step == 0, mixed.Length.ToString());
        Check("a flag's name is taken in lower case, the way /myquests prints it", odd.Of("mixedcase", QuestTies.Timer).Length == 1 && odd.Of("MixedCase", QuestTies.Timer).Length == 0);
        Check("the same flag twice in one role: the first row stands; in another role it is another row", odd.Of("twice", QuestTies.Timer).Length == 1
            && odd.Of("twice", QuestTies.Timer)[0].Quest == 1 && odd.Of("twice", QuestTies.Kills).Length == 1 && odd.TimersOf(2).Count == 0
            && odd.CountersOf(3).Count == 1 && odd.CountersOf(3)[0] == "twice" && odd.CountersOf(1).Count == 0 && odd.TimersOf(3).Count == 0);
        Check("what is left is counted: rows, and flags (one with two roles is one flag)", odd.Rows == 5 && odd.Flags == 4 && odd.Of("good", QuestTies.Timer)[0].Quest == 5, odd.Rows + " " + odd.Flags);
        Check("the whole table still reads with those rows at its head", QuestTable.Parse(new StringReader(TieRows + MiniQuestText())).All.Count == MiniQuests().All.Count
            && QuestTable.Parse(new StringReader(TieRows + MiniQuestText())).Stamp == "mini quests 3 | test stamp");
        // gzipped, as it is in the DLL: only the head is unpacked
        MemoryStream packed = new MemoryStream();
        using (System.IO.Compression.GZipStream z = new System.IO.Compression.GZipStream(packed, System.IO.Compression.CompressionMode.Compress, true))
        {
            byte[] raw = Encoding.UTF8.GetBytes(TieRows + MiniQuestText());
            z.Write(raw, 0, raw.Length);
        }
        packed.Position = 0;
        QuestTies fromGz = QuestTies.LoadGzipHead(packed);
        Check("read from the gzipped table", fromGz.Rows == 19 && fromGz.Of("willawait", QuestTies.Timer).Length == 2 && fromGz.NeedsOf(8).Count == 1);
    }

    /// <summary>The mini world's quests, the rows above, and a tracker list made of these lines.</summary>
    static Engine ButtonEngine(out FakeGame g, out int now, params string[] lines)
    {
        FakeDrawer d;
        Engine e = QuestEngine(out g, out d);
        e.SetQuestTies(QuestTies.Parse(new StringReader(TieRows)));
        utcNow = T0;
        now = Run(e, 1000, 100);
        if (lines.Length > 0)
        {
            Feed(e, lines);
            now = Run(e, now, Engine.TrackQuietMs + 200);
        }
        return e;
    }

    static void TrackButtonTests()
    {
        section = "tracker: the row's button";
        FakeGame g; int now;
        string bearWait = QLine("bearwait", 2, T0 - 71990, "Bear task wait", -1, 72000),          // ten seconds to go
               honey = QLine("honeytimer", 4, T0 - 700, "Honey timer", -1, 600),                   // ran out
               acorn = QLine("pickedupacorn", 1, T0 - 99999, "Picked up an acorn", -1, 72000);     // ran out, and no quest to it
        string loose = QLine("looseflag", 1, T0 - 5, "Something done once", 1, 0),
               another = QLine("another", 1, T0 - 5, "Another thing done once", 1, 0);
        Engine e = ButtonEngine(out g, out now, bearWait, honey, acorn, loose, another);
        Check("a timer that ran out, with a quest on record: Restart", Row(e, "honeytimer").Status == "Ready" && Row(e, "honeytimer").Action == "Restart" && Engine.TrackRestart == "Restart");
        Check("a timer still running: no button", Row(e, "bearwait").Status == "On timer" && Row(e, "bearwait").Action == "");
        Check("a timer that ran out with no quest on record: no button", Row(e, "pickedupacorn").Status == "Ready" && Row(e, "pickedupacorn").Action == "");
        Check("the Once tab has none", Row(e, "looseflag").Action == "");

        // the timer runs out: the button comes with "Ready", in the same row
        List<TrackRow> timed = e.TrackRows(0);
        int stampBefore = Row(e, "bearwait").Stamp, heard = 0;
        EventHandler onChange = delegate { heard++; };
        e.Changed += onChange;
        utcNow = T0 + 11;
        now = Run(e, now, 1100);
        e.Changed -= onChange;
        Check("when the timer runs out the button is there", Row(e, "bearwait").Status == "Ready" && Row(e, "bearwait").Action == "Restart");
        Check("...in the same row of the same list, and the window is told", ReferenceEquals(timed, e.TrackRows(0)) && Row(e, "bearwait").Stamp > stampBefore && heard > 0);

        // a click on the button starts the quest; a click anywhere else on the row says what the row is
        int mark = g.Chat.Count;
        int bearRow = e.TrackRows(0).IndexOf(Row(e, "bearwait"));
        e.TrackClick(0, bearRow, 0);
        Check("a click on the name: the row's line in chat, and no quest", g.Chat.Count == mark + 1 && g.Chat[mark].StartsWith("[WP] Bear task wait [bearwait]: ready.", StringComparison.Ordinal)
            && e.Quest == null, Since(g, mark));
        mark = g.Chat.Count;
        e.TrackClick(0, bearRow, 1);
        e.TrackClick(0, bearRow, 2);
        Check("...the same on the status and the time", g.Chat.Count == mark + 2 && e.Quest == null);
        mark = g.Chat.Count;
        e.TrackClick(0, bearRow, Engine.TrackGoColumn);
        Check("a click on Restart starts the quest whose timer it is", e.Quest != null && e.Quest.Name == "Cave Bear kill task (Bea)" && e.QuestStepIndex == 0 && e.QuestFollowed, Since(g, mark));
        Check("...the way /wp quest does: what it is, its steps, the first step", SaidIn(g, mark, "[WP] Quest: Cave Bear kill task (Bea).") && SaidIn(g, mark, "Again after 20 hours.")
            && SaidIn(g, mark, "[WP] 2. Kill 5 Cave Bear\n") && SaidIn(g, mark, "[WP] Step 1 of 3: Talk to Bea to start."), Since(g, mark));
        Check("...and the marker goes to its first step", e.Target != null && e.Target.Name == "Bea", e.Target == null ? "no target" : e.Target.Name);
        mark = g.Chat.Count;
        int acornRow = e.TrackRows(0).IndexOf(Row(e, "pickedupacorn"));
        e.TrackClick(0, acornRow, Engine.TrackGoColumn);
        Check("a click where a button would be, on a row that has none: the row's line", g.Chat.Count == mark + 1 && g.Chat[mark].StartsWith("[WP] Picked up an acorn [pickedupacorn]: ready.", StringComparison.Ordinal)
            && e.Quest.Name == "Cave Bear kill task (Bea)", Since(g, mark));
        mark = g.Chat.Count;
        e.TrackClick(0, 99, Engine.TrackGoColumn);
        e.TrackClick(0, -1, Engine.TrackGoColumn);
        e.TrackClick(1, 5, Engine.TrackGoColumn);
        Check("a click on no row at all does nothing", g.Chat.Count == mark && e.Quest.Name == "Cave Bear kill task (Bea)");
        int looseRow = e.TrackRows(2).IndexOf(Row(e, "looseflag"));
        e.TrackClick(2, looseRow, Engine.TrackGoColumn);
        Check("the Once tab has no fourth column: a click that says so is a click on the row", g.Chat.Count == mark + 1 && SaidIn(g, mark, "[WP] Something done once [looseflag]: done"));
        e.TrackClick(0, e.TrackRows(0).IndexOf(Row(e, "honeytimer")), Engine.TrackGoColumn);
        Check("another row's button: another quest", e.Quest.Name == "Honey" && e.QuestStepIndex == 0);

        // the task is taken again: the server makes its kill counter, and the next list has it
        Feed(e, bearWait, honey, acorn, loose, another, QLine("bearkillcount", 3, T0 - 60, "Cave Bear Kill Counter", 5, 0));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("a kill task under way: Waypoint (1.8), not Hand in", Row(e, "bearkillcount").Status == "In progress" && Row(e, "bearkillcount").Action == "Waypoint"
            && Engine.TrackWaypoint == "Waypoint");
        Check("...and none on its timer any more: it is ready, but there is nothing to restart", Row(e, "bearwait").Status == "Ready" && Row(e, "bearwait").Action == ""
            && Row(e, "honeytimer").Action == "Restart");
        mark = g.Chat.Count;
        e.TrackClick(0, e.TrackRows(0).IndexOf(Row(e, "bearwait")), Engine.TrackGoColumn);
        Check("a click where its button was says the row", g.Chat.Count == mark + 1 && g.Chat[mark].StartsWith("[WP] Bear task wait [bearwait]: ready.", StringComparison.Ordinal)
            && e.Quest.Name == "Honey", Since(g, mark));

        // a kill task whose kills are done: Hand in, which starts the quest at the step after the killing
        mark = g.Chat.Count;
        heard = 0;
        e.Changed += onChange;
        e.ChatLine("You have killed 4 Cave Bears! You must kill 5 to complete your task.");
        Check("four of five: not Hand in yet", Row(e, "bearkillcount").Detail == "4 of 5" && Row(e, "bearkillcount").Action == "Waypoint");
        e.ChatLine("You have killed 5 Cave Bears! Your task is complete!");
        e.Changed -= onChange;
        Check("the last kill: Complete, and Hand in", Row(e, "bearkillcount").Status == "Complete" && Row(e, "bearkillcount").Action == "Hand in" && Engine.TrackHandIn == "Hand in" && heard >= 2,
            Row(e, "bearkillcount").Status + " " + Row(e, "bearkillcount").Action);
        Check("...and still no Restart on the task's timer: handing in comes first", Row(e, "bearwait").Action == "");
        mark = g.Chat.Count;
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("a click on Hand in: the quest, at the step after its kill step", e.Quest.Name == "Cave Bear kill task (Bea)" && e.QuestStepIndex == 2
            && SaidIn(g, mark, "[WP] Step 3 of 3: Go back to Bea."), Since(g, mark));
        mark = g.Chat.Count;
        e.TrackClick(1, 0, 0);
        Check("a click on the kill task's name: its line", g.Chat.Count == mark + 1 && SaidIn(g, mark, "[WP] Cave Bear Kill Counter [bearkillcount]: 5 of 5 killed, complete."), Since(g, mark));

        // a listing with the task complete has the button from the start; a search keeps it
        e = ButtonEngine(out g, out now, QLine("bearkillcount", 5, T0 - 60, "Cave Bear Kill Counter", 5, 0), honey, acorn);
        Check("complete when listed: Hand in at once", Row(e, "bearkillcount").Action == "Hand in" && Row(e, "honeytimer").Action == "Restart");
        e.TrackSearch("honey");
        now = Run(e, now, TypePause);
        Check("a search keeps the button on the rows it leaves", e.TrackRows(0).Count == 1 && e.TrackRows(0)[0].Action == "Restart" && e.TrackRows(1).Count == 0);
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("...and the click goes to the row that is shown", e.Quest != null && e.Quest.Name == "Honey");

        // a quest with two timers of its own: Restart only when neither is running
        string willaRunning = QLine("willawait", 1, T0 - 100, "Willa's patience", -1, 72000),
               willaDone = QLine("willawait", 1, T0 - 80000, "Willa's patience", -1, 72000);
        e = ButtonEngine(out g, out now, honey, willaRunning);
        Check("the quest's other timer is still running: its own row has no button yet", Row(e, "honeytimer").Status == "Ready" && Row(e, "honeytimer").Action == ""
            && Row(e, "willawait").Action == "");
        int honeyStamp = Row(e, "honeytimer").Stamp;
        utcNow = T0 + 71901;
        now = Run(e, now, 1100);
        Check("when the other timer runs out too, both rows have it", Row(e, "honeytimer").Action == "Restart" && Row(e, "willawait").Action == "Restart");
        Check("...and the row whose words didn't change is marked for the window all the same", Row(e, "honeytimer").Stamp > honeyStamp && Row(e, "honeytimer").Status == "Ready");
        utcNow = T0;
        // or the next listing no longer has the other timer at all
        e = ButtonEngine(out g, out now, honey, willaRunning);
        Check("(blocked again)", Row(e, "honeytimer").Action == "");
        Feed(e, honey, acorn, bearWait, QLine("looseflag", 1, T0 - 5, "Something done once", 1, 0), QLine("another", 1, T0 - 5, "Another thing done once", 1, 0));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("a new listing without that timer: nothing holds the quest back any more", e.Tracker.Find("willawait") == null && Row(e, "honeytimer").Action == "Restart");

        // a quest with a kill counter on the list is under way, whatever the count: any of its counters, and only its own
        e = ButtonEngine(out g, out now, bearWait);
        utcNow = T0 + 11;
        now = Run(e, now, 1100);
        Check("(the bear task's timer alone, run out: Restart)", Row(e, "bearwait").Status == "Ready" && Row(e, "bearwait").Action == "Restart");
        utcNow = T0;
        string bearRanOut = QLine("bearwait", 2, T0 - 80000, "Bear task wait", -1, 72000), huntRanOut = QLine("huntwait", 1, T0 - 80000, "Hunters' rest", -1, 72000);
        e = ButtonEngine(out g, out now, bearRanOut, QLine("bearkillcount", 0, 0, "Cave Bear Kill Counter", 5, 0));
        Check("a counter at nothing yet: the task was handed out, so no Restart", Row(e, "bearwait").Status == "Ready" && Row(e, "bearwait").Action == "");
        e = ButtonEngine(out g, out now, bearRanOut, QLine("bearkillcount", 5, T0 - 60, "Cave Bear Kill Counter", 5, 0));
        Check("a counter that is full: Hand in there, no Restart here", Row(e, "bearwait").Action == "" && Row(e, "bearkillcount").Action == "Hand in");
        e = ButtonEngine(out g, out now, bearRanOut, QLine("sharedkillcount", 1, T0 - 60, "Shared Kill Counter", 2, 0));
        Check("the quest's other counter: no Restart either", Row(e, "bearwait").Action == "");
        e = ButtonEngine(out g, out now, bearRanOut, honey, QLine("tumerokkillcount", 3, T0 - 60, "Tumerok Kill Counter", 50, 0));
        Check("a kill counter that is no quest's on record holds nothing back", Row(e, "bearwait").Action == "Restart" && Row(e, "honeytimer").Action == "Restart");
        // a timer that is all one quest goes by, and one of two another quest goes by: the first is the row's quest.
        // (The table takes several tasks of one NPC together as one more quest; the task itself is on record alone.)
        e = ButtonEngine(out g, out now, huntRanOut);
        Check("a timer two quests name, one of them for its only timer", Row(e, "huntwait").Action == "Restart");
        mark = g.Chat.Count;
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("...a click starts that one, with no list", e.Quest != null && e.Quest.Name == "Two Hunts" && e.QuestStepIndex == 0 && e.QuestResults.Count == 0
            && !SaidIn(g, mark, "quests on record"), Since(g, mark));
        e = ButtonEngine(out g, out now, huntRanOut, QLine("hunt2killcount", 1, T0 - 60, "Second Hunt Kill Counter", 2, 0));
        Check("...and when that one is under way there is no button, though the other could be started", Row(e, "huntwait").Status == "Ready" && Row(e, "huntwait").Action == "");
        mark = g.Chat.Count;
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("...a click there says the row", e.Quest == null && g.Chat.Count == mark + 1 && g.Chat[mark].StartsWith("[WP] Hunters' rest [huntwait]: ready.", StringComparison.Ordinal), Since(g, mark));
        // a timer that is the only one of two quests: both are its quests
        string fangRanOut = QLine("fangwait", 1, T0 - 80000, "Fang collector's rest", -1, 72000);
        e = ButtonEngine(out g, out now, fangRanOut);
        mark = g.Chat.Count;
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("the only timer of two quests: both are listed", e.Quest == null && e.QuestResults.Count == 2 && e.QuestResults[0].Quest.Name == "Bear Fang for Bea"
            && e.QuestResults[1].Quest.Name == "Shrine: Blessing" && g.Chat[mark] == "[WP] 2 quests on record go by Fang collector's rest. Click one, or /wp quest 1:", Since(g, mark));
        e = ButtonEngine(out g, out now, fangRanOut, QLine("cubkillcount", 1, T0 - 60, "Cub Kill Counter", 3, 0));
        Check("one of the two is under way: the button stays, for the other", Row(e, "fangwait").Action == "Restart");
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("...and a click starts that one, with no list", e.Quest != null && e.Quest.Name == "Bear Fang for Bea" && e.QuestStepIndex == 0 && e.QuestResults.Count == 0);

        // a timer two quests go by: both are offered, the way a search lists its hits
        e = ButtonEngine(out g, out now, honey, willaDone);
        mark = g.Chat.Count;
        e.TrackClick(0, e.TrackRows(0).IndexOf(Row(e, "willawait")), Engine.TrackGoColumn);
        Check("a timer two quests go by: neither is started", e.Quest == null && e.QuestResults.Count == 2 && e.QuestResults[0].Quest.Name == "Honey"
            && e.QuestResults[1].Quest.Name == "Honey Cake for Willa", Since(g, mark));
        Check("...both are listed to pick from", g.Chat.Count == mark + 3 && g.Chat[mark] == "[WP] 2 quests on record go by Willa's patience. Click one, or /wp quest 1:"
            && g.Chat[mark + 1].StartsWith("[WP] 1. ", StringComparison.Ordinal) && g.Chat[mark + 1].IndexOf("Honey", StringComparison.Ordinal) > 0
            && g.Chat[mark + 2].StartsWith("[WP] 2. ", StringComparison.Ordinal) && g.Chat[mark + 2].IndexOf("Honey Cake for Willa", StringComparison.Ordinal) > 0, Since(g, mark));
        e.Command("quest 2");
        Check("...and /wp quest 2 picks the second", e.Quest != null && e.Quest.Name == "Honey Cake for Willa" && e.QuestStepIndex == 0);
        // of two quests, one with a timer of its own still running: the other is started straight away
        e = ButtonEngine(out g, out now, willaDone, QLine("honeytimer", 4, T0 - 10, "Honey timer", -1, 600));
        Check("one of the two can't be done yet: the button stays, for the other", Row(e, "willawait").Action == "Restart" && Row(e, "honeytimer").Action == "");
        e.TrackClick(0, e.TrackRows(0).IndexOf(Row(e, "willawait")), Engine.TrackGoColumn);
        Check("...and a click starts that one, with no list", e.Quest != null && e.Quest.Name == "Honey Cake for Willa" && e.QuestResults.Count == 0);

        // a thing's own flag (a chest you can open again): its quest, unless the quest is done for good
        string chest = QLine("orechestopened", 1, T0 - 99999, "Opened the ore chest", -1, 72000);
        e = ButtonEngine(out g, out now, chest);
        Check("a chest that can be opened again: Restart for the quest it is a step of", Row(e, "orechestopened").Action == "Restart");
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("...which starts at its first step", e.Quest != null && e.Quest.Name == "Digger: Miner's Pick" && e.QuestStepIndex == 0);
        e = ButtonEngine(out g, out now, chest, QLine("diggerdone", 1, T0 - 5000, "Got the pick from Digger", 1, 0));
        Check("the quest itself is done for good: no button on the chest's row", Row(e, "diggerdone").Status == "Done" && Row(e, "orechestopened").Status == "Ready"
            && Row(e, "orechestopened").Action == "");
        e = ButtonEngine(out g, out now, chest, QLine("diggerdone", 0, 0, "Got the pick from Digger", 1, 0));
        Check("...not done yet: the button is there", Row(e, "diggerdone").Status == "Not yet" && Row(e, "orechestopened").Action == "Restart");
        e = ButtonEngine(out g, out now, chest, QLine("diggerdone", 3, T0 - 5000, "Got the pick from Digger", 3, 72000));
        Check("a timer used up counts as done", Row(e, "diggerdone").Status == "Done" && Row(e, "orechestopened").Action == "");

        // a kill counter two quests count on: both offered, each to be started after its own kill step
        e = ButtonEngine(out g, out now, QLine("sharedkillcount", 2, T0 - 60, "Shared Kill Counter", 2, 0));
        Check("a counter two quests count on: Hand in", Row(e, "sharedkillcount").Action == "Hand in");
        mark = g.Chat.Count;
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("...lists both", e.Quest == null && e.QuestResults.Count == 2 && g.Chat[mark] == "[WP] 2 quests on record count kills on Shared Kill Counter. Click one, or /wp quest 1:", Since(g, mark));
        e.Command("quest 1");
        Check("the first, by number: after its first step", e.Quest.Name == "Two Hunts" && e.QuestStepIndex == 1);
        e.StartQuestResult(1);
        Check("the second, from the window's list: after its second", e.Quest.Name == "Cave Bear kill task (Bea)" && e.QuestStepIndex == 2);
        e.Click("Q9");
        Check("the first again, by its link in chat", e.Quest.Name == "Two Hunts" && e.QuestStepIndex == 1);
        e.Click("Q3");
        Check("...and the second by its link: each at its own step", e.Quest.Name == "Cave Bear kill task (Bea)" && e.QuestStepIndex == 2);
        e.Click("Q5");
        Check("a link to a quest that is not on the list starts it at its beginning", e.Quest.Name == "Honey" && e.QuestStepIndex == 0);
        e.Command("quest honey cake");
        Check("a quest found by a search starts at its beginning, as ever", e.Quest.Name == "Honey Cake for Willa" && e.QuestStepIndex == 0);
        e.Click("Q3");
        Check("...and so does a link to a quest once the list is another", e.Quest.Name == "Cave Bear kill task (Bea)" && e.QuestStepIndex == 0);

        // a counter that is all one quest counts on, and one of three another quest counts on: the first is the row's quest
        e = ButtonEngine(out g, out now, QLine("cubkillcount", 3, T0 - 60, "Cub Kill Counter", 3, 0));
        Check("a counter two quests name, one of them for its only counter: Hand in", Row(e, "cubkillcount").Status == "Complete" && Row(e, "cubkillcount").Action == "Hand in");
        mark = g.Chat.Count;
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("...a click starts that one after its kill step, with no list", e.Quest != null && e.Quest.Name == "Shrine: Blessing" && e.QuestStepIndex == 3 && e.QuestResults.Count == 0
            && !SaidIn(g, mark, "quests on record"), Since(g, mark));
        e = ButtonEngine(out g, out now, QLine("hunt2killcount", 2, T0 - 60, "Second Hunt Kill Counter", 2, 0));
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("a counter one quest counts on, among others of its own: that quest", e.Quest != null && e.Quest.Name == "Two Hunts" && e.QuestStepIndex == 1);

        // 1.7.1. A mark: some ways to the quest's reward stamp it and others don't. Its wait holds nothing back,
        // and when it is over the quest is still the one its row means.
        string moonRunning = QLine("moonwait", 1, T0 - 100, "Moon month", -1, 72000), moonRanOut = QLine("moonwait", 1, T0 - 80000, "Moon month", -1, 72000);
        e = ButtonEngine(out g, out now, honey, moonRunning);
        Check("a mark that still runs holds its quest's timer row back from nothing", Row(e, "moonwait").Status == "On timer" && Row(e, "moonwait").Action == ""
            && Row(e, "honeytimer").Action == "Restart");
        e = ButtonEngine(out g, out now, moonRanOut);
        Check("a mark that ran out: Restart for its quest", Row(e, "moonwait").Status == "Ready" && Row(e, "moonwait").Action == "Restart");
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("...which a click starts", e.Quest != null && e.Quest.Name == "Honey" && e.QuestStepIndex == 0);
        e = ButtonEngine(out g, out now, moonRanOut, QLine("honeytimer", 4, T0 - 10, "Honey timer", -1, 600));
        Check("...unless one of the quest's timers still runs", Row(e, "moonwait").Status == "Ready" && Row(e, "moonwait").Action == "" && Row(e, "honeytimer").Status == "On timer");
        // a timer two quests name, one of which goes by a mark as well: the other is the row's quest
        e = ButtonEngine(out g, out now, QLine("owlwait", 1, T0 - 80000, "Owl's hour", -1, 72000));
        mark = g.Chat.Count;
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("a quest that goes by a mark besides the timer is no quest of the timer's own", e.Quest != null && e.Quest.Name == "Golden Apple" && e.QuestResults.Count == 0
            && !SaidIn(g, mark, "quests on record"), Since(g, mark));

        // A flag a quest needs: the same errand for each of two guilds on one timer. With one guild's member flag
        // on the list, that guild's quest is the row's quest.
        string guildRanOut = QLine("guildwait", 1, T0 - 80000, "Guild errand wait", -1, 72000), red = QLine("redmember", 1, T0 - 5000, "Player is a member of the Red Guild", 1, 0),
               blue = QLine("bluemember", 1, T0 - 5000, "Player is a member of the Blue Guild", 1, 0);
        e = ButtonEngine(out g, out now, guildRanOut, red);
        Check("a timer two guilds' quests share, on a red member's list: Restart", Row(e, "guildwait").Action == "Restart" && Row(e, "redmember").Status == "Done");
        mark = g.Chat.Count;
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("...starts the red guild's quest, with no list", e.Quest != null && e.Quest.Name == "Bear Fang for Willa" && e.QuestResults.Count == 0 && !SaidIn(g, mark, "quests on record"),
            Since(g, mark));
        e = ButtonEngine(out g, out now, guildRanOut, blue);
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("on a blue member's list: the blue guild's", e.Quest != null && e.Quest.Name == "Nowhere Man: 5 xp" && e.QuestResults.Count == 0);
        e = ButtonEngine(out g, out now, guildRanOut);
        mark = g.Chat.Count;
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("with neither flag on the list there is no telling: both are offered", e.Quest == null && e.QuestResults.Count == 2 && e.QuestResults[0].Quest.Name == "Bear Fang for Willa"
            && e.QuestResults[1].Quest.Name == "Nowhere Man: 5 xp" && g.Chat[mark] == "[WP] 2 quests on record go by Guild errand wait. Click one, or /wp quest 1:", Since(g, mark));
        e = ButtonEngine(out g, out now, guildRanOut, QLine("redmember", 0, 0, "Player is a member of the Red Guild", 1, 0));
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("a member flag that is there with nothing solved is no membership", Row(e, "redmember").Status == "Not yet" && e.Quest == null && e.QuestResults.Count == 2);
        e = ButtonEngine(out g, out now, guildRanOut, red, blue);
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("a member of both: both", e.Quest == null && e.QuestResults.Count == 2);
        e = ButtonEngine(out g, out now, QLine("guildkillcount", 4, T0 - 60, "Guild Kill Counter", 4, 0), red);
        Check("the guilds' shared kill counter, full, on a red member's list: Hand in", Row(e, "guildkillcount").Action == "Hand in");
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("...for the red guild's quest, after its kill step", e.Quest != null && e.Quest.Name == "Bear Fang for Willa" && e.QuestStepIndex == 1 && e.QuestResults.Count == 0);
        e = ButtonEngine(out g, out now, QLine("guildkillcount", 4, T0 - 60, "Guild Kill Counter", 4, 0));
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("...and for both where the list says nothing of a guild", e.Quest == null && e.QuestResults.Count == 2);

        // a flag that is one quest's timer among others, and the flag of a thing another quest has a step at: both are
        // its quests, even though the second has just one timer (another one)
        e = ButtonEngine(out g, out now, QLine("mixwait", 1, T0 - 99999, "Mixed up", -1, 72000));
        e.SetQuestTies(QuestTies.Parse(new StringReader("F\tmixwait\ts\t4:1\nF\tmixwait\tt\t5\nF\tother\tt\t4\nF\tother2\tt\t5\n")));
        e.TrackerChanged();
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("a timer of one quest and a thing's flag of another: both offered, the timer's quest first", e.Quest == null && e.QuestResults.Count == 2 && e.QuestResults[0].Quest.Name == "Honey"
            && e.QuestResults[1].Quest.Name == "Digger: Miner's Pick");

        // a flag tied to the same quest twice over (as its timer, and as the flag of a thing it has a step at): one quest
        e = ButtonEngine(out g, out now, QLine("doublewait", 1, T0 - 99999, "Twice tied", -1, 72000));
        e.SetQuestTies(QuestTies.Parse(new StringReader("F\tdoublewait\ts\t5:1\nF\tdoublewait\tt\t5\n")));
        e.TrackerChanged();
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("a flag tied to one quest in two ways: the quest is started, not offered twice", e.Quest != null && e.Quest.Name == "Honey" && e.QuestResults.Count == 0);

        // a kill step that is the quest's last: the step after it is still the last
        e = ButtonEngine(out g, out now, QLine("lastkillcount", 2, T0 - 60, "Last Kill Counter", 2, 0));
        e.SetQuestTies(QuestTies.Parse(new StringReader("F\tlastkillcount\tk\t9:2\n")));
        e.TrackerChanged();
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("the kill step is the last one there is: that step", e.Quest != null && e.Quest.Name == "Two Hunts" && e.QuestStepIndex == 1 && e.Quest.Steps.Length == 2);
        e.StartQuest(e.Quest, -3);
        Check("a step before the first is the first", e.QuestStepIndex == 0);
        e.StartQuest(e.Quest, 77);
        Check("a step past the last is the last", e.QuestStepIndex == 1);

        // more quests than a list holds
        StringBuilder many = new StringBuilder("F\tmanywait\tt\t");
        for (int i = 1; i <= 11; i++) many.Append(i == 1 ? "" : ",").Append(i);
        e = ButtonEngine(out g, out now, QLine("manywait", 1, T0 - 99999, "A timer for many", -1, 72000));
        e.SetQuestTies(QuestTies.Parse(new StringReader(many.ToString() + "\n")));
        e.TrackerChanged();
        mark = g.Chat.Count;
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("eleven quests on one timer: the first eight are listed, and it says so", e.QuestResults.Count == 8 && g.Chat.Count == mark + 9
            && g.Chat[mark] == "[WP] 11 quests on record go by A timer for many. Here are the first 8. Click one, or /wp quest 1:", Since(g, mark));

        // quests the flag rows name that the table doesn't have
        e = ButtonEngine(out g, out now, QLine("ghostwait", 1, T0 - 99999, "A timer for nothing", -1, 72000));
        e.SetQuestTies(QuestTies.Parse(new StringReader("F\tghostwait\tt\t98,99\n")));
        e.TrackerChanged();
        mark = g.Chat.Count;
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("a quest the table doesn't have after all: said, and nothing started", e.Quest == null && Said(g, mark) == "[WP] No quest on record for A timer for nothing after all.\n", Since(g, mark));
        e.SetQuestTies(QuestTies.Parse(new StringReader("F\tghostwait\tt\t98,5\n")));
        e.TrackerChanged();
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("...of two, the one it has is started", e.Quest != null && e.Quest.Name == "Honey");

        // no flag rows, or none that load: lists as before, no buttons, and status says why
        FakeDrawer d2;
        e = QuestEngine(out g, out d2);
        utcNow = T0;
        now = Run(e, 1000, 100);
        Feed(e, honey, QLine("bearkillcount", 5, T0 - 60, "Cave Bear Kill Counter", 5, 0));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("no flag rows to go by: no buttons", Row(e, "honeytimer").Status == "Ready" && Row(e, "honeytimer").Action == "" && Row(e, "bearkillcount").Action == "");
        mark = g.Chat.Count;
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("...and a click is a click on the row", g.Chat.Count == mark + 1 && e.Quest == null);
        int loads = 0;
        e.SetQuestTieLoader(delegate { loads++; throw new InvalidDataException("bad gzip"); });
        e.TrackerChanged();
        now = Run(e, now, 3000);
        Check("flag rows that won't load: tried once, no buttons, nothing thrown", loads == 1 && Row(e, "honeytimer").Action == "");
        mark = g.Chat.Count;
        e.Command("status");
        Check("...and status says why there are none", SaidIn(g, mark, "No quest buttons: InvalidDataException: bad gzip."), Since(g, mark));
        e.SetQuestTieLoader(delegate { loads++; return null; });
        e.TrackerChanged();
        mark = g.Chat.Count;
        e.Command("status");
        Check("a loader with nothing to give: the same", Row(e, "honeytimer").Action == "" && SaidIn(g, mark, "No quest buttons: the quest table is not in the DLL."), Since(g, mark));
        e.SetQuestTieLoader(delegate { loads++; return QuestTies.Parse(new StringReader(TieRows)); });
        e.TrackerChanged();
        Check("a loader that works is asked when the lists are made, once", loads == 3 && Row(e, "honeytimer").Action == "Restart" && Row(e, "bearkillcount").Action == "Hand in");
        now = Run(e, now, 3000);
        e.TrackerChanged();
        mark = g.Chat.Count;
        e.Command("status");
        Check("...and status says how many flags have a quest", loads == 3 && SaidIn(g, mark, "17 flags have a quest on record."), Since(g, mark));
        e.SetQuestTieLoader(delegate { loads++; return QuestTies.Parse(new StringReader("F\tsomethingelse\tt\t1\n")); });
        e.TrackerChanged();
        mark = g.Chat.Count;
        e.Command("status");
        Check("another loader: the rows from the one before are gone", loads == 4 && Row(e, "honeytimer").Action == "" && Row(e, "bearkillcount").Action == ""
            && SaidIn(g, mark, "1 flag has a quest on record."), Since(g, mark));

        // the quest table itself won't load when the button is clicked
        e = ButtonEngine(out g, out now, honey);
        e.SetQuestLoader(delegate { throw new InvalidDataException("bad gzip"); });
        mark = g.Chat.Count;
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("the quest table won't load: said, nothing started", e.Quest == null && Said(g, mark) == "[WP] The quest table didn't load (InvalidDataException: bad gzip).\n", Since(g, mark));
    }

    // ============================================================================================
    // 1.8: a Waypoint button on every kill task that is under way, to put the marker on what it has you kill.
    // (Until then a KillTask row had a button only when its kills were done.)
    static void TrackWaypointTests()
    {
        section = "tracker: the Waypoint button";
        FakeGame g; int now;
        string bears = QLine("bearkillcount", 3, T0 - 60, "Cave Bear Kill Counter", 5, 0);
        Engine e = ButtonEngine(out g, out now, bears, QLine("tumerokkillcount", 3, T0 - 60, "Tumerok Kill Counter", 50, 0));
        Check("a kill task under way, with a quest on record: Waypoint", Row(e, "bearkillcount").Status == "In progress" && Row(e, "bearkillcount").Tone == TrackRules.Plain
            && Row(e, "bearkillcount").Action == "Waypoint" && Engine.TrackWaypoint == "Waypoint", Row(e, "bearkillcount").Action);
        Check("one that is no quest's on record: no button", Row(e, "tumerokkillcount").Status == "In progress" && Row(e, "tumerokkillcount").Action == "");
        Check("the word fits the kill list's button column", TextFit.Width(Row(e, "bearkillcount").Action) <= WindowLayout.TrackGo(1) - WindowLayout.Slack);
        int row = e.TrackRows(1).IndexOf(Row(e, "bearkillcount")), other = e.TrackRows(1).IndexOf(Row(e, "tumerokkillcount"));
        int mark = g.Chat.Count;
        e.TrackClick(1, row, 0);
        e.TrackClick(1, row, 2);
        Check("a click on its name or its count still only says the row", g.Chat.Count == mark + 2 && g.Chat[mark].StartsWith("[WP] Cave Bear Kill Counter [bearkillcount]: 3 of 5 killed", StringComparison.Ordinal)
            && e.Quest == null && !e.HasTarget, Since(g, mark));
        mark = g.Chat.Count;
        e.TrackClick(1, other, Engine.TrackGoColumn);
        Check("a click where a button would be, on the task that has none: its line", g.Chat.Count == mark + 1 && SaidIn(g, mark, "[WP] Tumerok Kill Counter [tumerokkillcount]: 3 of 50 killed")
            && e.Quest == null, Since(g, mark));

        // the click: the quest at its kill step, the marker on the monsters, the row's count on it
        mark = g.Chat.Count;
        e.TrackClick(1, row, Engine.TrackGoColumn);
        Check("a click on Waypoint: the task's quest, at its kill step", e.Quest != null && e.Quest.Name == "Cave Bear kill task (Bea)" && e.QuestStepIndex == 1 && e.QuestFollowed, Since(g, mark));
        Check("...the marker is on what it has you kill: the nearest of the bears' two places", e.Target != null && e.Target.Name == "Cave Bear" && At(e.Target.Pos, BearsNear) && !e.Target.HasZ,
            e.Target == null ? "no target" : e.Target.Name + " " + e.Target.Pos.MapText);
        Check("...with the count the row has: on the marker", e.Target.Title == "Kill 5 Cave Bear (3 of 5)", e.Target.Title);
        Check("...in chat, with where it is", SaidIn(g, mark, "[WP] Step 2 of 3: Kill 5 Cave Bear (3 of 5). Around " + BearsNear.MapText) && SaidIn(g, mark, "The nearest of 2 places"), Since(g, mark));
        Check("...and in the window's Quests tab", e.QuestStepLine == "2 of 3: Kill 5 Cave Bear (3 of 5)", e.QuestStepLine);
        Check("...after the quest's own lines, as any start says them", SaidIn(g, mark, "[WP] Quest: Cave Bear kill task (Bea).") && SaidIn(g, mark, "[WP] 2. Kill 5 Cave Bear\n")
            && SaidIn(g, mark, "[WP] 3. Go back to Bea\n"), Since(g, mark));
        Check("...and it is saved as that step", e.Settings.Quest == "Cave Bear kill task (Bea)|1|1", e.Settings.Quest);
        mark = g.Chat.Count;
        e.Command("status");
        Check("status has the count too", SaidIn(g, mark, "step 2 of 3 (Kill 5 Cave Bear (3 of 5))"), Since(g, mark));

        // from there on it is the quest as ever: kills count on the marker and in the row, and the last one
        // turns the row's button into Hand in while the quest goes back to its NPC by itself
        e.ChatLine("You have killed 4 Cave Bears! You must kill 5 to complete your task.");
        Check("the next kill counts on the marker and in the row", e.Target.Title == "Kill 5 Cave Bear (4 of 5)" && Row(e, "bearkillcount").Detail == "4 of 5"
            && Row(e, "bearkillcount").Action == "Waypoint", e.Target.Title + " | " + Row(e, "bearkillcount").Detail);
        int stamp = Row(e, "bearkillcount").Stamp;
        mark = g.Chat.Count;
        e.ChatLine("You have killed 5 Cave Bears! Your task is complete!");
        Check("the last kill: the row says Hand in, marked for the window once", Row(e, "bearkillcount").Status == "Complete" && Row(e, "bearkillcount").Action == "Hand in"
            && Row(e, "bearkillcount").Stamp == stamp + 1, Row(e, "bearkillcount").Action + " " + (Row(e, "bearkillcount").Stamp - stamp));
        Check("...and the quest is on its way back to the NPC already", e.QuestStepIndex == 2 && At(e.Target.Pos, Bea) && SaidIn(g, mark, "[WP] Step 3 of 3: Go back to Bea."), Since(g, mark));

        // the count is carried once, to the step it was asked for
        e = ButtonEngine(out g, out now, bears);
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Quest bearTask = e.Quest;
        Check("(started with its count)", bearTask != null && e.Target.Title == "Kill 5 Cave Bear (3 of 5)");
        e.Command("quest back");
        Check("a step back: the first step, no count", e.QuestStepIndex == 0 && e.Target.Title == "Talk to Bea to start", e.Target.Title);
        e.ChatLine("Bea tells you, \"So, you wish to hunt? Off you go.\"");
        Check("on to the kill step again by the NPC's answer: the count isn't brought back from the click", e.QuestStepIndex == 1 && e.Target.Title == "Kill 5 Cave Bear"
            && e.QuestStepLine == "2 of 3: Kill 5 Cave Bear", e.Target.Title);
        e.StartQuest(bearTask, 0, 3, 5);
        Check("a count handed over for a step that is no kill step is dropped", e.QuestStepIndex == 0 && e.Target.Title == "Talk to Bea to start");
        e.Command("quest next");
        Check("...and doesn't turn up at the kill step after it", e.QuestStepIndex == 1 && e.Target.Title == "Kill 5 Cave Bear", e.Target.Title);
        e.StartQuest(bearTask, 99, 3, 5);
        Check("a step past the end is the last step, and the count meant for another step stays out", e.QuestStepIndex == 2 && e.Target.Title == "Go back to Bea", e.Target.Title);
        e.StartQuest(bearTask, 1, -1, 0);
        Check("no count known: the kill step as /wp quest shows it", e.QuestStepIndex == 1 && e.Target.Title == "Kill 5 Cave Bear" && e.QuestStepLine == "2 of 3: Kill 5 Cave Bear");
        e.StartQuest(bearTask, 1);
        Check("...the same as starting at a step with no count given", e.QuestStepIndex == 1 && e.Target.Title == "Kill 5 Cave Bear");
        e.StartQuest(bearTask, 1, 0, 0);
        Check("none killed yet is a count too, out of the table's number where the list has none", e.Target.Title == "Kill 5 Cave Bear (0 of 5)", e.Target.Title);
        // ...a count is for the kill step it was asked for: not for one the quest was cut back to, and not for one
        // that is reached because the step asked for is passed over
        StringBuilder tb = new StringBuilder("# mini quests 3 | test stamp\n");
        tb.Append("O\t1\tCave Bear\n").Append(Spot(BearsNear, false, 40));
        tb.Append("O\t2\tHoney Jar\n").Append(Spot(HoneyJar, true, 1));
        tb.Append("Q\t1\tLone Hunt\tk\t0\t0\t0\t1 xp\t\n");
        tb.Append("S\tK\t4\t0\t\tKill 4 Cave Bear\t\t1\n");
        tb.Append("Q\t2\tJar and Hunt\tk\t0\t0\t0\t1 xp\t\n");
        tb.Append("S\tP\t1\t502\tHoney Jar\tPick up Honey Jar\t\t2\n");
        tb.Append("S\tK\t4\t0\t\tKill 4 Cave Bear\t\t1\n");
        tb.Append("S\tP\t1\t502\tHoney Jar\tPick up Honey Jar\t\t2\n");
        tb.Append("Q\t3\tLong Hunt\tk\t0\t0\t0\t1 xp\t\n");
        tb.Append("S\tK\t4\t0\t\tKill 4 Cave Bear of the Deep and Dark Eastern Caves\t\t1\n");
        tb.Append("Q\t4\tHunt and Gather\tk\t0\t0\t0\t1 xp\t\n");
        tb.Append("S\tK\t2\t0\t\tKill 2 Cave Bear\t\t1\n");
        tb.Append("S\tP\t1\t502\tHoney Jar\tPick up Honey Jar\t\t2\n");
        tb.Append("S\tP\t1\t509\tHoney Pot\tPick up Honey Pot\t\t2\n");
        QuestTable small = QuestTable.Parse(new StringReader(tb.ToString()));
        e = ButtonEngine(out g, out now);
        e.SetQuests(small);
        Quest lone = small.ById(1), jar = small.ById(2);
        Check("(a quest that is its kill step and nothing else, and one with a step before it that gets an item)", lone != null && lone.Steps.Length == 1 && lone.Steps[0].Kind == 'K'
            && jar != null && jar.Steps.Length == 3 && jar.Steps[0].WantsItem && jar.Steps[1].Kind == 'K');
        e.StartQuest(lone, 5, 3, 4);
        Check("a step past the end, in a quest that ends with its kill step: that step, without the count meant for another", e.QuestStepIndex == 0 && e.Target.Title == "Kill 4 Cave Bear",
            e.Target == null ? "no target" : e.Target.Title);
        e.StartQuest(lone, 0, 3, 4);
        Check("...asked for by its own number, it has the count", e.Target.Title == "Kill 4 Cave Bear (3 of 4)", e.Target.Title);
        g.Pack[502] = 1;
        e.StartQuest(jar, 0, 3, 4);
        Check("a count handed over with a step that is passed over (its item is in the pack) doesn't land on the kill step after it", e.QuestStepIndex == 1
            && e.Target.Title == "Kill 4 Cave Bear", e.QuestStepIndex + " " + (e.Target == null ? "no target" : e.Target.Title));
        e.StartQuest(jar, 1, 2, 9);
        Check("...asked for by its own number, that kill step has its count too", e.QuestStepIndex == 1 && e.Target.Title == "Kill 4 Cave Bear (2 of 9)", e.Target.Title);
        g.Pack.Clear();
        e.StartQuest(small.ById(3), 0, 3, 4);
        Check("a step too long for the marker's line gives way to its count", e.Target.Title == "Kill 4 Cave Bear of the Deep.. (3 of 4)" && e.Target.Title.Length <= 40,
            e.Target.Title + " " + e.Target.Title.Length);
        // a task whose kills are done goes on to the step right after its kill step, also where that is not the
        // quest's last step (every task above ends one step after its killing)
        e.SetQuestTies(QuestTies.Parse(new StringReader("F\tgatherkillcount\tk\t4:1\n")));
        Feed(e, QLine("gatherkillcount", 1, T0 - 60, "Gather Kill Counter", 2, 0));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("(a task with two steps after its killing, under way: Waypoint)", Row(e, "gatherkillcount").Action == "Waypoint" && small.ById(4).Steps.Length == 3);
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("...which starts it at its kill step, the first", e.Quest != null && e.Quest.Name == "Hunt and Gather" && e.QuestStepIndex == 0 && e.Target.Title == "Kill 2 Cave Bear (1 of 2)",
            e.Target == null ? "no target" : e.Target.Title);
        e.ChatLine("You have killed 2 Cave Bears! Your task is complete!");
        Check("the last kill moves the quest one step on", e.QuestStepIndex == 1 && e.Target.Title == "Pick up Honey Jar", e.Target.Title);
        Feed(e, QLine("gatherkillcount", 2, T0 - 30, "Gather Kill Counter", 2, 0));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        e.Command("quest clear");
        Check("(its kills done, on a fresh list: Hand in)", Row(e, "gatherkillcount").Action == "Hand in" && e.Quest == null);
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("Hand in goes to the step right after the killing, not to the quest's last", e.Quest != null && e.Quest.Name == "Hunt and Gather" && e.QuestStepIndex == 1
            && e.Target.Title == "Pick up Honey Jar", e.QuestStepIndex + " " + (e.Target == null ? "no target" : e.Target.Title));

        // whose number: the list's limit where it has one, the table's where it hasn't
        e = ButtonEngine(out g, out now, QLine("bearkillcount", 0, 0, "Cave Bear Kill Counter", 5, 0));
        Check("nothing killed yet: Waypoint all the same", Row(e, "bearkillcount").Detail == "0 of 5" && Row(e, "bearkillcount").Action == "Waypoint");
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("...and the marker says so", e.QuestStepIndex == 1 && e.Target.Title == "Kill 5 Cave Bear (0 of 5)", e.Target.Title);
        e = ButtonEngine(out g, out now, QLine("bearkillcount", 2, T0 - 60, "Cave Bear Kill Counter", 8, 0));
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("the server's limit, where it differs from the table's", e.Target.Title == "Kill 5 Cave Bear (2 of 8)" && Row(e, "bearkillcount").Detail == "2 of 8", e.Target.Title);
        e = ButtonEngine(out g, out now, QLine("bearkillcount", 3, T0 - 60, "Cave Bear Kill Counter", -1, 0));
        Check("a counter with no limit: Counting, and Waypoint", Row(e, "bearkillcount").Flag.Kind == TrackKind.KillTask && Row(e, "bearkillcount").Status == "Counting"
            && Row(e, "bearkillcount").Detail == "3 kills" && Row(e, "bearkillcount").Action == "Waypoint", Row(e, "bearkillcount").Status + " " + Row(e, "bearkillcount").Action);
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("...its count out of the table's number", e.QuestStepIndex == 1 && e.Target.Title == "Kill 5 Cave Bear (3 of 5)", e.Target.Title);

        // Restart knows nothing of counts: a timer's solves are no kills
        e = ButtonEngine(out g, out now, QLine("huntwait", 1, T0 - 80000, "Hunters' rest", -1, 72000));
        e.TrackClick(0, 0, Engine.TrackGoColumn);
        Check("Restart on the timer of a quest that begins with its kill step: no count on it", e.Quest != null && e.Quest.Name == "Two Hunts" && e.QuestStepIndex == 0
            && e.Target.Title == "Hunt 2 Grizzly" && e.QuestStepLine == "1 of 2: Hunt 2 Grizzly", e.Target == null ? "no target" : e.Target.Title);

        // it takes the place of a quest you were on, as Restart does
        e = ButtonEngine(out g, out now, bears);
        e.Command("quest honey cake");
        Check("(another quest is being followed)", e.Quest != null && e.Quest.Name == "Honey Cake for Willa");
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("Waypoint takes the place of the quest you were on", e.Quest.Name == "Cave Bear kill task (Bea)" && e.QuestStepIndex == 1 && e.Target.Name == "Cave Bear");

        // which quest: the counter's own, as for Hand in
        e = ButtonEngine(out g, out now, QLine("cubkillcount", 1, T0 - 60, "Cub Kill Counter", 3, 0));
        Check("a counter two quests name, one of them for its only counter: Waypoint", Row(e, "cubkillcount").Status == "In progress" && Row(e, "cubkillcount").Action == "Waypoint");
        mark = g.Chat.Count;
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("...a click starts that one at the step its counter is tied to, with no list", e.Quest != null && e.Quest.Name == "Shrine: Blessing" && e.QuestStepIndex == 2
            && e.QuestResults.Count == 0 && !SaidIn(g, mark, "quests on record"), Since(g, mark));
        Check("...a kill that the table has no number for gets none on the marker", e.Target.Name == "Elder Bear" && e.Target.Title == "Kill Elder Bear" && At(e.Target.Pos, ElderBear), e.Target.Title);
        e = ButtonEngine(out g, out now, QLine("hunt2killcount", 1, T0 - 60, "Second Hunt Kill Counter", 2, 0));
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("a counter one quest counts on, among others of its own: that quest, at its first step", e.Quest != null && e.Quest.Name == "Two Hunts" && e.QuestStepIndex == 0
            && e.Target.Title == "Hunt 2 Grizzly (1 of 2)", e.Target == null ? "no target" : e.Target.Title);

        // a counter two quests count on: both offered, each to be started at its own kill step with the count
        e = ButtonEngine(out g, out now, QLine("sharedkillcount", 1, T0 - 60, "Shared Kill Counter", 2, 0));
        Check("a counter two quests count on, under way: Waypoint", Row(e, "sharedkillcount").Action == "Waypoint");
        mark = g.Chat.Count;
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("...lists both", e.Quest == null && e.QuestResults.Count == 2 && g.Chat[mark] == "[WP] 2 quests on record count kills on Shared Kill Counter. Click one, or /wp quest 1:"
            && e.QuestResults[0].Quest.Name == "Two Hunts" && e.QuestResults[1].Quest.Name == "Cave Bear kill task (Bea)", Since(g, mark));
        e.Command("quest 1");
        Check("the first, by number: at its kill step, which is its first, with the count", e.Quest.Name == "Two Hunts" && e.QuestStepIndex == 0 && e.Target.Title == "Hunt 2 Grizzly (1 of 2)", e.Target.Title);
        e.StartQuestResult(1);
        Check("the second, from the window's list: at its second step, with the count and the list's limit", e.Quest.Name == "Cave Bear kill task (Bea)" && e.QuestStepIndex == 1
            && e.Target.Title == "Kill 5 Cave Bear (1 of 2)", e.Target.Title);
        e.Click("Q9");
        Check("the first again, by its link in chat", e.Quest.Name == "Two Hunts" && e.QuestStepIndex == 0 && e.Target.Title == "Hunt 2 Grizzly (1 of 2)", e.Target.Title);
        e.Click("Q5");
        Check("a link to a quest that is not on the list starts it at its beginning", e.Quest.Name == "Honey" && e.QuestStepIndex == 0);
        // picked later, the count is the one the tracker has then
        Feed(e, QLine("sharedkillcount", 2, T0 - 30, "Shared Kill Counter", 3, 0));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        e.Command("quest 1");
        Check("picked after the count moved: the count as it is now", e.Quest.Name == "Two Hunts" && e.QuestStepIndex == 0 && e.Target.Title == "Hunt 2 Grizzly (2 of 3)", e.Target.Title);
        Feed(e, QLine("sharedkillcount", 3, T0 - 20, "Shared Kill Counter", 3, 0));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("(the kills are all counted now: the row says Hand in)", Row(e, "sharedkillcount").Action == "Hand in");
        e.Command("quest 1");
        Check("picked after the last kill: the step after the killing", e.Quest.Name == "Two Hunts" && e.QuestStepIndex == 1 && e.Target.Title.StartsWith("Loot Claw", StringComparison.Ordinal), e.Target.Title);
        e.StartQuestResult(1);
        Check("...for the second of the list too", e.Quest.Name == "Cave Bear kill task (Bea)" && e.QuestStepIndex == 2 && e.Target.Title == "Go back to Bea", e.Target.Title);
        Feed(e, QLine("looseflag", 1, T0 - 5, "Something done once", 1, 0), QLine("another", 1, T0 - 5, "Another thing done once", 1, 0),
             QLine("third", 1, T0 - 5, "A third thing", 1, 0), QLine("fourth", 1, T0 - 5, "A fourth thing", 1, 0), QLine("fifth", 1, T0 - 5, "A fifth thing", 1, 0));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("(a new list without the counter)", e.Tracker.Find("sharedkillcount") == null && e.TrackRows(1).Count == 0);
        e.Command("quest 1");
        Check("picked when the counter is off the list: the kill step, with no count to show", e.Quest.Name == "Two Hunts" && e.QuestStepIndex == 0 && e.Target.Title == "Hunt 2 Grizzly", e.Target.Title);

        // a search's own hits know nothing of counters
        e = ButtonEngine(out g, out now, bears);
        e.Command("quest find bear");
        Check("(a search lists the bear task among others)", e.QuestResults.Count > 1 && e.QuestResults.Exists(delegate(QuestHit h) { return h.Quest.Name == "Cave Bear kill task (Bea)" && h.Counter == "" && h.Step == 0; }));
        e.Click("Q3");
        Check("a quest picked from a search starts at its beginning, whatever the tracker counts", e.Quest.Name == "Cave Bear kill task (Bea)" && e.QuestStepIndex == 0);

        // the list for your guild, as for Hand in
        string red = QLine("redmember", 1, T0 - 5000, "Player is a member of the Red Guild", 1, 0);
        e = ButtonEngine(out g, out now, QLine("guildkillcount", 2, T0 - 60, "Guild Kill Counter", 4, 0), red);
        Check("the guilds' shared kill counter, under way, on a red member's list: Waypoint", Row(e, "guildkillcount").Action == "Waypoint");
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("...for the red guild's quest alone", e.Quest != null && e.Quest.Name == "Bear Fang for Willa" && e.QuestStepIndex == 0 && e.QuestResults.Count == 0);
        e = ButtonEngine(out g, out now, QLine("guildkillcount", 2, T0 - 60, "Guild Kill Counter", 4, 0));
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("...and for both where the list says nothing of a guild", e.Quest == null && e.QuestResults.Count == 2);

        // a search keeps the button; no flag rows, no button; no quest table, said
        e = ButtonEngine(out g, out now, bears, QLine("honeytimer", 4, T0 - 700, "Honey timer", -1, 600));
        e.TrackSearch("bear");
        now = Run(e, now, TypePause);
        Check("a search keeps the button on the rows it leaves", e.TrackRows(1).Count == 1 && e.TrackRows(1)[0].Action == "Waypoint" && e.TrackRows(0).Count == 0);
        e.TrackSearch("in progress");
        now = Run(e, now, TypePause);
        Check("...and so does a search by status", e.TrackRows(1).Count == 1 && e.TrackRows(1)[0].Action == "Waypoint");
        FakeDrawer d2;
        e = QuestEngine(out g, out d2);
        utcNow = T0;
        now = Run(e, 1000, 100);
        Feed(e, bears);
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("no flag rows to go by: no Waypoint", Row(e, "bearkillcount").Status == "In progress" && Row(e, "bearkillcount").Action == "");
        e = ButtonEngine(out g, out now, bears);
        e.SetQuestLoader(delegate { throw new InvalidDataException("bad gzip"); });
        mark = g.Chat.Count;
        e.TrackClick(1, 0, Engine.TrackGoColumn);
        Check("the quest table won't load: said, nothing marked", e.Quest == null && !e.HasTarget && Said(g, mark) == "[WP] The quest table didn't load (InvalidDataException: bad gzip).\n", Since(g, mark));
    }

    static void TrackMarkTests()
    {
        section = "tracker: sets of marks";
        // two rows as the Once tab showed them in the game: "960 of 2,09..." and "131,073 of..."
        QuestFlag a = Flag(QLine("50to11brokercontractsa", 960, T0 - 500, "Tracks which quests have been completed for Contract Brokers quest", 2097151, 0)),
                  b = Flag(QLine("50to11brokercontractsb", 131073, T0 - 400, "Tracks which quests have been completed for Contract Brokers quest", 1048575, 0));
        Check("a limit of all ones is a set of marks: how many it has room for", TrackRules.MarkRoom(a) == 21 && TrackRules.MarkRoom(b) == 20);
        Check("...and how many are set", TrackRules.MarksSet(a) == 4 && TrackRules.MarksSet(b) == 2);
        string status, detail; int tone;
        TrackRules.Describe(a, T0, out status, out detail, out tone);
        Check("the row says marks set of marks there are", a.Kind == TrackKind.Once && status == "In progress" && detail == "4 of 21" && tone == TrackRules.Plain, status + " | " + detail);
        TrackRules.Describe(b, T0, out status, out detail, out tone);
        Check("...for the other one too", status == "In progress" && detail == "2 of 20", status + " | " + detail);
        a.Name = a.Key;
        Check("the click line says it in words, with the server's number", Engine.TrackTell(a, T0)
            == "50to11brokercontractsa: 4 of 21 marks set. (The server keeps them as one number: 960.) (\"Tracks which quests have been completed for Contract Brokers quest\")", Engine.TrackTell(a, T0));
        QuestFlag full = Flag(QLine("giftboxesfound", 4095, T0, "Gift Boxes Found Bits", 4095, 0));
        TrackRules.Describe(full, T0, out status, out detail, out tone);
        Check("every mark set: Done", TrackRules.MarkRoom(full) == 12 && status == "Done" && detail == "12 of 12", status + " | " + detail);
        full.Name = "Gift Boxes Found Bits";
        Check("...and its line", Engine.TrackTell(full, T0) == "Gift Boxes Found Bits [giftboxesfound]: 12 of 12 marks set, done. (The server keeps them as one number: 4,095.)", Engine.TrackTell(full, T0));
        QuestFlag none = Flag(QLine("giftboxesfound", 0, T0, "Gift Boxes Found Bits", 4095, 0));
        TrackRules.Describe(none, T0, out status, out detail, out tone);
        Check("none set", status == "In progress" && detail == "0 of 12");
        QuestFlag oneShort = Flag(QLine("giftboxesfound", 4095 - 64, T0, "Gift Boxes Found Bits", 4095, 0));
        TrackRules.Describe(oneShort, T0, out status, out detail, out tone);
        Check("one mark short of all: still in progress", status == "In progress" && detail == "11 of 12", status + " | " + detail);
        oneShort.Name = "Gift Boxes Found Bits";
        Check("...and its line doesn't say done", Engine.TrackTell(oneShort, T0) == "Gift Boxes Found Bits [giftboxesfound]: 11 of 12 marks set. (The server keeps them as one number: 4,031.)",
            Engine.TrackTell(oneShort, T0));
        // all bits but the lowest (one stock flag is like that)
        QuestFlag parts = Flag(QLine("machinistparts", 6, T0, "BitField Stamp for Machinist Gloves quest parts", 2097150, 0));
        TrackRules.Describe(parts, T0, out status, out detail, out tone);
        Check("all ones but the lowest bit is a set too", TrackRules.MarkRoom(parts) == 20 && detail == "2 of 20", detail);
        QuestFlag stray = Flag(QLine("machinistparts", 7, T0, "BitField Stamp for Machinist Gloves quest parts", 2097150, 0));
        Check("a bit set where the flag has no mark doesn't count", TrackRules.MarksSet(stray) == 2);
        // small limits: 7 or 63 can be a count just as well, so the flag has to say that it holds bits
        QuestFlag toys = Flag(QLine("ameliatoysfound", 5, T0, "Toys Found Bitfield", 63, 0)),
                  gems = Flag(QLine("forgetfulnessgems3", 5, T0, "Third Forgetfulness gems received counter", 7, 0)),
                  society = Flag(QLine("societyflag", 2, T0, "Player is flagged for access to one or more societies", 7, 0)),
                  byKey = Flag(QLine("statuebits", 3, T0, "Statues touched", 15, 0));
        TrackRules.Describe(toys, T0, out status, out detail, out tone);
        Check("a small limit of all ones that says \"bit\": a set", TrackRules.MarkRoom(toys) == 6 && detail == "2 of 6", detail);
        TrackRules.Describe(gems, T0, out status, out detail, out tone);
        Check("...one that doesn't: a count, as before", TrackRules.MarkRoom(gems) == 0 && detail == "5 of 7" && TrackRules.MarkRoom(society) == 0, detail);
        Check("...the word in the flag's own name counts too", TrackRules.MarkRoom(byKey) == 4);
        Check("limits that are not all ones are counts", TrackRules.MarkRoom(Flag(QLine("x", 1, T0, "Some bits", 1000, 0))) == 0 && TrackRules.MarkRoom(Flag(QLine("x", 1, T0, "Some bits", 1024, 0))) == 0
            && TrackRules.MarkRoom(Flag(QLine("x", 1, T0, "Some bits", 6, 0))) == 2 && TrackRules.MarkRoom(Flag(QLine("x", 1, T0, "Some bits", 5, 0))) == 0);
        Check("...from 1,023 up no word is needed, below it one is", TrackRules.MarkRoom(Flag(QLine("x", 1, T0, "Markers found", 1023, 0))) == 10
            && TrackRules.MarkRoom(Flag(QLine("x", 1, T0, "Markers found", 511, 0))) == 0 && TrackRules.MarkRoom(Flag(QLine("x", 1, T0, "Markers found", 1022, 0))) == 0
            && TrackRules.MarkRoom(Flag(QLine("x", 1, T0, "Markers found", 2046, 0))) == 10 && TrackRules.MarkRoom(Flag(QLine("x", 1, T0, "Markers found", 2045, 0))) == 0
            && TrackRules.MarkRoom(Flag(QLine("x", 1, T0, "Markers found", 1024, 0))) == 0);
        Check("no limit, one, two: no set", TrackRules.MarkRoom(Flag(QLine("x", 1, T0, "Some bits", -1, 0))) == 0 && TrackRules.MarkRoom(Flag(QLine("x", 1, T0, "Some bits", 1, 0))) == 0
            && TrackRules.MarkRoom(Flag(QLine("x", 1, T0, "Some bits", 2, 0))) == 0 && TrackRules.MarkRoom(Flag(QLine("x", 1, T0, "Some bits", 0, 0))) == 0
            && TrackRules.MarkRoom(Flag(QLine("x", 1, T0, "Some bits", 3, 0))) == 2);
        Check("the largest there is", TrackRules.MarkRoom(Flag(QLine("x", 5, T0, "All of them", 2147483647, 0))) == 31 && TrackRules.MarksSet(Flag(QLine("x", 2147483647, T0, "All of them", 2147483647, 0))) == 31);

        // a count whose limit is as good as none
        QuestFlag huge = Flag(QLine("attributegems3", 3, T0, "Third attribute gems received counter", 9999999, 0));
        TrackRules.Describe(huge, T0, out status, out detail, out tone);
        Check("a limit of millions is no limit: counted, not \"3 of 9,999,999\"", huge.Kind == TrackKind.Once && status == "Counting" && detail == "3 times", status + " | " + detail);
        huge.Name = "Third attribute gems received counter";
        Check("...its line", Engine.TrackTell(huge, T0) == "Third attribute gems received counter [attributegems3]: counted 3 times.", Engine.TrackTell(huge, T0));
        QuestFlag once = Flag(QLine("attributegems3", 1, T0, "Third attribute gems received counter", 1000000, 0));
        TrackRules.Describe(once, T0, out status, out detail, out tone);
        once.Name = once.Key;
        Check("one is \"1 time\", and \"once\" in the line; a million is where no limit starts", detail == "1 time" && Engine.TrackTell(once, T0).StartsWith("attributegems3: counted once.", StringComparison.Ordinal)
            && TrackRules.NoLimitFrom == 1000000, detail);
        QuestFlag under = Flag(QLine("lugianheads", 123456, T0, "Lugian heads handed in", 999999, 0));
        TrackRules.Describe(under, T0, out status, out detail, out tone);
        Check("just under it: a count with its limit", status == "In progress" && detail == "123,456 of 999,999", detail);

        // a timer whose solves are a set of marks (two stock flags are like that) and whose every mark is set
        QuestFlag roost = Flag(QLine("roostbottleprogress_0904", 31, T0 - 10, "Bitfield based progress following the Assassin's Roost Bottle Line", 31, 518400));
        TrackRules.Describe(roost, T0, out status, out detail, out tone);
        Check("a timed set with every mark set: Done, in marks", roost.Kind == TrackKind.Timed && status == "Done" && detail == "5 of 5", status + " | " + detail);
        // in the lists and in a search
        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        utcNow = T0;
        int now = Run(e, 1000, 100);
        Feed(e, QLine("50to11brokercontractsa", 960, T0 - 500, "Tracks which quests have been completed for Contract Brokers quest", 2097151, 0),
                QLine("50to11brokercontractsb", 131073, T0 - 400, "Tracks which quests have been completed for Contract Brokers quest", 1048575, 0),
                QLine("contractquestcounter_0511", 6, T0 - 300, "Complete contracts from the Contract Brokers for extra rewards", 35, 0),
                QLine("stipendscollectedinamonth", 1, T0 - 200, "Amount of stipends player has received within a 27 day period.", 4, 0),
                QLine("attributegems3", 3, T0, "Third attribute gems received counter", 9999999, 0));
        now = Run(e, now, Engine.TrackQuietMs + 200);
        Check("the two rows seen in the game, as they read now", Row(e, "50to11brokercontractsa").Detail == "4 of 21" && Row(e, "50to11brokercontractsb").Detail == "2 of 20"
            && Row(e, "contractquestcounter_0511").Detail == "6 of 35" && Row(e, "attributegems3").Status == "Counting", Row(e, "50to11brokercontractsa").Detail);
        Check("...and the two names the 440 px window cut are whole in the wider one", Row(e, "stipendscollectedinamonth").Name == "Amount of stipends player has received within a 27 day period."
            && Row(e, "contractquestcounter_0511").Name == "Complete contracts from the Contract Brokers for extra rewards", Row(e, "stipendscollectedinamonth").Name);
        e.TrackSearch("counting");
        now = Run(e, now, TypePause);
        Check("\"counting\" finds the count without a limit", e.TrackRows(2).Count == 1 && e.TrackRows(2)[0].Flag.Key == "attributegems3");
    }

    // ============================================================================================
    static void TrackFitTests()
    {
        section = "tracker: the window's widths";
        Check("the KillTask list's four columns fit a list as wide as the window's lines",
            WindowLayout.ListNeeds(WindowLayout.ColKill, WindowLayout.ColTrackStatus, WindowLayout.ColTrackDetail, WindowLayout.ColKillGo) <= WindowLayout.Inner,
            WindowLayout.ListNeeds(WindowLayout.ColKill, WindowLayout.ColTrackStatus, WindowLayout.ColTrackDetail, WindowLayout.ColKillGo).ToString());
        // 1.7.1: the Timed list has its own widths. Its statuses and times are short, so its names get more room.
        Check("the Timed list's own four columns use the same width", WindowLayout.ListNeeds(WindowLayout.ColTimed, WindowLayout.ColTimedStatus, WindowLayout.ColTimedDetail, WindowLayout.ColTrackGo)
            == WindowLayout.Inner && WindowLayout.ColTimed > WindowLayout.ColKill,
            WindowLayout.ListNeeds(WindowLayout.ColTimed, WindowLayout.ColTimedStatus, WindowLayout.ColTimedDetail, WindowLayout.ColTrackGo).ToString());
        Check("the button's column by the tab's number: wider on the KillTask tab (1.8), none on the Once tab", WindowLayout.TrackGo(0) == WindowLayout.ColTrackGo
            && WindowLayout.TrackGo(1) == WindowLayout.ColKillGo && WindowLayout.TrackGo(2) == 0 && WindowLayout.ColKillGo > WindowLayout.ColTrackGo);
        Check("each tab's columns by its number", WindowLayout.TrackName(0) == WindowLayout.ColTimed && WindowLayout.TrackName(1) == WindowLayout.ColKill
            && WindowLayout.TrackName(2) == WindowLayout.ColTrackOnce && WindowLayout.TrackStatus(0) == WindowLayout.ColTimedStatus && WindowLayout.TrackStatus(1) == WindowLayout.ColTrackStatus
            && WindowLayout.TrackStatus(2) == WindowLayout.ColTrackStatus && WindowLayout.TrackDetail(0) == WindowLayout.ColTimedDetail
            && WindowLayout.TrackDetail(1) == WindowLayout.ColTrackDetail && WindowLayout.TrackDetail(2) == WindowLayout.ColTrackDetail);
        string wideTimed = "";
        foreach (string s in new string[] { "Ready", "On timer", "Done" })
            if (TextFit.Width(s) > WindowLayout.ColTimedStatus - WindowLayout.Slack) wideTimed += " " + s;
        foreach (string s in new string[] { "27d 23h", "365d 23h", "23h 59m", "59m 59s", "59s", "3 of 3", "100 of 100", "999 of 999" })
            if (TextFit.Width(s) > WindowLayout.ColTimedDetail - WindowLayout.Slack) wideTimed += " " + s;
        Check("the Timed tab's statuses, times and used-up counts fit its narrower columns", wideTimed.Length == 0, wideTimed);
        Check("a name the Timed tab used to cut fits now",
            TextFit.Width("Timer for how often a player can collect a society stipend") > WindowLayout.ColTrack - WindowLayout.Slack
            && TextFit.Width("Timer for how often a player can collect a society stipend") <= WindowLayout.ColTimed - WindowLayout.Slack,
            TextFit.Width("Timer for how often a player can collect a society stipend").ToString());
        Check("...and the Once list's three, with the button's room given to the name", WindowLayout.ListNeeds(WindowLayout.ColTrackOnce, WindowLayout.ColTrackStatus, WindowLayout.ColTrackDetail) <= WindowLayout.Inner
            && WindowLayout.ColTrackOnce == WindowLayout.ColTrack + WindowLayout.ColTrackGo + WindowLayout.ColumnGap,
            WindowLayout.ListNeeds(WindowLayout.ColTrackOnce, WindowLayout.ColTrackStatus, WindowLayout.ColTrackDetail).ToString());
        Check("both use the list's whole width", WindowLayout.ListNeeds(WindowLayout.ColKill, WindowLayout.ColTrackStatus, WindowLayout.ColTrackDetail, WindowLayout.ColKillGo) == WindowLayout.Inner
            && WindowLayout.ListNeeds(WindowLayout.ColTrackOnce, WindowLayout.ColTrackStatus, WindowLayout.ColTrackDetail) == WindowLayout.Inner);
        Check("the buttons' words fit their column", TextFit.Width(Engine.TrackRestart) <= WindowLayout.ColTrackGo - WindowLayout.Slack
            && TextFit.Width(Engine.TrackHandIn) <= WindowLayout.ColKillGo - WindowLayout.Slack, TextFit.Width(Engine.TrackHandIn).ToString());
        // 1.8: "Waypoint" is 45.6 px, too wide for the 44 px the button had; the KillTask list's is 50 now
        Check("Waypoint fits the KillTask list's button column, which is why that one is wider", TextFit.Width(Engine.TrackWaypoint) <= WindowLayout.ColKillGo - WindowLayout.Slack
            && TextFit.Width(Engine.TrackWaypoint) > WindowLayout.ColTrackGo - WindowLayout.Slack, TextFit.Width(Engine.TrackWaypoint).ToString());
        string wide = "";
        foreach (string s in new string[] { "Ready", "On timer", "Done", "Complete", "In progress", "Counting", "Not yet" })
            if (TextFit.Width(s) > WindowLayout.ColTrackStatus - WindowLayout.Slack) wide += " " + s;
        Check("every status fits its column", wide.Length == 0, wide);
        wide = "";
        foreach (string s in new string[] { "27d 23h", "23h 59m", "59m 59s", "59s", "Nov 30, 2026", "Mar 28, 2026", "999 of 999", "250 of 300", "9,999 kills", "1 kill", "25 of 25", "999,999 times" })
            if (TextFit.Width(s) > WindowLayout.ColTrackDetail - WindowLayout.Slack) wide += " " + s;
        Check("times, days and the usual counts fit theirs", wide.Length == 0, wide);

        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        utcNow = T0;
        int now = Run(e, 1000, 100);
        List<string> lines = new List<string>(SampleQuests());
        lines.Add(QLine("thorstencoil", 1, T0, "Player has picked up a Thorsten coil and cannot pick up another for 1 day and that is all there is to it.", -1, 86400));
        lines.Add(QLine("crystallinemarkersfound", 12345678, T0, "Crystalline Markers Found by Player", 33554431, 0));
        lines.Add(QLine("lugianheadshandedin", 123456, T0, "Lugian heads handed in", 999999, 0));
        lines.Add(QLine("anendlesslylongflagnamethatgoesonandonandonwithoutasinglebreakinit_0412", 1, T0, "quest timer", -1, 72000));
        // 1.7.1: each tab's own widths. A Timed name the kill list would cut, a kill task's name the Timed tab would
        // leave whole, a used-up count too wide for the Timed tab's short column, a kill count that needs the long one.
        string society = "Timer for how often a player can collect a society stipend",
               mosswarts = "Kill Task for hunters of the large and angry mosswarts";
        lines.Add(QLine("societymasterstipendcollectiontimer", 4, T0 - 100, society, -1, 590400));
        lines.Add(QLine("killtaskmosswarthunters", 3, T0 - 60, mosswarts, 50, 0));
        lines.Add(QLine("thousandtimesdone", 1000, T0 - 100, "Done a thousand times", 1000, 72000));
        lines.Add(QLine("killtaskthousand", 500, T0 - 60, "Thousand Kill Task", 1000, 0));
        Feed(e, lines.ToArray());
        now = Run(e, now, Engine.TrackQuietMs + 200);
        string bad = "";
        int cut = 0;
        for (int t = 0; t < 3; t++)
            foreach (TrackRow r in e.TrackRows(t))
            {
                if (TextFit.Width(r.Name) > WindowLayout.TrackName(t) - WindowLayout.Slack
                    || TextFit.Width(r.Status) > WindowLayout.TrackStatus(t) - WindowLayout.Slack
                    || TextFit.Width(r.Detail) > WindowLayout.TrackDetail(t) - WindowLayout.Slack
                    || (r.Action.Length > 0 && TextFit.Width(r.Action) > WindowLayout.TrackGo(t) - WindowLayout.Slack)) bad += " " + r.Flag.Key;
                if (r.Name.EndsWith("...", StringComparison.Ordinal)) cut++;
            }
        Check("every row's three texts fit their columns", bad.Length == 0, bad);
        Check("a Timed name that is wider than the kill list's column shows whole on the Timed tab", Row(e, "societymasterstipendcollectiontimer").Name == society
            && Row(e, "societymasterstipendcollectiontimer").Flag.Kind == TrackKind.Timed && TextFit.Width(society) > WindowLayout.ColTrack - WindowLayout.Slack,
            Row(e, "societymasterstipendcollectiontimer").Name);
        Check("a kill task's name of that width is cut for the kill list's narrower column", Row(e, "killtaskmosswarthunters").Flag.Kind == TrackKind.KillTask
            && Row(e, "killtaskmosswarthunters").Name.EndsWith("...", StringComparison.Ordinal) && TextFit.Width(mosswarts) <= WindowLayout.ColTimed - WindowLayout.Slack
            && TextFit.Width(mosswarts) > WindowLayout.ColKill - WindowLayout.Slack, Row(e, "killtaskmosswarthunters").Name + " " + TextFit.Width(mosswarts));
        Check("a count too wide for the Timed tab's short column is cut for it, shorter than the kill list would", Row(e, "thousandtimesdone").Flag.Kind == TrackKind.Timed
            && Row(e, "thousandtimesdone").Status == "Done" && Row(e, "thousandtimesdone").Detail == "1,000 of..."
            && TextFit.Cut("1,000 of 1,000", WindowLayout.ColTrackDetail - WindowLayout.Slack) == "1,000 of 1,0...", Row(e, "thousandtimesdone").Detail);
        Check("...and a kill count of that kind shows whole in the kill list's longer one", Row(e, "killtaskthousand").Detail == "500 of 1,000"
            && TextFit.Width("500 of 1,000") > WindowLayout.ColTimedDetail - WindowLayout.Slack, Row(e, "killtaskthousand").Detail + " " + TextFit.Width("500 of 1,000"));
        Check("the long names are cut with dots", cut == 3 && Row(e, "thorstencoil").Name.StartsWith("Picked up a Thorsten coil and cannot", StringComparison.Ordinal)
            && Row(e, "anendlesslylongflagnamethatgoesonandonandonwithoutasinglebreakinit_0412").Name.StartsWith("anendlesslylongflagname", StringComparison.Ordinal), cut.ToString());
        Check("a count too wide for its column is cut too", Row(e, "lugianheadshandedin").Detail.EndsWith("...", StringComparison.Ordinal) && Row(e, "lugianheadshandedin").Status == "In progress"
            && Row(e, "lugianheadshandedin").Detail.StartsWith("123,456 of", StringComparison.Ordinal), Row(e, "lugianheadshandedin").Detail);
        Check("a set of marks is short: how many are set, of how many", Row(e, "crystallinemarkersfound").Detail == "12 of 25" && Row(e, "crystallinemarkersfound").Status == "In progress",
            Row(e, "crystallinemarkersfound").Detail);
        Check("the line under the lists fits", TextFit.Width(e.TrackLine) <= WindowLayout.Inner - WindowLayout.Slack && e.TrackLine == "Timed 11 (7 on timer), KillTask 6, Once 8. Listed just now.", e.TrackLine);
        e.TrackSearch("a search text that is much longer than anything anybody would ever type into that little box");
        now = Run(e, now, TypePause);
        Check("...with a long search in it as well", TextFit.Width(e.TrackLine) <= WindowLayout.Inner - WindowLayout.Slack && e.TrackLine.EndsWith("...", StringComparison.Ordinal), e.TrackLine);
        string[] fixedLines = { Engine.TrackNoList, "This server has /myquests turned off: nothing to list.", "No answer to /myquests. Does this server have it?",
                                "Asked the server for /myquests...", "Reading the list: 12,345 quests so far...", "Timed 1,234 (1,000 on timer), KillTask 200, Once 2,345. Listed 47 h ago." };
        wide = "";
        foreach (string s in fixedLines) if (TextFit.Width(s) > WindowLayout.Inner - WindowLayout.Slack) wide += " <" + s + ">";
        Check("the tracker's other lines fit as they are", wide.Length == 0, wide);

        // a thousand flags: built and searched in no time worth the name
        e = NewEngine(out g, out d);
        now = Run(e, 1000, 100);
        List<string> many = new List<string>();
        for (int i = 0; i < 2000; i++)
            many.Add(i % 3 == 0 ? QLine("timer" + i, 1, T0 - i, "Timer number " + i, -1, 72000)
                   : i % 3 == 1 ? QLine("flag" + i, 1, T0 - i, "Player has done thing number " + i, 1, 0)
                   : QLine("mob" + i + "killcount", i % 50, T0 - i, "Monster " + i + " Kill Counter", 50, 0));
        DateTime started = DateTime.UtcNow;
        Feed(e, many.ToArray());
        now = Run(e, now, Engine.TrackQuietMs + 200);
        e.TrackSearch("number 1");
        now = Run(e, now, TypePause);
        string busy = e.TrackLine;
        e.TrackSearch("thing number 1 and quite a few more words than that");
        now = Run(e, now, TypePause);
        string tight = e.TrackLine;
        e.TrackSearch("");
        now = Run(e, now, TypePause);
        utcNow = T0 + 5;
        now = Run(e, now, 2100);
        double took = (DateTime.UtcNow - started).TotalMilliseconds;
        Check("two thousand flags: three lists, each on its tab", e.TrackRows(0).Count == 667 && e.TrackRows(1).Count == 666 && e.TrackRows(2).Count == 667, took.ToString("0") + " ms");
        Check("...read, listed, searched three times and counted down in well under two seconds", took < 2000, took.ToString("0") + " ms");
        // counted the slow way: every third number is a timer, the next a one-time flag, and both say "number <i>"
        int timers = 0, flags = 0;
        for (int i = 0; i < 2000; i++)
            if (i.ToString(CultureInfo.InvariantCulture).IndexOf('1') >= 0) { if (i % 3 == 0) timers++; else if (i % 3 == 1) flags++; }
        Check("a search among many: the hits on each tab, and the list's age", timers == 424 && flags == 427
            && busy == "\"number 1\": Timed " + timers + " (" + timers + " on timer), KillTask 0, Once " + flags + ". Listed just now.", busy);
        Check("when a long search leaves no room for the age, the counts stay whole", tight == "\"thing number 1 and quite a few more words than that\": Timed 0, KillTask 0, Once 0."
            && TextFit.Width(tight) <= WindowLayout.Inner - WindowLayout.Slack && TextFit.Width(tight + " Listed just now.") > WindowLayout.Inner - WindowLayout.Slack, tight);
        utcNow = T0;
    }
}
