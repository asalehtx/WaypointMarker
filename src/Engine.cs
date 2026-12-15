// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// Engine.cs - all of WaypointMarker's behavior: commands, lookup, where the marker goes, what it says.
// It only talks to IGame and IDrawer, so the offline tests can run it with fakes.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace WaypointMarker
{
    /// <summary>One row of the window's Favorites list (1.15): a saved place, where it is, how far, and the row's button.</summary>
    public sealed class FavRow
    {
        public string Key = "";         // the saved place's key: what a click on the row goes by
        public string Name = "", Where = "", Distance = "", Action = "";
    }

    public sealed partial class Engine
    {
        public const string Version = "1.19";

        /// <summary>
        /// Who wrote this, and where the license and the source are. /wp about, /wp help and /wp status say them, the DLL's
        /// file properties and the window's Options tab too, and they stay there in a changed version (NOTICE.md, "Additional terms").
        /// </summary>
        public const string Copyright = "Copyright (C) 2026 asalehtx";
        public const string Home = "https://github.com/asalehtx/WaypointMarker";
        public const int LinkId = 5721424;        // our own clickable chat links
        public const int CoordLinkId = 110011;    // the id GoArrow and UtilityBelt put on coordinates in chat

        // ---- tuning knobs ----
        internal const double Hover = 2.2;                 // m above the target point
        internal const double EyeHeight = 1.5;             // m above your feet
        internal const double ArriveMeters = 3.0;
        internal const double FarLift = 0.10;              // far markers float this many meters up per meter out, so rising ground doesn't bury them
        // Sizes. Each part grows with its depth into the screen, so it keeps its size on screen: this many meters per
        // meter of depth. Measured in the game: a picture of size s is about 0.9 s meters tall
        // (the ! inside it 0.76 s), a cube's edge about s, 3D text has capitals about 0.7 s tall and is centered on
        // its spot. The game's default view puts one meter at 60 m on about 18 px of a 1080 px tall screen.
        internal const double IconPerMeter = 0.0557;        // the quest icon: the ! comes to about 45 px
        internal const double NpcIconPerMeter = 0.0446;     // 1.12: the icon over an NPC around you, a little smaller than the marker's own
        internal const double DiamondPerMeter = 0.0223;     // the small diamond under the icon
        internal const double LoneDiamondPerMeter = 0.0429; // the diamond when the icon is off
        internal const double TextPerMeter = 0.0257;        // capitals about 20 px tall
        internal const double MinDepth = 1.0;               // a marker beside or behind the camera still gets a size
        // The depth comes from the game's camera (Camera.cs). When that can't be read, only you are known: the
        // camera is then taken to sit CameraBack meters behind you (2 to 15 m in the screenshots, most often 7 to 15).
        internal const double CameraBack = 10.0;
        // The camera can be a long way from you: zoomed far out, it hangs hundreds of meters over your head and looks
        // straight down (seen in the game: about 460 m up). The marker is laid out for whatever camera draws the
        // screen. 1.3 to 1.5 took a camera more than 150 m away for one that wasn't yours and went by you instead,
        // which left the marker a few pixels tall in that view. Only a position that can't be in the same stretch of
        // world as you is turned down now.
        internal const double CameraMaxAway = 5000.0;
        internal const double FaceAway = 100.0;             // how far back along the line of sight a flat part's face point lies
        // A flat part is turned toward a point. Straight back along a camera that looks straight down, that point is
        // right over the part, which says which way the part faces (up) but not which way its top goes. So the point
        // is nudged this far against the camera's heading: the direction it already lies in whenever the camera isn't
        // vertical, where the nudge changes the tilt by half a degree at most.
        internal const double FaceTurn = 1.0;
        internal const double HeightNoteWithin = 200.0;     // "(23 m down)" joins the distance only this close
        // With the camera and the screen's size known the marker is kept on screen, the way WoW's is: when the spot
        // is off the screen, or so near an edge that the label would be cut off, the marker is pinned at the edge of
        // the screen in the spot's direction. Behind you counts as down: the marker slides along the bottom.
        // How far from the camera a pinned marker stands. Outdoors as far out as a far marker (the range setting), so
        // it sits as steady on screen as one: what the plugin tells Decal may show a frame late, and the closer a
        // thing is to a moving camera, the more a frame shows. Where it points below the horizon it has to stop short
        // of the ground, taken to be level with your feet: PinGroundClear of the way down to it. Indoors the walls
        // are close, so it stays within PinIndoors. Never nearer than PinNear: Decal's coordinates step in
        // millimeters, too coarse to hold a thing still any closer.
        internal const double PinNear = 2.5, PinIndoors = 6.0, PinGroundClear = 0.7;
        internal const double ScreenMargin = 0.02;          // kept clear at the screen's edges, as a tangent: about 20 px
        internal const double PinFloor = 0.45;              // pinned markers stay above this far down from the middle of the screen
                                                            // (1 = the bottom edge): the chat and the bars live below
        // Once you're there the name and distance have done their job: inside LabelHide meters they go, and they
        // come back past LabelShow. The icon and the diamond stay over the spot.
        internal const double LabelHide = 4.0, LabelShow = 6.0;
        // The dark copy behind each label line, in letter heights: this far to the right, behind and below its line,
        // as the screen has it. Without the camera, behind is the direction from you to the marker.
        // Together they stay under the width of a letter's stroke (0.09), so the copy reads as an edge, not as a
        // second line of text (1.1 had 0.06 / 0.04 / 0.08: a clean edge from afar, doubled letters up close).
        internal const double ShadowRight = 0.045, ShadowBack = 0.03, ShadowDown = 0.06;
        // Decal takes positions as 32-bit map coordinates, good to about 2 mm. Small text close to the camera would
        // have its copy less than that behind it, and the copy could come out in front. So: never less than this.
        internal const double EdgeMinBack = 0.02;
        const int TickMs = 100, TextMs = 250, TestMs = 90000;
        const double TestAhead = 12.0;            // the test row stands this far in front of you: all of it fits on screen

        // ---- the fast way to a far target (Route.cs works it out; this file shows it and learns your recalls)
        const int PlanMs = 500;                   // the way from where you are is looked at again this often
        const int WhoMs = 5000;                   // your level and Run skill, and which recall spells you know
        const int StuckMs = 12000;                // standing at a route's portal this long without going through: say how to skip it
        const int LsWindowMs = 40000;             // /ls takes a good 15 seconds to send you off; dying a little less
        const int CastWindowMs = 12000;           // a recall spell: the cast, and you are off within seconds
        const int StillMs = 1000;                 // not having moved for this long is standing still
        const int TieWindowMs = 30000;            // a tie spell: from casting to the game saying it took
        const int LandWaitMs = 300;               // out of portal space: give the game this long to say where you are
        // A different way has to beat the one you're on by this much before the marker moves there: 15% and
        // 15 seconds. Taking a route at all, instead of running straight to the target, has to clear the same bar.
        internal const double KeepFactor = 1.15, KeepSeconds = 15.0;
        /// <summary>A run this short (seconds) can't be beaten by any route under that rule: don't even look.</summary>
        internal const double TooClose = KeepSeconds + RoutePlanner.Hop * KeepFactor;
        internal const double PortalNear = 6.0;         // m: a portal this close as you go into portal space is the one you took
        internal const double SamePortal = 2.0;         // m: two records of a portal's spot this close are the same portal
        internal const double SameLanding = 30.0;       // m: coming out this close to where the table says is the landing it knows
        internal const double JumpMeters = 30.0;        // m: coming out this close to where you went in isn't a trip
        internal const double SameRecall = 15.0;        // m: a recall that lands this close to last time hasn't changed
        internal const double StillMeters = 0.3;        // m: less than this isn't moving
        internal const double RecallMove = 12.0;        // m: a recall takes you from where you called it (the server gives up past 8 m)
        internal const double NewRecall = 60.0;         // m: one that lands this far from last time is worth a line in chat
        internal const double StuckMeters = 12.0;       // m: this close to a route's portal counts as standing at it
        internal const double WalkedOff = 150.0;        // m: this far from where a recall step came up, you're not recalling
        internal const double LifestoneSeconds = 20.0;  // /ls: the animation, then the trip
        internal const double SpellSeconds = 12.0;      // a recall spell: the cast, the wait, the trip
        public const int SpellPortalTie1 = 47, SpellPortalRecall1 = 48, SpellLifestoneRecall = 1635, SpellLifestoneTie = 2644,
                         SpellPortalRecall = 2645, SpellPortalTie2 = 2646, SpellPortalRecall2 = 2647;
        /// <summary>
        /// Your own recalls, by the key Settings.Recalls keeps them under. The first five are typed commands; the game
        /// tells everyone nearby when one starts ("<your character> is recalling home."). The rest are spells, by number.
        /// </summary>
        static readonly string[] OwnRecalls = { "ls", "hr", "mp", "ah", "hom", "1635", "48", "2647", "2645" };
        /// <summary>How the game's line about a typed recall goes on after your name, and which recall that is.</summary>
        static readonly string[][] RecallLines = {
            new string[] { " is recalling to the lifestone", "ls" },
            new string[] { " is recalling home", "hr" },
            new string[] { " is recalling to the marketplace", "mp" },
            new string[] { " is going to the Allegiance hometown", "ah" },
            new string[] { " is recalling to the Allegiance housing", "hom" },
            new string[] { " is going to the PK", "other" },             // the arenas: somewhere, but nowhere to plan with
        };

        enum Mode { None, Direct, Entrance, NoWayIn, OtherDungeon, InsideIt, Route, Prey }

        static readonly Regex LocRe = new Regex(
            @"(?:0x)?(?<cell>[0-9A-Fa-f]{8})\s*\[?\s*(?<x>-?\d+(?:\.\d+)?)[\s,]+(?<y>-?\d+(?:\.\d+)?)[\s,]+(?<z>-?\d+(?:\.\d+)?)\s*\]?(?<rest>.*)$");
        static readonly Regex MapRe = new Regex(
            @"(?<ns>\d+(?:\.\d+)?)\s*(?<nsd>[NnSs])[\s,]+(?<ew>\d+(?:\.\d+)?)\s*(?<ewd>[EeWw])(?:\s+(?<z>-?\d+(?:\.\d+)?)(?=\s|$))?(?<rest>.*)$");
        static readonly Regex RotRe = new Regex(@"^(\s*-?\d+\.\d+){4}");

        readonly IGame game;
        readonly IDrawer drawer;
        public readonly Settings Settings = new Settings();
        public readonly SavedPlaces Saved = new SavedPlaces();
        PlaceTable table = new PlaceTable();

        Place target;
        Mode mode = Mode.None;
        Entrance entrance;
        Mode preyFrom = Mode.None;          // what the marker was doing before a monster in sight took it
        bool inPortal, arrived, drawn, drawBroken, testShown;
        bool labelNear;                     // you're close enough that the label is put away
        // what the ten-times-a-second pass decided; the every-frame pass draws from it
        bool live;                          // there is something to draw: the marker, or icons over NPCs around you
        bool liveMain;                      // 1.12: the marker itself is part of it
        readonly AcPos[] liveNpcs = new AcPos[MarkerFrame.MaxNpcs];     // 1.12: where the NPCs' icons go, each in its place
        readonly string[] liveNpcKeys = new string[MarkerFrame.MaxNpcs];    // which icon; "" or null = that place is empty
        AcPos liveMe, liveSpot;
        double liveHeading;
        string liveTitle = "", liveLabel = "";
        string liveIcon = "";               // 1.11: the icon over the marker: bang, question or contract; "" = none, a diamond alone
        string liveTint = "";               // 1.12: the color of the marker's diamonds: "" as they come, "_green" or "_gray" by the level of the quest you follow
        readonly AcPos[] liveMarks = new AcPos[MarkerFrame.MaxMarks];   // 1.11: where the other diamonds go
        int liveMarkCount;
        bool camLive;                       // the last frame was laid out from the game's camera
        double camAway, camDown, camFov;    // the camera as last read: meters from you, degrees down, field of view
        string camWhy = "";                 // why the last read didn't count
        int nextTick, lastNow, lastTextChange, testUntil, failures, pointerSerial;
        bool tickPrimed;
        string frameText;
        string lastError = "";
        string routeError = "";              // the route code failed: routes are off until something changes (like drawBroken)
        bool routeErrorSaid;
        bool haveMe;
        readonly MarkerFrame frame = new MarkerFrame();

        // ---- the fast way
        RoutePlanner planner;
        /// <summary>What this server taught us about its portals. The plugin loads it at login.</summary>
        public readonly TravelNotes Notes = new TravelNotes();
        Route route;                        // the way being shown; null = none (run straight there, or no way on record)
        int routeDone, routeTotal;          // steps behind you, and how many the way had when it was announced
        RouteStep shownStep;                // the step the marker stands on
        bool goalDirty = true, linksDirty = true, recallsDirty = true, forcePlan, planPrimed, quietRoute, jumped;
        int nextPlan, nextWho, nextRecallCheck, level, nearSince;
        bool whoPrimed, recallsPrimed, nearStep, stuckSaid, recallHintSaid, stepStartSet;
        AcPos stepStart;                    // where you stood when a recall step came up
        double runSkill;
        List<Recall> recalls = new List<Recall>();
        readonly Dictionary<string, bool> skipped = new Dictionary<string, bool>();   // recalls left out until you log off
        bool liveSelf;                      // the marker rides over your own head: a recall is done where you stand
        // what may be about to send you through portal space, and what a tie spell is aimed at
        string pendingKey = "";
        int pendingAt, tieSpell, tieAt, landedAt;
        bool tieHasSpot;
        AcPos tieSpot;
        string tieName = "";
        // going through portal space: where you were, what sent you, which portal stood there
        bool haveLast, enterValid, landed, landTimed, enterNearPortal;
        bool haveStill, enterStill, pendingHasSpot;
        int stillSince;
        AcPos lastMe, enterMe, enterPortalPos, stillAt, pendingSpot;
        string enterKey = "", enterPortalName = "";

        /// <summary>Set when a setting or the target changed; the plugin saves and clears it.</summary>
        public bool SettingsDirty;
        /// <summary>Raised when the target, the search results or a setting changed (the window repaints).</summary>
        public event EventHandler Changed;
        /// <summary>Hits of the last search, best first.</summary>
        public List<SearchHit> Results = new List<SearchHit>();
        public string TargetLine = "No waypoint";
        public string DistanceLine = "";

        public Engine(IGame game, IDrawer drawer)
        {
            this.game = game;
            this.drawer = drawer;
            planner = new RoutePlanner(table);
        }

        public PlaceTable Table { get { return table; } }
        /// <summary>How often the routes' map of the world has been worked out (for the tests).</summary>
        internal int PlansMade { get { return planner.Plans; } }
        public Place Target { get { return target; } }
        public bool HasTarget { get { return target != null; } }

        public void SetTable(PlaceTable t)
        {
            table = t ?? new PlaceTable();
            planner = new RoutePlanner(table);
            DropRoute();
            goalDirty = linksDirty = recallsDirty = true;
            planPrimed = false;
            RegroupSaved();
            if (target != null && target.Kind != PlaceKind.Dungeon) target.Group = table.GroupOf(target.Pos);
        }

        public void RegroupSaved()
        {
            foreach (Place p in Saved.Items) p.Group = table.GroupOf(p.Pos);
            FavChanged();
        }

        /// <summary>Saved places are shared by every character on the server. A second game client may have changed them.</summary>
        void SyncSaved()
        {
            try { if (Saved.Refresh()) RegroupSaved(); }
            catch (Exception ex) { lastError = ex.Message; }
        }

        // ================================================================== commands

        /// <summary>Everything after "/wp".</summary>
        public void Command(string arg)
        {
            SyncSaved();
            arg = (arg ?? "").Trim();
            string word = arg, rest = "";
            int sp = arg.IndexOf(' ');
            if (sp > 0) { word = arg.Substring(0, sp); rest = arg.Substring(sp + 1).Trim(); }
            string low = word.ToLowerInvariant();
            Match m;

            switch (low)
            {
                case "":
                case "help":
                case "?":
                    Help();
                    return;
                case "clear":
                case "off":
                    if (rest.Length == 0) { Clear(true); return; }
                    break;
                case "here":
                    {
                        AcPos me; double h;
                        if (!game.TryGetPlayer(out me, out h)) { Out("Can't read your position yet."); return; }
                        SetTarget(Custom(rest.Length > 0 ? rest : "Here", me, true));
                        return;
                    }
                case "sel":
                case "selected":
                    if (rest.Length == 0) { MarkSelected(); return; }
                    break;
                case "find":
                case "search":
                case "list":
                    Find(rest);
                    return;
                case "go":
                case "npc":
                case "mark":
                    Go(rest);
                    return;
                case "save":
                    Save(rest);
                    return;
                case "forget":
                case "unsave":
                    Forget(rest);
                    return;
                case "places":
                case "saved":
                case "favorites":
                    if (rest.Length == 0) { ListSaved(); return; }
                    break;
                case "yards":
                case "meters":
                case "metres":
                    if (rest.Length == 0)
                    {
                        Settings.Yards = low == "yards";
                        Touch();
                        Out("Distances in " + (Settings.Yards ? "yards" : "meters") + ".");
                        return;
                    }
                    break;
                case "icon":
                    SetIcon(rest.ToLowerInvariant());
                    return;
                case "diamond":
                case "arrow":
                case "label":
                case "shadow":
                case "camera":
                case "pin":
                case "click":
                case "snap":
                case "npcs":
                case "autostart":
                    if (Toggle(low, rest.ToLowerInvariant())) return;
                    break;
                case "size":
                case "range":
                case "reach":
                    if (SetNumber(low, rest)) return;
                    break;
                case "test":
                    Test(rest.ToLowerInvariant());
                    return;
                case "status":
                    if (rest.Length == 0) { Status(); return; }
                    break;
                case "about":
                    if (rest.Length == 0) { About(); return; }
                    break;
                case "route":
                case "way":
                    RouteCommand(rest.ToLowerInvariant());
                    return;
                case "recalls":
                    if (rest.Length == 0) { ListRecalls(); return; }
                    break;
                case "recall":
                    if (RecallCommand(rest.ToLowerInvariant())) return;
                    break;
                case "portals":
                    if (PortalsCommand(rest.ToLowerInvariant())) return;
                    break;
                case "quest":
                case "quests":
                case "q":
                    QuestCommand(rest);
                    return;
                case "tracker":
                case "track":
                    TrackCommand(rest);
                    return;
                case "xp":
                    XpCommand(rest);
                    return;
                case "map":
                    MapCommand(rest);
                    return;
            }

            // coordinates?
            if ((m = LocRe.Match(arg)).Success)
            {
                uint cell = uint.Parse(m.Groups["cell"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                string name = RotRe.Replace(m.Groups["rest"].Value, "").Trim();   // a pasted /loc line ends with 4 rotation numbers
                SetTarget(Custom(name, new AcPos(cell, Num(m, "x"), Num(m, "y"), Num(m, "z")), true));
                return;
            }
            if ((m = MapRe.Match(arg)).Success && m.Index == 0)
            {
                SetTarget(FromMapMatch(m));
                return;
            }

            // anything else is a name to look up
            Go(arg);
        }

        void Help()
        {
            Out("WaypointMarker " + Version + ", " + Copyright + ". Type a name and it finds it:");
            Out("/wp <name>: marks the best match (NPC, vendor, town, dungeon, portal or a place you saved). /wp find <text> lists matches.");
            Out("/wp 24.9N 48.5E [height] [name] | /wp <landcell> <x> <y> <z> [name] | /wp here [name] | /wp sel | /wp clear");
            Out("/wp save [name] | /wp forget <name> | /wp places");
            Out("Far targets get the fast way, step by step: /wp route shows it again. /wp route on|off|skip|unskip | /wp recalls | /wp portals");
            Out("/wp quest <text> finds a quest and walks you through it: /wp quest next | back | steps | where | clear");
            Out("/wp tracker: your quest timers, kill counts and one-time quests, read from /myquests. /wp tracker <text> | refresh | help");
            Out("/wp xp: the best experience for your level, what is open to you first. /wp xp all | <text> | hide <text> | bonus <percent> | help");
            Out("/wp map: a map of the land and of the dungeon you're in, with your quests, their items and your marks on it. /wp map help");
            Out("/wp icon bang|question|contract|off | /wp diamond|arrow|label|shadow|camera|pin|snap|npcs|autostart on|off | /wp size 50-300 | /wp range 20-200 | /wp reach 0-300 | /wp yards | /wp meters");
            Out("/wp test puts a row of samples in front of you. /wp status shows what's going on.");
            Out("/wp about: who made this, the license (GNU AGPL v3, no warranty) and where the source is.");
        }

        /// <summary>
        /// The plugin's legal notices, in the license's sense of the word: the copyright line, that there is no warranty,
        /// that you may pass it on under the license, and where the license is. Three lines of chat; nothing else happens.
        /// </summary>
        void About()
        {
            Out("WaypointMarker " + Version + ". " + Copyright + ".");
            Out("Free software under the GNU Affero General Public License, version 3: you may use it, change it and share it under that license. There is no warranty.");
            Out("The license is LICENSE.txt in the zip. A changed version keeps these lines and says that it is changed (NOTICE.txt). Source: " + Home);
        }

        static double Num(Match m, string group)
        {
            return double.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture);
        }

        static Place Custom(string name, AcPos pos, bool hasZ)
        {
            Place p = new Place();
            p.Kind = PlaceKind.Custom;
            p.Name = string.IsNullOrEmpty(name) ? "Waypoint" : name;
            p.Pos = pos;
            p.HasZ = hasZ;
            return p;
        }

        static Place FromMapMatch(Match m)
        {
            double ns = Num(m, "ns") * (m.Groups["nsd"].Value.ToUpperInvariant() == "S" ? -1 : 1);
            double ew = Num(m, "ew") * (m.Groups["ewd"].Value.ToUpperInvariant() == "W" ? -1 : 1);
            bool z = m.Groups["z"].Success;
            return Custom(m.Groups["rest"].Value.Trim(), AcPos.FromMap(ns, ew, z ? Num(m, "z") : 0), z);
        }

        void MarkSelected()
        {
            AcPos pos; string name;
            if (!game.TryGetSelection(out pos, out name)) { Out("Select something first."); return; }
            SetTarget(Custom(name, pos, true));
        }

        // ------------------------------------------------------------------ lookup

        List<SearchHit> Search(string text, int max, out int total)
        {
            AcPos me; double h;
            bool have = game.TryGetPlayer(out me, out h);
            return table.Search(text, have, me, Saved.Items, max, out total);
        }

        void Go(string text)
        {
            if (text.Length == 0) { Out("Mark what? Try /wp Emily Yarow, or /wp find blacksmith."); return; }
            int total;
            List<SearchHit> hits = Search(text, 6, out total);
            Results = hits;
            if (hits.Count == 0)
            {
                Out("Nothing called \"" + text + "\". Try part of the name: /wp find <text>.");
                RaiseChanged();
                return;
            }
            SetTarget(hits[0].Place);
            if (hits.Count > 1)
            {
                StringBuilder b = new StringBuilder("Other matches: ");
                for (int i = 1; i < hits.Count; i++)
                {
                    if (i > 1) b.Append(", ");
                    b.Append(LinkFor(hits[i].Place, hits[i].Place.Name)).Append(Where(hits[i]));
                }
                if (total > hits.Count) b.Append(", and " + (total - hits.Count) + " more (/wp find " + text + ")");
                Out(b.ToString());
            }
        }

        void Find(string text)
        {
            if (text.Length == 0) { Out("Find what? Example: /wp find blacksmith"); return; }
            int total;
            List<SearchHit> hits = Search(text, 8, out total);
            Results = hits;
            RaiseChanged();
            if (hits.Count == 0) { Out("Nothing matches \"" + text + "\"."); return; }
            Out(total + (total == 1 ? " match" : " matches") + " for \"" + text + "\"" + (total > hits.Count ? ", best " + hits.Count + " first" : "") + ". Click one to mark it:");
            for (int i = 0; i < hits.Count; i++)
                Out((i + 1) + ". " + LinkFor(hits[i].Place, hits[i].Place.Name) + Describe(hits[i].Place) + Where(hits[i]));
        }

        /// <summary>Search for the window's list: fills Results, says nothing in chat.</summary>
        public void FindQuiet(string text)
        {
            SyncSaved();
            text = (text ?? "").Trim();
            int total;
            Results = text.Length == 0 ? new List<SearchHit>() : Search(text, 30, out total);
            RaiseChanged();
        }

        // the three columns of the window's list, each cut to what its column shows
        public string RowName(SearchHit h) { return TextFit.Cut(h.Place.Name + Describe(h.Place), WindowLayout.ColName - WindowLayout.Slack); }

        public string RowWhere(SearchHit h) { return WhereOf(h.Place, WindowLayout.ColWhere); }

        /// <summary>Where a place is, for a list's column of this width: the dungeon it is in, or its coordinates.</summary>
        string WhereOf(Place p, int width)
        {
            if (p.Kind == PlaceKind.Dungeon) return "dungeon";
            if (p.Group == 0) return p.Pos.MapText;
            string name = table.GroupName(p.Group);
            return TextFit.Cut(name.Length > 0 ? name : "in a dungeon", width - WindowLayout.Slack);
        }

        public string RowDistance(SearchHit h)
        {
            return h.Distance < double.MaxValue ? Geo.FormatDistance(h.Distance, Settings.Yards) : "?";
        }

        /// <summary>" (Blacksmith)" / " (portal to X)" / " (dungeon)"</summary>
        string Describe(Place p)
        {
            switch (p.Kind)
            {
                case PlaceKind.Npc:
                case PlaceKind.Vendor:
                    return p.Role.Length > 0 ? " (" + p.Role + ")" : (p.Kind == PlaceKind.Vendor ? " (vendor)" : "");
                case PlaceKind.Portal: return p.Role.Length > 0 && p.Role != p.Name ? " (portal to " + p.Role + ")" : " (portal)";
                case PlaceKind.Town: return " (town)";
                case PlaceKind.Dungeon: return " (dungeon)";
                case PlaceKind.Saved: return " (saved)";
                default: return "";             // a lifestone is called Lifestone: that says it
            }
        }

        /// <summary>" 24.9N 48.5E, 1.2 km" / " in Mage Academy, way in 3.4 km"</summary>
        string Where(SearchHit h)
        {
            Place p = h.Place;
            StringBuilder b = new StringBuilder();
            string dungeon = p.Kind == PlaceKind.Dungeon ? "" : table.GroupName(p.Group);
            if (p.Kind == PlaceKind.Dungeon) { }
            else if (p.Group != 0) b.Append(dungeon.Length > 0 ? " in " + dungeon : " in a dungeon");
            else b.Append(" " + p.Pos.MapText);
            if (h.Distance < double.MaxValue)
                b.Append(h.ViaEntrance ? ", way in " + Geo.FormatDistance(h.Distance, Settings.Yards)
                                       : ", " + Geo.FormatDistance(h.Distance, Settings.Yards));
            else if (p.Group != 0 && table.EntrancesOf(p.Group) == null) b.Append(", no way in on record");
            return b.ToString();
        }

        public static string Link(string payload, string text)
        {
            return "<Tell:IIDString:" + LinkId.ToString(CultureInfo.InvariantCulture) + ":" + payload + ">" + text + "</Tell>";
        }

        static string LinkFor(Place p, string text)
        {
            if (p.Id >= 0) return Link("T" + p.Id.ToString(CultureInfo.InvariantCulture), text);
            if (p.Kind == PlaceKind.Saved) return Link("S" + p.Key, text);
            return text;
        }

        /// <summary>A click on one of our chat links.</summary>
        public void Click(string payload)
        {
            if (string.IsNullOrEmpty(payload)) return;
            if (payload[0] == 'T')
            {
                int id;
                if (int.TryParse(payload.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out id)
                    && id >= 0 && id < table.All.Count)
                    SetTarget(table.All[id]);
            }
            else if (payload[0] == 'S')
            {
                SyncSaved();
                foreach (Place p in Saved.Items)
                    if (p.Key == payload.Substring(1)) { SetTarget(p); return; }
            }
            else if (payload[0] == 'Q')
            {
                int id;
                QuestTable t = Quests();
                if (t != null && int.TryParse(payload.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out id))
                {
                    Quest picked = t.ById(id);
                    QuestHit offered = Offered(picked);
                    if (offered != null) StartHit(offered);
                    else StartQuest(picked);
                }
            }
            else if (payload[0] == 'R')
            {
                // "R12.3": quest 12 from its step 3, counted from 0. 1.14: back to the quest you were on when an NPC
                // handed you another. 1.15: the quest an NPC handed you, from the step after the talk.
                int dot = payload.IndexOf('.');
                int id, step;
                QuestTable t = Quests();
                if (t != null && dot > 0 && int.TryParse(payload.Substring(1, dot - 1), NumberStyles.None, CultureInfo.InvariantCulture, out id)
                    && int.TryParse(payload.Substring(dot + 1), NumberStyles.None, CultureInfo.InvariantCulture, out step))
                {
                    Quest back = t.ById(id);
                    if (back != null && step < back.Steps.Length) StartQuest(back, step);
                }
            }
            else if (payload[0] == 'X')
            {
                int id;
                XpTable t = Xp();
                if (t != null && int.TryParse(payload.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out id)
                    && id >= 1 && id <= t.All.Count)
                    XpStart(t.All[id - 1]);
            }
        }

        /// <summary>A click on coordinates in chat that GoArrow or UtilityBelt made clickable.</summary>
        public void CoordClick(string text)
        {
            if (!Settings.ClickCoords || string.IsNullOrEmpty(text)) return;
            Match m = MapRe.Match(text.Trim());
            if (m.Success) SetTarget(FromMapMatch(m));
        }

        /// <summary>Mark row i of the last search (the window's list).</summary>
        public void MarkResult(int i)
        {
            if (i >= 0 && i < Results.Count) SetTarget(Results[i].Place);
        }

        // ------------------------------------------------------------------ saved places

        void Save(string name)
        {
            if (target == null) { Out("Nothing is marked. Mark something first (/wp here marks where you stand)."); return; }
            if (target.Kind == PlaceKind.Dungeon) { Out("A dungeon has no single spot to save. Mark something inside it instead."); return; }
            if (name.Length == 0) name = target.Name;
            bool replaced = Saved.Put(name, target.Pos, target.HasZ, target.Group);
            try { Saved.Save(); }
            catch (Exception ex) { Out("Couldn't write the saved places file: " + ex.Message); return; }
            Out((replaced ? "Updated " : "Saved ") + "\"" + name + "\". /wp " + name + " marks it again.");
            RaiseChanged();
            FavChanged();
        }

        void Forget(string name)
        {
            if (name.Length == 0) { Out("Forget which saved place? /wp places lists them."); return; }
            if (!Saved.Remove(name)) { Out("No saved place called \"" + name + "\"."); return; }
            try { Saved.Save(); }
            catch (Exception ex) { Out("Couldn't write the saved places file: " + ex.Message); return; }
            Out("Forgot \"" + name + "\".");
            RaiseChanged();
            FavChanged();
        }

        void ListSaved()
        {
            if (Saved.Items.Count == 0) { Out("No saved places yet. Mark something, then /wp save <name>."); return; }
            StringBuilder b = new StringBuilder("Saved places: ");
            for (int i = 0; i < Saved.Items.Count; i++)
            {
                if (i > 0) b.Append(", ");
                b.Append(LinkFor(Saved.Items[i], Saved.Items[i].Name));
            }
            Out(b.ToString());
        }

        // ------------------------------------------------------------------ favorites (1.15): the saved places, as the window lists them

        /// <summary>The two tabs under the window's Main tab.</summary>
        public static readonly string[] MarkTabs = { "Find", "Favorites" };
        /// <summary>The word on a row's button, the word it turns into after one click, and the column of the list that holds it.</summary>
        public const string FavForgetWord = "Forget", FavSureWord = "Sure?";
        public const int FavGoColumn = 3;
        /// <summary>The line under the list while there is nothing in it.</summary>
        public const string FavNone = "No favorites yet. Mark a spot or stand on it, type a name, and save it.";

        List<FavRow> favRows = new List<FavRow>();
        /// <summary>The line under the list: what the last click came to, or how many there are.</summary>
        public string FavLine = FavNone;
        string favAsk;                  // the favorite whose Forget was clicked once: its key (null: none)
        string favSaid = "";            // what the last thing done on the tab came to
        bool favWatched;

        public List<FavRow> FavRows { get { return favRows; } }

        /// <summary>
        /// The window says whether its Favorites list is being looked at. Only then is the list kept up to date:
        /// once a second, for the distances and for what another game window on this PC saved or forgot.
        /// </summary>
        public void FavWatch(bool on)
        {
            if (on == favWatched) return;
            favWatched = on;
            favAsk = null;              // a Forget clicked once doesn't wait behind a closed tab
            favSaid = "";
            if (!on) return;
            SyncSaved();
            FavBuild();
        }

        /// <summary>Once a second, from the tracker's pass.</summary>
        void FavSecond()
        {
            if (!favWatched) return;
            SyncSaved();
            FavBuild();
        }

        /// <summary>The saved places changed, by a command or with the character: nothing is being asked about any more, and a list that is being looked at follows.</summary>
        void FavChanged()
        {
            favAsk = null;
            if (favWatched) FavBuild();
        }

        /// <summary>Logged off: what the line said last was for that character, and so was a question that was open.</summary>
        void FavLogoff()
        {
            favSaid = "";
            FavChanged();
        }

        /// <summary>
        /// The window's two save buttons: the marked spot, or the spot you stand on (here), kept under the name
        /// in the box. With no name, a marked spot keeps the name it has. True when it was saved: the window
        /// empties the box. Nothing is said in chat; the line under the list says what happened.
        /// </summary>
        public bool FavSave(string name, bool here)
        {
            favAsk = null;
            name = FavName(name);
            AcPos pos;
            bool hasZ = true;
            if (here)
            {
                double heading;
                if (!game.TryGetPlayer(out pos, out heading)) return FavSay("Can't read your position yet.");
                if (name.Length == 0) return FavSay("Type a name for this spot first.");
            }
            else
            {
                if (target == null) return FavSay("Nothing is marked. Save here keeps the spot you stand on.");
                if (target.Kind == PlaceKind.Dungeon) return FavSay("A dungeon has no single spot to save. Mark something inside it instead.");
                if (name.Length == 0) name = FavName(target.Name);
                pos = target.Pos;
                hasZ = target.HasZ;
            }
            if (PlaceTable.Normalize(name).Length == 0) return FavSay("A name needs a letter or a digit in it.");
            SyncSaved();
            bool replaced = Saved.Put(name, pos, hasZ, table.GroupOf(pos));
            try { Saved.Save(); }
            catch (Exception ex) { return FavSay("Couldn't write the saved places file: " + ex.Message); }
            FavSay((replaced ? "Updated \"" : "Saved \"") + name + "\": " + (here ? "the spot you stand on." : "the marked spot."));
            return true;
        }

        /// <summary>Puts a line under the list. False, for the caller that has nothing more to do.</summary>
        bool FavSay(string what)
        {
            favSaid = what;
            FavBuild();
            return false;
        }

        /// <summary>A name as typed, made fit for a line of the file: no tabs or line breaks, one space between words.</summary>
        static string FavName(string s)
        {
            StringBuilder b = new StringBuilder();
            foreach (char c in s ?? "")
            {
                if (!char.IsWhiteSpace(c) && !char.IsControl(c)) b.Append(c);
                else if (b.Length > 0 && b[b.Length - 1] != ' ') b.Append(' ');
            }
            return b.ToString().TrimEnd();
        }

        /// <summary>
        /// A click on one cell of a row. On the row's button: the first click asks ("Sure?"), a second one on the
        /// same row forgets the place. Anywhere else on a row: the place is marked, and nothing is forgotten.
        /// </summary>
        public void FavClick(int row, int column)
        {
            if (row < 0 || row >= favRows.Count) return;
            string key = favRows[row].Key;
            bool sure = favAsk == key;
            favAsk = null;
            favSaid = "";
            SyncSaved();                // (another game window may have changed the list since it was drawn)
            Place p = null;
            foreach (Place x in Saved.Items)
                if (x.Key == key) { p = x; break; }
            if (p == null) favSaid = "That one is gone: another game window forgot it.";
            else if (column != FavGoColumn) SetTarget(p);
            else if (!sure) favAsk = key;
            else
            {
                Saved.Items.Remove(p);
                try
                {
                    Saved.Save();
                    favSaid = "Forgot \"" + p.Name + "\".";
                }
                catch (Exception ex) { favSaid = "Couldn't write the saved places file: " + ex.Message; }
            }
            FavBuild();
        }

        /// <summary>
        /// Makes the window's list anew from the saved places, and the line under it. The window hears of it
        /// when anything in them changed.
        /// </summary>
        void FavBuild()
        {
            AcPos me; double heading;
            bool have = game.TryGetPlayer(out me, out heading);
            List<FavRow> next = new List<FavRow>();
            string asked = null;
            foreach (Place p in Saved.Items)
            {
                FavRow r = new FavRow();
                r.Key = p.Key;
                r.Name = TextFit.Cut(p.Name, WindowLayout.ColFav - WindowLayout.Slack);
                r.Where = WhereOf(p, WindowLayout.ColFavWhere);
                bool viaEntrance;
                double away = table.DistanceTo(p, have, me, out viaEntrance);
                r.Distance = away < double.MaxValue ? Geo.FormatDistance(away, Settings.Yards) : "?";
                bool mine = favAsk == p.Key;
                r.Action = mine ? FavSureWord : FavForgetWord;
                if (mine) asked = p.Name;
                next.Add(r);
            }
            string line = asked != null ? "Click " + FavSureWord + " to forget \"" + asked + "\". A click anywhere else keeps it."
                        : favSaid.Length > 0 ? favSaid
                        : next.Count == 0 ? FavNone
                        : next.Count.ToString(CultureInfo.InvariantCulture) + (next.Count == 1 ? " favorite" : " favorites")
                          + ", shared by your characters on this server. Click one to mark it.";
            line = TextFit.Cut(line, WindowLayout.Inner - WindowLayout.Slack);
            bool same = line == FavLine && next.Count == favRows.Count;
            for (int i = 0; same && i < next.Count; i++)
                same = next[i].Key == favRows[i].Key && next[i].Name == favRows[i].Name && next[i].Where == favRows[i].Where
                    && next[i].Distance == favRows[i].Distance && next[i].Action == favRows[i].Action;
            if (same) return;
            favRows = next;
            FavLine = line;
            RaiseChanged();
        }

        // ------------------------------------------------------------------ options

        void SetIcon(string v)
        {
            if (v == "off") { Settings.ShowIcon = false; Touch(); Out("Quest icon off."); return; }
            if (v == "on") { Settings.ShowIcon = true; Touch(); Out("Quest icon on (" + Settings.Icon + ")."); return; }
            if (v == "!" || v == "exclamation") v = "bang";
            if (v == "?") v = "question";
            if (v == "contract16") v = "contract";
            if (!Settings.IsIcon(v)) { Out("Icons: bang (the !), question (the ?), contract (the game's quest contract icon), off."); return; }
            Settings.Icon = v;
            Settings.ShowIcon = true;
            Touch();
            Out("Quest icon: " + v + ".");
        }

        bool Toggle(string what, string v)
        {
            bool on;
            if (v == "on") on = true;
            else if (v == "off") on = false;
            else return false;
            switch (what)
            {
                case "diamond": Settings.ShowDiamond = on; break;
                case "arrow": Settings.ShowArrow = on; break;
                case "label": Settings.ShowLabel = on; break;
                case "shadow": Settings.Shadow = on; break;
                case "camera": Settings.Camera = on; break;
                case "pin": Settings.Pin = on; break;
                case "click": Settings.ClickCoords = on; break;
                case "snap": Settings.Snap = on; break;
                case "npcs": Settings.Npcs = on; break;
                case "autostart": Settings.AutoStart = on; break;
            }
            Touch();
            if (what == "autostart")
            {
                Out(on ? "A quest that an NPC with a ! hands you starts by itself: the marker goes to its next step."
                       : "A quest that an NPC with a ! hands you is shown in chat with what it pays: click its name to start it.");
                return true;
            }
            if (what == "npcs")
            {
                Out(on ? "NPCs around you: a ! over each one that has a quest you can take, a ? over each one that waits for something you have. Green or gray: that quest is below your level."
                       : "No icons over the NPCs around you.");
                return true;
            }
            if (what == "snap")
            {
                Out(on ? "A step that has you kill something: when one of them is in sight, the marker goes on the nearest."
                       : "The marker stays on a step's place, also when one of its monsters is in sight.");
                return true;
            }
            if (what == "camera")
            {
                Out(on ? "Going by the game's camera: the marker keeps its size on screen and stands flat to it."
                       : "Not going by the game's camera: the marker is laid out the way 1.2 did it.");
                return true;
            }
            if (what == "pin")
            {
                Out(on ? "The marker stays on screen: when the spot is off it, the marker waits at the edge toward it."
                       : "The marker only shows when the spot itself is on screen.");
                return true;
            }
            string nice = what == "click" ? "Marking coordinates you click in chat" : what == "arrow" ? "Arrow over your head"
                        : what == "label" ? "Name and distance label" : what == "shadow" ? "Dark edge on the label" : "Diamond";
            Out(nice + " " + (on ? "on." : "off."));
            return true;
        }

        bool SetNumber(string what, string v)
        {
            int n;
            if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return false;
            if (what == "size") Settings.SizePercent = n; else if (what == "reach") Settings.Reach = n; else Settings.MaxRange = n;
            Settings.Clamp();
            Touch();
            if (what == "size") Out("Marker size " + Settings.SizePercent + "%.");
            else if (what == "reach")
                Out(Settings.Reach > 0 ? "A step that has you kill something: every one of them within " + Settings.Reach + " m of you gets a diamond."
                                       : "A step that has you kill something: only the nearest one in sight is marked.");
            else Out("Far targets are drawn " + Settings.MaxRange + " m out.");
            return true;
        }

        /// <summary>A setting changed (from a command or the window): redraw with it and save.</summary>
        public void Touch()
        {
            Settings.Clamp();
            SettingsDirty = true;
            drawBroken = false;
            failures = 0;
            frameText = null;
            tickPrimed = false;
            forcePlan = true;            // the routes may just have been switched on or off
            RetryRoutes();
            RetryPrey();
            RetryNpcs();
            RaiseChanged();
        }

        // ------------------------------------------------------------------ target

        /// <summary>Marks a place. A quest being followed is put on hold: its marker is the one being replaced.</summary>
        public void SetTarget(Place p)
        {
            QuestHold(true);
            Mark(p, true);
        }

        void Mark(Place p, bool say)
        {
            target = p.Clone();
            if (target.Kind != PlaceKind.Dungeon) target.Group = table.GroupOf(target.Pos);
            mode = Mode.None;
            entrance = null;
            DropRoute();
            goalDirty = true;
            forcePlan = true;
            quietRoute = false;
            // marking something you're standing next to (/wp here, /wp sel) shouldn't answer "You're at ..."
            AcPos me; double heading;
            arrived = target.Kind != PlaceKind.Dungeon && game.TryGetPlayer(out me, out heading)
                && table.GroupOf(me) == target.Group && Geo.Distance(me, target.Pos) <= ArriveMeters * 4;
            labelNear = false;
            failures = 0;
            drawBroken = false;
            RetryRoutes();
            frameText = null;
            pointerSerial++;
            tickPrimed = false;
            Settings.LastTarget = Serialize(target);
            SettingsDirty = true;

            if (!say) { }
            else if (target.Kind == PlaceKind.Dungeon) Out("Marked " + target.Name + " (dungeon).");
            else
            {
                string where = target.Group != 0
                    ? (table.GroupName(target.Group).Length > 0 ? "inside " + table.GroupName(target.Group) : "inside a dungeon")
                    : "at " + target.Pos.MapText;
                Out("Marked " + target.Name + (target.Role.Length > 0 && target.Kind != PlaceKind.Portal ? ", " + target.Role + "," : "")
                    + " " + where + (target.HasZ ? "" : " (height unknown)") + ".");
            }
            UpdateLines(false, default(AcPos));
            RaiseChanged();
        }

        /// <summary>
        /// /wp clear and the window's Clear button. Each use clears the next thing there is: the marker first
        /// (a quest it belonged to waits on hold), then, with nothing marked, the quest that is left. So a quest
        /// you aren't doing never stays behind where Clear can't reach it.
        /// </summary>
        public void Clear(bool say)
        {
            if (target == null && quest != null)
            {
                string name = quest.Name;
                StopQuest(false);
                if (say) Out("Dropped the quest " + name + ".");
                return;
            }
            bool had = target != null;
            bool followed = quest != null && questOn;
            QuestHold(false);
            target = null;
            mode = Mode.None;
            entrance = null;
            DropRoute();
            goalDirty = true;
            SafeClear();
            if (Settings.LastTarget.Length > 0) { Settings.LastTarget = ""; SettingsDirty = true; }
            UpdateLines(false, default(AcPos));
            if (!say) { }
            else if (!had) Out("Nothing was marked.");
            else if (quest != null)
                Out("Cleared. " + (followed ? "Your quest is on hold: " : "Still on hold: ") + quest.Name
                    + ". /wp clear again drops it, /wp quest brings its marker back.");
            else Out("Cleared.");
            RaiseChanged();
        }

        static string Serialize(Place p)
        {
            return string.Join("|", new string[] {
                p.Kind.ToString(), p.Name.Replace('|', '/'), p.Role.Replace('|', '/'), p.Pos.Cell.ToString("X8"),
                p.Pos.X.ToString("0.##", CultureInfo.InvariantCulture), p.Pos.Y.ToString("0.##", CultureInfo.InvariantCulture),
                p.Pos.Z.ToString("0.##", CultureInfo.InvariantCulture), p.HasZ ? "1" : "0" });
        }

        /// <summary>
        /// Call after login, once this character's settings are loaded. Starts clean (whatever the last character
        /// had marked is dropped) and puts back the target saved in the settings. Quiet: no chat line.
        /// </summary>
        public void RestoreTarget()
        {
            target = null;
            mode = Mode.None;
            entrance = null;
            arrived = false;
            labelNear = false;
            inPortal = false;
            drawBroken = false;
            failures = 0;
            frameText = null;
            tickPrimed = false;
            // a new character: nothing is known yet about who travels, and nothing is in the air
            DropRoute();
            goalDirty = linksDirty = recallsDirty = true;
            whoPrimed = recallsPrimed = planPrimed = false;
            level = 0;
            runSkill = 0;
            skipped.Clear();
            recallHintSaid = false;
            routeError = "";
            routeErrorSaid = false;
            pendingKey = "";
            tieSpell = 0;
            haveLast = enterValid = landed = jumped = false;
            SafeClear();
            UpdateLines(false, default(AcPos));
            RaiseChanged();

            MapRestore();
            string s = Settings.LastTarget;
            if (string.IsNullOrEmpty(s)) { RestoreQuest(); return; }
            string[] f = s.Split('|');
            if (f.Length < 8) { RestoreQuest(); return; }
            try
            {
                Place p = new Place();
                p.Kind = (PlaceKind)Enum.Parse(typeof(PlaceKind), f[0], true);
                p.Name = f[1];
                p.Role = f[2];
                p.Pos = new AcPos(uint.Parse(f[3], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                    double.Parse(f[4], CultureInfo.InvariantCulture), double.Parse(f[5], CultureInfo.InvariantCulture),
                    double.Parse(f[6], CultureInfo.InvariantCulture));
                p.HasZ = f[7] == "1";
                p.Key = PlaceTable.Normalize(p.Name);
                p.Group = p.Kind == PlaceKind.Dungeon ? table.GroupOfBlock(p.Pos.Block) : table.GroupOf(p.Pos);
                target = p;
                mode = Mode.None;
                entrance = null;
                arrived = true;            // don't announce "you're there" right after logging in next to it
                goalDirty = true;
                forcePlan = true;
                quietRoute = true;         // and one line about the way there, not the whole list
                pointerSerial++;
                frameText = null;
                tickPrimed = false;
                UpdateLines(false, default(AcPos));
                RaiseChanged();
            }
            catch (ArgumentException) { }
            catch (FormatException) { }
            catch (OverflowException) { }
            finally { RestoreQuest(); }
        }

        // ================================================================== every frame

        public void PortalEnter()
        {
            inPortal = true;
            SafeClear();
            ClearNpcs();                 // the NPCs around you are behind you now: a fresh look where you land
            RetryNpcs();
            // Where you were, what sent you and which portal stood there: with where you come out, that says
            // where a recall lands or a portal leads.
            enterValid = haveLast;
            enterMe = lastMe;
            enterKey = PendingNow();
            // A recall takes you from where you called it: a spell lets you move not at all, a typed one a few
            // meters. Somewhere else by now, it came to nothing, whatever the game did or didn't say about it.
            // (Dying has no such spot: see Died.)
            if (enterKey.Length > 0 && pendingHasSpot && enterValid && !SameSpot(pendingSpot, enterMe, RecallMove)) enterKey = "";
            pendingKey = "";
            pendingHasSpot = false;
            enterStill = haveStill && unchecked(lastNow - stillSince) >= StillMs;
            enterNearPortal = false;
            enterPortalName = "";
            if (enterValid)
            {
                try { enterNearPortal = game.TryGetPortalNear(enterMe, PortalNear, out enterPortalPos, out enterPortalName); }
                catch (Exception ex) { lastError = ex.Message; enterNearPortal = false; }
                if (enterPortalName == null) enterPortalName = "";
            }
            QuestPortalEnter();
        }

        public void PortalExit()
        {
            inPortal = false;
            SafeClear();                 // anything made before the world was there gets made again
            pointerSerial++;
            frameText = null;
            tickPrimed = false;
            landed = enterValid;         // the look at where you are, a moment after the first one, is the landing
            landTimed = false;
            forcePlan = true;            // and the way from there is another one
            jumped = true;
        }

        public void Logoff()
        {
            TrackLogoff();
            XpLogoff();
            FavLogoff();
            MapLogoff();
            SafeClear();
            NpcLogoff();
            haveMe = false;
            inPortal = false;
            haveLast = enterValid = landed = jumped = false;
            haveStill = pendingHasSpot = false;
            pendingKey = "";
            tieSpell = 0;
        }

        void SafeClear()
        {
            try { drawer.Clear(); }
            catch (Exception ex) { lastError = ex.Message; }
            drawn = false;
            live = false;                // nothing more is drawn until the next ten-times-a-second pass has looked
        }

        /// <summary>
        /// Call every frame with a millisecond clock (Environment.TickCount). Ten times a second it works out where
        /// the marker goes and what it says. On the frames in between it only follows the game's camera, when that
        /// is known: the marker is laid out for the screen, so it has to move when the view does.
        /// </summary>
        public void Tick(int now)
        {
            lastNow = now;
            if (!tickPrimed || unchecked(now - nextTick) >= 0)
            {
                tickPrimed = true;
                nextTick = unchecked(now + TickMs);
                TrackThink(now);            // the quest tracker's timers run with or without a marker
                Think(now);
            }
            else if (live && camLive) Draw(now);
        }

        /// <summary>The ten-times-a-second pass: which spot the marker stands on and what its label says.</summary>
        void Think(int now)
        {
            live = false;
            if (testShown && unchecked(now - testUntil) >= 0)
            {
                testShown = false;
                try { drawer.ClearTest(); } catch (Exception ex) { lastError = ex.Message; }
            }
            if (inPortal) return;

            AcPos me; double heading;
            if (!game.TryGetPlayer(out me, out heading)) return;
            haveMe = true;
            lastMe = me;
            haveLast = true;
            // Moving, or standing still? A portal is something you walk into. A recall, a gem or a summons takes
            // you from where you stand.
            if (!haveStill || !SameSpot(stillAt, me, StillMeters))
            {
                haveStill = true;
                stillAt = me;
                stillSince = now;
            }
            if (landed)
            {
                // Just out of portal space. Give the game a moment to say where you are, then make sense of the
                // trip (which recall or portal it was, where that one lands) before anything is worked out from here.
                if (!landTimed) { landTimed = true; landedAt = now; }
                if (unchecked(now - landedAt) < LandWaitMs) return;
                landed = false;
                Landed(me);
            }

            QuestThink(me, now);
            NpcThink(me, now);
            if (target == null)
            {
                if (!DrawNpcs(me, heading, now) && drawn) SafeClear();
                return;
            }

            int mine = table.GroupOf(me);
            // A step that has you kill something, and one of them is in sight: the marker stands on that one.
            // Nothing is worked out for it, and a way that was being shown waits until none is in sight any more.
            bool prey = QuestPrey(me, now);
            // A far target: is there a faster way than running? Then the marker stands on its next step.
            RouteStep step = null;
            if (prey) { }
            else if (Settings.Routes && routeError.Length == 0)
            {
                try { step = FollowRoute(me, now); }
                catch (Exception ex)
                {
                    // A mistake in the route code must not take the marker down with it. Routes go off, the next look
                    // drops what was shown of the route (the else below) and points the marker straight at the
                    // target, and the error goes up to be written down.
                    routeError = ex.GetType().Name + ": " + ex.Message;
                    if (!routeErrorSaid)
                    {
                        routeErrorSaid = true;
                        Out("The route planner ran into an error and is off for now. The marker points straight at the target, "
                            + "the way 1.3 did. /wp status says what it was; a new waypoint or /wp route on tries again.");
                    }
                    throw;
                }
            }
            else if (route != null) DropRoute();

            Mode newMode;
            Entrance ent = null;
            if (prey) newMode = Mode.Prey;
            else if (step != null) newMode = Mode.Route;
            else if (target.Kind == PlaceKind.Dungeon)
            {
                if (mine == target.Group) newMode = Mode.InsideIt;
                else if (mine != 0) newMode = Mode.OtherDungeon;
                else { ent = table.NearestEntrance(target.Group, me); newMode = ent != null ? Mode.Entrance : Mode.NoWayIn; }
            }
            else if (target.Group == mine) newMode = Mode.Direct;
            else if (mine != 0) newMode = Mode.OtherDungeon;
            else { ent = table.NearestEntrance(target.Group, me); newMode = ent != null ? Mode.Entrance : Mode.NoWayIn; }

            // don't flip between two ways in that are about equally far: the new one has to be 25 m closer
            if (newMode == Mode.Entrance && mode == Mode.Entrance && entrance != null && ent != entrance
                && Geo.Distance2D(me, ent.Pos) > Geo.Distance2D(me, entrance.Pos) - 25.0)
                ent = entrance;

            if (newMode != mode || (newMode == Mode.Entrance && ent != entrance)
                || (newMode == Mode.Route && !ReferenceEquals(step, shownStep)))
            {
                bool first = mode == Mode.None;
                // A monster in sight takes the marker (QuestPrey says so itself). When it gives the marker back,
                // things are as they were before it: nothing to say again about the way in, or the lack of one.
                if (newMode == Mode.Prey) preyFrom = mode;
                bool back = mode == Mode.Prey && (newMode == Mode.Direct || newMode == preyFrom);
                // a route says for itself what comes next, its last leg included
                if (newMode != Mode.Route && !(mode == Mode.Route && newMode == Mode.Direct) && !back) Announce(newMode, ent, first, mine);
                mode = newMode;
                entrance = ent;
                shownStep = step;
                pointerSerial++;
                frameText = null;
                labelNear = false;                                 // the marker stands somewhere else now
                nearStep = false;
                stuckSaid = false;
                stepStartSet = false;
            }

            AcPos spot;
            double spotDist;
            string title, label;                                   // the label's two lines: name, distance
            bool self = false;                                     // the marker rides over your own head
            if (mode == Mode.Route)
            {
                string of = routeTotal < 2 ? "" : "  (" + (routeDone + 1).ToString(CultureInfo.InvariantCulture) + " of "
                          + routeTotal.ToString(CultureInfo.InvariantCulture) + ")";
                title = Short(step.Name, 28);
                if (step.Kind == StepKind.Recall)
                {
                    // nowhere to go: it is done where you stand
                    spot = me;
                    spotDist = 0;
                    self = true;
                    label = step.Recall.How + of;
                    // walking off instead: say once how to get a marker that points somewhere
                    if (!stepStartSet) { stepStart = me; stepStartSet = true; }
                    else if (!stuckSaid && !SameSpot(stepStart, me, WalkedOff))
                    {
                        stuckSaid = true;
                        Out("Not using " + step.Name + "? /wp route skip leaves it out and shows the next best way.");
                    }
                }
                else
                {
                    spot = step.Spot;
                    spotDist = Geo.Distance(me, spot);
                    label = Geo.FormatDistance(spotDist, Settings.Yards) + of;
                    WatchStuck(step, spotDist, now);
                }
            }
            else if (mode == Mode.Direct)
            {
                spot = target.Pos;
                if (!target.HasZ) spot.Z = me.Z;                  // map coordinates only: keep the marker at your height
                double dist = Geo.Distance(me, spot), dz = spot.Z - me.Z;
                spotDist = dist;
                title = target.Title.Length > 0 ? target.Title : Short(target.Name, 28);
                label = Geo.FormatDistance(dist, Settings.Yards);
                if (HeightMatters(dist, dz))               // (a spot with no height on record stands at yours: nothing to note)
                    label += "  (" + Geo.FormatDistance(Math.Abs(dz), Settings.Yards) + (dz > 0 ? " up)" : " down)");

                if (dist <= ArriveMeters && !arrived)
                {
                    arrived = true;
                    if (!QuestArrived()) Out("You're at " + target.Name + ".");
                }
                else if (dist > ArriveMeters * 4) arrived = false;
            }
            else if (mode == Mode.Prey)
            {
                spot = preyPos;
                double dist = Geo.Distance(me, spot), dz = spot.Z - me.Z;
                spotDist = dist;
                title = target.Title.Length > 0 ? target.Title : Short(target.Name, 28);
                label = Geo.FormatDistance(dist, Settings.Yards);
                if (HeightMatters(dist, dz))
                    label += "  (" + Geo.FormatDistance(Math.Abs(dz), Settings.Yards) + (dz > 0 ? " up)" : " down)");
                // the arrow over your head is aimed at a spot: when the monster has moved on, it is aimed again
                if (!SameSpot(preyArrow, spot, PreyArrowMeters)) { preyArrow = spot; pointerSerial++; }
            }
            else if (mode == Mode.Entrance)
            {
                spot = entrance.Pos;
                double dist = Geo.Distance(me, spot);
                spotDist = dist;
                title = target.Kind == PlaceKind.Dungeon ? Short(target.Name, 28)
                      : Short(target.Title.Length > 0 ? target.Title : target.Name, 20) + " via " + Short(entrance.Name, 22);
                label = Geo.FormatDistance(dist, Settings.Yards);
            }
            else
            {
                UpdateLines(true, me);
                if (!DrawNpcs(me, heading, now) && drawn) SafeClear();
                return;
            }

            UpdateLines(true, me);
            if (drawBroken) return;

            if (self) labelNear = false;                           // the label is the whole point of it
            else if (spotDist <= LabelHide) labelNear = true;
            else if (spotDist >= LabelShow) labelNear = false;

            // 1.11: while you follow a quest, the icon says who stands under the marker: the ! over the NPC who has
            // the quest for you, the ? over the NPC who waits for you to come back. Everything else is a thing or a
            // place and gets a diamond with no icon: monsters, items, chests, portals, and what the marker stands on
            // along the way (a step of the fast way, the way into a dungeon). A mark of your own keeps the icon you chose.
            liveIcon = Settings.Icon;
            liveTint = "";
            if (quest != null && questOn)
            {
                // (1.12: the diamonds of the quest you follow have its color too, wherever the marker stands for it)
                liveTint = Tint(quest, game.Level);
                StepLook look = mode == Mode.Direct ? LookOf(quest, questStep) : StepLook.Diamond;
                // (1.12: the ! and the ? in the color of the quest's level against yours)
                liveIcon = look == StepLook.Bang ? BangFor(quest, game.Level) : look == StepLook.Question ? QuestionFor(quest, game.Level) : "";
            }
            // ...and with the marker on one of a step's monsters, the others within reach get a diamond each
            liveMarkCount = 0;
            if (mode == Mode.Prey)
                foreach (Creature c in preyMarks) liveMarks[liveMarkCount++] = c.Pos;

            // 1.12: the NPCs around you that have something for you keep their icons. Not the one the marker
            // itself stands on with an icon of its own: one icon over a head is enough.
            FillNpcs(liveIcon.Length > 0 && Settings.ShowIcon && !self, spot);

            live = true;
            liveMain = true;
            liveMe = me;
            liveHeading = heading;
            liveSpot = spot;
            liveTitle = title;
            liveLabel = label;
            liveSelf = self;
            Draw(now);
        }

        /// <summary>
        /// Hands the NPCs' icons of the last look on to the drawing, each in its place. An NPC the marker stands
        /// on with its own icon is left out. True when there is at least one.
        /// </summary>
        bool FillNpcs(bool marked, AcPos spot)
        {
            bool any = false;
            for (int i = 0; i < npcMarks.Length; i++)
            {
                NpcMark m = npcMarks[i];
                bool show = m.Id != 0 && !(marked && table.ZoneOf(m.Pos) == table.ZoneOf(spot) && Geo.Distance(m.Pos, spot) <= NpcSpotNear);
                liveNpcKeys[i] = show ? m.Key : "";
                if (!show) continue;
                liveNpcs[i] = m.Pos;
                any = true;
            }
            return any;
        }

        /// <summary>
        /// No marker of its own just now (nothing marked, or a target with no marker): the icons over the NPCs
        /// around you show all the same. False when there are none, and nothing is drawn.
        /// </summary>
        bool DrawNpcs(AcPos me, double heading, int now)
        {
            if (drawBroken || !FillNpcs(false, me)) return false;
            live = true;
            liveMain = false;
            liveMe = me;
            liveHeading = heading;
            liveSelf = false;
            Draw(now);
            return true;
        }

        /// <summary>How far up or down the target is only helps once you're near it: 13.7 km out, "23 m down" is noise.</summary>
        static bool HeightMatters(double dist, double dz)
        {
            return Math.Abs(dz) >= 3.0 && dist <= HeightNoteWithin;
        }

        /// <summary>The marker's foot and the three directions it is laid out along.</summary>
        struct View
        {
            public bool Flat;                       // the directions are the game camera's
            public double EyeX, EyeY, EyeZ;         // the camera (or your eyes): meters from the world's south-west corner
            public double X, Y, Z;                  // the middle of the diamond, likewise
            public double Rx, Ry, Rz;               // the screen's right
            public double Ux, Uy, Uz;               // the screen's up
            public double Fx, Fy, Fz;               // into the screen

            /// <summary>
            /// Keeps the marker on screen. The screen reaches tanRight / tanUp from its middle (meters per meter
            /// of depth); the marker needs roomUp above its foot, roomDown below and roomSide to each side (same
            /// unit). If the foot isn't inside what that leaves, it is moved to the edge of that area, on the line
            /// from the area's middle toward where the foot would be seen. A foot beside or behind the camera has
            /// no place on screen: it goes by direction, and the farther behind it is, the more it counts as below.
            /// The moved foot stands farRange meters from the camera, or nearer where that would put it under the
            /// ground (eyeHeight is how far the camera is above it). Returns true when the foot was moved.
            /// </summary>
            public bool Pin(double tanRight, double tanUp, double roomUp, double roomDown, double roomSide, double farRange, double eyeHeight)
            {
                double side = Math.Max(0, tanRight - roomSide - ScreenMargin);
                double top = tanUp - roomUp - ScreenMargin;
                double floor = Math.Max(-PinFloor * tanUp, -tanUp + roomDown + ScreenMargin);
                if (floor > top) floor = top = (floor + top) * 0.5;         // a marker taller than the screen: one line is all there is
                double mid = (top + floor) * 0.5, half = (top - floor) * 0.5;

                double x = (X - EyeX) * Rx + (Y - EyeY) * Ry + (Z - EyeZ) * Rz;
                double y = (X - EyeX) * Ux + (Y - EyeY) * Uy + (Z - EyeZ) * Uz;
                double d = (X - EyeX) * Fx + (Y - EyeY) * Fy + (Z - EyeZ) * Fz;
                if (d > 0.05)
                {
                    double sx = x / d, sy = y / d;
                    if (Math.Abs(sx) <= side && sy <= top && sy >= floor) return false;
                }
                // which way from the middle of the area: toward where it is seen; for d <= 0 by direction, bent down
                double dirX = x, dirY = y - mid * Math.Max(d, 0) - Math.Max(-d, 0);
                double len = Math.Sqrt(dirX * dirX + dirY * dirY);
                if (len < 1e-9) { dirX = 0; dirY = -1; len = 1; }
                dirX /= len; dirY /= len;
                double reach = double.MaxValue;
                if (Math.Abs(dirX) > 1e-12) reach = side / Math.Abs(dirX);
                if (Math.Abs(dirY) > 1e-12) reach = Math.Min(reach, half / Math.Abs(dirY));
                double px = dirX * reach, py = mid + dirY * reach;

                // the line of sight through that point of the screen, one meter long
                double norm = Math.Sqrt(1 + px * px + py * py);
                double lx = (Rx * px + Ux * py + Fx) / norm, ly = (Ry * px + Uy * py + Fy) / norm, lz = (Rz * px + Uz * py + Fz) / norm;
                double range = farRange;
                if (lz < -0.001) range = Math.Min(range, PinGroundClear * Math.Max(eyeHeight, 0.5) / -lz);
                range = Math.Max(PinNear, range);
                X = EyeX + lx * range;
                Y = EyeY + ly * range;
                Z = EyeZ + lz * range;
                return true;
            }

            /// <summary>The point this many meters up the stack, to the right and behind.</summary>
            public PartPose At(double up, double right, double back)
            {
                double x = X + Ux * up + Rx * right + Fx * back;
                double y = Y + Uy * up + Ry * right + Fy * back;
                double z = Z + Uz * up + Rz * right + Fz * back;
                PartPose p = new PartPose();
                p.Lng = (float)Geo.ToMap(x);
                p.Lat = (float)Geo.ToMap(y);
                p.Alt = (float)z;
                if (Flat)
                {
                    // straight back along the line of sight: a part turned this way stands flat to the screen.
                    // (Ry, -Rx) is the way the camera's heading points away from, level, whatever its tilt.
                    p.FaceLng = (float)Geo.ToMap(x - Fx * FaceAway + Ry * FaceTurn);
                    p.FaceLat = (float)Geo.ToMap(y - Fy * FaceAway - Rx * FaceTurn);
                    p.FaceAlt = (float)(z - Fz * FaceAway);
                }
                return p;
            }

            /// <summary>
            /// Where the dark copy of a label line stands: behind the line that is lineUp meters up the stack, and
            /// right and down from it by so many meters. With the camera known, "behind" is along the line of sight
            /// through that line of text, so the copy comes out the same distance right and down of its line
            /// wherever on the screen the marker is. (Straight into the screen would slide it toward the middle.)
            /// </summary>
            public PartPose Behind(double lineUp, double right, double down, double back)
            {
                if (!Flat) return At(lineUp - down, right, back);
                double x = X + Ux * lineUp, y = Y + Uy * lineUp, z = Z + Uz * lineUp;
                double depth = (x - EyeX) * Fx + (y - EyeY) * Fy + (z - EyeZ) * Fz;
                double k = back / Math.Max(MinDepth, depth);
                View from = this;
                from.X = x + (x - EyeX) * k;
                from.Y = y + (y - EyeY) * k;
                from.Z = z + (z - EyeZ) * k;
                return from.At(-down, right, 0);
            }
        }

        /// <summary>The game's camera, if it can be read and is somewhere near you.</summary>
        bool TryCamera(AcPos me, out CameraPose cam)
        {
            string why;
            bool ok;
            try { ok = game.TryGetCamera(out cam, out why); }
            catch (Exception ex) { cam = default(CameraPose); ok = false; why = ex.Message; }
            if (ok)
            {
                double dx = cam.Pos.GlobalX - me.GlobalX, dy = cam.Pos.GlobalY - me.GlobalY, dz = cam.Pos.Z - (me.Z + EyeHeight);
                camAway = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                camDown = Math.Asin(Math.Max(-1.0, Math.Min(1.0, -cam.Fz))) * 180.0 / Math.PI;
                camFov = cam.Fov;
                if (camAway > CameraMaxAway)
                {
                    ok = false;
                    why = "it is " + Math.Round(camAway).ToString("0", CultureInfo.InvariantCulture) + " m from you";
                }
            }
            camWhy = ok ? "" : (string.IsNullOrEmpty(why) ? "no reason given" : why);
            return ok;
        }

        /// <summary>The every-frame pass: lays the marker out for the current view and hands it to the drawer.</summary>
        void Draw(int now)
        {
            AcPos me = liveMe, spot = liveSpot;
            if (liveSelf)
            {
                // over your own head: it has to follow you frame by frame, not ten times a second
                AcPos m; double h;
                if (game.TryGetPlayer(out m, out h)) { me = m; liveMe = m; }
                spot = me;
            }
            double pct = Settings.SizePercent / 100.0;
            bool icon = Settings.ShowIcon && liveIcon.Length > 0, diamond = Settings.ShowDiamond || !icon;

            // The view: where the eye is, and which way is right, up and into the screen.
            CameraPose cam = default(CameraPose);
            View v = new View();
            v.Flat = Settings.Camera && TryCamera(me, out cam);
            camLive = v.Flat;
            double eyeX, eyeY, eyeZ;
            if (v.Flat)
            {
                eyeX = cam.Pos.GlobalX; eyeY = cam.Pos.GlobalY; eyeZ = cam.Pos.Z;
                v.Rx = cam.Rx; v.Ry = cam.Ry; v.Rz = cam.Rz;
                v.Ux = cam.Ux; v.Uy = cam.Uy; v.Uz = cam.Uz;
                v.Fx = cam.Fx; v.Fy = cam.Fy; v.Fz = cam.Fz;
            }
            else { eyeX = me.GlobalX; eyeY = me.GlobalY; eyeZ = me.Z + EyeHeight; }
            v.EyeX = eyeX; v.EyeY = eyeY; v.EyeZ = eyeZ;

            if (!liveMain)
            {
                // 1.12: no marker of its own just now, only the icons over the NPCs around you
                if (!v.Flat) { v.Ux = 0; v.Uy = 0; v.Uz = 1; }
                frame.Visible = false;
                frame.Flat = v.Flat;
                frame.Pinned = false;
                frame.IconKey = "";
                frame.DiamondSize = 0;
                frame.IconSize = 0;
                frame.TextSize = 0;
                frame.Text = "";
                frame.Title = "";
                frame.Edge = false;
                frame.MarkCount = 0;
                frame.Pointer = false;
                LayNpcs(v, eyeX, eyeY, eyeZ, pct);
                Hand();
                return;
            }

            double range = Geo.Place(eyeX, eyeY, eyeZ, spot, Hover, Settings.MaxRange, FarLift, out v.X, out v.Y, out v.Z);

            // How big each part is per meter of its depth into the screen: that is what keeps its size on screen.
            // (a recall step is nothing but its label: it shows even with labels switched off)
            bool label = (Settings.ShowLabel || liveSelf) && !labelNear;
            double dU = diamond ? (icon ? DiamondPerMeter : LoneDiamondPerMeter) * pct : 0;
            double sU = icon ? IconPerMeter * pct : 0;
            double tU = label ? TextPerMeter * pct : 0;
            double topU = dU * 0.5 + sU * 1.05;                    // up the stack to where the label starts

            // Keep it on screen, when the screen is known.
            bool pinned = false;
            if (v.Flat && Settings.Pin && cam.TanRight > 0 && cam.TanUp > 0)
            {
                int letters = Math.Max(liveTitle.Length, liveLabel.Length);
                double roomUp = label ? topU + tU * 2.15 : (icon ? topU : dU * 0.5);    // the name's capitals end 2.06 up
                double roomSide = Math.Max(Math.Max(sU, dU) * 0.5, label ? tU * (0.25 * letters + 0.1) : 0);
                double farRange = me.Indoors ? Math.Min(PinIndoors, Settings.MaxRange) : Settings.MaxRange;
                pinned = v.Pin(cam.TanRight, cam.TanUp, roomUp, dU * 0.5, roomSide, farRange, eyeZ - me.Z);
            }

            double depth;
            if (v.Flat) depth = Math.Max(MinDepth, (v.X - eyeX) * v.Fx + (v.Y - eyeY) * v.Fy + (v.Z - eyeZ) * v.Fz);
            else
            {
                // The camera isn't known, only you are. It is taken to sit CameraBack meters behind you and to look
                // level along the line from you to the marker.
                double east = v.X - me.GlobalX, north = v.Y - me.GlobalY;
                double flat = Math.Sqrt(east * east + north * north);
                if (flat < 0.5)
                {
                    // you're standing under it: go by the way you face
                    double rad = liveHeading * Math.PI / 180.0;
                    east = Math.Sin(rad); north = Math.Cos(rad);
                }
                else { east /= flat; north /= flat; }
                v.Fx = east; v.Fy = north; v.Fz = 0;
                v.Rx = north; v.Ry = -east; v.Rz = 0;              // your right as you look at it
                v.Ux = 0; v.Uy = 0; v.Uz = 1;
                depth = range + CameraBack;
            }

            frame.Visible = true;
            frame.Flat = v.Flat;
            frame.Pinned = pinned;
            frame.IconKey = icon ? liveIcon : "";
            frame.DiamondKey = "diamond" + liveTint;

            frame.Diamond = v.At(0, 0, 0);                         // the spot itself, whether or not the diamond shows
            frame.DiamondSize = (float)(depth * dU);
            frame.IconSize = (float)(depth * sU);
            if (icon) frame.Icon = v.At(depth * (dU * 0.5 + sU * 0.55), 0, 0);

            if (label)
            {
                double t = depth * tU;
                double line1 = depth * topU + t * 0.6, line2 = depth * topU + t * 1.7;
                frame.TextSize = (float)t;
                frame.TextLine = v.At(line1, 0, 0);                // the distance, just above the icon
                frame.TitleLine = v.At(line2, 0, 0);               // the name, one line higher
                // rebuilding text in 3D isn't free: let it change 4 times a second at most
                if (frameText == null || (liveLabel != frameText && unchecked(now - lastTextChange) >= TextMs))
                {
                    frameText = liveLabel;
                    lastTextChange = now;
                }
                frame.Text = frameText;
                frame.Title = liveTitle;

                frame.Edge = Settings.Shadow;
                if (frame.Edge)
                {
                    double back = Math.Max(ShadowBack * t, EdgeMinBack);
                    frame.TextEdge = v.Behind(line1, ShadowRight * t, ShadowDown * t, back);
                    frame.TitleEdge = v.Behind(line2, ShadowRight * t, ShadowDown * t, back);
                }
            }
            else { frame.TextSize = 0; frame.Text = ""; frame.Title = ""; frame.Edge = false; }

            // 1.11: the other diamonds. Each stands over its own monster, pulled in and lifted like the marker
            // itself when it is far, and is as big on screen as the marker's diamond when that one stands alone.
            frame.MarkCount = liveMarkCount;
            for (int i = 0; i < liveMarkCount; i++)
            {
                View m = v;
                double away = Geo.Place(eyeX, eyeY, eyeZ, liveMarks[i], Hover, Settings.MaxRange, FarLift, out m.X, out m.Y, out m.Z);
                double deep = v.Flat ? Math.Max(MinDepth, (m.X - eyeX) * v.Fx + (m.Y - eyeY) * v.Fy + (m.Z - eyeZ) * v.Fz) : away + CameraBack;
                frame.Marks[i] = m.At(0, 0, 0);
                frame.MarkSizes[i] = (float)(deep * LoneDiamondPerMeter * pct);
            }

            frame.Pointer = Settings.ShowArrow && Geo.Distance(me, spot) > 8.0;     // (never for a marker over your own head)
            frame.PointerLat = (float)spot.NS;
            frame.PointerLng = (float)spot.EW;
            frame.PointerAlt = (float)(spot.Z + Hover);
            frame.PointerSerial = pointerSerial;

            LayNpcs(v, eyeX, eyeY, eyeZ, pct);
            Hand();
        }

        /// <summary>
        /// 1.12: the icons over the NPCs around you. Each stands on the point the marker would hover at over that
        /// NPC (over its head), pulled in and lifted the same way when it is far, and keeps one size on screen.
        /// </summary>
        void LayNpcs(View v, double eyeX, double eyeY, double eyeZ, double pct)
        {
            for (int i = 0; i < MarkerFrame.MaxNpcs; i++)
            {
                string key = liveNpcKeys[i];
                if (string.IsNullOrEmpty(key))
                {
                    frame.NpcKeys[i] = "";
                    continue;
                }
                View m = v;
                double away = Geo.Place(eyeX, eyeY, eyeZ, liveNpcs[i], Hover, Settings.MaxRange, FarLift, out m.X, out m.Y, out m.Z);
                double deep = v.Flat ? Math.Max(MinDepth, (m.X - eyeX) * v.Fx + (m.Y - eyeY) * v.Fy + (m.Z - eyeZ) * v.Fz) : away + CameraBack;
                double size = deep * NpcIconPerMeter * pct;
                frame.Npcs[i] = m.At(size * 0.5, 0, 0);
                frame.NpcSizes[i] = (float)size;
                frame.NpcKeys[i] = key;
            }
        }

        /// <summary>Hands the frame to the drawer.</summary>
        void Hand()
        {
            try
            {
                drawer.Apply(frame);
                drawn = true;
                failures = 0;
            }
            catch (Exception ex)
            {
                // 3D objects can go stale (device reset, portal). Drop them and rebuild on the next tick.
                lastError = ex.Message;
                SafeClear();
                if (++failures >= 5)
                {
                    drawBroken = true;
                    Out("Can't draw the marker: " + ex.Message + ". The waypoint is still set; /wp status has details.");
                }
            }
        }

        void Announce(Mode m, Entrance ent, bool first, int mine)
        {
            string dungeon = target.Kind == PlaceKind.Dungeon ? target.Name : table.GroupName(target.Group);
            if (dungeon.Length == 0) dungeon = "a dungeon";
            switch (m)
            {
                case Mode.Entrance:
                    Out((target.Kind == PlaceKind.Dungeon ? "" : target.Name + " is inside " + dungeon + ". ")
                        + "The marker shows the way in: " + ent.Name + " at " + ent.Pos.MapText
                        + (ent.Via.Length > 0 ? ", then through " + ent.Via.Replace(" > ", ", then ") : "") + ".");
                    break;
                case Mode.NoWayIn:
                    Out(target.Name + (target.Kind == PlaceKind.Dungeon ? " has" : " is inside " + dungeon + ", which has")
                        + " no way in on record, so there's no marker. It comes on once you're inside.");
                    break;
                case Mode.OtherDungeon:
                    Out(target.Name + " isn't in " + (table.GroupName(mine).Length > 0 ? table.GroupName(mine) : "the dungeon you're in")
                        + ". The marker comes back when you leave.");
                    break;
                case Mode.InsideIt:
                    Out("You're in " + target.Name + ".");
                    break;
                case Mode.Direct:
                    if (!first && target.Group != 0) Out("You're in " + dungeon + ". The marker is on " + target.Name + " now.");
                    break;
            }
        }

        static string Short(string s, int max)
        {
            return s.Length <= max ? s : s.Substring(0, max - 2).TrimEnd() + "..";
        }

        /// <summary>The two lines the window shows.</summary>
        void UpdateLines(bool have, AcPos me)
        {
            string t, d = "";
            if (target == null)
            {
                t = "No waypoint";
                // the Clear button is on this page: say what it would clear next
                if (quest != null && !questOn) d = "Quest on hold (Clear drops it): " + quest.Name;
            }
            else
            {
                t = target.Name + (target.Role.Length > 0 && target.Kind != PlaceKind.Portal ? " (" + target.Role + ")" : "");
                if (have)
                {
                    switch (mode)
                    {
                        case Mode.Direct:
                            {
                                AcPos spot = target.Pos;
                                if (!target.HasZ) spot.Z = me.Z;
                                double dz = spot.Z - me.Z;
                                d = Geo.FormatDistance(Geo.Distance(me, spot), Settings.Yards) + " " + Geo.Compass(me, spot);
                                if (HeightMatters(Geo.Distance(me, spot), dz))
                                    d += ", " + Geo.FormatDistance(Math.Abs(dz), Settings.Yards) + (dz > 0 ? " above you" : " below you");
                                break;
                            }
                        case Mode.Entrance:
                            d = "Way in: " + entrance.Name + ", " + Geo.FormatDistance(Geo.Distance(me, entrance.Pos), Settings.Yards)
                              + " " + Geo.Compass(me, entrance.Pos);
                            break;
                        case Mode.Prey:
                            d = Geo.FormatDistance(Geo.Distance(me, preyPos), Settings.Yards) + " " + Geo.Compass(me, preyPos)
                              + " (the nearest one in sight)";
                            break;
                        case Mode.Route:
                            {
                                RouteStep s = shownStep;
                                if (s == null) break;
                                d = (routeTotal < 2 ? "Way there: " : (routeDone + 1).ToString(CultureInfo.InvariantCulture) + " of "
                                  + routeTotal.ToString(CultureInfo.InvariantCulture) + ": ") + Short(s.Name, 40);
                                if (s.Kind == StepKind.Recall) d += " (" + s.Recall.How + ")";
                                else d += ", " + Geo.FormatDistance(Geo.Distance(me, s.Spot), Settings.Yards) + " " + Geo.Compass(me, s.Spot);
                                break;
                            }
                        case Mode.NoWayIn: d = "Inside a dungeon with no way in on record"; break;
                        case Mode.OtherDungeon: d = "Not in the dungeon you're in"; break;
                        case Mode.InsideIt: d = "You're in it"; break;
                    }
                }
                else if (target.Kind != PlaceKind.Dungeon && target.Group == 0) d = target.Pos.MapText;
            }
            t = TextFit.Cut(t, WindowLayout.Inner - WindowLayout.Slack);
            d = TextFit.Cut(d, WindowLayout.Inner - WindowLayout.Slack);
            if (t != TargetLine || d != DistanceLine)
            {
                TargetLine = t;
                DistanceLine = d;
                RaiseChanged();
            }
        }

        // ================================================================== the fast way

        /// <summary>After an error in the route code: the next look plans from scratch.</summary>
        void RetryRoutes()
        {
            if (routeError.Length == 0) return;
            routeError = "";
            goalDirty = linksDirty = recallsDirty = true;
            planPrimed = false;
            forcePlan = true;
        }

        void DropRoute()
        {
            route = null;
            shownStep = null;
            routeDone = 0;
            routeTotal = 0;
            nearStep = false;
            stuckSaid = false;
            stepStartSet = false;
        }

        /// <summary>The plugin calls this after it loaded the travel notes file.</summary>
        public void NotesChanged()
        {
            linksDirty = true;
            forcePlan = true;
        }

        /// <summary>Who is travelling, which portals are in play and where the trip goes: whatever changed since the last look.</summary>
        void SyncPlanner(int now)
        {
            if (!whoPrimed || unchecked(now - nextWho) >= 0)
            {
                whoPrimed = true;
                nextWho = unchecked(now + WhoMs);
                int lv = 0;
                double run = 0;
                try { lv = game.Level; run = game.RunSkill; }
                catch (Exception ex) { lastError = ex.Message; }
                if (lv != level) { level = lv; linksDirty = true; }
                runSkill = run;
                planner.Speed = RoutePlanner.SpeedForRunSkill(run);
            }
            if (linksDirty)
            {
                linksDirty = false;
                RebuildLinks();
            }
            if (goalDirty)
            {
                goalDirty = false;
                if (target == null) planner.ClearGoal();
                else if (target.Kind == PlaceKind.Dungeon) planner.SetGoal(target.Name, target.Pos, target.Group, true);
                else planner.SetGoal(target.Name, target.Pos, table.ZoneOf(target.Pos), false);
            }
        }

        /// <summary>
        /// The portals a trip may use: the table's that are open to this character, minus the ones taken off the
        /// routes on this server, with the ones seen in the game on top (what was seen on a spot wins over the table).
        /// </summary>
        void RebuildLinks()
        {
            List<PortalLink> use = new List<PortalLink>();
            foreach (PortalLink k in Notes.Learned)
            {
                k.FromZone = table.ZoneOf(k.From);
                k.ToZone = table.ZoneOf(k.To);
            }
            foreach (PortalLink k in table.Links)
            {
                if (k.Closed) continue;
                if (level > 0 && (level < k.MinLevel || (k.MaxLevel > 0 && level > k.MaxLevel))) continue;
                if (Notes.Closed.Count > 0 && Notes.IsClosed(k.From)) continue;
                if (Notes.Learned.Count > 0 && Notes.LearnedAt(k.From, SamePortal) != null) continue;
                use.Add(k);
            }
            foreach (PortalLink k in Notes.Learned)
                if (!Notes.IsClosed(k.From)) use.Add(k);
            planner.SetLinks(use);
        }

        bool Knows(int spellId)
        {
            try { return game.KnowsSpell(spellId); }
            catch (Exception ex) { lastError = ex.Message; return false; }
        }

        static string RecallName(string key)
        {
            switch (key)
            {
                case "ls": return "Lifestone recall";
                case "hr": return "House recall";
                case "mp": return "Marketplace recall";
                case "ah": return "Allegiance hometown recall";
                case "hom": return "Mansion recall";
                case "1635": return "Lifestone Recall spell";
                case "48": return "Primary Portal Recall";
                case "2647": return "Secondary Portal Recall";
                case "2645": return "Portal Recall";
                default: return "Recall " + key;
            }
        }

        /// <summary>A recall you type has letters for a key; a spell has its number.</summary>
        static bool IsTyped(string key)
        {
            return key.Length > 0 && !char.IsDigit(key[0]);
        }

        static Recall MakeRecall(string key, string name, AcPos to)
        {
            Recall r = new Recall();
            r.Key = key;
            r.Name = name;
            r.To = to;
            r.How = IsTyped(key) ? "type /" + key : "cast it";
            r.Seconds = IsTyped(key) ? LifestoneSeconds : SpellSeconds;
            return r;
        }

        /// <summary>The recalls this character has and whose landing spot is known. The spellbook is asked every few seconds.</summary>
        List<Recall> CurrentRecalls(int now)
        {
            if (recallsPrimed && !recallsDirty && unchecked(now - nextRecallCheck) < 0) return recalls;
            recallsPrimed = true;
            recallsDirty = false;
            nextRecallCheck = unchecked(now + WhoMs);
            List<Recall> list = new List<Recall>();
            foreach (string key in OwnRecalls)
            {
                AcPos to;
                if (!Settings.Recalls.TryGetValue(key, out to) || skipped.ContainsKey(key)) continue;
                if (!IsTyped(key) && !Knows(int.Parse(key, CultureInfo.InvariantCulture))) continue;
                list.Add(MakeRecall(key, RecallName(key), to));
            }
            foreach (RecallSpell sp in table.Spells)
            {
                string key = sp.Id.ToString(CultureInfo.InvariantCulture);
                if (skipped.ContainsKey(key) || !Knows(sp.Id)) continue;
                list.Add(MakeRecall(key, sp.Name, sp.To));
            }
            recalls = list;
            return list;
        }

        /// <summary>
        /// The step of the fast way the marker should stand on now. Null: there is nothing to follow, because
        /// running straight there is about as good, the last leg has begun, or no way is on record.
        /// </summary>
        RouteStep FollowRoute(AcPos me, int now)
        {
            SyncPlanner(now);
            if (planPrimed && !forcePlan && unchecked(now - nextPlan) < 0)
                return route != null ? route.Steps[routeDone] : null;
            planPrimed = true;
            forcePlan = false;
            nextPlan = unchecked(now + PlanMs);
            bool cameOut = jumped;                                 // you have been through portal space since the last look
            jumped = false;

            // Close by, nothing can beat running: a route has to win by KeepSeconds and more, and one portal alone
            // costs that. So marking something near you never sets off the mapping of every portal in the world.
            if (route == null && planner.DirectSeconds(me) <= TooClose) return null;

            Route fresh = planner.Plan(me, CurrentRecalls(now));
            if (fresh == null || fresh.Steps.Count == 0)
            {
                DropRoute();                                       // no way on record, or you're there
                return null;
            }
            if (route == null)
            {
                if (fresh.Steps.Count == 1 && fresh.Steps[0].Kind == StepKind.Run) return null;      // on foot: the plain marker
                if (!double.IsPositiveInfinity(fresh.Direct) && fresh.Seconds * KeepFactor + KeepSeconds >= fresh.Direct) return null;
                Take(fresh, me, false);
            }
            else
            {
                int at = RestOf(route, routeDone, fresh);
                if (at < 0)
                {
                    // Another way than the one being shown. It has to be clearly better to move the marker.
                    double cur = planner.Via(me, route.Steps[routeDone]);
                    if (cur <= fresh.Seconds * KeepFactor + KeepSeconds) return route.Steps[routeDone];
                    Take(fresh, me, true);
                }
                else if (at > routeDone)
                {
                    // The rest of the way starts further on. Either you took the steps, or you never did and are now
                    // so close that running is the fastest thing left (every way ends with a run, so that always fits).
                    bool walkedIt = route.Steps[at].Kind == StepKind.Run && !cameOut;
                    routeDone = at;
                    if (walkedIt) Out("From here it's quicker on foot. The marker is on " + target.Name + ".");
                    else SayStep(me);
                }
            }
            if (route.Steps[routeDone].Kind == StepKind.Run)
            {
                DropRoute();                                       // the last leg: the marker goes on the target itself
                return null;
            }
            return route.Steps[routeDone];
        }

        /// <summary>Is the fresh way the rest of the one being shown? Returns the step it starts at, or -1.</summary>
        static int RestOf(Route shown, int from, Route fresh)
        {
            int at = shown.Steps.Count - fresh.Steps.Count;
            if (at < from) return -1;
            for (int i = 0; i < fresh.Steps.Count; i++)
                if (!shown.Steps[at + i].Same(fresh.Steps[i])) return -1;
            return at;
        }

        /// <summary>Starts showing a way, and says what it is.</summary>
        void Take(Route fresh, AcPos me, bool instead)
        {
            route = fresh;
            routeDone = 0;
            routeTotal = fresh.Steps.Count;
            nearStep = false;
            stuckSaid = false;
            if (quietRoute)
            {
                // right after logging in: one line, not the whole list
                quietRoute = false;
                Out(target.Name + " is still marked. The fast way there has " + StepCount(routeTotal) + ", " + Minutes(fresh.Seconds)
                    + ": /wp route lists them.");
                return;
            }
            if (instead)
            {
                // The way changed under way: you went somewhere else, or a recall came into play. The list was said
                // once already, so this is two lines: the new way in short, and its first step.
                Out("A faster way to " + target.Name + " from here: " + Minutes(fresh.Seconds) + ", " + StepCount(routeTotal)
                    + " (/wp route lists them).");
                SayStep(me);
                return;
            }
            SayRoute(fresh, 0, me, "Fastest way to " + target.Name + ": " + Minutes(fresh.Seconds)
                + (double.IsPositiveInfinity(fresh.Direct) ? "" : " (running there: " + Minutes(fresh.Direct) + ")") + ".");
        }

        static string StepCount(int n)
        {
            return n.ToString(CultureInfo.InvariantCulture) + (n == 1 ? " step" : " steps");
        }

        void SayRoute(Route r, int from, AcPos me, string head)
        {
            Out(head);
            for (int i = from; i < r.Steps.Count; i++)
                Out((i + 1).ToString(CultureInfo.InvariantCulture) + ". " + StepText(r.Steps[i], StepMeters(r.Steps[i], i == from, me)));
            SayRecallHint();
        }

        /// <summary>How far a step's run is. For the step in front of you: from where you are now.</summary>
        double StepMeters(RouteStep s, bool next, AcPos me)
        {
            if (next && s.Kind != StepKind.Recall && table.ZoneOf(me) == s.Zone) return Geo.Distance(me, s.Spot);
            return s.Meters;
        }

        /// <summary>One line when the marker moves on to the next step.</summary>
        void SayStep(AcPos me)
        {
            RouteStep s = route.Steps[routeDone];
            string text = StepText(s, StepMeters(s, true, me));
            if (s.Kind != StepKind.Recall) text = char.ToLowerInvariant(text[0]) + text.Substring(1);
            Out("Step " + (routeDone + 1).ToString(CultureInfo.InvariantCulture) + " of "
                + routeTotal.ToString(CultureInfo.InvariantCulture) + ": " + text);
        }

        /// <summary>"Run 85 m to Portal to Town Network at 42.3N 33.3E." / "In the Town Network, run 34 m to Portal to Cragstone."</summary>
        string StepText(RouteStep s, double meters)
        {
            switch (s.Kind)
            {
                case StepKind.Recall:
                    return s.Name + ": " + s.Recall.How + ". It lands " + WhereText(s.Recall.To) + ".";
                case StepKind.Portal:
                    {
                        // standing in front of it, "run 0 m" would be a silly thing to say
                        string run = meters < 3.0 ? "take " + s.Name : "run " + Geo.FormatDistance(meters, Settings.Yards) + " to " + s.Name;
                        string text;
                        if (s.Zone == 0) text = char.ToUpperInvariant(run[0]) + run.Substring(1) + " at " + s.Spot.MapText;
                        else
                        {
                            string where = WhereText(s.Spot);
                            text = char.ToUpperInvariant(where[0]) + where.Substring(1) + ", " + run;
                        }
                        return text + (s.Link != null && s.Link.Quest ? " (it needs a quest flag)" : "") + ".";
                    }
                default:
                    {
                        string run = "run " + Geo.FormatDistance(meters, Settings.Yards) + " to " + s.Name + ".";
                        if (s.Zone == 0) return "R" + run.Substring(1);
                        string where = WhereText(s.Spot);
                        return char.ToUpperInvariant(where[0]) + where.Substring(1) + ", " + run;
                    }
            }
        }

        /// <summary>"at 42.1N 33.6E" / "in the Town Network" / "in a dungeon"</summary>
        string WhereText(AcPos p)
        {
            int zone = table.ZoneOf(p);
            if (zone > 0)
            {
                string name = table.GroupName(zone);
                if (name.Length == 0) return "in a dungeon";
                return "in " + (name == "Town Network" ? "the Town Network" : name);
            }
            return zone < 0 ? "indoors" : "at " + p.MapText;
        }

        internal static string Minutes(double seconds)
        {
            if (seconds < 50) return "under a minute";
            int m = (int)Math.Round(seconds / 60.0);
            if (m < 1) m = 1;
            if (m >= 120) return "about " + ((int)Math.Round(m / 60.0)).ToString(CultureInfo.InvariantCulture) + " hours";
            return "about " + m.ToString(CultureInfo.InvariantCulture) + " min";
        }

        /// <summary>Once per login: which of your recalls aren't counted yet, because their landing spot hasn't been seen.</summary>
        void SayRecallHint()
        {
            if (recallHintSaid) return;
            List<string> missing = new List<string>();
            foreach (string key in OwnRecalls)
            {
                if (key == "2645" || Settings.Recalls.ContainsKey(key)) continue;      // Portal Recall follows the portals you take
                if (key == "ls") missing.Add("/ls");
                else if (!IsTyped(key) && Knows(int.Parse(key, CultureInfo.InvariantCulture))) missing.Add(RecallName(key));
            }
            if (missing.Count == 0) return;
            recallHintSaid = true;
            Out("Not counted yet, because I haven't seen where " + (missing.Count == 1 ? "it lands" : "they land") + ": "
                + string.Join(", ", missing.ToArray()) + ". Use " + (missing.Count == 1 ? "it" : "each") + " once and it joins the routes.");
        }

        /// <summary>Standing at a route's portal without going through: maybe this server doesn't have it. Say once how to skip it.</summary>
        void WatchStuck(RouteStep step, double dist, int now)
        {
            if (dist > StuckMeters) { nearStep = false; return; }
            if (!nearStep) { nearStep = true; nearSince = now; return; }
            if (stuckSaid || unchecked(now - nearSince) < StuckMs) return;
            stuckSaid = true;
            Out("No " + step.Name + " here? /wp route skip takes it off the routes.");
        }

        // ------------------------------------------------------------------ learning from what happens

        /// <summary>What may be about to send you through portal space: "ls", a recall spell's number, "death", or "".</summary>
        string PendingNow()
        {
            if (pendingKey.Length == 0) return "";
            int age = unchecked(lastNow - pendingAt);
            int window = IsTyped(pendingKey) ? LsWindowMs : CastWindowMs;       // "death" and "other" are typed ones here
            return age >= 0 && age <= window ? pendingKey : "";
        }

        static bool IsOwnRecall(string key)
        {
            return Array.IndexOf(OwnRecalls, key) >= 0;
        }

        /// <summary>
        /// A line the game put in the chat window. True means: keep it out of the window. That is only ever
        /// said of a line of /myquests that this plugin asked the server for itself (the tracker shows those).
        /// Every other line is the game's to show.
        /// </summary>
        public bool ChatLine(string text)
        {
            bool hide;
            if (TrackChat(text, out hide)) return hide;
            TrackKill(text);
            GameLine(text);
            return false;
        }

        /// <summary>
        /// A handful of the game's lines matter to the routes: you attuned to a lifestone, your /ls has
        /// started, a tie took, or a recall failed. They are the game's own lines: what a player says or tells
        /// comes with that player's name in front, so nobody can type one of these at you.
        /// </summary>
        void GameLine(string text)
        {
            QuestHears(text);
            if (string.IsNullOrEmpty(text) || text.Length > 160 || text[0] == '[') return;
            if (text.StartsWith("You have attuned your spirit to this Lifestone", StringComparison.Ordinal))
            {
                // the server attunes you to the spot you stand on as it says this
                if (haveLast) NoteRecall("ls", lastMe, SayNotes);
                return;
            }
            if (text.IndexOf(" is ", StringComparison.Ordinal) > 0)
                foreach (string[] line in RecallLines)
                {
                    int at = text.IndexOf(line[0], StringComparison.Ordinal);
                    if (at <= 0) continue;
                    string who;
                    try { who = game.CharacterName; }
                    catch (Exception ex) { lastError = ex.Message; who = ""; }
                    // everyone nearby sees this line about everyone: only your own counts
                    if (!string.IsNullOrEmpty(who) && string.Equals(text.Substring(0, at).Trim().TrimStart('+'), who.Trim().TrimStart('+'),
                                                                    StringComparison.OrdinalIgnoreCase))
                    {
                        Pending(line[1]);
                    }
                    return;
                }
            if (text.StartsWith("You have successfully linked with the life", StringComparison.Ordinal)) { TieDone(true); return; }
            if (text.StartsWith("You have successfully linked with the portal", StringComparison.Ordinal)) { TieDone(false); return; }
            if (pendingKey.Length == 0 && tieSpell == 0) return;
            // The ways a recall or a tie comes to nothing. The game says these to you, in these words: "Your spell
            // fizzled.", "You fail to recall to the portal!", "You must have linked with a lifestone in order to
            // recall to it!", "You cannot link to that portal!", "You don't have enough Mana to cast this spell.",
            // "You are unprepared to cast a spell", "You have moved too far!", "You're too busy!", "Your movement
            // disrupted spell casting!", "You have been involved in a player killer battle too recently to do that!"
            // Not one of them: "You have been teleported too recently!" That is a portal turning you away for a
            // few seconds, and says nothing about a recall.
            if (text.IndexOf('"') >= 0) return;                    // something you said yourself
            if (!text.StartsWith("You ", StringComparison.Ordinal) && !text.StartsWith("Your ", StringComparison.Ordinal)
                && !text.StartsWith("You're ", StringComparison.Ordinal)) return;
            foreach (string word in Refusals)
                if (Has(text, word))
                {
                    if (pendingKey != "death") pendingKey = "";
                    tieSpell = 0;
                    return;
                }
        }

        static readonly string[] Refusals = {
            "fizzle", "fail to ", "must have linked", "cannot ", "enough mana", "the components", "unprepared", "moved too far",
            "too busy", "disrupted", "battle too recently",
        };

        /// <summary>A recall of yours has been called: by a line in chat, or by the cast of its spell.</summary>
        void Pending(string key)
        {
            pendingKey = key;
            pendingAt = lastNow;
            pendingHasSpot = haveLast;
            pendingSpot = lastMe;
        }

        static bool Has(string text, string part)
        {
            return text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>You started casting a spell. Recalls and ties are the ones that matter here.</summary>
        public void SpellCast(int spellId, int targetId)
        {
            switch (spellId)
            {
                case SpellPortalTie1:
                case SpellPortalTie2:
                case SpellLifestoneTie:
                    tieSpell = spellId;
                    tieAt = lastNow;
                    tieName = "";
                    tieHasSpot = false;
                    if (targetId != 0)
                    {
                        try { tieHasSpot = game.TryGetObject(targetId, out tieSpot, out tieName); }
                        catch (Exception ex) { lastError = ex.Message; tieHasSpot = false; }
                    }
                    if (tieName == null) tieName = "";
                    return;
                case SpellLifestoneRecall:
                case SpellPortalRecall1:
                case SpellPortalRecall2:
                case SpellPortalRecall:
                    Pending(spellId.ToString(CultureInfo.InvariantCulture));
                    return;
            }
            foreach (RecallSpell sp in table.Spells)
                if (sp.Id == spellId)
                {
                    Pending(spellId.ToString(CultureInfo.InvariantCulture));
                    return;
                }
        }

        /// <summary>
        /// You died. Where you come back says nothing about any portal you were standing at. It is your lifestone,
        /// though: see Landed.
        /// </summary>
        public void Died()
        {
            pendingKey = "death";
            pendingAt = lastNow;
            pendingHasSpot = false;
        }

        /// <summary>The game said a tie took: the recall that goes with it leads somewhere new.</summary>
        void TieDone(bool lifestone)
        {
            int spell = tieSpell;
            tieSpell = 0;
            if (spell == 0 || unchecked(lastNow - tieAt) > TieWindowMs || unchecked(lastNow - tieAt) < 0) return;
            if (lifestone != (spell == SpellLifestoneTie)) return;
            if (lifestone)
            {
                // the Lifestone Recall spell brings you to the stone itself
                AcPos pos = tieSpot;
                bool have = tieHasSpot;
                if (!have && haveLast)
                {
                    Place near = table.LifestoneNear(lastMe, 80.0);
                    if (near != null) { pos = near.Pos; have = true; }
                }
                if (have) NoteRecall("1635", pos, SayNotes);
                else ForgetRecall("1635", SayNotes);
                return;
            }
            string key = spell == SpellPortalTie1 ? "48" : "2647";
            PortalLink k = null;
            if (tieHasSpot && tieName != "Gateway")                 // a summoned portal doesn't say whose copy it is
            {
                k = Notes.LearnedAt(tieSpot, SamePortal);
                if (k == null) k = table.LinkAt(tieSpot, SamePortal);
            }
            if (k != null) NoteRecall(key, k.To, SayNotes);
            else ForgetRecall(key, SayNotes);
        }

        bool SameSpot(AcPos a, AcPos b, double within)
        {
            return table.ZoneOf(a) == table.ZoneOf(b) && Geo.Distance(a, b) <= within;
        }

        /// <summary>
        /// What the plugin picks up by watching is said in chat only while the routes are on. Switched off it keeps
        /// noting, quietly, so the routes have something to go by when they come back on.
        /// </summary>
        bool SayNotes { get { return Settings.Routes; } }

        /// <summary>Remembers where one of your recalls lands.</summary>
        void NoteRecall(string key, AcPos pos, bool say)
        {
            AcPos old;
            bool had = Settings.Recalls.TryGetValue(key, out old);
            if (had && SameSpot(old, pos, SameRecall)) return;         // you came out a few steps from last time: the same landing
            Settings.Recalls[key] = pos;
            SettingsDirty = true;
            recallsDirty = true;
            forcePlan = true;
            DropRecallStep(key);
            if (say && !(had && SameSpot(old, pos, NewRecall))) Out("Noted: " + RecallName(key) + " lands " + WhereText(pos) + ".");
        }

        /// <summary>
        /// A recall leads somewhere else than the way being shown counted on. If that recall is the step in front of
        /// you, the way is no good any more: start over from where you are.
        /// </summary>
        void DropRecallStep(string key)
        {
            if (route == null) return;
            RouteStep s = route.Steps[routeDone];
            if (s.Kind == StepKind.Recall && s.Recall.Key == key) DropRoute();
        }

        /// <summary>One of your recalls goes somewhere unknown now.</summary>
        void ForgetRecall(string key, bool say)
        {
            if (Settings.Recalls.Remove(key))
            {
                SettingsDirty = true;
                recallsDirty = true;
                forcePlan = true;
                DropRecallStep(key);
            }
            if (say) Out("I can't tell where " + RecallName(key) + " leads now. Cast it once and I'll note where it lands.");
        }

        /// <summary>You came out of portal space. Where you are now says where the thing that sent you leads.</summary>
        void Landed(AcPos me)
        {
            if (!enterValid) return;
            enterValid = false;
            string key = enterKey;
            enterKey = "";
            if (SameSpot(enterMe, me, JumpMeters)) return;         // logging in, or put back where you were
            QuestLanded();
            if (key.Length > 0)
            {
                // an arena, a spell with a fixed landing spot: nothing to note
                if (IsOwnRecall(key)) NoteRecall(key, me, SayNotes);
                else if (key == "death" && !Settings.Recalls.ContainsKey("ls"))
                {
                    // The dead come back at their lifestone, and that is where /ls lands. Taken only while /ls has
                    // no note: what /ls itself showed counts for more than what a server does with its dead.
                    NoteRecall("ls", me, false);
                    if (SayNotes) Out("You came back " + WhereText(me) + ". Noted: that's where /ls lands.");
                }
                return;
            }
            // Taken while standing still. A portal is something you walk into, so this was most likely something
            // else: a recall nobody announced, a gem, a summons, the server's own doing. Nothing is learned from it.
            // Only a portal on record right there that leads right here is believed (you clicked it from beside it).
            // Moving: the portal the game showed next to you is the one, wherever it led.
            if (enterNearPortal && !enterStill) { TookPortal(enterMe, enterPortalPos, enterPortalName, me); return; }
            // No portal shown, or you stood still: if one on record there leads where you came out, that is the
            // portal you took.
            PortalLink k = LinkLeading(enterMe, enterMe, me);
            if (k != null) TookPortal(enterMe, k.From, k.Name, me);
        }

        /// <summary>
        /// Of the portals on record, the one that leads to where you came out: within reach of where you stood, or
        /// standing on the spot where the game showed a portal. The nearest to you, if there are several.
        /// </summary>
        PortalLink LinkLeading(AcPos from, AcPos shown, AcPos landing)
        {
            PortalLink best = null;
            double bestD = double.MaxValue;
            foreach (PortalLink k in Notes.Learned) Leading(k, from, shown, landing, ref best, ref bestD);
            foreach (PortalLink k in table.Links) Leading(k, from, shown, landing, ref best, ref bestD);
            return best;
        }

        void Leading(PortalLink k, AcPos from, AcPos shown, AcPos landing, ref PortalLink best, ref double bestD)
        {
            if (!SameSpot(k.To, landing, SameLanding)) return;
            if (!SameSpot(k.From, from, PortalNear) && !SameSpot(k.From, shown, SamePortal)) return;
            double d = Geo.Distance(k.From, from);
            if (d < bestD) { best = k; bestD = d; }
        }

        /// <summary>Does this spot lie where one of the recalls you type is known to land?</summary>
        bool AtTypedRecall(AcPos spot)
        {
            foreach (KeyValuePair<string, AcPos> kv in Settings.Recalls)
                if (IsTyped(kv.Key) && SameSpot(kv.Value, spot, SameRecall)) return true;
            return false;
        }

        /// <summary>You went into portal space at a portal that stands at spot, from where you stood, and came out here.</summary>
        void TookPortal(AcPos from, AcPos spot, string name, AcPos landing)
        {
            bool summoned = name == "Gateway";
            // Is there a portal on record, there or within reach, that leads where you came out? Then that is the
            // one you took. Portals stand close together in a hub, and the nearest isn't always it.
            PortalLink took = summoned ? null : LinkLeading(from, spot, landing);
            if (took != null)
            {
                spot = took.From;
                name = took.Name;
                PortalLink stale = Notes.LearnedAt(spot, SamePortal);
                if (stale != null && stale != took)
                {
                    // ...and a note that said this very portal leads somewhere else was wrong
                    Notes.Learned.Remove(stale);
                    linksDirty = true;
                    forcePlan = true;
                    SaveNotes();
                    if (SayNotes) Out(took.Name + " leads where the table says after all. Dropped my note about it.");
                }
            }
            PortalLink tab = table.LinkAt(spot, SamePortal);                       // what the table has standing here
            PortalLink known = Notes.LearnedAt(spot, SamePortal) ?? tab;           // what this server showed here before, or that
            bool fits = took != null;

            // Coming out where a recall you type lands (your lifestone, your house), when no portal here is known to
            // lead there: that was the recall, or a death, and nobody said so. Not this portal's doing.
            if (!fits && !summoned && AtTypedRecall(landing)) return;

            // Portal Recall goes back through the last portal you took that allows it. The table says which do;
            // a summoned portal counts as the one it copies; for a portal the table doesn't have, nobody knows.
            if (summoned || (tab != null && !tab.NoRecall)) NoteRecall("2645", landing, false);
            else if (tab == null) ForgetRecall("2645", false);

            if (fits || summoned) return;
            if (string.IsNullOrEmpty(name)) name = known != null ? known.Name : "Portal";
            Notes.Learn(name, spot, landing);
            linksDirty = true;
            forcePlan = true;
            SaveNotes();
            if (!SayNotes) return;
            if (known != null)
                Out(name + " lands " + WhereText(landing) + " on this server, not where I had it. Noted: routes go by what I saw.");
            else
                Out("Learned a portal: " + name + " " + WhereText(spot) + " lands " + WhereText(landing) + ". Routes can use it now.");
        }

        void SaveNotes()
        {
            try { Notes.Save(); }
            catch (Exception ex) { Out("Couldn't write the travel notes file: " + ex.Message); }
        }

        // ------------------------------------------------------------------ route commands

        void RouteCommand(string arg)
        {
            switch (arg)
            {
                case "":
                case "show":
                    ShowRoute();
                    return;
                case "on":
                case "off":
                    Settings.Routes = arg == "on";
                    DropRoute();
                    forcePlan = true;
                    Touch();
                    Out(Settings.Routes ? "Routes on: a far target gets the fast way, step by step."
                                        : "Routes off: the marker points straight at the target.");
                    return;
                case "skip":
                    SkipStep();
                    return;
                case "unskip":
                case "reset":
                    Unskip();
                    return;
            }
            Out("/wp route shows the way again. /wp route on | off | skip (leave the step in front of you out) | unskip.");
        }

        void ShowRoute()
        {
            if (!Settings.Routes) { Out("Routes are off. /wp route on turns them on."); return; }
            if (routeError.Length > 0) { Out("Routes are off after an error (" + routeError + "). /wp route on tries again."); return; }
            if (target == null) { Out("Nothing is marked."); return; }
            AcPos me; double heading;
            if (!game.TryGetPlayer(out me, out heading)) { Out("Can't read your position yet."); return; }
            SyncPlanner(lastNow);
            if (route != null)
            {
                SayRoute(route, routeDone, me, "The way to " + target.Name + ", from step "
                    + (routeDone + 1).ToString(CultureInfo.InvariantCulture) + " of " + routeTotal.ToString(CultureInfo.InvariantCulture) + ":");
                return;
            }
            Route fresh = planner.Plan(me, CurrentRecalls(lastNow));
            if (fresh == null) Out("No way to " + target.Name + " on record from here: no portal or recall I know of leads there.");
            else if (fresh.Steps.Count == 0) Out("You're there.");
            else if (fresh.Steps.Count == 1 && fresh.Steps[0].Kind == StepKind.Run)
                Out("Nothing beats running there: " + Geo.FormatDistance(fresh.Steps[0].Meters, Settings.Yards) + ", " + Minutes(fresh.Seconds) + ".");
            else
                SayRoute(fresh, 0, me, "Running there takes " + Minutes(fresh.Direct) + ", this way " + Minutes(fresh.Seconds)
                    + ": too close to bother, so the marker stays on " + target.Name + ". The way, if you want it:");
            SayRecallHint();
        }

        void SkipStep()
        {
            if (route == null) { Out("There's no route step in front of you to skip."); return; }
            RouteStep s = route.Steps[routeDone];
            if (s.Kind == StepKind.Portal)
            {
                Notes.Close(s.Name, s.Spot);
                linksDirty = true;
                SaveNotes();
                Out("Took " + s.Name + " (" + WhereText(s.Spot) + ") off the routes on this server. /wp route unskip puts back everything you skipped.");
            }
            else if (s.Kind == StepKind.Recall)
            {
                skipped[s.Recall.Key] = true;
                recallsDirty = true;
                Out("Leaving " + s.Name + " out until you log off. /wp route unskip brings it back.");
            }
            DropRoute();
            forcePlan = true;
            tickPrimed = false;
        }

        void Unskip()
        {
            int n = Notes.Closed.Count + skipped.Count;
            if (n == 0) { Out("Nothing is skipped."); return; }
            bool file = Notes.Closed.Count > 0;
            Notes.Closed.Clear();
            skipped.Clear();
            linksDirty = true;
            recallsDirty = true;
            forcePlan = true;
            tickPrimed = false;
            if (file) SaveNotes();
            Out("Back on the routes: " + n.ToString(CultureInfo.InvariantCulture) + (n == 1 ? " skipped step." : " skipped steps."));
        }

        void ListRecalls()
        {
            AcPos to;
            Out(Settings.Recalls.TryGetValue("ls", out to)
                ? "/ls lands " + WhereText(to) + "."
                : "/ls: not seen yet. Use it once, or attune to a lifestone, and I'll note where it lands.");
            foreach (string key in OwnRecalls)
            {
                if (key == "ls") continue;
                bool noted = Settings.Recalls.TryGetValue(key, out to);
                if (IsTyped(key))
                {
                    // the other typed ones (house, marketplace, allegiance) only come up once you've used them
                    if (noted) Out(RecallName(key) + " (/" + key + ") lands " + WhereText(to) + ".");
                    continue;
                }
                if (!Knows(int.Parse(key, CultureInfo.InvariantCulture))) continue;      // not in your spellbook
                if (noted) Out(RecallName(key) + " lands " + WhereText(to) + ".");
                else if (key == "2645") Out("Portal Recall: I'll know once you walk through a portal that allows it.");
                else Out(RecallName(key) + ": not seen yet. Cast it once, or tie again, and I'll note where it lands.");
            }
            List<string> fixedOnes = new List<string>();
            foreach (RecallSpell sp in table.Spells) if (Knows(sp.Id)) fixedOnes.Add(sp.Name);
            if (fixedOnes.Count > 0) Out("Recall spells in your spellbook that always land on the same spot: " + string.Join(", ", fixedOnes.ToArray()) + ".");
            if (skipped.Count > 0) Out(skipped.Count.ToString(CultureInfo.InvariantCulture) + " left out until you log off (/wp route unskip).");
            Out("If one is wrong: /wp recall ls|house|market|hometown|mansion|spell|primary|secondary|portal here (it lands where you stand) or forget.");
        }

        static string RecallKey(string word)
        {
            switch (word)
            {
                case "ls": case "lifestone": case "/ls": return "ls";
                case "hr": case "house": case "/hr": return "hr";
                case "mp": case "market": case "marketplace": case "/mp": return "mp";
                case "ah": case "hometown": case "/ah": return "ah";
                case "hom": case "mansion": case "/hom": return "hom";
                case "spell": return "1635";
                case "primary": case "1": return "48";
                case "secondary": case "2": return "2647";
                case "portal": case "last": return "2645";
                default: return null;
            }
        }

        /// <summary>/wp recall &lt;which&gt; here | forget</summary>
        bool RecallCommand(string arg)
        {
            string[] f = arg.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string key = f.Length == 2 ? RecallKey(f[0]) : null;
            if (key == null || (f[1] != "here" && f[1] != "forget"))
            {
                Out("/wp recall ls|house|market|hometown|mansion|spell|primary|secondary|portal here | forget. /wp recalls lists what I have.");
                return true;
            }
            if (f[1] == "forget")
            {
                bool had = Settings.Recalls.ContainsKey(key);
                ForgetRecall(key, false);
                Out(had ? "Forgot where " + RecallName(key) + " lands." : "I had nothing for " + RecallName(key) + ".");
                tickPrimed = false;
                return true;
            }
            AcPos me; double heading;
            if (!game.TryGetPlayer(out me, out heading)) { Out("Can't read your position yet."); return true; }
            Settings.Recalls.Remove(key);
            NoteRecall(key, me, true);
            tickPrimed = false;
            return true;
        }

        /// <summary>/wp portals | /wp portals forget &lt;number&gt;|all : the portals seen on this server</summary>
        bool PortalsCommand(string arg)
        {
            if (arg.Length == 0)
            {
                if (Notes.Learned.Count == 0) Out("No portals seen on this server yet that my table doesn't have. Walk through one and I'll note it.");
                for (int i = 0; i < Notes.Learned.Count; i++)
                {
                    PortalLink k = Notes.Learned[i];
                    Out((i + 1).ToString(CultureInfo.InvariantCulture) + ". " + k.Name + " " + WhereText(k.From) + ", lands " + WhereText(k.To) + ".");
                }
                if (Notes.Learned.Count > 0) Out("/wp portals forget <number> drops one, /wp portals forget all drops them all.");
                if (Notes.Closed.Count > 0)
                    Out(Notes.Closed.Count.ToString(CultureInfo.InvariantCulture) + " taken off the routes with /wp route skip (/wp route unskip puts them back).");
                return true;
            }
            string[] f = arg.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (f.Length != 2 || f[0] != "forget") return false;       // "/wp portals of x": a name to look up
            int n;
            if (f[1] == "all")
            {
                n = Notes.Learned.Count;
                Notes.Learned.Clear();
            }
            else if (int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 1 && n <= Notes.Learned.Count)
            {
                Notes.Learned.RemoveAt(n - 1);
                n = 1;
            }
            else { Out("Which one? /wp portals lists them by number."); return true; }
            linksDirty = true;
            forcePlan = true;
            tickPrimed = false;
            SaveNotes();
            Out("Forgot " + n.ToString(CultureInfo.InvariantCulture) + (n == 1 ? " portal." : " portals."));
            return true;
        }

        /// <summary>What /wp status says about the routes.</summary>
        string RouteLine()
        {
            if (!Settings.Routes) return "Routes: off (/wp route on turns them on).";
            if (routeError.Length > 0)
                return "Routes: off after an error (" + routeError + "). A new waypoint or /wp route on tries again; errors.txt has the details.";
            SyncPlanner(lastNow);
            StringBuilder b = new StringBuilder("Routes: on. ");
            b.Append(planner.LinkCount.ToString(CultureInfo.InvariantCulture)).Append(" portals in play");
            if (Notes.Learned.Count > 0 || Notes.Closed.Count > 0)
                b.Append(" (" + Notes.Learned.Count.ToString(CultureInfo.InvariantCulture) + " seen on this server, "
                    + Notes.Closed.Count.ToString(CultureInfo.InvariantCulture) + " skipped)");
            b.Append(level > 0 ? "; you are level " + level.ToString(CultureInfo.InvariantCulture) : "; your level isn't known");
            b.Append(", running " + planner.Speed.ToString("0.0", CultureInfo.InvariantCulture) + " m/s"
                + (runSkill > 0 ? "" : " (a guess: your Run skill isn't known)"));
            int noted = 0;
            foreach (string k in OwnRecalls) if (Settings.Recalls.ContainsKey(k)) noted++;
            b.Append(". Recalls noted: " + noted.ToString(CultureInfo.InvariantCulture) + " (/wp recalls).");
            if (planner.Plans > 0)
                b.Append(" Mapping the portals last took " + planner.LastPlanMs.ToString("0", CultureInfo.InvariantCulture) + " ms.");
            return b.ToString();
        }

        // ================================================================== test row and status

        void Test(string arg)
        {
            if (arg == "off" || arg == "clear")
            {
                testShown = false;
                try { drawer.ClearTest(); } catch (Exception ex) { lastError = ex.Message; }
                Out("Test row removed.");
                return;
            }
            AcPos me; double heading;
            if (!game.TryGetPlayer(out me, out heading)) { Out("Can't read your position yet."); return; }

            // what, which, size, meters to the right of center, height above your feet
            string[][] samples = {
                new string[] { "iconfile", "bang", "1.2", "-3.2", "1.6" }, new string[] { "iconfile", "question", "1.2", "-1.6", "1.6" },
                new string[] { "icongame", "contract", "1.2", "0", "1.6" }, new string[] { "iconfile", "diamond", "0.8", "1.6", "1.6" },
                new string[] { "shape", "cube", "0.8", "3.2", "1.6" }, new string[] { "text", "Text 123", "0.4", "0", "3.4" } };

            double rad = heading * Math.PI / 180.0;
            double fx = Math.Sin(rad), fy = Math.Cos(rad);        // forward (heading 0 = north, 90 = east)
            double rx = Math.Cos(rad), ry = -Math.Sin(rad);       // right
            List<TestItem> items = new List<TestItem>();
            for (int i = 0; i < samples.Length; i++)
            {
                double side = double.Parse(samples[i][3], CultureInfo.InvariantCulture);
                AcPos p = me.Offset(fx * TestAhead + rx * side, fy * TestAhead + ry * side, double.Parse(samples[i][4], CultureInfo.InvariantCulture));
                TestItem it = new TestItem();
                it.What = samples[i][0];
                it.Arg = samples[i][1];
                it.Size = float.Parse(samples[i][2], CultureInfo.InvariantCulture);
                it.Lat = (float)p.NS;
                it.Lng = (float)p.EW;
                it.Alt = (float)p.Z;
                items.Add(it);
                if (it.What == "text")
                {
                    // the same words in black: a little to the right, behind and below, like the label's dark edge
                    AcPos q = p.Offset((rx * ShadowRight + fx * ShadowBack) * it.Size, (ry * ShadowRight + fy * ShadowBack) * it.Size, -ShadowDown * it.Size);
                    TestItem dark = new TestItem();
                    dark.What = "textdark";
                    dark.Arg = it.Arg;
                    dark.Size = it.Size;
                    dark.Lat = (float)q.NS;
                    dark.Lng = (float)q.EW;
                    dark.Alt = (float)q.Z;
                    items.Add(dark);
                }
            }
            try
            {
                drawer.ShowTest(items);
                testShown = true;
                testUntil = unchecked(lastNow + TestMs);
            }
            catch (Exception ex)
            {
                lastError = ex.Message;
                Out("Couldn't draw the test row: " + ex.Message);
                return;
            }
            Out("Test row, 12 m in front of you. Left to right: 1 the ! icon, 2 the ? icon, 3 the game's contract icon, 4 the diamond, "
              + "5 a cube (the diamond's stand-in if its picture won't load). Above them: 6 text, 7 its dark edge.");
            Out("A screenshot of it says the most. It goes away after 90 seconds, or with /wp test off. /wp status lists which ones Decal made.");
        }

        void Status()
        {
            Out("WaypointMarker " + Version + ". " + table.All.Count + " places, " + table.DungeonBlocks + " dungeon landblocks"
                + (table.Stamp.Length > 0 ? " (" + table.Stamp + ")" : "") + ". " + Saved.Items.Count + " saved.");
            Out(Copyright + ". GNU AGPL v3, no warranty: /wp about.");
            if (target == null) Out("No waypoint set.");
            else
            {
                Out("Waypoint: " + TargetLine + (target.Kind == PlaceKind.Dungeon ? "" : ", " + target.Pos.LocText) + ".");
                Out("State: " + ModeText() + (DistanceLine.Length > 0 ? " " + DistanceLine + "." : ""));
            }
            Out("Marker: icon " + (Settings.ShowIcon ? Settings.Icon : "off") + ", diamond " + OnOff(Settings.ShowDiamond)
                + ", arrow " + OnOff(Settings.ShowArrow) + ", label " + (Settings.ShowLabel ? (Settings.Shadow ? "on" : "on, no dark edge") : "off")
                + ", size " + Settings.SizePercent + "%, range " + Settings.MaxRange + " m, reach " + Settings.Reach + " m, "
                + (Settings.Yards ? "yards" : "meters") + ".");
            Out(CameraLine());
            string routes;
            try { routes = RouteLine(); }
            catch (Exception ex) { routes = "Routes: can't say (" + ex.GetType().Name + ": " + ex.Message + ")."; }
            Out(routes);
            Out(QuestStatusLine());
            Out(NpcStatus());
            Out(TrackStatusLine());
            Out(XpStatusLine());
            foreach (string line in MapStatusLines(false)) Out(line);
            string d;
            try { d = drawer.Describe(); } catch (Exception ex) { d = "drawer: " + ex.Message; }
            foreach (string line in d.Split('\n')) if (line.Trim().Length > 0) Out(line.Trim());
            if (drawBroken) Out("Drawing stopped after 5 errors in a row. Any /wp setting change or a new waypoint tries again.");
            if (lastError.Length > 0) Out("Last drawing error: " + lastError);
        }

        /// <summary>What /wp status says about the camera. Reads it fresh, so it answers with or without a waypoint.</summary>
        string CameraLine()
        {
            string fallback = "sizes assume it sits " + CameraBack.ToString("0", CultureInfo.InvariantCulture) + " m behind you";
            if (!Settings.Camera) return "Camera: not used (/wp camera on turns it on); " + fallback + ".";
            AcPos me; double heading; CameraPose cam;
            if (!game.TryGetPlayer(out me, out heading)) return "Camera: waiting for your position.";
            if (!TryCamera(me, out cam)) return "Camera: not read from the game: " + camWhy + ". The marker goes by you instead; " + fallback + ".";
            double tilt = Math.Round(camDown);
            return "Camera: read from the game. It is " + camAway.ToString("0.0", CultureInfo.InvariantCulture) + " m from you, looking "
                + (tilt == 0 ? "level" : Math.Abs(tilt).ToString("0", CultureInfo.InvariantCulture) + " degrees " + (tilt > 0 ? "down" : "up"))
                + (camFov > 0 ? ", field of view " + Math.Round(camFov * 180.0 / Math.PI).ToString("0", CultureInfo.InvariantCulture) + " degrees" : "")
                + (cam.ViewWidth > 0 ? ", screen " + cam.ViewWidth.ToString(CultureInfo.InvariantCulture) + " x " + cam.ViewHeight.ToString(CultureInfo.InvariantCulture) : "")
                + ". The marker is laid out flat to the screen"
                + (cam.TanUp <= 0 ? "; it can't be kept on screen, because the screen's size or field of view isn't known."
                   : Settings.Pin ? " and kept on it." : "; keeping it on screen is off (/wp pin on).");
        }

        string ModeText()
        {
            switch (mode)
            {
                case Mode.Direct: return "marker on the target.";
                case Mode.Route:
                    return routeTotal < 2 ? "marker on the way there."
                         : "marker on step " + (routeDone + 1).ToString(CultureInfo.InvariantCulture) + " of "
                           + routeTotal.ToString(CultureInfo.InvariantCulture) + " of the way there.";
                case Mode.Entrance: return "marker on the way in (" + entrance.Name + ").";
                case Mode.Prey: return "marker on the nearest " + preyName + " in sight.";
                case Mode.NoWayIn: return "no marker (dungeon with no way in on record).";
                case Mode.OtherDungeon: return "no marker (you're in another dungeon).";
                case Mode.InsideIt: return "no marker (you're inside it).";
                default: return haveMe ? "waiting." : "waiting for your position.";
            }
        }

        static string OnOff(bool b) { return b ? "on" : "off"; }

        void Out(string s)
        {
            game.Say("[WP] " + s);
        }

        void RaiseChanged()
        {
            EventHandler h = Changed;
            if (h != null) h(this, EventArgs.Empty);
        }
    }
}
