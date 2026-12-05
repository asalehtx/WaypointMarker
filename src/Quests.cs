// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// Quests.cs - the quest table (res/quests.tsv.gz, made by tools/build_quests.py from the ACE world database)
// and the search over it. No Decal types, so it runs in the offline tests.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace WaypointMarker
{
    /// <summary>One place a quest step can be done at.</summary>
    public sealed class QuestSpot
    {
        public AcPos Pos;
        public bool HasZ = true;        // false = a wilderness spawn area: the data has no height for it
        public int Count = 1;           // how many of the thing are around there (1 for an NPC)
        public string Name = "";        // what stands there
    }

    public sealed class QuestStep
    {
        /// <summary>
        /// T talk to / use an NPC, G give or show an item, K kill for a kill task, L loot from a monster, P pick up,
        /// C open a chest, B buy, U use an object, E walk through a portal, D kill one monster, M make by combining,
        /// N nowhere to go (have something, be something).
        /// </summary>
        public char Kind = 'N';
        public int Count;               // how many (0 = not counted)
        public int Item;                // weenie class id to look for in the pack (0 = none)
        public string ItemName = "";
        public string Text = "";        // "Kill 25 Polar Ursuin"
        public string Say = "";         // a piece of what the game says when it is done ("" = not known)
        public string[] Names = new string[0];          // the things it is done at
        public QuestSpot[] Spots = new QuestSpot[0];    // where they stand

        /// <summary>Getting an item: done when it is in your pack.</summary>
        public bool WantsItem { get { return Item != 0 && (Kind == 'L' || Kind == 'P' || Kind == 'C' || Kind == 'B' || Kind == 'M' || Kind == 'N'); } }
        public int Need { get { return Count > 0 ? Count : 1; } }
    }

    public sealed class Quest
    {
        public int Id;
        public string Name = "";
        public char Kind = 'g';         // k kill task, g hand-in, t task from an NPC, o an object in the world
        public bool Cut;                // the chain was longer than the table follows: earlier steps may be missing
        public bool Holes;              // a step the data can't place
        public int MinLevel, MaxLevel;  // 0 = none
        public int Repeat;              // seconds until it can be done again; 0 = any time, -1 = once
        public string Reward = "";
        public QuestStep[] Steps = new QuestStep[0];
        internal string NameKey = "";   // the name, lower case, punctuation stripped
        internal string Hay = "";       // everything it can be found by, the same way
        int level = -1;                 // worked out the first time it is asked for

        /// <summary>
        /// The level the quest is for (1.12): the higher of the level its NPC asks for and the level its
        /// experience is sized for (LevelMath.OfReward). 0 = the table has nothing to go by.
        /// </summary>
        public int Level
        {
            get
            {
                if (level < 0) level = Math.Max(MinLevel, LevelMath.OfReward(Reward));
                return level;
            }
        }
    }

    /// <summary>
    /// What a level takes, and the level a reward is sized for (1.12). The experience a character has in all at
    /// a level follows (level + 5)^5 / 9 - 864: 0 at level 1, 4,452,737,184 at 127, 191,226,310,247 at 275,
    /// which is what the game's own table has there, to within a point.
    /// </summary>
    public static class LevelMath
    {
        public const int Top = 275;
        /// <summary>A reward of plain experience counts as sized for the highest level at which it is still this share of a level.</summary>
        public const double PlainShare = 0.25;

        public static double TotalXp(int level)
        {
            double b = level + 5;
            return b * b * b * b * b / 9.0 - 864.0;
        }

        /// <summary>The experience it takes to get from this level to the next (at the top level: what the last one took).</summary>
        public static double Cost(int level)
        {
            if (level < 1) level = 1;
            if (level > Top - 1) level = Top - 1;
            return TotalXp(level + 1) - TotalXp(level);
        }

        /// <summary>The highest level at which this much experience is still that share of a level: 1 to 275.</summary>
        public static int LevelFor(double xp, double share)
        {
            int level = 1;
            for (int l = 2; l <= Top; l++)
            {
                // (the server rounds a share of a level to whole points before it holds it against a cap)
                if (Math.Round(Cost(l) * share) > xp) break;
                level = l;
            }
            return level;
        }

        /// <summary>
        /// The level a reward is sized for, read from the words the table has for it. "25% of a level in xp (at
        /// most 903,479)": the highest level at which that cap is still 25% of a level. With no cap it pays its
        /// share at any level: the top level. "22,500,000 xp": the highest level at which that is still a
        /// quarter of a level. The highest of these where a reward has several; 0 where it has no experience.
        /// </summary>
        public static int OfReward(string reward)
        {
            int best = 0;
            if (string.IsNullOrEmpty(reward)) return 0;
            foreach (string raw in reward.Split(';'))
            {
                string term = raw.Trim();
                int level = 0;
                int share = term.IndexOf("% of a level in xp", StringComparison.Ordinal);
                if (share > 0)
                {
                    double percent;
                    if (!double.TryParse(term.Substring(0, share), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out percent) || percent <= 0) continue;
                    int cap = term.IndexOf("(at most ", share, StringComparison.Ordinal);
                    double most;
                    if (cap < 0) level = Top;
                    else if (Number(term.Substring(cap + 9).TrimEnd(')'), out most)) level = LevelFor(most, percent / 100.0);
                }
                else if (term.EndsWith(" xp", StringComparison.Ordinal))
                {
                    string n = term.Substring(0, term.Length - 3);
                    if (n.StartsWith("up to ", StringComparison.Ordinal)) n = n.Substring(6);
                    double xp;
                    if (Number(n, out xp)) level = LevelFor(xp, PlainShare);
                }
                if (level > best) best = level;
            }
            return best;
        }

        /// <summary>"22,500,000" as a number. Digits and commas only.</summary>
        static bool Number(string s, out double value)
        {
            value = 0;
            if (s.Length == 0) return false;
            foreach (char c in s)
            {
                if (c == ',') continue;
                if (c < '0' || c > '9') return false;
                value = value * 10 + (c - '0');
            }
            return true;
        }

        /// <summary>
        /// 1.15: the experience in a reward, in figures for a character of this level, and the rest of the
        /// reward apart from it. "15,000,000 xp; a title" is "15,000,000", and "a title" is the rest. A share of
        /// a level is worked out the way the server does it (XpRules.At): "25% of a level in xp (at most
        /// 164,500,000)" is "82,345,678 at level 126 (25% of a level, at most 164,500,000)"; with the level not
        /// known (0) it stays "25% of a level, at most 164,500,000". "up to 5,000 xp" is "up to 5,000". Several
        /// are joined by "and". bonus: percent on top of all quest experience, said after the figures it went
        /// into (", +12% counted"). "" when the reward has no experience that is a number ("skill xp" is none).
        /// </summary>
        public static string XpWords(string reward, int level, int bonus, out string rest)
        {
            rest = "";
            if (string.IsNullOrEmpty(reward)) return "";
            CultureInfo inv = CultureInfo.InvariantCulture;
            List<string> xp = new List<string>(), other = new List<string>();
            bool counted = false;
            foreach (string raw in reward.Split(';'))
            {
                string term = raw.Trim();
                if (term.Length == 0) continue;
                string words = null;
                int share = term.IndexOf("% of a level in xp", StringComparison.Ordinal);
                if (share > 0)
                {
                    string p = term.Substring(0, share);
                    int cap = term.IndexOf("(at most ", share, StringComparison.Ordinal);
                    double percent, most = 0;
                    bool capped = cap >= 0 && Number(term.Substring(cap + 9).TrimEnd(')'), out most);
                    if (double.TryParse(p, NumberStyles.AllowDecimalPoint, inv, out percent) && percent > 0 && (capped || cap < 0))
                    {
                        string what = p + "% of a level" + (capped ? ", at most " + Digits(most) : "");
                        if (level < 1) words = what;
                        else
                        {
                            XpBranch b = new XpBranch();
                            b.Share = percent / 100.0;
                            b.Most = (long)most;         // (0, no cap, where the reward names none)
                            words = Digits(XpRules.At(b, level, bonus)) + " at level " + level.ToString(inv) + " (" + what + ")";
                            counted = true;
                        }
                    }
                }
                else if (term.EndsWith(" xp", StringComparison.Ordinal))
                {
                    string figure = term.Substring(0, term.Length - 3);
                    bool upTo = figure.StartsWith("up to ", StringComparison.Ordinal);
                    if (upTo) figure = figure.Substring(6);
                    double n;
                    if (Number(figure, out n))
                    {
                        words = (upTo ? "up to " : "") + Digits(bonus > 0 ? Math.Round(n * (100 + bonus) / 100.0) : n);
                        counted = true;
                    }
                }
                if (words != null) xp.Add(words);
                else other.Add(term);
            }
            rest = string.Join("; ", other.ToArray());
            return string.Join(" and ", xp.ToArray()) + (counted && bonus > 0 ? ", +" + bonus.ToString(inv) + "% counted" : "");
        }

        /// <summary>82345678 as "82,345,678".</summary>
        static string Digits(double n) { return ((long)n).ToString("N0", CultureInfo.InvariantCulture); }
    }

    /// <summary>One quest a quest flag belongs to.</summary>
    public struct QuestTie
    {
        public int Quest;               // the quest's id in the table
        public int Step;                // the step the flag belongs to, counted from 1; 0 = the quest as a whole
    }

    /// <summary>
    /// Which of the server's quest flags belong to which quests: the rows that stand at the head of the quest
    /// table, read without the rest of it (a few thousandths of a second, where the whole table takes a
    /// quarter of one). The quest tracker goes by them: it reads your flags from /myquests, and these say which
    /// quest a flag's timer is the timer of.
    /// </summary>
    public sealed class QuestTies
    {
        /// <summary>
        /// The roles a flag can have for a quest. Timer: every way to the quest's reward stamps it, so while its
        /// wait runs the quest can't be done, and when it is over it can be done again. Mark: some ways to the
        /// reward stamp it and others don't, so its wait holds nothing back by itself; when it is over the quest
        /// is still the one to look at. Kills: a kill step's kills are counted on it. Thing: it is the flag of
        /// something a step is done at or gets (an item to pick up or loot, a chest, a portal), stamped by the
        /// server when you do; its wait is over when you can again. Needs: the quest asks you to have it (the
        /// member flag of a society).
        /// </summary>
        public const char Timer = 't', Mark = 'm', Kills = 'k', Thing = 's', Needs = 'n';

        static readonly QuestTie[] None = new QuestTie[0];
        static readonly string[] NoFlags = new string[0];
        readonly Dictionary<string, QuestTie[]> byFlag = new Dictionary<string, QuestTie[]>(StringComparer.Ordinal);   // role + flag
        readonly Dictionary<int, List<string>> timersOf = new Dictionary<int, List<string>>(), countersOf = new Dictionary<int, List<string>>(),
                                               marksOf = new Dictionary<int, List<string>>(), needsOf = new Dictionary<int, List<string>>();
        /// <summary>How many flags are tied to a quest as its timer, mark, kill counter or thing's flag.</summary>
        public int Flags;
        public int Rows;

        /// <summary>The head of the gzipped quest table. Stops reading where the flag rows end.</summary>
        public static QuestTies LoadGzipHead(Stream gz)
        {
            using (GZipStream z = new GZipStream(gz, CompressionMode.Decompress))
            using (StreamReader r = new StreamReader(z, Encoding.UTF8))
                return Parse(r);
        }

        /// <summary>Reads "F, flag, role, quests" rows up to the first row of another kind. Comments are passed over.</summary>
        public static QuestTies Parse(TextReader r)
        {
            QuestTies t = new QuestTies();
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
            CultureInfo inv = CultureInfo.InvariantCulture;
            string line;
            while ((line = r.ReadLine()) != null)
            {
                if (line.Length == 0 || line[0] == '#') continue;
                if (line[0] != 'F' || line.Length < 2 || line[1] != '\t') break;
                string[] f = line.Split('\t');
                if (f.Length < 4 || f[1].Length == 0 || f[2].Length != 1) continue;
                char role = f[2][0];
                if (role != Timer && role != Mark && role != Kills && role != Thing && role != Needs) continue;
                string flag = f[1].ToLowerInvariant();
                List<QuestTie> ties = new List<QuestTie>();
                foreach (string part in f[3].Split(','))
                {
                    int colon = part.IndexOf(':');
                    QuestTie tie = new QuestTie();
                    int step = 0;
                    if (!int.TryParse(colon < 0 ? part : part.Substring(0, colon), NumberStyles.None, inv, out tie.Quest) || tie.Quest < 1) continue;
                    if (colon >= 0 && (!int.TryParse(part.Substring(colon + 1), NumberStyles.None, inv, out step) || step < 1)) continue;
                    tie.Step = step;
                    bool twice = false;
                    foreach (QuestTie old in ties) if (old.Quest == tie.Quest) twice = true;
                    if (!twice) ties.Add(tie);
                }
                if (ties.Count == 0 || t.byFlag.ContainsKey(role + flag)) continue;
                t.byFlag[role + flag] = ties.ToArray();
                t.Rows++;
                if (role != Needs && !seen.ContainsKey(flag)) { seen[flag] = true; t.Flags++; }
                if (role == Timer) Note(t.timersOf, ties, flag);
                else if (role == Kills) Note(t.countersOf, ties, flag);
                else if (role == Needs) Note(t.needsOf, ties, flag);
                if (role == Timer || role == Mark) Note(t.marksOf, ties, flag);
            }
            return t;
        }

        static void Note(Dictionary<int, List<string>> flagsOf, List<QuestTie> ties, string flag)
        {
            foreach (QuestTie tie in ties)
            {
                List<string> mine;
                if (!flagsOf.TryGetValue(tie.Quest, out mine)) flagsOf[tie.Quest] = mine = new List<string>();
                mine.Add(flag);
            }
        }

        /// <summary>Every row: the role's letter and the flag's name in one string, and its quests. For the tests.</summary>
        internal IEnumerable<KeyValuePair<string, QuestTie[]>> All { get { return byFlag; } }

        /// <summary>The quests a flag belongs to in one role. Never null.</summary>
        public QuestTie[] Of(string flag, char role)
        {
            QuestTie[] ties;
            return flag != null && byFlag.TryGetValue(role + flag, out ties) ? ties : None;
        }

        /// <summary>The flags whose timers are a quest's own. Never null.</summary>
        public IList<string> TimersOf(int quest)
        {
            List<string> mine;
            return timersOf.TryGetValue(quest, out mine) ? (IList<string>)mine : NoFlags;
        }

        /// <summary>
        /// Every flag a way to the quest's reward stamps: its timers, and its marks as well. Never null. A quest
        /// with more than one is most often several tasks of one NPC that the table took together.
        /// </summary>
        public IList<string> MarksOf(int quest)
        {
            List<string> mine;
            return marksOf.TryGetValue(quest, out mine) ? (IList<string>)mine : NoFlags;
        }

        /// <summary>The flags a quest asks you to have. Never null.</summary>
        public IList<string> NeedsOf(int quest)
        {
            List<string> mine;
            return needsOf.TryGetValue(quest, out mine) ? (IList<string>)mine : NoFlags;
        }

        /// <summary>
        /// The flags a quest's kill steps count on. Never null. The server makes such a flag when the task is
        /// handed out and takes it away when the reward is given, so one that is there says the task is under way.
        /// </summary>
        public IList<string> CountersOf(int quest)
        {
            List<string> mine;
            return countersOf.TryGetValue(quest, out mine) ? (IList<string>)mine : NoFlags;
        }
    }

    public sealed class QuestHit
    {
        public Quest Quest;
        public int Tier;                // 0 the name itself, 1 the name starts with it, 2 all words in the name, 3 found elsewhere
        public int Step;                // the step to start it at, counted from 0; for a kill task from the tracker, its kill step
        /// <summary>
        /// 1.8: the kill counter (a flag on the tracker's list) whose row this quest was picked from; "" = none.
        /// While that counter is under way the quest starts at Step with the counter's count on it; once its
        /// kills are all counted, at the step after.
        /// </summary>
        public string Counter = "";
    }

    public sealed class QuestTable
    {
        public const int MaxSpots = 60; // per step

        public readonly List<Quest> All = new List<Quest>();
        public string Stamp = "";
        public int Things;              // NPCs, monsters, chests ... the table has places for

        public static QuestTable LoadGzip(Stream gz)
        {
            using (GZipStream z = new GZipStream(gz, CompressionMode.Decompress))
            using (StreamReader r = new StreamReader(z, Encoding.UTF8))
                return Parse(r);
        }

        sealed class Thing
        {
            public string Name = "";
            public readonly List<QuestSpot> Spots = new List<QuestSpot>();
        }

        public static QuestTable Parse(TextReader r)
        {
            QuestTable t = new QuestTable();
            Dictionary<int, Thing> things = new Dictionary<int, Thing>();
            Thing thing = null;
            Quest quest = null;
            List<QuestStep> steps = new List<QuestStep>();
            StringBuilder hay = new StringBuilder();
            string line;
            CultureInfo inv = CultureInfo.InvariantCulture;
            while ((line = r.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                if (line[0] == '#')
                {
                    if (t.Stamp.Length == 0) t.Stamp = line.Substring(1).Trim();
                    continue;
                }
                string[] f = line.Split('\t');
                try
                {
                    switch (f[0])
                    {
                        case "O":
                            if (f.Length < 3) break;
                            thing = new Thing();
                            thing.Name = f[2];
                            things[int.Parse(f[1], inv)] = thing;
                            break;
                        case "A":
                            {
                                if (f.Length < 6 || thing == null) break;
                                QuestSpot s = new QuestSpot();
                                s.HasZ = f[4] != "?";
                                s.Pos = new AcPos(uint.Parse(f[1], NumberStyles.HexNumber, inv), double.Parse(f[2], inv),
                                                  double.Parse(f[3], inv), s.HasZ ? double.Parse(f[4], inv) : 0.0);
                                s.Count = int.Parse(f[5], inv);
                                s.Name = thing.Name;
                                thing.Spots.Add(s);
                                break;
                            }
                        case "Q":
                            {
                                Close(t, quest, steps, hay);
                                quest = null;                  // a row that can't be read takes its steps with it
                                if (f.Length < 9) break;
                                Quest q = new Quest();
                                q.Id = int.Parse(f[1], inv);
                                q.Name = f[2];
                                q.Kind = f[3].Length > 0 ? f[3][0] : 'g';
                                q.Cut = f[3].Length > 1 && f[3].IndexOf('c', 1) > 0;
                                q.Holes = f[3].Length > 1 && f[3].IndexOf('h', 1) > 0;
                                q.MinLevel = int.Parse(f[4], inv);
                                q.MaxLevel = int.Parse(f[5], inv);
                                q.Repeat = int.Parse(f[6], inv);
                                q.Reward = f[7];
                                hay.Length = 0;
                                hay.Append(f[7]).Append(' ').Append(f[8]);
                                quest = q;
                                break;
                            }
                        case "S":
                            {
                                if (f.Length < 8 || quest == null) break;
                                QuestStep s = new QuestStep();
                                s.Kind = f[1].Length > 0 ? f[1][0] : 'N';
                                s.Count = int.Parse(f[2], inv);
                                s.Item = int.Parse(f[3], inv);
                                s.ItemName = f[4];
                                s.Text = f[5];
                                s.Say = f[6];
                                List<string> names = new List<string>();
                                List<QuestSpot> spots = new List<QuestSpot>();
                                if (f[7].Length > 0)
                                {
                                    foreach (string id in f[7].Split(','))
                                    {
                                        Thing th;
                                        int n;
                                        if (!int.TryParse(id, NumberStyles.Integer, inv, out n) || !things.TryGetValue(n, out th)) continue;
                                        if (!names.Contains(th.Name)) names.Add(th.Name);
                                        foreach (QuestSpot sp in th.Spots)
                                            if (spots.Count < MaxSpots) spots.Add(sp);
                                    }
                                }
                                s.Names = names.ToArray();
                                s.Spots = spots.ToArray();
                                steps.Add(s);
                                hay.Append(' ').Append(s.Text);
                                break;
                            }
                    }
                }
                catch (FormatException) { }
                catch (OverflowException) { }
            }
            Close(t, quest, steps, hay);
            t.Things = things.Count;
            return t;
        }

        static void Close(QuestTable t, Quest quest, List<QuestStep> steps, StringBuilder hay)
        {
            if (quest != null && steps.Count > 0)
            {
                quest.Steps = steps.ToArray();
                quest.NameKey = PlaceTable.Normalize(quest.Name);
                quest.Hay = quest.NameKey + " | " + PlaceTable.Normalize(hay.ToString());
                t.All.Add(quest);
            }
            steps.Clear();
        }

        public Quest ById(int id)
        {
            // ids run 1, 2, 3 ... in the order of the file
            if (id >= 1 && id <= All.Count && All[id - 1].Id == id) return All[id - 1];
            foreach (Quest q in All) if (q.Id == id) return q;
            return null;
        }

        public Quest ByName(string name)
        {
            foreach (Quest q in All)
                if (string.Equals(q.Name, name, StringComparison.OrdinalIgnoreCase)) return q;
            return null;
        }

        /// <summary>
        /// Quests that have every word of the text somewhere: in the name, the reward, a step. Best first: the name
        /// itself, names that start with it, names with all the words, then the rest; by name within each.
        /// </summary>
        public List<QuestHit> Find(string text, int max, out int total)
        {
            List<QuestHit> hits = new List<QuestHit>();
            total = 0;
            string q = PlaceTable.Normalize(text);
            if (q.Length == 0) return hits;
            string[] words = q.Split(' ');
            foreach (Quest quest in All)
            {
                bool all = true, inName = true;
                foreach (string w in words)
                {
                    if (quest.Hay.IndexOf(w, StringComparison.Ordinal) < 0) { all = false; break; }
                    if (quest.NameKey.IndexOf(w, StringComparison.Ordinal) < 0) inName = false;
                }
                if (!all) continue;
                QuestHit h = new QuestHit();
                h.Quest = quest;
                h.Tier = quest.NameKey == q ? 0 : quest.NameKey.StartsWith(q, StringComparison.Ordinal) ? 1 : inName ? 2 : 3;
                hits.Add(h);
            }
            total = hits.Count;
            hits.Sort(delegate(QuestHit a, QuestHit b)
            {
                if (a.Tier != b.Tier) return a.Tier.CompareTo(b.Tier);
                int c = string.CompareOrdinal(a.Quest.NameKey, b.Quest.NameKey);
                return c != 0 ? c : a.Quest.Id.CompareTo(b.Quest.Id);
            });
            if (hits.Count > max) hits.RemoveRange(max, hits.Count - max);
            return hits;
        }
    }
}
