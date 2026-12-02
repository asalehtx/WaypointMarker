// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// Tracker.cs - the quest tracker's data: what the server's /myquests command prints for this character.
//
// One line of it (ACE's format, which follows GDLE's so that plugins can read both):
//     aerbaxcompletedwait - 3 solves (1764470000)"Players wait time to receive rewards for Aerbax Citadel" -1 72000
// the flag's name, how often it was solved, when last (Unix seconds), the server's description of it, how
// often it may be solved (-1 = no limit) and how many seconds have to pass between two solves.
// For a kill task the "solves" are the kills so far and the limit is the number to kill.
//
// Nothing in this file knows about Decal, the window or the engine. The engine's half is EngineTracker.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace WaypointMarker
{
    /// <summary>The tracker's three tabs, in their order in the window.</summary>
    public enum TrackKind { Timed = 0, KillTask = 1, Once = 2 }

    /// <summary>One quest flag of this character: one line of /myquests.</summary>
    public sealed class QuestFlag
    {
        public string Key = "";         // the flag's name as the server prints it (lower case, one word)
        public string Message = "";     // the server's description of the flag
        public int Solves;              // times solved; for a kill task, the kills so far
        public int Max = -1;            // how often it may be solved, -1 = no limit; for a kill task, the kills needed
        public long Delta;              // seconds that have to pass between two solves, 0 = none
        public long Last;               // when it was last solved: Unix seconds, UTC
        public TrackKind Kind;          // which tab it belongs on
        public string Name = "";        // what the lists call it: the description, or the key where that says more
        internal string Hay = "";       // lower case, key and description: what a search looks through
    }

    /// <summary>Reading a /myquests line, sorting flags into the three tabs, and putting a flag's state in words.</summary>
    public static class TrackRules
    {
        public static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public const int Plain = 0, Good = 1;       // a row's tone: good = there is something to do (ready, complete)

        internal delegate DateTime LocalTime(DateTime utc);
        /// <summary>UTC to the clock on the wall. The tests swap in a fixed zone.</summary>
        internal static LocalTime Local = delegate(DateTime utc) { return utc.ToLocalTime(); };

        // ------------------------------------------------------------------ reading a line

        /// <summary>
        /// Is this a line of /myquests? Players can't make one up: whatever a player says, tells or emotes
        /// reaches chat with a name and a space in front, and a flag's name is one word followed by " - ".
        /// (An emote that begins with " - 5 solves" would pass as a flag named after its player. A listing of
        /// a line or two never replaces a longer one, so that can add a row and nothing more.)
        /// </summary>
        public static bool Parse(string line, out QuestFlag flag)
        {
            flag = null;
            if (line == null) return false;
            string s = line.Trim();
            int dash = s.IndexOf(" - ", StringComparison.Ordinal);
            if (dash <= 0) return false;
            string key = s.Substring(0, dash);
            foreach (char c in key) if (c == ' ' || c == '\t' || c == '"' || c == '[' || c == ']') return false;
            int i = dash + 3;
            long solves, last, delta;
            if (!Digits(s, ref i, out solves) || !Skip(s, ref i, " solves (") || !Digits(s, ref i, out last)
                || !Skip(s, ref i, ")\"")) return false;
            // the description may hold anything, quote marks too: the two numbers are read from the line's end
            int end = s.LastIndexOf('"');
            if (end < i) return false;
            string[] tail = s.Substring(end + 1).Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            int max;
            if (tail.Length != 2
                || !int.TryParse(tail[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out max)
                || !long.TryParse(tail[1], NumberStyles.None, CultureInfo.InvariantCulture, out delta)) return false;

            QuestFlag f = new QuestFlag();
            f.Key = key.ToLowerInvariant();
            f.Message = s.Substring(i, end - i).Trim();
            f.Solves = solves > int.MaxValue ? int.MaxValue : (int)solves;
            f.Last = last;
            f.Max = max;
            f.Delta = delta;
            f.Kind = KindOf(f);
            flag = f;
            return true;
        }

        static bool Digits(string s, ref int i, out long value)
        {
            value = 0;
            int start = i;
            while (i < s.Length && s[i] >= '0' && s[i] <= '9' && i - start < 18) value = value * 10 + (s[i++] - '0');
            return i > start;
        }

        static bool Skip(string s, ref int i, string what)
        {
            if (string.CompareOrdinal(s, i, what, 0, what.Length) != 0) return false;
            i += what.Length;
            return true;
        }

        // ------------------------------------------------------------------ which tab

        /// <summary>
        /// KillTask: a counter of kills. Timed: anything that can be done again, with a wait or without.
        /// Once: anything with an end to it, done one time or a set number of times.
        /// </summary>
        public static TrackKind KindOf(QuestFlag f)
        {
            if (CountsKills(f)) return TrackKind.KillTask;
            if (f.Max < 0) return TrackKind.Timed;                   // no limit
            if (f.Delta > 0 && f.Max > 1) return TrackKind.Timed;    // a wait between solves, up to a limit
            return TrackKind.Once;
        }

        // A flag of a kill task that isn't its counter: "killtasksoldiercompleted", "...started", "...wait".
        static readonly string[] Marks = { "completed", "complete", "done", "finished", "started", "start", "wait", "timer", "flag", "access" };

        /// <summary>
        /// A kill counter has no wait of its own (the wait is another flag, and that one is a timer), and its
        /// name or description says what it counts. Checked against the 4,237 flags of the stock database:
        /// 180 of the 181 flags that creatures count their deaths on come out as kill counters.
        /// </summary>
        static bool CountsKills(QuestFlag f)
        {
            if (f.Delta != 0) return false;
            string k = f.Key, m = f.Message.ToLowerInvariant();
            string bare = k.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', '_', '-');
            bool task = k.IndexOf("killtask", StringComparison.Ordinal) >= 0 || k.IndexOf("killcount", StringComparison.Ordinal) >= 0
                || k.IndexOf("bosskill", StringComparison.Ordinal) >= 0 || m.IndexOf("kill task", StringComparison.Ordinal) >= 0
                || m.IndexOf("kill count", StringComparison.Ordinal) >= 0;
            if (f.Max == 1)
            {
                // one kill to make: a boss task. But most one-solve flags with "kill" in them only mark something.
                if (!task) return false;
                foreach (string mark in Marks) if (bare.EndsWith(mark, StringComparison.Ordinal)) return false;
                return true;
            }
            return task || k.IndexOf("killed", StringComparison.Ordinal) >= 0 || k.IndexOf("killer", StringComparison.Ordinal) >= 0
                || bare.EndsWith("kills", StringComparison.Ordinal) || k.IndexOf("slayerquest", StringComparison.Ordinal) >= 0
                || (k.IndexOf("totalgolem", StringComparison.Ordinal) >= 0 && bare.EndsWith("dead", StringComparison.Ordinal));
        }

        // ------------------------------------------------------------------ what to call it

        static readonly string[] Leads = { "Player has ", "Players ", "Player ", "You have ", "You've " };
        static readonly string[] Empty = {
            "quest timer", "quest counter", "kill counter", "kill count", "kill task timer", "timer", "counter", "tbd",
            "this quest flag is obsolete.", "unused questflag",
        };

        /// <summary>The server's description without the "Player has " half of them begin with.</summary>
        public static string Tidy(string message)
        {
            string m = (message ?? "").Trim();
            foreach (string lead in Leads)
                if (m.StartsWith(lead, StringComparison.OrdinalIgnoreCase))
                {
                    string rest = m.Substring(lead.Length).TrimStart();
                    if (rest.Length < 4) break;                 // "Player has it": what would be left says nothing
                    return char.ToUpperInvariant(rest[0]) + rest.Substring(1);
                }
            return m;
        }

        /// <summary>A description that tells one flag from no other: "quest timer" is what 348 stock flags are called.</summary>
        public static bool SaysNothing(string description)
        {
            string d = (description ?? "").Trim().ToLowerInvariant();
            if (d.Length == 0) return true;
            foreach (string e in Empty) if (d == e) return true;
            return false;
        }

        // ------------------------------------------------------------------ its state, in words

        /// <summary>When a timed flag can be solved again (Unix seconds); 0 when it has no wait.</summary>
        public static long ReadyAt(QuestFlag f)
        {
            return f.Delta > 0 ? f.Last + f.Delta : 0;
        }

        /// <summary>No more solves to be had: the limit is reached. (The server's own test, QuestManager.IsMaxSolves.)</summary>
        public static bool Spent(QuestFlag f)
        {
            return f.Max > -1 && f.Solves >= f.Max;
        }

        /// <summary>Are a kill task's kills all counted? Then what is left of it is the way back to its NPC.</summary>
        public static bool KillsDone(QuestFlag f)
        {
            return f.Max > 0 && f.Solves >= f.Max;
        }

        /// <summary>
        /// Some flags are no counts but sets of marks: the server keeps one bit for each thing done (which of
        /// the brokers' contracts, which of the markers found), and such a flag's "most solves" is every bit
        /// set: 1,023, 65,535, 2,097,151. "960 of 2,097,151" says nothing; "4 of 21" does: four marks set out
        /// of twenty-one. This is how many marks a flag has room for, 0 for a flag that counts.
        /// A limit of all ones from 1,023 up is taken for one (every such flag of the stock data is); below
        /// that, 7 or 63 can just as well be a count, so the flag has to say "bit" in its name or description.
        /// </summary>
        public static int MarkRoom(QuestFlag f)
        {
            if (f.Max < 3) return 0;
            long top = (long)f.Max + 1;
            if ((top & (top - 1)) != 0) top++;              // 2,097,150 too: every bit but the lowest
            if ((top & (top - 1)) != 0) return 0;
            if (f.Max < 1023 && f.Key.IndexOf("bit", StringComparison.Ordinal) < 0
                && f.Message.IndexOf("bit", StringComparison.OrdinalIgnoreCase) < 0) return 0;
            return Ones(f.Max);
        }

        /// <summary>How many of its marks a flag has set.</summary>
        public static int MarksSet(QuestFlag f)
        {
            return Ones(f.Solves & f.Max);
        }

        static int Ones(int n)
        {
            int ones = 0;
            for (uint u = (uint)n; u != 0; u >>= 1) ones += (int)(u & 1);
            return ones;
        }

        /// <summary>A limit so high that it is none: "3 of 9,999,999" is three, counted.</summary>
        public const int NoLimitFrom = 1000000;

        /// <summary>Timed and waiting: the seconds left. 0 = ready, or not a thing that waits.</summary>
        public static long Left(QuestFlag f, long now)
        {
            if (f.Kind != TrackKind.Timed || Spent(f) || f.Delta <= 0) return 0;
            long left = f.Last + f.Delta - now;
            return left > 0 ? left : 0;
        }

        /// <summary>The two columns after the name: the status, and the time left or the count where there is one.</summary>
        public static void Describe(QuestFlag f, long now, out string status, out string detail, out int tone)
        {
            tone = Plain;
            detail = "";
            switch (f.Kind)
            {
                case TrackKind.KillTask:
                    if (f.Max > 0)
                    {
                        detail = Count(f.Solves) + " of " + Count(f.Max);
                        if (f.Solves >= f.Max) { status = "Complete"; tone = Good; }
                        else status = "In progress";
                    }
                    else
                    {
                        status = "Counting";
                        detail = Count(f.Solves) + (f.Solves == 1 ? " kill" : " kills");
                    }
                    return;
                case TrackKind.Once:
                    int room = MarkRoom(f);
                    if (room > 0)
                    {
                        int set = MarksSet(f);
                        status = set >= room ? "Done" : "In progress";
                        detail = Count(set) + " of " + Count(room);
                    }
                    else if (f.Max >= NoLimitFrom)
                    {
                        status = "Counting";
                        detail = Count(f.Solves) + (f.Solves == 1 ? " time" : " times");
                    }
                    else if (f.Max > 1)
                    {
                        status = f.Solves >= f.Max ? "Done" : "In progress";
                        detail = Count(f.Solves) + " of " + Count(f.Max);
                    }
                    else if (f.Solves > 0 || f.Max == 0)
                    {
                        status = "Done";
                        if (f.Last > 0) detail = Day(f.Last);
                    }
                    else status = "Not yet";
                    return;
                default:
                    if (Spent(f))
                    {
                        status = "Done";
                        int marks = MarkRoom(f);
                        detail = marks > 0 ? Count(marks) + " of " + Count(marks) : Count(f.Solves) + " of " + Count(f.Max);
                        return;
                    }
                    long left = Left(f, now);
                    if (left > 0) { status = "On timer"; detail = Span(left); }
                    else { status = "Ready"; tone = Good; }
                    return;
            }
        }

        public static string Count(long n)
        {
            return n.ToString("N0", CultureInfo.InvariantCulture);
        }

        /// <summary>"6d 20h", "19h 12m", "12m 30s", "45s": two units, the smaller one rounded down.</summary>
        public static string Span(long seconds)
        {
            if (seconds < 0) seconds = 0;
            if (seconds >= 86400) return (seconds / 86400) + "d " + (seconds % 86400 / 3600) + "h";
            if (seconds >= 3600) return (seconds / 3600) + "h " + (seconds % 3600 / 60) + "m";
            if (seconds >= 60) return (seconds / 60) + "m " + (seconds % 60) + "s";
            return seconds + "s";
        }

        /// <summary>A wait in round words: "20 hours", "6 days 20 hours", "30 minutes".</summary>
        public static string Wait(long seconds)
        {
            if (seconds < 60) return Units(seconds, "second");
            if (seconds < 3600) return Units(seconds / 60, "minute") + Rest(seconds % 60, "second");
            if (seconds < 86400) return Units(seconds / 3600, "hour") + Rest(seconds % 3600 / 60, "minute");
            return Units(seconds / 86400, "day") + Rest(seconds % 86400 / 3600, "hour");
        }

        static string Units(long n, string unit) { return n + " " + unit + (n == 1 ? "" : "s"); }
        static string Rest(long n, string unit) { return n > 0 ? " " + Units(n, unit) : ""; }

        /// <summary>How long ago the list was made: "just now", "12 min ago", "3 h ago", "2 days ago".</summary>
        public static string Ago(long seconds)
        {
            if (seconds < 60) return "just now";
            if (seconds < 3600) return (seconds / 60) + " min ago";
            if (seconds < 172800) return (seconds / 3600) + " h ago";
            return (seconds / 86400) + " days ago";
        }

        static DateTime At(long unix)
        {
            // a number no calendar holds must not stop a list from showing
            if (unix < 0 || unix > 253402300799L) unix = 0;
            return Local(Epoch.AddSeconds(unix));
        }

        /// <summary>"Nov 12, 2026"</summary>
        public static string Day(long unix)
        {
            return At(unix).ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
        }

        /// <summary>"Nov 30, 7:12 PM" in the year it is now, "Nov 12, 2025" in any other.</summary>
        public static string Moment(long unix, long now)
        {
            DateTime t = At(unix);
            return t.Year == At(now).Year ? t.ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture) : Day(unix);
        }

        /// <summary>Letters and digits only, lower case: "Drudge Raveners" and "killtaskdrudgeraveners_0507" can be compared.</summary>
        public static string Squeeze(string s)
        {
            StringBuilder b = new StringBuilder();
            foreach (char c in s ?? "")
                if (char.IsLetterOrDigit(c)) b.Append(char.ToLowerInvariant(c));
            return b.ToString();
        }
    }

    /// <summary>The flags as last listed, and the file they are kept in between sessions (one per character).</summary>
    public sealed class Tracker
    {
        public readonly List<QuestFlag> Flags = new List<QuestFlag>();
        /// <summary>When the server last listed them: Unix seconds, UTC. 0 = never.</summary>
        public long Listed;
        string path;

        public string Path { get { return path; } }

        public int Count(TrackKind kind)
        {
            int n = 0;
            foreach (QuestFlag f in Flags) if (f.Kind == kind) n++;
            return n;
        }

        public QuestFlag Find(string key)
        {
            foreach (QuestFlag f in Flags) if (f.Key == key) return f;
            return null;
        }

        /// <summary>A whole listing: these flags and no others.</summary>
        public void Set(IList<QuestFlag> all, long when)
        {
            Flags.Clear();
            Put(all);
            Listed = when;
        }

        /// <summary>A line or two that are no whole listing: those flags change, the rest stays as it was.</summary>
        public void Add(IList<QuestFlag> some)
        {
            Put(some);
        }

        void Put(IList<QuestFlag> some)
        {
            Dictionary<string, int> at = new Dictionary<string, int>();
            for (int i = 0; i < Flags.Count; i++) at[Flags[i].Key] = i;
            foreach (QuestFlag f in some)
            {
                int i;
                if (at.TryGetValue(f.Key, out i)) Flags[i] = f;      // the same flag twice: the later line counts
                else { at[f.Key] = Flags.Count; Flags.Add(f); }
            }
            Rename();
        }

        public void Clear()
        {
            Flags.Clear();
            Listed = 0;
        }

        /// <summary>
        /// The name of each flag in the lists: the server's description, tidied. Where that says nothing, or
        /// says the same as another flag's ("Player has killed this event boss" is 17 flags), the key.
        /// </summary>
        void Rename()
        {
            Dictionary<string, int> uses = new Dictionary<string, int>();
            string[] tidy = new string[Flags.Count];
            for (int i = 0; i < Flags.Count; i++)
            {
                tidy[i] = TrackRules.Tidy(Flags[i].Message);
                string low = tidy[i].ToLowerInvariant();
                int n;
                uses.TryGetValue(low, out n);
                uses[low] = n + 1;
            }
            for (int i = 0; i < Flags.Count; i++)
            {
                QuestFlag f = Flags[i];
                bool key = TrackRules.SaysNothing(tidy[i]) || uses[tidy[i].ToLowerInvariant()] > 1;
                f.Name = key ? f.Key : tidy[i];
                f.Hay = (f.Key + " " + f.Message).ToLowerInvariant();
            }
        }

        // ------------------------------------------------------------------ the file

        /// <summary>
        /// Reads the character's file. No file: an empty tracker. A line that can't be read is passed over.
        /// If the file itself can't be read the tracker is left empty and the error is passed on.
        /// </summary>
        public void Load(string file)
        {
            path = file;
            Flags.Clear();
            Listed = 0;
            if (file == null || !File.Exists(file)) return;
            List<QuestFlag> read = new List<QuestFlag>();
            long listed = 0;
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                string[] f = line.Split('\t');
                if (f[0] == "L" && f.Length >= 2)
                {
                    long when;
                    if (long.TryParse(f[1], NumberStyles.None, CultureInfo.InvariantCulture, out when)) listed = when;
                }
                else if (f[0] == "Q" && f.Length >= 7)
                {
                    QuestFlag q = new QuestFlag();
                    long solves;
                    q.Key = f[1].Trim().ToLowerInvariant();
                    if (q.Key.Length == 0 || q.Key.IndexOf(' ') >= 0
                        || !long.TryParse(f[2], NumberStyles.None, CultureInfo.InvariantCulture, out solves)
                        || !long.TryParse(f[3], NumberStyles.None, CultureInfo.InvariantCulture, out q.Last)
                        || !int.TryParse(f[4], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out q.Max)
                        || !long.TryParse(f[5], NumberStyles.None, CultureInfo.InvariantCulture, out q.Delta)) continue;
                    q.Solves = solves > int.MaxValue ? int.MaxValue : (int)solves;
                    q.Message = f[6].Trim();
                    q.Kind = TrackRules.KindOf(q);
                    read.Add(q);
                }
            }
            Set(read, listed);
        }

        public void Save()
        {
            if (path == null) return;
            List<string> lines = new List<string>();
            lines.Add("# WaypointMarker quest tracker: this character's quest flags as /myquests last listed them.");
            lines.Add("# L = when (Unix seconds). Q = flag, solves, last solved (Unix seconds), most solves (-1 = no limit), seconds between solves, the server's description.");
            lines.Add("L\t" + Listed.ToString(CultureInfo.InvariantCulture));
            foreach (QuestFlag f in Flags)
                lines.Add("Q\t" + f.Key + "\t" + f.Solves.ToString(CultureInfo.InvariantCulture) + "\t" + f.Last.ToString(CultureInfo.InvariantCulture)
                    + "\t" + f.Max.ToString(CultureInfo.InvariantCulture) + "\t" + f.Delta.ToString(CultureInfo.InvariantCulture)
                    + "\t" + f.Message.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' '));
            string dir = System.IO.Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllLines(path, lines.ToArray(), Encoding.UTF8);
        }
    }
}
