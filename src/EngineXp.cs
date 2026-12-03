// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// EngineXp.cs - the best experience for your level (1.13): /wp xp, the window's XP list, and the star on the
// tracker's timers. The picks come from Xp.cs (rows of the quest table, worked out from the server's data).
//
// What says whether a pick is open to you is what the plugin has anyway: the quest tracker's list (your own
// /myquests), your level, and your pack, read the way the NPC icons read it. Nothing is asked of the server,
// and starting a pick is starting its quest: the marker goes to the first step, and you do the rest.
//
// The table is the stock game's. A server that changed a reward, a timer or a level limit, or switched a
// quest off, pays what it pays: /wp xp hide takes a pick off your list, /wp xp bonus adds what your server
// or your character adds to all quest experience.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace WaypointMarker
{
    public delegate XpTable XpLoader();

    /// <summary>One row of the window's XP list: three columns, a button and a tone.</summary>
    public sealed class XpRow
    {
        public XpPick Pick;
        public string Name = "", Xp = "", Status = "", Action = "";
        public int Tone;                // TrackRules.Plain or TrackRules.Good
    }

    public sealed partial class Engine
    {
        internal const int XpListMax = 8;           // picks listed in chat by /wp xp
        internal const int XpPackMs = 3000;         // while the window's list is open, the pack is read this often
        /// <summary>The word on a row's button, and the column of the list that holds it.</summary>
        public const string XpGoWord = "Go";
        public const int XpGoColumn = 3;
        /// <summary>What stands in front of a tracker row whose timer is a pick's.</summary>
        public const string XpStar = "* ";
        internal const string XpNoLevel = "Your level isn't known yet.";
        // every pick looks open while there is no list of your flags: said in the window, and in chat
        internal const string XpNoList = "No quest list yet, so timers aren't known: click Refresh.";
        internal const string XpNoListChat = "No quest list yet, so timers aren't known: /wp tracker refresh, or type /myquests.";

        XpLoader xpLoader;
        XpTable xpTable;
        string xpLoadError = "";
        List<XpRow> xpRows = new List<XpRow>();
        /// <summary>The line under the window's list: your level, how many are open, how old the quest list is.</summary>
        public string XpLine = "";
        bool xpWatched, xpPackPrimed, xpPackKnown;
        int xpNextPack;
        int xpStarLevel = -1;               // the level the stars in the tracker's rows were last worked out again for
        readonly List<PackItem> xpPack = new List<PackItem>();
        List<XpPick> xpListed = new List<XpPick>();     // the last list in chat: /wp xp 2 picks from it

        /// <summary>Where the picks come from: the head of the quest table. Read the first time they are needed.</summary>
        public void SetXpLoader(XpLoader loader)
        {
            xpLoader = loader;
            xpTable = null;
            xpLoadError = "";
        }

        public void SetXp(XpTable t)
        {
            xpTable = t;
            xpLoadError = "";
        }

        /// <summary>The picks; null when they can't be had.</summary>
        XpTable Xp()
        {
            if (xpTable == null && xpLoader != null && xpLoadError.Length == 0)
            {
                try { xpTable = xpLoader(); }
                catch (Exception ex) { xpLoadError = ex.GetType().Name + ": " + ex.Message; }
                if (xpTable == null && xpLoadError.Length == 0) xpLoadError = "the quest table is not in the DLL";
            }
            return xpTable;
        }

        string XpNoTable()
        {
            return "The picks didn't load" + (xpLoadError.Length > 0 ? " (" + xpLoadError + ")." : ".");
        }

        /// <summary>Your level; 0 when the game can't say.</summary>
        int XpLevel()
        {
            try { return game.Level; }
            catch (Exception ex) { lastError = ex.Message; return 0; }
        }

        /// <summary>A flag of your list as of the tracker's last build; null when it isn't on it.</summary>
        QuestFlag XpFlag(string key)
        {
            QuestFlag f;
            return trackByKey.TryGetValue(key, out f) ? f : null;
        }

        bool XpIsHidden(XpPick p)
        {
            return Settings.XpHidden.Contains(p.Key);
        }

        /// <summary>The pack, in one read. A game that can't say leaves it unknown: then no pick counts as carried.</summary>
        void XpReadPack()
        {
            xpPack.Clear();
            try { xpPackKnown = game.TryGetPack(xpPack); }
            catch (Exception ex) { xpPackKnown = false; lastError = ex.Message; }
            if (!xpPackKnown) xpPack.Clear();
        }

        /// <summary>How many of a pick's thing the pack that was just read holds: of the one it holds most of.</summary>
        int XpHave(XpPick p)
        {
            if (!p.Give || !xpPackKnown) return 0;
            int most = 0;
            for (int i = 0; i < p.Items.Length; i++)
            {
                int n = CountIn(xpPack, p.Items[i], p.ItemNames[i]);
                if (n > most) most = n;
            }
            return most;
        }

        XpLook XpLookAt(XpPick p, int level, long utc)
        {
            if (XpIsHidden(p))
            {
                XpLook hidden = new XpLook();
                hidden.Pick = p;
                hidden.State = XpRules.Hidden;
                return hidden;
            }
            return XpRules.Look(p, level, Settings.XpBonus, utc, XpFlag, XpHave(p));
        }

        /// <summary>
        /// Every pick as it is to you now: the open ones first, the best first; then the ones on a timer, the
        /// soonest first; then the rest, by name.
        /// </summary>
        List<XpLook> XpLooks(int level, long utc)
        {
            List<XpLook> looks = new List<XpLook>();
            XpTable t = Xp();
            if (t == null) return looks;
            foreach (XpPick p in t.All) looks.Add(XpLookAt(p, level, utc));
            looks.Sort(XpOrder);
            return looks;
        }

        static int XpOrder(XpLook a, XpLook b)
        {
            if (a.State != b.State) return a.State.CompareTo(b.State);
            if (a.State == XpRules.Open)
            {
                if (a.Low != b.Low) return b.Low.CompareTo(a.Low);
                if (a.High != b.High) return b.High.CompareTo(a.High);
            }
            else if (a.State == XpRules.Waiting)
            {
                if (a.ReadyAt != b.ReadyAt) return a.ReadyAt.CompareTo(b.ReadyAt);
                if (a.Low != b.Low) return b.Low.CompareTo(a.Low);
            }
            int c = string.Compare(a.Pick.Name, b.Pick.Name, StringComparison.OrdinalIgnoreCase);
            return c != 0 ? c : a.Pick.Id.CompareTo(b.Pick.Id);
        }

        /// <summary>"6d 20h", "5h 12m", "12m", "under 1m": a wait in words that change once a minute at the most.</summary>
        internal static string XpSpan(long seconds)
        {
            if (seconds >= 3600) return TrackRules.Span(seconds);
            return seconds >= 60 ? (seconds / 60) + "m" : "under 1m";
        }

        /// <summary>The status column of the window's list, and the row's tone: green for what is worth doing today.</summary>
        internal static string XpStatus(XpLook look, int level, long utc, out int tone)
        {
            tone = TrackRules.Plain;
            switch (look.State)
            {
                case XpRules.Open:
                    if (look.InPack) { tone = TrackRules.Good; return "In pack"; }
                    switch (look.Pick.Tier)
                    {
                        case 'D':
                        case 'W':
                            tone = TrackRules.Good;
                            return "Ready";
                        case 'O':
                            return "Once";
                        case 'S':
                            return XpRules.Grows(look.Branch, level) ? "Save for " + (LevelMath.Top - 1).ToString(CultureInfo.InvariantCulture) : "No timer";
                        default:
                            return "No timer";
                    }
                case XpRules.Waiting:
                    return "in " + XpSpan(look.ReadyAt - utc);
                default:
                    return "";      // the list holds what is open and what is on a timer, nothing else
            }
        }

        string XpBonusWords()
        {
            return Settings.XpBonus > 0 ? "+" + Settings.XpBonus.ToString(CultureInfo.InvariantCulture) + "% counted" : "";
        }

        // ================================================================== for the window

        /// <summary>The rows of the window's list. A new list object whenever a row changed.</summary>
        public List<XpRow> XpRows { get { return xpRows; } }

        /// <summary>
        /// The window says whether its XP list is being looked at. Only then is the list kept up to date: once a
        /// second, with a look into the pack every few seconds.
        /// </summary>
        public void XpWatch(bool on)
        {
            if (on == xpWatched) return;
            xpWatched = on;
            if (!on) return;
            xpPackPrimed = false;
            XpSecond(lastNow);
        }

        /// <summary>
        /// A click on one cell of a row. On the row's button: start the pick's quest. Anywhere else: what the
        /// pick is and what it pays, in chat.
        /// </summary>
        public void XpClick(int row, int column)
        {
            List<XpRow> rows = xpRows;
            if (row < 0 || row >= rows.Count) return;
            if (column == XpGoColumn && rows[row].Action.Length > 0) XpStart(rows[row].Pick);
            else XpTellAll(rows[row].Pick);
        }

        /// <summary>Makes the window's list anew: what is open, then what is on a timer.</summary>
        void XpBuild()
        {
            long utc = UtcClock();
            int level = XpLevel();
            List<XpRow> next = new List<XpRow>();
            string line;
            XpTable t = Xp();
            if (t == null) line = XpNoTable();
            else if (level < 1) line = XpNoLevel;
            else
            {
                int open = 0, waiting = 0, hidden = 0;
                foreach (XpLook look in XpLooks(level, utc))
                {
                    if (look.State == XpRules.Hidden) hidden++;
                    if (look.State != XpRules.Open && look.State != XpRules.Waiting) continue;
                    if (look.State == XpRules.Open) open++;
                    else waiting++;
                    XpRow r = new XpRow();
                    r.Pick = look.Pick;
                    r.Name = TextFit.Cut(look.Pick.Name, WindowLayout.ColXp - WindowLayout.Slack);
                    r.Xp = XpRules.Brief(look);
                    r.Status = XpStatus(look, level, utc, out r.Tone);
                    r.Action = look.Branch.Quests.Length > 0 ? XpGoWord : "";
                    next.Add(r);
                }
                // the counts matter most: when the line is too long, the quest list's age gives way
                string counts = XpCounts("Level ", level, open, waiting, hidden);
                line = counts + (Tracker.Listed == 0 ? " " + XpNoList : " Quest list from " + TrackRules.Ago(utc - Tracker.Listed) + ".");
                if (TextFit.Width(line) > WindowLayout.Inner - WindowLayout.Slack) line = counts;
            }
            line = TextFit.Cut(line, WindowLayout.Inner - WindowLayout.Slack);
            bool same = line == XpLine && next.Count == xpRows.Count;
            for (int i = 0; same && i < next.Count; i++) same = XpSame(next[i], xpRows[i]);
            if (same) return;
            xpRows = next;
            XpLine = line;
            RaiseChanged();
        }

        /// <summary>A row's name follows from its pick and its tone from its status: these four say whether it changed.</summary>
        static bool XpSame(XpRow a, XpRow b)
        {
            return a.Pick == b.Pick && a.Xp == b.Xp && a.Status == b.Status && a.Action == b.Action;
        }

        /// <summary>"Level 215: 12 open, 5 on a timer, 2 hidden, +12% counted."</summary>
        string XpCounts(string lead, int level, int open, int waiting, int hidden)
        {
            string bonus = XpBonusWords();
            return lead + level.ToString(CultureInfo.InvariantCulture) + ": " + TrackRules.Count(open) + " open"
                + (waiting > 0 ? ", " + TrackRules.Count(waiting) + " on a timer" : "")
                + (hidden > 0 ? ", " + TrackRules.Count(hidden) + " hidden" : "")
                + (bonus.Length > 0 ? ", " + bonus : "") + ".";
        }

        /// <summary>
        /// Once a second, from the tracker's pass. A new level moves what every pick pays: the tracker's stars
        /// are worked out again, once for a level. The window's list is kept up to date while it is being
        /// looked at.
        /// </summary>
        void XpSecond(int now)
        {
            if (XpLevel() != xpStarLevel) XpRestar();
            if (!xpWatched) return;
            if (!xpPackPrimed || unchecked(now - xpNextPack) >= 0)
            {
                xpPackPrimed = true;
                xpNextPack = unchecked(now + XpPackMs);
                XpReadPack();
            }
            XpBuild();
        }

        // ================================================================== the tracker's stars

        /// <summary>
        /// What a pick whose reward starts this timer pays at your level ("1.18B", "147M+"): the tracker puts a
        /// star and this on the timer's row. "" for a timer that is no pick's, a pick that is hidden, done or
        /// not for your level, and while your level isn't known.
        /// </summary>
        string XpStarOf(string flag, int level, long utc)
        {
            if (level < 1) return "";
            XpTable t = Xp();
            if (t == null) return "";
            XpLook best = null;
            foreach (XpPick p in t.Starred(flag))
            {
                if (XpIsHidden(p)) continue;
                // What this timer's own branches are worth, whatever is in the pack today: the hundred of a thing
                // that the timer is for, not the ten that have none, and not the three you carry.
                XpLook look = XpRules.Look(XpRules.Part(p, flag), level, Settings.XpBonus, utc, XpFlag, 0);
                if (look.State != XpRules.Open && look.State != XpRules.Waiting) continue;
                if (best == null || look.Low > best.Low) best = look;
            }
            return best == null ? "" : XpRules.Brief(best);
        }

        /// <summary>
        /// Your level moved, a pick was hidden or shown, or the bonus changed: the stars are worked out again in
        /// the tracker's rows as they stand. No list is made anew for it, so nothing jumps under the eye; a row
        /// whose name moved is marked, and the window writes that name again.
        /// </summary>
        void XpRestar()
        {
            long utc = UtcClock();
            int level = xpStarLevel = XpLevel();
            bool any = false;
            foreach (TrackRow r in trackRows[0])
            {
                string name = TrackNameOf(r.Flag, level, utc);
                if (name == r.Name) continue;
                r.Name = name;
                r.Stamp = ++TrackSerial;
                any = true;
            }
            if (any) RaiseChanged();
        }

        /// <summary>A tracker row's name, cut to its column. A timer that is a pick's gets a star in front and what it pays after.</summary>
        string TrackNameOf(QuestFlag f, int level, long utc)
        {
            int room = WindowLayout.TrackName((int)f.Kind) - WindowLayout.Slack;
            string pays = f.Kind == TrackKind.Timed ? XpStarOf(f.Key, level, utc) : "";
            if (pays.Length == 0) return TextFit.Cut(f.Name, room);
            string tail = ", " + pays;
            return XpStar + TextFit.Cut(f.Name, room - TextFit.Width(XpStar) - TextFit.Width(tail)) + tail;
        }

        // ================================================================== commands

        /// <summary>Everything after "/wp xp".</summary>
        void XpCommand(string arg)
        {
            arg = (arg ?? "").Trim();
            string low = arg.ToLowerInvariant();
            string word = low, rest = "";
            int sp = low.IndexOf(' ');
            if (sp > 0) { word = low.Substring(0, sp); rest = arg.Substring(sp + 1).Trim(); }
            switch (word)
            {
                case "":
                    XpSay(false);
                    return;
                case "all":
                case "list":
                    if (rest.Length == 0) { XpSay(true); return; }
                    break;
                case "help":
                case "?":
                    if (rest.Length == 0) { XpHelp(); return; }
                    break;
                case "hide":
                    XpHide(rest);
                    return;
                case "show":
                case "unhide":
                    XpShow(rest);
                    return;
                case "bonus":
                    XpBonus(rest);
                    return;
            }
            // a number picks from the last list
            int n;
            if (int.TryParse(arg, NumberStyles.None, CultureInfo.InvariantCulture, out n) && xpListed.Count > 0)
            {
                if (n >= 1 && n <= xpListed.Count) XpStart(xpListed[n - 1]);
                else Out("The list has " + xpListed.Count.ToString(CultureInfo.InvariantCulture) + ". /wp xp 1 picks the first.");
                return;
            }
            XpFind(arg);
        }

        void XpHelp()
        {
            Out("/wp xp lists the best experience for your level: rewards that are a share of a level, the ones open to you first, the best first.");
            Out("It goes by your quest list (the tracker's Refresh, or /myquests), your level and your pack. Click one, or /wp xp 1, to start its quest.");
            Out("/wp xp all: every pick, with the ones on a timer, done or not for your level. /wp xp <text>: one by its name, its NPC, its thing or its flag.");
            Out("The table is the stock game's. /wp xp hide <text> takes a pick off your list (show <text> or show all brings it back).");
            Out("/wp xp bonus <percent> adds what your server or your character adds to all quest experience (0 = nothing).");
        }

        /// <summary>The picks and your level, for a command that needs both. False, with a line that says why, when one can't be had.</summary>
        bool XpReady(out XpTable t, out int level)
        {
            level = 0;
            t = Xp();
            if (t == null) { Out(XpNoTable()); return false; }
            level = XpLevel();
            if (level < 1) { Out(XpNoLevel + " Try again in a moment."); return false; }
            return true;
        }

        /// <summary>/wp xp, and /wp xp all: the list in chat, each line a link that starts the pick.</summary>
        void XpSay(bool all)
        {
            XpTable t;
            int level;
            if (!XpReady(out t, out level)) return;
            XpReadPack();
            long utc = UtcClock();
            List<XpLook> looks = XpLooks(level, utc);
            int open = 0, waiting = 0, hidden = 0;
            XpLook next = null;
            foreach (XpLook look in looks)
            {
                if (look.State == XpRules.Open) open++;
                else if (look.State == XpRules.Hidden) hidden++;
                else if (look.State == XpRules.Waiting)
                {
                    waiting++;
                    if (next == null) next = look;      // they come soonest first
                }
            }
            Out(XpCounts("Best XP at level ", level, open, waiting, hidden) + (Tracker.Listed == 0 ? " " + XpNoListChat : ""));
            List<XpPick> listed = new List<XpPick>();
            foreach (XpLook look in looks)
            {
                if (!all && (look.State != XpRules.Open || listed.Count >= XpListMax)) continue;
                listed.Add(look.Pick);
                Out(listed.Count.ToString(CultureInfo.InvariantCulture) + ". "
                    + Link("X" + look.Pick.Id.ToString(CultureInfo.InvariantCulture), look.Pick.Name) + ": " + XpTell(look, level, utc));
            }
            xpListed = listed;
            if (all) return;
            StringBuilder tail = new StringBuilder();
            if (open > listed.Count) tail.Append(TrackRules.Count(open - listed.Count)).Append(" more open. ");
            if (next != null)
                tail.Append("Next off its timer: ").Append(next.Pick.Name).Append(" in ").Append(XpSpan(next.ReadyAt - utc)).Append(". ");
            tail.Append(listed.Count > 0 ? "Click one, or /wp xp 1. " : "").Append("/wp xp all lists every one.");
            Out(tail.ToString());
        }

        /// <summary>What a pick is to you, in the words that follow its name in a list.</summary>
        internal static string XpTell(XpLook look, int level, long utc)
        {
            switch (look.State)
            {
                case XpRules.Open:
                    if (look.InPack)
                        return XpRules.Range(look) + ". In your pack" + (look.Have > 1 ? " (" + TrackRules.Count(look.Have) + ")." : ".");
                    switch (look.Pick.Tier)
                    {
                        case 'D':
                        case 'W':
                            return XpRules.Range(look) + ". Ready.";
                        case 'O':
                            return XpRules.Range(look) + ". Once.";
                        case 'S':
                            return XpRules.Range(look) + (XpRules.Grows(look.Branch, level)
                                ? ". No timer. Save it for " + (LevelMath.Top - 1).ToString(CultureInfo.InvariantCulture) + "."
                                : ". No timer.");
                        default:
                            return XpRules.Range(look) + ". No timer.";
                    }
                case XpRules.Waiting:
                    return XpRules.Range(look) + ", in " + XpSpan(look.ReadyAt - utc) + ".";
                case XpRules.Level:
                    return look.FromLevel > 0 ? "from level " + look.FromLevel.ToString(CultureInfo.InvariantCulture) + "." : "you are past its level.";
                case XpRules.Hidden:
                    return "hidden (/wp xp show brings it back).";
                default:
                    return "done.";
            }
        }

        /// <summary>
        /// All there is to say about a pick, in a line: what it pays as the table has it, how often, and what
        /// that comes to for you.
        /// </summary>
        internal static string XpAbout(XpLook look, int level, long utc)
        {
            XpPick p = look.Pick;
            StringBuilder b = new StringBuilder(p.Name).Append(": ");
            for (int i = 0; i < p.Branches.Length && i < 3; i++)
            {
                XpBranch br = p.Branches[i];
                if (i > 0) b.Append(", or ");
                b.Append(XpRules.Percent(br.Share));
                if (i == 0) b.Append(" of a level");
                if (br.Need > 1) b.Append(" for ").Append(TrackRules.Count(br.Need));
                if (br.Most > 0) b.Append(" (at most ").Append(TrackRules.Count(br.Most)).Append(')');
            }
            if (p.Branches.Length > 3) b.Append(", or less (").Append(p.Branches.Length.ToString(CultureInfo.InvariantCulture)).Append(" ways in all)");
            b.Append(". ");
            if (p.Timer > 0) b.Append("Again after ").Append(TrackRules.Wait(p.Timer)).Append(". ");
            else if (p.Tier == 'O') b.Append("Once. ");
            else b.Append("No timer. ");
            string mine = "At level " + level.ToString(CultureInfo.InvariantCulture) + ": " + (look.Branch != null ? XpRules.Range(look) : "");
            switch (look.State)
            {
                case XpRules.Open:
                    b.Append(mine).Append(look.InPack ? ", and you carry " + (look.Have > 1 ? TrackRules.Count(look.Have) + " of them." : "it.") : ".");
                    if (!look.InPack && look.Pick.Tier == 'S' && XpRules.Grows(look.Branch, level))
                        b.Append(" It pays more the higher your level: one to keep for ").Append((LevelMath.Top - 1).ToString(CultureInfo.InvariantCulture)).Append('.');
                    break;
                case XpRules.Waiting:
                    b.Append(mine).Append(", in ").Append(XpSpan(look.ReadyAt - utc)).Append('.');
                    break;
                case XpRules.Level:
                    b.Append(look.FromLevel > 0 ? "It opens at level " + look.FromLevel.ToString(CultureInfo.InvariantCulture) + "; you're "
                                                  + level.ToString(CultureInfo.InvariantCulture) + "."
                                                : "You're past its level.");
                    break;
                default:
                    b.Append("Done on this character, going by your quest list.");
                    break;
            }
            return b.ToString();
        }

        /// <summary>A pick as it is to you this moment, hidden or not: for starting it and for telling about it.</summary>
        XpLook XpNow(XpPick p, int level, out long utc)
        {
            utc = UtcClock();
            XpReadPack();
            return XpRules.Look(p, level, Settings.XpBonus, utc, XpFlag, XpHave(p));
        }

        void XpTellAll(XpPick p)
        {
            XpTable t;
            int level;
            long utc;
            if (!XpReady(out t, out level)) return;
            XpLook look = XpNow(p, level, out utc);
            Out(XpAbout(look, level, utc));
        }

        /// <summary>
        /// /wp xp ring: the picks with those words in their name, or failing that in their NPCs, things, flags or
        /// quests. One: it is started. More: they are listed.
        /// </summary>
        void XpFind(string text)
        {
            XpTable t;
            int level;
            if (!XpReady(out t, out level)) return;
            List<XpPick> hits = t.Find(text, true);
            if (hits.Count == 0) { Out("No pick matches \"" + text + "\". /wp xp lists them; /wp quest " + text + " looks through every quest."); return; }
            if (hits.Count == 1) { XpStart(hits[0]); return; }
            long utc = UtcClock();
            XpReadPack();
            Out(TrackRules.Count(hits.Count) + " picks match \"" + text + "\". Click one, or /wp xp 1:");
            for (int i = 0; i < hits.Count; i++)
                Out((i + 1).ToString(CultureInfo.InvariantCulture) + ". "
                    + Link("X" + hits[i].Id.ToString(CultureInfo.InvariantCulture), hits[i].Name) + ": " + XpTell(XpLookAt(hits[i], level, utc), level, utc));
            xpListed = hits;
        }

        /// <summary>
        /// Starts a pick: says what it is, then starts the quest that leads to the branch it goes by. Where
        /// several quests do (the same hand-in at three NPCs, any of a dozen things for one reward), the ones
        /// that end with a thing you carry; where that still leaves several, they are offered like a search's hits.
        /// A quest that ends with a thing you carry enough of starts at that last step: the way to the NPC.
        /// </summary>
        void XpStart(XpPick p)
        {
            XpTable picks;
            int level;
            long utc;
            if (!XpReady(out picks, out level)) return;
            XpLook look = XpNow(p, level, out utc);
            // a hidden pick is off the lists, not out of reach: asked for by name it is told and started like any other
            Out(XpAbout(look, level, utc) + (XpIsHidden(p) ? " (Hidden: /wp xp show brings it back.)" : ""));
            if (look.Branch == null) return;        // done, or not for your level: the line above said so
            QuestTable t = Quests();
            if (t == null)
            {
                Out("The quest table didn't load" + (questLoadError.Length > 0 ? " (" + questLoadError + ")." : "."));
                return;
            }
            List<QuestHit> hits = new List<QuestHit>(), carried = new List<QuestHit>();
            foreach (int id in look.Branch.Quests)
            {
                Quest q = t.ById(id);
                if (q == null) continue;
                QuestHit h = new QuestHit();
                h.Quest = q;
                hits.Add(h);
                QuestStep last = q.Steps[q.Steps.Length - 1];
                int have = xpPackKnown && last.Item != 0 ? CountIn(xpPack, last.Item, last.ItemName) : 0;
                if (have == 0) continue;
                carried.Add(h);
                if (look.InPack && have >= look.Branch.Need) h.Step = q.Steps.Length - 1;
            }
            if (carried.Count > 0) hits = carried;
            if (hits.Count == 0)
            {
                Out("No quest on record for " + p.Name + " after all.");
                return;
            }
            // the plain way first: the table has the same hand-in again with more to do before it
            hits.Sort(delegate(QuestHit a, QuestHit b)
            {
                int c = a.Quest.Steps.Length.CompareTo(b.Quest.Steps.Length);
                return c != 0 ? c : a.Quest.Id.CompareTo(b.Quest.Id);
            });
            if (hits.Count == 1)
            {
                StartHit(hits[0]);
                return;
            }
            OfferQuests(hits, TrackRules.Count(hits.Count) + " quests on record lead to it.");
        }

        /// <summary>/wp xp hide gem: the picks with those words in their name come off the list, and off the tracker's stars.</summary>
        void XpHide(string text)
        {
            XpTable t = Xp();
            if (t == null) { Out(XpNoTable()); return; }
            if (text.Length == 0)
            {
                Out("Hide which pick? Example: /wp xp hide certificate. " + XpHiddenWords(t));
                return;
            }
            List<XpPick> hits = t.Find(text, false);        // by its name only: taking one off the list should be no accident
            if (hits.Count == 0) { Out("No pick has \"" + text + "\" in its name. /wp xp all lists every one."); return; }
            List<string> names = new List<string>();
            foreach (XpPick p in hits)
                if (Settings.HideXp(p.Key)) names.Add(p.Name);
            if (names.Count == 0) { Out((hits.Count == 1 ? hits[0].Name + " is" : "Those are") + " hidden already. /wp xp show " + text + " brings " + (hits.Count == 1 ? "it" : "them") + " back."); return; }
            XpChanged();
            Out("Hidden: " + string.Join("; ", names.ToArray()) + ". /wp xp show " + text + " brings " + (names.Count == 1 ? "it" : "them") + " back.");
        }

        /// <summary>/wp xp show gem, /wp xp show all: hidden picks come back. With no text: which ones are hidden.</summary>
        void XpShow(string text)
        {
            XpTable t = Xp();
            if (t == null) { Out(XpNoTable()); return; }
            if (text.Length == 0) { Out(XpHiddenWords(t) + (Settings.XpHidden.Count > 0 ? " /wp xp show all brings them back." : "")); return; }
            List<string> names = new List<string>();
            if (text.ToLowerInvariant() == "all")
            {
                if (Settings.XpHidden.Count == 0) { Out("No pick is hidden."); return; }
                int n = Settings.XpHidden.Count;
                Settings.XpHidden.Clear();
                XpChanged();
                Out(TrackRules.Count(n) + (n == 1 ? " pick is" : " picks are") + " back on the list.");
                return;
            }
            foreach (XpPick p in t.Find(text, false))
                if (Settings.XpHidden.Remove(p.Key)) names.Add(p.Name);
            if (names.Count == 0) { Out("No hidden pick matches \"" + text + "\". " + XpHiddenWords(t)); return; }
            XpChanged();
            Out("Back on the list: " + string.Join("; ", names.ToArray()) + ".");
        }

        string XpHiddenWords(XpTable t)
        {
            List<string> names = new List<string>();
            foreach (XpPick p in t.All)
                if (XpIsHidden(p)) names.Add(p.Name);
            return names.Count == 0 ? "No pick is hidden." : "Hidden: " + string.Join("; ", names.ToArray()) + ".";
        }

        /// <summary>/wp xp bonus 12: percent on top of every figure. /wp xp bonus: what it is.</summary>
        void XpBonus(string text)
        {
            text = text.Trim().TrimEnd('%').Trim().ToLowerInvariant();
            if (text.Length == 0)
            {
                Out(Settings.XpBonus > 0
                    ? "The figures count " + Settings.XpBonus.ToString(CultureInfo.InvariantCulture) + "% on top (/wp xp bonus 0 takes that off)."
                    : "No bonus counted. /wp xp bonus 12 adds 12% to every figure: for what your server or your character adds to all quest experience.");
                return;
            }
            int n;
            if (text == "off" || text == "none") n = 0;
            else if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out n) || n > Settings.MaxXpBonus)
            {
                Out("A bonus is a percent from 0 to " + Settings.MaxXpBonus.ToString(CultureInfo.InvariantCulture) + ": /wp xp bonus 12.");
                return;
            }
            Settings.XpBonus = n;
            XpChanged();
            Out(n > 0 ? "Every figure now counts " + n.ToString(CultureInfo.InvariantCulture) + "% on top." : "No bonus counted.");
        }

        /// <summary>A setting of the picks changed: save it, and work out the tracker's stars and the window's list again.</summary>
        void XpChanged()
        {
            Touch();
            XpRestar();
            if (xpWatched) XpBuild();
        }

        /// <summary>Logged off: the next character has its own list and its own pack. (Its level is looked at every second anyway.)</summary>
        void XpLogoff()
        {
            xpListed = new List<XpPick>();
            xpPackPrimed = false;
        }

        string XpStatusLine()
        {
            XpTable t = Xp();
            if (t == null) return "XP picks: " + (xpLoadError.Length > 0 ? xpLoadError : "none loaded") + ".";
            string bonus = XpBonusWords();
            return "XP picks: " + TrackRules.Count(t.All.Count) + " on record"
                + (Settings.XpHidden.Count > 0 ? ", " + TrackRules.Count(Settings.XpHidden.Count) + " hidden" : "")
                + (bonus.Length > 0 ? ", " + bonus : "") + " (/wp xp).";
        }
    }
}
