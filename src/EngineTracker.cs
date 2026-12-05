// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// EngineTracker.cs - the quest tracker: your quest timers, kill counts and one-time quests.
//
// The server knows them, and its /myquests command prints them in chat, one line per quest flag. The tracker
// reads those lines whenever they come by (typed by you, or asked for by another plugin) and sorts them into
// three lists: Timed, KillTask and Once. Timers count down by the clock from then on, and a kill task's count
// follows the game's own "You have killed 12 Drudge Raveners!" lines.
//
// The plugin sends /myquests itself only when you click Refresh or type /wp tracker refresh: one command per
// click, never on its own (not at login, not on a timer), and not at all once you switch that off
// (Settings.TrackSend; on as it comes since 1.6.1, 1.6 came with it off).
// It is the one thing this plugin can send to the server.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace WaypointMarker
{
    /// <summary>One row of a tracker list, as the window shows it: three columns and a tone.</summary>
    public sealed class TrackRow
    {
        public QuestFlag Flag;
        /// <summary>The flag's name. 1.13: with a star in front and what it pays after, where its timer is a pick of experience (EngineXp.cs).</summary>
        public string Name = "", Status = "", Detail = "";
        /// <summary>
        /// What the button at the end of the row does, and says: "" = no button; Restart = the quest whose timer
        /// this is can be done again, start it; Hand in = this kill task's kills are done, on to the NPC;
        /// Waypoint (1.8) = this kill task is under way, put the marker on what it has you kill.
        /// </summary>
        public string Action = "";
        public int Tone;            // TrackRules.Plain or TrackRules.Good
        public int Stamp;           // the tracker's serial when this row's words last changed
    }

    public sealed partial class Engine
    {
        internal delegate long UtcSource();
        /// <summary>Seconds since 1970, UTC: the clock the server stamps quests with. The tests swap in their own.</summary>
        internal static UtcSource UtcClock = delegate { return (long)(DateTime.UtcNow - TrackRules.Epoch).TotalSeconds; };

        /// <summary>The one command this plugin can send, and only when asked to (see TrackAsk).</summary>
        public const string MyQuests = "/myquests";
        /// <summary>The tracker's tabs, in order. The window's page labels are these.</summary>
        public static readonly string[] TrackTabs = { "Timed", "KillTask", "Once" };

        internal const int TrackQuietMs = 1500;     // a listing is over when no line of it has come for this long
        internal const int TrackAskMs = 10000;      // /myquests answers within this, or not at all
        internal const int TrackTypeMs = 200;       // the search box: the lists are redone this long after the last key
        internal const int TrackSaveMs = 30000;     // kill counts that moved are written to the file this often
        internal const int TrackFew = 5;            // fewer lines than this are not taken for a whole listing of a long list
        const int TrackListMax = 8;                 // quests listed in chat for one search
        /// <summary>The words on a row's button (its fourth column in the window).</summary>
        public const string TrackRestart = "Restart", TrackHandIn = "Hand in", TrackWaypoint = "Waypoint";
        /// <summary>The column of the Timed and KillTask lists that holds the button.</summary>
        public const int TrackGoColumn = 3;
        internal const string TrackEmptyLine = "Quest list is empty.";
        internal const string TrackOffLine = "The command \"myquests\" is not currently enabled on this server.";

        /// <summary>The flags as last listed. The plugin loads the character's file into it at login.</summary>
        public readonly Tracker Tracker = new Tracker();
        readonly List<TrackRow>[] trackRows = { new List<TrackRow>(), new List<TrackRow>(), new List<TrackRow>() };
        readonly Dictionary<string, QuestFlag> trackByKey = new Dictionary<string, QuestFlag>(StringComparer.Ordinal);   // as of the last TrackBuild
        /// <summary>Goes up whenever a row's words change. A row whose Stamp is newer than what the window showed is repainted.</summary>
        public int TrackSerial;
        internal const string TrackNoList = "No list yet: click Refresh, or type /myquests in chat.";
        /// <summary>The line under the lists: how many are on each tab and how old the list is.</summary>
        public string TrackLine = TrackNoList;
        string trackFilter = "";
        List<QuestFlag> trackIn;            // a listing on its way in; null = none
        int trackInAt;                      // when its last line came
        bool trackInHide, trackInSay;       // it was asked for by the plugin (its lines stay out of chat) / by you (a line says when it's in)
        bool trackAsked, trackAskHide;      // /myquests is on its way: sent by the plugin, or typed by you
        int trackAskedAt;
        bool trackOff, trackSilent;         // the server said the command is off / never answered
        bool trackDirty, trackFilterDue, trackSecondPrimed;
        int trackSaveAt, trackFilterAt, trackNextSecond;

        // ================================================================== for the window

        /// <summary>The rows of one tab (0 Timed, 1 KillTask, 2 Once). A new list object whenever the rows themselves change.</summary>
        public List<TrackRow> TrackRows(int tab)
        {
            return trackRows[tab < 0 ? 0 : tab > 2 ? 2 : tab];
        }

        public string TrackFilter { get { return trackFilter; } }

        /// <summary>
        /// The search box changed. A flag is listed when every word is in its name or its description, or when
        /// the text is how its status begins ("ready", "on timer", "done"). All three tabs are searched; the line
        /// under them counts the hits on each.
        /// </summary>
        public void TrackSearch(string text)
        {
            text = (text ?? "").Trim();
            if (text == trackFilter) return;
            trackFilter = text;
            // a long list takes a moment to put in the window: wait until the typing pauses
            if (!tickPrimed) { trackFilterDue = false; TrackBuild(); return; }
            trackFilterDue = true;
            trackFilterAt = unchecked(lastNow + TrackTypeMs);
        }

        /// <summary>A click on a row: everything about that flag, in chat.</summary>
        public void TrackClick(int tab, int row)
        {
            List<TrackRow> rows = TrackRows(tab);
            if (row < 0 || row >= rows.Count) return;
            Out(TrackTell(rows[row].Flag, UtcClock()));
        }

        /// <summary>
        /// A click on one cell of a row. On the row's button, where it has one: start the quest (Restart), take
        /// a finished kill task back to its NPC (Hand in), or mark where a kill task under way has you kill
        /// (Waypoint). Anywhere else: everything about that flag, in chat.
        /// </summary>
        public void TrackClick(int tab, int row, int column)
        {
            List<TrackRow> rows = TrackRows(tab);
            if (row < 0 || row >= rows.Count) return;
            if (column == TrackGoColumn && rows[row].Action.Length > 0) TrackGo(rows[row]);
            else TrackClick(tab, row);
        }

        /// <summary>
        /// The quests a flag on the Timed tab is the timer of: tied to it as the quest's own timer, as a mark some
        /// ways to its reward stamp, or as the flag of a thing one of its steps is done at or gets. Where some of
        /// them go by no other timer or mark, those are the ones.
        /// </summary>
        internal static List<QuestTie> TrackQuestsOf(QuestFlag f, QuestTies ties)
        {
            List<QuestTie> all = new List<QuestTie>();
            foreach (char role in new char[] { QuestTies.Timer, QuestTies.Mark, QuestTies.Thing })
                foreach (QuestTie tie in ties.Of(f.Key, role))
                {
                    bool twice = false;
                    foreach (QuestTie have in all) if (have.Quest == tie.Quest) twice = true;
                    if (!twice) all.Add(tie);
                }
            return Own(all, f.Key, ties, false);
        }

        /// <summary>
        /// Of the quests a flag is tied to, those that have no other flag of that kind: a quest that goes by
        /// other timers and marks too (or counts on other counters too) is most often several tasks of one NPC
        /// that the table took together, and the one task this flag belongs to is on record by itself. All of
        /// them when none is like that.
        /// </summary>
        static List<QuestTie> Own(List<QuestTie> all, string flag, QuestTies ties, bool counters)
        {
            List<QuestTie> own = new List<QuestTie>();
            foreach (QuestTie tie in all)
            {
                IList<string> flags = counters ? ties.CountersOf(tie.Quest) : ties.MarksOf(tie.Quest);
                if (flags.Count == 1 && flags[0] == flag) own.Add(tie);
            }
            return own.Count > 0 ? own : all;
        }

        /// <summary>
        /// Of the quests a row could mean, those that ask for nothing you lack: a quest that needs a flag (being
        /// a member of its society) is left out when that flag is not on your list, or is there with nothing
        /// solved. All of them when that would leave none: a list without the flag may just not show it.
        /// </summary>
        List<QuestTie> Fitting(List<QuestTie> all, QuestTies ties)
        {
            List<QuestTie> fit = new List<QuestTie>();
            foreach (QuestTie tie in all)
            {
                bool lacks = false;
                foreach (string need in ties.NeedsOf(tie.Quest))
                {
                    QuestFlag g;
                    if (!trackByKey.TryGetValue(need, out g) || g.Solves < 1) { lacks = true; break; }
                }
                if (!lacks) fit.Add(tie);
            }
            return fit.Count > 0 ? fit : all;
        }

        /// <summary>
        /// The quests of a flag on the Timed tab that can be started now: none of the quest's own timers on your
        /// list is still running or used up, and none of its kill counters is on your list.
        /// </summary>
        List<QuestTie> TrackReady(QuestFlag f, long utc)
        {
            List<QuestTie> ready = new List<QuestTie>();
            QuestTies ties = Ties();
            if (ties == null) return ready;
            foreach (QuestTie tie in Fitting(TrackQuestsOf(f, ties), ties))
            {
                bool waits = false;
                foreach (string timer in ties.TimersOf(tie.Quest))
                {
                    QuestFlag g;
                    if (trackByKey.TryGetValue(timer, out g) && (TrackRules.Spent(g) || TrackRules.Left(g, utc) > 0)) { waits = true; break; }
                }
                // a kill counter of the quest on the list: the task was handed out again already (the server
                // makes the counter then and takes it away with the reward), so there is nothing to restart
                foreach (string counter in ties.CountersOf(tie.Quest))
                    if (trackByKey.ContainsKey(counter)) { waits = true; break; }
                if (!waits) ready.Add(tie);
            }
            return ready;
        }

        /// <summary>The quests a kill task's counter belongs to: the ones to hand in, or to go on killing for.</summary>
        internal static List<QuestTie> TrackCounted(QuestFlag f, QuestTies ties)
        {
            return Own(new List<QuestTie>(ties.Of(f.Key, QuestTies.Kills)), f.Key, ties, true);
        }

        /// <summary>What a row's button would do just now: "" where there is nothing to do, or no quest on record.</summary>
        string TrackActionOf(QuestFlag f, int tone, long utc)
        {
            if (f.Kind == TrackKind.KillTask)
            {
                // a counter the table ties to a kill step: done, it is handed in; under way, its monsters are marked
                QuestTies ties = Ties();
                if (ties == null || ties.Of(f.Key, QuestTies.Kills).Length == 0) return "";
                return tone == TrackRules.Good ? TrackHandIn : TrackWaypoint;
            }
            if (tone != TrackRules.Good) return "";
            if (f.Kind == TrackKind.Timed) return TrackReady(f, utc).Count > 0 ? TrackRestart : "";
            return "";
        }

        /// <summary>Sets the row's button. True if it changed.</summary>
        bool Act(TrackRow r, long utc)
        {
            string action = TrackActionOf(r.Flag, r.Tone, utc);
            if (action == r.Action) return false;
            r.Action = action;
            return true;
        }

        /// <summary>The row's button was clicked.</summary>
        void TrackGo(TrackRow r)
        {
            long utc = UtcClock();
            bool kill = r.Flag.Kind == TrackKind.KillTask;
            QuestTies ties = Ties();
            List<QuestTie> which = !kill ? TrackReady(r.Flag, utc) : ties != null ? Fitting(TrackCounted(r.Flag, ties), ties) : new List<QuestTie>();
            QuestTable t = Quests();
            if (t == null)
            {
                Out("The quest table didn't load" + (questLoadError.Length > 0 ? " (" + questLoadError + ")." : "."));
                return;
            }
            List<QuestHit> hits = new List<QuestHit>();
            foreach (QuestTie tie in which)
            {
                Quest q = t.ById(tie.Quest);
                if (q == null) continue;
                QuestHit h = new QuestHit();
                h.Quest = q;
                // A kill task goes to its kill step (the step's number counts from 1) with this row's counter:
                // StartHit puts the count on the marker while the task is under way (Waypoint), and moves on to
                // the step after the killing when the kills are all counted (Hand in).
                h.Step = kill ? tie.Step - 1 : 0;
                if (kill) h.Counter = r.Flag.Key;
                hits.Add(h);
            }
            if (hits.Count == 0)
            {
                Out("No quest on record for " + r.Flag.Name + " after all.");
                return;
            }
            if (hits.Count == 1)
            {
                StartHit(hits[0]);
                return;
            }
            OfferQuests(hits, kill ? TrackRules.Count(hits.Count) + " quests on record count kills on " + r.Flag.Name + "."
                                   : TrackRules.Count(hits.Count) + " quests on record go by " + r.Flag.Name + ".");
        }

        // ================================================================== commands

        /// <summary>Everything after "/wp tracker".</summary>
        void TrackCommand(string arg)
        {
            switch (arg.ToLowerInvariant())
            {
                case "":
                    TrackSay();
                    return;
                case "refresh":
                case "update":
                    TrackAsk();
                    return;
                case "clear":
                case "forget":
                    TrackForget();
                    return;
                case "send":
                    Out(Settings.TrackSend ? "Refresh sends /myquests for you (/wp tracker send off stops that)."
                                           : "Refresh sends nothing: you type /myquests, the tracker reads the answer (/wp tracker send on changes that).");
                    return;
                case "send on":
                case "send off":
                    Settings.TrackSend = arg.ToLowerInvariant() == "send on";
                    Touch();
                    Out(Settings.TrackSend
                        ? "Refresh sends /myquests for you from now on: once per click, and only that. /wp tracker send off stops it."
                        : "Refresh sends nothing. Type /myquests yourself and the tracker reads the answer.");
                    return;
                case "help":
                case "?":
                    TrackHelp();
                    return;
            }
            TrackFind(arg);
        }

        void TrackHelp()
        {
            Out("The tracker lists your quest flags the way the server's /myquests prints them: timers, kill tasks, one-time quests.");
            Out("Refresh on the window's Tracker tab asks the server for it and reads the answer; typing /myquests yourself works too.");
            Out("A green row has a button where the plugin knows the quest: Restart for a timer that ran out, Hand in for a kill task whose kills are done.");
            Out("A kill task that is still being counted has Waypoint: the marker goes to what it has you kill, with your count on it.");
            Out("/wp tracker: how many and how old. /wp tracker <text>: look one up. /wp tracker refresh | send on|off | clear.");
        }

        /// <summary>You typed /myquests yourself: the answer is yours to see, and a line says when the tracker has it.</summary>
        public void TypedMyQuests()
        {
            trackAsked = true;
            trackAskHide = false;
            trackAskedAt = lastNow;
            trackSilent = false;
            TrackSummary();
            RaiseChanged();
        }

        /// <summary>
        /// The Refresh button and /wp tracker refresh. Sends /myquests, unless you have switched that off;
        /// then it says how the tracker gets filled.
        /// </summary>
        void TrackAsk()
        {
            if (!Settings.TrackSend)
            {
                Out("Refresh is set to send nothing. Type /myquests in chat and the tracker reads the answer.");
                Out("To have Refresh type it for you again, tick \"Refresh sends /myquests\" on the Options tab (or /wp tracker send on).");
                return;
            }
            if (trackIn != null || (trackAsked && unchecked(lastNow - trackAskedAt) < TrackAskMs))
            {
                Out("Still waiting for the last /myquests.");
                return;
            }
            trackAsked = true;
            trackAskHide = true;
            trackAskedAt = lastNow;
            trackSilent = false;
            try { game.TypeCommand(MyQuests); }
            catch (Exception ex)
            {
                trackAsked = false;
                lastError = ex.Message;
                Out("Couldn't send /myquests (" + ex.Message + "). Type it yourself and the tracker reads the answer.");
            }
            TrackSummary();
            RaiseChanged();
        }

        void TrackForget()
        {
            Tracker.Clear();
            trackIn = null;
            trackAsked = false;
            TrackSave();
            TrackBuild();
            Out("Tracker list forgotten. Refresh or /myquests fills it again.");
        }

        /// <summary>/wp tracker: the list in two lines.</summary>
        void TrackSay()
        {
            if (Tracker.Listed == 0)
            {
                Out(trackOff ? "This server has /myquests turned off, so the tracker has nothing to read."
                             : "No quest list yet. Click Refresh on the window's Tracker tab, or type /myquests, and the tracker reads the answer.");
                return;
            }
            long utc = UtcClock();
            Out("Tracker: " + Counted(Tracker.Flags.Count, "quest") + ", listed " + TrackRules.Ago(utc - Tracker.Listed) + ". " + TrackCounts(false, utc) + ".");
            QuestFlag next = null;
            foreach (QuestFlag f in Tracker.Flags)
                if (TrackRules.Left(f, utc) > 0 && (next == null || TrackRules.ReadyAt(f) < TrackRules.ReadyAt(next))) next = f;
            Out((next != null ? "Next off its timer: " + next.Name + " in " + TrackRules.Span(TrackRules.Left(next, utc)) + ". " : "")
                + "/wp tracker <text> looks one up.");
        }

        /// <summary>/wp tracker drudge: the flags that match, in chat. The window's own search is left alone.</summary>
        void TrackFind(string text)
        {
            if (Tracker.Listed == 0) { TrackSay(); return; }
            long utc = UtcClock();
            string[] words = Words(text);
            List<QuestFlag> hits = new List<QuestFlag>();
            foreach (QuestFlag f in Tracker.Flags)
            {
                string status, detail; int tone;
                TrackRules.Describe(f, utc, out status, out detail, out tone);
                if (TrackMatches(f, status, words)) hits.Add(f);
            }
            if (hits.Count == 0) { Out("None of your " + Counted(Tracker.Flags.Count, "quest") + " matches \"" + text + "\"."); return; }
            hits.Sort(delegate(QuestFlag a, QuestFlag b) { return ByName(a, b); });
            if (hits.Count > 1)
                Out(Counted(hits.Count, "quest") + " match \"" + text + "\"" + (hits.Count > TrackListMax ? ", the first " + TrackListMax + ":" : ":"));
            for (int i = 0; i < hits.Count && i < TrackListMax; i++) Out(TrackTell(hits[i], utc));
        }

        static string Counted(int n, string what)
        {
            return TrackRules.Count(n) + " " + what + (n == 1 ? "" : "s");
        }

        static string[] Words(string text)
        {
            return (text ?? "").ToLowerInvariant().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        }

        /// <summary>
        /// Does a flag match the search? Either the whole text is how its status begins (two letters at
        /// least: "re" is on its way to "ready"), or every word is somewhere in its key or description.
        /// </summary>
        static bool TrackMatches(QuestFlag f, string status, string[] words)
        {
            if (words.Length == 0) return true;
            string whole = string.Join(" ", words);
            if (whole.Length >= 2 && status.StartsWith(whole, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (string w in words)
                if (f.Hay.IndexOf(w, StringComparison.Ordinal) < 0) return false;
            return true;
        }

        static int ByName(QuestFlag a, QuestFlag b)
        {
            int c = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            return c != 0 ? c : string.CompareOrdinal(a.Key, b.Key);
        }

        /// <summary>All there is to say about one flag, in a line.</summary>
        internal static string TrackTell(QuestFlag f, long utc)
        {
            StringBuilder b = new StringBuilder(f.Name);
            if (f.Name != f.Key) b.Append(" [").Append(f.Key).Append("]");
            b.Append(": ");
            switch (f.Kind)
            {
                case TrackKind.KillTask:
                    if (f.Max > 0)
                        b.Append(TrackRules.Count(f.Solves)).Append(" of ").Append(TrackRules.Count(f.Max)).Append(" killed")
                         .Append(f.Solves >= f.Max ? ", complete." : ".");
                    else
                        b.Append(TrackRules.Count(f.Solves)).Append(f.Solves == 1 ? " kill" : " kills").Append(" counted.");
                    if (f.Last > 0) b.Append(f.Solves > 0 ? " Last kill " : " Started ").Append(TrackRules.Moment(f.Last, utc)).Append('.');
                    break;
                case TrackKind.Once:
                    int room = TrackRules.MarkRoom(f);
                    if (room > 0)
                    {
                        int set = TrackRules.MarksSet(f);
                        b.Append(TrackRules.Count(set)).Append(" of ").Append(TrackRules.Count(room)).Append(" marks set")
                         .Append(set >= room ? ", done." : ".").Append(" (The server keeps them as one number: ").Append(TrackRules.Count(f.Solves)).Append(".)");
                    }
                    else if (f.Max >= TrackRules.NoLimitFrom)
                        b.Append("counted ").Append(f.Solves == 1 ? "once" : TrackRules.Count(f.Solves) + " times").Append('.');
                    else if (f.Max > 1)
                        b.Append(TrackRules.Count(f.Solves)).Append(" of ").Append(TrackRules.Count(f.Max)).Append(f.Solves >= f.Max ? ", done." : ".");
                    else if (f.Solves > 0 || f.Max == 0)
                        b.Append("done").Append(f.Last > 0 ? " " + TrackRules.Moment(f.Last, utc) : "").Append('.');
                    else b.Append("not done yet.");
                    break;
                default:
                    if (TrackRules.Spent(f))
                    {
                        b.Append("done, ").Append(TrackRules.Count(f.Solves)).Append(" of ").Append(TrackRules.Count(f.Max)).Append('.');
                        break;
                    }
                    long left = TrackRules.Left(f, utc);
                    if (left > 0)
                        b.Append("on a timer, ").Append(TrackRules.Span(left)).Append(" left (ready ")
                         .Append(TrackRules.Moment(TrackRules.ReadyAt(f), utc)).Append(").");
                    else b.Append("ready.");
                    b.Append(" Solved ").Append(f.Solves == 1 ? "once" : TrackRules.Count(f.Solves) + " times")
                     .Append(f.Last > 0 ? ", last " + TrackRules.Moment(f.Last, utc) : "").Append('.');
                    b.Append(f.Delta > 0 ? " Again after " + TrackRules.Wait(f.Delta) + "." : " No wait between solves.");
                    break;
            }
            if (f.Name == f.Key && !TrackRules.SaysNothing(f.Message)) b.Append(" (\"").Append(f.Message).Append("\")");
            return b.ToString();
        }

        // ================================================================== what the game says

        /// <summary>
        /// A line of chat: is it part of a /myquests answer? Then the tracker takes it (true), and hide says
        /// whether to keep it out of the chat window, which is only so for an answer the plugin asked for itself.
        /// </summary>
        bool TrackChat(string text, out bool hide)
        {
            hide = false;
            if (string.IsNullOrEmpty(text) || text.Length > 2000) return false;
            string line = text.Trim();
            if (line.Length < 8 || line[0] == '[') return false;
            QuestFlag f;
            if (TrackRules.Parse(line, out f))
            {
                if (trackIn == null)
                {
                    trackIn = new List<QuestFlag>();
                    bool mine = trackAsked && unchecked(lastNow - trackAskedAt) <= TrackAskMs;
                    trackInHide = mine && trackAskHide;
                    trackInSay = mine;
                    trackAsked = false;
                    trackOff = trackSilent = false;
                }
                trackIn.Add(f);
                trackInAt = lastNow;
                hide = trackInHide;
                return true;
            }
            if (line == TrackEmptyLine)
            {
                // the whole answer for a character with no flags at all
                bool mine = trackAsked && unchecked(lastNow - trackAskedAt) <= TrackAskMs;
                trackAsked = false;
                trackIn = null;
                trackOff = trackSilent = false;
                Tracker.Set(new List<QuestFlag>(), UtcClock());
                TrackSave();
                TrackBuild();
                if (mine) Out("Tracker: the server says your quest list is empty.");
                return true;
            }
            if (line == TrackOffLine)
            {
                bool mine = trackAsked && unchecked(lastNow - trackAskedAt) <= TrackAskMs;
                trackAsked = false;
                trackOff = true;
                if (mine && trackAskHide) Out("This server has /myquests turned off, so the tracker has nothing to read.");
                if (TrackSummary()) RaiseChanged();
                return true;
            }
            return false;
        }

        /// <summary>The listing has stopped coming: it becomes the list.</summary>
        void TrackTake()
        {
            List<QuestFlag> got = trackIn;
            bool say = trackInSay;
            trackIn = null;
            // A line or two can't be the whole of a long list. (And an emote can be made to look like a line.)
            // Those flags change; the list stays.
            if (got.Count < TrackFew && got.Count * 4 < Tracker.Flags.Count) Tracker.Add(got);
            else Tracker.Set(got, UtcClock());
            TrackSave();
            TrackBuild();
            if (say) Out("Tracker: " + Counted(Tracker.Flags.Count, "quest") + ". " + TrackCounts(false, UtcClock()) + ".");
        }

        /// <summary>
        /// "You have killed 12 Drudge Raveners! You must kill 50 to complete your task." moves that task's count,
        /// when exactly one kill task on the list can be meant: the number to kill is its own, and the monster's
        /// name is in the flag's name or description.
        /// </summary>
        void TrackKill(string text)
        {
            if (Tracker.Flags.Count == 0 || text == null || !text.StartsWith("You have killed ", StringComparison.Ordinal)) return;
            Match m = KillRe.Match(text);
            if (!m.Success) return;
            int n, of = 0;
            if (!int.TryParse(m.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out n)) return;
            bool done = m.Groups["done"].Success;
            if (!done && !int.TryParse(m.Groups["of"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out of)) return;
            string stem = TrackRules.Squeeze(m.Groups["what"].Value);
            if (stem.EndsWith("s", StringComparison.Ordinal)) stem = stem.Substring(0, stem.Length - 1);     // the game's plural
            if (stem.Length < 3) return;
            QuestFlag hit = null;
            int hits = 0;
            foreach (QuestFlag f in Tracker.Flags)
            {
                if (f.Kind != TrackKind.KillTask || f.Max != (done ? n : of)) continue;
                if (TrackRules.Squeeze(f.Key).IndexOf(stem, StringComparison.Ordinal) < 0
                    && TrackRules.Squeeze(f.Message).IndexOf(stem, StringComparison.Ordinal) < 0) continue;
                hit = f;
                hits++;
            }
            if (hits != 1) return;
            hit.Solves = n;
            hit.Last = UtcClock();
            if (!trackDirty)
            {
                trackDirty = true;
                trackSaveAt = unchecked(lastNow + TrackSaveMs);
            }
            foreach (TrackRow r in trackRows[1])
                if (r.Flag == hit && (Tell(r, hit.Last) | Act(r, hit.Last)))
                {
                    r.Stamp = ++TrackSerial;
                    RaiseChanged();
                }
        }

        // ================================================================== the lists

        /// <summary>The ten-times-a-second pass, whether or not there is a marker.</summary>
        void TrackThink(int now)
        {
            if (trackIn != null)
            {
                if (unchecked(now - trackInAt) >= TrackQuietMs) TrackTake();
                else if (TrackSummary()) RaiseChanged();        // "Reading the list: 132 quests so far..."
            }
            if (trackAsked && unchecked(now - trackAskedAt) > TrackAskMs)
            {
                bool mine = trackAskHide;
                trackAsked = false;
                trackSilent = true;
                if (mine) Out("No answer to /myquests. If this server doesn't have the command, the tracker has nothing to read.");
                if (TrackSummary()) RaiseChanged();
            }
            if (trackFilterDue && unchecked(now - trackFilterAt) >= 0)
            {
                trackFilterDue = false;
                TrackBuild();
            }
            if (!trackSecondPrimed || unchecked(now - trackNextSecond) >= 0)
            {
                trackSecondPrimed = true;
                trackNextSecond = unchecked(now + 1000);
                TrackSecond();
                XpSecond(now);
                FavSecond();
            }
            if (trackDirty && unchecked(now - trackSaveAt) >= 0) TrackSave();
        }

        /// <summary>Once a second: the timers count down, and the list gets older.</summary>
        void TrackSecond()
        {
            long utc = UtcClock();
            bool any = false;
            foreach (TrackRow r in trackRows[0])
                if (Tell(r, utc) | Act(r, utc))
                {
                    r.Stamp = ++TrackSerial;
                    any = true;
                }
            if (TrackSummary() || any) RaiseChanged();
        }

        /// <summary>Puts the flag's state in the row's words. True if they changed.</summary>
        static bool Tell(TrackRow r, long utc)
        {
            string status, detail;
            int tone;
            TrackRules.Describe(r.Flag, utc, out status, out detail, out tone);
            detail = TextFit.Cut(detail, WindowLayout.TrackDetail((int)r.Flag.Kind) - WindowLayout.Slack);
            if (status == r.Status && detail == r.Detail && tone == r.Tone) return false;
            r.Status = status;
            r.Detail = detail;
            r.Tone = tone;
            return true;
        }

        /// <summary>
        /// Makes the three lists anew from the flags and the search text. Timed: what is waiting first, the
        /// soonest on top, then what is ready, by name. KillTask: complete ones first. Once: by name.
        /// </summary>
        void TrackBuild()
        {
            long utc = UtcClock();
            string[] words = Words(trackFilter);
            List<TrackRow>[] next = { new List<TrackRow>(), new List<TrackRow>(), new List<TrackRow>() };
            int stamp = ++TrackSerial;
            trackByKey.Clear();
            foreach (QuestFlag f in Tracker.Flags) trackByKey[f.Key] = f;
            TakenSettle();                      // 1.14: what an NPC handed you and the list now knows of is the list's to tell
            int level = XpLevel();              // a timer that is a pick of experience gets a star and what it pays at this level
            foreach (QuestFlag f in Tracker.Flags)
            {
                TrackRow r = new TrackRow();
                r.Flag = f;
                r.Name = TrackNameOf(f, level, utc);
                Tell(r, utc);
                if (!TrackMatches(f, r.Status, words)) continue;
                Act(r, utc);
                r.Stamp = stamp;
                next[(int)f.Kind].Add(r);
            }
            next[0].Sort(delegate(TrackRow a, TrackRow b)
            {
                int ga = TimedGroup(a.Flag, utc), gb = TimedGroup(b.Flag, utc);
                if (ga != gb) return ga.CompareTo(gb);
                if (ga == 0)
                {
                    int c = TrackRules.ReadyAt(a.Flag).CompareTo(TrackRules.ReadyAt(b.Flag));
                    if (c != 0) return c;
                }
                return ByName(a.Flag, b.Flag);
            });
            next[1].Sort(delegate(TrackRow a, TrackRow b)
            {
                int ga = KillGroup(a.Flag), gb = KillGroup(b.Flag);
                return ga != gb ? ga.CompareTo(gb) : ByName(a.Flag, b.Flag);
            });
            next[2].Sort(delegate(TrackRow a, TrackRow b) { return ByName(a.Flag, b.Flag); });
            for (int t = 0; t < 3; t++) trackRows[t] = next[t];
            TrackSummary();
            RaiseChanged();
            if (xpWatched) XpBuild();           // what is open goes by these flags
        }

        static int TimedGroup(QuestFlag f, long utc)
        {
            return TrackRules.Spent(f) ? 2 : TrackRules.Left(f, utc) > 0 ? 0 : 1;
        }

        static int KillGroup(QuestFlag f)
        {
            return f.Max <= 0 ? 2 : f.Solves >= f.Max ? 0 : 1;
        }

        /// <summary>"Timed 38 (5 on timer), KillTask 2, Once 372": of the rows shown, or of every flag.</summary>
        string TrackCounts(bool shown, long utc)
        {
            int[] n = new int[3];
            int waiting = 0;
            if (shown)
            {
                for (int t = 0; t < 3; t++) n[t] = trackRows[t].Count;
                foreach (TrackRow r in trackRows[0]) if (TrackRules.Left(r.Flag, utc) > 0) waiting++;
            }
            else
                foreach (QuestFlag f in Tracker.Flags)
                {
                    n[(int)f.Kind]++;
                    if (TrackRules.Left(f, utc) > 0) waiting++;
                }
            return TrackTabs[0] + " " + TrackRules.Count(n[0]) + (waiting > 0 ? " (" + TrackRules.Count(waiting) + " on timer)" : "")
                + ", " + TrackTabs[1] + " " + TrackRules.Count(n[1]) + ", " + TrackTabs[2] + " " + TrackRules.Count(n[2]);
        }

        /// <summary>The line under the lists. True if it changed.</summary>
        bool TrackSummary()
        {
            string line;
            if (trackIn != null) line = "Reading the list: " + Counted(trackIn.Count, "quest") + " so far...";
            else if (trackAsked && trackAskHide) line = "Asked the server for /myquests...";
            else if (Tracker.Listed == 0)
                line = trackOff ? "This server has /myquests turned off: nothing to list."
                     : trackSilent ? "No answer to /myquests. Does this server have it?"
                     : TrackNoList;
            else
            {
                // the counts matter most: when a long search text leaves no room, the list's age gives way
                long utc = UtcClock();
                string counts = (trackFilter.Length > 0 ? "\"" + trackFilter + "\": " : "") + TrackCounts(true, utc) + ".";
                line = counts + " Listed " + TrackRules.Ago(utc - Tracker.Listed) + ".";
                if (TextFit.Width(line) > WindowLayout.Inner - WindowLayout.Slack) line = counts;
            }
            line = TextFit.Cut(line, WindowLayout.Inner - WindowLayout.Slack);
            if (line == TrackLine) return false;
            TrackLine = line;
            return true;
        }

        // ================================================================== the file, login and logoff

        /// <summary>
        /// The plugin has loaded another character's file into Tracker (or found none): show that one.
        /// What the server said of /myquests itself (switched off, or no answer) stands: it is the same server.
        /// </summary>
        public void TrackerChanged()
        {
            trackIn = null;
            trackAsked = false;
            trackDirty = false;
            trackFilterDue = false;
            TrackBuild();
        }

        void TrackSave()
        {
            trackDirty = false;
            try { Tracker.Save(); }
            catch (Exception ex) { lastError = "tracker file: " + ex.Message; }
        }

        void TrackLogoff()
        {
            FlushTracker();
            trackIn = null;
            trackAsked = false;
        }

        /// <summary>Kill counts that moved since the last write go to the file now (logoff, or the plugin shutting down).</summary>
        public void FlushTracker()
        {
            if (trackDirty) TrackSave();
        }

        string TrackStatusLine()
        {
            long utc = UtcClock();
            return "Tracker: " + (Tracker.Listed == 0
                    ? (trackOff ? "the server has /myquests turned off" : "no list yet (Refresh, or type /myquests)")
                    : Counted(Tracker.Flags.Count, "quest") + " listed " + TrackRules.Ago(utc - Tracker.Listed) + ", " + TrackCounts(false, utc))
                + ". Refresh " + (Settings.TrackSend ? "sends /myquests" : "sends nothing") + "."
                + (Ties() != null ? " " + Counted(questTies.Flags, "flag") + (questTies.Flags == 1 ? " has" : " have") + " a quest on record."
                                  : questTieError.Length > 0 ? " No quest buttons: " + questTieError + "." : "");
        }
    }
}
