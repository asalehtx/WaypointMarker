// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// Xp.cs - the picks of experience (1.13). Some rewards are a share of the level you are on: "30% of what your
// next level takes, at most 1,017,135,420". They grow with you, so the best of them are the best experience
// there is at a high level. tools/build_quests.py lists them from the server's data (its top says how) as
// rows of the quest table, right after the flag rows; this file reads those rows and says what a pick is to
// one character: what it pays at that level, and whether it is open, waiting on a timer, or done.
// No Decal types, so it runs in the offline tests.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace WaypointMarker
{
    /// <summary>One way a pick pays: "30% of a level, at most 1,017,135,420, while these flags let you".</summary>
    public sealed class XpBranch
    {
        internal static readonly string[] NoFlags = new string[0];

        public double Share;            // the part of a level: 0.3 = 30%
        public long Most, Least;        // the bounds, in experience points; 0 = none
        public int Need;                // how many of the thing it takes at once; 0 = nothing is handed over
        public int MinLevel, MaxLevel;  // 0 = none
        /// <summary>Flags that must not be holding you back: the branch's script asks.</summary>
        public string[] Open = NoFlags;
        /// <summary>
        /// Flags with a wait or a single solve that the branch stamps every time and doesn't ask about. They hold
        /// back the next time by way of whatever gets you the thing to hand in: with the thing in your pack,
        /// they hold nothing back.
        /// </summary>
        public string[] Stamp = NoFlags;
        /// <summary>Flags that must be holding you back: the mark of a first time already had.</summary>
        public string[] Held = NoFlags;
        /// <summary>The quests of the table that lead to this branch (their ids).</summary>
        public int[] Quests = new int[0];
    }

    /// <summary>One pick: what an NPC pays, as a share of a level, for a thing handed over or for being talked to.</summary>
    public sealed class XpPick
    {
        public int Id;                  // 1, 2, 3 ... in the order of the table
        /// <summary>D a daily, W a weekly, S one to save for the top level, O once, F one to farm.</summary>
        public char Tier = 'F';
        public int Timer;               // the longest wait of the flags that hold a branch back, in seconds; 0 = none
        public bool Give;               // something is handed over (else: the NPC is talked to)
        public int[] Items = new int[0];                // what to hand over: weenie class ids
        public string[] ItemNames = new string[0];
        /// <summary>The timers the reward itself starts: the tracker puts a star on them.</summary>
        public string[] Flags = XpBranch.NoFlags;
        public string Name = "";        // "Old Medal for Quartermaster"
        public XpBranch[] Branches = new XpBranch[0];   // the best share first
        internal string Key = "";       // the name, lower case, punctuation stripped: what a hidden pick is kept by
        internal string Hay = "";       // the same with everything else it can be found by: its NPCs, its things, its flags, its quests
    }

    public sealed class XpTable
    {
        static readonly XpPick[] None = new XpPick[0];
        public readonly List<XpPick> All = new List<XpPick>();
        readonly Dictionary<string, List<XpPick>> starred = new Dictionary<string, List<XpPick>>(StringComparer.Ordinal);

        /// <summary>The head of the gzipped quest table. Stops reading where the picks end.</summary>
        public static XpTable LoadGzipHead(Stream gz)
        {
            using (GZipStream z = new GZipStream(gz, CompressionMode.Decompress))
            using (StreamReader r = new StreamReader(z, Encoding.UTF8))
                return Parse(r);
        }

        /// <summary>
        /// Reads the "X" rows and their "B" rows. Comments and the flag rows before them are passed over; the
        /// first row of another kind ends it. A pick that can't be read, or has no branch that can, is left out.
        /// </summary>
        public static XpTable Parse(TextReader r)
        {
            XpTable t = new XpTable();
            XpPick pick = null;
            List<XpBranch> branches = new List<XpBranch>();
            CultureInfo inv = CultureInfo.InvariantCulture;
            string line;
            while ((line = r.ReadLine()) != null)
            {
                if (line.Length == 0 || line[0] == '#') continue;
                if (line.Length < 2 || line[1] != '\t') break;
                if (line[0] == 'F') continue;
                if (line[0] != 'X' && line[0] != 'B') break;
                string[] f = line.Split('\t');
                if (line[0] == 'X')
                {
                    t.Close(pick, branches);
                    pick = ReadPick(f, inv);
                }
                else if (pick != null)
                {
                    XpBranch b = ReadBranch(f, inv);
                    if (b != null) branches.Add(b);
                }
            }
            t.Close(pick, branches);
            return t;
        }

        void Close(XpPick pick, List<XpBranch> branches)
        {
            if (pick != null && branches.Count > 0)
            {
                pick.Branches = branches.ToArray();
                pick.Id = All.Count + 1;
                All.Add(pick);
                foreach (string flag in pick.Flags)
                {
                    List<XpPick> mine;
                    if (!starred.TryGetValue(flag, out mine)) starred[flag] = mine = new List<XpPick>();
                    mine.Add(pick);
                }
            }
            branches.Clear();
        }

        /// <summary>X, kind, timer, how, things, flags, name, and (from the builder of 1.13 on) more words to find it by.</summary>
        static XpPick ReadPick(string[] f, CultureInfo inv)
        {
            if (f.Length < 7 || f[1].Length != 1 || "DWSOF".IndexOf(f[1][0]) < 0 || (f[3] != "g" && f[3] != "t") || f[6].Trim().Length == 0) return null;
            XpPick p = new XpPick();
            p.Tier = f[1][0];
            if (!int.TryParse(f[2], NumberStyles.None, inv, out p.Timer)) return null;
            p.Give = f[3] == "g";
            List<int> items = new List<int>();
            List<string> names = new List<string>();
            foreach (string part in f[4].Split(';'))
            {
                int colon = part.IndexOf(':'), id;
                if (colon < 1 || !int.TryParse(part.Substring(0, colon), NumberStyles.None, inv, out id) || id < 1) continue;
                items.Add(id);
                names.Add(part.Substring(colon + 1).Trim());
            }
            if (p.Give && items.Count == 0) return null;
            p.Items = items.ToArray();
            p.ItemNames = names.ToArray();
            p.Flags = Flags(f[5]);
            p.Name = f[6].Trim();
            p.Key = PlaceTable.Normalize(p.Name);
            p.Hay = p.Key + " | " + PlaceTable.Normalize(string.Join(" ", p.ItemNames) + " " + (f.Length > 7 ? f[7] : ""));
            return p;
        }

        /// <summary>B, share, most, least, need, level, maxlevel, open, stamp, held, quests.</summary>
        static XpBranch ReadBranch(string[] f, CultureInfo inv)
        {
            if (f.Length < 11) return null;
            XpBranch b = new XpBranch();
            if (!double.TryParse(f[1], NumberStyles.Float, inv, out b.Share) || !(b.Share > 0) || double.IsInfinity(b.Share)) return null;
            if (!long.TryParse(f[2], NumberStyles.None, inv, out b.Most) || !long.TryParse(f[3], NumberStyles.None, inv, out b.Least)) return null;
            if (!int.TryParse(f[4], NumberStyles.None, inv, out b.Need) || !int.TryParse(f[5], NumberStyles.None, inv, out b.MinLevel)
                || !int.TryParse(f[6], NumberStyles.None, inv, out b.MaxLevel)) return null;
            b.Open = Flags(f[7]);
            b.Stamp = Flags(f[8]);
            b.Held = Flags(f[9]);
            List<int> quests = new List<int>();
            foreach (string part in f[10].Split(','))
            {
                int id;
                if (int.TryParse(part, NumberStyles.None, inv, out id) && id > 0 && !quests.Contains(id)) quests.Add(id);
            }
            b.Quests = quests.ToArray();
            return b;
        }

        static string[] Flags(string list)
        {
            List<string> flags = new List<string>();
            foreach (string part in list.Split(','))
            {
                string flag = part.Trim().ToLowerInvariant();
                if (flag.Length > 0 && !flags.Contains(flag)) flags.Add(flag);
            }
            return flags.Count == 0 ? XpBranch.NoFlags : flags.ToArray();
        }

        /// <summary>The picks whose reward starts this timer. Never null.</summary>
        public IList<XpPick> Starred(string flag)
        {
            List<XpPick> mine;
            return flag != null && starred.TryGetValue(flag, out mine) ? (IList<XpPick>)mine : None;
        }

        /// <summary>
        /// The picks that have every word of the text, in the order of the table. In their name, or (anywhere)
        /// in whatever else they can be found by: an NPC the name leaves out, a thing, a flag, a quest's name.
        /// Where some have all the words in their name, those are the ones.
        /// </summary>
        public List<XpPick> Find(string text, bool anywhere)
        {
            List<XpPick> named = new List<XpPick>(), other = new List<XpPick>();
            string q = PlaceTable.Normalize(text);
            if (q.Length == 0) return named;
            string[] words = q.Split(' ');
            foreach (XpPick p in All)
            {
                bool inName = true, inAll = true;
                foreach (string w in words)
                {
                    if (p.Key.IndexOf(w, StringComparison.Ordinal) < 0) inName = false;
                    if (p.Hay.IndexOf(w, StringComparison.Ordinal) < 0) { inAll = false; break; }
                }
                if (inName && inAll) named.Add(p);
                else if (inAll) other.Add(p);
            }
            return named.Count > 0 || !anywhere ? named : other;
        }
    }

    /// <summary>What one pick is to one character right now.</summary>
    public sealed class XpLook
    {
        public XpPick Pick;
        public int State;               // XpRules.Open, Waiting, Level, Done or Hidden
        /// <summary>The branch it goes by: the best one open, else the best one waiting; null when there is none.</summary>
        public XpBranch Branch;
        /// <summary>
        /// What it pays at the character's level. Low is below High when the table can't tell which of several
        /// branches the server will take (the first time or a later one, a full run or half of one, the dice).
        /// </summary>
        public long Low, High;
        public long ReadyAt;            // Waiting: when the wait is over (Unix seconds, UTC)
        public int Have;                // how many of its thing are in the pack, as far as that is known
        public bool InPack;             // enough of them for an open branch
        public int FromLevel;           // Level: the level it opens at; 0 = the character is past it
    }

    /// <summary>The sums, and the rules that say what a pick is to a character.</summary>
    public static class XpRules
    {
        public const int Open = 0, Waiting = 1, Level = 2, Done = 3, Hidden = 4;
        const int Skip = -1;            // a branch for a later time: the first time is still to come

        /// <summary>A flag of the character's own list, by its name; null when it isn't on the list.</summary>
        public delegate QuestFlag FlagSource(string key);

        /// <summary>
        /// What a branch pays at a level: the server's own sum (Player.GrantLevelProportionalXp). The share of
        /// what the level takes, rounded, then the bounds; a bonus (percent on top of all quest experience) last.
        /// </summary>
        public static long At(XpBranch b, int level, int bonus)
        {
            double xp = Math.Round(LevelMath.Cost(level) * b.Share);
            if (b.Most > 0 && xp > b.Most) xp = b.Most;
            if (b.Least > 0 && xp < b.Least) xp = b.Least;
            if (bonus > 0) xp = Math.Round(xp * (100 + bonus) / 100.0);
            return (long)xp;
        }

        /// <summary>
        /// Does a flag hold its quest back? The server's own test (EmoteManager, InqQuest): it is on the list,
        /// and its solves are used up or its wait is still running.
        /// </summary>
        public static bool Holds(QuestFlag f, long utc)
        {
            return f != null && (TrackRules.Spent(f) || (f.Delta > 0 && f.Last + f.Delta > utc));
        }

        /// <summary>
        /// One branch: Open, Waiting (until says how long) or Done; Skip for one that only pays after a first
        /// time that is still to come. carried: the thing it takes is in the pack already, so what its last
        /// hand-in stamped no longer matters.
        /// </summary>
        static int StateOf(XpBranch b, bool carried, FlagSource flags, long utc, out long until)
        {
            until = 0;
            foreach (string key in b.Held)
                if (!Holds(flags(key), utc)) return Skip;
            bool gone = false;
            foreach (string key in b.Open) gone |= Blocks(flags(key), utc, ref until);
            if (!carried)
                foreach (string key in b.Stamp) gone |= Blocks(flags(key), utc, ref until);
            return gone ? Done : until > 0 ? Waiting : Open;
        }

        /// <summary>True when the flag holds back for good (its solves are used up). A wait still running moves until out to its end.</summary>
        static bool Blocks(QuestFlag f, long utc, ref long until)
        {
            if (f == null) return false;
            if (TrackRules.Spent(f)) return true;
            long ready = f.Delta > 0 ? f.Last + f.Delta : 0;
            if (ready > utc && ready > until) until = ready;
            return false;
        }

        static bool Covers(string[] all, string[] some)
        {
            foreach (string flag in some)
                if (Array.IndexOf(all, flag) < 0) return false;
            return true;
        }

        /// <summary>
        /// What a pick is to a character. level: 0 = not known (no level limit is applied, and the sums are done
        /// for level 1). have: how many of the pick's thing are in the pack (0 when that isn't known).
        /// Open when a branch is; else Waiting when one will be; else Level when a level limit is all that is
        /// in the way; else Done.
        /// </summary>
        public static XpLook Look(XpPick p, int level, int bonus, long utc, FlagSource flags, int have)
        {
            XpLook look = new XpLook();
            look.Pick = p;
            look.Have = have;
            List<XpBranch> open = new List<XpBranch>(), waiting = new List<XpBranch>();
            List<long> untils = new List<long>();
            bool limited = false;
            int from = 0;
            foreach (XpBranch b in p.Branches)
            {
                if (level > 0 && b.MinLevel > 0 && level < b.MinLevel)
                {
                    limited = true;
                    if (from == 0 || b.MinLevel < from) from = b.MinLevel;
                    continue;
                }
                if (level > 0 && b.MaxLevel > 0 && level > b.MaxLevel) { limited = true; continue; }
                long until;
                int state = StateOf(b, p.Give && b.Need > 0 && have >= b.Need, flags, utc, out until);
                if (state == Open) open.Add(b);
                else if (state == Waiting) { waiting.Add(b); untils.Add(until); }
            }
            if (open.Count > 0)
            {
                // with the thing in the pack, what counts is what that many of it get
                List<XpBranch> carried = new List<XpBranch>();
                if (p.Give && have > 0)
                    foreach (XpBranch b in open)
                        if (b.Need > 0 && have >= b.Need) carried.Add(b);
                look.InPack = carried.Count > 0;
                look.State = Open;
                Best(look.InPack ? carried : open, null, level, bonus, look);
            }
            else if (waiting.Count > 0)
            {
                look.State = Waiting;
                Best(waiting, untils, level, bonus, look);
            }
            else if (limited)
            {
                look.State = Level;
                look.FromLevel = from;
            }
            else look.State = Done;
            return look;
        }

        /// <summary>
        /// The best of some branches, into the look. Another of them that pays less and asks about every flag the
        /// best one asks about (and takes as many of the thing) may be the one the server goes by: then Low is
        /// what that one pays. A branch that asks about fewer flags is what is left when the best one is closed.
        /// untils: when each of them is over its wait (null: they are open); the best of two that pay the same
        /// is the one that is ready first.
        /// </summary>
        static void Best(List<XpBranch> some, List<long> untils, int level, int bonus, XpLook look)
        {
            int best = 0;
            long top = -1;
            for (int i = 0; i < some.Count; i++)
            {
                long xp = At(some[i], level, bonus);
                if (xp > top || (xp == top && untils != null && untils[i] < untils[best])) { best = i; top = xp; }
            }
            look.Branch = some[best];
            look.High = look.Low = top;
            look.ReadyAt = untils != null ? untils[best] : 0;
            for (int i = 0; i < some.Count; i++)
            {
                if (i == best || some[i].Need != some[best].Need || !Covers(some[i].Open, some[best].Open)) continue;
                long xp = At(some[i], level, bonus);
                if (xp < look.Low) look.Low = xp;
            }
        }

        /// <summary>
        /// A pick with only the branches that go by one flag: the ones that ask about it or stamp it. For the
        /// tracker, which says on a timer's row what that timer's own reward pays.
        /// </summary>
        public static XpPick Part(XpPick p, string flag)
        {
            List<XpBranch> mine = new List<XpBranch>();
            foreach (XpBranch b in p.Branches)
                if (Array.IndexOf(b.Open, flag) >= 0 || Array.IndexOf(b.Stamp, flag) >= 0) mine.Add(b);
            if (mine.Count == p.Branches.Length) return p;
            XpPick part = new XpPick();
            part.Id = p.Id;
            part.Tier = p.Tier;
            part.Timer = p.Timer;
            part.Give = p.Give;
            part.Items = p.Items;
            part.ItemNames = p.ItemNames;
            part.Flags = p.Flags;
            part.Name = p.Name;
            part.Key = p.Key;
            part.Branches = mine.ToArray();
            return part;
        }

        /// <summary>Does what the best branch pays still grow between this level and the top? Then it is one to keep for later.</summary>
        public static bool Grows(XpBranch b, int level)
        {
            return b != null && At(b, LevelMath.Top - 1, 0) > At(b, level, 0);
        }

        /// <summary>"1.18B", "344M", "12.5M", "1.49M", "903K", "512": three figures, rounded.</summary>
        public static string Short(long xp)
        {
            if (xp < 0) xp = 0;
            if (xp >= 999500000L) return Scaled(xp, 1000000000L, 100, "B");
            if (xp >= 99950000L) return Scaled(xp, 1000000L, 1, "M");
            if (xp >= 9995000L) return Scaled(xp, 1000000L, 10, "M");
            if (xp >= 999500L) return Scaled(xp, 1000000L, 100, "M");
            if (xp >= 1000L) return Scaled(xp, 1000L, 1, "K");
            return xp.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>xp / unit with as many decimals as scale has zeros, half a step going up.</summary>
        static string Scaled(long xp, long unit, int scale, string suffix)
        {
            long n = (xp * scale + unit / 2) / unit;
            string whole = (n / scale).ToString(CultureInfo.InvariantCulture);
            if (scale == 1) return whole + suffix;
            return whole + "." + (n % scale).ToString(scale == 100 ? "00" : "0", CultureInfo.InvariantCulture) + suffix;
        }

        /// <summary>"596M", or "147M to 344M" where the table can't tell which.</summary>
        public static string Range(XpLook look)
        {
            return look.High > look.Low ? Short(look.Low) + " to " + Short(look.High) : Short(look.Low);
        }

        /// <summary>The same for a narrow column: "596M", "147M+".</summary>
        public static string Brief(XpLook look)
        {
            return Short(look.Low) + (look.High > look.Low ? "+" : "");
        }

        /// <summary>"30%", "12.5%", "400%".</summary>
        public static string Percent(double share)
        {
            return (share * 100.0).ToString("0.###", CultureInfo.InvariantCulture) + "%";
        }
    }
}
