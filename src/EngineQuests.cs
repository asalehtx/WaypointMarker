// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// EngineQuests.cs - quests: finding one, walking its steps with the marker, and telling when a step is done.
// The steps come from Quests.cs (a table worked out from the server's data). The marker and the fast routes
// are the same ones every waypoint gets: a quest step is a waypoint that moves on by itself.
//
// What tells that a step is done is only ever something the game shows you anyway: a line in chat ("You give
// Ivory Crafter Ursuin Fang.", "You have killed 25 Polar Ursuins! Your task is complete!", the NPC's answer),
// what is in your pack, or a trip through a portal. Nothing is asked of the server.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace WaypointMarker
{
    public delegate QuestTable QuestLoader();
    public delegate QuestTies QuestTieLoader();

    public sealed partial class Engine
    {
        const int QuestLookMs = 1000;                 // the pack is looked at this often while a step waits for an item
        const int QuestListMax = 8;                   // quests listed in chat for one search
        internal const double QuestAreaNear = 60.0;   // m: this close to the middle of a spawn area is "there"
        internal const double QuestPortalNear = 15.0; // m: going into portal space this close to a step's portal is taking it
        const int QuestTitleMax = 40;                 // letters of a step on the marker

        static readonly Regex KillRe = new Regex(
            @"^You have killed (?<n>\d+) (?<what>.+?)! (?:(?<done>Your task is complete!)|You must kill (?<of>\d+) to complete your task\.)");

        QuestLoader questLoader;
        QuestTable questTable;
        string questLoadError = "";
        QuestTieLoader questTieLoader;
        QuestTies questTies;
        string questTieError = "";
        Quest quest;                        // the quest being followed; null = none
        int questStep;                      // which of its steps is the current one
        bool questOn;                       // the marker follows it (false: on hold, you marked something else)
        QuestSpot questSpot;                // where the marker stands for this step; null = the step has no place
        int questSpotPick = -1;             // a place chosen by hand (/wp quest where 2); -1 = the nearest
        int questHave = -1;                 // how many of the step's item were in the pack at the last look
        int questKills = -1, questKillsOf;  // a kill task's count, as the game last said it
        int questCarry = -1, questCarryOf;  // a count to start the next step entered with (StartQuest, from the tracker); -1 = none
        int nextQuestLook;
        bool questLookPrimed, questNearSaid, questHintSaid, questAtPortal;

        /// <summary>Quests found by the last search, best first (the window lists them).</summary>
        public List<QuestHit> QuestResults = new List<QuestHit>();
        /// <summary>The window's lines: the quest, and its step over two lines when one won't hold it.</summary>
        public string QuestLine = "No quest";
        public string QuestStepLine = "";
        public string QuestStepLine2 = "";

        /// <summary>Where the quest table comes from. It is read the first time it is needed.</summary>
        public void SetQuestLoader(QuestLoader loader)
        {
            questLoader = loader;
            questTable = null;
            questLoadError = "";
        }

        public void SetQuests(QuestTable t)
        {
            questTable = t;
            questLoadError = "";
        }

        /// <summary>
        /// Where the list of quest flags and their quests comes from: the head of the quest table. It is read the
        /// first time the tracker wants to know whether a row has a quest to it.
        /// </summary>
        public void SetQuestTieLoader(QuestTieLoader loader)
        {
            questTieLoader = loader;
            questTies = null;
            questTieError = "";
        }

        public void SetQuestTies(QuestTies t)
        {
            questTies = t;
            questTieError = "";
        }

        /// <summary>Which flags belong to which quests; null when that can't be had (the tracker then has no buttons).</summary>
        QuestTies Ties()
        {
            if (questTies == null && questTieLoader != null && questTieError.Length == 0)
            {
                try { questTies = questTieLoader(); }
                catch (Exception ex) { questTieError = ex.GetType().Name + ": " + ex.Message; }
                if (questTies == null && questTieError.Length == 0) questTieError = "the quest table is not in the DLL";
            }
            return questTies;
        }

        public Quest Quest { get { return quest; } }
        public int QuestStepIndex { get { return questStep; } }
        public bool QuestFollowed { get { return quest != null && questOn; } }

        QuestTable Quests()
        {
            if (questTable == null && questLoader != null && questLoadError.Length == 0)
            {
                try { questTable = questLoader(); }
                catch (Exception ex) { questLoadError = ex.GetType().Name + ": " + ex.Message; }
                if (questTable == null && questLoadError.Length == 0) questLoadError = "the quest table is not in the DLL";
            }
            return questTable;
        }

        // ================================================================== commands

        /// <summary>Everything after "/wp quest".</summary>
        void QuestCommand(string arg)
        {
            arg = (arg ?? "").Trim();
            string low = arg.ToLowerInvariant();
            string word = low, rest = "";
            int sp = low.IndexOf(' ');
            if (sp > 0) { word = low.Substring(0, sp); rest = arg.Substring(sp + 1).Trim(); }

            switch (word)
            {
                case "":
                    if (quest == null) QuestHelp();
                    else if (!questOn) ResumeQuest();
                    else ShowQuest();
                    return;
                case "help":
                case "?":
                    if (rest.Length == 0) { QuestHelp(); return; }
                    break;
                case "stop":
                case "drop":
                case "off":
                case "quit":
                    if (rest.Length == 0) { StopQuest(true); return; }
                    break;
                case "clear":
                    if (rest.Length == 0) { QuestClear(); return; }
                    break;
                case "next":
                case "skip":
                case "done":
                    if (rest.Length == 0) { QuestNext(); return; }
                    break;
                case "back":
                case "prev":
                case "previous":
                    if (rest.Length == 0) { QuestBack(); return; }
                    break;
                case "steps":
                case "list":
                case "show":
                    if (rest.Length == 0)
                    {
                        if (quest == null) Out("No quest picked. /wp quest <text> finds one.");
                        else ShowQuest();
                        return;
                    }
                    break;
                case "again":
                case "resume":
                case "on":
                    if (rest.Length == 0)
                    {
                        if (quest == null) Out("No quest picked. /wp quest <text> finds one.");
                        else ResumeQuest();
                        return;
                    }
                    break;
                case "where":
                case "places":
                    if (QuestWhere(rest)) return;
                    break;
                case "find":
                case "search":
                    FindQuests(rest, false);
                    return;
            }

            // a number picks from the last list
            int n;
            if (int.TryParse(arg, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && QuestResults.Count > 0)
            {
                if (n >= 1 && n <= QuestResults.Count) StartHit(QuestResults[n - 1]);
                else Out("The list has " + QuestResults.Count + ". /wp quest 1 picks the first.");
                return;
            }
            FindQuests(arg, true);
        }

        void QuestHelp()
        {
            QuestTable t = Quests();
            Out("/wp quest <text>: finds a quest by its name, the NPC, the item or the monster, and walks you through it step by step"
                + (t != null ? " (" + t.All.Count + " quests)." : "."));
            Out("/wp quest next | back | steps | where | clear. Steps tick off on their own when the game shows they're done.");
        }

        /// <summary>
        /// /wp quest clear and the Clear button of the window's Quests page: drops the quest you have picked,
        /// followed or on hold. With none picked it empties the list of quests found.
        /// </summary>
        void QuestClear()
        {
            if (quest != null) { StopQuest(true); return; }
            if (QuestResults.Count > 0)
            {
                QuestResults = new List<QuestHit>();
                RaiseChanged();
                Out("Quest list cleared.");
                return;
            }
            Out("No quest picked.");
        }

        void FindQuests(string text, bool start)
        {
            QuestTable t = Quests();
            if (t == null) { Out("The quest table didn't load" + (questLoadError.Length > 0 ? " (" + questLoadError + ")." : ".")); return; }
            if (text.Length == 0) { Out("Find which quest? Example: /wp quest ursuin"); return; }
            int total;
            List<QuestHit> hits = t.Find(text, QuestListMax, out total);
            QuestResults = hits;
            RaiseChanged();
            if (hits.Count == 0)
            {
                Out("No quest matches \"" + text + "\". Try the NPC, the item or the monster: /wp quest ursuin.");
                return;
            }
            // one match, or the name itself with nothing else called that: go
            if (start && (total == 1 || (hits[0].Tier == 0 && (hits.Count < 2 || hits[1].Tier != 0))))
            {
                StartQuest(hits[0].Quest);
                return;
            }
            Out(total + (total == 1 ? " quest" : " quests") + " for \"" + text + "\"" + (total > hits.Count ? ", best " + hits.Count + " first" : "")
                + ". Click one, or /wp quest 1:");
            for (int i = 0; i < hits.Count; i++)
                Out((i + 1) + ". " + Link("Q" + hits[i].Quest.Id.ToString(CultureInfo.InvariantCulture), hits[i].Quest.Name) + QuestBrief(hits[i].Quest));
        }

        /// <summary>Search for the window's list: fills QuestResults, says nothing in chat.</summary>
        public void FindQuestsQuiet(string text)
        {
            text = (text ?? "").Trim();
            QuestTable t = Quests();
            int total;
            QuestResults = t == null || text.Length == 0 ? new List<QuestHit>() : t.Find(text, 40, out total);
            RaiseChanged();
        }

        /// <summary>Start row i of the last quest search (the window's list).</summary>
        public void StartQuestResult(int i)
        {
            if (i >= 0 && i < QuestResults.Count) StartHit(QuestResults[i]);
        }

        /// <summary>
        /// Starts a quest picked from a list, at the step the list has for it. A kill task from the tracker comes
        /// with its counter and its kill step: while it is under way (1.8, the Waypoint button) it starts there,
        /// with the count the tracker has for it just now; when the kills are all counted (Hand in, or Waypoint
        /// picked from a list after the last kill), at the step after: the way back to the NPC.
        /// </summary>
        void StartHit(QuestHit h)
        {
            QuestFlag f;
            if (!trackByKey.TryGetValue(h.Counter, out f))        // no counter ("" is no flag's name), or it is off the list
            {
                StartQuest(h.Quest, h.Step);
                return;
            }
            if (TrackRules.KillsDone(f)) StartQuest(h.Quest, h.Step + 1);
            else StartQuest(h.Quest, h.Step, f.Solves, f.Max);
        }

        /// <summary>
        /// Quests to pick from that no search found (the tracker's button, when a flag belongs to several): listed
        /// like a search's hits, in chat and in the window's list, each to be started at its own step.
        /// </summary>
        void OfferQuests(List<QuestHit> all, string heading)
        {
            List<QuestHit> hits = all.Count > QuestListMax ? all.GetRange(0, QuestListMax) : all;
            QuestResults = hits;
            RaiseChanged();
            Out(heading + (all.Count > hits.Count ? " Here are the first " + hits.Count + "." : "") + " Click one, or /wp quest 1:");
            for (int i = 0; i < hits.Count; i++)
                Out((i + 1) + ". " + Link("Q" + hits[i].Quest.Id.ToString(CultureInfo.InvariantCulture), hits[i].Quest.Name) + QuestBrief(hits[i].Quest));
        }

        /// <summary>The row a quest has on the last list, which may say where to start it; null when it isn't on it.</summary>
        QuestHit Offered(Quest q)
        {
            foreach (QuestHit h in QuestResults)
                if (h.Quest == q) return h;
            return null;
        }

        // the two columns of the window's list. A name longer than its column is cut with "...".
        public string QuestRowName(QuestHit h) { return TextFit.Cut(h.Quest.Name, WindowLayout.ColQuest - WindowLayout.Slack); }

        public string QuestRowInfo(QuestHit h)
        {
            Quest q = h.Quest;
            string lv = LevelText(q);
            return (lv.Length > 0 ? "L" + lv + ", " : "") + q.Steps.Length + (q.Steps.Length == 1 ? " step" : " steps");
        }

        static string LevelText(Quest q)
        {
            if (q.MinLevel > 0 && q.MaxLevel > 0) return q.MinLevel.ToString(CultureInfo.InvariantCulture) + "-" + q.MaxLevel.ToString(CultureInfo.InvariantCulture);
            if (q.MinLevel > 0) return q.MinLevel.ToString(CultureInfo.InvariantCulture) + "+";
            if (q.MaxLevel > 0) return "1-" + q.MaxLevel.ToString(CultureInfo.InvariantCulture);
            return "";
        }

        /// <summary>" (level 50+, 3 steps: 22,500,000 xp; a title)"</summary>
        string QuestBrief(Quest q)
        {
            StringBuilder b = new StringBuilder(" (");
            string lv = LevelText(q);
            if (lv.Length > 0) b.Append("level ").Append(lv).Append(", ");
            b.Append(q.Steps.Length).Append(q.Steps.Length == 1 ? " step" : " steps");
            if (q.Reward.Length > 0) b.Append(": ").Append(Short(q.Reward, 46));
            return b.Append(')').ToString();
        }

        internal static string RepeatText(int seconds)
        {
            if (seconds < 0) return "Once per character.";
            if (seconds == 0) return "";
            if (seconds < 45) return "Again after a few seconds.";
            if (seconds < 90) return "Again after a minute.";
            if (seconds < 5400) return "Again after " + ((int)Math.Round(seconds / 60.0)).ToString(CultureInfo.InvariantCulture) + " minutes.";
            if (seconds < 172800)
            {
                int h = (int)Math.Round(seconds / 3600.0);
                return "Again after " + h.ToString(CultureInfo.InvariantCulture) + " hours.";
            }
            return "Again after " + ((int)Math.Round(seconds / 86400.0)).ToString(CultureInfo.InvariantCulture) + " days.";
        }

        // ================================================================== starting, stopping, moving on

        public void StartQuest(Quest q) { StartQuest(q, 0); }

        public void StartQuest(Quest q, int step) { StartQuest(q, step, -1, 0); }

        /// <summary>
        /// Starts a quest at one of its steps, counted from 0. The tracker starts a kill task whose kills are
        /// done at the step after the killing, and one that is under way at its kill step with the count so far:
        /// kills, of how many (kills below 0: no count known; of 0: the table's number).
        /// </summary>
        public void StartQuest(Quest q, int step, int kills, int killsOf)
        {
            if (q == null || q.Steps.Length == 0) return;
            quest = q;
            questStep = step < 0 ? 0 : step >= q.Steps.Length ? q.Steps.Length - 1 : step;
            // a count belongs to the kill step it was asked for, and to no other
            questCarry = questStep == step && q.Steps[questStep].Kind == 'K' ? kills : -1;
            questCarryOf = killsOf;
            questOn = true;
            questSpotPick = -1;
            StringBuilder head = new StringBuilder("Quest: " + q.Name + ".");
            string lv = LevelText(q);
            if (lv.Length > 0)
            {
                head.Append(" Level ").Append(lv);
                int mine = 0;
                try { mine = game.Level; } catch (Exception ex) { lastError = ex.Message; }
                if (mine > 0 && ((q.MinLevel > 0 && mine < q.MinLevel) || (q.MaxLevel > 0 && mine > q.MaxLevel)))
                    head.Append(" (you're ").Append(mine.ToString(CultureInfo.InvariantCulture)).Append(')');
                head.Append('.');
            }
            if (q.Reward.Length > 0) head.Append(" Reward: ").Append(q.Reward).Append('.');
            string rep = RepeatText(q.Repeat);
            if (rep.Length > 0) head.Append(' ').Append(rep);
            Out(head.ToString());
            if (q.Steps.Length > 1)
                for (int i = 0; i < q.Steps.Length; i++)
                    Out((i + 1).ToString(CultureInfo.InvariantCulture) + ". " + q.Steps[i].Text);
            if (q.Cut) Out("This one is a long chain. The list may start partway in.");
            EnterStep(true, false);
        }

        public void StopQuest(bool say)
        {
            if (quest == null)
            {
                if (say) Out("No quest picked.");
                return;
            }
            string name = quest.Name;
            bool had = questOn;
            quest = null;
            questOn = false;
            questSpot = null;
            SaveQuest();
            if (had) Unmark();
            else if (target == null) UpdateLines(false, default(AcPos));     // the window's main page named it as on hold
            UpdateQuestLines();
            if (say) Out("Dropped " + name + ".");
            RaiseChanged();
        }

        /// <summary>Takes the marker away without touching the quest.</summary>
        void Unmark()
        {
            target = null;
            mode = Mode.None;
            entrance = null;
            DropRoute();
            goalDirty = true;
            SafeClear();
            if (Settings.LastTarget.Length > 0) { Settings.LastTarget = ""; SettingsDirty = true; }
            UpdateLines(false, default(AcPos));
        }

        void QuestNext()
        {
            if (quest == null) { Out("No quest picked. /wp quest <text> finds one."); return; }
            questOn = true;
            Advance("");
        }

        void QuestBack()
        {
            if (quest == null) { Out("No quest picked. /wp quest <text> finds one."); return; }
            questOn = true;
            if (questStep == 0) { Out("That's the first step."); EnterStep(false, true); return; }
            questStep--;
            questSpotPick = -1;
            EnterStep(false, true);
        }

        void ResumeQuest()
        {
            questOn = true;
            EnterStep(false, true);
        }

        /// <summary>The current step is done: on to the next, or the quest is finished.</summary>
        void Advance(string why)
        {
            if (quest == null) return;
            if (questStep >= quest.Steps.Length - 1)
            {
                string name = quest.Name;
                quest = null;
                questOn = false;
                questSpot = null;
                SaveQuest();
                Unmark();
                UpdateQuestLines();
                Out((why.Length > 0 ? why + " " : "") + "That was the last step of " + name + ".");
                RaiseChanged();
                return;
            }
            questStep++;
            questSpotPick = -1;
            if (why.Length > 0) Out(why);
            EnterStep(true, false);
        }

        /// <summary>
        /// Puts the marker on the current step and says what it is. skipHave: a step that only gets an item is passed
        /// over when the item is in your pack already (not when you stepped here by hand).
        /// </summary>
        void EnterStep(bool skipHave, bool quiet)
        {
            int carry = questCarry, carryOf = questCarryOf;
            questCarry = -1;
            // steps whose item you already carry: nothing to do there
            while (skipHave && quest != null)
            {
                QuestStep s0 = quest.Steps[questStep];
                if (!s0.WantsItem || questStep >= quest.Steps.Length - 1) break;
                int have = Count(s0);
                if (have < s0.Need) break;
                Out("Step " + StepOf() + ": " + s0.Text + ". You have " + (s0.Need > 1 ? have.ToString(CultureInfo.InvariantCulture) + " of them" : "it") + " already.");
                questStep++;
                questSpotPick = -1;
            }
            if (quest == null) return;
            QuestStep s = quest.Steps[questStep];
            questHave = -1;
            questKills = -1;
            questKillsOf = s.Kind == 'K' ? s.Count : 0;
            if (carry >= 0)
            {
                // a kill task under way, started from the tracker: the count its row shows, and the list's limit.
                // (StartQuest hands a count on for a kill step only. Where the list has no limit, Progress takes
                // the table's number.)
                questKills = carry;
                questKillsOf = carryOf;
            }
            questLookPrimed = false;
            questNearSaid = false;
            questHintSaid = false;
            questAtPortal = false;

            AcPos me; double heading;
            bool haveMe = game.TryGetPlayer(out me, out heading);
            questSpot = PickSpot(s, haveMe, me);
            SaveQuest();
            UpdateQuestLines();

            string count = Progress(s);
            string line = "Step " + StepOf() + ": " + s.Text + count + ".";
            if (questSpot == null)
            {
                Unmark();
                Out(line + (s.WantsItem ? " No place on record for it: the step ticks off when it's in your pack."
                                        : " Nowhere to point the marker for this one. /wp quest next when it's done."));
                RaiseChanged();
                return;
            }
            Place p = new Place();
            p.Kind = PlaceKind.Custom;
            p.Name = questSpot.Name.Length > 0 ? questSpot.Name : s.Text;
            p.Title = Short(s.Text, QuestTitleMax - count.Length) + count;
            p.Pos = questSpot.Pos;
            p.HasZ = questSpot.HasZ;
            p.Key = PlaceTable.Normalize(p.Name);
            Mark(p, false);                  // not SetTarget: that one is for your own marks and puts a quest on hold
            if (quiet) quietRoute = true;    // stepping here by hand, or logging in: one line about the way, not the list
            Out(line + " " + SpotText(s, questSpot, haveMe, me));
            RaiseChanged();
        }

        string StepOf()
        {
            return (questStep + 1).ToString(CultureInfo.InvariantCulture) + " of " + quest.Steps.Length.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>"At 94.2N 59.1W." / "Inside Mage Academy." plus what else there is to know about the place.</summary>
        string SpotText(QuestStep s, QuestSpot sp, bool haveMe, AcPos me)
        {
            int group = table.GroupOf(sp.Pos);
            string name = group != 0 ? table.GroupName(group) : "";
            StringBuilder b = new StringBuilder();
            if (group != 0) b.Append(name.Length > 0 ? "Inside " + name : "Inside a dungeon");
            else b.Append(sp.HasZ ? "At " : "Around ").Append(sp.Pos.MapText);
            if (haveMe && group == table.GroupOf(me))
                b.Append(", ").Append(Geo.FormatDistance(sp.HasZ ? Geo.Distance(me, sp.Pos) : Geo.Distance2D(me, sp.Pos), Settings.Yards)).Append(" from here");
            b.Append('.');
            if (s.Spots.Length > 1)
                b.Append(questSpotPick >= 0 ? " Your pick of " : " The nearest of ").Append(s.Spots.Length.ToString(CultureInfo.InvariantCulture))
                 .Append(" places (/wp quest where lists them).");
            return b.ToString();
        }

        /// <summary>
        /// The place to send you to for a step: the one picked by hand, else the nearest. Near is measured the simple
        /// way: straight there when it is in the space you're in, to the way in when it is inside a dungeon. The fast
        /// route is then worked out to that one place.
        /// </summary>
        QuestSpot PickSpot(QuestStep s, bool haveMe, AcPos me)
        {
            if (s.Spots.Length == 0) return null;
            if (questSpotPick >= 0 && questSpotPick < s.Spots.Length) return s.Spots[questSpotPick];
            if (!haveMe || s.Spots.Length == 1) return s.Spots[0];
            int mine = table.GroupOf(me);
            QuestSpot best = null;
            double bestCost = double.MaxValue;
            foreach (QuestSpot sp in s.Spots)
            {
                double c = SpotCost(sp, me, mine);
                if (c < bestCost) { bestCost = c; best = sp; }
            }
            return best ?? s.Spots[0];
        }

        double SpotCost(QuestSpot sp, AcPos me, int mine)
        {
            int group = table.GroupOf(sp.Pos);
            if (group == mine) return Geo.Distance2D(me, sp.Pos);
            if (mine != 0) return 5e6 + (group != 0 ? 1e6 : 0);          // you're in a dungeon, it isn't in this one: no telling
            Entrance e = table.NearestEntrance(group, me);
            return e != null ? Geo.Distance2D(me, e.Pos) + 150.0 : 4e6;  // inside a dungeon: as far as its door, and then some
        }

        /// <summary>/wp quest where [n]: the places the current step can be done at.</summary>
        bool QuestWhere(string arg)
        {
            if (quest == null) { Out("No quest picked. /wp quest <text> finds one."); return true; }
            QuestStep s = quest.Steps[questStep];
            if (arg.Length > 0)
            {
                int n;
                if (!int.TryParse(arg, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return false;
                if (n < 1 || n > s.Spots.Length) { Out("This step has " + s.Spots.Length + (s.Spots.Length == 1 ? " place." : " places.")); return true; }
                questSpotPick = n - 1;
                questOn = true;
                EnterStep(false, true);
                return true;
            }
            if (s.Spots.Length == 0) { Out("No place on record for this step: " + s.Text + "."); return true; }
            AcPos me; double heading;
            bool haveMe = game.TryGetPlayer(out me, out heading);
            int mine = haveMe ? table.GroupOf(me) : 0;
            Out("Step " + StepOf() + ", " + s.Text + ": " + s.Spots.Length + (s.Spots.Length == 1 ? " place." : " places. /wp quest where 2 picks the second."));
            for (int i = 0; i < s.Spots.Length && i < 12; i++)
            {
                QuestSpot sp = s.Spots[i];
                int group = table.GroupOf(sp.Pos);
                string name = group != 0 ? table.GroupName(group) : "";
                StringBuilder b = new StringBuilder((i + 1).ToString(CultureInfo.InvariantCulture) + ". " + sp.Name + ", ");
                b.Append(group != 0 ? (name.Length > 0 ? "inside " + name : "inside a dungeon") : sp.Pos.MapText);
                if (sp.Count > 1) b.Append(", about ").Append(sp.Count.ToString(CultureInfo.InvariantCulture)).Append(" spawn points around there");
                if (haveMe && group == mine) b.Append(", ").Append(Geo.FormatDistance(Geo.Distance2D(me, sp.Pos), Settings.Yards));
                if (ReferenceEquals(sp, questSpot)) b.Append("  <- the marker");
                Out(b.ToString());
            }
            if (s.Spots.Length > 12) Out("... and " + (s.Spots.Length - 12) + " more.");
            return true;
        }

        void ShowQuest()
        {
            Out("Quest: " + quest.Name + (questOn ? "" : " (on hold: /wp quest brings the marker back, /wp quest clear drops it)") + "."
                + (quest.Reward.Length > 0 ? " Reward: " + quest.Reward + "." : ""));
            for (int i = 0; i < quest.Steps.Length; i++)
                Out((i < questStep ? "done " : i == questStep ? ">> " : "") + (i + 1).ToString(CultureInfo.InvariantCulture) + ". "
                    + quest.Steps[i].Text + (i == questStep ? Progress(quest.Steps[i]) : ""));
        }

        /// <summary>" (7 of 25)" for a step that counts something, once a count is known.</summary>
        string Progress(QuestStep s)
        {
            if (s.Kind == 'K' && questKills >= 0)
                return " (" + questKills.ToString(CultureInfo.InvariantCulture) + " of " + (questKillsOf > 0 ? questKillsOf : s.Count).ToString(CultureInfo.InvariantCulture) + ")";
            if (s.WantsItem && s.Need > 1 && questHave >= 0)
                return " (" + questHave.ToString(CultureInfo.InvariantCulture) + " of " + s.Need.ToString(CultureInfo.InvariantCulture) + ")";
            return "";
        }

        // ================================================================== telling when a step is done

        int Count(QuestStep s)
        {
            try { return game.CountItem(s.Item, s.ItemName); }
            catch (Exception ex) { lastError = ex.Message; return 0; }
        }

        /// <summary>You marked something else, or cleared the marker: the quest waits.</summary>
        void QuestHold(bool say)
        {
            if (quest == null || !questOn) return;
            questOn = false;
            SaveQuest();
            UpdateQuestLines();
            if (say) Out("Your quest is on hold: " + quest.Name + ". /wp quest brings its marker back, /wp quest clear drops it.");
        }

        /// <summary>The ten-times-a-second pass, with your position known.</summary>
        void QuestThink(AcPos me, int now)
        {
            if (quest == null || !questOn) return;
            QuestStep s = quest.Steps[questStep];
            if (s.WantsItem && (!questLookPrimed || unchecked(now - nextQuestLook) >= 0))
            {
                questLookPrimed = true;
                nextQuestLook = unchecked(now + QuestLookMs);
                int have = Count(s);
                if (have != questHave)
                {
                    bool first = questHave < 0;
                    questHave = have;
                    if (have >= s.Need)
                    {
                        Advance(s.Need > 1 ? "You have " + have.ToString(CultureInfo.InvariantCulture) + " " + s.ItemName + "." : "Got " + s.ItemName + ".");
                        return;
                    }
                    if (!first || have > 0) Retitle(s);
                }
            }
            // a spawn area has no exact spot to arrive at: say when you're in it
            if (questSpot != null && !questSpot.HasZ && !questNearSaid && target != null && mode == Mode.Direct
                && Geo.Distance2D(me, questSpot.Pos) <= QuestAreaNear)
            {
                questNearSaid = true;
                Out(questSpot.Name + " spawn around here.");
            }
        }

        /// <summary>The count on the marker's upper line.</summary>
        void Retitle(QuestStep s)
        {
            if (target == null || !questOn) return;
            string p = Progress(s);
            target.Title = Short(s.Text, QuestTitleMax - p.Length) + p;
            frameText = null;
            UpdateQuestLines();
        }

        /// <summary>You're standing at the step's place. Says so; returns false when the usual line should be said.</summary>
        bool QuestArrived()
        {
            if (quest == null || !questOn || questSpot == null) return false;
            if (!questSpot.HasZ) return true;      // the middle of a spawn area: "they spawn around here" has said it
            QuestStep s = quest.Steps[questStep];
            string hint = "";
            // nothing in chat or in the pack says that a thing was used, a monster with no words on record killed,
            // or a chest opened for whatever is in it (1.7.1: the chests that have a timer of their own)
            if (!questHintSaid && s.Say.Length == 0 && (s.Kind == 'U' || s.Kind == 'D' || (s.Kind == 'C' && s.Item == 0)))
            {
                questHintSaid = true;
                hint = " /wp quest next when that's done.";
            }
            Out("You're at " + target.Name + "." + hint);
            return true;
        }

        /// <summary>A line of chat, as the game shows it.</summary>
        void QuestChat(string text)
        {
            if (quest == null || !questOn || string.IsNullOrEmpty(text) || text.Length > 4000) return;
            if (text.StartsWith("[WP]", StringComparison.Ordinal)) return;
            // what you said yourself proves nothing
            if (text.StartsWith("You say,", StringComparison.Ordinal) || text.StartsWith("You tell ", StringComparison.Ordinal)
                || text.StartsWith("You shout,", StringComparison.Ordinal)) return;
            QuestStep s = quest.Steps[questStep];

            if (s.Kind == 'K')
            {
                Match m = KillRe.Match(text);
                if (!m.Success || !Names(s, m.Groups["what"].Value)) return;
                int n;
                int.TryParse(m.Groups["n"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
                if (m.Groups["done"].Success) { Advance("Task complete."); return; }
                int of;
                if (int.TryParse(m.Groups["of"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out of) && of > 0) questKillsOf = of;
                questKills = n;
                Retitle(s);
                return;
            }
            if (s.Kind == 'G')
            {
                // "You give Ivory Crafter Ursuin Fang." / "You allow Clemenza to examine your Voracious Eater Jaw."
                bool give = text.StartsWith("You give ", StringComparison.Ordinal), show = text.StartsWith("You allow ", StringComparison.Ordinal);
                if (give || show)
                {
                    string rest = text.Substring(give ? 9 : 10);
                    foreach (string name in s.Names)
                        if (name.Length > 0 && rest.StartsWith(name, StringComparison.OrdinalIgnoreCase)
                            && (s.ItemName.Length == 0 || Has(rest, s.ItemName)))
                        {
                            Advance("");
                            return;
                        }
                    return;
                }
            }
            if (s.Say.Length >= 8)
            {
                // The table knows a piece of what the game says when this step goes through. With @ in front it is
                // something the step's NPC tells you alone: then that is how the line has to begin, so the same
                // words from anyone else ("Here you go!") don't count.
                if (s.Say[0] != '@') { if (Has(text, s.Say)) Advance(""); }
                else if (Has(text, s.Say.Substring(1)) && Tells(s, text)) Advance("");
                return;
            }
            // no piece on record: the NPC talking to you is as much as there is to go by
            if (s.Kind == 'T' && Tells(s, text)) Advance("");
        }

        /// <summary>Is this line one of the step's NPCs telling you something? A step with no names takes anyone's.</summary>
        static bool Tells(QuestStep s, string text)
        {
            if (s.Names.Length == 0) return text.IndexOf(" tells you", StringComparison.Ordinal) > 0;
            foreach (string name in s.Names)
                if (name.Length > 0 && text.StartsWith(name + " tells you", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Is the monster in a kill line ("Polar Ursuins") one of the step's?</summary>
        static bool Names(QuestStep s, string plural)
        {
            if (s.Names.Length == 0) return true;
            foreach (string name in s.Names)
            {
                if (name.Length < 3) continue;
                // the game makes its own plurals (Ursuin -> Ursuins, Wolf -> Wolves): all but the last letter is enough
                if (plural.IndexOf(name.Substring(0, name.Length - 1), StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        /// <summary>Going into portal space: was it the portal the step is about?</summary>
        void QuestPortalEnter()
        {
            questAtPortal = false;
            if (quest == null || !questOn || questSpot == null || !enterValid) return;
            QuestStep s = quest.Steps[questStep];
            if (s.Kind != 'E') return;
            questAtPortal = table.GroupOf(enterMe) == table.GroupOf(questSpot.Pos) && Geo.Distance(enterMe, questSpot.Pos) <= QuestPortalNear;
        }

        /// <summary>Out of portal space somewhere else.</summary>
        void QuestLanded()
        {
            if (!questAtPortal) return;
            questAtPortal = false;
            if (quest == null || !questOn) return;
            if (quest.Steps[questStep].Kind == 'E') Advance("");
        }

        // ================================================================== remembering it

        void SaveQuest()
        {
            string s = quest == null ? "" : quest.Name.Replace('|', '/') + "|" + questStep.ToString(CultureInfo.InvariantCulture) + "|" + (questOn ? "1" : "0");
            if (s != Settings.Quest)
            {
                Settings.Quest = s;
                SettingsDirty = true;
            }
        }

        /// <summary>After login: the quest this character was on, where it left off. One line in chat.</summary>
        void RestoreQuest()
        {
            RestoreQuestState();
            // the window's main page names a quest on hold when nothing is marked: this character's, not the last one's
            if (target == null) UpdateLines(false, default(AcPos));
        }

        void RestoreQuestState()
        {
            quest = null;
            questOn = false;
            questSpot = null;
            questSpotPick = -1;
            QuestResults = new List<QuestHit>();
            UpdateQuestLines();
            string s = Settings.Quest;
            if (string.IsNullOrEmpty(s)) return;
            string[] f = s.Split('|');
            int step;
            if (f.Length < 3 || !int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out step)) return;
            QuestTable t = Quests();
            Quest q = null;
            if (t != null)
                foreach (Quest x in t.All)
                    if (x.Name.Replace('|', '/') == f[0]) { q = x; break; }      // the name as SaveQuest wrote it
            if (q == null || step < 0 || step >= q.Steps.Length)
            {
                Settings.Quest = "";
                SettingsDirty = true;
                return;
            }
            quest = q;
            questStep = step;
            questOn = f[2] == "1";
            if (questOn) EnterStep(false, true);
            else
            {
                UpdateQuestLines();
                Out("Quest on hold: " + q.Name + ", step " + StepOf() + ". /wp quest brings its marker back, /wp quest clear drops it.");
            }
        }

        void UpdateQuestLines()
        {
            string a = "No quest", b = "", c = "";
            if (quest != null)
            {
                QuestStep s = quest.Steps[questStep];
                double room = WindowLayout.Inner - WindowLayout.Slack;
                a = TextFit.Cut(quest.Name, room);
                // a count ("(7 of 25)") stays readable however long the step's own words are
                TextFit.Wrap((questOn ? "" : "On hold. ") + StepOf() + ": " + s.Text, Progress(s), room, out b, out c);
            }
            if (a != QuestLine || b != QuestStepLine || c != QuestStepLine2)
            {
                QuestLine = a;
                QuestStepLine = b;
                QuestStepLine2 = c;
                RaiseChanged();
            }
        }

        string QuestStatusLine()
        {
            QuestTable t = questTable;
            string table = t != null ? t.All.Count + " quests on record" + (t.Stamp.Length > 0 ? " (" + t.Stamp + ")" : "")
                         : questLoadError.Length > 0 ? "the quest table didn't load (" + questLoadError + ")"
                         : "the quest table is read when you first ask for a quest";
            if (quest == null) return "Quests: none picked; " + table + ".";
            QuestStep s = quest.Steps[questStep];
            return "Quest: " + quest.Name + ", step " + StepOf() + " (" + s.Text + Progress(s) + ")" + (questOn ? "" : ", on hold")
                + (s.Say.Length > 0 ? "; waiting for \"" + s.Say.TrimStart('@') + "\" in chat" : s.WantsItem ? "; waiting for the item in your pack" : "")
                + ". " + char.ToUpperInvariant(table[0]) + table.Substring(1) + ".";
        }
    }
}
