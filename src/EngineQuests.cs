// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// EngineQuests.cs - quests: finding one, walking its steps with the marker, and telling when a step is done.
// The steps come from Quests.cs (a table worked out from the server's data). The marker and the fast routes
// are the same ones every waypoint gets: a quest step is a waypoint that moves on by itself.
//
// What tells that a step is done is only ever something the game shows you anyway: a line in chat ("You give
// Ivory Crafter Ursuin Fang.", "You have killed 25 Polar Ursuins! Your task is complete!", the NPC's answer),
// what is in your pack, or a trip through a portal. Nothing is asked of the server.
//
// 1.14: the same lines say when an NPC around you hands you a quest (one with a ! over it). Its ! goes.
// 1.15: the quest is then shown in chat with what it pays, its name a link that starts it at the step after
// the talk (/wp autostart on: it starts by itself, as it did in 1.14).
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
        // ---- a step's monsters in sight (1.9)
        /// <summary>How often the game is asked which of the step's monsters it shows around you.</summary>
        internal const int PreyLookMs = 1000;
        /// <summary>m: a monster counts as in sight this close, and the one the marker is on stays its own this far.</summary>
        internal const double PreyRange = 300.0, PreyKeep = 350.0;
        /// <summary>Another one takes the marker only when it is clearly nearer: under this share of the distance, and by this many meters.</summary>
        internal const double PreySwitch = 0.6, PreySwitchMeters = 10.0;
        /// <summary>m: the arrow over your head is aimed again when the monster has moved this far.</summary>
        internal const double PreyArrowMeters = 3.0;
        /// <summary>The game not saying what it shows, this many looks in a row: no more asking until something changes.</summary>
        internal const int PreyFailsMax = 3;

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
        bool questLookPrimed, questNearSaid, questHintSaid;
        int questPortalSteps;               // the portal you went into just now ticks off this many steps when you land: 0, 1, or 2 (1.10)
        int preyId;                         // the monster in sight that the marker stands on (the game's id for it); 0 = none
        AcPos preyPos, preyArrow;           // where that monster is, and where the arrow over your head was last aimed
        string preyName = "";
        int nextPreyLook, preyFails;
        bool preyLookPrimed, preySaid;
        string preyError = "";              // the game can't be asked what it shows: the marker stays on the step's place
        readonly List<Creature> preySeen = new List<Creature>();
        /// <summary>1.11: the step's other monsters within reach of you, nearest first. Each gets a diamond of its own.</summary>
        readonly List<Creature> preyMarks = new List<Creature>();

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
        /// <summary>The monster in sight the marker stands on (the game's id for it); 0 = none. And why the game isn't asked, if it isn't.</summary>
        internal int PreyId { get { return preyId; } }
        internal string PreyError { get { return preyError; } }
        /// <summary>The monsters that have a diamond of their own just now, nearest first (the game's ids for them).</summary>
        internal int[] PreyMarks
        {
            get
            {
                int[] ids = new int[preyMarks.Count];
                for (int i = 0; i < ids.Length; i++) ids[i] = preyMarks[i].Id;
                return ids;
            }
        }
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

        /// <summary>
        /// " Level 80+." and, where your level is outside what the quest asks for, " Level 80+ (you're 60).". ""
        /// for a quest that asks for none. mine: your level, 0 = not known.
        /// </summary>
        static string LevelWords(Quest q, int mine)
        {
            string lv = LevelText(q);
            if (lv.Length == 0) return "";
            bool outside = mine > 0 && ((q.MinLevel > 0 && mine < q.MinLevel) || (q.MaxLevel > 0 && mine > q.MaxLevel));
            return " Level " + lv + (outside ? " (you're " + mine.ToString(CultureInfo.InvariantCulture) + ")" : "") + ".";
        }

        /// <summary>
        /// 1.15: what a quest pays, the experience first and in figures for your level: " XP: 2,000,000. Also:
        /// a title." With no experience in it: " Reward: Adventurer's Token." With no reward on record: "".
        /// </summary>
        string RewardWords(Quest q, int mine)
        {
            string rest;
            string xp = LevelMath.XpWords(q.Reward, mine, Settings.XpBonus, out rest);
            if (xp.Length == 0) return q.Reward.Length > 0 ? " Reward: " + q.Reward + "." : "";
            return " XP: " + xp + "." + (rest.Length > 0 ? " Also: " + rest + "." : "");
        }

        /// <summary>
        /// 1.15: a quest an NPC handed you, for the chat: its name as a link that starts it at this step, the
        /// level it asks for, what it pays, how soon it can be done again, and the step it goes on with.
        /// </summary>
        string OfferWords(Quest q, int step)
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            int mine = XpLevel();
            StringBuilder b = new StringBuilder(Link("R" + q.Id.ToString(inv) + "." + step.ToString(inv), q.Name)).Append('.');
            b.Append(LevelWords(q, mine)).Append(RewardWords(q, mine));
            string rep = RepeatText(q.Repeat);
            if (rep.Length > 0) b.Append(' ').Append(rep);
            string text = q.Steps[step].Text;
            b.Append(" Step ").Append((step + 1).ToString(inv)).Append(" of ").Append(q.Steps.Length.ToString(inv)).Append(": ")
             .Append(text).Append(text.EndsWith(".", StringComparison.Ordinal) ? "" : ".");
            return b.Append(" Click the name to start it.").ToString();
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
            // (your level is asked for only where the quest has one to hold it against)
            head.Append(LevelWords(q, LevelText(q).Length > 0 ? XpLevel() : 0));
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
                // 1.14: done, and it can be had again any time: nothing holds its NPC's ! back any more. (Not so
                // when the talk that hands it out was all there is to it: that talk has just happened.)
                if (quest.Repeat == 0 && questStep != TalkOf(quest)) npcTaken.Remove(quest);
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
            questPortalSteps = 0;
            preySaid = false;
            RetryPrey();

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

        // ------------------------------------------------------------------ a step's monsters in sight

        /// <summary>Is a creature by this name one of the things a step is done at? Names compare without case.</summary>
        public static bool Wanted(string name, string[] names)
        {
            if (string.IsNullOrEmpty(name) || names == null) return false;
            for (int i = 0; i < names.Length; i++)
                if (string.Equals(name, names[i], StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>The marker follows a step that has you kill something (a kill task, a boss, a monster to loot), with a place of its own.</summary>
        bool PreyStep()
        {
            if (!Settings.Snap || preyError.Length > 0 || quest == null || !questOn || target == null) return false;
            char k = quest.Steps[questStep].Kind;
            return k == 'K' || k == 'L' || k == 'D';
        }

        void DropPrey()
        {
            preyId = 0;
            preyMarks.Clear();
        }

        /// <summary>A setting changed or a step came up: ask the game again, right away.</summary>
        void RetryPrey()
        {
            preyError = "";
            preyFails = 0;
            preyLookPrimed = false;
        }

        /// <summary>Close enough to count: in the space you're in, and within so many meters over the ground.</summary>
        bool InReach(AcPos me, AcPos p, double meters)
        {
            return table.ZoneOf(me) == table.ZoneOf(p) && Geo.Distance2D(me, p) <= meters;
        }

        /// <summary>
        /// 1.11: within reach of an attack: in the space you're in and no farther from you than the reach that is
        /// set, up and down counted (an arrow has to fly it).
        /// </summary>
        bool Marked(AcPos me, AcPos p)
        {
            return table.ZoneOf(me) == table.ZoneOf(p) && Geo.Distance(me, p) <= Settings.Reach;
        }

        /// <summary>
        /// A step that has you kill something: is one of its monsters in sight? Then the marker stands on the
        /// nearest, and stays on that one until it is gone or another is clearly nearer. Asks the game what it
        /// shows around you once a second, and where the marker's own monster is at every pass. Only reads.
        /// False: the marker stands on the step's place, as ever.
        /// </summary>
        bool QuestPrey(AcPos me, int now)
        {
            if (!PreyStep())
            {
                DropPrey();
                return false;
            }
            QuestStep s = quest.Steps[questStep];
            try
            {
                // the one the marker is on: still there, still one of them, and where?
                if (preyId != 0)
                {
                    AcPos p; string name;
                    if (game.TryGetObject(preyId, out p, out name) && Wanted(name, s.Names) && InReach(me, p, PreyKeep)) preyPos = p;
                    else
                    {
                        DropPrey();                 // killed, gone or left behind: look for the next one now
                        preyLookPrimed = false;
                    }
                }
                // 1.11: the others' diamonds follow them the same way. One that is gone, called something else or
                // out of reach loses its diamond now; one that comes into reach gets its diamond at the next look.
                for (int i = preyMarks.Count - 1; i >= 0; i--)
                {
                    Creature c = preyMarks[i];
                    string name;
                    if (game.TryGetObject(c.Id, out c.Pos, out name) && Wanted(name, s.Names) && Marked(me, c.Pos)) preyMarks[i] = c;
                    else preyMarks.RemoveAt(i);
                }
                if (!preyLookPrimed || unchecked(now - nextPreyLook) >= 0)
                {
                    preyLookPrimed = true;
                    nextPreyLook = unchecked(now + PreyLookMs);
                    preySeen.Clear();
                    if (!game.TryGetCreatures(s.Names, preySeen))
                    {
                        if (++preyFails >= PreyFailsMax) preyError = "the game didn't say which monsters it shows";
                    }
                    else
                    {
                        preyFails = 0;
                        int best = -1;
                        double bestAway = double.MaxValue;
                        for (int i = 0; i < preySeen.Count; i++)
                        {
                            Creature c = preySeen[i];
                            if (c.Id == 0 || !Wanted(c.Name, s.Names) || !InReach(me, c.Pos, PreyRange)) continue;
                            double away = Geo.Distance(me, c.Pos);
                            if (away < bestAway) { bestAway = away; best = i; }
                        }
                        if (best >= 0 && preySeen[best].Id != preyId)
                        {
                            double mine = preyId != 0 ? Geo.Distance(me, preyPos) : double.MaxValue;
                            // don't hop between two that are about equally far: the other has to be clearly nearer
                            if (preyId == 0 || (bestAway < mine * PreySwitch && mine - bestAway >= PreySwitchMeters))
                            {
                                Creature c = preySeen[best];
                                preyId = c.Id;
                                preyPos = c.Pos;
                                preyName = c.Name ?? "";
                                if (!preySaid)
                                {
                                    preySaid = true;
                                    // (1.11: with what the others get, and the command that says how far out)
                                    Out(preyName + " in sight: the marker goes on the nearest one"
                                        + (Settings.Reach > 0 ? ", a diamond on every other one within " + Settings.Reach.ToString(CultureInfo.InvariantCulture)
                                                                + " m (/wp reach)" : "")
                                        + ". /wp snap off keeps the marker on the step's place.");
                                }
                            }
                        }
                        // 1.11: every other one of them within reach gets a diamond of its own, the nearest first
                        preyMarks.Clear();
                        for (int i = 0; i < preySeen.Count; i++)
                        {
                            Creature c = preySeen[i];
                            if (c.Id != 0 && c.Id != preyId && Wanted(c.Name, s.Names) && Marked(me, c.Pos)) preyMarks.Add(c);
                        }
                        preyMarks.Sort(delegate(Creature a, Creature b)
                        {
                            int byDistance = Geo.Distance(me, a.Pos).CompareTo(Geo.Distance(me, b.Pos));
                            return byDistance != 0 ? byDistance : a.Id.CompareTo(b.Id);
                        });
                        if (preyMarks.Count > MarkerFrame.MaxMarks) preyMarks.RemoveRange(MarkerFrame.MaxMarks, preyMarks.Count - MarkerFrame.MaxMarks);
                    }
                }
            }
            catch (Exception ex)
            {
                // whatever the game or Decal did there: the marker goes back to the step's place and stays
                preyError = ex.GetType().Name + ": " + ex.Message;
            }
            return preyId != 0;
        }

        /// <summary>For /wp status: what the marker does about a step's monsters in sight.</summary>
        string PreyStatus()
        {
            if (!Settings.Snap) return " Monsters in sight: not looked for (/wp snap on).";
            if (preyError.Length > 0) return " Monsters in sight: not looked for after an error (" + preyError + "); /wp snap on tries again.";
            if (preyId != 0)
                return " The marker is on the nearest " + preyName + " in sight"
                    + (preyMarks.Count > 0 ? "; " + preyMarks.Count.ToString(CultureInfo.InvariantCulture) + " more within "
                                             + Settings.Reach.ToString(CultureInfo.InvariantCulture) + " m "
                                             + (preyMarks.Count == 1 ? "has" : "have") + " a diamond" : "") + ".";
            return "";
        }

        // ------------------------------------------------------------------ the NPCs around you (1.12)

        /// <summary>A step of a quest that is done at an NPC: the talk a quest begins with, or a coming back.</summary>
        internal struct NpcStep
        {
            public Quest Quest;
            public int Step;
            public QuestSpot Spot;
            public bool Begins;
        }

        /// <summary>An NPC in sight with an icon of its own over it.</summary>
        internal struct NpcMark
        {
            public int Id;                  // the game's id for it; 0 = this place is empty
            public AcPos Pos;
            public string Key;              // bang or question, as it comes or with _green or _gray after it
            public string Name;
            public double Away;
        }

        internal const int NpcLookMs = 1000;
        /// <summary>How far around you NPCs get an icon: over the ground, in the space you're in.</summary>
        internal const double NpcRange = 150.0;
        /// <summary>An NPC the game shows is the table's NPC of that name when it stands this close to where the table has it.</summary>
        internal const double NpcSpotNear = 8.0;
        /// <summary>
        /// A quest's level against yours: at 0.9 of your level or more it is a match (the ! as it comes), at 0.7 or
        /// more it is somewhat below you (green), under that far below you (gray). What a level takes grows with
        /// about its fourth power, so these are where a reward sized for the quest's level has shrunk to about a
        /// sixth and a sixteenth of one of your levels.
        /// </summary>
        internal const double LevelNear = 0.90, LevelFar = 0.70;

        /// <summary>A quest that can be had from an NPC in sight just now (1.14): the talk it begins with.</summary>
        internal struct NpcOpen
        {
            public int Id;                  // the game's id for the NPC
            public string Name;             // as the game shows it
            public double Away;             // how far it stood from you at the last look
            public Quest Quest;
            public int Step;                // the talk, counted from 0
        }

        Dictionary<string, List<NpcStep>> npcIndex;     // by name, lower case; made the first time it is needed
        QuestTable npcIndexOf;
        readonly NpcMark[] npcMarks = new NpcMark[MarkerFrame.MaxNpcs];
        readonly List<Creature> npcSeen = new List<Creature>();
        readonly List<PackItem> npcPack = new List<PackItem>();
        readonly List<NpcMark> npcFound = new List<NpcMark>();
        // 1.14: the quests that can be had from the NPCs in sight (the ones a ! stands for), as of the last look;
        // and the quests an NPC has handed you since your quest list was last read: the list can't know of
        // those yet, so they are kept here until it does (TakenSettle), or until you log off.
        readonly List<NpcOpen> npcOpen = new List<NpcOpen>();
        readonly List<Quest> npcTaken = new List<Quest>();
        readonly List<NpcOpen> takeGot = new List<NpcOpen>();
        bool takeSaid;
        int nextNpcLook, npcFails, npcSeenCount;
        bool npcLookPrimed, npcPackRead, npcPackKnown, npcSaid;
        string npcError = "";               // the game can't be asked which NPCs it shows: no icons over them

        /// <summary>The NPCs that have an icon just now, by their place in the frame (the game's id and the icon; 0 and "" = empty).</summary>
        internal NpcMark[] NpcMarks { get { return npcMarks; } }
        internal string NpcError { get { return npcError; } }
        /// <summary>The quests that can be had from the NPCs in sight just now (1.14).</summary>
        internal List<NpcOpen> NpcOpens { get { return npcOpen; } }
        /// <summary>Has an NPC handed you this quest since your quest list was last read (1.14)?</summary>
        internal bool NpcTook(Quest q) { return npcTaken.Contains(q); }

        /// <summary>
        /// The color of a quest's icon for a character of this level, as what comes after the icon's name: ""
        /// (the icon as it comes, yellow) for a quest about your level, or above it, or with nothing on record to
        /// go by; "_green" for one somewhat below you; "_gray" for one far below you. (A level that isn't known
        /// counts as 0: everything is a match.)
        /// </summary>
        internal static string Tint(Quest q, int level)
        {
            int ql = q.Level;
            if (ql <= 0 || ql >= level * LevelNear) return "";
            return ql >= level * LevelFar ? "_green" : "_gray";
        }

        /// <summary>Which icon a quest's "!" is for a character of this level: bang, bang_green or bang_gray.</summary>
        internal static string BangFor(Quest q, int level) { return "bang" + Tint(q, level); }

        /// <summary>The same for its "?": the quest you hand something in for, or come back to (1.12).</summary>
        internal static string QuestionFor(Quest q, int level) { return "question" + Tint(q, level); }

        /// <summary>
        /// Money is no errand: an NPC who takes trade notes or pyreals sells you something for them, and you always
        /// carry some. No ? for those.
        /// </summary>
        internal static bool Money(string item)
        {
            return item.StartsWith("Trade Note", StringComparison.Ordinal) || item == "Pyreal" || item == "Pyreals";
        }

        /// <summary>The first step of a quest that asks something of you; -1 = none does.</summary>
        static int FirstAsked(Quest q)
        {
            for (int i = 0; i < q.Steps.Length; i++)
                if (Asked.IndexOf(q.Steps[i].Kind) >= 0) return i;
            return -1;
        }

        /// <summary>
        /// The talk a quest begins with, counted from 0: the first thing it asks of you, when that is a talk and
        /// the talk that hands it out (the one a ! stands for). -1 = it begins some other way.
        /// </summary>
        internal static int TalkOf(Quest q)
        {
            int first = FirstAsked(q);
            return first >= 0 && LookOf(q, first) == StepLook.Bang ? first : -1;
        }

        /// <summary>
        /// The NPCs of the quest table by name: where a quest begins (its first talk, when that is the talk that
        /// hands it out), where an item is handed in, and where a kill task has you come back to.
        /// </summary>
        Dictionary<string, List<NpcStep>> NpcIndex(QuestTable t)
        {
            if (npcIndex == null || !ReferenceEquals(npcIndexOf, t))
            {
                npcIndex = BuildNpcIndex(t);
                npcIndexOf = t;
            }
            return npcIndex;
        }

        internal static Dictionary<string, List<NpcStep>> BuildNpcIndex(QuestTable t)
        {
            Dictionary<string, List<NpcStep>> index = new Dictionary<string, List<NpcStep>>(StringComparer.Ordinal);
            foreach (Quest q in t.All)
            {
                int talk = TalkOf(q);
                for (int i = 0; i < q.Steps.Length; i++)
                {
                    QuestStep s = q.Steps[i];
                    NpcStep n = new NpcStep();
                    if (i == talk) n.Begins = true;
                    else if (s.Kind == 'G' && s.Item != 0 && !Money(s.ItemName)) n.Begins = false;
                    else if (s.Kind == 'T' && i > 0 && q.Steps[i - 1].Kind == 'K') n.Begins = false;
                    else continue;
                    n.Quest = q;
                    n.Step = i;
                    foreach (QuestSpot sp in s.Spots)
                    {
                        if (!sp.HasZ || sp.Name.Length == 0) continue;
                        string key = sp.Name.ToLowerInvariant();
                        List<NpcStep> at;
                        if (!index.TryGetValue(key, out at)) index[key] = at = new List<NpcStep>();
                        n.Spot = sp;
                        at.Add(n);
                    }
                }
            }
            return index;
        }

        /// <summary>
        /// May you take this quest, as far as can be told? Your level is within what its NPC asks for, and what
        /// it needs you to have (being a member of its society) is on your list of quest flags.
        /// </summary>
        bool NpcFits(Quest q, int level, QuestTies ties)
        {
            if (level > 0 && ((q.MinLevel > 0 && level < q.MinLevel) || (q.MaxLevel > 0 && level > q.MaxLevel))) return false;
            if (ties == null) return true;
            foreach (string need in ties.NeedsOf(q.Id))
            {
                QuestFlag g;
                if (!trackByKey.TryGetValue(need, out g) || g.Solves < 1) return false;
            }
            return true;
        }

        /// <summary>Is one of the quest's own timers on your list still running, or used up for good?</summary>
        bool NpcWaits(Quest q, long utc, QuestTies ties)
        {
            if (ties == null) return false;
            foreach (string timer in ties.TimersOf(q.Id))
            {
                QuestFlag g;
                if (trackByKey.TryGetValue(timer, out g) && (TrackRules.Spent(g) || TrackRules.Left(g, utc) > 0)) return true;
            }
            return false;
        }

        /// <summary>Is the quest handed out already? One of its kill counters is on your list.</summary>
        bool NpcBegun(Quest q, QuestTies ties)
        {
            if (ties == null) return false;
            foreach (string counter in ties.CountersOf(q.Id))
                if (trackByKey.ContainsKey(counter)) return true;
            return false;
        }

        /// <summary>Are the kills of the kill step before this step all counted? (The step's number, counted from 1, is the index of the one after it.)</summary>
        bool NpcKillsDone(Quest q, int step, QuestTies ties)
        {
            if (ties == null) return false;
            foreach (string counter in ties.CountersOf(q.Id))
            {
                QuestFlag g;
                if (!trackByKey.TryGetValue(counter, out g) || !TrackRules.KillsDone(g)) continue;
                foreach (QuestTie tie in ties.Of(counter, QuestTies.Kills))
                    if (tie.Quest == q.Id && (tie.Step == 0 || tie.Step == step)) return true;
            }
            return false;
        }

        /// <summary>How many of an item the pack that was just read holds: by its class id, or failing that by its name (as IGame.CountItem counts).</summary>
        internal static int CountIn(List<PackItem> pack, int classId, string name)
        {
            int n = 0;
            foreach (PackItem p in pack)
            {
                bool same = classId != 0 && p.ClassId == classId;
                if (!same && !string.IsNullOrEmpty(name)) same = string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase);
                if (same) n += p.Count > 0 ? p.Count : 1;
            }
            return n;
        }

        /// <summary>Do you carry what this hand-in step asks for? The pack is read once for a look, and only when a step asks.</summary>
        bool NpcCarries(QuestStep s)
        {
            if (!npcPackRead)
            {
                npcPackRead = true;
                npcPack.Clear();
                npcPackKnown = game.TryGetPack(npcPack);
            }
            return npcPackKnown && CountIn(npcPack, s.Item, s.ItemName) >= s.Need;
        }

        /// <summary>The better of two icons for one NPC: any ? before any !, and of each the one as it comes before green before gray.</summary>
        static int NpcRank(string key)
        {
            switch (key)
            {
                case "question": return 6;
                case "question_green": return 5;
                case "question_gray": return 4;
                case "bang": return 3;
                case "bang_green": return 2;
                case "bang_gray": return 1;
                default: return 0;
            }
        }

        void ClearNpcs()
        {
            for (int i = 0; i < npcMarks.Length; i++) npcMarks[i] = new NpcMark();
            npcOpen.Clear();                // no icons: nothing an NPC says is taken for a quest handed out
        }

        /// <summary>Logged off: the next character is told once what the icons are, like this one was.</summary>
        void NpcLogoff()
        {
            ClearNpcs();
            RetryNpcs();
            npcSaid = false;
            npcTaken.Clear();               // the next character has its own quests
            takeSaid = false;
        }

        /// <summary>A setting changed, or the world did: ask the game again, right away.</summary>
        void RetryNpcs()
        {
            npcError = "";
            npcFails = 0;
            npcLookPrimed = false;
        }

        /// <summary>
        /// Once a second: which of the NPCs the game shows around you have a quest you can take now (the !, in
        /// the color of its level against yours), and which wait for something you have (the ?): an item in your
        /// pack that they take, or a kill task whose kills are done. Only reads; nothing is selected or sent.
        /// </summary>
        void NpcThink(AcPos me, int now)
        {
            if (!Settings.Npcs || npcError.Length > 0)
            {
                ClearNpcs();
                return;
            }
            if (npcLookPrimed && unchecked(now - nextNpcLook) < 0) return;
            npcLookPrimed = true;
            nextNpcLook = unchecked(now + NpcLookMs);
            try { NpcLook(me); }
            catch (Exception ex)
            {
                // whatever the game or Decal did there: no icons over NPCs until something changes (they go at the next pass)
                npcError = ex.GetType().Name + ": " + ex.Message;
            }
        }

        void NpcLook(AcPos me)
        {
            npcSeen.Clear();
            if (!game.TryGetNpcs(npcSeen))
            {
                if (++npcFails >= PreyFailsMax) npcError = "the game didn't say which NPCs it shows";
                return;                     // (one miss: what was there a second ago stays)
            }
            npcFails = 0;
            npcSeenCount = npcSeen.Count;
            npcPackRead = false;
            // (the quest table is read the first time it is needed: here, that is the first time an NPC is in sight)
            QuestTable t = npcSeen.Count > 0 ? Quests() : null;
            if (t == null)
            {
                ClearNpcs();
                return;
            }
            Dictionary<string, List<NpcStep>> index = NpcIndex(t);
            QuestTies ties = Ties();
            long utc = UtcClock();
            int level = game.Level;

            npcFound.Clear();
            npcOpen.Clear();
            foreach (Creature c in npcSeen)
            {
                List<NpcStep> steps;
                if (c.Id == 0 || string.IsNullOrEmpty(c.Name) || !InReach(me, c.Pos, NpcRange)) continue;
                if (!index.TryGetValue(c.Name.ToLowerInvariant(), out steps)) continue;
                string key = "";
                double away = Geo.Distance(me, c.Pos);
                foreach (NpcStep s in steps)
                {
                    // another NPC of that name stands somewhere else: this one is the table's when it stands where the table has it
                    if (table.ZoneOf(c.Pos) != table.ZoneOf(s.Spot.Pos) || Geo.Distance(c.Pos, s.Spot.Pos) > NpcSpotNear) continue;
                    if (!NpcFits(s.Quest, level, ties)) continue;
                    QuestStep step = s.Quest.Steps[s.Step];
                    string k;
                    if (s.Begins)
                    {
                        if (NpcWaits(s.Quest, utc, ties) || NpcBegun(s.Quest, ties)) continue;
                        // the quest you follow, past this talk already: it has been handed out, whatever the list says
                        if (ReferenceEquals(quest, s.Quest) && questStep > s.Step) continue;
                        // 1.14: so has one that an NPC handed you since the list was read
                        if (npcTaken.Contains(s.Quest)) continue;
                        // it can be had here and now: what this NPC says may hand it over (QuestTaken)
                        NoteOpen(c, away, s);
                        k = BangFor(s.Quest, level);
                    }
                    else if (key == "question") continue;
                    else if (step.Kind == 'G')
                    {
                        if (NpcWaits(s.Quest, utc, ties) || !NpcCarries(step)) continue;
                        k = QuestionFor(s.Quest, level);
                    }
                    else
                    {
                        if (!NpcKillsDone(s.Quest, s.Step, ties)) continue;
                        k = QuestionFor(s.Quest, level);
                    }
                    if (NpcRank(k) > NpcRank(key)) key = k;
                }
                if (key.Length == 0) continue;
                NpcMark m = new NpcMark();
                m.Id = c.Id;
                m.Pos = c.Pos;
                m.Key = key;
                m.Name = c.Name;
                m.Away = away;
                npcFound.Add(m);
            }
            // more of them than there are places: the nearest
            npcFound.Sort(delegate(NpcMark a, NpcMark b)
            {
                int byDistance = a.Away.CompareTo(b.Away);
                return byDistance != 0 ? byDistance : a.Id.CompareTo(b.Id);
            });
            if (npcFound.Count > npcMarks.Length) npcFound.RemoveRange(npcMarks.Length, npcFound.Count - npcMarks.Length);
            // One that still has something for you keeps its place, so its icon isn't made anew; one that has
            // nothing any more makes room; a new one takes the first place that is free.
            for (int i = 0; i < npcMarks.Length; i++)
            {
                if (npcMarks[i].Id == 0) continue;
                int at = -1;
                for (int j = 0; j < npcFound.Count; j++)
                    if (npcFound[j].Id == npcMarks[i].Id) { at = j; break; }
                if (at < 0) npcMarks[i] = new NpcMark();
                else
                {
                    npcMarks[i] = npcFound[at];
                    npcFound.RemoveAt(at);
                }
            }
            foreach (NpcMark m in npcFound)
                for (int i = 0; i < npcMarks.Length; i++)
                    if (npcMarks[i].Id == 0) { npcMarks[i] = m; break; }
            // the first icon since you logged in: say once what they are, and how to be rid of them
            if (!npcSaid)
                foreach (NpcMark m in npcMarks)
                {
                    if (m.Id == 0) continue;
                    npcSaid = true;
                    Out("NPCs around you: a ! over one with a quest you can take, a ? over one that waits for something you have. Green or gray: that quest is below your level. /wp npcs off turns these off."
                        + (Tracker.Flags.Count > 0 ? "" : " Refresh on the Tracker tab tells it which quests you have done or are waiting on."));
                    break;
                }
        }

        /// <summary>For /wp status: the NPCs around you that have an icon, and why there may be none.</summary>
        string NpcStatus()
        {
            if (!Settings.Npcs) return "NPCs around you: no icons, and a quest one of them hands you is neither shown nor started (/wp npcs on).";
            if (npcError.Length > 0) return "NPCs around you: not looked for after an error (" + npcError + "); /wp npcs on tries again.";
            int bangs = 0, questions = 0;
            foreach (NpcMark m in npcMarks)
            {
                if (m.Id == 0) continue;
                if (m.Key.StartsWith("question", StringComparison.Ordinal)) questions++; else bangs++;
            }
            string list = Tracker.Flags.Count > 0 ? "" : " Your quest list hasn't been read yet (the Tracker tab's Refresh), so quests you have done or are waiting on can't be told apart from new ones.";
            return "NPCs around you: " + npcSeenCount.ToString(CultureInfo.InvariantCulture) + ", " + bangs.ToString(CultureInfo.InvariantCulture)
                + " with a quest for you (!), " + questions.ToString(CultureInfo.InvariantCulture) + " waiting for you (?)."
                + (Settings.AutoStart ? " A quest one of them hands you starts by itself (/wp autostart off)."
                                      : " A quest one of them hands you is shown in chat with a link that starts it (/wp autostart on starts it for you).") + list;
        }

        // ------------------------------------------------------------------ a quest an NPC hands you (1.14)

        /// <summary>Notes a quest that can be had from an NPC in sight: once, however many of the table's places for it the NPC stands at.</summary>
        void NoteOpen(Creature c, double away, NpcStep s)
        {
            foreach (NpcOpen old in npcOpen)
                if (old.Id == c.Id && ReferenceEquals(old.Quest, s.Quest)) return;
            NpcOpen o = new NpcOpen();
            o.Id = c.Id;
            o.Name = c.Name;
            o.Away = away;
            o.Quest = s.Quest;
            o.Step = s.Step;
            npcOpen.Add(o);
        }

        /// <summary>
        /// Is this line what the game says as the NPC of this talk hands the quest out? What a followed quest's
        /// step goes by (Answers), and one thing more, because here nobody asked for anything to start: the
        /// line begins with the words on record or with the NPC's name. What the NPC tells you alone does
        /// anyway. The other words are the game's own line about what the NPC does ("... smiles at you
        /// gently."), and what a player says or acts out comes with that player's name in front: so nobody
        /// can type one of these at you.
        /// </summary>
        static bool HandsOut(QuestStep s, string text)
        {
            if (!Answers(s, text)) return false;
            if (text.StartsWith(s.Say, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (string name in s.Names)
                if (name.Length > 0 && text.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Of two quests that go on the same way after a talk, is the first the plainer one? Fewer steps; of two with as many, the lower number (the one the table has first).</summary>
        static bool Plainer(NpcOpen a, NpcOpen b)
        {
            int la = a.Quest.Steps.Length, lb = b.Quest.Steps.Length;
            return la != lb ? la < lb : a.Quest.Id < b.Quest.Id;
        }

        /// <summary>
        /// 1.14: a line of chat that is what an NPC around you says as it hands out a quest you could take (the
        /// ones a ! stands for). Whatever that talk hands out is yours from here: the ! for it goes, and stays
        /// away until your quest list knows of it or you log off. 1.15: the quest is then shown in chat, with
        /// what it pays and its name as a link that starts it at the step after the talk; with /wp autostart on
        /// it starts by itself instead, as in 1.14. A talk that leads to several quests on record (an NPC with
        /// five kill tasks) has them listed to pick from either way. ticked: the quest you follow took this
        /// line as the sign that its step is done, and goes on; then that is all the line was. (When the line
        /// ended the quest you followed, it may well begin the next one.)
        /// </summary>
        void QuestTaken(string text, bool ticked)
        {
            if (npcOpen.Count == 0 || Idle(text)) return;
            takeGot.Clear();
            foreach (NpcOpen o in npcOpen)
                if (HandsOut(o.Quest.Steps[o.Step], text)) takeGot.Add(o);
            if (takeGot.Count == 0) return;
            // two NPCs of one name in sight: the one you stand nearest to is the one you talked to
            NpcOpen near = takeGot[0];
            foreach (NpcOpen o in takeGot)
                if (o.Away < near.Away || (o.Away == near.Away && o.Id < near.Id)) near = o;
            for (int i = takeGot.Count - 1; i >= 0; i--)
                if (takeGot[i].Id != near.Id) takeGot.RemoveAt(i);
            foreach (NpcOpen o in takeGot) npcTaken.Add(o.Quest);
            for (int i = npcOpen.Count - 1; i >= 0; i--)
                if (npcTaken.Contains(npcOpen[i].Quest)) npcOpen.RemoveAt(i);
            npcLookPrimed = false;          // the ! goes at the next pass, not up to a second from now
            if (ticked) return;

            CultureInfo inv = CultureInfo.InvariantCulture;
            bool start = Settings.AutoStart;
            if (quest != null)
            {
                // the quest you picked is one of them: you were on your way to this talk, and it goes on from there
                foreach (NpcOpen o in takeGot)
                    if (ReferenceEquals(quest, o.Quest))
                    {
                        if (questStep > o.Step) return;         // (you stepped past the talk by hand since the last look)
                        if (questOn || start)
                        {
                            questOn = true;
                            questStep = o.Step;
                            Advance("");
                        }
                        // on hold, and nothing starts by itself: it is shown like any other, to go on with at a click
                        // (unless the talk was all that was left of it: then there is nothing to go on with)
                        else if (o.Step < quest.Steps.Length - 1) Handed(near.Name, o, 1);
                        return;
                    }
                // the quest you follow begins with these very words: its NPC is saying them again (many open with
                // the same words whatever you come for). Nothing new starts over it.
                int talk = TalkOf(quest);
                if (questOn && talk >= 0 && Answers(quest.Steps[talk], text)) return;
            }

            // What the talk leads to: the quests on record that go on after it. Where several go on with the same
            // step, the plainest of them stands for all.
            List<NpcOpen> ways = new List<NpcOpen>();
            int goOn = 0;
            foreach (NpcOpen o in takeGot)
            {
                if (o.Step >= o.Quest.Steps.Length - 1) continue;      // the talk was all there is to that one
                goOn++;
                QuestStep next = o.Quest.Steps[o.Step + 1];
                int at = -1;
                for (int i = 0; i < ways.Count; i++)
                    if (ways[i].Quest.Steps[ways[i].Step + 1].Text == next.Text) at = i;
                if (at < 0) ways.Add(o);
                else if (Plainer(o, ways[at])) ways[at] = o;
            }
            if (ways.Count == 0) return;
            if (ways.Count > 1)
            {
                ways.Sort(delegate(NpcOpen a, NpcOpen b) { return Plainer(a, b) ? -1 : Plainer(b, a) ? 1 : 0; });
                List<QuestHit> hits = new List<QuestHit>();
                foreach (NpcOpen o in ways)
                {
                    QuestHit h = new QuestHit();
                    h.Quest = o.Quest;
                    h.Step = o.Step + 1;
                    hits.Add(h);
                }
                OfferQuests(hits, "That talk with " + near.Name + " begins " + ways.Count.ToString(inv) + " quests on record.");
                return;
            }
            Handed(near.Name, ways[0], goOn);
        }

        /// <summary>
        /// One quest that an NPC handed you. As it comes (1.15): a line in chat that says what it is and what it
        /// pays, its name a link that starts it at the step after the talk. With /wp autostart on: a line that
        /// says who gave it, and it starts; the quest you were on is a click away. goOn: how many quests on
        /// record go on from this talk the way this one does (it is the plainest of them).
        /// </summary>
        void Handed(string npc, NpcOpen way, int goOn)
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            bool start = Settings.AutoStart;
            StringBuilder line = new StringBuilder(npc + " gave you a quest");
            line.Append(start ? "." : ": " + OfferWords(way.Quest, way.Step + 1));
            if (goOn > 1)
                line.Append(" It is the plainest of ").Append(goOn.ToString(inv)).Append(" on record that begin with this talk (/wp quest ")
                    .Append(npc.ToLowerInvariant()).Append(" finds the others).");
            if (start && quest != null)
                line.Append(" You were on ").Append(Link("R" + quest.Id.ToString(inv) + "." + questStep.ToString(inv), quest.Name))
                    .Append(", step ").Append(StepOf()).Append(": click it to go back.");
            if (!takeSaid)
            {
                takeSaid = true;
                line.Append(start ? " /wp autostart off: quests wait until you start them." : " /wp autostart on: quests start by themselves.");
            }
            Out(line.ToString());
            if (start) StartQuest(way.Quest, way.Step + 1);
        }

        /// <summary>
        /// Your quest list has been read, or has changed. A quest an NPC handed you that the list itself holds
        /// back now (its kill count is on it, or its timer runs) is the list's to tell from here on: it says
        /// when the quest can be had again, and the ! shows again then.
        /// </summary>
        void TakenSettle()
        {
            for (int i = npcTaken.Count - 1; i >= 0; i--)
                if (NpcWaits(npcTaken[i], UtcClock(), Ties()) || NpcBegun(npcTaken[i], Ties())) npcTaken.RemoveAt(i);
        }

        // ------------------------------------------------------------------ what a step's marker looks like

        /// <summary>What stands at a step's place, as far as its marker goes (1.11).</summary>
        internal enum StepLook { Diamond, Bang, Question }

        /// <summary>
        /// 1.11: the marker says what stands there. The ! for an NPC who has a quest for you: the talk a quest
        /// begins with. The ? for an NPC who is waiting for you to come back: a hand-in, or a talk later on.
        /// A diamond and no icon for everything else: monsters and things (kill, loot, pick up, a chest, a shop,
        /// a thing to use, a portal).
        /// </summary>
        internal static StepLook LookOf(Quest q, int step)
        {
            switch (q.Steps[step].Kind)
            {
                case 'T': return Begins(q, step) ? StepLook.Bang : StepLook.Question;
                case 'G': return StepLook.Question;
                default: return StepLook.Diamond;
            }
        }

        /// <summary>The kinds of step that ask something of you: a talk, a hand-in, a kill, a thing to get, make or buy.</summary>
        const string Asked = "TGKDLPCMB";

        /// <summary>
        /// Is this the talk that hands a quest out? The table words such a step "... to start". Otherwise it is
        /// the first thing the quest asks of you: no talk, hand-in, kill or thing to get comes before it. Getting
        /// there doesn't count (a portal, a door, something to be), unless the talk is all there is at the end of
        /// the way: then the NPC is where the reward waits.
        /// </summary>
        static bool Begins(Quest q, int step)
        {
            if (q.Steps[step].Text.IndexOf(" to start", StringComparison.Ordinal) >= 0) return true;
            bool way = false;
            for (int i = 0; i < step; i++)
            {
                if (Asked.IndexOf(q.Steps[i].Kind) >= 0) return false;
                if (q.Steps[i].Spots.Length > 0) way = true;
            }
            return !(way && step == q.Steps.Length - 1);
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
            if (!questHintSaid && NoSign(s))
            {
                questHintSaid = true;
                hint = PortalAfter() != null ? " /wp quest next when that's done, or just go on through the next step's portal."
                                             : " /wp quest next when that's done.";
            }
            Out("You're at " + target.Name + "." + hint);
            return true;
        }

        /// <summary>A line that says nothing about the game: none at all, one too long to be one, this plugin's own, or something you said yourself.</summary>
        static bool Idle(string text)
        {
            if (text == null || text.Length > 4000) return true;
            if (text.StartsWith("[WP]", StringComparison.Ordinal)) return true;
            // what you said yourself proves nothing
            return text.StartsWith("You say,", StringComparison.Ordinal) || text.StartsWith("You tell ", StringComparison.Ordinal)
                || text.StartsWith("You shout,", StringComparison.Ordinal);
        }

        /// <summary>
        /// A line of chat, as the game shows it, for the quests: for the one you follow, and (1.14) for one that
        /// an NPC around you may be handing out with it.
        /// </summary>
        void QuestHears(string text)
        {
            int step = questStep;
            QuestChat(text);
            QuestTaken(text, questStep != step);
        }

        /// <summary>A line of chat for the quest you follow: is it the sign that the step you're at is done?</summary>
        void QuestChat(string text)
        {
            if (quest == null || !questOn || Idle(text)) return;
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
            if (Answers(s, text)) Advance("");
        }

        /// <summary>
        /// Is this line what the game says when the step goes through? The table knows a piece of that. With @
        /// in front it is something the step's NPC tells you alone: then that is how the line has to begin, so
        /// the same words from anyone else ("Here you go!") don't count.
        /// </summary>
        static bool Answers(QuestStep s, string text)
        {
            if (s.Say.Length >= 8)
                return s.Say[0] != '@' ? Has(text, s.Say) : Has(text, s.Say.Substring(1)) && Tells(s, text);
            // no piece on record: the NPC talking to you is as much as there is to go by
            return s.Kind == 'T' && Tells(s, text);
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

        /// <summary>
        /// Nothing in chat or in the pack says that this step is done: a thing was used, a monster with no words
        /// on record killed, or a chest opened for whatever is in it (1.7.1: the chests that have a timer of
        /// their own). It is ticked off by hand, or (1.10) by going through the portal of the step after it.
        /// </summary>
        static bool NoSign(QuestStep s)
        {
            return s.Say.Length == 0 && (s.Kind == 'U' || s.Kind == 'D' || (s.Kind == 'C' && s.Item == 0));
        }

        /// <summary>The step after the one you're at, when that one is a portal to go through; null otherwise.</summary>
        QuestStep PortalAfter()
        {
            return questStep + 1 < quest.Steps.Length && quest.Steps[questStep + 1].Kind == 'E' ? quest.Steps[questStep + 1] : null;
        }

        /// <summary>Is the spot you went into portal space at a portal's place?</summary>
        bool AtPortal(QuestSpot sp)
        {
            return table.GroupOf(enterMe) == table.GroupOf(sp.Pos) && Geo.Distance(enterMe, sp.Pos) <= QuestPortalNear;
        }

        /// <summary>
        /// Going into portal space: was it the portal the step is about? Since 1.10 also: was it the portal of the
        /// step after, when the step you're at has no sign of its own (kill the thing, and a portal appears)?
        /// Then going through says that both are done.
        /// </summary>
        void QuestPortalEnter()
        {
            questPortalSteps = 0;
            if (quest == null || !questOn || !enterValid) return;
            QuestStep s = quest.Steps[questStep];
            if (s.Kind == 'E')
            {
                if (questSpot != null && AtPortal(questSpot)) questPortalSteps = 1;
                return;
            }
            QuestStep after = NoSign(s) ? PortalAfter() : null;
            if (after == null) return;
            foreach (QuestSpot sp in after.Spots)
                if (AtPortal(sp)) questPortalSteps = 2;
        }

        /// <summary>Out of portal space somewhere else.</summary>
        void QuestLanded()
        {
            int steps = questPortalSteps;
            questPortalSteps = 0;
            if (steps == 0 || quest == null || !questOn) return;
            string why = "";
            if (steps == 2)
            {
                // the step you were at goes with the portal's own
                why = "Through the portal: steps " + (questStep + 1).ToString(CultureInfo.InvariantCulture) + " and "
                    + (questStep + 2).ToString(CultureInfo.InvariantCulture) + " are done.";
                questStep++;
            }
            Advance(why);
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
                + "." + PreyStatus() + " " + char.ToUpperInvariant(table[0]) + table.Substring(1) + ".";
        }
    }
}
