// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// RouteEngineTests.cs - the engine following a fast route, learning recalls and portals from what happens in the
// game, and the route commands. On the small world of RouteTests.cs, then on the real table.
// Part of the test program in Tests.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using WaypointMarker;

public static partial class Tests
{
    const string Attuned = "You have attuned your spirit to this Lifestone. You will resurrect here after you die.";
    const string TiedPortal = "You have successfully linked with the portal.";
    const string TiedStone = "You have successfully linked with the life stone.";

    /// <summary>An engine on a table, in a game that shows every portal the table has.</summary>
    static Engine RouteEngine(PlaceTable t, out FakeGame g, out FakeDrawer d)
    {
        g = new FakeGame();
        d = new FakeDrawer();
        Engine e = new Engine(g, d);
        e.SetTable(t);
        foreach (PortalLink k in t.Links) g.Portals.Add(new KeyValuePair<string, AcPos>(k.Name, k.From));
        return e;
    }

    /// <summary>Through portal space: from where you stand to somewhere else.</summary>
    static int Jump(Engine e, FakeGame g, int t, AcPos lands)
    {
        e.PortalEnter();
        t = Run(e, t + 16, 100);
        g.Me = lands;
        e.PortalExit();
        return Run(e, t + 16, 700);
    }

    /// <summary>Walk into a portal and come out somewhere.</summary>
    static int Walk(Engine e, FakeGame g, int t, AcPos portal, AcPos lands)
    {
        g.Me = portal.Offset(0.5, 0, 0);
        t = Run(e, t + 16, 200);
        return Jump(e, g, t, lands);
    }

    static bool At(AcPos a, AcPos b) { return a.Cell >> 16 == b.Cell >> 16 && Straight(a, b) < 0.5; }

    static bool Noted(Engine e, string key, AcPos where)
    {
        AcPos p;
        return e.Settings.Recalls.TryGetValue(key, out p) && At(p, where);
    }

    /// <summary>The chat since a mark, as one string.</summary>
    static string Since(FakeGame g, int from)
    {
        StringBuilder b = new StringBuilder();
        for (int i = from; i < g.Chat.Count; i++) b.Append(g.Chat[i]).Append(" | ");
        return b.ToString();
    }

    // ============================================================================================
    static void RouteFollowTests()
    {
        section = "route";
        PlaceTable t = MiniWorld(null);
        FakeGame g; FakeDrawer d;
        Engine e = RouteEngine(t, out g, out d);
        AcPos tnWest = West.Offset(0, 50, 0);

        // ---- Westham to Bea: the whole trip
        g.Me = West;
        e.Command("Bea");
        Check("marked", g.Last == "[WP] Marked Bea, Baker, at " + Bea.MapText + ".", g.Last);
        int t0 = Run(e, 1000, 300);
        Check("says the way: the head", g.Chat.Count >= 6 && g.Chat[1].StartsWith("[WP] Fastest way to Bea: ") && g.Chat[1].EndsWith("(running there: about 16 min)."), g.Chat.Count > 1 ? g.Chat[1] : "");
        Check("says the way: step 1", g.Chat[2] == "[WP] 1. Run 50 m to Portal to Town Network at " + tnWest.MapText + ".", g.Chat[2]);
        Check("says the way: step 2", g.Chat[3] == "[WP] 2. In the Town Network, run 43 m to Portal to Eastwick.", g.Chat[3]);
        Check("says the way: step 3", g.Chat[4] == "[WP] 3. Run 190 m to Bea.", g.Chat[4]);
        Check("says which recall isn't counted yet", g.Chat[5] == "[WP] Not counted yet, because I haven't seen where it lands: /ls. Use it once and it joins the routes.", g.Chat[5]);
        Check("and nothing more", g.Chat.Count == 6, Since(g, 6));
        MarkerFrame f = d.Last;
        Check("the marker stands on the first step", f != null && f.Visible && f.Title == "Portal to Town Network" && f.Text == "50 m  (1 of 3)", f == null ? "" : f.Title + " / " + f.Text);
        Near("the marker is at the portal: north", f.Diamond.Lat, tnWest.NS, 1e-4);
        Near("the marker is at the portal: east", f.Diamond.Lng, tnWest.EW, 1e-4);
        Check("the arrow points at the portal", f.Pointer && Math.Abs(f.PointerLat - tnWest.NS) < 1e-4 && Math.Abs(f.PointerLng - tnWest.EW) < 1e-4);
        Check("the window names the step", e.TargetLine == "Bea (Baker)" && e.DistanceLine == "1 of 3: Portal to Town Network, 50 m north", e.DistanceLine);
        t0 = Run(e, t0 + 16, 15000);
        Check("the way is said once, and standing 50 m from the portal brings no hint", g.Chat.Count == 6, Since(g, 6));
        // walking toward it: the distance follows
        g.Me = West.Offset(0, 30, 0);
        t0 = Run(e, t0 + 16, 400);
        Check("the distance counts down", d.Last.Text == "20 m  (1 of 3)" && g.Chat.Count == 6, d.Last.Text);

        // through the portal into the Town Network
        t0 = Walk(e, g, t0, tnWest, HubDrop);
        Check("step 2 is said", g.Chat.Count == 7 && g.Last == "[WP] Step 2 of 3: in the Town Network, run 43 m to Portal to Eastwick.", Since(g, 6));
        f = d.Last;
        Check("the marker moved to the next portal", f.Title == "Portal to Eastwick" && f.Text == "43 m  (2 of 3)", f.Title + " / " + f.Text);
        Near("it stands in the Town Network: north", f.Diamond.Lat, HubToEast.NS, 1e-4);
        Check("the window: step 2", e.DistanceLine.StartsWith("2 of 3: Portal to Eastwick, 43 m"), e.DistanceLine);
        Check("Portal Recall follows the portal you took", Noted(e, "2645", HubDrop));
        // and out in Eastwick: the last leg is the plain marker
        t0 = Walk(e, g, t0, HubToEast, East.Offset(10, 0, 0));
        Check("the last leg is said", g.Chat.Count == 8 && g.Last == "[WP] Step 3 of 3: run 190 m to Bea.", Since(g, 7));
        f = d.Last;
        Check("the marker is on the target itself", f.Title == "Bea" && f.Text == "190 m", f.Title + " / " + f.Text);
        Check("the window: plain distance", e.DistanceLine == "190 m east", e.DistanceLine);
        g.Me = Bea.Offset(1, 0, 0);
        t0 = Run(e, t0 + 16, 300);
        Check("arrived", g.Last == "[WP] You're at Bea." && g.Chat.Count == 9, Since(g, 8));
        t0 = Run(e, t0 + 16, 2000);
        Check("nothing more is said once you're there", g.Chat.Count == 9, Since(g, 9));

        // ---- /wp route: the way again, from the step you're on
        e = RouteEngine(t, out g, out d);
        g.Me = West;
        e.Command("Bea");
        t0 = Run(e, 1000, 300);
        int mark = g.Chat.Count;
        e.Command("route");
        Check("/wp route lists the way", g.Chat.Count == mark + 4 && g.Chat[mark] == "[WP] The way to Bea, from step 1 of 3:"
            && g.Chat[mark + 1].StartsWith("[WP] 1. Run 50 m to Portal to Town Network") && g.Chat[mark + 3] == "[WP] 3. Run 190 m to Bea.", Since(g, mark));
        t0 = Walk(e, g, t0, tnWest, HubDrop);
        mark = g.Chat.Count;
        e.Command("route");
        Check("/wp route in the middle: the steps left, with their numbers", g.Chat.Count == mark + 3 && g.Chat[mark] == "[WP] The way to Bea, from step 2 of 3:"
            && g.Chat[mark + 1] == "[WP] 2. In the Town Network, run 43 m to Portal to Eastwick." && g.Chat[mark + 2] == "[WP] 3. Run 190 m to Bea.", Since(g, mark));
        e.Command("status");
        Check("status: the step", g.Said("[WP] State: marker on step 2 of 3 of the way there. 2 of 3: Portal to Eastwick, 43 m"), Since(g, mark));
        Check("status: the routes line", g.Said("[WP] Routes: on. 14 portals in play; you are level 126, running 10.6 m/s. Recalls noted: 1 (/wp recalls). Mapping the portals last took "), Since(g, mark));

        // ---- taking another portal than the one shown: the way is worked out again from where you land
        mark = g.Chat.Count;
        t0 = Walk(e, g, t0, HubToIsle, Isle.Offset(10, 0, 0));
        Check("off the route: a new one from where you are, said in two lines", g.Chat.Count == mark + 2
            && g.Chat[mark].StartsWith("[WP] A faster way to Bea from here: ") && g.Chat[mark].EndsWith(", 3 steps (/wp route lists them).")
            && g.Chat[mark + 1].StartsWith("[WP] Step 1 of 3: run 51 m to Portal to Town Network at ") && d.Last.Text == "51 m  (1 of 3)", Since(g, mark));
        mark = g.Chat.Count;
        e.Command("route");
        Check("and /wp route lists the new one", g.Chat.Count == mark + 4 && g.Chat[mark] == "[WP] The way to Bea, from step 1 of 3:"
            && g.Chat[mark + 1].StartsWith("[WP] 1. Run 51 m to Portal to Town Network at ") && g.Chat[mark + 3] == "[WP] 3. Run 190 m to Bea.", Since(g, mark));

        // ---- routes off: straight at the target, and nothing said about ways
        e.Command("route off");
        Check("routes off", g.Last == "[WP] Routes off: the marker points straight at the target." && !e.Settings.Routes && e.SettingsDirty);
        t0 = Run(e, t0 + 16, 300);
        Check("routes off: the marker is on the target", d.Last.Title == "Bea" && !d.Last.Text.Contains("of"), d.Last.Title + " / " + d.Last.Text);
        mark = g.Chat.Count;
        e.Command("route");
        Check("/wp route with routes off", g.Chat.Count == mark + 1 && g.Last == "[WP] Routes are off. /wp route on turns them on.");
        e.Command("route on");
        Check("routes on", g.Last == "[WP] Routes on: a far target gets the fast way, step by step." && e.Settings.Routes);
        mark = g.Chat.Count;
        t0 = Run(e, t0 + 16, 300);
        Check("routes back on: the way is said again", g.Chat.Count == mark + 4 && g.Chat[mark].StartsWith("[WP] Fastest way to Bea: ") && d.Last.Title == "Portal to Town Network", Since(g, mark));
        e.Command("route sideways");
        Check("/wp route with a word it doesn't know", g.Last.StartsWith("[WP] /wp route shows the way again."));
        e.Command("clear");
        e.Command("route");
        Check("/wp route with nothing marked", g.Last == "[WP] Nothing is marked.");

        // ---- close by, nothing is worked out at all
        e = RouteEngine(t, out g, out d);
        g.Me = Bea.Offset(-150, 0, 0);
        e.Command("Bea");
        t0 = Run(e, 1000, 300);
        Check("150 m out: straight there, no talk of ways", g.Chat.Count == 1 && d.Last.Title == "Bea" && d.Last.Text == "150 m", Since(g, 0));
        e.Command("status");
        Check("150 m out: the portals weren't even mapped", !g.Said("Mapping the portals"), g.Last);
        mark = g.Chat.Count;
        e.Command("route");
        Check("/wp route close by", g.Chat.Count == mark + 2 && g.Chat[mark] == "[WP] Nothing beats running there: 150 m, under a minute.", Since(g, mark));

        // ---- the target is on an island: you can't run there, the way goes by portal however near it looks
        e = RouteEngine(t, out g, out d);
        g.Me = East;
        e.Command("Ida");
        t0 = Run(e, 1000, 300);
        Check("to the island: by portal, and no time on foot is given", g.Chat[1].StartsWith("[WP] Fastest way to Ida: ") && !g.Chat[1].Contains("running there")
            && g.Chat[3] == "[WP] 2. In the Town Network, run 52 m to Portal to Isle." && g.Chat[4] == "[WP] 3. Run 140 m to Ida.", Since(g, 0));
        // no way on record: the marker points straight at it, as it always did
        e = RouteEngine(MiniWorld(null, "Portal to Isle"), out g, out d);
        g.Me = East;
        e.Command("Ida");
        t0 = Run(e, 1000, 300);
        Check("no way on record: the plain marker", g.Chat.Count == 1 && d.Last.Title == "Ida" && d.Last.Text.EndsWith("km"), Since(g, 0) + d.Last.Text);
        mark = g.Chat.Count;
        e.Command("route");
        Check("/wp route with no way", g.Chat[mark] == "[WP] No way to Ida on record from here: no portal or recall I know of leads there.", Since(g, mark));
    }

    // ============================================================================================
    static void RouteChoiceTests()
    {
        section = "route choice";
        PlaceTable t = MiniWorld(null);
        FakeGame g; FakeDrawer d;
        Engine e = RouteEngine(t, out g, out d);
        AcPos stone = East.Offset(20, 20, 0);
        e.Settings.Recalls["ls"] = stone;
        double v = RoutePlanner.SpeedForRunSkill(300);                          // 10.6 m/s
        double viaStone = Engine.LifestoneSeconds + Math.Sqrt(180 * 180 + 20 * 20) * 1.2 / v;     // /ls, then 181 m

        // 500 m out the recall would save 16 seconds: not enough to bother
        g.Me = Bea.Offset(-500, 0, 0);
        Check("the numbers: 500 m is too close to bother", viaStone * Engine.KeepFactor + Engine.KeepSeconds > 500 * 1.2 / v && viaStone < 500 * 1.2 / v);
        e.Command("Bea");
        int t0 = Run(e, 1000, 300);
        Check("too close to bother: straight there", g.Chat.Count == 1 && d.Last.Title == "Bea" && d.Last.Text == "500 m", Since(g, 0));
        e.Command("route");
        Check("/wp route says why, and lists it anyway", g.Chat[1].StartsWith("[WP] Running there takes about 1 min, this way under a minute: too close to bother, so the marker stays on Bea.")
            && g.Chat[2] == "[WP] 1. Lifestone recall: type /ls. It lands at " + stone.MapText + "." && g.Chat[3] == "[WP] 2. Run 181 m to Bea.", Since(g, 1));
        t0 = Run(e, t0 + 16, 300);
        Check("listing it doesn't take it", d.Last.Title == "Bea");

        // 700 m out it is taken
        Check("the numbers: 700 m is far enough", viaStone * Engine.KeepFactor + Engine.KeepSeconds < 700 * 1.2 / v);
        g.Me = Bea.Offset(-700, 0, 0);
        int mark = g.Chat.Count;
        t0 = Run(e, t0 + 16, 600);
        Check("700 m out: the recall", g.Chat.Count == mark + 3 && g.Chat[mark].StartsWith("[WP] Fastest way to Bea: under a minute (running there: about 1 min).")
            && d.Last.Title == "Lifestone recall" && d.Last.Text == "type /ls  (1 of 2)", Since(g, mark) + d.Last.Title + " / " + d.Last.Text);
        Check("the window: the recall step", e.DistanceLine == "1 of 2: Lifestone recall (type /ls)", e.DistanceLine);
        // the marker rides over your own head, label and all, with no arrow
        MarkerFrame f = d.Last;
        Near("recall step: over your head, north", f.Diamond.Lat, g.Me.NS, 1e-5);
        Near("recall step: over your head, east", f.Diamond.Lng, g.Me.EW, 1e-5);
        Near("recall step: at marker height", f.Diamond.Alt, g.Me.Z + Engine.Hover, 1e-4);
        Check("recall step: no arrow, label shown", !f.Pointer && f.TextSize > 0);
        // once on it, it stays while it is the faster thing to do: at 500 m it still is (it just wasn't worth starting)
        g.Me = Bea.Offset(-600, 0, 0);
        mark = g.Chat.Count;
        t0 = Run(e, t0 + 16, 700);
        Check("at 600 m: stays on the recall, not a word", d.Last.Title == "Lifestone recall" && g.Chat.Count == mark, Since(g, mark));
        g.Me = Bea.Offset(-500, 0, 0);
        t0 = Run(e, t0 + 16, 700);
        Check("at 500 m: still the recall; having walked 200 m, one hint about skipping it", d.Last.Title == "Lifestone recall" && g.Chat.Count == mark + 1
            && g.Last == "[WP] Not using Lifestone recall? /wp route skip leaves it out and shows the next best way.", Since(g, mark));
        g.Me = Bea.Offset(-400, 0, 0);
        t0 = Run(e, t0 + 16, 700);
        Check("the numbers: at 400 m the recall is still faster, at 300 m running is", 400 * 1.2 / v > viaStone && 300 * 1.2 / v < viaStone);
        Check("at 400 m: still the recall, the hint isn't repeated", d.Last.Title == "Lifestone recall" && g.Chat.Count == mark + 1, Since(g, mark));
        g.Me = Bea.Offset(-300, 0, 0);
        t0 = Run(e, t0 + 16, 700);
        Check("at 300 m: on foot, and it says so", d.Last.Title == "Bea" && d.Last.Text == "300 m" && g.Chat.Count == mark + 2
            && g.Last == "[WP] From here it's quicker on foot. The marker is on Bea.", Since(g, mark));
        g.Me = Bea.Offset(-500, 0, 0);
        t0 = Run(e, t0 + 16, 700);
        Check("back out to 500 m: stays on foot (taking the recall up again needs the margin)", d.Last.Title == "Bea" && g.Chat.Count == mark + 2, Since(g, mark));
        g.Me = Bea.Offset(-700, 0, 0);
        t0 = Run(e, t0 + 16, 700);
        Check("out to 700 m: the recall again", d.Last.Title == "Lifestone recall" && g.Chat[mark + 2].StartsWith("[WP] Fastest way to Bea: "), Since(g, mark));

        // another recall turns up that lands right at the target: that is another way, and the marker says so
        e.Command("recall primary here");                                       // (standing 700 m out: no use yet)
        g.Spellbook.Add(Engine.SpellPortalRecall1);
        g.Me = Bea.Offset(5, 0, 0);
        e.Command("recall primary here");
        g.Me = Bea.Offset(-700, 0, 0);
        mark = g.Chat.Count;
        t0 = Run(e, t0 + 16, 6000);
        Check("a better recall replaces the one shown", d.Last.Title == "Primary Portal Recall" && d.Last.Text == "cast it  (1 of 2)" && g.Chat[mark].StartsWith("[WP] A faster way to Bea from here: ")
            && g.Chat[mark + 1].StartsWith("[WP] Step 1 of 2: Primary Portal Recall: cast it. It lands at "), d.Last.Title + Since(g, mark));

        // the recall step follows you frame by frame when the camera is known, and shows with labels off
        e = RouteEngine(t, out g, out d);
        e.Settings.Recalls["ls"] = stone;
        e.Settings.ShowLabel = false;
        g.Me = Islet;
        g.HaveCamera = true;
        g.Cam = OnScreen(View(Islet.Offset(0, -8, 4), 0, 15));
        e.Command("Bea");
        t0 = Run(e, 1000, 200);
        Check("recall step with labels off: its label shows anyway", d.Last.Title == "Lifestone recall" && d.Last.TextSize > 0 && d.Last.Flat);
        e.Tick(t0 + 16);                                                         // a frame between two looks
        g.Me = Islet.Offset(3, 2, 0);
        g.Cam = OnScreen(View(g.Me.Offset(0, -8, 4), 0, 15));
        int frames = d.Frames.Count;
        e.Tick(t0 + 32);                                                         // still between two looks: only the drawing runs
        Check("a frame was drawn in between", d.Frames.Count == frames + 1);
        Near("the marker moved with you within the frame: north", d.Last.Diamond.Lat, g.Me.NS, 1e-5);
        Near("the marker moved with you within the frame: east", d.Last.Diamond.Lng, g.Me.EW, 1e-5);

        // ---- skipping: a recall is left out until you log off; a portal is taken off this server's routes
        e = RouteEngine(t, out g, out d);
        e.Notes.Load(Path.Combine(tmpDir, "skip_travel.txt"));
        e.NotesChanged();
        e.Settings.Recalls["ls"] = stone;
        g.Me = West;
        e.Command("Bea");
        t0 = Run(e, 1000, 300);
        Check("with the stone in Eastwick: the recall first", d.Last.Title == "Lifestone recall" && d.Last.Text == "type /ls  (1 of 2)", d.Last.Title);
        mark = g.Chat.Count;
        e.Command("route skip");
        Check("skip a recall", g.Chat[mark] == "[WP] Leaving Lifestone recall out until you log off. /wp route unskip brings it back.", Since(g, mark));
        t0 = Run(e, t0 + 16, 300);
        Check("the next best way: the portals", g.Chat[mark + 1].StartsWith("[WP] Fastest way to Bea: ") && d.Last.Title == "Portal to Town Network", Since(g, mark));
        mark = g.Chat.Count;
        e.Command("route skip");
        Check("skip a portal", g.Chat[mark] == "[WP] Took Portal to Town Network (at " + West.Offset(0, 50, 0).MapText + ") off the routes on this server. /wp route unskip puts back everything you skipped.", Since(g, mark));
        t0 = Run(e, t0 + 16, 300);
        Check("the next best way: the cave, three minutes of doubt and all", d.Last.Title == "Cave Mouth" && g.Chat[mark + 1].StartsWith("[WP] Fastest way to Bea: about 3 min"), Since(g, mark));
        Check("the skipped portal is on file", File.Exists(e.Notes.Path) && File.ReadAllText(e.Notes.Path).Contains("X\tPortal to Town Network\t"));
        e.Command("status");
        Check("status counts it", g.Said("13 portals in play (0 seen on this server, 1 skipped)"), g.Last);
        // another engine on the same server (your other character) leaves that portal out too, but has its own recalls
        FakeGame g2; FakeDrawer d2;
        Engine other = RouteEngine(t, out g2, out d2);
        other.Notes.Load(e.Notes.Path);
        other.NotesChanged();
        g2.Me = West;
        other.Command("Bea");
        Run(other, 1000, 300);
        Check("the other character skips that portal too", d2.Last.Title == "Cave Mouth", d2.Last.Title);
        mark = g.Chat.Count;
        e.Command("route unskip");
        Check("unskip", g.Chat[mark] == "[WP] Back on the routes: 2 skipped steps." && !File.ReadAllText(e.Notes.Path).Contains("X\t"), Since(g, mark));
        t0 = Run(e, t0 + 16, 300);
        Check("after unskip: the recall again", d.Last.Title == "Lifestone recall", d.Last.Title);
        e.Command("route unskip");
        Check("unskip with nothing skipped", g.Last == "[WP] Nothing is skipped.");
        e.Command("clear");
        e.Command("route skip");
        Check("skip with no route", g.Last == "[WP] There's no route step in front of you to skip.");

        // ---- standing at a route's portal without going through: one hint about skipping it
        e = RouteEngine(t, out g, out d);
        g.Me = West;
        e.Command("Bea");
        t0 = Run(e, 1000, 300);
        g.Me = West.Offset(0, 45, 0);
        mark = g.Chat.Count;
        t0 = Run(e, t0 + 16, 11000);
        Check("11 seconds at the portal: nothing yet", g.Chat.Count == mark);
        t0 = Run(e, t0 + 16, 2000);
        Check("13 seconds at the portal: how to skip it", g.Chat.Count == mark + 1 && g.Last == "[WP] No Portal to Town Network here? /wp route skip takes it off the routes.", Since(g, mark));
        t0 = Run(e, t0 + 16, 30000);
        Check("said once", g.Chat.Count == mark + 1);
        g.Me = West.Offset(0, 20, 0);                                           // stepping back resets the clock, not the hint
        t0 = Run(e, t0 + 16, 1000);
        g.Me = West.Offset(0, 45, 0);
        t0 = Run(e, t0 + 16, 14000);
        Check("still said once for this step", g.Chat.Count == mark + 1, Since(g, mark));

        // ---- your level decides which portals count; it is asked again every few seconds
        e = RouteEngine(t, out g, out d);
        g.MyLevel = 250;
        g.Me = West;
        e.Command("Bea");
        t0 = Run(e, 1000, 300);
        Check("level 250: the Elders' Gate", d.Last.Title == "Elders' Gate" && g.Chat[2].StartsWith("[WP] 1. Run 7 m to Elders' Gate at "), Since(g, 0));
        g.MyLevel = 40;
        mark = g.Chat.Count;
        t0 = Run(e, t0 + 16, 6000);
        Check("level 40 now: the Novices' Gate, and it says the way changed", d.Last.Title == "Novices' Gate" && g.Chat[mark].StartsWith("[WP] A faster way to Bea from here: "), Since(g, mark));
        g.MyLevel = 0;                                                          // the game doesn't say: nobody is kept out by level
        g.Run = 0;
        t0 = Run(e, t0 + 16, 6000);
        e.Command("status");
        Check("level and Run skill unknown: said, and guessed", g.Said("your level isn't known, running 10.0 m/s (a guess: your Run skill isn't known)"), g.Last);
        Check("level unknown: every portal that isn't closed is in play", g.Said("[WP] Routes: on. 16 portals in play;"), g.Last);
        g.WhoThrows = true;                                                     // the game won't say who you are at all
        t0 = Run(e, t0 + 16, 6000);
        e.Command("recalls");
        e.Command("status");
        Check("asking the game fails: the routes carry on", g.Said("[WP] Routes: on.") && d.Last.Visible);
        g.WhoThrows = false;

        // ---- two gates to the same place, 500 m apart: the one being shown stays until the other is clearly better
        string gates = PortalRow("Gate A", West.Offset(-50, 0, 0), Bea.Offset(2, 0, 0), "-", 0, 0) + PortalRow("Gate B", West.Offset(450, 0, 0), Bea.Offset(-2, 0, 0), "-", 0, 0);
        e = RouteEngine(MiniWorld(gates), out g, out d);
        g.Me = West.Offset(150, 0, 0);
        e.Command("Bea");
        t0 = Run(e, 1000, 300);
        Check("two gates: the nearer one", d.Last.Title == "Gate A" && d.Last.Text == "200 m  (1 of 2)", d.Last.Title + " / " + d.Last.Text);
        mark = g.Chat.Count;
        g.Me = West.Offset(210, 0, 0);                                          // now B is 20 m nearer than A
        t0 = Run(e, t0 + 16, 1200);
        Check("the other gate is a little nearer now: stays on the first", d.Last.Title == "Gate A" && d.Last.Text == "260 m  (1 of 2)" && g.Chat.Count == mark, d.Last.Title + " / " + d.Last.Text + Since(g, mark));
        g.Me = West.Offset(440, 0, 0);                                          // right at B, 490 m from A
        t0 = Run(e, t0 + 16, 1200);
        Check("the other gate is far nearer: the marker moves, and says so", d.Last.Title == "Gate B" && d.Last.Text == "10 m  (1 of 2)" && g.Chat.Count == mark + 2
            && g.Chat[mark].StartsWith("[WP] A faster way to Bea from here: ") && g.Chat[mark].EndsWith(", 2 steps (/wp route lists them).")
            && g.Chat[mark + 1].StartsWith("[WP] Step 1 of 2: run 10 m to Gate B at "), Since(g, mark));
        // standing in a portal's reach the way says take it, not run 0 m
        g.Me = West.Offset(451, 0, 0);
        e.Command("route");
        Check("right at it: take it", g.Chat[g.Chat.Count - 2].StartsWith("[WP] 1. Take Gate B at "), g.Chat[g.Chat.Count - 2]);

        // ---- a portal that needs a quest flag says so
        e = RouteEngine(MiniWorld(null, "Portal to Eastwick", "Cave Exit", "Odd Exit"), out g, out d);
        g.Me = West;
        e.Command("Bea");
        t0 = Run(e, 1000, 300);
        Check("quest portal: said in the way", g.Chat[2].StartsWith("[WP] 1. Run 7 m to Secret Door at ") && g.Chat[2].EndsWith(" (it needs a quest flag)."), Since(g, 0));
    }

    // ============================================================================================
    static void RouteDungeonTests()
    {
        section = "route dungeons";
        PlaceTable t = MiniWorld(null);
        FakeGame g; FakeDrawer d;
        Engine e = RouteEngine(t, out g, out d);
        AcPos mine = East.Offset(300, 300, 0);

        // ---- someone inside a dungeon: the way in is a route of two steps
        g.Me = East;
        e.Command("Digger");
        Check("marked, inside the mine", g.Last == "[WP] Marked Digger, Miner, inside Mine.", g.Last);
        int t0 = Run(e, 1000, 300);
        Check("the way in is said as a route", g.Chat[1].StartsWith("[WP] Fastest way to Digger: ") && !g.Chat[1].Contains("running there")
            && g.Chat[2] == "[WP] 1. Run 424 m to Mine Entrance at " + mine.MapText + "." && g.Chat[3] == "[WP] 2. In Mine, run 40 m to Digger.", Since(g, 0));
        Check("the marker is on the entrance", d.Last.Title == "Mine Entrance" && d.Last.Text == "424 m  (1 of 2)", d.Last.Title + " / " + d.Last.Text);
        int mark = g.Chat.Count;
        t0 = Walk(e, g, t0, mine, MineIn);
        Check("inside: the last leg, said once", g.Chat.Count == mark + 1 && g.Last == "[WP] Step 2 of 2: in Mine, run 40 m to Digger.", Since(g, mark));
        Check("inside: the marker is on Digger", d.Last.Title == "Digger" && d.Last.Text == "40 m", d.Last.Title + " / " + d.Last.Text);

        // ---- a level further down: through the mine
        e = RouteEngine(t, out g, out d);
        g.Me = East;
        e.Command("Lurker");
        t0 = Run(e, 1000, 300);
        Check("two dungeons deep", g.Chat[2].StartsWith("[WP] 1. Run 424 m to Mine Entrance") && g.Chat[3] == "[WP] 2. In Mine, run 50 m to Deep Shaft."
            && g.Chat[4] == "[WP] 3. In Deep, run 20 m to Lurker.", Since(g, 0));
        t0 = Walk(e, g, t0, mine, MineIn);
        Check("in the mine: the marker is on the shaft", d.Last.Title == "Deep Shaft" && d.Last.Text == "50 m  (2 of 3)", d.Last.Title + " / " + d.Last.Text);
        t0 = Walk(e, g, t0, DeepShaft, DeepIn);
        Check("down there: the marker is on Lurker", d.Last.Title == "Lurker" && d.Last.Text == "20 m" && g.Last == "[WP] Step 3 of 3: in Deep, run 20 m to Lurker.", g.Last);

        // ---- a dungeon as the target: one step, so no "1 of 1"
        e = RouteEngine(t, out g, out d);
        g.Me = East;
        e.Command("Mine");
        Check("marked the dungeon", g.Chat[0] == "[WP] Marked Mine (dungeon).", g.Chat[0]);
        mark = g.Chat.Count;
        t0 = Run(e, 1000, 300);
        Check("the way to a dungeon", g.Chat[mark].StartsWith("[WP] Fastest way to Mine: ") && g.Chat[mark + 1] == "[WP] 1. Run 424 m to Mine Entrance at " + mine.MapText + "."
            && g.Chat.Count == mark + 3, Since(g, mark));
        Check("one step: no counting", d.Last.Title == "Mine Entrance" && d.Last.Text == "424 m" && e.DistanceLine == "Way there: Mine Entrance, 424 m north-east", d.Last.Text + " | " + e.DistanceLine);
        e.Command("status");
        Check("status for a one-step way", g.Said("[WP] State: marker on the way there."), g.Last);
        {
            // logging in with it still marked: the one line counts one step, not "1 steps"
            string keptMine = e.Settings.LastTarget;
            FakeGame g2; FakeDrawer d2;
            Engine e2 = RouteEngine(t, out g2, out d2);
            e2.Settings.LastTarget = keptMine;
            g2.Me = East;
            e2.RestoreTarget();
            Run(e2, 1000, 300);
            Check("after login, a one-step way", g2.Chat.Count == 1 && g2.Last.StartsWith("[WP] Mine is still marked. The fast way there has 1 step, ") && g2.Last.EndsWith(": /wp route lists them."), Since(g2, 0));
        }
        t0 = Walk(e, g, t0, mine, MineIn);
        Check("in it", g.Last == "[WP] You're in Mine." && e.DistanceLine == "You're in it", g.Last + " | " + e.DistanceLine);

        // ---- from inside a dungeon to someone outside: the marker shows the way out
        e = RouteEngine(t, out g, out d);
        g.Me = Digger;
        e.Command("Bea");
        t0 = Run(e, 1000, 300);
        Check("the way out is the first step", g.Chat[2] == "[WP] 1. In Mine, run 38 m to Mine Exit." && d.Last.Title == "Mine Exit" && d.Last.Text == "38 m  (1 of 2)", Since(g, 0));
        t0 = Walk(e, g, t0, Inside(0x0102, 12, 10, 0), East.Offset(300, 290, 0));
        Check("outside: the plain marker", d.Last.Title == "Bea" && g.Last == "[WP] Step 2 of 2: run 307 m to Bea.", g.Last);

        // ---- no way known into the dungeon: what the plugin always did (the nearest way in on record, or none)
        e = RouteEngine(MiniWorld(null, "Mine Entrance"), out g, out d);
        g.Me = East;
        e.Command("Digger");
        t0 = Run(e, 1000, 300);
        Check("no portal with a landing spot: the old way-in line", g.Said("[WP] Digger is inside Mine. The marker shows the way in: Mine Entrance at " + mine.MapText + ".")
            && d.Last.Title == "Digger via Mine Entrance", Since(g, 0));
    }

    // ============================================================================================
    static void RecallLearningTests()
    {
        section = "recalls";
        PlaceTable t = MiniWorld(null);
        FakeGame g; FakeDrawer d;
        Engine e = RouteEngine(t, out g, out d);
        AcPos westStone = West.Offset(20, 20, 0), eastStone = East.Offset(20, 20, 0);

        // ---- attuning to a lifestone says where /ls lands
        g.Me = westStone.Offset(1, 0, 0);
        int t0 = Run(e, 1000, 200);
        e.SettingsDirty = false;
        e.ChatLine(Attuned + "\n");
        Check("attuned: noted where you stand", Noted(e, "ls", westStone.Offset(1, 0, 0)) && e.SettingsDirty && g.Last == "[WP] Noted: Lifestone recall lands at " + westStone.MapText + ".", g.Last);
        e.ChatLine(Attuned);
        Check("attuned again on the same spot: nothing new to say", g.Chat.Count == 1);

        // ---- and the route uses it. From the islet nothing else leads anywhere.
        g.Me = Islet;
        e.Command("Willa");
        t0 = Run(e, t0 + 16, 300);
        Check("the way starts with /ls", g.Chat[3] == "[WP] 1. Lifestone recall: type /ls. It lands at " + westStone.MapText + "." && g.Chat[4] == "[WP] 2. Run 22 m to Willa."
            && g.Chat.Count == 5, Since(g, 1));
        Check("no hint: /ls is known and there are no spells", !g.Said("Not counted yet"));
        // somebody else recalls next to you: not your recall
        e.ChatLine("AnotherPlayer is recalling to the lifestone.");
        t0 = Jump(e, g, t0, Islet.Offset(40, 0, 0));
        Check("someone else's recall teaches nothing", Noted(e, "ls", westStone.Offset(1, 0, 0)) && g.Chat.Count == 5, Since(g, 5));
        // yours: you land where it was noted, and the route moves on
        e.ChatLine("YourCharacter is recalling to the lifestone.\n");
        t0 = Run(e, t0 + 16, 14000);
        t0 = Jump(e, g, t0, westStone.Offset(1, 0, 0));
        Check("after /ls: the last leg", g.Chat.Count == 6 && g.Last == "[WP] Step 2 of 2: run 22 m to Willa." && d.Last.Title == "Willa", Since(g, 5));

        // ---- /ls lands somewhere else than noted (you attuned elsewhere while the plugin wasn't looking)
        g.Me = Islet;
        e.Command("Willa");
        t0 = Run(e, t0 + 16, 300);
        int mark = g.Chat.Count;
        e.ChatLine("yourcharacter is recalling to the lifestone.");                    // names compare without case
        t0 = Jump(e, g, t0, eastStone);
        Check("landed elsewhere: noted, and a way from there", Noted(e, "ls", eastStone) && g.Chat[mark] == "[WP] Noted: Lifestone recall lands at " + eastStone.MapText + "."
            && g.Chat[mark + 1].StartsWith("[WP] Fastest way to Willa: ") && d.Last.Title == "Portal to Town Network", Since(g, mark));
        // a few steps off the noted spot is the same landing: not a word
        e.Command("clear");
        mark = g.Chat.Count;
        g.Me = Islet;
        t0 = Run(e, t0 + 16, 200);
        e.ChatLine("YourCharacter is recalling to the lifestone.");
        t0 = Jump(e, g, t0, eastStone.Offset(6, 3, 0));
        Check("6 m from last time: the same landing", Noted(e, "ls", eastStone) && g.Chat.Count == mark, Since(g, mark));
        // 40 m off: the note moves, quietly
        g.Me = Islet;
        t0 = Run(e, t0 + 16, 200);
        e.ChatLine("YourCharacter is recalling to the lifestone.");
        t0 = Jump(e, g, t0, eastStone.Offset(40, 0, 0));
        Check("40 m from last time: noted without a line", Noted(e, "ls", eastStone.Offset(40, 0, 0)) && g.Chat.Count == mark, Since(g, mark));

        // /ls takes a good while to send you off: half a minute after the line it is still that recall
        g.Me = Islet;
        t0 = Run(e, t0 + 16, 200);
        e.ChatLine("YourCharacter is recalling to the lifestone.");
        t0 = Run(e, t0 + 16, 30000);
        t0 = Jump(e, g, t0, West);
        Check("30 seconds after the /ls line: still the recall's trip", Noted(e, "ls", West), g.Last);
        e.Command("recall ls forget");
        g.Me = eastStone.Offset(40, 0, 0);
        e.Command("recall ls here");
        mark = g.Chat.Count;

        // ---- the recall line has to be fresh: a minute later you walk through a portal, and that is a portal
        g.Me = West;
        t0 = Run(e, t0 + 16, 200);
        e.ChatLine("YourCharacter is recalling to the lifestone.");
        t0 = Run(e, t0 + 16, 45000);                                            // it came to nothing
        t0 = Walk(e, g, t0, West.Offset(0, 50, 0), HubDrop);
        Check("a stale recall line doesn't claim a portal trip", Noted(e, "ls", eastStone.Offset(40, 0, 0)) && Noted(e, "2645", HubDrop));
        // somebody talking about fizzles calls nothing off: only what the game says to you does
        g.Me = Islet;
        t0 = Run(e, t0 + 16, 200);
        e.ChatLine("YourCharacter is recalling to the lifestone.");
        e.ChatLine("AnotherPlayer says, \"my spell fizzled, I was too busy\"");
        e.ChatLine("Some Other Player tells you, \"you cannot recall that\"");
        t0 = Jump(e, g, t0, West.Offset(200, 0, 0));
        Check("talk about fizzles doesn't call a recall off", Noted(e, "ls", West.Offset(200, 0, 0)), g.Last);
        e.Command("recall ls forget");
        g.Me = eastStone.Offset(40, 0, 0);
        e.Command("recall ls here");
        // "too recently" (the PK timer) calls the recall off at once
        g.Me = West;
        t0 = Run(e, t0 + 16, 200);
        e.Settings.Recalls.Remove("2645");
        e.ChatLine("YourCharacter is recalling to the lifestone.");
        e.ChatLine("You have been involved in a player killer battle too recently to do that!");
        t0 = Walk(e, g, t0, West.Offset(0, 50, 0), HubDrop);
        Check("a recall the game refused doesn't claim a portal trip", Noted(e, "ls", eastStone.Offset(40, 0, 0)) && Noted(e, "2645", HubDrop));

        // ---- the other typed recalls: noted when you use them, by the line the game says
        string[][] typed = {
            new string[] { "YourCharacter is recalling home.", "hr", "House recall" },
            new string[] { "YourCharacter is recalling to the marketplace.", "mp", "Marketplace recall" },
            new string[] { "YourCharacter is going to the Allegiance hometown.", "ah", "Allegiance hometown recall" },
            new string[] { "YourCharacter is recalling to the Allegiance housing.", "hom", "Mansion recall" } };
        for (int i = 0; i < typed.Length; i++)
        {
            g.Me = West;
            t0 = Run(e, t0 + 16, 200);
            AcPos lands = Isle.Offset(100 * i, 60, 0);
            e.ChatLine(typed[i][0]);
            t0 = Jump(e, g, t0, lands);
            Check(typed[i][1] + ": noted", Noted(e, typed[i][1], lands) && g.Last == "[WP] Noted: " + typed[i][2] + " lands at " + lands.MapText + ".", g.Last);
        }
        g.Me = West;
        t0 = Run(e, t0 + 16, 200);
        mark = g.Chat.Count;
        e.ChatLine("YourCharacter is going to the PK Arena.");
        t0 = Jump(e, g, t0, Islet);
        Check("an arena trip teaches nothing", g.Chat.Count == mark && e.Settings.Recalls.Count == 6, e.Settings.Recalls.Count.ToString());
        // a house recall next to Ida: the way to Ida from Westham uses it, and says what to type
        e.Settings.Recalls["hr"] = Isle.Offset(140, 0, 0);
        g.Me = West;
        e.Command("Ida");
        t0 = Run(e, t0 + 16, 300);
        Check("a typed recall in a route", g.Said("[WP] 1. House recall: type /hr. It lands at " + Isle.Offset(140, 0, 0).MapText + ".") && d.Last.Text == "type /hr  (1 of 2)", g.Last);
        e.Command("clear");

        // ---- /wp recalls and fixing one by hand
        mark = g.Chat.Count;
        e.Command("recalls");
        Check("/wp recalls lists what is noted", g.Chat[mark] == "[WP] /ls lands at " + eastStone.Offset(40, 0, 0).MapText + "."
            && g.Chat[mark + 1].StartsWith("[WP] House recall (/hr) lands at ") && g.Chat[mark + 4].StartsWith("[WP] Mansion recall (/hom) lands at ")
            && g.Chat[mark + 5].StartsWith("[WP] If one is wrong: /wp recall ") && g.Chat.Count == mark + 6, Since(g, mark));
        g.Me = westStone;
        e.Command("recall ls here");
        Check("/wp recall ls here", Noted(e, "ls", westStone) && g.Last == "[WP] Noted: Lifestone recall lands at " + westStone.MapText + ".", g.Last);
        g.Me = westStone.Offset(5, 0, 0);
        e.Command("recall ls here");
        Check("/wp recall ls here, 5 m from the last spot: taken as said", Noted(e, "ls", westStone.Offset(5, 0, 0)));
        e.Command("recall mansion forget");
        Check("/wp recall mansion forget", !e.Settings.Recalls.ContainsKey("hom") && g.Last == "[WP] Forgot where Mansion recall lands.", g.Last);
        e.Command("recall mansion forget");
        Check("forget what isn't there", g.Last == "[WP] I had nothing for Mansion recall.");
        e.Command("recall");
        Check("/wp recall alone: how to", g.Last.StartsWith("[WP] /wp recall ls|house|market|hometown|mansion|spell|primary|secondary|portal here | forget."));
        e.Command("recall nonsense here");
        Check("/wp recall with a word it doesn't know", g.Last.StartsWith("[WP] /wp recall ls|"));
        Engine fresh = RouteEngine(t, out g, out d);
        fresh.Command("recalls");
        Check("/wp recalls with nothing noted", g.Chat[0] == "[WP] /ls: not seen yet. Use it once, or attune to a lifestone, and I'll note where it lands." && g.Chat.Count == 2, Since(g, 0));

        // ---- dying sends you to your lifestone: no portal is blamed for the trip, and /ls is noted from it
        e = RouteEngine(t, out g, out d);
        g.Me = West.Offset(0, 49, 0);                                           // right at the Town Network portal
        t0 = Run(e, 1000, 200);
        e.Died();
        t0 = Jump(e, g, t0, eastStone);
        Check("death: no portal learned", e.Notes.Learned.Count == 0, Since(g, 0));
        Check("death: where you came back is where /ls lands", Noted(e, "ls", eastStone) && e.Settings.Recalls.Count == 1 && e.SettingsDirty
            && g.Chat.Count == 1 && g.Last == "[WP] You came back at " + eastStone.MapText + ". Noted: that's where /ls lands.", Since(g, 0));
        // ...but only while /ls has no note. A server may do something else with its dead, so the next death
        // somewhere else moves nothing: /ls itself and attuning are what count.
        g.Me = West.Offset(0, 49, 0);
        t0 = Run(e, t0 + 16, 200);
        mark = g.Chat.Count;
        e.Died();
        t0 = Jump(e, g, t0, Isle);
        Check("a later death elsewhere: the note stays, nothing said", Noted(e, "ls", eastStone) && e.Settings.Recalls.Count == 1 && e.Notes.Learned.Count == 0
            && g.Chat.Count == mark, Since(g, mark));
        // /ls itself still corrects it
        g.Me = West;
        t0 = Run(e, t0 + 16, 200);
        e.ChatLine("YourCharacter is recalling to the lifestone.");
        t0 = Jump(e, g, t0, Isle);
        Check("and /ls still has the last word", Noted(e, "ls", Isle) && g.Last == "[WP] Noted: Lifestone recall lands at " + Isle.MapText + ".", g.Last);
        // dying in sight of your own lifestone is no trip at all
        e = RouteEngine(t, out g, out d);
        g.Me = eastStone.Offset(12, 0, 0);
        t0 = Run(e, 1000, 200);
        e.Died();
        t0 = Jump(e, g, t0, eastStone);
        Check("dying 12 m from the lifestone: nothing to go by", e.Settings.Recalls.Count == 0 && g.Chat.Count == 0, Since(g, 0));
    }

    // ============================================================================================
    static void RecallSpellTests()
    {
        section = "recall spells";
        PlaceTable t = MiniWorld(null);
        FakeGame g; FakeDrawer d;
        Engine e = RouteEngine(t, out g, out d);
        g.Spellbook.Add(Engine.SpellPortalRecall1);
        g.Spellbook.Add(Engine.SpellPortalRecall2);
        g.Spellbook.Add(Engine.SpellLifestoneRecall);
        g.Spellbook.Add(Engine.SpellPortalRecall);
        const int HubPortalObject = 0x7001, StoneObject = 0x7002, GatewayObject = 0x7003, StrangeObject = 0x7004, WestPortalObject = 0x7005;
        g.ObjectPos[WestPortalObject] = HubToWest; g.ObjectName[WestPortalObject] = "Portal to Westham";
        g.ObjectPos[HubPortalObject] = HubToEast; g.ObjectName[HubPortalObject] = "Portal to Eastwick";
        g.ObjectPos[StoneObject] = West.Offset(20, 20, 0); g.ObjectName[StoneObject] = "Life Stone";
        g.ObjectPos[GatewayObject] = HubToEast; g.ObjectName[GatewayObject] = "Gateway";       // summoned right on top of a real portal
        g.ObjectPos[StrangeObject] = West.Offset(70, 0, 0); g.ObjectName[StrangeObject] = "Hub Gate";

        // ---- the hint names the spells you have whose landing spots aren't known
        g.Me = West;
        e.Command("Bea");
        int t0 = Run(e, 1000, 300);
        Check("hint: /ls and the tie recalls you know (Portal Recall takes care of itself)",
            g.Last == "[WP] Not counted yet, because I haven't seen where they land: /ls, Lifestone Recall spell, Primary Portal Recall, Secondary Portal Recall. Use each once and it joins the routes.", g.Last);
        e.Command("clear");
        e.Command("Bea");
        t0 = Run(e, t0 + 16, 300);
        Check("the hint comes once", g.Count("Not counted yet") == 1);
        e.Command("clear");

        // ---- tying to a portal the table knows: Primary Portal Recall lands where that portal leads
        g.Me = HubToEast.Offset(3, 0, 0);
        t0 = Run(e, t0 + 16, 200);
        e.SpellCast(Engine.SpellPortalTie1, HubPortalObject);
        t0 = Run(e, t0 + 16, 4000);
        e.ChatLine(TiedPortal);
        Check("primary tie: noted from the table", Noted(e, "48", East.Offset(10, 0, 0)) && g.Last == "[WP] Noted: Primary Portal Recall lands at " + East.Offset(10, 0, 0).MapText + ".", g.Last);
        // from the islet: one cast and a short run
        g.Me = Islet;
        e.Command("Bea");
        t0 = Run(e, t0 + 16, 300);
        Check("the way by tie recall", g.Said("[WP] 1. Primary Portal Recall: cast it. It lands at " + East.Offset(10, 0, 0).MapText + ".") && d.Last.Title == "Primary Portal Recall"
            && d.Last.Text == "cast it  (1 of 2)", d.Last.Title + " / " + d.Last.Text);
        e.SpellCast(Engine.SpellPortalRecall1, 0);
        t0 = Run(e, t0 + 16, 5000);
        int mark = g.Chat.Count;
        t0 = Jump(e, g, t0, East.Offset(11, 1, 0));
        Check("cast it: the last leg", g.Chat.Count == mark + 1 && g.Last == "[WP] Step 2 of 2: run 189 m to Bea." && d.Last.Title == "Bea", Since(g, mark));
        e.Command("clear");
        // without the spell in your book the note is no use to the routes
        g.Spellbook.Remove(Engine.SpellPortalRecall1);
        g.Me = Islet;
        e.Command("Bea");
        t0 = Run(e, t0 + 16, 6000);
        Check("spell not in the book: not in the way", d.Last.Title == "Bea" && !g.Said("A faster way"), d.Last.Title);
        g.Spellbook.Add(Engine.SpellPortalRecall1);
        t0 = Run(e, t0 + 16, 6000);
        Check("learned the spell: the way appears", d.Last.Title == "Primary Portal Recall", d.Last.Title);
        e.Command("clear");

        // ---- the secondary tie, on a summoned portal: nobody can tell where a Gateway leads
        e.Settings.Recalls["2647"] = Isle;
        e.SpellCast(Engine.SpellPortalTie2, GatewayObject);
        e.ChatLine(TiedPortal);
        Check("tie on a Gateway: the old note is dropped, and it says what to do", !e.Settings.Recalls.ContainsKey("2647")
            && g.Last == "[WP] I can't tell where Secondary Portal Recall leads now. Cast it once and I'll note where it lands.", g.Last);
        // ...so cast it once
        g.Me = West;
        t0 = Run(e, t0 + 16, 200);
        e.SpellCast(Engine.SpellPortalRecall2, 0);
        t0 = Jump(e, g, t0, Isle.Offset(30, 30, 0));
        Check("cast once: noted from the landing", Noted(e, "2647", Isle.Offset(30, 30, 0)) && g.Last == "[WP] Noted: Secondary Portal Recall lands at " + Isle.Offset(30, 30, 0).MapText + ".", g.Last);
        // a tie on something the table doesn't have
        e.SpellCast(Engine.SpellPortalTie2, StrangeObject);
        e.ChatLine(TiedPortal);
        Check("tie on an unknown portal: dropped", !e.Settings.Recalls.ContainsKey("2647"));
        // a tie that fails says so, and changes nothing
        e.Settings.Recalls["48"] = East;
        e.SpellCast(Engine.SpellPortalTie1, StrangeObject);
        e.ChatLine("You cannot link that.");
        e.ChatLine(TiedPortal);                                                 // (a line from some other cast, later)
        Check("a failed tie changes nothing", Noted(e, "48", East));
        // the game's line with no cast seen: nothing to go on
        e.ChatLine(TiedPortal);
        Check("a tie line out of the blue changes nothing", Noted(e, "48", East));
        // a tie cast long ago doesn't count for a line that comes now
        e.SpellCast(Engine.SpellPortalTie1, WestPortalObject);
        t0 = Run(e, t0 + 16, 31000);
        e.ChatLine(TiedPortal);
        Check("a stale tie cast changes nothing", Noted(e, "48", East));
        e.SpellCast(Engine.SpellPortalTie1, WestPortalObject);
        t0 = Run(e, t0 + 16, 20000);
        e.ChatLine(TiedPortal);
        Check("a tie that takes 20 seconds still counts", Noted(e, "48", West.Offset(10, 0, 0)));
        e.Command("recall primary forget");
        g.Me = East;
        e.Command("recall primary here");
        // the wrong kind of line for the spell
        e.SpellCast(Engine.SpellPortalTie1, HubPortalObject);
        e.ChatLine(TiedStone);
        Check("a lifestone line doesn't finish a portal tie", Noted(e, "48", East) && !e.Settings.Recalls.ContainsKey("1635"));

        // ---- Lifestone Tie: the spell recall lands on the stone itself
        e.SpellCast(Engine.SpellLifestoneTie, StoneObject);
        e.ChatLine(TiedStone);
        Check("lifestone tie: noted at the stone", Noted(e, "1635", West.Offset(20, 20, 0)) && g.Last == "[WP] Noted: Lifestone Recall spell lands at " + West.Offset(20, 20, 0).MapText + ".", g.Last);
        // the game can't say which stone: the table's nearest one will do
        e.Settings.Recalls.Remove("1635");
        g.Me = East.Offset(40, 40, 0);
        t0 = Run(e, t0 + 16, 200);
        e.SpellCast(Engine.SpellLifestoneTie, 0x7999);
        e.ChatLine(TiedStone);
        Check("lifestone tie, stone not seen: the table's nearest", Noted(e, "1635", East.Offset(20, 20, 0)));
        e.Settings.Recalls.Remove("1635");
        g.Me = Islet;
        t0 = Run(e, t0 + 16, 200);
        e.SpellCast(Engine.SpellLifestoneTie, 0x7999);
        e.ChatLine(TiedStone);
        Check("lifestone tie with no stone on record anywhere near: asks for a cast", !e.Settings.Recalls.ContainsKey("1635") && g.Last.StartsWith("[WP] I can't tell where Lifestone Recall spell leads now."), g.Last);
        g.Me = West;
        t0 = Run(e, t0 + 16, 200);
        e.SpellCast(Engine.SpellLifestoneRecall, 0);
        t0 = Jump(e, g, t0, East.Offset(20, 20, 0));
        Check("Lifestone Recall cast: noted from the landing", Noted(e, "1635", East.Offset(20, 20, 0)));

        // ---- a cast that fizzles, then a walk through a portal: the portal's trip, not the spell's
        g.Me = West;
        t0 = Run(e, t0 + 16, 200);
        e.SpellCast(Engine.SpellPortalRecall1, 0);
        e.ChatLine("Your spell fizzled.");
        t0 = Walk(e, g, t0, West.Offset(0, 50, 0), HubDrop);
        Check("fizzle: the tie note stays put", Noted(e, "48", East) && Noted(e, "2645", HubDrop));
        // a cast long before the trip doesn't claim it either
        g.Me = West;
        t0 = Run(e, t0 + 16, 200);
        e.SpellCast(Engine.SpellPortalRecall1, 0);
        t0 = Run(e, t0 + 16, 26000);
        t0 = Walk(e, g, t0, West.Offset(0, 50, 0), HubDrop);
        Check("a stale cast doesn't claim a portal trip", Noted(e, "48", East));

        // ---- Portal Recall goes where the last portal that allows it went
        g.Me = West;
        t0 = Run(e, t0 + 16, 200);
        t0 = Walk(e, g, t0, West.Offset(0, -5, 0), Inside(0x0101, 10, 10, 0));    // the cave mouth doesn't allow recall
        Check("a portal that doesn't allow recall leaves Portal Recall alone", Noted(e, "2645", HubDrop));
        t0 = Walk(e, g, t0, Inside(0x0101, 30, 10, 0), Bea.Offset(-20, 0, 0));
        Check("nor does its exit", Noted(e, "2645", HubDrop));
        e.Command("recall spell forget");
        g.Me = Islet;
        e.Command("Bea");
        t0 = Run(e, t0 + 16, 300);
        // from the islet: Primary Portal Recall lands in Eastwick itself; Portal Recall would land in the Town Network
        Check("the better of two recalls is taken", d.Last.Title == "Primary Portal Recall", d.Last.Title);
        e.Command("route skip");
        t0 = Run(e, t0 + 16, 300);
        Check("skip that: Portal Recall into the Town Network", d.Last.Title == "Portal Recall" && d.Last.Text == "cast it  (1 of 3)" && g.Said("[WP] 1. Portal Recall: cast it. It lands in the Town Network."), d.Last.Title + " / " + d.Last.Text);
        e.SpellCast(Engine.SpellPortalRecall, 0);
        t0 = Jump(e, g, t0, HubDrop.Offset(1, 1, 0));
        Check("Portal Recall cast: on to the hub's portal", d.Last.Title == "Portal to Eastwick" && d.Last.Text.EndsWith("(2 of 3)"), d.Last.Title + " / " + d.Last.Text);
        e.Command("clear");

        // ---- a recall spell with a fixed landing spot: in the route as soon as it's in your book
        e.Command("recall portal forget");
        g.Me = West;
        e.Command("Ida");
        t0 = Run(e, t0 + 16, 300);
        Check("to Ida without the Colosseum Recall: by the portals", d.Last.Title == "Portal to Town Network", d.Last.Title);
        g.Spellbook.Add(4213);
        mark = g.Chat.Count;
        t0 = Run(e, t0 + 16, 6000);
        Check("with it in the book: one cast, and it says the way changed", d.Last.Title == "Colosseum Recall" && g.Chat[mark].StartsWith("[WP] A faster way to Ida from here: ")
            && g.Chat[mark + 1] == "[WP] Step 1 of 2: Colosseum Recall: cast it. It lands at " + Isle.Offset(30, 0, 0).MapText + "." && g.Chat.Count == mark + 2, Since(g, mark));
        e.SpellCast(4213, 0);
        t0 = Jump(e, g, t0, Isle.Offset(30, 0, 0));
        Check("cast it: the last leg, nothing to note", d.Last.Title == "Ida" && !g.Said("Noted: Recall"), g.Last);
        mark = g.Chat.Count;
        e.Command("recalls");
        Check("/wp recalls with spells", Since(g, mark).Contains("[WP] Primary Portal Recall lands at ") && Since(g, mark).Contains("[WP] Secondary Portal Recall: not seen yet. Cast it once, or tie again, and I'll note where it lands.")
            && Since(g, mark).Contains("[WP] Lifestone Recall spell: not seen yet.") && Since(g, mark).Contains("[WP] Portal Recall: I'll know once you walk through a portal that allows it.")
            && Since(g, mark).Contains("[WP] Recall spells in your spellbook that always land on the same spot: Colosseum Recall.")
            && Since(g, mark).Contains("[WP] 1 left out until you log off (/wp route unskip)."), Since(g, mark));
        // a cast of some other spell is none of our business: cast a few steps from a portal, and through it
        g.Me = Isle.Offset(5, 50, 0);
        t0 = Run(e, t0 + 16, 200);
        e.Command("recall portal forget");
        e.SpellCast(1, 0x1234);
        t0 = Walk(e, g, t0, Isle.Offset(0, 50, 0), HubDrop);
        Check("any other spell: the portal trip is a portal trip", Noted(e, "2645", HubDrop));
    }

    // ============================================================================================
    static void LearnedPortalTests()
    {
        section = "learned portals";
        PlaceTable t = MiniWorld(null);
        FakeGame g; FakeDrawer d;
        Engine e = RouteEngine(t, out g, out d);
        string file = Path.Combine(tmpDir, "YourServer_travel.txt");
        e.Notes.Load(file);
        e.NotesChanged();
        AcPos gate = West.Offset(-60, 0, 0), gateLands = Bea.Offset(30, 0, 0);
        g.Portals.Add(new KeyValuePair<string, AcPos>("Hub Gate", gate));        // this server has a portal the table doesn't
        g.Spellbook.Add(Engine.SpellPortalRecall);
        e.Settings.Recalls["2645"] = Isle;

        // ---- walk through it once: learned, and on file
        g.Me = West;
        e.Command("status");                                                    // (the portals in play are worked out now, before it is learned)
        Check("before: the table's portals", g.Said("14 portals in play; you are level 126"), g.Last);
        g.Chat.Clear();
        int t0 = Run(e, 1000, 200);
        t0 = Walk(e, g, t0, gate, gateLands);
        Check("learned: said", g.Chat.Count == 1 && g.Last == "[WP] Learned a portal: Hub Gate at " + gate.MapText + " lands at " + gateLands.MapText + ". Routes can use it now.", Since(g, 0));
        Check("learned: kept", e.Notes.Learned.Count == 1 && e.Notes.Learned[0].Name == "Hub Gate" && At(e.Notes.Learned[0].From, gate) && At(e.Notes.Learned[0].To, gateLands) && e.Notes.Learned[0].Learned);
        Check("learned: on file", File.Exists(file) && File.ReadAllText(file).Contains("P\tHub Gate\t" + PosCols(gate) + "\t" + PosCols(gateLands)), File.Exists(file) ? File.ReadAllText(file) : "no file");
        Check("nobody knows whether it allows recall: Portal Recall is unknown now", !e.Settings.Recalls.ContainsKey("2645"));
        // the way to Bea from Westham now goes through it
        g.Me = West;
        e.Command("Bea");
        t0 = Run(e, t0 + 16, 300);
        Check("routes use it", g.Chat[2] == "[WP] Fastest way to Bea: under a minute (running there: about 16 min)." && g.Chat[3] == "[WP] 1. Run 60 m to Hub Gate at " + gate.MapText + "."
            && g.Chat[4] == "[WP] 2. Run 30 m to Bea." && d.Last.Title == "Hub Gate", Since(g, 1));
        // it can be skipped like any other
        e.Command("route skip");
        t0 = Run(e, t0 + 16, 300);
        Check("a learned portal that is skipped is out of the way", d.Last.Title == "Portal to Town Network" && g.Said("[WP] Took Hub Gate (at " + gate.MapText + ") off the routes on this server."), d.Last.Title);
        e.Command("route unskip");
        t0 = Run(e, t0 + 16, 300);
        Check("and back after unskip", d.Last.Title == "Hub Gate", d.Last.Title);
        // going through again changes nothing and says nothing
        int mark = g.Chat.Count;
        t0 = Walk(e, g, t0, gate, gateLands.Offset(2, 1, 0));
        Check("through it again: just the next step", g.Chat.Count == mark + 1 && g.Last == "[WP] Step 2 of 2: run 32 m to Bea." && e.Notes.Learned.Count == 1, Since(g, mark));
        e.Command("status");
        Check("status counts it", g.Said("15 portals in play (1 seen on this server, 0 skipped)"), g.Last);
        e.Command("clear");

        // ---- a portal of the table that lands somewhere else on this server: what was seen wins
        AcPos tnWest = West.Offset(0, 50, 0), elsewhere = Inside(0x0007, 100, -100, 0);
        mark = g.Chat.Count;
        t0 = Walk(e, g, t0, tnWest, Isle.Offset(-40, 0, 0));
        Check("lands elsewhere: said", g.Chat.Count == mark + 1 && g.Last == "[WP] Portal to Town Network lands at " + Isle.Offset(-40, 0, 0).MapText + " on this server, not where I had it. Noted: routes go by what I saw.", Since(g, mark));
        Check("lands elsewhere: kept", e.Notes.Learned.Count == 2 && At(e.Notes.Learned[1].To, Isle.Offset(-40, 0, 0)) && e.Notes.Learned[1].Learned);
        Check("the table says it allows recall: Portal Recall goes where it went", Noted(e, "2645", Isle.Offset(-40, 0, 0)));
        // with Portal Recall in your book that is now the quickest way to Ida: one cast
        g.Me = West;
        e.Command("Ida");
        t0 = Run(e, t0 + 16, 300);
        Check("Portal Recall, noted from a portal trip, is used", d.Last.Title == "Portal Recall" && g.Said("[WP] 1. Portal Recall: cast it. It lands at " + Isle.Offset(-40, 0, 0).MapText + "."), d.Last.Title);
        e.Command("clear");
        e.Command("recall portal forget");                                     // (or casting Portal Recall would be the way)
        g.Me = West;
        e.Command("Ida");
        t0 = Run(e, t0 + 16, 300);
        Check("the way to Ida goes by what was seen", d.Last.Title == "Portal to Town Network" && g.Said("[WP] 2. Run 190 m to Ida."), Since(g, mark));
        // and what the table said about that portal no longer counts: from Westham it is not the way into the Town
        // Network any more. To Bea it is still the first step, but by way of the island: four steps, not three.
        e.Command("portals forget 1");                                          // (the Hub Gate, to see what's left)
        e.Command("Bea");
        t0 = Run(e, t0 + 16, 300);
        Check("the table's landing for it is out of play", d.Last.Title == "Portal to Town Network" && d.Last.Text == "50 m  (1 of 4)"
            && g.Said("[WP] 2. Run 64 m to Portal to Town Network at " + Isle.Offset(0, 50, 0).MapText + "."), d.Last.Title + " / " + d.Last.Text);
        e.Notes.Learn("Hub Gate", gate, gateLands);
        e.NotesChanged();
        e.Command("clear");
        // it changes again (or the first sighting was a fluke): the note follows
        mark = g.Chat.Count;
        t0 = Walk(e, g, t0, tnWest, elsewhere);
        Check("seen landing somewhere new: the note is replaced, not doubled", e.Notes.Learned.Count == 2 && At(e.Notes.Learned[0].To, elsewhere) && g.Chat.Count == mark + 1, Since(g, mark));
        // and when it lands where the table says after all, that is just a trip
        mark = g.Chat.Count;
        t0 = Walk(e, g, t0, HubToEast, East.Offset(10, 0, 0));
        Check("a table portal landing where the table says: nothing to learn", e.Notes.Learned.Count == 2 && g.Chat.Count == mark, Since(g, mark));

        // ---- /wp portals
        mark = g.Chat.Count;
        e.Command("portals");
        Check("/wp portals lists them", g.Chat[mark] == "[WP] 1. Portal to Town Network at " + tnWest.MapText + ", lands in the Town Network."
            && g.Chat[mark + 1] == "[WP] 2. Hub Gate at " + gate.MapText + ", lands at " + gateLands.MapText + "."
            && g.Chat[mark + 2] == "[WP] /wp portals forget <number> drops one, /wp portals forget all drops them all." && g.Chat.Count == mark + 3, Since(g, mark));
        e.Command("portals forget 1");
        Check("/wp portals forget 1", g.Last == "[WP] Forgot 1 portal." && e.Notes.Learned.Count == 1 && !File.ReadAllText(file).Contains("Portal to Town Network"), g.Last);
        e.Command("portals forget 7");
        Check("/wp portals forget with a wrong number", g.Last == "[WP] Which one? /wp portals lists them by number." && e.Notes.Learned.Count == 1);

        // ---- a second character on the same server reads the same file
        FakeGame g2; FakeDrawer d2;
        Engine other = RouteEngine(t, out g2, out d2);
        other.Notes.Load(file);
        other.NotesChanged();
        g2.Me = West;
        other.Command("Bea");
        Run(other, 1000, 300);
        Check("the other character has the learned portal", d2.Last.Title == "Hub Gate", d2.Last.Title);
        e.Command("portals forget all");
        Check("/wp portals forget all", g.Last == "[WP] Forgot 1 portal." && e.Notes.Learned.Count == 0);
        e.Command("portals");
        Check("/wp portals with none", g.Last == "[WP] No portals seen on this server yet that my table doesn't have. Walk through one and I'll note it.", g.Last);
        e.Command("portals of the damned");
        Check("/wp portals <words> is still a name to look up", g.Last.StartsWith("[WP] Nothing called \"portals of the damned\"."), g.Last);

        // ---- what must not be learned
        // a summoned portal is gone in a minute; but it is a copy of a real one, so Portal Recall follows it
        e.Settings.Recalls.Remove("2645");
        AcPos summoned = West.Offset(80, 80, 0);
        g.Portals.Add(new KeyValuePair<string, AcPos>("Gateway", summoned));
        mark = g.Chat.Count;
        t0 = Walk(e, g, t0, summoned, Isle);
        Check("a Gateway isn't learned, Portal Recall follows it", e.Notes.Learned.Count == 0 && g.Chat.Count == mark && Noted(e, "2645", Isle), Since(g, mark));
        // landing on your own lifestone next to a portal: that was a death nobody announced
        e.Settings.Recalls["ls"] = East.Offset(20, 20, 0);
        g.Portals.Add(new KeyValuePair<string, AcPos>("Arena Door", West.Offset(-80, 80, 0)));
        t0 = Walk(e, g, t0, West.Offset(-80, 80, 0), East.Offset(22, 21, 0));
        Check("a landing on your lifestone isn't a portal's doing", e.Notes.Learned.Count == 0 && g.Chat.Count == mark, Since(g, mark));
        // a recall while standing in a portal's reach: the recall's trip
        g.Me = West.Offset(-80, 79, 0);
        t0 = Run(e, t0 + 16, 200);
        e.ChatLine("YourCharacter is recalling to the lifestone.");
        t0 = Jump(e, g, t0, East.Offset(20, 20, 0));
        Check("a recall next to a portal isn't that portal's doing", e.Notes.Learned.Count == 0);
        // a trip with no portal anywhere near and nothing said: nobody's doing
        g.Me = Land(0x18, 0x18, 96, 96);
        t0 = Run(e, t0 + 16, 200);
        t0 = Jump(e, g, t0, Isle);
        Check("a trip out of nowhere teaches nothing", e.Notes.Learned.Count == 0 && Noted(e, "2645", Isle) && g.Chat.Count == mark, Since(g, mark));
        // coming out where you went in (logging in does that) is no trip
        g.Me = West.Offset(-80, 80, 0);
        t0 = Run(e, t0 + 16, 200);
        t0 = Jump(e, g, t0, West.Offset(-78, 80, 0));
        Check("coming out where you went in teaches nothing", e.Notes.Learned.Count == 0 && g.Chat.Count == mark);

        // ---- the game doesn't show the portal (the look fails), but the table has one there and you came out where it leads
        e = RouteEngine(t, out g, out d);
        g.Spellbook.Add(Engine.SpellPortalRecall);
        g.PortalLookThrows = true;
        t0 = Walk(e, g, 1000, West.Offset(0, 50, 0), HubDrop);
        Check("the look for portals fails: the table still says which one it was", Noted(e, "2645", HubDrop) && g.PortalLooks > 0 && g.Chat.Count == 0, Since(g, 0));
        t0 = Walk(e, g, t0, HubToEast, Isle);                                    // ...but not when you come out somewhere else
        Check("and with nothing to go on, nothing is made up", e.Notes.Learned.Count == 0 && Noted(e, "2645", HubDrop));

        // ---- the notes file: broken lines are skipped, a file that can't be written is said once per change
        string odd = Path.Combine(tmpDir, "odd_travel.txt");
        File.WriteAllText(odd, "# header\nP\tGood One\t20300001\t10\t20\t0\t41300001\t30\t40\t0\nP\tNo landing\t20300001\t10\t20\t0\nX\tGone\t20300001\t50\t60\t0\n"
            + "P\t\t20300001\t1\t2\t3\t41300001\t3\t4\t5\nX\tBad\tnothex\t1\t2\t3\nrubbish\n\nP\tBad number\t20300001\tx\t20\t0\t41300001\t30\t40\t0\n");
        TravelNotes notes = new TravelNotes();
        notes.Load(odd);
        Check("notes file: good rows kept, bad ones skipped", notes.Learned.Count == 1 && notes.Learned[0].Name == "Good One" && notes.Learned[0].Learned && notes.Closed.Count == 1 && notes.Closed[0].Name == "Gone",
            notes.Learned.Count + " learned, " + notes.Closed.Count + " closed");
        Check("notes: closed by spot", notes.IsClosed(Land(0x20, 0x30, 51, 61)) && !notes.IsClosed(Land(0x20, 0x30, 60, 61)));
        notes.Save();
        TravelNotes again = new TravelNotes();
        again.Load(odd);
        Check("notes file: save and load give the same", again.Learned.Count == 1 && again.Closed.Count == 1 && At(again.Learned[0].To, Land(0x41, 0x30, 30, 40)));
        again.Load(Path.Combine(tmpDir, "no_such_travel.txt"));
        Check("notes: no file, no notes", again.Learned.Count == 0 && again.Closed.Count == 0);
        again.Load(null);
        again.Save();
        Check("notes: no path, nothing happens", again.Path == null);
        // (dungeon cells do run past their landblock's 192 m: the Town Network sits at y -30 to -180)
        Check("same spot: dungeon landblocks share no coordinates", !TravelNotes.SameSpot(Inside(0x0101, 5, 200, 0), Inside(0x0102, 5, 8, 0), 3)
            && TravelNotes.SameSpot(Inside(0x0101, 5, 5, 0), Inside(0x0101, 6, 5, 0), 3) && !TravelNotes.SameSpot(Land(0x20, 0x30, 5, 5), new AcPos(0x20300100, 5, 5, 0), 3));
        again.Close("Twice", Land(0x20, 0x30, 5, 5));
        again.Close("Twice", Land(0x20, 0x30, 6, 5));
        Check("closing a portal twice notes it once", again.Closed.Count == 1);
        again.Closed.Clear();
        e = RouteEngine(t, out g, out d);
        string blocked = Path.Combine(tmpDir, "blocked");
        File.WriteAllText(blocked, "a file where a folder should be");
        e.Notes.Load(Path.Combine(blocked, "x_travel.txt"));
        e.NotesChanged();
        g.Portals.Add(new KeyValuePair<string, AcPos>("Hub Gate", gate));
        t0 = Walk(e, g, 1000, gate, gateLands);
        Check("notes can't be written: said, and the portal is still learned for now", g.Chat.Count == 2 && g.Chat[0].StartsWith("[WP] Couldn't write the travel notes file: ")
            && g.Chat[1].StartsWith("[WP] Learned a portal: Hub Gate") && e.Notes.Learned.Count == 1, Since(g, 0));
    }

    // ============================================================================================
    static void RouteSessionTests()
    {
        section = "route session";
        PlaceTable t = MiniWorld(null);
        FakeGame g; FakeDrawer d;

        // ---- settings: the switch and the recalls go to the file and come back
        Settings s = new Settings();
        Check("routes are on by default, no recalls", s.Routes && s.Recalls.Count == 0);
        s.Routes = false;
        s.Recalls["ls"] = new AcPos(0xA9B40019, 84, 7.125, 94);
        s.Recalls["48"] = Inside(0x0007, 70, -80, 0);
        string[] lines = s.ToLines();
        Check("settings lines", Array.IndexOf(lines, "Routes=false") >= 0 && Array.IndexOf(lines, "Recall.ls=A9B40019 84 7.13 94") >= 0
            && Array.IndexOf(lines, "Recall.48=00070100 70 -80 0") >= 0, string.Join(" | ", lines));
        Settings back = new Settings();
        back.FromLines(lines);
        Check("settings come back", !back.Routes && back.Recalls.Count == 2 && At(back.Recalls["48"], Inside(0x0007, 70, -80, 0)) && back.Recalls["ls"].Cell == 0xA9B40019);
        back.FromLines(new string[] { "Recall.=A9B40019 1 2 3", "Recall.hr=nothex 1 2 3", "Recall.mp=A9B40019 1 2", "Recall.ah=A9B40019 1 2 x", "Recall.hom=00000000 1 2 3",
                                      "Recall.x=A9B40019 NaN 2 3", "Routes=maybe" });
        Check("bad recall lines are skipped", back.Recalls.Count == 2 && !back.Routes, back.Recalls.Count.ToString());
        string file = Path.Combine(tmpDir, "route_settings.ini");
        s.Save(file);
        back = new Settings();
        back.Recalls["hr"] = Isle;
        back.Load(file);
        Check("loading replaces what was there", back.Recalls.Count == 2 && !back.Recalls.ContainsKey("hr") && !back.Routes);
        back.Reset();
        Check("reset clears the recalls", back.Recalls.Count == 0 && back.Routes);

        // ---- logging in with a far target still marked: one line about the way, not the list
        Engine e = RouteEngine(t, out g, out d);
        g.Me = West;
        e.Command("Bea");
        int t0 = Run(e, 1000, 300);
        string kept = e.Settings.LastTarget;
        e = RouteEngine(t, out g, out d);
        e.Settings.LastTarget = kept;
        g.Me = West;
        e.RestoreTarget();
        Check("restore is quiet", g.Chat.Count == 0);
        t0 = Run(e, 1000, 300);
        Check("after login: one line about the way", g.Chat.Count == 1 && g.Last == "[WP] Bea is still marked. The fast way there has 3 steps, under a minute: /wp route lists them.", Since(g, 0));
        Check("after login: the marker is on the first step", d.Last.Title == "Portal to Town Network" && d.Last.Text == "50 m  (1 of 3)");
        e.Command("route");
        Check("after login: /wp route lists it", g.Chat.Count == 6 && g.Chat[1] == "[WP] The way to Bea, from step 1 of 3:" && g.Chat[5].StartsWith("[WP] Not counted yet"), Since(g, 1));
        // marking something afterwards talks as usual
        g.Me = East;
        e.Command("Willa");
        t0 = Run(e, t0 + 16, 300);
        Check("a new mark says its whole way", g.Said("[WP] Fastest way to Willa: "), g.Last);

        // ---- logging off and on again: nothing of the trip or the skips carries over
        g.Me = East.Offset(20, 20, 0);
        e.Command("recall ls here");
        e.Command("Bea");
        g.Me = West;
        t0 = Run(e, t0 + 16, 300);
        Check("before the relog: the recall is the way", d.Last.Title == "Lifestone recall", d.Last.Title);
        e.Command("route skip");                                                // leaves /ls out
        t0 = Run(e, t0 + 16, 300);
        Check("skipped: the portals instead", d.Last.Title == "Portal to Town Network", d.Last.Title);
        e.ChatLine("YourCharacter is recalling to the lifestone.");                    // something in the air
        e.Settings.LastTarget = kept;
        e.RestoreTarget();                                                      // (a login: the plugin calls this once the settings are loaded)
        t0 = Run(e, t0 + 16, 300);
        Check("after a relog the skipped recall is back", d.Last.Title == "Lifestone recall", d.Last.Title);
        t0 = Jump(e, g, t0, Isle);
        Check("and the recall line from before the relog is forgotten", Noted(e, "ls", East.Offset(20, 20, 0)));
        // logging off forgets what was in the air too
        g.Me = West;
        t0 = Run(e, t0 + 16, 300);
        e.ChatLine("YourCharacter is recalling to the lifestone.");
        e.Logoff();
        e.Settings.LastTarget = "";
        e.RestoreTarget();
        t0 = Run(e, t0 + 16, 300);
        t0 = Jump(e, g, t0, Isle);
        Check("a logoff forgets the recall line as well", Noted(e, "ls", East.Offset(20, 20, 0)));

        // ---- in portal space nothing is drawn or worked out; the portal look happens once per trip
        e = RouteEngine(t, out g, out d);
        g.Me = West;
        e.Command("Bea");
        t0 = Run(e, 1000, 300);
        g.Me = West.Offset(0, 49.5, 0);
        t0 = Run(e, t0 + 16, 200);
        int looks = g.PortalLooks, frames = d.Frames.Count;
        e.PortalEnter();
        t0 = Run(e, t0 + 16, 3000);
        Check("in portal space: one look for the portal, nothing drawn", g.PortalLooks == looks + 1 && d.Frames.Count == frames);
        g.Me = HubDrop;
        e.PortalExit();
        e.Tick(t0 + 16);
        Check("out of it: a moment to see where you landed, nothing drawn yet", d.Frames.Count == frames);
        t0 = Run(e, t0 + 32, 400);
        Check("then the marker is on the next step", d.Last.Title == "Portal to Eastwick" && d.Frames.Count > frames, d.Last.Title);

        // ---- the table is swapped (a reload): the route starts over on the new one
        e = RouteEngine(t, out g, out d);
        g.Me = West;
        e.Command("Bea");
        t0 = Run(e, 1000, 300);
        e.SetTable(MiniWorld(null, "Portal to Eastwick"));
        int mark = g.Chat.Count;
        t0 = Run(e, t0 + 16, 300);
        Check("a new table: a new way", g.Chat[mark].StartsWith("[WP] Fastest way to Bea: about 3 min") && d.Last.Title == "Cave Mouth", Since(g, mark));
        e.SetTable(null);
        t0 = Run(e, t0 + 16, 300);
        Check("no table: no route, the plain marker", d.Last.Title == "Bea");

        // ---- how a time is said
        Check("times: under a minute, minutes, hours", Engine.Minutes(49) == "under a minute" && Engine.Minutes(50) == "about 1 min" && Engine.Minutes(100) == "about 2 min"
            && Engine.Minutes(7100) == "about 118 min" && Engine.Minutes(7200) == "about 2 hours" && Engine.Minutes(10000) == "about 3 hours",
            Engine.Minutes(49) + " | " + Engine.Minutes(50) + " | " + Engine.Minutes(100) + " | " + Engine.Minutes(7100) + " | " + Engine.Minutes(7200) + " | " + Engine.Minutes(10000));

        // ---- help mentions the routes
        e.Command("help");
        Check("help", g.Said("[WP] Far targets get the fast way, step by step: /wp route shows it again. /wp route on|off|skip|unskip | /wp recalls | /wp portals"));
    }

    // ============================================================================================
    /// <summary>
    /// A trip through portal space says where a recall lands or where a portal leads only when it is clear what
    /// sent you. These are the cases where it isn't: nothing wrong may be learned from them.
    /// </summary>
    static void LearningSafetyTests()
    {
        section = "safe learning";
        PlaceTable t = MiniWorld(null);
        FakeGame g; FakeDrawer d;
        Engine e = RouteEngine(t, out g, out d);
        AcPos westPortal = West.Offset(0, 50, 0);                               // Westham's Portal to Town Network
        AcPos field = West.Offset(200, 200, 0);                                 // nothing anywhere near
        int t0;

        // ---- "You have been teleported too recently!" is a portal turning you away. It calls no recall off.
        g.Me = field;
        t0 = Run(e, 1000, 200);
        e.ChatLine("YourCharacter is recalling to the lifestone.");
        e.ChatLine("You have been teleported too recently!\n");
        e.ChatLine("You have solved this quest too recently!");
        e.ChatLine("You are not powerful enough to interact with that portal!");
        t0 = Run(e, t0 + 16, 3000);
        t0 = Jump(e, g, t0, Isle);
        Check("teleported too recently: /ls still counts", Noted(e, "ls", Isle) && g.Last == "[WP] Noted: Lifestone recall lands at " + Isle.MapText + ".", Since(g, 0));
        g.Me = field;
        t0 = Run(e, t0 + 16, 200);
        e.SpellCast(Engine.SpellPortalRecall1, 0);
        e.ChatLine("You have been teleported too recently!");
        t0 = Run(e, t0 + 16, 3000);
        t0 = Jump(e, g, t0, Islet);
        Check("teleported too recently: a recall spell still counts", Noted(e, "48", Islet), Since(g, 0));

        // ---- the game's own words for a recall that came to nothing: each one calls it off. You cast 5 m from a
        //      portal, it fails, and you walk on through the portal: that trip is the portal's.
        string[] refusals = {
            "Your spell fizzled.", "You fail to recall to the portal!", "You fail to recall to the lifestone!", "You fail to teleport!",
            "You must have linked with a portal in order to recall to it!", "You must have linked with a lifestone in order to recall to it!",
            "You cannot recall to that portal!", "You don't have enough Mana to cast this spell.", "You don't have all the components for this spell.",
            "You are unprepared to cast a spell", "You have moved too far!", "You're too busy!", "Your movement disrupted spell casting!",
            "You have been involved in a player killer battle too recently to do that!" };
        foreach (string line in refusals)
        {
            e = RouteEngine(t, out g, out d);
            g.Me = westPortal.Offset(5, 0, 0);
            t0 = Run(e, 1000, 200);
            e.SpellCast(Engine.SpellPortalRecall2, 0);
            e.ChatLine(line + "\n");
            t0 = Walk(e, g, t0, westPortal, HubDrop);
            Check("refused (" + line + "): the trip is the portal's", !e.Settings.Recalls.ContainsKey("2647") && Noted(e, "2645", HubDrop)
                && e.Notes.Learned.Count == 0 && g.Chat.Count == 0, Since(g, 0));
        }
        // without such a line the cast counts, 5 m and a few seconds on
        e = RouteEngine(t, out g, out d);
        g.Me = westPortal.Offset(5, 0, 0);
        t0 = Run(e, 1000, 200);
        e.SpellCast(Engine.SpellPortalRecall2, 0);
        e.ChatLine("You have been teleported too recently!");
        t0 = Walk(e, g, t0, westPortal, HubDrop);
        Check("(nothing said against it: the cast counts)", Noted(e, "2647", HubDrop) && !e.Settings.Recalls.ContainsKey("2645"), Since(g, 0));
        // what you say yourself is no word from the game
        e = RouteEngine(t, out g, out d);
        g.Me = westPortal.Offset(5, 0, 0);
        t0 = Run(e, 1000, 200);
        e.SpellCast(Engine.SpellPortalRecall2, 0);
        e.ChatLine("You say, \"I cannot recall a thing, my spell fizzled\"");
        e.ChatLine("You tell AnotherPlayer, \"don't have the mana\"");
        t0 = Run(e, t0 + 16, 2500);
        t0 = Jump(e, g, t0, Isle);
        Check("your own words call nothing off", Noted(e, "2647", Isle), Since(g, 0));
        // nor does a line about somebody or something else, quotes or no quotes
        g.Me = westPortal.Offset(5, 0, 0);
        t0 = Run(e, t0 + 16, 200);
        e.SpellCast(Engine.SpellPortalRecall1, 0);
        e.ChatLine("AnotherPlayer cannot recall where the keys are");
        e.ChatLine("The portal's magic fizzles around you.");
        e.ChatLine("AnotherPlayer says, \"You fail to impress me\"");
        t0 = Run(e, t0 + 16, 2500);
        t0 = Jump(e, g, t0, Islet);
        Check("lines about others call nothing off", Noted(e, "48", Islet), Since(g, 0));
        // a tie that fails doesn't take later
        e = RouteEngine(t, out g, out d);
        g.ObjectPos[0x7101] = westPortal; g.ObjectName[0x7101] = "Portal to Town Network";
        g.Me = westPortal.Offset(3, 0, 0);
        t0 = Run(e, 1000, 200);
        foreach (string line in new string[] { "You fail to link with the portal!", "You cannot link to that portal!", "You fail to link with the lifestone!" })
        {
            e.SpellCast(Engine.SpellPortalTie1, 0x7101);
            e.ChatLine(line);
            e.ChatLine(TiedPortal);
            Check("a refused tie (" + line + ") doesn't take", e.Settings.Recalls.Count == 0 && g.Chat.Count == 0, Since(g, 0));
        }

        // ---- a recall takes you from where you called it
        e = RouteEngine(t, out g, out d);
        g.Me = westPortal.Offset(40, 0, 0);
        t0 = Run(e, 1000, 200);
        e.ChatLine("YourCharacter is recalling to the lifestone.");                    // ...and then you run 40 m and through the portal
        t0 = Walk(e, g, t0, westPortal, HubDrop);
        Check("called 40 m back: the trip is the portal's", !e.Settings.Recalls.ContainsKey("ls") && Noted(e, "2645", HubDrop) && g.Chat.Count == 0, Since(g, 0));
        g.Me = field;
        t0 = Run(e, t0 + 16, 200);
        e.ChatLine("YourCharacter is recalling to the lifestone.");
        g.Me = field.Offset(7, 0, 0);                                           // a few steps while it winds up: the server allows 8 m
        t0 = Run(e, t0 + 16, 200);
        t0 = Jump(e, g, t0, Isle);
        Check("7 m from where it was called: still the recall", Noted(e, "ls", Isle), Since(g, 0));
        g.Me = field;
        t0 = Run(e, t0 + 16, 200);
        e.ChatLine("YourCharacter is recalling home.");
        g.Me = field.Offset(13, 0, 0);
        t0 = Run(e, t0 + 16, 200);
        t0 = Jump(e, g, t0, Islet);
        Check("13 m from where it was called: not the recall", !e.Settings.Recalls.ContainsKey("hr") && e.Notes.Learned.Count == 0, Since(g, 0));
        // dying is another matter: where you fell and where you were when it was called are the same thing
        e = RouteEngine(t, out g, out d);
        g.Me = field;
        t0 = Run(e, 1000, 200);
        e.ChatLine("YourCharacter is recalling home.");
        g.Me = field.Offset(30, 0, 0);
        t0 = Run(e, t0 + 16, 200);
        e.Died();
        t0 = Jump(e, g, t0, Isle);
        Check("a death after a recall was called and walked away from: /ls from the death", Noted(e, "ls", Isle) && !e.Settings.Recalls.ContainsKey("hr"), Since(g, 0));

        // ---- a recall spell sends you off within seconds of the cast
        e = RouteEngine(t, out g, out d);
        g.Me = westPortal.Offset(5, 0, 0);
        t0 = Run(e, 1000, 200);
        e.SpellCast(Engine.SpellPortalRecall1, 0);
        t0 = Run(e, t0 + 16, 13000);                                            // 13 s and you're still here
        t0 = Walk(e, g, t0, westPortal, HubDrop);
        Check("a cast 13 s old is over: the trip is the portal's", !e.Settings.Recalls.ContainsKey("48") && Noted(e, "2645", HubDrop), Since(g, 0));
        g.Me = field;
        t0 = Run(e, t0 + 16, 200);
        e.SpellCast(Engine.SpellPortalRecall1, 0);
        t0 = Run(e, t0 + 16, 10500);
        t0 = Jump(e, g, t0, Islet);
        Check("11 s after the cast: still the recall", Noted(e, "48", Islet), Since(g, 0));

        // ---- taken while standing still: no portal you walked into (a gem, a summons, a recall nobody announced)
        e = RouteEngine(t, out g, out d);
        g.Me = westPortal.Offset(1, 0, 0);
        t0 = Run(e, 1000, 2500);
        t0 = Jump(e, g, t0, Islet);
        Check("standing at a portal for 2.5 s, taken elsewhere: nothing learned, nothing said", e.Notes.Learned.Count == 0 && e.Settings.Recalls.Count == 0 && g.Chat.Count == 0, Since(g, 0));
        // shuffling a hand's breadth isn't moving
        g.Me = westPortal.Offset(1, 0, 0);
        t0 = Run(e, t0 + 16, 1500);
        g.Me = westPortal.Offset(1.2, 0, 0);
        t0 = Run(e, t0 + 16, 400);
        t0 = Jump(e, g, t0, Islet);
        Check("20 cm, and taken four tenths later: still standing", e.Notes.Learned.Count == 0 && g.Chat.Count == 0, Since(g, 0));
        // a second and a half is a standstill already (a gem takes about that long)...
        g.Me = westPortal.Offset(1.5, 0, 0);
        t0 = Run(e, t0 + 16, 1500);
        t0 = Jump(e, g, t0, Islet);
        Check("1.5 s at the portal, taken elsewhere: still nothing learned", e.Notes.Learned.Count == 0 && g.Chat.Count == 0, Since(g, 0));
        // ...and six tenths isn't: you were on your way in, and the game was slow to answer
        g.Me = westPortal.Offset(1, 0, 0);
        t0 = Run(e, t0 + 16, 600);
        t0 = Jump(e, g, t0, Islet);
        Check("0.6 s at the portal, then through: that is the portal, and it leads somewhere new here", e.Notes.Learned.Count == 1 && At(e.Notes.Learned[0].To, Islet)
            && g.Chat.Count == 1 && g.Last.StartsWith("[WP] Portal to Town Network lands at "), Since(g, 0));
        // one step is moving: three seconds beside the portal, a step of 60 cm into it, and off you go
        e = RouteEngine(t, out g, out d);
        g.Me = westPortal.Offset(1, 0, 0);
        t0 = Run(e, 1000, 3000);
        g.Me = westPortal.Offset(0.4, 0, 0);
        t0 = Run(e, t0 + 16, 300);
        t0 = Jump(e, g, t0, Islet);
        Check("a step of 60 cm is walking in", e.Notes.Learned.Count == 1 && g.Chat.Count == 1, Since(g, 0));
        // from an open field to where some faraway portal leads: not that portal's trip, standing or walking
        e = RouteEngine(t, out g, out d);
        e.Notes.Learn("Far Gate", East.Offset(-80, 0, 0), Isle);
        e.NotesChanged();
        t0 = Walk(e, g, 1000, westPortal, HubDrop);                             // Portal Recall now leads into the hub
        g.Me = field;
        t0 = Run(e, t0 + 16, 3000);
        t0 = Jump(e, g, t0, West.Offset(10, 0, 0));                             // where the hub's Portal to Westham leads
        Check("stood in a field and came out where a faraway portal leads: not its trip", Noted(e, "2645", HubDrop) && g.Chat.Count == 0, Since(g, 0));
        g.Me = field.Offset(5, 0, 0);
        t0 = Run(e, t0 + 16, 300);
        t0 = Jump(e, g, t0, Isle);                                              // where the learned Far Gate leads
        Check("walked in a field and came out where a faraway learned portal leads: not its trip", Noted(e, "2645", HubDrop) && e.Notes.Learned.Count == 1
            && g.Chat.Count == 0, Since(g, 0));
        // a portal the game shows but nobody has on record: learned on the move, not from a standstill
        e = RouteEngine(t, out g, out d);
        AcPos gate = West.Offset(-60, 0, 0);
        g.Portals.Add(new KeyValuePair<string, AcPos>("Hub Gate", gate));
        g.Me = gate.Offset(1, 0, 0);
        t0 = Run(e, 1000, 2500);
        t0 = Jump(e, g, t0, Islet);
        Check("standing beside an unknown portal, taken elsewhere: not learned", e.Notes.Learned.Count == 0 && g.Chat.Count == 0, Since(g, 0));
        t0 = Walk(e, g, t0, gate, Islet);
        Check("walking into it: learned", e.Notes.Learned.Count == 1 && g.Last.StartsWith("[WP] Learned a portal: Hub Gate "), Since(g, 0));
        // standing still and coming out exactly where the portal beside you leads: that one is believed
        e = RouteEngine(t, out g, out d);
        g.Me = westPortal.Offset(1, 0, 0);
        t0 = Run(e, 1000, 4000);
        t0 = Jump(e, g, t0, HubDrop.Offset(2, 0, 0));
        Check("standing at a portal and coming out where it leads: its trip", Noted(e, "2645", HubDrop.Offset(2, 0, 0)) && e.Notes.Learned.Count == 0 && g.Chat.Count == 0, Since(g, 0));

        // ---- coming out where a recall you type lands is that recall (or a death), said or not, moving or not
        e = RouteEngine(t, out g, out d);
        g.Me = Isle;
        e.Command("recall ls here");
        g.Me = Islet;
        e.Command("recall house here");
        g.Chat.Clear();
        t0 = Walk(e, g, 1000, westPortal, Isle.Offset(4, 0, 0));
        Check("out on your lifestone: not the portal's doing", e.Notes.Learned.Count == 0 && g.Chat.Count == 0 && !e.Settings.Recalls.ContainsKey("2645"), Since(g, 0));
        t0 = Walk(e, g, t0, westPortal, Islet.Offset(0, 4, 0));
        Check("out at your house: not the portal's doing", e.Notes.Learned.Count == 0 && g.Chat.Count == 0, Since(g, 0));
        t0 = Walk(e, g, t0, westPortal, Isle.Offset(40, 0, 0));
        Check("40 m from your lifestone is somewhere else: the portal's doing", e.Notes.Learned.Count == 1 && g.Chat.Count == 1, Since(g, 0));
        // a spell's landing is no such sign: a portal may well lead to where you are tied
        e = RouteEngine(t, out g, out d);
        g.Portals.Add(new KeyValuePair<string, AcPos>("Hub Gate", gate));
        g.Me = Islet;
        e.Command("recall primary here");
        g.Chat.Clear();
        t0 = Walk(e, g, 1000, gate, Islet.Offset(3, 0, 0));
        Check("a portal that leads where your tie does is still a portal", e.Notes.Learned.Count == 1 && g.Last.StartsWith("[WP] Learned a portal: Hub Gate "), Since(g, 0));

        // ---- portals close together: the one that leads where you came out is the one you took
        e = RouteEngine(t, out g, out d);
        e.Notes.Load(Path.Combine(tmpDir, "Dense_travel.txt"));
        e.NotesChanged();
        AcPos caveMouth = West.Offset(0, -5, 0), novices = West.Offset(-5, -5, 0);
        AcPos between = West.Offset(-2, -5, 0);                                 // 2 m from the Cave Mouth, 3 m from the Novices' Gate
        g.Me = between.Offset(0, -3, 0);
        t0 = Run(e, 1000, 200);
        g.Me = between;
        t0 = Run(e, t0 + 16, 200);
        t0 = Jump(e, g, t0, Bea.Offset(0, -1, 0));                              // where the Novices' Gate leads
        Check("the nearest portal doesn't lead there, its neighbor does: nothing to learn", e.Notes.Learned.Count == 0 && g.Chat.Count == 0
            && Noted(e, "2645", Bea.Offset(0, -1, 0)), Since(g, 0));
        // the game shows a portal a step and a half from where the table has it, and you come in from the far side:
        // 5.6 m from what the game shows, 7.5 m from the table's spot. Same portal, same landing: nothing to learn.
        {
            FakeGame g2; FakeDrawer d2;
            Engine e2 = RouteEngine(t, out g2, out d2);
            g2.Portals.Add(new KeyValuePair<string, AcPos>("Portal to Town Network", westPortal.Offset(1.9, 0, 0)));
            g2.Me = westPortal.Offset(9, 0, 0);
            int t2 = Run(e2, 1000, 200);
            g2.Me = westPortal.Offset(7.5, 0, 0);
            t2 = Run(e2, t2 + 16, 200);
            t2 = Jump(e2, g2, t2, HubDrop);
            Check("shown a step from where the table has it: the same portal", e2.Notes.Learned.Count == 0 && g2.Chat.Count == 0 && Noted(e2, "2645", HubDrop), Since(g2, 0));
        }
        // neither leads there: the nearest one is the one, and it is noted as leading somewhere new
        g.Me = between.Offset(0, -3, 0);
        t0 = Run(e, t0 + 16, 200);
        g.Me = between;
        t0 = Run(e, t0 + 16, 200);
        t0 = Jump(e, g, t0, Islet);
        Check("no portal in reach leads there: the nearest is noted", e.Notes.Learned.Count == 1 && At(e.Notes.Learned[0].From, caveMouth) && At(e.Notes.Learned[0].To, Islet)
            && g.Last.StartsWith("[WP] Cave Mouth lands at "), Since(g, 0));
        // a summoned portal beside it says nothing about the Cave Mouth, even when it leads into the cave: the note stays
        AcPos gateway = West.Offset(2.5, -5, 0);
        g.Portals.Add(new KeyValuePair<string, AcPos>("Gateway", gateway));
        g.Chat.Clear();
        t0 = Walk(e, g, t0, gateway, Inside(0x0101, 10, 10, 0));
        Check("a Gateway's trip mends no note", e.Notes.Learned.Count == 1 && g.Chat.Count == 0 && Noted(e, "2645", Inside(0x0101, 10, 10, 0)), Since(g, 0));
        // a note that turns out wrong mends itself. With something in the cave marked, the routes follow the notes:
        // no way in while the note says the Cave Mouth leads to the islet
        g.Me = West.Offset(100, 0, 0);
        g.Chat.Clear();
        e.Command("01010105 25 10 0 Cave spot");
        t0 = Run(e, t0 + 16, 700);
        Check("with the wrong note there is no way into the cave", g.Chat.Count > 0 && !Since(g, 0).Contains("Fastest way") && !Since(g, 0).Contains("Cave Mouth"), Since(g, 0));
        // ...then the Cave Mouth is seen leading into the cave after all
        g.Chat.Clear();
        t0 = Walk(e, g, t0, caveMouth, Inside(0x0101, 10, 10, 0));
        Check("seen leading where the table says: the note goes", e.Notes.Learned.Count == 0
            && g.Count("[WP] Cave Mouth leads where the table says after all. Dropped my note about it.") == 1 && !Since(g, 0).Contains("lands"), Since(g, 0));
        TravelNotes again = new TravelNotes();
        again.Load(Path.Combine(tmpDir, "Dense_travel.txt"));
        Check("and the file has it gone too", again.Learned.Count == 0);
        g.Chat.Clear();
        t0 = Jump(e, g, t0, West.Offset(100, 0, 0));                            // (outside again, never mind how)
        Check("the routes go by the table's portal again", g.Chat.Count > 1 && g.Chat[0].StartsWith("[WP] Fastest way to Cave spot: ")
            && g.Chat[1].StartsWith("[WP] 1. Run 100 m to Cave Mouth at "), Since(g, 0));
    }

    // ============================================================================================
    /// <summary>Routes switched off: the plugin keeps noting what it sees, and keeps quiet about it.</summary>
    static void RoutesOffTests()
    {
        section = "routes off";
        PlaceTable t = MiniWorld(null);
        FakeGame g; FakeDrawer d;
        Engine e = RouteEngine(t, out g, out d);
        e.Notes.Load(Path.Combine(tmpDir, "Quiet_travel.txt"));
        e.NotesChanged();
        AcPos eastStone = East.Offset(20, 20, 0);
        AcPos gate = West.Offset(-60, 0, 0), gateLands = Bea.Offset(30, 0, 0);
        g.Portals.Add(new KeyValuePair<string, AcPos>("Hub Gate", gate));
        g.Spellbook.Add(Engine.SpellPortalRecall1);
        const int HubPortalObject = 0x7101;
        g.ObjectPos[HubPortalObject] = West.Offset(0, 50, 0); g.ObjectName[HubPortalObject] = "Portal to Town Network";
        e.Command("route off");
        g.Chat.Clear();

        // attuning, /ls, a death, a tie, a portal the table doesn't have, one that lands elsewhere: all noted, nothing said
        g.Me = eastStone;
        int t0 = Run(e, 1000, 200);
        e.ChatLine(Attuned);
        Check("attuning: noted without a word", Noted(e, "ls", eastStone) && g.Chat.Count == 0, Since(g, 0));
        g.Me = West;
        t0 = Run(e, t0 + 16, 200);
        e.ChatLine("YourCharacter is recalling home.");
        t0 = Jump(e, g, t0, Isle);
        Check("/hr: noted without a word", Noted(e, "hr", Isle) && g.Chat.Count == 0, Since(g, 0));
        e.Settings.Recalls.Remove("ls");
        g.Me = West;
        t0 = Run(e, t0 + 16, 200);
        e.Died();
        t0 = Jump(e, g, t0, eastStone);
        Check("a death: noted without a word", Noted(e, "ls", eastStone) && g.Chat.Count == 0, Since(g, 0));
        g.Me = West;
        t0 = Run(e, t0 + 16, 200);
        e.SpellCast(Engine.SpellPortalTie1, 0);
        e.ChatLine(TiedPortal);
        Check("a tie nobody can place: no note, and no word", !e.Settings.Recalls.ContainsKey("48") && g.Chat.Count == 0, Since(g, 0));
        e.SpellCast(Engine.SpellPortalTie1, HubPortalObject);
        e.ChatLine(TiedPortal);
        Check("a tie to a portal on record: noted without a word", Noted(e, "48", HubDrop) && g.Chat.Count == 0, Since(g, 0));
        g.Me = East.Offset(40, 40, 0);
        t0 = Run(e, t0 + 16, 200);
        e.SpellCast(Engine.SpellLifestoneTie, 0x7999);
        e.ChatLine(TiedStone);
        Check("a lifestone tie: noted without a word", Noted(e, "1635", eastStone) && g.Chat.Count == 0, Since(g, 0));
        g.Me = Islet;
        t0 = Run(e, t0 + 16, 200);
        e.SpellCast(Engine.SpellLifestoneTie, 0x7999);
        e.ChatLine(TiedStone);
        Check("a lifestone tie nobody can place: dropped without a word", !e.Settings.Recalls.ContainsKey("1635") && g.Chat.Count == 0, Since(g, 0));
        g.Me = West;
        t0 = Run(e, t0 + 16, 200);
        t0 = Walk(e, g, t0, gate, gateLands);
        Check("a new portal: learned without a word", e.Notes.Learned.Count == 1 && e.Notes.Learned[0].Name == "Hub Gate" && g.Chat.Count == 0, Since(g, 0));
        t0 = Walk(e, g, t0, West.Offset(0, 50, 0), Islet);
        Check("a portal that lands elsewhere: learned without a word", e.Notes.Learned.Count == 2 && g.Chat.Count == 0, Since(g, 0));

        // what you ask for is still answered
        g.Me = West.Offset(5, 5, 0);
        e.Command("recall ls here");
        Check("/wp recall ... here still answers", g.Chat.Count == 1 && g.Last == "[WP] Noted: Lifestone recall lands at " + West.Offset(5, 5, 0).MapText + ".", Since(g, 0));
        e.Command("recalls");
        Check("/wp recalls lists what was noted meanwhile", g.Said("[WP] House recall (/hr) lands at " + Isle.MapText + "."), Since(g, 0));
        e.Command("portals");
        Check("/wp portals lists what was learned meanwhile", g.Said("Hub Gate"), Since(g, 0));

        // switched back on, the routes have it all
        e.Command("route on");
        g.Me = West;
        e.Command("Bea");
        g.Chat.Clear();
        t0 = Run(e, t0 + 16, 300);
        Check("back on: the way uses the portal learned meanwhile", g.Chat.Count > 1 && g.Chat[1] == "[WP] 1. Run 60 m to Hub Gate at " + gate.MapText + "." && d.Last.Title == "Hub Gate", Since(g, 0));
        // and with the routes on the same things are said again
        g.Chat.Clear();
        g.Me = Isle.Offset(50, 50, 0);
        t0 = Run(e, t0 + 16, 200);
        e.ChatLine(Attuned);
        Check("back on: attuning is said", g.Count("[WP] Noted: Lifestone recall lands at ") == 1, Since(g, 0));
    }

    // ============================================================================================
    /// <summary>A mistake in the route code must leave the plain marker working, say so once, and let itself be found.</summary>
    static void RouteFaultTests()
    {
        section = "route fault";
        PlaceTable t = MiniWorld(null);
        FakeGame g; FakeDrawer d;
        Engine e = RouteEngine(t, out g, out d);
        g.Me = West;
        t.Links.Add(null);                                                      // a hole in the table: the route code trips over it
        e.Command("Bea");
        int threw = 0, t0 = 1000;
        try { e.Tick(t0); } catch (NullReferenceException) { threw++; }
        Check("the error goes up, to be written down", threw == 1);
        Check("and is said", g.Chat.Count == 2 && g.Last.StartsWith("[WP] The route planner ran into an error and is off for now.") && g.Last.EndsWith("/wp route on tries again."), Since(g, 0));
        int mark = g.Chat.Count;
        for (int i = 0; i < 60; i++) { t0 += 16; try { e.Tick(t0); } catch (NullReferenceException) { threw++; } }
        Check("once: after that the route code is left alone", threw == 1 && g.Chat.Count == mark, threw + " " + Since(g, mark));
        MarkerFrame f = d.Last;
        Check("the marker points straight at the target", f != null && f.Visible && f.Title == "Bea" && !f.Text.Contains(" of "), f == null ? "" : f.Title + " / " + f.Text);
        Check("the window shows the plain distance", !e.DistanceLine.Contains(" of "), e.DistanceLine);
        e.Command("status");
        Check("status says what it was", g.Said("[WP] Routes: off after an error (NullReferenceException: ") && g.Said("errors.txt has the details."), Since(g, mark));
        Check("and still says the rest", g.Said("3D objects: fake."), Since(g, mark));
        e.Command("route");
        Check("/wp route says it too", g.Last.StartsWith("[WP] Routes are off after an error (NullReferenceException: ") && g.Last.EndsWith("/wp route on tries again."), g.Last);
        // a new waypoint tries again. The hole is still there: thrown again (so it is written down), not said again
        mark = g.Chat.Count;
        e.Command("Ida");
        threw = 0;
        for (int i = 0; i < 30; i++) { t0 += 16; try { e.Tick(t0); } catch (NullReferenceException) { threw++; } }
        Check("a new waypoint tries again", threw == 1, threw.ToString());
        Check("the long line is said once a login", !Since(g, mark).Contains("route planner") && d.Last.Title == "Ida", Since(g, mark));
        // a setting change tries again as well
        threw = 0;
        e.Command("size 110");
        for (int i = 0; i < 30; i++) { t0 += 16; try { e.Tick(t0); } catch (NullReferenceException) { threw++; } }
        Check("a setting change tries again", threw == 1, threw.ToString());
        // mended: /wp route on brings the routes back, from scratch
        t.Links.Remove(null);
        e.Command("Bea");
        mark = g.Chat.Count;
        t0 = Run(e, t0 + 16, 600);
        Check("mended: the route is back", g.Chat.Count > mark + 1 && g.Chat[mark].StartsWith("[WP] Fastest way to Bea: ")
            && d.Last.Title == "Portal to Town Network" && d.Last.Text == "50 m  (1 of 3)", Since(g, mark));
        e.Command("status");
        Check("and status counts portals again", g.Last.Length > 0 && g.Said("[WP] Routes: on. ") && !Since(g, g.Chat.Count - 8).Contains("off after an error"), Since(g, g.Chat.Count - 8));

        // an error in the middle of a route: the marker goes back to the target, and the route code is left alone
        e = RouteEngine(t, out g, out d);
        g.Me = West;
        e.Command("Bea");
        t0 = Run(e, 1000, 600);
        Check("(a route is being shown)", d.Last.Title == "Portal to Town Network" && e.DistanceLine.StartsWith("1 of 3: "), d.Last.Title);
        t.Spells.Add(null);                                                     // the spellbook is asked again every few seconds: now that trips
        threw = 0;
        for (int i = 0; i < 1000; i++) { t0 += 16; try { e.Tick(t0); } catch (NullReferenceException) { threw++; } }      // 16 seconds
        Check("an error in the middle of a route: thrown once in 16 seconds", threw == 1, threw.ToString());
        Check("the marker is back on the target", d.Last.Title == "Bea" && !d.Last.Text.Contains(" of ") && !e.DistanceLine.Contains(" of "), d.Last.Title + " / " + d.Last.Text);
        Check("and it was said", g.Count("The route planner ran into an error") == 1, Since(g, 0));
        t.Spells.Remove(null);

        // status with a route code that fails while it answers: the line says so and the rest still comes
        e = RouteEngine(t, out g, out d);
        g.Me = West;
        t.Links.Add(null);
        e.Command("status");
        Check("status survives a failing route line", g.Said("[WP] Routes: can't say (NullReferenceException: ") && g.Said("3D objects: fake."), Since(g, 0));
        t.Links.Remove(null);

        // a new login starts clean and says it again if it happens again
        e = RouteEngine(t, out g, out d);
        g.Me = West;
        t.Links.Add(null);
        e.Command("Bea");
        threw = 0; t0 = 1000;
        for (int i = 0; i < 20; i++) { t0 += 16; try { e.Tick(t0); } catch (NullReferenceException) { threw++; } }
        e.Logoff();
        e.RestoreTarget();
        mark = g.Chat.Count;
        for (int i = 0; i < 20; i++) { t0 += 16; try { e.Tick(t0); } catch (NullReferenceException) { threw++; } }
        Check("a new login tries again and says it again", threw == 2 && Since(g, mark).Contains("The route planner ran into an error"), threw + " " + Since(g, mark));
        t.Links.Remove(null);
    }

    // ============================================================================================
    static void RealRouteTests()
    {
        section = "real routes";
        FakeGame g; FakeDrawer d;
        Engine e = RouteEngine(table, out g, out d);
        AcPos emily = new AcPos(0xBC9E0100, 9.52482, 108.187, 70.005);
        AcPos holtburg = new AcPos(0xA9B40019, 84.0, 7.1, 94.0);                 // where the Town Network drops you in Holtburg

        // ---- The case the routes were built for: Emily Yarow from far away. From Holtburg: the town's portal, the Town Network, 255 m.
        g.Me = holtburg;
        e.Command("Emily Yarow");
        int t0 = Run(e, 1000, 300);
        Check("Holtburg to Emily: three steps through the Town Network",
            g.Chat.Count >= 5 && g.Chat[1].StartsWith("[WP] Fastest way to Emily Yarow: about 1 min (running there: about 10 min).")
            && g.Chat[2].StartsWith("[WP] 1. Run 86 m to Portal to Town Network at 42.3N 33.3E.") && g.Chat[3] == "[WP] 2. In the Town Network, run 34 m to Portal to Cragstone."
            && g.Chat[4] == "[WP] 3. Run 255 m to Emily Yarow.", Since(g, 0));
        Check("the marker is on Holtburg's portal", d.Last.Title == "Portal to Town Network" && d.Last.Text == "86 m  (1 of 3)", d.Last.Title + " / " + d.Last.Text);
        PortalLink first = table.LinkAt(new AcPos(0xA9B40019, 0, 0, 0).Offset(0, 0, 0), 0) ?? LinkNamed(table, "Portal to Town Network", holtburg);
        Check("that portal is the one nearest", first != null && Geo.Distance2D(first.From, holtburg) < 90 && first.ToZone == table.Hub);
        t0 = Walk(e, g, t0, first.From, first.To);
        Check("in the Town Network: the portal to Cragstone", d.Last.Title == "Portal to Cragstone" && d.Last.Text == "34 m  (2 of 3)", d.Last.Title + " / " + d.Last.Text);
        PortalLink crag = null;
        foreach (PortalLink k in table.Links) if (k.Name == "Portal to Cragstone" && k.FromZone == table.Hub) crag = k;
        t0 = Walk(e, g, t0, crag.From, crag.To);
        Check("in Cragstone: straight to Emily", d.Last.Title == "Emily Yarow" && d.Last.Text == "255 m" && g.Last == "[WP] Step 3 of 3: run 255 m to Emily Yarow.", g.Last);
        Check("nothing was learned on a trip the table knows", e.Notes.Learned.Count == 0);
        e.Command("status");
        string status = "";
        foreach (string line in g.Chat) if (line.StartsWith("[WP] Routes: on.")) status = line;
        Check("status: the real table's portals in play", status.Contains(" portals in play; you are level 126"), status);
        int inPlay = int.Parse(status.Substring("[WP] Routes: on. ".Length, status.IndexOf(" portals") - "[WP] Routes: on. ".Length), CultureInfo.InvariantCulture);
        Check("thousands of portals, the closed and out-of-level ones left out", inPlay > 2500 && inPlay < table.Links.Count - 800, inPlay.ToString());

        // ---- 13.7 km out in the wild, like the screenshot: still a route, and a long first run
        e = RouteEngine(table, out g, out d);
        g.Me = emily.Offset(0, -13700, 0);
        g.Me.Cell = 0xBC9E0019;
        e.Command("Emily Yarow");
        t0 = Run(e, 1000, 300);
        Check("13.7 km out: a way through the Town Network", g.Chat[1].StartsWith("[WP] Fastest way to Emily Yarow: ") && Since(g, 1).Contains("Portal to Cragstone.")
            && g.Last.StartsWith("[WP] Not counted yet"), Since(g, 1));
        Check("13.7 km out: the marker is on the first step, not on Emily", d.Last.Title != "Emily Yarow" && d.Last.Text.EndsWith("of " + (g.Chat.Count - 3) + ")"), d.Last.Title + " / " + d.Last.Text);

        // ---- attuned in Holtburg: /ls first, from anywhere
        e = RouteEngine(table, out g, out d);
        g.Me = holtburg;
        t0 = Run(e, 1000, 200);
        e.ChatLine(Attuned);
        g.Me = emily.Offset(-30000, -9000, 0);
        g.Me.Cell = 0xBC9E0019;
        e.Command("Emily Yarow");
        t0 = Run(e, t0 + 16, 300);
        Check("with a lifestone in Holtburg: /ls, then the same three steps", g.Chat[2].StartsWith("[WP] Fastest way to Emily Yarow: about 1 min")
            && g.Chat[3] == "[WP] 1. Lifestone recall: type /ls. It lands at " + holtburg.MapText + "." && g.Chat[4].StartsWith("[WP] 2. Run 85 m to Portal to Town Network")
            && g.Chat[6] == "[WP] 4. Run 255 m to Emily Yarow." && d.Last.Text == "type /ls  (1 of 4)", Since(g, 1));

        // ---- you can't run to Asheron's island, and the planner knows
        RoutePlanner p = new RoutePlanner(table);
        AcPos island = new AcPos(0xD5990040, 100, 100, 100);
        Check("no running from the mainland to Asheron's island", double.IsPositiveInfinity(p.RunSeconds(new AcPos(0xD3940019, 100, 100, 0), island))
            && !double.IsPositiveInfinity(p.RunSeconds(holtburg, emily)));

        // ---- every town the Town Network leads to can be reached from Holtburg, each in a few minutes
        p.SetLinks(Open(table, 126));
        int towns = 0, slow = 0;
        string slowest = "";
        foreach (PortalLink k in table.Links)
        {
            if (k.FromZone != table.Hub || k.ToZone != 0 || k.Closed || k.MinLevel > 126) continue;
            p.SetGoal(k.Name, k.To, 0, false);
            Route r = p.Plan(holtburg, null);
            towns++;
            if (Geo.Distance2D(k.To, holtburg) < 1) continue;                    // Holtburg itself: you're standing on it
            if (r == null || r.Seconds > 90 || r.Steps.Count != 3) { slow++; slowest = k.Name + ": " + Names(r) + (r == null ? "" : " " + r.Seconds.ToString("0")); }
        }
        Check("the Town Network's towns: all within a minute and a half of Holtburg", towns >= 40 && slow == 0, towns + " towns, " + slow + " not: " + slowest);
        Check("mapping the real table's portals is quick enough to do when you mark something", p.LastPlanMs < 1500, p.LastPlanMs.ToString("0") + " ms");
    }
}
