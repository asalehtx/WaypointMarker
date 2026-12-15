// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// DecalSim.cs - runs the real PluginCore.cs, DecalDrawer.cs and Engine against the fake Decal in FakeDecal.cs.
// It plays a session: start the plugin, log in, type /wp commands, walk around, break the 3D device, log off.
// Run through tests/run_all.sh (it points HOME at a temp folder: the plugin writes its files under Documents).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using Decal.Adapter;
using Decal.Adapter.Wrappers;
using MyClasses.MetaViewWrappers;
using VirindiViewService;
using VirindiViewService.Controls;
using WaypointMarker;

public static class DecalSim
{
    static int passed, failed;
    static string section = "";
    static PluginCore plugin;
    static CoreManager core;
    static int now = 100000;
    static string dataDir;

    const int Yellow = unchecked((int)0xFFFFD200), LabelColor = unchecked((int)0xFFFFFFFF), Black = unchecked((int)0xFF000000);
    /// <summary>The marker as it comes: arrow over your head, the ! picture, the diamond picture, two lines of text, each with its dark copy.</summary>
    const string Whole = "arrow,edge,edge,pic:bang,pic:diamond,text,text";
    const int All = 7;

    static void Check(string name, bool ok) { Check(name, ok, ""); }

    static void Check(string name, bool ok, string detail)
    {
        if (ok) passed++;
        else { failed++; Console.WriteLine("FAIL [" + section + "] " + name + (detail.Length > 0 ? "   " + detail : "")); }
    }

    static void Frames(int ms)
    {
        for (int t = 0; t < ms; t += 16) { now += 16; core.Frame(); }
    }

    static void StandAt(uint cell, double x, double y, double z)
    {
        core.Actions.FakeLandcell = unchecked((int)cell);
        core.Actions.FakeX = x; core.Actions.FakeY = y; core.Actions.FakeZ = z;
    }

    /// <summary>The plugin's window, as the stand-in controls in FakeViews.cs hold it.</summary>
    static FakeView Window { get { return ViewSystemSelector.Last; } }

    static List<string> Chat { get { return core.Actions.Chat; } }
    static string LastChat { get { return Chat.Count > 0 ? Chat[Chat.Count - 1] : ""; } }
    static string AllChat { get { return string.Join(" | ", Chat.ToArray()); } }
    static bool Said(string part) { foreach (string s in Chat) if (s.IndexOf(part, StringComparison.Ordinal) >= 0) return true; return false; }
    static int CountSaid(string part) { int n = 0; foreach (string s in Chat) if (s.IndexOf(part, StringComparison.Ordinal) >= 0) n++; return n; }

    static D3DService D3D { get { return core.D3DService; } }

    static string KindOf(D3DObj o)
    {
        switch (o.Kind)
        {
            case "iconfile": return "pic:" + Path.GetFileNameWithoutExtension(o.Arg);
            case "icongame": return "game";
            case "shape": return "cube";
            case "text3d": return o.ColorValue == Black ? "edge" : "text";
            case "pointer": return "arrow";
            default: return o.Kind;
        }
    }

    /// <summary>What's in the world right now, sorted: "arrow,edge,edge,pic:bang,pic:diamond,text,text".</summary>
    static string Kinds()
    {
        List<string> k = new List<string>();
        foreach (D3DObj o in D3D.Live) k.Add(KindOf(o));
        k.Sort(StringComparer.Ordinal);
        return string.Join(",", k.ToArray());
    }

    static D3DObj One(string kind)
    {
        foreach (D3DObj o in D3D.Live) if (KindOf(o) == kind) return o;
        return null;
    }

    static D3DObj Pic(string key) { return One("pic:" + key); }

    /// <summary>The live objects of a kind that are told to show.</summary>
    static List<D3DObj> Shown(string kind)
    {
        List<D3DObj> l = new List<D3DObj>();
        foreach (D3DObj o in D3D.Live) if (KindOf(o) == kind && o.VisibleValue) l.Add(o);
        return l;
    }

    /// <summary>The one of these objects that stands over a spot's head: above where the marker hovers there; null when none does.</summary>
    static D3DObj OverHead(List<D3DObj> l, AcPos p)
    {
        foreach (D3DObj o in l)
            if (Math.Abs(o.Lat - p.NS) < 1e-4 && Math.Abs(o.Lng - p.EW) < 1e-4 && o.Alt > p.Z + Engine.Hover && o.Alt < p.Z + Engine.Hover + 3) return o;
        return null;
    }

    /// <summary>What is on screen: the kinds of the live objects that are told to show, in order.</summary>
    static string ShownKinds()
    {
        List<string> k = new List<string>();
        foreach (D3DObj o in D3D.Live) if (o.VisibleValue) k.Add(KindOf(o));
        k.Sort(StringComparer.Ordinal);
        return string.Join(",", k.ToArray());
    }

    /// <summary>How many live objects of a kind there are, shown or not.</summary>
    static int Count(string kind)
    {
        int n = 0;
        foreach (D3DObj o in D3D.Live) if (KindOf(o) == kind) n++;
        return n;
    }

    /// <summary>The one of these objects that hovers over a spot, the marker's height above it; null when none does.</summary>
    static D3DObj Over(List<D3DObj> l, AcPos p)
    {
        foreach (D3DObj o in l)
            if (Math.Abs(o.Lat - p.NS) < 1e-4 && Math.Abs(o.Lng - p.EW) < 1e-4 && Math.Abs(o.Alt - (p.Z + Engine.Hover)) < 1e-3) return o;
        return null;
    }
    static D3DObj Game() { return One("game"); }
    static D3DObj Cube() { return One("cube"); }
    static D3DObj Arrow() { return One("arrow"); }

    /// <summary>The label's lines, lowest first: [0] the distance, [1] the name.</summary>
    static List<D3DObj> Lines()
    {
        List<D3DObj> l = new List<D3DObj>();
        foreach (D3DObj o in D3D.Live) if (KindOf(o) == "text") l.Add(o);
        l.Sort(delegate(D3DObj a, D3DObj b) { return a.Alt.CompareTo(b.Alt); });
        return l;
    }

    /// <summary>The dark copies behind the lines, lowest first: [0] the distance's, [1] the name's.</summary>
    static List<D3DObj> Edges()
    {
        List<D3DObj> l = new List<D3DObj>();
        foreach (D3DObj o in D3D.Live) if (KindOf(o) == "edge") l.Add(o);
        l.Sort(delegate(D3DObj a, D3DObj b) { return a.Alt.CompareTo(b.Alt); });
        return l;
    }

    static D3DObj Distance() { List<D3DObj> l = Lines(); return l.Count > 0 ? l[0] : null; }
    static D3DObj Name() { List<D3DObj> l = Lines(); return l.Count > 1 ? l[1] : null; }

    static int CallsOnLive()
    {
        int n = 0;
        foreach (D3DObj o in D3D.Live) n += o.Calls;
        return n;
    }

    static bool Near(double a, double b, double tol) { return Math.Abs(a - b) <= tol; }

    /// <summary>What a part's size comes to without the camera: it is taken to sit CameraBack meters behind you.</summary>
    static double SizeAt(double range, double perMeter) { return (range + Engine.CameraBack) * perMeter; }

    static void NewPlugin()
    {
        plugin = new PluginCore();
        core = plugin.TestCore;
        PluginCore.Clock = delegate { return now; };
    }

    public static int Main()
    {
        dataDir = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Asheron's Call"), "WaypointMarker");
        if (Directory.Exists(dataDir)) { Console.WriteLine("refusing to run: " + dataDir + " exists (set HOME to an empty temp folder)"); return 2; }
        // the game's memory is ours here; it starts with nothing in it, so there is no camera until a section puts one in
        GameCamera.Reader = new GameCamera.MemoryReader(ReadMemory);

        StartupAndLogin();
        Marker();
        Icons();
        CameraSession();
        Failures();
        TextChanges();
        ResetsAndPortals();
        TestRow();
        Clicks();
        LogoffAndRestore();
        Shutdown();
        MidSessionAndBrokenWindow();
        RoutesSession();
        QuestsSession();
        WindowSession();
        FavoritesSession();
        TrackerSession();
        XpSession();
        MapSession();
        SettingsFileCannotBeWritten();
        DataFolderCannotBeMade();

        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }

    const uint EmilyCell = 0xBC9E0100;
    const double EmilyX = 9.52, EmilyY = 108.19, EmilyZ = 70;

    static string IconFile(string key) { return Path.Combine(dataDir, Path.Combine("icons", key + ".png")); }

    // ============================================================================================
    static void StartupAndLogin()
    {
        section = "startup";
        NewPlugin();
        plugin.TestStartup();
        Check("pictures written", File.Exists(IconFile("bang")) && File.Exists(IconFile("question")) && File.Exists(IconFile("diamond")));
        foreach (string key in new string[] { "bang", "question", "diamond" })
        {
            byte[] png = File.ReadAllBytes(IconFile(key));
            Check(key + ".png is a PNG", png.Length > 1000 && png[0] == 0x89 && png[1] == 'P' && png[2] == 'N' && png[3] == 'G');
        }
        Check("events hooked", core.Handlers == 9 && plugin.TestGraphicsHandlers == 1, core.Handlers.ToString());
        Check("window asked for, and made from the layout in the DLL", ViewSystemSelector.Created == 1 && Window != null && Window.FakeTitle == "Waypoint"
            && Window.Width == WindowLayout.Width && Window.Height == 360 && Window.Icon == 28630, ViewSystemSelector.Created.ToString());
        Check("no errors logged", !File.Exists(Path.Combine(dataDir, "errors.txt")), File.Exists(Path.Combine(dataDir, "errors.txt")) ? File.ReadAllText(Path.Combine(dataDir, "errors.txt")) : "");

        // before login: frames do nothing, commands still answer
        StandAt(0xBC9E0019, 9.5, 20, 60);
        Frames(300);
        Check("nothing drawn before login", D3D.Made.Count == 0);
        Check("someone else's command isn't eaten", !core.Type("/vt start") && !core.Type("/wpx") && !core.Type("hello /wp"));
        Check("ours is eaten, any case", core.Type("/WP status") && Said("[WP] WaypointMarker " + Engine.Version + "."), LastChat);
        Check("table is loaded from the DLL", Said("places, ") && Said("ACE-World-16PY"), Chat.Count > 0 ? Chat[0] : "");
        Check("chat goes out in color 5", core.Actions.ChatColors.Count > 0 && core.Actions.ChatColors[0] == 5);

        core.CharacterFilter.Login();
        Check("window shows the state at login", Window.Label("lblTarget").Text == "No waypoint" && Window.Label("lblSize").Text == "Size: 100%"
            && Window.Label("lblQuest").Text == "No quest" && Window.Box("chkRoutes").Checked && Window.Box("chkDiamond").Checked, Window.Label("lblTarget").Text);

        // 1.12.1: whose it is. In chat and in the window; none of it goes to the server
        Check("status has the copyright line", Said("[WP] Copyright (C) 2026 asalehtx. GNU AGPL v3, no warranty: /wp about."), AllChat);
        int aboutFrom = Chat.Count;
        Check("/wp about is ours", core.Type("/wp about"));
        Check("...three lines: the copyright line, the license with no warranty, where the license and the source are", Chat.Count == aboutFrom + 3
            && Chat[aboutFrom] == "[WP] WaypointMarker " + Engine.Version + ". Copyright (C) 2026 asalehtx."
            && Chat[aboutFrom + 1].IndexOf("GNU Affero General Public License, version 3", StringComparison.Ordinal) > 0 && Chat[aboutFrom + 1].EndsWith("There is no warranty.")
            && Chat[aboutFrom + 2].EndsWith("Source: https://github.com/asalehtx/WaypointMarker"), AllChat);
        Check("...the window's Options tab says it too", Window.Label("lblAbout").Text == "Copyright (C) 2026 asalehtx. GNU AGPL v3, no warranty: /wp about", Window.Label("lblAbout").Text);
        Check("...and nothing of it is sent anywhere", core.Actions.Parsed.Count == 0);
        Frames(300);
        Check("logged in, no waypoint: nothing drawn", D3D.Made.Count == 0);
    }

    // ============================================================================================
    static void Marker()
    {
        section = "marker";
        Chat.Clear();
        StandAt(0xBC9E0019, EmilyX, EmilyY - 500, EmilyZ - 10);       // 500 m south, 10 m lower
        Check("command eaten", core.Type("/wp Emily Yarow"));
        Check("marked", Said("[WP] Marked Emily Yarow, Augmentation Trainer, at 24.9N 48.5E."), LastChat);
        Frames(300);
        Check("seven objects: diamond, icon, name, distance, their two dark copies, arrow", Kinds() == Whole, Kinds());

        D3DObj diamond = Pic("diamond"), icon = Pic("bang"), name = Name(), dist = Distance(), arrow = Arrow();
        Check("icon is the ! picture from the data folder", icon != null && icon.Arg == IconFile("bang"), icon == null ? "none" : icon.Arg);
        Check("diamond is the diamond picture", diamond != null && diamond.Arg == IconFile("diamond"), diamond == null ? "none" : diamond.Arg);
        Check("stacked: diamond, icon, distance, name", diamond.Alt < icon.Alt && icon.Alt < dist.Alt && dist.Alt < name.Alt);
        Check("same spot on the map", diamond.Lat == icon.Lat && icon.Lat == dist.Lat && dist.Lat == name.Lat && diamond.Lng == icon.Lng && icon.Lng == name.Lng);
        Check("pictures and both lines face the camera", diamond.FacesCamera && icon.FacesCamera && name.FacesCamera && dist.FacesCamera);
        Check("name line", name.Text == "Emily Yarow", name.Text);
        Check("distance line: this far out, no height note", dist.Text == "500 m", dist.Text);
        Check("no camera in the game's memory: nothing is turned toward a point", !diamond.FacesPoint && diamond.OrientCoordsCalls == 0 && name.OrientCoordsCalls == 0);
        Check("both lines are white", name.ColorValue == LabelColor && dist.ColorValue == LabelColor);
        // the dark copies: same words, same size, facing you; you look north, so right is east and behind is north
        List<D3DObj> edges = Edges();
        D3DObj distEdge = edges.Count > 0 ? edges[0] : null, nameEdge = edges.Count > 1 ? edges[1] : null;
        Check("dark copies say the same", nameEdge != null && nameEdge.Text == name.Text && distEdge.Text == dist.Text);
        float em = name.ScaleValue;
        Check("dark copies: same size, facing you", nameEdge.ScaleValue == em && distEdge.ScaleValue == em && nameEdge.FacesCamera && distEdge.FacesCamera);
        Check("dark copies: a little to the right", Near((nameEdge.Lng - name.Lng) * 240, Engine.ShadowRight * em, 0.01) && nameEdge.Lng == distEdge.Lng,
            ((nameEdge.Lng - name.Lng) * 240).ToString());
        Check("dark copies: a little behind", Near((nameEdge.Lat - name.Lat) * 240, Engine.ShadowBack * em, 0.01) && nameEdge.Lat == distEdge.Lat,
            ((nameEdge.Lat - name.Lat) * 240).ToString());
        Check("dark copies: a little lower", Near(name.Alt - nameEdge.Alt, Engine.ShadowDown * em, 0.002) && Near(dist.Alt - distEdge.Alt, Engine.ShadowDown * em, 0.002));
        Check("sizes for 60 m out", Near(icon.ScaleValue, SizeAt(60, Engine.IconPerMeter), 0.01) && Near(diamond.ScaleValue, SizeAt(60, Engine.DiamondPerMeter), 0.01)
            && Near(name.ScaleValue, SizeAt(60, Engine.TextPerMeter), 0.01) && name.ScaleValue == dist.ScaleValue,
            icon.ScaleValue + " " + diamond.ScaleValue + " " + name.ScaleValue + " " + dist.ScaleValue);
        double emilyNS = (0x9E * 192 + EmilyY) / 240.0 - 101.95, emilyEW = (0xBC * 192 + EmilyX) / 240.0 - 101.95;
        Check("arrow aims at her real spot", Near(arrow.Lat, emilyNS, 1e-4) && Near(arrow.Lng, emilyEW, 1e-4) && Near(arrow.Alt, EmilyZ + 2.2, 1e-3));
        Check("arrow scaled like UtilityBelt's", Near(arrow.ScaleValue, 0.6, 1e-6));
        Check("arrow lifted over your head: anchored on you, a little past your full height and 0.4 m more", arrow.AnchoredTo == core.CharacterFilter.Id
            && Near(arrow.AnchorHeight, 1.1, 1e-6) && Near(arrow.AnchorDz, 0.4, 1e-6) && arrow.AnchorDx == 0 && arrow.AnchorDy == 0
            && arrow.ObjectAnchorCalls == 1 && arrow.AnchorCalls == 0, arrow.AnchoredTo + " " + arrow.AnchorHeight + " " + arrow.AnchorDz);
        Check("all visible", diamond.VisibleValue && icon.VisibleValue && name.VisibleValue && dist.VisibleValue && arrow.VisibleValue);
        // each object got the same calls the 1.0 test row made in the game, where they are known to work:
        // make it, face the camera (pictures and text), color (text), size, show. No move: it was made in place.
        Check("a picture: face the camera, size, show, nothing else", icon.OrientCalls == 1 && icon.ScaleCalls == 1 && icon.VisibleSets == 1 && icon.AnchorCalls == 0 && icon.Calls == 3, icon.Calls.ToString());
        Check("a line: color, face the camera, size, show, nothing else", name.ColorSets == 1 && name.OrientCalls == 1 && name.ScaleCalls == 1 && name.VisibleSets == 1 && name.Calls == 4, name.Calls.ToString());

        // standing still, nothing is sent to Decal at all
        int calls = CallsOnLive(), made = D3D.Made.Count;
        Frames(5000);
        Check("standing still: no calls, no new objects", CallsOnLive() == calls && D3D.Made.Count == made, (CallsOnLive() - calls) + " calls");

        // walk 20 s toward her: objects are moved, never remade; the distance is rebuilt only when its words change
        int setText = dist.SetTextCalls, anchors = diamond.AnchorCalls, scales = icon.ScaleCalls;
        HashSet<string> words = new HashSet<string>();
        for (int i = 0; i < 1250; i++)
        {
            core.Actions.FakeY = EmilyY - 500 + i * 0.016 * 8;          // 8 m/s
            now += 16;
            core.Frame();
            words.Add(dist.Text);
        }
        Check("no new objects while walking", D3D.Made.Count == made, (D3D.Made.Count - made) + " extra");
        Check("moved about 10 times a second", diamond.AnchorCalls - anchors > 150 && diamond.AnchorCalls - anchors < 230, (diamond.AnchorCalls - anchors).ToString());
        Check("every part moved together", icon.AnchorCalls == diamond.AnchorCalls && name.AnchorCalls == diamond.AnchorCalls && dist.AnchorCalls == diamond.AnchorCalls);
        Check("distance rebuilt only when it changes", dist.SetTextCalls - setText == words.Count - 1 || dist.SetTextCalls - setText == words.Count, (dist.SetTextCalls - setText) + " vs " + words.Count);
        Check("distance rebuilt at most 4 times a second", dist.SetTextCalls - setText <= 82, (dist.SetTextCalls - setText).ToString());
        Check("the name is never rebuilt", name.SetTextCalls == 0 && name.Text == "Emily Yarow");
        Check("pictures aren't resized while the size stays the same", icon.ScaleCalls == scales && diamond.ScaleCalls == 1);

        // close by: on the real spot, pointer hidden but kept
        StandAt(EmilyCell, EmilyX, EmilyY - 5, EmilyZ);
        Frames(400);
        Check("diamond 2.2 m over her", Near(diamond.Alt, EmilyZ + 2.2, 1e-3) && Near(diamond.Lat, emilyNS, 1e-5));
        Check("icon size up close", Near(icon.ScaleValue, SizeAt(Math.Sqrt(25 + 0.49), Engine.IconPerMeter), 1e-3) && icon.ScaleValue > 0.6 && icon.ScaleValue < 1, icon.ScaleValue.ToString());
        Check("arrow hidden up close, not thrown away", !arrow.Disposed && !arrow.VisibleValue);
        Check("still seven objects", D3D.Live.Count == All);
        calls = CallsOnLive();
        Frames(3000);
        Check("standing next to her: no calls", CallsOnLive() == calls, (CallsOnLive() - calls) + " calls");

        // inside 4 m you're there: the name and distance are put away, the icon and diamond stay. Past 6 m they come back.
        StandAt(EmilyCell, EmilyX, EmilyY - 3, EmilyZ);
        Frames(300);
        Check("3 m: name, distance and their dark copies put away", Kinds() == "arrow,pic:bang,pic:diamond" && name.Disposed && dist.Disposed
            && nameEdge.Disposed && distEdge.Disposed && !icon.Disposed && !diamond.Disposed, Kinds());
        StandAt(EmilyCell, EmilyX, EmilyY - 5, EmilyZ);
        Frames(300);
        Check("5 m on the way out: still put away", Kinds() == "arrow,pic:bang,pic:diamond", Kinds());
        StandAt(EmilyCell, EmilyX, EmilyY - 7, EmilyZ);
        Frames(300);
        Check("7 m: the label is back, dark copies and all", Kinds() == Whole && Distance().Text == "7 m" && Name().Text == "Emily Yarow", Kinds());
        StandAt(EmilyCell, EmilyX, EmilyY - 5, EmilyZ);
        Frames(300);
        name = Name(); dist = Distance();
        nameEdge = Edges()[1]; distEdge = Edges()[0];

        // options change parts in place
        core.Type("/wp arrow off");
        core.Type("/wp label off");
        Frames(300);
        Check("label off: both lines and their dark copies gone", Kinds() == "arrow,pic:bang,pic:diamond" && name.Disposed && dist.Disposed && nameEdge.Disposed && distEdge.Disposed, Kinds());
        Check("arrow off: hidden, like when you're close", Arrow() != null && !Arrow().VisibleValue);
        core.Type("/wp label on");
        Frames(300);
        Check("label on: both lines back", Lines().Count == 2 && Edges().Count == 2 && Name().Text == "Emily Yarow" && Distance().Text == "5 m", Kinds());
        Chat.Clear();
        core.Type("/wp shadow off");
        Frames(300);
        Check("shadow off: the dark copies go, the lines stay", Kinds() == "arrow,pic:bang,pic:diamond,text,text" && LastChat == "[WP] Dark edge on the label off.", Kinds() + " " + LastChat);
        core.Type("/wp shadow on");
        Frames(300);
        Check("shadow on: they're back", Edges().Count == 2 && Edges()[1].Text == "Emily Yarow", Kinds());
        core.Type("/wp arrow on");
        StandAt(0xBC9E0019, EmilyX, EmilyY - 100, EmilyZ);
        Frames(300);
        Check("label and arrow back", Kinds() == Whole, Kinds());

        // clear
        core.Type("/wp clear");
        Check("clear disposes everything", D3D.Live.Count == 0);
        Frames(300);
        Check("and nothing comes back", D3D.Live.Count == 0);
    }

    // ============================================================================================
    static void Icons()
    {
        section = "icons";
        StandAt(0xBC9E0019, EmilyX, EmilyY - 100, EmilyZ);
        core.Type("/wp Emily Yarow");
        Frames(300);
        D3DObj old = Pic("bang");
        core.Type("/wp icon question");
        Frames(300);
        Check("? icon replaces !", old.Disposed && Pic("question") != null && Pic("bang") == null && D3D.Live.Count == All, Kinds());
        core.Type("/wp icon contract");
        Frames(300);
        Check("contract = the game's own icon, facing the camera", Game() != null && Game().Arg == "0x6006FD6" && Game().FacesCamera && Pic("question") == null, Kinds());
        Chat.Clear();
        core.Type("/wp icon contract16");
        Check("1.0's contract16 still means contract", LastChat == "[WP] Quest icon: contract.", LastChat);
        core.Type("/wp icon off");
        Frames(300);
        Check("icon off: one big diamond", Kinds() == "arrow,edge,edge,pic:diamond,text,text" && Near(Pic("diamond").ScaleValue, SizeAt(60, Engine.LoneDiamondPerMeter), 0.01),
            Kinds() + " " + (Pic("diamond") == null ? "" : Pic("diamond").ScaleValue.ToString()));
        core.Type("/wp diamond off");
        core.Type("/wp icon bang");
        Frames(300);
        Check("diamond off: icon, label, arrow", Kinds() == "arrow,edge,edge,pic:bang,text,text", Kinds());
        core.Type("/wp diamond on");
        Frames(300);
        Check("default look again", Kinds() == Whole, Kinds());
    }

    // ============================================================================================
    // The game's memory, as far as the camera reader looks at it: one pointer and the SmartBox it points to.
    const uint BoxAt = 0x0A3F2000;
    static readonly Dictionary<uint, byte[]> memory = new Dictionary<uint, byte[]>();
    static int memoryReads;

    static bool ReadMemory(uint address, byte[] buffer, int count)
    {
        memoryReads++;
        foreach (KeyValuePair<uint, byte[]> b in memory)
        {
            if (address >= b.Key && address + (uint)count <= b.Key + (uint)b.Value.Length)
            {
                Array.Copy(b.Value, (int)(address - b.Key), buffer, 0, count);
                return true;
            }
        }
        return false;
    }

    static double camX, camY, camZ, camHeading, camDown;       // the camera as last put into memory (world meters, degrees)
    static uint camCell;

    /// <summary>Puts a camera into the game's memory: in landblock cell's numbering, turned heading from north, tipped down.</summary>
    static void SetCamera(uint cell, double x, double y, double z, double heading, double down, int playerId)
    {
        camCell = cell; camHeading = heading; camDown = down;
        camX = (cell >> 24) * 192.0 + x; camY = ((cell >> 16) & 0xFF) * 192.0 + y; camZ = z;
        double h = heading * Math.PI / 180, p = down * Math.PI / 180;
        double[] right = { Math.Cos(h), -Math.Sin(h), 0 };
        double[] ahead = { Math.Sin(h) * Math.Cos(p), Math.Cos(h) * Math.Cos(p), -Math.Sin(p) };
        double[] up = { Math.Sin(h) * Math.Sin(p), Math.Cos(h) * Math.Sin(p), Math.Cos(p) };
        // the quaternion of that rotation (turn about up by -heading, then tip about the view's right by -down)
        double a = -h / 2, b = -p / 2;
        double[] q = { Math.Cos(a) * Math.Cos(b), Math.Cos(a) * Math.Sin(b), Math.Sin(a) * Math.Sin(b), Math.Sin(a) * Math.Cos(b) };
        byte[] box = new byte[GameCamera.BoxSize];
        Array.Copy(BitConverter.GetBytes(cell), 0, box, GameCamera.CellAt, 4);
        for (int i = 0; i < 4; i++) Array.Copy(BitConverter.GetBytes((float)q[i]), 0, box, GameCamera.QuatAt + i * 4, 4);
        for (int i = 0; i < 3; i++)
        {
            Array.Copy(BitConverter.GetBytes((float)right[i]), 0, box, GameCamera.AxesAt + i * 4, 4);
            Array.Copy(BitConverter.GetBytes((float)ahead[i]), 0, box, GameCamera.AxesAt + 12 + i * 4, 4);
            Array.Copy(BitConverter.GetBytes((float)up[i]), 0, box, GameCamera.AxesAt + 24 + i * 4, 4);
        }
        Array.Copy(BitConverter.GetBytes((float)x), 0, box, GameCamera.OriginAt, 4);
        Array.Copy(BitConverter.GetBytes((float)y), 0, box, GameCamera.OriginAt + 4, 4);
        Array.Copy(BitConverter.GetBytes((float)z), 0, box, GameCamera.OriginAt + 8, 4);
        Array.Copy(BitConverter.GetBytes((float)(Math.PI / 2)), 0, box, GameCamera.FovAt, 4);
        Array.Copy(BitConverter.GetBytes(playerId), 0, box, GameCamera.PlayerAt, 4);
        memory[GameCamera.SmartBoxPointer] = BitConverter.GetBytes(BoxAt);
        memory[BoxAt] = box;
    }

    static void NoCamera() { memory.Clear(); }

    /// <summary>Where an object lands on screen (px right of and above the middle) and how deep it is, for the camera in memory.</summary>
    static void Project(D3DObj o, out double sx, out double sy, out double depth)
    {
        double h = camHeading * Math.PI / 180, p = camDown * Math.PI / 180;
        double x = ((double)o.Lng + 101.95) * 240.0 - camX, y = ((double)o.Lat + 101.95) * 240.0 - camY, z = o.Alt - camZ;
        depth = x * Math.Sin(h) * Math.Cos(p) + y * Math.Cos(h) * Math.Cos(p) - z * Math.Sin(p);
        sx = 1067.0 * (x * Math.Cos(h) - y * Math.Sin(h)) / depth;
        sy = 1067.0 * (x * Math.Sin(h) * Math.Sin(p) + y * Math.Cos(h) * Math.Sin(p) + z * Math.Cos(p)) / depth;
    }

    /// <summary>How far an object's face point is from "100 m straight back along the camera's line of sight".</summary>
    static double FaceError(D3DObj o)
    {
        double h = camHeading * Math.PI / 180, p = camDown * Math.PI / 180;
        // straight back along the line of sight, and FaceTurn meters against the camera's heading
        double x = ((double)o.FaceLng - o.Lng) * 240.0 + Math.Sin(h) * Math.Cos(p) * Engine.FaceAway + Math.Sin(h) * Engine.FaceTurn;
        double y = ((double)o.FaceLat - o.Lat) * 240.0 + Math.Cos(h) * Math.Cos(p) * Engine.FaceAway + Math.Cos(h) * Engine.FaceTurn;
        double z = (double)o.FaceAlt - o.Alt - Math.Sin(p) * Engine.FaceAway;
        return Math.Sqrt(x * x + y * y + z * z);
    }

    static List<D3DObj> MarkerParts()
    {
        List<D3DObj> l = new List<D3DObj>();
        foreach (D3DObj o in D3D.Live) if (KindOf(o) != "arrow") l.Add(o);
        return l;
    }

    static bool AllFlat()
    {
        List<D3DObj> l = MarkerParts();
        foreach (D3DObj o in l) if (!o.FacesPoint || o.FacesCamera || !o.FaceTilts) return false;
        return l.Count > 0;
    }

    static bool AllFaceCamera()
    {
        List<D3DObj> l = MarkerParts();
        foreach (D3DObj o in l) if (o.FacesPoint || !o.FacesCamera) return false;
        return l.Count > 0;
    }

    static int FaceCalls()
    {
        int n = 0;
        foreach (D3DObj o in D3D.Made) n += o.OrientCoordsCalls;
        return n;
    }

    static void CameraSession()
    {
        section = "camera";
        int me = core.CharacterFilter.Id;
        core.Type("/wp clear");
        Chat.Clear();

        // 500 m south of her; the camera 10 m behind you and 4 m up, looking north and 12 degrees down
        StandAt(0xBC9E0019, EmilyX, EmilyY - 500, EmilyZ - 10);
        SetCamera(0xBC9E0019, EmilyX, EmilyY - 510, EmilyZ - 6, 0, 12, me);
        core.Type("/wp Emily Yarow");
        Frames(300);
        Check("the whole marker", Kinds() == Whole, Kinds());
        D3DObj diamond = Pic("diamond"), icon = Pic("bang"), name = Name(), dist = Distance(), arrow = Arrow();
        Check("every part is turned toward a point, tilt and all, not toward the camera", AllFlat());
        double worst = 0;
        foreach (D3DObj o in MarkerParts()) worst = Math.Max(worst, FaceError(o));
        Check("that point is straight back along the camera's line of sight", worst < 0.02, worst.ToString("0.0000"));
        double sx, sy, depth, px, py, pd;
        Project(diamond, out sx, out sy, out depth);
        double column = 0, deep = 0;
        foreach (D3DObj o in new D3DObj[] { icon, dist, name })
        {
            Project(o, out px, out py, out pd);
            column = Math.Max(column, Math.Abs(px - sx));
            deep = Math.Max(deep, Math.Abs(pd - depth));
        }
        Check("one column on screen, one depth", column < 0.3 && deep < 0.01, column.ToString("0.000") + " " + deep.ToString("0.0000"));
        Check("sizes go by the depth into the screen", Near(icon.ScaleValue, depth * Engine.IconPerMeter, 1e-3) && Near(diamond.ScaleValue, depth * Engine.DiamondPerMeter, 1e-3)
            && Near(name.ScaleValue, depth * Engine.TextPerMeter, 1e-3), icon.ScaleValue + " at " + depth);
        double far = Math.Sqrt(Math.Pow(((double)diamond.Lng + 101.95) * 240 - camX, 2) + Math.Pow(((double)diamond.Lat + 101.95) * 240 - camY, 2) + Math.Pow(diamond.Alt - camZ, 2));
        Check("drawn 60 m from the camera", Near(far, 60, 0.02), far.ToString("0.000"));
        // made in place, turned to the camera first (the call known to work), then toward its point
        Check("a picture: face the camera, size, face the point, show", icon.OrientCalls == 1 && icon.ScaleCalls == 1 && icon.OrientCoordsCalls == 1 && icon.VisibleSets == 1
            && icon.AnchorCalls == 0 && icon.Calls == 4, icon.Calls.ToString());
        Check("a line: color, face the camera, size, face the point, show", name.ColorSets == 1 && name.OrientCalls == 1 && name.ScaleCalls == 1 && name.OrientCoordsCalls == 1
            && name.VisibleSets == 1 && name.Calls == 5, name.Calls.ToString());
        Check("the arrow isn't turned: Decal aims it", arrow.OrientCoordsCalls == 0 && arrow.OrientCalls == 0);
        Chat.Clear();
        core.Type("/wp status");
        Check("status: camera read, screen known", Said("[WP] Camera: read from the game. It is 10.3 m from you, looking 12 degrees down, field of view 90 degrees, screen 1920 x 1080. The marker is laid out flat to the screen and kept on it."), AllChat);
        Check("status: facing", Said("[WP] Facing: flat to the screen."), AllChat);

        // nothing moves: nothing is sent, though the camera is read on every frame
        int calls = CallsOnLive(), made = D3D.Made.Count, reads = memoryReads;
        Frames(5000);
        Check("camera and you standing still: no calls, no new objects", CallsOnLive() == calls && D3D.Made.Count == made, (CallsOnLive() - calls) + " calls");
        Check("the camera is read every frame: a pointer and a box", memoryReads - reads >= 600 && memoryReads - reads <= 640, (memoryReads - reads).ToString());

        // the camera turns: every frame the parts are turned and the stack follows the screen's up; the foot stays put
        int faces = icon.OrientCoordsCalls, iconMoves = icon.AnchorCalls, footMoves = diamond.AnchorCalls;
        for (int i = 1; i <= 62; i++)
        {
            SetCamera(0xBC9E0019, EmilyX, EmilyY - 510, EmilyZ - 6, i * 0.3, 12, me);
            now += 16;
            core.Frame();
        }
        Check("camera turning: turned on every frame", icon.OrientCoordsCalls - faces == 62 && name.OrientCoordsCalls >= 62, (icon.OrientCoordsCalls - faces).ToString());
        Check("camera turning: the icon follows the screen's up", icon.AnchorCalls - iconMoves == 62, (icon.AnchorCalls - iconMoves).ToString());
        Check("camera turning: the foot of the marker doesn't move", diamond.AnchorCalls == footMoves);
        Check("camera turning: nothing remade", D3D.Made.Count == made && AllFlat());
        worst = 0; column = 0;
        Project(diamond, out sx, out sy, out depth);
        foreach (D3DObj o in MarkerParts())
        {
            worst = Math.Max(worst, FaceError(o));
            if (KindOf(o) == "edge") continue;
            Project(o, out px, out py, out pd);
            column = Math.Max(column, Math.Abs(px - sx));
        }
        Check("after the turn: still flat to the screen, still one column", worst < 0.02 && column < 0.3, worst.ToString("0.0000") + " " + column.ToString("0.000"));
        Check("after the turn: it is off to the left of the screen", sx < -150, sx.ToString("0"));

        // you run toward her with the camera in tow: everything moves every frame
        footMoves = diamond.AnchorCalls;
        for (int i = 1; i <= 62; i++)
        {
            double y = EmilyY - 500 + i * 0.016 * 8;
            core.Actions.FakeY = y;
            SetCamera(0xBC9E0019, EmilyX, y - 10, EmilyZ - 6, 18.6, 12, me);
            now += 16;
            core.Frame();
        }
        Check("running: the marker moves on every frame", diamond.AnchorCalls - footMoves == 62, (diamond.AnchorCalls - footMoves).ToString());
        Check("running: nothing remade", D3D.Made.Count == made);

        // the camera turns away: she is off the screen, and the same objects wait at the screen's edge, close to the camera
        double runY = EmilyY - 500 + 62 * 0.016 * 8;
        int regionReads = core.Actions.RegionReads;
        for (int i = 1; i <= 125; i++)
        {
            SetCamera(0xBC9E0019, EmilyX, runY - 10, EmilyZ - 6, 18.6 + i * 0.6, 12, me);     // round to 93.6 degrees in two seconds
            now += 16;
            core.Frame();
        }
        Project(diamond, out sx, out sy, out depth);
        double reach = Math.Sqrt(Math.Pow(((double)diamond.Lng + 101.95) * 240 - camX, 2) + Math.Pow(((double)diamond.Lat + 101.95) * 240 - camY, 2) + Math.Pow(diamond.Alt - camZ, 2));
        Check("turned away: nothing remade, still flat", D3D.Made.Count == made && AllFlat());
        Check("turned away: the marker waits at the left edge of the screen", sx / 1067.0 < -0.7 && sx / 1067.0 > -0.8988 && Math.Abs(sy / 1067.0) < 0.5056, (sx / 1067.0).ToString("0.000"));
        // it points a little below the horizon there (the camera looks 12 degrees down), so it stops 0.7 of the way to the ground, 4 m below the camera
        double slope = (diamond.Alt - camZ) / reach;
        Check("turned away: out toward the horizon, short of the ground", slope < 0 && Near(reach, 0.7 * 4.0 / -slope, 0.3) && reach > 15 && reach < 60, reach.ToString("0.00"));
        bool allOn = true;
        foreach (D3DObj o in MarkerParts())
        {
            Project(o, out px, out py, out pd);
            if (pd <= 0 || Math.Abs(px / 1067.0) > 0.8988 || Math.Abs(py / 1067.0) > 0.5056) allOn = false;
        }
        Check("turned away: every part is on screen", allOn);
        Check("turned away: same size on screen", Near(icon.ScaleValue / depth, Engine.IconPerMeter, 5e-5), (icon.ScaleValue / depth).ToString());
        Check("the screen's size is asked of Decal about once a second, not every frame", core.Actions.RegionReads - regionReads >= 1 && core.Actions.RegionReads - regionReads <= 4,
            (core.Actions.RegionReads - regionReads).ToString());
        // Decal can't say how big the 3D view is: the marker isn't kept on screen, nothing else changes
        core.Actions.RegionThrows = true;
        int toCamera = icon.OrientCalls;
        Frames(2500);
        Check("no screen size: the camera itself still counts on every frame (parts never turned back)", icon.OrientCalls == toCamera, (icon.OrientCalls - toCamera).ToString());
        Project(diamond, out sx, out sy, out depth);
        Check("no screen size: not kept on screen (she is behind the view), still flat, nothing logged", (depth <= 0 || Math.Abs(sx / 1067.0) > 0.8988) && AllFlat() && D3D.Made.Count == made
            && !File.Exists(Path.Combine(dataDir, "errors.txt")), (sx / 1067.0).ToString("0.000") + " depth " + depth.ToString("0.0"));
        Chat.Clear();
        core.Type("/wp status");
        Check("no screen size: status says so", Said("The marker is laid out flat to the screen; it can't be kept on screen, because the screen's size or field of view isn't known."), AllChat);
        core.Actions.RegionThrows = false;
        // a 3D region that makes no sense: the game window's size is used instead. The window sits at 40, 40 on
        // the desktop, so its right and bottom edges are not its size.
        core.Actions.Fake3D = new int[] { 0, 0, 0, 0 };
        core.Actions.FakeWindow = new int[] { 40, 40, 1640, 940 };
        Frames(1200);
        Chat.Clear();
        core.Type("/wp status");
        Check("3D region empty: the window's size is used", Said("screen 1600 x 900. The marker is laid out flat to the screen and kept on it."), AllChat);
        Project(diamond, out sx, out sy, out depth);
        Check("3D region empty: kept on screen again", sx / 1067.0 > -0.8988 && sx / 1067.0 < -0.7, (sx / 1067.0).ToString("0.000"));
        // a 3D view that doesn't start at the window's corner (a panel docked on the left): its size is right - left
        core.Actions.Fake3D = new int[] { 320, 0, 1920, 1080 };
        Frames(1200);
        Chat.Clear();
        core.Type("/wp status");
        Check("3D view 1600 wide starting at 320: its size, not its right edge", Said("screen 1600 x 1080."), AllChat);
        core.Actions.Fake3D = new int[] { 0, 0, 1920, 1080 };
        core.Actions.FakeWindow = new int[] { 0, 0, 1920, 1080 };
        Frames(1200);
        core.Type("/wp pin off");
        Frames(1200);
        Project(diamond, out sx, out sy, out depth);
        Check("/wp pin off: where she is, off the screen", (depth <= 0 || Math.Abs(sx / 1067.0) > 0.8988) && D3D.Made.Count == made, (sx / 1067.0).ToString("0.000") + " depth " + depth.ToString("0.0"));
        core.Type("/wp pin on");
        Frames(300);

        // the words change: the line is rebuilt and turned back toward its point
        core.Actions.FakeY = EmilyY - 470;
        SetCamera(0xBC9E0019, EmilyX, EmilyY - 480, EmilyZ - 6, 0, 12, me);
        Frames(600);
        int rebuilt = dist.SetTextCalls;
        string was = dist.Text;
        core.Actions.FakeY = EmilyY - 450;
        SetCamera(0xBC9E0019, EmilyX, EmilyY - 460, EmilyZ - 6, 0, 12, me);
        Frames(600);
        Check("new distance: same object, new words, flat again", !dist.Disposed && dist.SetTextCalls > rebuilt && dist.Text != was && dist.FacesPoint && !dist.FacesCamera, dist.Text);
        D3D.SetTextResets = true;
        core.Actions.FakeY = EmilyY - 400;
        SetCamera(0xBC9E0019, EmilyX, EmilyY - 410, EmilyZ - 6, 0, 12, me);
        Frames(600);
        D3D.SetTextResets = false;
        Check("a Decal that starts the object over on new words: color, size and facing are put back",
            Distance() == dist && dist.Text == "400 m" && dist.ColorValue == LabelColor && dist.FacesPoint && Near(dist.ScaleValue, name.ScaleValue, 1e-6), dist.Text + " " + dist.ScaleValue);

        // /wp camera off: the same objects go back to facing the camera, in a plain vertical stack
        int turnedBack = icon.OrientCalls;
        Chat.Clear();
        core.Type("/wp camera off");
        Frames(300);
        Check("camera off: said", Said("[WP] Not going by the game's camera"), AllChat);
        Check("camera off: parts face the camera again, once", AllFaceCamera() && icon.OrientCalls == turnedBack + 1 && D3D.Made.Count == made, (icon.OrientCalls - turnedBack).ToString());
        Check("camera off: a plain vertical stack", diamond.Lat == icon.Lat && icon.Lat == name.Lat && diamond.Lng == name.Lng && icon.Alt > diamond.Alt);
        Check("camera off: sized the 1.2 way", Near(icon.ScaleValue, SizeAt(60, Engine.IconPerMeter), 0.01), icon.ScaleValue.ToString());
        reads = memoryReads;
        Frames(1000);
        Check("camera off: memory is left alone", memoryReads == reads);
        Chat.Clear();
        core.Type("/wp status");
        Check("camera off: status", Said("[WP] Camera: not used") && Said("[WP] Facing: toward the camera, the old way."), AllChat);
        core.Type("/wp camera on");
        Frames(300);
        Check("camera on: flat again, same objects", AllFlat() && D3D.Made.Count == made);

        // memory that names another character: not the client the reader knows. Go by you, say why.
        SetCamera(0xBC9E0019, EmilyX, EmilyY - 410, EmilyZ - 6, 0, 12, me + 7);
        Frames(300);
        Check("another id in memory: parts face the camera", AllFaceCamera() && D3D.Made.Count == made);
        Chat.Clear();
        core.Type("/wp status");
        Check("another id in memory: status says why", Said("[WP] Camera: not read from the game: the game's memory isn't laid out the way the 2015 client's is. The marker goes by you instead; sizes assume it sits 10 m behind you."), AllChat);
        NoCamera();
        Frames(300);
        Chat.Clear();
        core.Type("/wp status");
        Check("no memory at that address: status says why", Said("[WP] Camera: not read from the game: the game's memory can't be read at the camera's address (not the 2015 client?)."), AllChat);
        SetCamera(0xBC9E0019, EmilyX, EmilyY - 410, EmilyZ - 6, 0, 12, me);
        Frames(300);
        Check("camera back: flat again", AllFlat());

        // a Decal that won't turn a part toward a point: asked once, then every part faces the camera
        core.Type("/wp clear");
        D3D.FailOrientToCoords = true;
        int asked = FaceCalls();
        core.Type("/wp Emily Yarow");
        Frames(2000);
        Check("Decal won't face a point: the marker is all there, facing the camera", Kinds() == Whole && AllFaceCamera(), Kinds());
        Check("...and it was asked exactly once", FaceCalls() == asked + 1, (FaceCalls() - asked).ToString());
        Check("...with the camera's sizes and layout kept", Near(Pic("bang").ScaleValue / Engine.IconPerMeter, 60 * Math.Cos(12 * Math.PI / 180) + 0, 2.0), Pic("bang").ScaleValue.ToString());
        Chat.Clear();
        core.Type("/wp status");
        Check("...status says so", Said("[WP] Facing: Decal wouldn't turn a part toward a point (can't face a point), so the parts face the camera the old way."), AllChat);
        Check("...nothing logged as an error", !File.Exists(Path.Combine(dataDir, "errors.txt")), File.Exists(Path.Combine(dataDir, "errors.txt")) ? File.ReadAllText(Path.Combine(dataDir, "errors.txt")) : "");
        D3D.FailOrientToCoords = false;
        Frames(1000);
        Check("...not asked again while the marker stands", FaceCalls() == asked + 1);
        core.Type("/wp clear");
        core.Type("/wp Emily Yarow");
        Frames(300);
        Check("a fresh marker asks again, and now it works", AllFlat() && Kinds() == Whole);

        // objects that can't be turned at all any more (gone stale): that's the object, not the call. Remade, flat.
        made = D3D.Made.Count;
        D3D.FailAllOrients = true;
        SetCamera(0xBC9E0019, EmilyX, EmilyY - 410, EmilyZ - 6, 3, 12, me);        // a turn, so every part is turned again
        now += 16; core.Frame();
        D3D.FailAllOrients = false;
        Frames(400);
        Check("stale objects: dropped and made again", D3D.Made.Count >= made + 6 && Kinds() == Whole, (D3D.Made.Count - made) + " " + Kinds());
        Check("stale objects: the new ones are flat (the call wasn't blamed)", AllFlat());
        Chat.Clear();
        core.Type("/wp status");
        Check("stale objects: status still says flat", Said("[WP] Facing: flat to the screen."), AllChat);

        // one part alone goes bad that way (the icon; the marker's foot is fine): only it is remade, the rest stays flat
        D3DObj badIcon = Pic("bang");
        D3DObj goodName = Name();
        made = D3D.Made.Count;
        badIcon.CantTurn = true;
        SetCamera(0xBC9E0019, EmilyX, EmilyY - 410, EmilyZ - 6, 6, 12, me);        // another turn
        now += 16; core.Frame();
        Check("one bad part: it is dropped, the rest stays, and stays flat", badIcon.Disposed && !goodName.Disposed && goodName.FacesPoint && !goodName.FacesCamera
            && Name() == goodName, Kinds());
        Frames(300);
        Check("one bad part: a new icon takes its place, flat", Pic("bang") != null && Pic("bang") != badIcon && Kinds() == Whole && AllFlat() && D3D.Made.Count == made + 1,
            (D3D.Made.Count - made) + " " + Kinds());

        // the arrow over your head
        arrow = Arrow();
        Check("arrow: anchored above your head, on you", arrow != null && arrow.AnchoredTo == me && Near(arrow.AnchorHeight, 1.1, 1e-6) && Near(arrow.AnchorDz, 0.4, 1e-6)
            && arrow.ObjectAnchorCalls == 1, arrow == null ? "none" : arrow.AnchoredTo + " " + arrow.AnchorHeight);
        Check("arrow: nothing to report", !Said("[WP] Arrow:"));
        core.Type("/wp clear");
        D3D.FailAnchorObject = true;
        core.Type("/wp Emily Yarow");
        Frames(300);
        Check("arrow can't be lifted: it is still there, aimed and shown", Arrow() != null && Arrow().VisibleValue && Arrow().AnchoredTo == 0 && Kinds() == Whole, Kinds());
        Chat.Clear();
        core.Type("/wp status");
        Check("arrow can't be lifted: status says so", Said("[WP] Arrow: Decal wouldn't move it above your head (can't anchor to that), so it sits at head height."), AllChat);
        D3D.FailAnchorObject = false;
        core.Type("/wp clear");
        core.Type("/wp Emily Yarow");
        Frames(300);
        Check("arrow lifted again on the next marker", Arrow().AnchoredTo == me);

        // portal space and back: rebuilt flat
        made = D3D.Made.Count;
        core.CharacterFilter.Portal(PortalEventType.EnterPortal);
        reads = memoryReads;
        Frames(300);
        Check("in portal space: nothing drawn, memory left alone", D3D.Live.Count == 0 && memoryReads == reads);
        core.CharacterFilter.Portal(PortalEventType.ExitPortal);
        Frames(500);
        Check("out of portal space: the marker is back, flat", Kinds() == Whole && AllFlat());

        // ---- 1.5.1: zoomed all the way out. The camera 460 m up (and 100 m south of where you stand by now),
        // looking straight down, south up, as seen in the game. 1.5 took a camera past 150 m for
        // somebody else's.
        SetCamera(0xBC9E0019, EmilyX, EmilyY - 500, EmilyZ - 10 + 460, 180, 90, me);
        Frames(300);
        Check("camera 460 m overhead: the marker is laid out for it, flat", Kinds() == Whole && AllFlat(), Kinds());
        worst = 0; column = 0;
        Project(Pic("diamond"), out sx, out sy, out depth);
        foreach (D3DObj o in MarkerParts())
        {
            worst = Math.Max(worst, FaceError(o));
            if (KindOf(o) == "edge") continue;
            Project(o, out px, out py, out pd);
            column = Math.Max(column, Math.Abs(px - sx));
        }
        Check("overhead: each part is turned up, its top the way the screen's top points", worst < 0.02, worst.ToString("0.0000"));
        Check("overhead: one column, pinned at the screen's lower edge (she is north, and north is down)", column < 0.3 && sy < -200 && sy > -540 && Math.Abs(sx) < 900,
              sx.ToString("0") + "," + sy.ToString("0"));
        far = Math.Sqrt(Math.Pow(((double)Pic("diamond").Lng + 101.95) * 240 - camX, 2) + Math.Pow(((double)Pic("diamond").Lat + 101.95) * 240 - camY, 2) + Math.Pow(Pic("diamond").Alt - camZ, 2));
        Check("overhead: drawn 60 m from the camera, at its usual size", Near(far, 60, 0.02) && Near(Pic("bang").ScaleValue, depth * Engine.IconPerMeter, 1e-3), far.ToString("0.000"));
        Chat.Clear();
        core.Type("/wp status");
        Check("overhead: status has the camera 469 m off, looking straight down", Said("[WP] Camera: read from the game. It is 469.3 m from you, looking 90 degrees down"), AllChat);

        // leave the session the way the next sections expect it: no camera, nothing marked
        NoCamera();
        core.Type("/wp clear");
        Frames(100);
    }

    // ============================================================================================
    static void Failures()
    {
        section = "failures";
        // picture files won't load: the game's contract icon stands in for the icon, a cube for the diamond
        core.Type("/wp clear");
        D3D.FailIconFile = true;
        core.Type("/wp Emily Yarow");
        Frames(300);
        Check("pictures fail: the game's icon and a cube stand in", Kinds() == "arrow,cube,edge,edge,game,text,text" && Game().Arg == "0x6006FD6"
            && Cube().Arg == "TiltedCube" && Cube().ColorValue == Yellow, Kinds());
        int asked = D3D.IconFileCalls;
        Frames(3000);
        Check("and the files aren't asked for again every tick", D3D.IconFileCalls == asked, (D3D.IconFileCalls - asked).ToString());
        Chat.Clear();
        core.Type("/wp status");
        Check("status says why, for the diamond", Said("[WP] Diamond: a cube, because the picture didn't load (can't load "), AllChat);
        Check("status says why, for the icon", Said("[WP] Icon: the game's contract icon, because the picture didn't load (can't load "), AllChat);
        Check("status lists the 3D objects", Said("3D objects: diamond yes, icon yes, name yes, distance yes, name edge yes, distance edge yes, arrow yes."), AllChat);
        Check("status shows the picture files", Said("bang.png found, question.png found, diamond.png found, bang_green.png found, bang_gray.png found, question_green.png found, question_gray.png found, diamond_green.png found, diamond_gray.png found."), AllChat);
        // a fresh start tries the pictures again
        D3D.FailIconFile = false;
        core.Type("/wp clear");
        core.Type("/wp Emily Yarow");
        Frames(300);
        Check("pictures work again after a fresh start", Kinds() == Whole, Kinds());
        Chat.Clear();
        core.Type("/wp status");
        Check("status: where each came from", Said("[WP] Diamond: picture.") && Said("[WP] Icon: picture bang.png."), AllChat);

        // no icon of any kind: give up on the icon after 3 tries, keep the rest
        core.Type("/wp clear");
        D3D.FailIconFile = true;
        D3D.FailIconGame = true;
        int before = D3D.Made.Count;
        Chat.Clear();
        core.Type("/wp Emily Yarow");
        Frames(2000);
        Check("no icon at all: the rest still shows", Kinds() == "arrow,cube,edge,edge,text,text", Kinds());
        Check("and it didn't keep trying", D3D.Made.Count - before == 6, (D3D.Made.Count - before).ToString());
        Check("nothing said in chat about it", !Said("Can't draw"));
        Chat.Clear();
        core.Type("/wp status");
        Check("status: icon gave up", Said("icon no (gave up: no such icon)"), AllChat);
        D3D.FailIconFile = false; D3D.FailIconGame = false;
        core.Type("/wp clear");
        core.Type("/wp Emily Yarow");
        Frames(300);
        Check("works again after a fresh start", Kinds() == Whole, Kinds());

        // text can't be made: both lines give up, the rest stays
        core.Type("/wp clear");
        D3D.FailText = true;
        before = D3D.Made.Count;
        core.Type("/wp Emily Yarow");
        Frames(1500);
        Check("no text: icon, diamond, arrow still there", Kinds() == "arrow,pic:bang,pic:diamond", Kinds());
        Check("three tries per line, no dark copy without its line, then quiet", D3D.Made.Count - before == 3, (D3D.Made.Count - before).ToString());
        D3D.FailText = false;

        // the lines themselves can't be finished, though their dark copies could: a dark copy never stands alone
        core.Type("/wp clear");
        D3D.RefuseColor = LabelColor;
        before = D3D.Made.Count;
        core.Type("/wp Emily Yarow");
        Frames(1500);
        Check("lines fail, dark copies wouldn't: no black words on their own", Kinds() == "arrow,pic:bang,pic:diamond", Kinds());
        bool leak = false;
        for (int i = before; i < D3D.Made.Count; i++) if (D3D.Made[i].Kind == "text3d" && !D3D.Made[i].Disposed) leak = true;
        Check("and the half-made lines were thrown away", !leak && D3D.Made.Count - before == 3 + 6, (D3D.Made.Count - before).ToString());
        D3D.RefuseColor = 0;

        // the arrow can't be made
        core.Type("/wp clear");
        D3D.FailPointer = true;
        core.Type("/wp Emily Yarow");
        Frames(1500);
        Check("no arrow: the marker itself is fine", Kinds() == "edge,edge,pic:bang,pic:diamond,text,text", Kinds());
        D3D.FailPointer = false;

        // a shape that can't be made doesn't matter while the diamond picture works
        core.Type("/wp clear");
        D3D.FailShape = true;
        Chat.Clear();
        core.Type("/wp Emily Yarow");
        Frames(1000);
        Check("no shapes, pictures fine: nothing wrong", Kinds() == Whole && !Said("Can't draw"), Kinds());

        // neither the diamond picture nor its stand-in: that's fatal for drawing. Say so once, leak nothing, keep the waypoint.
        core.Type("/wp clear");
        Chat.Clear();
        D3D.FailIconFile = true;
        core.Type("/wp Emily Yarow");
        Frames(3000);
        Check("no diamond of any kind: told once", CountSaid("Can't draw the marker: no shapes today") == 1, AllChat);
        Check("no diamond of any kind: nothing left behind", D3D.Live.Count == 0, Kinds());
        D3D.FailShape = false; D3D.FailIconFile = false;
        core.Type("/wp size 100");                                   // any setting change tries again
        Frames(300);
        Check("drawing resumes", Kinds() == Whole, Kinds());

        // every created object is either live or disposed exactly once
        int live = 0, disposed = 0;
        foreach (D3DObj o in D3D.Made) { if (o.Disposed) disposed++; else live++; }
        Check("no leaks so far", live == All && live + disposed == D3D.Made.Count);
    }

    // ============================================================================================
    static void TextChanges()
    {
        section = "text changes";
        // Changing the words of a text object was never tried in the game. Two ways it could go wrong, both survivable:
        // 1. Decal builds the new mesh from scratch (default color, not facing you, size 1)
        StandAt(0xBC9E0019, EmilyX, EmilyY - 300, EmilyZ);
        Frames(600);
        D3DObj dist = Distance();
        Check("starts right", dist != null && dist.Text == "300 m" && dist.ColorValue == LabelColor && dist.FacesCamera, dist == null ? "none" : dist.Text);
        D3D.SetTextResets = true;
        StandAt(0xBC9E0019, EmilyX, EmilyY - 250, EmilyZ);
        Frames(600);
        Check("new words", Distance() == dist && dist.Text == "250 m", dist.Text);
        D3DObj shade = Edges()[0];
        Check("its dark copy got the new words too, and is still black", shade.Text == "250 m" && shade.ColorValue == Black && shade.FacesCamera
            && Near(shade.ScaleValue, SizeAt(60, Engine.TextPerMeter), 0.01), shade.Text + " " + shade.ColorValue.ToString("X"));
        Check("still white, facing you and the right size after new words", dist.ColorValue == LabelColor && dist.FacesCamera
            && Near(dist.ScaleValue, SizeAt(60, Engine.TextPerMeter), 0.01), dist.ColorValue.ToString("X") + " " + dist.FacesCamera + " " + dist.ScaleValue);
        D3D.SetTextResets = false;

        // 2. Decal refuses to change the words at all: the line is made again with the new words, and never given up on
        D3D.FailSetText = true;
        int made = D3D.Made.Count;
        Chat.Clear();
        for (int i = 0; i < 625; i++)                                   // walk 10 s at 8 m/s
        {
            core.Actions.FakeY = EmilyY - 250 + i * 0.016 * 8;
            now += 16;
            core.Frame();
        }
        Frames(600);
        D3DObj now2 = Distance();
        Check("words can't be changed: the line is remade and shows the right distance", now2 != null && now2 != dist && now2.Text == "170 m" && now2.ColorValue == LabelColor,
            now2 == null ? "none" : now2.Text);
        Check("the old lines were disposed", dist.Disposed && shade.Disposed && D3D.Live.Count == All, Kinds());
        Check("its dark copy follows", Edges()[0].Text == "170 m" && Edges()[0].ColorValue == Black);
        // a line and its dark copy per change, 4 changes a second at most
        Check("remade no more than 4 times a second", D3D.Made.Count - made <= 90 && D3D.Made.Count - made >= 40, (D3D.Made.Count - made).ToString());
        Check("the name line was left alone", Name() != null && Name().Text == "Emily Yarow" && Name().SetTextCalls == 0);
        Check("and nothing was said about it", Chat.Count == 0, LastChat);
        core.Type("/wp status");
        Check("status explains it", Said("[WP] Label: Decal wouldn't change the words of a text object (can't change the text), so each change makes a new one."), AllChat);
        Check("only the first change ran into it", Distance().SetTextCalls == 0 && dist.SetTextCalls >= 2);
        D3D.FailSetText = false;
        StandAt(0xBC9E0019, EmilyX, EmilyY - 100, EmilyZ);
        Frames(600);
    }

    // ============================================================================================
    static void ResetsAndPortals()
    {
        section = "resets";
        // the objects go stale under us (what a lost device looks like from managed code)
        StandAt(0xBC9E0019, EmilyX, EmilyY - 100, EmilyZ);
        Frames(300);
        List<D3DObj> was = D3D.Live;
        foreach (D3DObj o in was) o.Stale = true;
        Chat.Clear();
        // a marker that stands still never touches its objects, so it can't notice: the game says so itself
        plugin.TestGraphicsReset();
        bool allGone = true;
        foreach (D3DObj o in was) if (!o.Disposed) allGone = false;
        Check("graphics reset: stale objects are dropped", allGone && D3D.Live.Count == 0);
        Frames(300);
        Check("and remade", Kinds() == Whole, Kinds());
        Check("without bothering the player", Chat.Count == 0, LastChat);

        // stale while moving: the first move throws, everything is dropped and made again
        was = D3D.Live;
        foreach (D3DObj o in was) o.Stale = true;
        StandAt(0xBC9E0019, EmilyX, EmilyY - 110, EmilyZ);
        Frames(600);
        allGone = true;
        foreach (D3DObj o in was) if (!o.Disposed) allGone = false;
        Check("stale objects found while moving are dropped", allGone);
        Check("and remade too", Kinds() == Whole && Chat.Count == 0, Kinds() + " " + LastChat);

        // portal: dropped while in portal space, remade after
        core.CharacterFilter.Portal(PortalEventType.EnterPortal);
        Check("portal: dropped", D3D.Live.Count == 0);
        int made = D3D.Made.Count;
        Frames(500);
        Check("portal: nothing made in portal space", D3D.Made.Count == made);
        core.CharacterFilter.Portal(PortalEventType.ExitPortal);
        Frames(500);
        Check("portal: remade on arrival", Kinds() == Whole, Kinds());

        // position can't be read for a moment: no exception, no objects harmed
        core.Actions.ThrowOnRead = true;
        Frames(300);
        core.Actions.ThrowOnRead = false;
        core.Actions.FakeLandcell = 0;                                // "not in the world"
        Frames(300);
        StandAt(0xBC9E0019, EmilyX, EmilyY - 100, EmilyZ);
        Frames(300);
        Check("survives unreadable position", D3D.Live.Count == All && !File.Exists(Path.Combine(dataDir, "errors.txt")));
    }

    // ============================================================================================
    static void TestRow()
    {
        section = "test row";
        Chat.Clear();
        core.Actions.FakeHeading = 0;
        core.Type("/wp test");
        Check("7 samples plus the marker", D3D.Live.Count == 7 + All, D3D.Live.Count.ToString());
        List<D3DObj> row = new List<D3DObj>();
        for (int i = D3D.Made.Count - 7; i < D3D.Made.Count; i++) row.Add(D3D.Made[i]);
        Check("1 and 2: the ! and ? pictures", row[0].Kind == "iconfile" && row[0].Arg == IconFile("bang") && row[1].Kind == "iconfile" && row[1].Arg == IconFile("question"));
        Check("3: the game's icon", row[2].Kind == "icongame" && row[2].Arg == "0x6006FD6");
        Check("4: the diamond picture, 5: the cube", row[3].Kind == "iconfile" && row[3].Arg == IconFile("diamond") && row[4].Kind == "shape" && row[4].Arg == "TiltedCube");
        Check("6: text above the row, in the label's color", row[5].Kind == "text3d" && row[5].Text == "Text 123" && row[5].Alt > row[0].Alt + 1.5f && row[5].ColorValue == LabelColor);
        Check("7: its dark copy: right (east), behind (north) and below", row[6].Kind == "text3d" && row[6].Text == "Text 123" && row[6].ColorValue == Black
            && row[6].Lng > row[5].Lng && row[6].Lat > row[5].Lat && row[6].Alt < row[5].Alt && row[6].ScaleValue == row[5].ScaleValue);
        Check("left to right, west to east when you face north", row[0].Lng < row[1].Lng && row[1].Lng < row[2].Lng && row[2].Lng < row[3].Lng && row[3].Lng < row[4].Lng);
        Check("all shown", row.TrueForAll(delegate(D3DObj o) { return o.VisibleValue && o.ScaleValue > 0.3f; }));
        Check("legend in chat", Said("Left to right: 1 the ! icon, 2 the ? icon") && Said("/wp status lists which ones Decal made."));
        core.Type("/wp status");
        Check("status lists the row", Said("Test row: 1 made, 2 made, 3 made, 4 made, 5 made, 6 made, 7 made."), LastChat);
        core.Type("/wp test off");
        Check("test off removes the 7", D3D.Live.Count == All);

        // some samples can't be made: the others still are, and status says which
        D3D.FailIconFile = true;
        Chat.Clear();
        core.Type("/wp test");
        Check("partial row", D3D.Live.Count == All + 4, D3D.Live.Count.ToString());
        core.Type("/wp status");
        Check("status names the failures", Said("Test row: 1 failed: can't load ") && Said(", 3 made, 4 failed: can't load ") && Said(", 5 made, 6 made, 7 made."), LastChat);
        D3D.FailIconFile = false;
        Frames(91000);
        Check("row goes away by itself after 90 s", D3D.Live.Count == All, D3D.Live.Count.ToString());
        Chat.Clear();
        core.Type("/wp status");
        Check("the notes stay for status", Said("Last test row: 1 failed"), AllChat);
    }

    // ============================================================================================
    static void Clicks()
    {
        section = "clicks";
        Chat.Clear();
        core.Type("/wp find blacksmith");
        string line = Chat[2];
        int a = line.IndexOf(":T") + 1, b = line.IndexOf('>', a);
        string payload = line.Substring(a, b - a);
        Chat.Clear();
        Check("our link is eaten", core.ClickLink(Engine.LinkId, payload));
        Check("and marks", Said("[WP] Marked "), LastChat);
        Chat.Clear();
        Check("a coordinate link is not eaten", !core.ClickLink(Engine.CoordLinkId, "24.9N, 48.5E"));
        Check("but marks the spot", Said("[WP] Marked Waypoint at 24.9N 48.5E (height unknown)."), LastChat);
        Check("someone else's link is left alone", !core.ClickLink(12345, "whatever") && Chat.Count == 1);

        // /wp sel reads the selected object from the world filter
        WorldObject crier = new WorldObject();
        crier.FakeName = "Town Crier"; crier.FakeLandblock = unchecked((int)0xBC9E0019); crier.FakePos = new Vector3Object(50, 60, 61);
        core.WorldFilter.Objects[777] = crier;
        core.Actions.FakeSelection = 777;
        core.Type("/wp sel");
        Check("sel marks the object", LastChat.StartsWith("[WP] Marked Town Crier at "), LastChat);
        core.Actions.FakeSelection = 999;
        core.Type("/wp sel");
        Check("sel: unknown object", LastChat == "[WP] Select something first.");
        core.WorldFilter.Throw = true;
        core.Type("/wp sel");
        Check("sel: world filter trouble is survived", LastChat == "[WP] Select something first.");
        core.WorldFilter.Throw = false;
        crier.FakeLandblock = 0;                                      // Decal doesn't always know an object's landblock
        core.Actions.FakeSelection = 777;
        core.Type("/wp sel");
        Check("sel: missing landblock falls back to yours", LastChat.StartsWith("[WP] Marked Town Crier at "), LastChat);
    }

    // ============================================================================================
    static void LogoffAndRestore()
    {
        section = "logoff";
        core.Type("/wp Emily Yarow");
        core.Type("/wp icon question");
        core.Type("/wp yards");
        Frames(2500);                                                  // settings are written within a couple of seconds
        string ini = Path.Combine(dataDir, "YourServer_YourCharacter.ini");
        Check("settings file per server and character", File.Exists(ini));
        string text = File.Exists(ini) ? File.ReadAllText(ini) : "";
        Check("settings written", text.Contains("Icon=question") && text.Contains("Yards=true") && text.Contains("LastTarget=Npc|Emily Yarow|Augmentation Trainer|BC9E0100|"), text);
        Check("the 2D text switch from 1.0 is gone from the file", !text.Contains("Text2D"));

        core.Type("/wp here Darkbeat");
        core.Type("/wp save");
        Check("saved places file per server", File.Exists(Path.Combine(dataDir, "YourServer_places.txt")));

        core.Type("/wp Emily Yarow");
        core.CharacterFilter.LogOut();
        Check("logoff: objects dropped", D3D.Live.Count == 0);
        int made = D3D.Made.Count;
        Frames(300);
        Check("logged off: nothing drawn", D3D.Made.Count == made);

        // a different character on the same server gets their own settings but the same saved places
        core.CharacterFilter.FakeName = "YourOtherCharacter";
        Chat.Clear();
        core.CharacterFilter.Login();
        Frames(300);
        Check("another character doesn't inherit the first one's waypoint", D3D.Live.Count == 0 && Chat.Count == 0, Kinds());
        core.Type("/wp darkbeat");
        Check("but finds the saved place", LastChat.StartsWith("[WP] Marked Darkbeat at "), LastChat);
        core.CharacterFilter.LogOut();

        // a settings file written by 1.0, with the two things 1.1 dropped
        File.WriteAllText(Path.Combine(dataDir, "YourServer_Oldfile.ini"),
            "# WaypointMarker settings\nShowIcon=true\nIcon=contract16\nText2D=true\nLastTarget=Npc|Emily Yarow|Augmentation Trainer|BC9E0100|9.52|108.19|70|1\n");
        core.CharacterFilter.FakeName = "Oldfile";
        Chat.Clear();
        core.CharacterFilter.Login();
        StandAt(0xBC9E0019, EmilyX, EmilyY - 100, EmilyZ);
        Frames(300);
        Check("a 1.0 settings file: contract16 draws the contract icon, Text2D is ignored", Kinds() == "arrow,edge,edge,game,pic:diamond,text,text" && Game().Arg == "0x6006FD6", Kinds());
        core.CharacterFilter.LogOut();

        // the first character logs back in: the waypoint is back, quietly, with its settings
        core.CharacterFilter.FakeName = "YourCharacter";
        Chat.Clear();
        core.CharacterFilter.Login();
        StandAt(0xBC9E0019, EmilyX, EmilyY - 100, EmilyZ);
        Frames(300);
        Check("waypoint restored without chat", Chat.Count == 0, LastChat);
        Check("drawn again with the ? icon", Kinds() == "arrow,edge,edge,pic:diamond,pic:question,text,text", Kinds());
        Check("yards restored", Distance() != null && Distance().Text == "109 yd" && Name().Text == "Emily Yarow", Distance() == null ? "" : Distance().Text);
        core.Type("/wp icon bang");
        core.Type("/wp meters");
    }

    // ============================================================================================
    static void Shutdown()
    {
        section = "shutdown";
        Frames(100);
        plugin.TestShutdown();
        Check("handlers removed", core.Handlers == 0 && plugin.TestGraphicsHandlers == 0, core.Handlers.ToString());
        Check("objects dropped", D3D.Live.Count == 0);
        Check("window disposed", ViewSystemSelector.Disposed == 1 && Window.IsDisposed);
        string text = File.ReadAllText(Path.Combine(dataDir, "YourServer_YourCharacter.ini"));
        Check("settings saved on the way out", text.Contains("Icon=bang") && text.Contains("Yards=false"), text);
        int made = D3D.Made.Count;
        core.Frame();
        Check("dead after shutdown", !core.Type("/wp status") && D3D.Made.Count == made);

        int live = 0;
        foreach (D3DObj o in D3D.Made) if (!o.Disposed) live++;
        Check("every 3D object ever made was disposed", live == 0, live + " of " + D3D.Made.Count);
        Check("no errors were logged in the whole session", !File.Exists(Path.Combine(dataDir, "errors.txt")),
            File.Exists(Path.Combine(dataDir, "errors.txt")) ? File.ReadAllText(Path.Combine(dataDir, "errors.txt")) : "");
    }

    // ============================================================================================
    static void MidSessionAndBrokenWindow()
    {
        section = "reload";
        // A picture on disk that isn't this version's (same length, other contents) and one that's missing:
        // both are put right when the plugin starts.
        byte[] good = File.ReadAllBytes(IconFile("bang"));
        byte[] other = (byte[])good.Clone();
        for (int i = 100; i < 200; i++) other[i] ^= 0x55;
        File.WriteAllBytes(IconFile("bang"), other);
        File.Delete(IconFile("diamond"));

        // the plugin is added while already in the game, and the window can't be made
        ViewSystemSelector.FailCreate = true;
        NewPlugin();
        core.CharacterFilter.FakeLoginStatus = 3;
        StandAt(0xBC9E0019, EmilyX, EmilyY - 100, EmilyZ);
        plugin.TestStartup();
        byte[] after = File.ReadAllBytes(IconFile("bang"));
        bool same = after.Length == good.Length;
        for (int i = 0; same && i < good.Length; i++) if (after[i] != good[i]) same = false;
        Check("a changed picture file is put back", same);
        Check("a missing picture file is written again", File.Exists(IconFile("diamond")));
        Frames(300);
        Check("loaded mid-session: waypoint restored and drawn right away", Kinds() == Whole, Kinds());
        Check("window failure is logged, not fatal", File.Exists(Path.Combine(dataDir, "errors.txt")) && File.ReadAllText(Path.Combine(dataDir, "errors.txt")).Contains("no window today"));
        Check("commands work without the window", core.Type("/wp status") && Said("[WP] WaypointMarker " + Engine.Version + "."));
        plugin.TestShutdown();
        Check("clean shutdown without a window", D3D.Live.Count == 0 && core.Handlers == 0);
        ViewSystemSelector.FailCreate = false;
    }

    // ============================================================================================
    static int nextObjectId = 0x70000000;

    /// <summary>Puts a game object into what Decal's world filter shows. Returns its id.</summary>
    static int AddObject(string name, ObjectClass kind, AcPos at)
    {
        WorldObject o = new WorldObject();
        o.FakeName = name;
        o.FakeClass = kind;
        o.FakeLandblock = unchecked((int)at.Cell);
        o.FakePos = new Vector3Object(at.X, at.Y, at.Z);
        int id = nextObjectId++;
        o.FakeId = id;
        core.WorldFilter.Objects[id] = o;
        return id;
    }

    static void StandAt(AcPos p) { StandAt(p.Cell, p.X, p.Y, p.Z); }

    /// <summary>Through portal space to somewhere else, then long enough for the plugin to see where you came out.</summary>
    static void PortalTo(AcPos lands)
    {
        core.CharacterFilter.Portal(PortalEventType.EnterPortal);
        Frames(200);
        StandAt(lands);
        core.CharacterFilter.Portal(PortalEventType.ExitPortal);
        Frames(700);
    }

    /// <summary>The fast routes through the real plugin: the game's chat, spell casts and deaths reach the engine, the
    /// portals Decal shows are found, what is learned is written under Documents, and none of it is eaten or thrown.</summary>
    static void RoutesSession()
    {
        section = "routes";
        string errors = Path.Combine(dataDir, "errors.txt");
        long errorBytes = File.Exists(errors) ? new FileInfo(errors).Length : 0;
        PlaceTable table;
        using (Stream res = typeof(PluginCore).Assembly.GetManifestResourceStream("WaypointMarker.places.tsv.gz")) table = PlaceTable.LoadGzip(res);
        AcPos holtburg = new AcPos(0xA9B40019, 84.0, 7.1, 94.0), emily = new AcPos(EmilyCell, EmilyX, EmilyY, EmilyZ);
        PortalLink toHub = null, toCrag = null;
        foreach (PortalLink k in table.Links)
        {
            if (k.Name == "Portal to Town Network" && k.FromZone == 0 && Geo.Distance2D(k.From, holtburg) < 200) toHub = k;
            if (k.Name == "Portal to Cragstone" && k.FromZone == table.Hub) toCrag = k;
        }
        Check("the table has Holtburg's portal and the Town Network's portal to Cragstone", toHub != null && toCrag != null);
        if (toHub == null || toCrag == null) return;

        NewPlugin();
        core.CharacterFilter.FakeName = "YourRoutesCharacter";
        core.CharacterFilter.FakeLevel = 126;
        core.CharacterFilter.FakeSkills.Run = 300;
        plugin.TestStartup();
        // before login the game's chat is none of the plugin's business
        StandAt(holtburg);
        Check("chat before login: left alone", !core.GameSays("You have attuned your spirit to this Lifestone. You will resurrect here after you die.") && Chat.Count == 0);
        core.CharacterFilter.Cast(Engine.SpellPortalRecall1, 0);
        core.CharacterFilter.Login();
        Frames(300);
        Check("a new character: nothing marked, nothing said", D3D.Live.Count == 0 && Chat.Count == 0, AllChat);
        int hubPortal = AddObject("Portal to Town Network", ObjectClass.Portal, toHub.From);
        int cragPortal = AddObject("Portal to Cragstone", ObjectClass.Portal, toCrag.From);
        AddObject("Royal Guard", ObjectClass.Npc, toHub.From.Offset(1, 0, 0));          // right next to the portal, and not one

        // ---- Emily Yarow from Holtburg
        Check("the command is eaten", core.Type("/wp Emily Yarow"));
        Frames(300);
        Check("the way is said", Said("[WP] Fastest way to Emily Yarow: about 1 min (running there: about 10 min).") && Said("[WP] 1. Run 86 m to Portal to Town Network at 42.3N 33.3E.")
            && Said("[WP] 2. In the Town Network, run 34 m to Portal to Cragstone.") && Said("[WP] 3. Run 255 m to Emily Yarow."), AllChat);
        Check("the marker's words are the step's", Kinds() == Whole && Name().Text == "Portal to Town Network" && Distance().Text == "86 m  (1 of 3)", Kinds() + " " + (Name() == null ? "" : Name().Text));
        Check("the arrow over your head is there", Arrow() != null);
        core.Type("/wp status");
        Check("status: who you are, as Decal says", Said("portals in play; you are level 126, running 10.6 m/s."), LastChat);

        // ---- the game's chat reaches the engine, and stays the game's
        int said = Chat.Count;
        Check("the attune line isn't eaten", !core.GameSays("You have attuned your spirit to this Lifestone. You will resurrect here after you die.\n"));
        Check("attuned: noted", Chat.Count == said + 1 && LastChat == "[WP] Noted: Lifestone recall lands at 42.1N 33.6E.", LastChat);
        Check("other chat is left alone", !core.GameSays("AnotherPlayer says, \"hello\"") && !core.GameSays("") && !core.GameSays("[WP] Noted: nothing") && Chat.Count == said + 1);
        Frames(2500);
        string ini = Path.Combine(dataDir, "YourServer_YourRoutesCharacter.ini");
        Check("the recall is in the character's settings file", File.Exists(ini) && File.ReadAllText(ini).Contains("Recall.ls=A9B40019 84 7.1 94") && File.ReadAllText(ini).Contains("Routes=true"),
            File.Exists(ini) ? File.ReadAllText(ini) : "no file");

        // ---- through Holtburg's portal: Decal's list of portals is looked at once, and let go of
        StandAt(toHub.From.Offset(0.5, 0, 0));
        core.Type("/wp npcs off");              // (1.12 looks at the NPCs around once a second: not what is counted here)
        Frames(200);
        int made = core.WorldFilter.CollectionsMade;
        PortalTo(toHub.To);
        Check("one look at the portals around, handed back", core.WorldFilter.CollectionsMade == made + 1 && core.WorldFilter.CollectionsDisposed == core.WorldFilter.CollectionsMade);
        Check("in the Town Network: the next step", LastChat == "[WP] Step 2 of 3: in the Town Network, run 34 m to Portal to Cragstone." && Name().Text == "Portal to Cragstone"
            && Distance().Text == "34 m  (2 of 3)", LastChat);

        // ---- this server has a portal the table doesn't: walked through once, it is learned and written down
        AcPos gate = toHub.To.Offset(6, 6, 0), lands = emily.Offset(0, -40, 0);
        lands.Cell = 0xBC9E0019;
        AddObject("Hub Gate", ObjectClass.Portal, gate);
        StandAt(gate.Offset(-0.5, 0, 0));
        Frames(200);
        PortalTo(lands);
        string notes = Path.Combine(dataDir, "YourServer_travel.txt");
        Check("a new portal is learned", Said("[WP] Learned a portal: Hub Gate in the Town Network lands at " + lands.MapText + ". Routes can use it now."), AllChat);
        Check("and written to the server's file", File.Exists(notes) && File.ReadAllText(notes).Contains("P\tHub Gate\t0007"), File.Exists(notes) ? File.ReadAllText(notes) : "no file");
        Check("40 m from Emily: the plain marker", Name().Text == "Emily Yarow" && Distance().Text == "40 m", Name().Text + " " + Distance().Text);

        // ---- a tie cast on a portal Decal shows: the recall that goes with it is noted
        core.CharacterFilter.FakeSpells.Add(Engine.SpellPortalRecall1);
        core.CharacterFilter.Cast(Engine.SpellPortalTie1, cragPortal);
        said = Chat.Count;
        Check("the tie line isn't eaten", !core.GameSays("You have successfully linked with the portal."));
        Check("tie: noted from the table, by where Decal says the portal stands", Chat.Count == said + 1 && LastChat == "[WP] Noted: Primary Portal Recall lands at " + toCrag.To.MapText + ".", LastChat);
        // the target isn't in Decal's list any more: nothing to go on, and no harm done
        core.WorldFilter.Objects.Remove(cragPortal);
        core.CharacterFilter.Cast(Engine.SpellPortalTie1, cragPortal);
        core.GameSays("You have successfully linked with the portal.");
        Check("tie on something Decal doesn't show", LastChat == "[WP] I can't tell where Primary Portal Recall leads now. Cast it once and I'll note where it lands.", LastChat);
        // ...so cast it: the landing says it
        core.CharacterFilter.Cast(Engine.SpellPortalRecall1, 0);
        Frames(3000);
        PortalTo(toCrag.To);
        Check("recall cast: noted from where you came out", LastChat == "[WP] Noted: Primary Portal Recall lands at " + toCrag.To.MapText + ".", LastChat);
        core.Type("/wp recalls");
        Check("/wp recalls: the spell is in the book Decal shows", Said("[WP] Primary Portal Recall lands at " + toCrag.To.MapText + ".") && Said("[WP] /ls lands at 42.1N 33.6E."), AllChat);

        // ---- dying next to a portal: the trip to the lifestone is nobody's doing
        core.Type("/wp clear");
        StandAt(toHub.From.Offset(0.5, 0, 0));
        Frames(200);
        said = Chat.Count;
        core.CharacterFilter.Die();
        PortalTo(holtburg.Offset(300, 0, 0));
        Check("death: nothing learned, nothing said", Chat.Count == said && !File.ReadAllText(notes).Contains("Portal to Town Network"), AllChat);

        // ---- a trip with no portal anywhere near (the nearest one Decal shows is 100 m off): nobody's doing
        StandAt(toHub.From.Offset(100, 0, 0));
        Frames(200);
        said = Chat.Count;
        PortalTo(emily.Offset(0, -3000, 0));
        Check("a trip from nowhere: the far portal isn't blamed", Chat.Count == said && !File.ReadAllText(notes).Contains("Portal to Town Network"), AllChat);

        // ---- Decal's world filter breaks: the trip still works out from the table, and nothing is thrown
        core.Type("/wp Emily Yarow");
        StandAt(toHub.From.Offset(0.5, 0, 0));
        Frames(700);
        Check("standing in the portal: the way says take it, and then the gate that was learned", Said("[WP] 1. Take Portal to Town Network at 42.3N 33.3E.")
            && Said("[WP] 2. In the Town Network, run 8 m to Hub Gate.") && Said("[WP] 3. Run 40 m to Emily Yarow."), AllChat);
        core.WorldFilter.Throw = true;
        PortalTo(toHub.To);
        core.WorldFilter.Throw = false;
        Check("world filter broken: carries on", Name() != null && Name().Text == "Hub Gate" && LastChat == "[WP] Step 2 of 3: in the Town Network, run 8 m to Hub Gate.", Name() == null ? "no marker" : Name().Text + " | " + LastChat);
        // Decal won't say who you are: level and speed fall back, no errors
        core.CharacterFilter.ThrowOnWho = true;
        core.CharacterFilter.FakeSkills.Throw = true;
        Frames(6000);
        core.Type("/wp status");
        Check("who you are can't be read: said, not thrown", Said("your level isn't known, running 10.0 m/s (a guess: your Run skill isn't known)"), LastChat);
        core.CharacterFilter.ThrowOnWho = false;
        core.CharacterFilter.FakeSkills.Throw = false;
        Check("no errors were logged in all of that", (File.Exists(errors) ? new FileInfo(errors).Length : 0) == errorBytes,
            File.Exists(errors) ? File.ReadAllText(errors).Substring((int)errorBytes) : "");

        // ---- another character on the same server: its own recalls, the same portals
        core.CharacterFilter.LogOut();
        Check("recalls saved at logoff", File.ReadAllText(ini).Contains("Recall.48=") && File.ReadAllText(ini).Contains("Recall.ls="), File.ReadAllText(ini));
        core.CharacterFilter.FakeName = "YourOtherRoutesCharacter";
        Chat.Clear();
        StandAt(holtburg);
        core.CharacterFilter.Login();
        Frames(300);
        core.Type("/wp recalls");
        Check("the other character has no recalls noted", Said("[WP] /ls: not seen yet."), AllChat);
        core.Type("/wp portals");
        Check("but knows the server's portal", Said("[WP] 1. Hub Gate in the Town Network, lands at " + lands.MapText + "."), AllChat);
        core.Type("/wp status");
        Check("status counts it", Said("(1 seen on this server, 0 skipped)"), LastChat);
        // a recall line about the other character is not about this one
        core.GameSays("YourRoutesCharacter is recalling to the lifestone.");
        PortalTo(emily.Offset(0, -900, 0));
        Check("someone else's /ls teaches nothing", !Said("Noted:"), AllChat);
        core.GameSays("YourOtherRoutesCharacter is recalling to the lifestone.");
        PortalTo(holtburg);
        Check("your own does", LastChat == "[WP] Noted: Lifestone recall lands at 42.1N 33.6E.", LastChat);

        plugin.TestShutdown();
        Check("clean shutdown", D3D.Live.Count == 0 && core.Handlers == 0 && plugin.TestGraphicsHandlers == 0, core.Handlers.ToString());
        // after shutdown the game's events reach nobody
        core.GameSays("YourOtherRoutesCharacter is recalling to the lifestone.");
        core.CharacterFilter.Cast(Engine.SpellPortalRecall1, 0);
        core.CharacterFilter.Die();
        Check("no errors logged by the routes session", (File.Exists(errors) ? new FileInfo(errors).Length : 0) == errorBytes);
    }

    // ============================================================================================
    static WorldObject Carry(string name, int type, int stack)
    {
        WorldObject o = new WorldObject();
        o.FakeName = name;
        o.FakeType = type;
        o.FakeStack = stack;
        core.WorldFilter.Inventory.Add(o);
        return o;
    }

    /// <summary>A quest through the real plugin: the table out of the DLL, the game's chat, what Decal says you carry.</summary>
    static void QuestsSession()
    {
        section = "quests";
        string errors = Path.Combine(dataDir, "errors.txt");
        long errorBytes = File.Exists(errors) ? new FileInfo(errors).Length : 0;
        QuestTable quests;
        using (Stream res = typeof(PluginCore).Assembly.GetManifestResourceStream("WaypointMarker.quests.tsv.gz")) quests = QuestTable.LoadGzip(res);
        Quest polar = quests.ByName("Polar Ursuin kill task (Mariabella Varanese)");
        int total;
        List<QuestHit> fangs = quests.Find("ursuin fang for gillian", 5, out total);
        Check("the table in the DLL has the quests this session walks", polar != null && total == 1);
        if (polar == null || total != 1) return;
        Quest fang = fangs[0].Quest;
        AcPos her = polar.Steps[0].Spots[0].Pos;

        NewPlugin();
        core.CharacterFilter.FakeName = "YourQuestsCharacter";
        core.CharacterFilter.FakeLevel = 60;
        core.CharacterFilter.FakeSkills.Run = 300;
        plugin.TestStartup();
        StandAt(her.Offset(40, 0, 0));
        core.CharacterFilter.Login();
        Frames(300);
        Check("a new character: no quest, nothing said", Chat.Count == 0, AllChat);

        // ---- what Decal says you carry
        Check("an empty pack", plugin.CountItem(9261, "Ursuin Fang") == 0);
        Carry("Ursuin Fang", 9261, 0);
        Carry("Pyreal", 273, 2500);
        Carry("Ursuin Fang", 9261, 3);
        Carry("Ursuin Fang", 70001, 0).FakeStackKnown = true;           // a server's own copy: the same name, another id; a stack count of 0
        Carry("Rock", 0, 0);                                            // something Decal has no class id for
        int made = core.WorldFilter.CollectionsMade;
        Check("counted by class id and by name, stacks and all", plugin.CountItem(9261, "Ursuin Fang") == 5, plugin.CountItem(9261, "Ursuin Fang").ToString());
        Check("by id alone", plugin.CountItem(9261, "") == 4 && plugin.CountItem(273, null) == 2500);
        Check("by name alone, any case", plugin.CountItem(0, "ursuin fang") == 5 && plugin.CountItem(0, "") == 0 && plugin.CountItem(0, "Pebble") == 0,
              plugin.CountItem(0, "ursuin fang") + " " + plugin.CountItem(0, "") + " " + plugin.CountItem(0, "Pebble"));
        Check("something you don't have", plugin.CountItem(12345, "Nothing") == 0);
        Check("what Decal lends is handed back", core.WorldFilter.CollectionsMade >= made + 6 && core.WorldFilter.CollectionsDisposed == core.WorldFilter.CollectionsMade);
        core.WorldFilter.Throw = true;
        Check("Decal's list failing counts as nothing", plugin.CountItem(9261, "Ursuin Fang") == 0);
        core.WorldFilter.Throw = false;
        core.WorldFilter.Inventory.Clear();

        // ---- a kill task
        Check("the command is eaten", core.Type("/wp quest polar ursuin kill"));
        Frames(300);
        Check("the quest is said", Said("[WP] Quest: Polar Ursuin kill task (Mariabella Varanese). Level 50+. Reward: 22,500,000 xp; a title; Polar Ursuin Pounder Plaque. Again after 20 hours.")
            && Said("[WP] 1. Talk to Mariabella Varanese to start") && Said("[WP] 2. Kill 25 Polar Ursuin") && Said("[WP] 3. Go back to Mariabella Varanese"), AllChat);
        Check("the marker's words are the step's", Kinds() == Whole && Name().Text == "Talk to Mariabella Varanese to start", Kinds() + " " + (Name() == null ? "" : Name().Text));
        int said = Chat.Count;
        Check("the game's line stays the game's", !core.GameSays("Mariabella Varanese tells you, \"So, you wish to prove your hunting prowess? Well then.\"\n"));
        Frames(300);
        Check("her answer moves the quest on", Chat.Count > said && Said("[WP] Step 2 of 3: Kill 25 Polar Ursuin. Around "), AllChat);
        core.GameSays("You have killed 7 Polar Ursuins! You must kill 25 to complete your task.\n");
        Frames(400);
        Check("the count is on the marker", Name() != null && Name().Text == "Kill 25 Polar Ursuin (7 of 25)", Name() == null ? "" : Name().Text);
        core.Type("/wp status");
        Check("status has the quest", Said("[WP] Quest: Polar Ursuin kill task (Mariabella Varanese), step 2 of 3 (Kill 25 Polar Ursuin (7 of 25)). "), LastChat);

        // ---- settings: the quest outlives a relog
        Frames(2500);
        string ini = Path.Combine(dataDir, "YourServer_YourQuestsCharacter.ini");
        string text = File.Exists(ini) ? File.ReadAllText(ini) : "";
        Check("the quest is in the settings file", text.Contains("Quest=Polar Ursuin kill task (Mariabella Varanese)|1|1"), text);
        core.CharacterFilter.LogOut();
        Chat.Clear();
        core.CharacterFilter.Login();
        Frames(300);
        Check("back after a relog, with one line", Chat.Count == 1 && Said("[WP] Step 2 of 3: Kill 25 Polar Ursuin. Around "), AllChat);
        core.GameSays("You have killed 25 Polar Ursuins! Your task is complete!\n");
        Frames(300);
        Check("the task done: back to her", Said("[WP] Task complete.") && Said("[WP] Step 3 of 3: Go back to Mariabella Varanese."), AllChat);
        core.GameSays("Mariabella Varanese tells you, \"Excellent work, friend! You have slain many of the terrible beasts! Allow me to reward you!\"\n");
        Frames(300);
        Check("her thanks end it, and the marker goes", Said("[WP] That was the last step of Polar Ursuin kill task (Mariabella Varanese).") && D3D.Live.Count == 0, AllChat);

        // ---- a hand-in: the pack ticks the first step off
        Chat.Clear();
        core.Type("/wp quest ursuin fang for gillian");
        Frames(1500);
        Check("a hand-in starts on the loot step", Said("[WP] Step 1 of 2: Loot Ursuin Fang from "), AllChat);
        Carry("Ursuin Fang", 9261, 0);
        Frames(1500);
        Check("the fang in your pack moves it on", Said("[WP] Got Ursuin Fang.") && Said("[WP] Step 2 of 2: Give Ursuin Fang to Gillian the Poacher."), AllChat);
        core.GameSays("You give Gillian the Poacher Ursuin Fang.\n");
        Check("giving it ends the quest", Said("[WP] That was the last step of " + fang.Name + "."), AllChat);
        core.WorldFilter.Throw = true;
        core.Type("/wp quest ursuin fang for gillian");
        Frames(1500);
        Check("Decal's list failing: the step waits", !Said("[WP] Got Ursuin Fang.") || Chat.Count > 0);
        core.WorldFilter.Throw = false;
        core.Type("/wp quest stop");
        Frames(2500);
        text = File.Exists(ini) ? File.ReadAllText(ini) : "";
        Check("a dropped quest leaves the settings file", text.Contains("Quest=\n") || text.Contains("Quest=\r\n") || text.EndsWith("Quest="), text);

        // ---- 1.5.1, the case 1.5 got wrong: a quest picked, something else marked, that cleared, and Clear had nothing more to say
        Chat.Clear();
        core.Type("/wp quest Rynthid Crystal kill task (Lohrn)");
        Frames(600);
        core.Type("/wp assessment chamber");
        Frames(600);
        Check("(the quest waits while your own mark is up)", Said("[WP] Your quest is on hold: Rynthid Crystal kill task (Lohrn).") && Said("[WP] Marked Assessment Chamber"), AllChat);
        core.Type("/wp clear");
        Frames(300);
        Check("clear takes your mark and names the quest still on hold",
              Said("[WP] Cleared. Still on hold: Rynthid Crystal kill task (Lohrn). /wp clear again drops it, /wp quest brings its marker back."), AllChat);
        core.Type("/wp clear");
        Frames(2500);
        Check("clear again drops the quest", Said("[WP] Dropped the quest Rynthid Crystal kill task (Lohrn).") && !Said("Nothing was marked"), AllChat);
        text = File.Exists(ini) ? File.ReadAllText(ini) : "";
        Check("and it is out of the settings file", text.Contains("Quest=\n") || text.Contains("Quest=\r\n") || text.EndsWith("Quest="), text);

        // ---- 1.10: a quest written down by hand, from Lanaith to Dark Isle, through the real plugin: what Decal hands
        // over (chat with two lines in one, the pack, portal space) is all it goes by, and nothing is sent anywhere
        {
            Quest isle = quests.ByName("Dark Isle Flagging");
            Check("1.10, the table in the DLL has Dark Isle Flagging, six steps", isle != null && isle.Steps.Length == 6);
            if (isle != null && isle.Steps.Length == 6)
            {
                int sent = core.Actions.Parsed.Count;
                Chat.Clear();
                core.Type("/wp quest dark isle flagging");
                Frames(1500);
                Check("...it starts by its name; this character is told it is too low for it", Said("[WP] Quest: Dark Isle Flagging. Level 150+ (you're 60). Reward: use of the Dark Isle portal at 75.8N 70.2E. Once per character.")
                    && Said("[WP] Step 1 of 6: Talk to Lanaith. At 70.4N 50.5E, "), AllChat);
                Check("...the window has the quest and its step", Window != null && Window.Label("lblQuest").Text == "Dark Isle Flagging"
                    && Window.Label("lblQuestStep").Text == "1 of 6: Talk to Lanaith", Window == null ? "" : Window.Label("lblQuest").Text + " / " + Window.Label("lblQuestStep").Text);
                Check("...her line stays the game's", !core.GameSays("Lanaith tells you, \"As was promised, my Master has opened the path to the Dark Isle.\"\n"));
                Frames(300);
                Check("...and moves the quest on to the nest's portal", Said("[WP] Step 2 of 6: Go through Deep Mukkir Nest (on Vissidal Island, which the Gateway to the Deep quest opens to you). At 81.0N 59.3E, "), AllChat);
                StandAt(isle.Steps[1].Spots[0].Pos.Offset(1, 0, 0));
                Frames(300);
                PortalTo(new AcPos(0x005405C3, 59.9, -413.7, 0));
                Check("...through it: the guardian and its key, inside", Said("[WP] Step 3 of 6: Loot Locked Gate Key from Fanatical Mukkir Ward Guardian. Inside Deep Mukkir Nest, "), AllChat);
                Carry("Locked Gate Key", 33541, 0);
                Frames(1500);
                Check("...the key in the pack: the gate", Said("[WP] Got Locked Gate Key.") && Said("[WP] Step 4 of 6: Unlock Locked Gate with Locked Gate Key. Inside Deep Mukkir Nest, "), AllChat);
                core.WorldFilter.Inventory.Clear();
                core.GameSays("The Locked Gate has been unlocked.\nYour key is used up.\n");
                Frames(300);
                Check("...the server's line about the lock: the spire", Said("[WP] Step 5 of 6: Kill Dark Crystal Spire. Inside Deep Mukkir Nest, "), AllChat);
                Check("...and the window has the step", Window != null && Window.Label("lblQuestStep").Text == "5 of 6: Kill Dark Crystal Spire", Window == null ? "" : Window.Label("lblQuestStep").Text);
                StandAt(isle.Steps[5].Spots[0].Pos.Offset(0.5, 0, 0));
                Frames(300);
                PortalTo(new AcPos(0xC8E9000B, 38, 60, 0.3));
                Check("...the Gateway used: the kill is ticked off with it, the quest is done, the marker gone",
                    Said("[WP] Through the portal: steps 5 and 6 are done. That was the last step of Dark Isle Flagging.") && D3D.Live.Count == 0, AllChat);
                Check("...and nothing went to the server for any of it", core.Actions.Parsed.Count == sent, (core.Actions.Parsed.Count - sent).ToString());
            }
        }

        // ---- 1.12: the NPCs around you, through the real plugin and drawer: Decal's lists of NPCs and vendors and of
        // what you carry are all it goes by, and nothing is sent anywhere
        {
            int sent = core.Actions.Parsed.Count;
            core.Type("/wp quest clear");
            core.Type("/wp clear");
            core.WorldFilter.Inventory.Clear();
            StandAt(her.Offset(0, -25, 0));
            int who = AddObject("Mariabella Varanese", ObjectClass.Npc, her);
            int other = AddObject("Mariabella Varanese", ObjectClass.Npc, her.Offset(40, 0, 0));        // somebody else of that name, 40 m from where she stands
            int beast = AddObject("Mariabella Varanese", ObjectClass.Monster, her.Offset(3, 0, 0));    // a monster of that name
            int nobody = AddObject("Townsperson", ObjectClass.Npc, her.Offset(-4, 0, 0));
            int lists = core.WorldFilter.CollectionsMade;
            Chat.Clear();
            Frames(1500);
            Check("1.12, nothing marked: the ! over the NPC who has a kill task for you (level 60: a match), and over nobody else", Kinds() == "pic:bang"
                && OverHead(Shown("pic:bang"), her) != null, Kinds());
            Check("...Decal's lists are handed back, chat says once what the icons are, nothing went to the server", core.WorldFilter.CollectionsMade > lists
                && core.WorldFilter.CollectionsDisposed == core.WorldFilter.CollectionsMade && Chat.Count == 1
                && Chat[0].StartsWith("[WP] NPCs around you: a ! over one with a quest you can take", StringComparison.Ordinal) && core.Actions.Parsed.Count == sent, AllChat);
            D3DObj mark = Pic("bang");
            double away = Math.Sqrt(25 * 25 + 0.7 * 0.7), size = (away + Engine.CameraBack) * Engine.NpcIconPerMeter;
            Check("...the icon stands over her head, a little smaller than the marker's own", mark != null && Math.Abs(mark.ScaleValue - size) < 1e-3
                && Math.Abs(mark.Alt - (her.Z + Engine.Hover + size / 2)) < 1e-2 && mark.FacesCamera, mark == null ? "" : mark.ScaleValue + " " + mark.Alt);
            core.CharacterFilter.FakeLevel = 126;
            Frames(1200);
            Check("at level 126 her ! is green (the task is sized for level 107), a new picture in the same place", Kinds() == "pic:bang_green" && mark.Disposed
                && OverHead(Shown("pic:bang_green"), her) != null, Kinds());
            core.CharacterFilter.FakeLevel = 160;
            Frames(1200);
            Check("at level 160 it is gray", Kinds() == "pic:bang_gray", Kinds());
            core.CharacterFilter.FakeLevel = 49;
            Frames(1200);
            Check("at level 49 there is none: she asks for level 50", D3D.Live.Count == 0, Kinds());
            core.CharacterFilter.FakeLevel = 60;
            Frames(1200);
            Chat.Clear();
            core.Type("/wp status");
            Check("status counts them, says the quest list hasn't been read, and what Decal shows", Said("[WP] NPCs around you: 3, 1 with a quest for you (!), 0 waiting for you (?). A quest one of them hands you is shown in chat with a link that starts it (/wp autostart on starts it for you). Your quest list hasn't been read yet")
                && Said("[WP] NPC icons: 1 showing."), AllChat);

            // a marker of your own at the same time; and her own quest followed: one icon over her, the marker's
            core.Type("/wp here");
            StandAt(her.Offset(0, -35, 0));
            Frames(1200);
            Check("a waypoint of your own: the marker with its parts, and her ! besides", Kinds() == "arrow,edge,edge,pic:bang,pic:bang,pic:diamond,text,text"
                && OverHead(Shown("pic:bang"), her) != null, Kinds());
            core.CharacterFilter.FakeLevel = 126;
            Frames(1200);
            Chat.Clear();
            core.Type("/wp status");
            Check("...at level 126 hers is green beside the marker's own; what status says of the icon is about the marker's",
                Kinds() == "arrow,edge,edge,pic:bang,pic:bang_green,pic:diamond,text,text" && Said("[WP] Icon: picture bang.png.") && Said("[WP] NPC icons: 1 showing."), Kinds() + " / " + AllChat);
            core.CharacterFilter.FakeLevel = 60;
            Frames(1200);
            {
                // an NPC's icon goes bad while the marker shows: that icon alone is made again
                D3DObj hers = OverHead(Shown("pic:bang"), her), spot = Pic("diamond");
                int before = D3D.Made.Count;
                if (hers != null) hers.Stale = true;
                core.Type("/wp size 110");
                Frames(300);
                Check("her icon's 3D object goes stale while the marker shows: it alone is made again, the marker's parts are the objects they were", hers != null && hers.Disposed
                    && spot != null && !spot.Disposed && Pic("diamond") == spot && D3D.Made.Count == before + 1 && OverHead(Shown("pic:bang"), her) != null, (D3D.Made.Count - before) + " made");
                core.Type("/wp size 100");
                // a second NPC that is hers by name and place (two stand-ins of one NPC, as a server may have): an icon each, each in its own place
                int twin = AddObject("Mariabella Varanese", ObjectClass.Npc, her.Offset(5, 0, 0));
                Frames(1300);
                Check("two NPCs with a quest for you: an icon over each of them, each over its own head", Shown("pic:bang").Count == 3
                    && OverHead(Shown("pic:bang"), her) != null && OverHead(Shown("pic:bang"), her.Offset(5, 0, 0)) != null, Kinds());
                core.WorldFilter.Objects.Remove(twin);
                Frames(1300);
                Check("(one of them gone: its icon with it)", Shown("pic:bang").Count == 2 && OverHead(Shown("pic:bang"), her.Offset(5, 0, 0)) == null, Kinds());
            }
            core.Type("/wp quest polar ursuin kill");
            Frames(1500);
            Check("her kill task followed: the marker stands on her with its own !, and she has no second icon", Kinds() == "arrow,edge,edge,pic:bang,pic:diamond,text,text"
                && Window.Label("lblQuestStep").Text == "1 of 3: Talk to Mariabella Varanese to start", Kinds() + " / " + Window.Label("lblQuestStep").Text);
            core.Type("/wp quest clear");
            core.Type("/wp clear");
            Frames(1200);
            Check("the quest dropped, nothing marked: her own ! alone again", Kinds() == "pic:bang", Kinds());

            // 1.15: she hands her task out: it is shown in chat, and a click on its name starts it. (1.14 started
            // it there and then; /wp autostart on still does.)
            {
                const string herWords = "Mariabella Varanese tells you, \"So, you wish to prove your hunting prowess? Well then.\"\n";
                const string herTask = ">Polar Ursuin kill task (Mariabella Varanese)</Tell>. Level 50+. XP: 22,500,000. Also: a title; Polar Ursuin Pounder Plaque. Again after 20 hours."
                    + " Step 2 of 3: Kill 25 Polar Ursuin. Click the name to start it.";
                int before = core.Actions.Parsed.Count;
                Chat.Clear();
                Check("what an NPC says is the game's line to show", !core.GameSays(herWords));
                Frames(300);
                string shown = Chat.Count > 0 ? Chat[0] : "";
                Check("she hands her task out: chat shows the quest, its name a link, with what it pays, and says how to have such quests start by themselves", Chat.Count == 1
                    && shown.StartsWith("[WP] Mariabella Varanese gave you a quest: <Tell:IIDString:" + Engine.LinkId + ":R", StringComparison.Ordinal)
                    && shown.EndsWith(herTask + " /wp autostart on: quests start by themselves.", StringComparison.Ordinal), AllChat);
                Check("...nothing starts and nothing is marked; her ! is gone; nothing went to the server", D3D.Live.Count == 0 && Window.Label("lblQuest").Text == "No quest"
                    && Window.Label("lblQuestStep").Text == "" && Window.Label("lblTarget").Text == "No waypoint" && core.Actions.Parsed.Count == before, Kinds() + " / " + Window.Label("lblQuest").Text);
                int from = shown.IndexOf(":R", StringComparison.Ordinal), to = from < 0 ? -1 : shown.IndexOf('>', from);
                string payload = to > from && from >= 0 ? shown.Substring(from + 1, to - from - 1) : "none";
                Chat.Clear();
                Check("a click on the quest's name in chat is the plugin's to take", core.ClickLink(Engine.LinkId, payload), payload);
                Frames(300);
                Check("...it starts the quest at its second step: chat has the quest as ever, the marker is the step's (a diamond: something to kill), the window has the step",
                    Chat.Count >= 5 && Chat[0].StartsWith("[WP] Quest: Polar Ursuin kill task (Mariabella Varanese). ", StringComparison.Ordinal) && Said("[WP] Step 2 of 3: Kill 25 Polar Ursuin. Around ")
                    && Kinds() == "arrow,edge,edge,pic:diamond,text,text" && Name() != null && Name().Text == "Kill 25 Polar Ursuin"
                    && Window.Label("lblQuestStep").Text == "2 of 3: Kill 25 Polar Ursuin" && core.Actions.Parsed.Count == before, AllChat + " / " + Kinds() + " / " + Window.Label("lblQuestStep").Text);
                core.Type("/wp quest clear");
                core.Type("/wp clear");
                Frames(1300);
                Check("the quest dropped: still no ! over her, she has handed it out", D3D.Live.Count == 0, Kinds());
                core.CharacterFilter.LogOut();
                core.CharacterFilter.Login();
                Frames(1500);
                Check("logged in again: her ! is back", Kinds() == "pic:bang", Kinds());

                // /wp autostart on: the way 1.14 came
                Chat.Clear();
                Check("the switch is a command of the plugin's", core.Type("/wp autostart on"));
                Check("/wp autostart on", Chat.Count == 1 && Chat[0] == "[WP] A quest that an NPC with a ! hands you starts by itself: the marker goes to its next step.", AllChat);
                Chat.Clear();
                core.GameSays(herWords);
                Frames(300);
                Check("on: her task starts at its second step, and chat says who gave it and how to switch that off",
                    Chat.Count >= 6 && Chat[0] == "[WP] Mariabella Varanese gave you a quest. /wp autostart off: quests wait until you start them."
                    && Chat[1].StartsWith("[WP] Quest: Polar Ursuin kill task (Mariabella Varanese). ", StringComparison.Ordinal) && Said("[WP] Step 2 of 3: Kill 25 Polar Ursuin. Around ")
                    && Kinds() == "arrow,edge,edge,pic:diamond,text,text" && Window.Label("lblQuestStep").Text == "2 of 3: Kill 25 Polar Ursuin" && core.Actions.Parsed.Count == before,
                    AllChat + " / " + Kinds());
                core.Type("/wp quest clear");
                core.Type("/wp clear");
                Frames(2500);
                string kept = Path.Combine(dataDir, "YourServer_YourQuestsCharacter.ini");
                Check("the switch is in the settings file, under a key of its own", File.Exists(kept) && File.ReadAllText(kept).Contains("AutoStartQuests=true")
                    && !File.ReadAllText(kept).Contains("AutoStart="), File.Exists(kept) ? File.ReadAllText(kept) : "no file");
                core.CharacterFilter.LogOut();
                core.CharacterFilter.Login();
                Frames(1500);
                Chat.Clear();
                core.GameSays(herWords);
                Frames(300);
                Check("...and still on after a relog", Chat.Count >= 6 && Chat[0].StartsWith("[WP] Mariabella Varanese gave you a quest. ", StringComparison.Ordinal)
                    && Window.Label("lblQuestStep").Text == "2 of 3: Kill 25 Polar Ursuin", AllChat);
                core.Type("/wp quest clear");
                core.Type("/wp clear");
                core.Type("/wp autostart off");
                Check("/wp autostart off", LastChat == "[WP] A quest that an NPC with a ! hands you is shown in chat with what it pays: click its name to start it.", LastChat);
                Frames(2500);
                Check("...kept as well", File.ReadAllText(kept).Contains("AutoStartQuests=false"), File.ReadAllText(kept));

                // a settings file from 1.14, which wrote "AutoStart=true" into every one of them: nobody chose that
                core.CharacterFilter.LogOut();
                File.WriteAllText(kept, File.ReadAllText(kept).Replace("AutoStartQuests=false", "AutoStart=true"));
                core.CharacterFilter.Login();
                Frames(1500);
                Chat.Clear();
                core.GameSays(herWords);
                Frames(300);
                Check("a settings file with the line 1.14 left in it: not read, so her quest is shown and not started", Chat.Count == 1
                    && Chat[0].StartsWith("[WP] Mariabella Varanese gave you a quest: <Tell:IIDString:", StringComparison.Ordinal) && Window.Label("lblQuestStep").Text == "" && D3D.Live.Count == 0, AllChat);
                core.Type("/wp size 110");
                core.Type("/wp size 100");
                Frames(2500);
                Check("...and the next time the settings are written, that line is gone", File.ReadAllText(kept).Contains("AutoStartQuests=false") && !File.ReadAllText(kept).Contains("AutoStart="),
                    File.ReadAllText(kept));
                core.CharacterFilter.LogOut();
                core.CharacterFilter.Login();
                Frames(1500);
                Check("(logged in again: her ! alone, nothing sent in all of this)", Kinds() == "pic:bang" && core.Actions.Parsed.Count == before, Kinds());
                Chat.Clear();
            }

            // an icon's 3D object goes bad; a picture that won't load
            mark = Pic("bang");
            int objects = D3D.Made.Count;
            if (mark != null) mark.Stale = true;
            core.Type("/wp size 110");
            Frames(300);
            Check("the icon's 3D object goes stale: it is thrown away and made again", mark != null && mark.Disposed && Kinds() == "pic:bang" && D3D.Made.Count == objects + 1, Kinds());
            core.Type("/wp size 100");
            D3D.FailIconFile = true;
            core.CharacterFilter.FakeLevel = 126;
            Frames(1200);
            Check("the green picture can't be loaded: the game's own quest icon stands in over her", Kinds() == "game", Kinds());
            Chat.Clear();
            core.Type("/wp status");
            Check("...and status still counts her", Said("[WP] NPC icons: 1 showing."), AllChat);
            D3D.FailIconFile = false;
            core.CharacterFilter.FakeLevel = 60;
            Frames(1200);
            Check("(level 60 again, pictures again: the ! as it comes)", Kinds() == "pic:bang", Kinds());

            // no icon can be made at all (no picture, and not the game's own icon either): three tries, then it is left alone
            D3D.FailIconFile = true;
            D3D.FailIconGame = true;
            core.CharacterFilter.FakeLevel = 126;
            int asked = D3D.IconFileCalls;
            Frames(1500);
            int tried = D3D.IconFileCalls - asked;
            Frames(1500);
            Chat.Clear();
            core.Type("/wp status");
            Check("her green ! can't be made in any way: tried three times, then left alone, and status says so", tried == 3 && D3D.IconFileCalls - asked == 3 && D3D.Live.Count == 0
                && Said("[WP] NPC icons: 0 showing, 1 couldn't be made (no such icon)."), tried + " / " + AllChat);
            int twin2 = AddObject("Mariabella Varanese", ObjectClass.Npc, her.Offset(5, 0, 0));
            Frames(1500);
            Check("(a second stand-in of hers walks up while nothing can be made: no icon for it either)", D3D.Live.Count == 0, Kinds());
            D3D.FailIconFile = false;
            D3D.FailIconGame = false;
            Frames(1500);
            Check("...also when it could be made again", D3D.Live.Count == 0, Kinds());
            core.WorldFilter.Objects.Remove(twin2);
            Frames(1300);
            twin2 = AddObject("Mariabella Varanese", ObjectClass.Npc, her.Offset(5, 0, 0));
            Frames(1300);
            Check("the second one goes and comes back: its place among the icons starts afresh, and its green ! is there; the first one's stays given up",
                Kinds() == "pic:bang_green" && OverHead(Shown("pic:bang_green"), her.Offset(5, 0, 0)) != null, Kinds());
            core.WorldFilter.Objects.Remove(twin2);
            core.WorldFilter.Objects.Remove(who);
            Frames(1300);
            who = AddObject("Mariabella Varanese", ObjectClass.Npc, her);
            Frames(1300);
            Check("she goes and comes back herself: the green ! over her", Kinds() == "pic:bang_green" && OverHead(Shown("pic:bang_green"), her) != null, Kinds());
            core.CharacterFilter.FakeLevel = 60;
            Frames(1200);

            // the switch
            Chat.Clear();
            core.Type("/wp npcs off");
            Frames(300);
            lists = core.WorldFilter.CollectionsMade;
            Frames(2500);
            Check("/wp npcs off: no 3D object left, and Decal isn't asked for its NPCs any more", D3D.Live.Count == 0 && core.WorldFilter.CollectionsMade == lists
                && Chat.Count == 1 && Chat[0] == "[WP] No icons over the NPCs around you.", AllChat);
            core.Type("/wp npcs on");
            Frames(300);
            Check("/wp npcs on: there again", Kinds() == "pic:bang", Kinds());

            // something in your pack that an NPC around you takes: a vendor, as Decal has some of them
            QuestStep give = fang.Steps[1];
            Check("(the hand-in in the DLL's table has a place)", give.Kind == 'G' && give.Spots.Length > 0 && give.Item == 9261);
            if (give.Spots.Length > 0)
            {
                AcPos taker = give.Spots[0].Pos;
                StandAt(taker.Offset(0, -15, 0));
                int crafter = AddObject(give.Spots[0].Name, ObjectClass.Vendor, taker);
                Frames(1500);
                string ask = "pic:" + Engine.QuestionFor(fang, 60), askHigh = "pic:" + Engine.QuestionFor(fang, 275);
                Check("at the NPC who takes Ursuin Fangs, with none in your pack: no ? over him", Shown(ask).Count == 0 && Kinds().IndexOf("pic:question", StringComparison.Ordinal) < 0, Kinds());
                Carry("Ursuin Fang", 9261, give.Need);
                lists = core.WorldFilter.CollectionsMade;
                Frames(1300);
                Check("with what he asks for in your pack: the ? over him, in the color of that quest's level against yours (" + ask + ")", Shown(ask).Count == 1
                    && OverHead(Shown(ask), taker) != null && core.WorldFilter.CollectionsDisposed == core.WorldFilter.CollectionsMade && core.WorldFilter.CollectionsMade > lists, Kinds());
                core.CharacterFilter.FakeLevel = 275;
                Frames(1300);
                Check("at level 275 it is the color that quest has for level 275 (" + askHigh + ": nothing on record about this one's level, so the ? as it comes)",
                    Shown(askHigh).Count == 1 && (fang.Level > 0 || askHigh == "pic:question"), Kinds() + " / level " + fang.Level);
                core.CharacterFilter.FakeLevel = 60;
                core.WorldFilter.Inventory.Clear();
                Frames(1300);
                Check("handed in (the pack is empty again): no ?", Kinds().IndexOf("pic:question", StringComparison.Ordinal) < 0, Kinds());
                Carry("Fang of an Ursuin", 9261, give.Need);        // a server's own name for it: the class id is what counts
                Frames(1300);
                Check("the same thing under another name: known by its class id", Shown(ask).Count == 1, Kinds());

                // Decal's world filter throws: the plugin answers "can't say" to both reads; one miss changes nothing,
                // after three the icons go and the asking stops
                core.WorldFilter.Throw = true;
                bool npcsRead = true, packRead = true;
                string threw = "";
                try { npcsRead = plugin.TryGetNpcs(new List<Creature>()); }
                catch (Exception ex) { threw += "TryGetNpcs: " + ex.Message + " "; }
                try { packRead = plugin.TryGetPack(new List<PackItem>()); }
                catch (Exception ex) { threw += "TryGetPack: " + ex.Message; }
                Check("Decal's world filter throws: the plugin answers \"can't say\" to both reads", !npcsRead && !packRead && threw.Length == 0, threw + " / " + npcsRead + " " + packRead);
                Chat.Clear();
                Frames(1300);
                Check("...a look that got no answer: the ? stays where it was, and nothing is said", Shown(ask).Count == 1 && Chat.Count == 0, Kinds() + " / " + AllChat);
                Frames(3000);
                lists = core.WorldFilter.CollectionsMade;
                core.WorldFilter.Throw = false;
                Frames(2500);
                Check("...after three of them: no icon, still nothing said, and Decal isn't asked again by itself", D3D.Live.Count == 0 && Chat.Count == 0
                    && core.WorldFilter.CollectionsMade == lists, Kinds() + " / " + AllChat + " / " + (core.WorldFilter.CollectionsMade - lists));
                core.Type("/wp status");
                Check("...status says so", Said("[WP] NPCs around you: not looked for after an error (the game didn't say which NPCs it shows); /wp npcs on tries again."), AllChat);
                Chat.Clear();
                core.Type("/wp npcs on");
                Frames(300);
                Check("/wp npcs on asks again: the ? is back", Shown(ask).Count == 1 && OverHead(Shown(ask), taker) != null, Kinds() + " / " + AllChat);

                // the NPCs as the plugin reads them for this: Decal's NPCs and vendors that have a name and a place,
                // and of each its id, its name and where it stands
                int nameless = AddObject("", ObjectClass.Npc, taker.Offset(2, 0, 0));
                int unnamed = AddObject(null, ObjectClass.Vendor, taker.Offset(4, 0, 0));
                int placeless = AddObject("Townsperson", ObjectClass.Npc, taker.Offset(6, 0, 0));
                core.WorldFilter.Objects[placeless].FakeLandblock = 0;      // one Decal has no place for
                List<Creature> around = new List<Creature>();
                bool looked = plugin.TryGetNpcs(around);
                Creature seenTaker = default(Creature), seenHer = default(Creature);
                foreach (Creature c in around)
                {
                    if (c.Id == crafter) seenTaker = c;
                    if (c.Id == who) seenHer = c;
                }
                Check("the NPCs in one read: the four with a name and a place (not the two without a name, the one without a place, or the monster)", looked && around.Count == 4
                    && !around.Exists(delegate(Creature c) { return c.Id == nameless || c.Id == unnamed || c.Id == placeless || c.Id == beast; })
                    && around.Exists(delegate(Creature c) { return c.Id == other; }) && around.Exists(delegate(Creature c) { return c.Id == nobody && c.Name == "Townsperson"; }),
                    around.Count.ToString());
                Check("...each with its id, its name and where it stands", seenTaker.Id == crafter && seenTaker.Name == give.Spots[0].Name && seenTaker.Pos.Cell == taker.Cell
                    && Math.Abs(seenTaker.Pos.X - taker.X) < 1e-6 && Math.Abs(seenTaker.Pos.Y - taker.Y) < 1e-6 && Math.Abs(seenTaker.Pos.Z - taker.Z) < 1e-6
                    && seenHer.Id == who && seenHer.Name == "Mariabella Varanese" && seenHer.Pos.Cell == her.Cell && Math.Abs(seenHer.Pos.X - her.X) < 1e-6
                    && Math.Abs(seenHer.Pos.Y - her.Y) < 1e-6 && core.WorldFilter.CollectionsDisposed == core.WorldFilter.CollectionsMade,
                    seenTaker.Name + " " + seenTaker.Pos.Cell.ToString("X8") + " / " + seenHer.Name + " " + seenHer.Pos.Cell.ToString("X8"));
                foreach (int id in new int[] { nameless, unnamed, placeless }) core.WorldFilter.Objects.Remove(id);

                core.WorldFilter.Inventory.Clear();
                // the pack as the plugin reads it for this: every thing or stack once, with its class id, its name and how many
                Carry("Ursuin Fang", 9261, 0);
                Carry("Pyreal", 273, 2500);
                Carry("Rock", 0, 3);
                Carry(null, 7, 1);                                          // a thing Decal has no name for
                Carry("Husk", 8, 0).FakeStackKnown = true;                  // a stack Decal says is of none
                List<PackItem> pack = new List<PackItem>();
                bool read = plugin.TryGetPack(pack);
                Check("the pack in one read: five entries; a stack of none is one thing, and a thing with no name has an empty one", read && pack.Count == 5
                    && pack[0].ClassId == 9261 && pack[0].Name == "Ursuin Fang" && pack[0].Count == 1
                    && pack[1].ClassId == 273 && pack[1].Count == 2500 && pack[2].ClassId == 0 && pack[2].Name == "Rock" && pack[2].Count == 3
                    && pack[3].ClassId == 7 && pack[3].Name == "" && pack[3].Count == 1 && pack[4].ClassId == 8 && pack[4].Name == "Husk" && pack[4].Count == 1
                    && core.WorldFilter.CollectionsDisposed == core.WorldFilter.CollectionsMade, pack.Count.ToString());
                core.WorldFilter.Inventory.Clear();
                Frames(1300);
                core.WorldFilter.Objects.Remove(crafter);
            }
            foreach (int id in new int[] { who, other, beast, nobody }) core.WorldFilter.Objects.Remove(id);
            Frames(1300);
            Check("nobody around any more: nothing is drawn, and nothing went to the server for any of it", D3D.Live.Count == 0 && core.Actions.Parsed.Count == sent, Kinds());
        }

        plugin.TestShutdown();
        Check("clean shutdown", D3D.Live.Count == 0 && core.Handlers == 0, core.Handlers.ToString());
        Check("no errors logged by the quests session", (File.Exists(errors) ? new FileInfo(errors).Length : 0) == errorBytes,
              File.Exists(errors) ? File.ReadAllText(errors) : "");
    }

    // ============================================================================================
    /// <summary>
    /// The window, through the real MainView.cs (1.6: until then the simulation only counted its refreshes).
    /// The controls are stand-ins that hold what the plugin puts in them and pass on what a player does.
    /// </summary>
    static void WindowSession()
    {
        section = "window";
        string errors = Path.Combine(dataDir, "errors.txt");
        long errorBytes = File.Exists(errors) ? new FileInfo(errors).Length : 0;
        NewPlugin();
        core.CharacterFilter.FakeName = "YourWindowCharacter";
        plugin.TestStartup();
        StandAt(0xBC9E0019, EmilyX, EmilyY - 100, EmilyZ);
        core.CharacterFilter.Login();
        Frames(300);
        FakeView w = Window;
        Check("the window is there, with every control the layout names", w != null && !w.IsDisposed && w.Controls == 57, w == null ? "none" : w.Controls.ToString());
        if (w == null) return;
        Check("its tabs", string.Join(", ", w.Book("nbMain").Labels.ToArray()) == "Main, Quests, Tracker, XP, Options" && w.Book("nbMain").ActiveTab == 0);
        Check("nothing marked: the Main tab says so", w.Label("lblTarget").Text == "No waypoint" && w.Label("lblDistance").Text == "");

        // ---- Main: find, click a row, Clear
        FakeList found = w.List("lstResults");
        Check("the places list has its three columns", found.ColCount == 3 && found.ColumnWidths[0] == WindowLayout.ColName && found.ColumnWidths[1] == WindowLayout.ColWhere
            && found.ColumnWidths[2] == WindowLayout.ColDist && found.RowCount == 0);
        w.Edit("txtFind").Type("Emily Yarow");
        Check("typing in the find box does nothing yet", found.RowCount == 0);
        w.Edit("txtFind").Enter();
        Check("Enter lists the matches: name and job, where, how far", found.RowCount == 1 && found.Line(0) == "Emily Yarow (Augmentation Trainer) | 24.9N 48.5E | 100 m",
            found.RowCount > 0 ? found.Line(0) : "no rows");
        Check("...and says nothing in chat", Chat.Count == 0, AllChat);
        w.Edit("txtFind").Type("yarow");
        w.Button("btnFind").Press();
        Check("the Find button does the same", found.RowCount == 1 && found.Line(0).StartsWith("Emily Yarow", StringComparison.Ordinal));
        found.ClickRow(0, 1);
        Frames(300);
        Check("a click on a row marks the place", Kinds() == Whole && w.Label("lblTarget").Text == "Emily Yarow (Augmentation Trainer)" && w.Label("lblDistance").Text == "100 m north",
            w.Label("lblTarget").Text + " / " + w.Label("lblDistance").Text);
        StandAt(0xBC9E0019, EmilyX, EmilyY - 60, EmilyZ);
        Frames(300);
        Check("the distance line follows you", w.Label("lblDistance").Text.StartsWith("60 m", StringComparison.Ordinal), w.Label("lblDistance").Text);
        w.Button("btnClear").Press();
        Frames(200);
        Check("Clear clears it", D3D.Live.Count == 0 && w.Label("lblTarget").Text == "No waypoint" && Said("[WP] Cleared."), LastChat);
        w.Button("btnHere").Press();
        Frames(200);
        Check("Mark here", w.Label("lblTarget").Text == "Here" && Kinds().Length > 0, w.Label("lblTarget").Text);
        w.Button("btnClear").Press();
        w.Button("btnSel").Press();
        Check("Mark selected with nothing selected", Said("[WP] Select something first."), LastChat);

        // ---- Options
        Check("the boxes show the settings", w.Box("chkIcon").Checked && w.Box("chkDiamond").Checked && w.Box("chkArrow").Checked && w.Box("chkLabel").Checked
            && !w.Box("chkYards").Checked && w.Box("chkClick").Checked && w.Box("chkRoutes").Checked && w.Box("chkTrackSend").Checked);
        Check("the icon list", w.Combo("cmbIcon").Count == 3 && w.Combo("cmbIcon").Selected == 0 && w.Combo("cmbIcon").Item(1).StartsWith("?", StringComparison.Ordinal));
        w.Box("chkDiamond").Tick();
        w.Box("chkYards").Tick();
        w.Combo("cmbIcon").Selected = 1;
        w.Button("btnBigger").Press();
        w.Button("btnBigger").Press();
        w.Button("btnSmaller").Press();
        Check("a box, the list and the size buttons show at once", w.Label("lblSize").Text == "Size: 125%" && !w.Box("chkDiamond").Checked && w.Box("chkYards").Checked);
        Frames(2200);
        string ini = File.ReadAllText(Path.Combine(dataDir, "YourServer_YourWindowCharacter.ini"));
        Check("...and are saved", ini.Contains("ShowDiamond=false") && ini.Contains("Yards=true") && ini.Contains("Icon=question") && ini.Contains("SizePercent=125"), ini);
        core.Type("/wp diamond on");
        core.Type("/wp meters");
        Check("a setting changed in chat shows in the window", w.Box("chkDiamond").Checked && !w.Box("chkYards").Checked);
        int mark = Chat.Count;
        w.Button("btnStatus").Press();
        Check("Status in chat", Chat.Count > mark + 4 && Said("[WP] Tracker: no list yet (Refresh, or type /myquests). Refresh sends /myquests."), LastChat);
        w.Button("btnTest").Press();
        Frames(100);
        Check("Show test row", D3D.Live.Count >= 5, D3D.Live.Count.ToString());
        core.Type("/wp test off");

        // ---- Quests: find, click a row, the step lines, the buttons
        FakeList quests = w.List("lstQuests");
        w.Edit("txtQuest").Type("ursuin fang for gillian");
        w.Edit("txtQuest").Enter();
        Check("the quest search lists quests: name, level and steps", quests.RowCount == 1 && quests.ColCount == 2 && quests.Rows[0].Cells[1].Text.IndexOf("step", StringComparison.Ordinal) > 0,
            quests.RowCount > 0 ? quests.Line(0) : "no rows");
        string questName = quests.RowCount > 0 ? quests.Rows[0].Cells[0].Text : "";
        w.Button("btnQuestFind").Press();
        Check("the Find button too", quests.RowCount == 1);
        quests.ClickRow(0, 0);
        Frames(300);
        Check("a click on a quest starts it: its name and step on the Quests tab", w.Label("lblQuest").Text == questName && w.Label("lblQuestStep").Text.StartsWith("1 of ", StringComparison.Ordinal),
            w.Label("lblQuest").Text + " / " + w.Label("lblQuestStep").Text);
        string first = w.Label("lblQuestStep").Text;
        w.Button("btnQuestNext").Press();
        Check("Next", w.Label("lblQuestStep").Text.StartsWith("2 of ", StringComparison.Ordinal), w.Label("lblQuestStep").Text);
        w.Button("btnQuestBack").Press();
        Check("Back", w.Label("lblQuestStep").Text == first, w.Label("lblQuestStep").Text);
        mark = Chat.Count;
        w.Button("btnQuestSteps").Press();
        Check("Steps lists them in chat", Chat.Count > mark + 1);
        w.Button("btnClear").Press();
        Check("Clear on the Main tab puts the quest on hold", w.Label("lblDistance").Text.StartsWith("Quest on hold (Clear drops it): ", StringComparison.Ordinal), w.Label("lblDistance").Text);
        w.Button("btnQuestResume").Press();
        Frames(200);
        Check("Resume brings its marker back", w.Label("lblQuestStep").Text == first && !w.Label("lblDistance").Text.StartsWith("Quest on hold", StringComparison.Ordinal), w.Label("lblDistance").Text);
        w.Button("btnQuestClear").Press();
        Check("Clear on the Quests tab drops the quest", w.Label("lblQuest").Text == "No quest" && w.Label("lblQuestStep").Text == "" && quests.RowCount == 1);
        w.Button("btnQuestClear").Press();
        Check("...and with none picked, empties the list", quests.RowCount == 0);

        plugin.TestShutdown();
        Check("the window goes with the plugin", w.IsDisposed);
        Check("nothing went wrong on the way", !File.Exists(errors) || new FileInfo(errors).Length == errorBytes,
            File.Exists(errors) ? File.ReadAllText(errors).Substring((int)errorBytes) : "");
    }

    // ============================================================================================
    /// <summary>
    /// The Favorites tab through the real plugin and the real window code (1.15): the box for a name, Save mark
    /// and Save here, the list and its Forget, the server's file of saved places, a second character, and what
    /// goes to the server in all of it: nothing.
    /// </summary>
    static void FavoritesSession()
    {
        section = "favorites";
        string errors = Path.Combine(dataDir, "errors.txt");
        long errorBytes = File.Exists(errors) ? new FileInfo(errors).Length : 0;
        string file = Path.Combine(dataDir, "YourOtherServer_places.txt");
        try
        {
            NewPlugin();
            core.CharacterFilter.FakeName = "YourFavoritesCharacter";
            core.CharacterFilter.FakeServer = "YourOtherServer";
            plugin.TestStartup();
            AcPos here = new AcPos(0xBC9E0019, EmilyX, EmilyY - 60, EmilyZ);
            StandAt(here);
            core.CharacterFilter.Login();
            Frames(300);
            FakeView w = Window;
            Check("the window is there", w != null && !w.IsDisposed);
            if (w == null) return;
            FakeNotebook top = w.Book("nbMain"), marks = w.Book("nbMark");
            FakeList favs = w.List("lstFav");
            FakeTextBox box = w.Edit("txtFav");
            FakeStaticText line = w.Label("lblFav");
            Check("the Main page has two tabs of its own, Find in front", string.Join(", ", marks.Labels.ToArray()) == "Find, Favorites" && marks.ActiveTab == 0 && top.ActiveTab == 0);
            Check("the favorites list has its four columns; it is empty, and nothing was put into it while its tab is closed", favs.ColCount == 4 && favs.ColumnWidths[0] == WindowLayout.ColFav
                && favs.ColumnWidths[1] == WindowLayout.ColFavWhere && favs.ColumnWidths[2] == WindowLayout.ColFavDist && favs.ColumnWidths[3] == WindowLayout.ColFavGo
                && favs.RowCount == 0 && favs.Added == 0 && favs.Clears == 0, favs.ColCount + " columns, " + favs.Added + " added");
            Check("the line under it says how to get a favorite; the two buttons", line.Text == Engine.FavNone && w.Button("btnFavMark").Text == "Save mark" && w.Button("btnFavHere").Text == "Save here",
                line.Text);
            Check("Find is open: the search box and its list show, Favorites doesn't; the marked spot's lines and the mark buttons are over both", w.List("lstResults").Showing
                && w.Edit("txtFind").Showing && !favs.Showing && !box.Showing && w.Label("lblTarget").Showing && w.Button("btnHere").Showing);
            marks.Open("Favorites");
            Check("Favorites opened: the other way round", favs.Showing && box.Showing && line.Showing && !w.List("lstResults").Showing && !w.Edit("txtFind").Showing
                && w.Label("lblTarget").Showing && w.Button("btnHere").Showing);

            // ---- Save here
            Chat.Clear();
            box.Type("Hunting Spot by the Bridge");
            Check("typing a name does nothing yet", favs.RowCount == 0 && !File.Exists(file));
            w.Button("btnFavHere").Press();
            Check("Save here keeps the spot you stand on under the name in the box: a row with the name, where it is, how far, and Forget in the buttons' color", favs.RowCount == 1
                && favs.Line(0) == "Hunting Spot by the Bridge | " + here.MapText + " | 0 m [Forget]" && Gold(favs, 0), favs.RowCount > 0 ? favs.Line(0) : "no rows");
            Check("...the box is emptied, the line says what was kept, nothing is said in chat, nothing is marked", box.Text == ""
                && line.Text == "Saved \"Hunting Spot by the Bridge\": the spot you stand on." && Chat.Count == 0 && w.Label("lblTarget").Text == "No waypoint" && D3D.Live.Count == 0, line.Text + " " + AllChat);
            Check("...and it is in this server's file of saved places", File.Exists(file) && File.ReadAllText(file).Contains("Hunting Spot by the Bridge\tBC9E0019\t"),
                File.Exists(file) ? File.ReadAllText(file) : "no file");
            w.Button("btnFavHere").Press();
            Check("Save here with an empty box: asks for a name", favs.RowCount == 1 && line.Text == "Type a name for this spot first.", line.Text);
            box.Type("Nothing yet");
            w.Button("btnFavMark").Press();
            Check("Save mark with nothing marked: says so, and the box keeps what you typed", favs.RowCount == 1 && box.Text == "Nothing yet"
                && line.Text == "Nothing is marked. Save here keeps the spot you stand on.", line.Text);

            // ---- Save mark, and Enter
            core.Type("/wp Emily Yarow");
            Frames(300);
            box.Type("Emily");
            box.Enter();
            Check("Enter in the box saves nothing: only the buttons do (a box that loses the keyboard says the same as one where Enter was pressed)", favs.RowCount == 1 && box.Text == "Emily",
                favs.RowCount + " rows, box: " + box.Text);
            box.Type("Emily");
            w.Edit("txtFind").Type("");
            Check("...nor a click into another box", favs.RowCount == 1 && box.Text == "Emily");
            w.Button("btnFavMark").Press();
            Check("Save mark: the marked place is kept under the name in the box", favs.RowCount == 2 && favs.Line(1) == "Emily | 24.9N 48.5E | 60 m [Forget]"
                && box.Text == "" && line.Text == "Saved \"Emily\": the marked spot.", (favs.RowCount > 1 ? favs.Line(1) : "one row") + " / " + line.Text);
            box.Type("Right here");
            w.Button("btnFavHere").Press();
            Check("with something marked, Save here still keeps the spot you stand on, under the name in the box: one row more, and it is 0 m away", favs.RowCount == 3
                && favs.Line(2) == "Right here | " + here.MapText + " | 0 m [Forget]" && box.Text == "" && line.Text == "Saved \"Right here\": the spot you stand on.",
                (favs.RowCount > 2 ? favs.Line(2) : "two rows") + " / " + line.Text);
            favs.ClickRow(2, Engine.FavGoColumn);
            favs.ClickRow(2, Engine.FavGoColumn);
            Check("(that one forgotten again)", favs.RowCount == 2 && line.Text == "Forgot \"Right here\".", line.Text);
            w.Button("btnFavMark").Press();
            Check("Save mark with an empty box: the marked place under the name it has", favs.RowCount == 3 && favs.Line(2) == "Emily Yarow | 24.9N 48.5E | 60 m [Forget]"
                && line.Text == "Saved \"Emily Yarow\": the marked spot.", (favs.RowCount > 2 ? favs.Line(2) : "two rows") + " / " + line.Text);
            Check("the marker stayed on what was marked", w.Label("lblTarget").Text == "Emily Yarow (Augmentation Trainer)" && w.Label("lblDistance").Text.StartsWith("60 m", StringComparison.Ordinal),
                w.Label("lblTarget").Text);

            // ---- the distances follow you, a cell at a time
            int clears = favs.Clears, nameSets = favs.Rows[1].Cells[0].Sets, distSets = favs.Rows[1].Cells[2].Sets, buttonSets = favs.Rows[1].Cells[3].Sets;
            StandAt(0xBC9E0019, EmilyX, EmilyY - 30, EmilyZ);
            Frames(1200);
            Check("you walk: the distances follow within a second", favs.Rows[0].Cells[2].Text == "30 m" && favs.Rows[1].Cells[2].Text == "30 m" && favs.Rows[2].Cells[2].Text == "30 m", favs.Line(0));
            Check("...written cell by cell: the list isn't emptied, and names and buttons aren't written again", favs.Clears == clears && favs.Rows[1].Cells[0].Sets == nameSets
                && favs.Rows[1].Cells[2].Sets == distSets + 1 && favs.Rows[1].Cells[3].Sets == buttonSets, (favs.Clears - clears) + " " + (favs.Rows[1].Cells[2].Sets - distSets));
            Frames(2500);
            Check("you stand still: nothing is written", favs.Rows[1].Cells[2].Sets == distSets + 1 && favs.Clears == clears);

            // ---- a click on a row marks it
            w.Button("btnClear").Press();
            Frames(200);
            Chat.Clear();
            favs.ClickRow(0, 0);
            Frames(300);
            Check("a click on a row marks it: the lines over the tabs have it, the marker is up, and chat says so like for any mark", w.Label("lblTarget").Text == "Hunting Spot by the Bridge"
                && w.Label("lblDistance").Text.StartsWith("30 m", StringComparison.Ordinal) && Kinds().Length > 0 && Said("[WP] Marked Hunting Spot by the Bridge"), w.Label("lblTarget").Text + " / " + AllChat);

            // ---- Forget asks first
            int whereBefore = favs.Rows[1].Cells[1].Sets, distBefore = favs.Rows[1].Cells[2].Sets;
            favs.ClickRow(1, Engine.FavGoColumn);
            Check("a click on Forget asks first: the button says Sure?, in the same color; the line says what a second click does; nothing is forgotten", favs.RowCount == 3
                && favs.Line(1) == "Emily | 24.9N 48.5E | 30 m [Sure?]" && Gold(favs, 1) && favs.Line(0).EndsWith("[Forget]", StringComparison.Ordinal)
                && line.Text == "Click Sure? to forget \"Emily\". A click anywhere else keeps it." && File.ReadAllText(file).Contains("Emily\t"), favs.Line(1) + " / " + line.Text);
            Check("...only that button was written: not the name, the place or the distance beside it", favs.Rows[1].Cells[3].Sets > buttonSets && favs.Rows[1].Cells[0].Sets == nameSets
                && favs.Rows[1].Cells[1].Sets == whereBefore && favs.Rows[1].Cells[2].Sets == distBefore && favs.Clears == clears);
            favs.ClickRow(2, 1);
            Frames(300);
            Check("a click on another row instead: that one is marked, and the question is off", favs.RowCount == 3 && favs.Line(1).EndsWith("[Forget]", StringComparison.Ordinal)
                && w.Label("lblTarget").Text == "Emily Yarow" && File.ReadAllText(file).Contains("Emily\t"), favs.Line(1) + " / " + w.Label("lblTarget").Text);
            favs.ClickRow(1, Engine.FavGoColumn);
            favs.ClickRow(1, Engine.FavGoColumn);
            Check("Forget, then Sure?: the row is gone, from the list and from the file", favs.RowCount == 2 && favs.Line(1).StartsWith("Emily Yarow | ", StringComparison.Ordinal)
                && line.Text == "Forgot \"Emily\"." && !File.ReadAllText(file).Contains("Emily\t") && File.ReadAllText(file).Contains("Emily Yarow\t"), line.Text);

            // ---- the same name again: the row is written anew where it changed, a cell at a time
            AcPos there = new AcPos(0xBC9E0019, EmilyX + 80, EmilyY - 30, EmilyZ);
            StandAt(there);
            Frames(1200);
            clears = favs.Clears;
            nameSets = favs.Rows[0].Cells[0].Sets;
            int whereSets = favs.Rows[0].Cells[1].Sets, otherSets = favs.Rows[1].Cells[0].Sets + favs.Rows[1].Cells[1].Sets;
            box.Type("HUNTING SPOT by the bridge");
            w.Button("btnFavHere").Press();
            Check("the same name again in other capitals, from somewhere else: no second row; the one row has the new name, the new place and the new distance", favs.RowCount == 2
                && here.MapText != there.MapText && favs.Line(0) == "HUNTING SPOT by the bridge | " + there.MapText + " | 0 m [Forget]"
                && line.Text == "Updated \"HUNTING SPOT by the bridge\": the spot you stand on." && box.Text == "", favs.Line(0) + " / " + line.Text);
            Check("...written where it changed: the list isn't emptied, and the other row's name and place are not written again", favs.Clears == clears
                && favs.Rows[0].Cells[0].Sets == nameSets + 1 && favs.Rows[0].Cells[1].Sets == whereSets + 1
                && favs.Rows[1].Cells[0].Sets + favs.Rows[1].Cells[1].Sets == otherSets, (favs.Rows[0].Cells[0].Sets - nameSets) + " " + (favs.Rows[0].Cells[1].Sets - whereSets));
            StandAt(here);
            box.Type("Hunting Spot by the Bridge");
            w.Button("btnFavHere").Press();
            Check("(and back: the name and the place it had)", favs.RowCount == 2 && favs.Line(0) == "Hunting Spot by the Bridge | " + here.MapText + " | 0 m [Forget]", favs.Line(0));

            // ---- the same places as the commands have; a list nobody looks at isn't filled
            Chat.Clear();
            core.Type("/wp places");
            Check("/wp places has them", Chat.Count == 1 && Chat[0].StartsWith("[WP] Saved places: ", StringComparison.Ordinal) && Chat[0].Contains(">Hunting Spot by the Bridge</Tell>")
                && Chat[0].Contains(">Emily Yarow</Tell>"), AllChat);
            core.Type("/wp favorites");
            Check("/wp favorites says the same", Chat.Count == 2 && Chat[1] == Chat[0], AllChat);
            marks.Open("Find");
            int added = favs.Added;
            core.Type("/wp save Second look");
            Frames(1200);
            Check("Find open: a place saved by command is not put into a list nobody looks at", favs.RowCount == 2 && favs.Added == added);
            marks.Open("Favorites");
            Check("...Favorites opened again: there it is, and the line says how many there are", favs.RowCount == 3 && favs.Line(2).StartsWith("Second look | ", StringComparison.Ordinal)
                && line.Text == "3 favorites, shared by your characters on this server. Click one to mark it.", line.Text);
            top.Open("Quests");
            added = favs.Added;
            core.Type("/wp forget second look");
            Frames(1200);
            Check("another page of the window open: the list is left as it was", favs.RowCount == 3 && favs.Added == added);
            top.Open("Main");
            Check("...back on Main, with Favorites still its open tab: up to date", favs.RowCount == 2 && marks.ActiveTab == 1);
            favs.ScrollPosition = 1;
            core.Type("/wp save Third look");
            Check("a place saved by command while you look at the list: there at once", favs.RowCount == 3 && favs.Line(2).StartsWith("Third look | ", StringComparison.Ordinal));
            Check("...a row more: the list is filled anew, and stays scrolled to where it was", favs.ScrollPosition == 1 && Gold(favs, 2));
            core.Type("/wp forget third look");
            Check("...and one forgotten by command: gone at once, the list still scrolled to where it was", favs.RowCount == 2 && favs.ScrollPosition == 1);
            favs.ScrollPosition = 0;

            // ---- a view system that doesn't say when a tab is opened, or can't say which one is open
            marks.Mute = true;
            top.Mute = true;
            marks.Open("Find");
            Frames(300);
            added = favs.Added;
            core.Type("/wp save Quiet");
            Frames(1200);
            Check("a view system that doesn't say when a tab is opened: the plugin looks for itself, and leaves the list alone while Find is open", favs.RowCount == 2 && favs.Added == added);
            marks.Open("Favorites");
            Frames(300);
            Check("...and fills it once Favorites is", favs.RowCount == 3);
            marks.Mute = false;
            top.Mute = false;
            marks.Open("Find");
            marks.Blind = true;
            core.Type("/wp forget quiet");
            Frames(300);
            Check("one that can't say which tab is open: the list is kept up to date all the time", favs.RowCount == 2);
            marks.Blind = false;
            marks.Open("Favorites");
            top.Blind = true;
            core.Type("/wp save Unseen");
            Frames(300);
            Check("...nor which page of the window: the same", favs.RowCount == 3);
            core.Type("/wp forget unseen");
            top.Blind = false;
            Frames(300);
            Check("(two again)", favs.RowCount == 2);

            // ---- another of your characters on this server; a character on another server
            core.CharacterFilter.LogOut();
            core.CharacterFilter.FakeName = "YourOtherCharacter";
            core.CharacterFilter.Login();
            Frames(1500);
            Check("another of your characters on this server has the same favorites", favs.RowCount == 2 && favs.Line(0).StartsWith("Hunting Spot by the Bridge | ", StringComparison.Ordinal)
                && favs.Line(1).StartsWith("Emily Yarow | ", StringComparison.Ordinal) && line.Text == "2 favorites, shared by your characters on this server. Click one to mark it.", line.Text);
            core.CharacterFilter.LogOut();
            core.CharacterFilter.FakeServer = "YourThirdServer";
            core.CharacterFilter.Login();
            Frames(1500);
            Check("a character on another server has that server's: none", favs.RowCount == 0 && line.Text == Engine.FavNone, line.Text);
            Check("in all of it nothing was sent to the server", core.Actions.Parsed.Count == 0, core.Actions.Parsed.Count.ToString());
            plugin.TestShutdown();
            Check("the window goes with the plugin", w.IsDisposed);
            Check("nothing went wrong on the way", !File.Exists(errors) || new FileInfo(errors).Length == errorBytes, File.Exists(errors) ? File.ReadAllText(errors).Substring((int)errorBytes) : "");

            // ---- a view system that won't hand over the Main page's notebook: the window is made all the same,
            // and the list is kept filled, since there is no telling whether its tab is open
            ViewSystemSelector.Withheld.Add("nbMark");
            NewPlugin();
            core.CharacterFilter.FakeName = "YourFavoritesCharacter";
            core.CharacterFilter.FakeServer = "YourOtherServer";
            plugin.TestStartup();
            ViewSystemSelector.Withheld.Clear();
            StandAt(here);
            core.CharacterFilter.Login();
            Frames(1500);
            FakeView bare = Window;
            Check("no notebook to ask on the Main page: the window is there, with the favorites in their list", bare != null && !bare.IsDisposed
                && bare.List("lstFav").RowCount == 2 && bare.List("lstFav").Line(0) == "Hunting Spot by the Bridge | " + here.MapText + " | 0 m [Forget]",
                bare == null ? "none" : bare.List("lstFav").RowCount + " rows: " + (bare.List("lstFav").RowCount > 0 ? bare.List("lstFav").Line(0) : ""));
            if (bare != null)
            {
                bare.Edit("txtFav").Type("By the gate");
                bare.Button("btnFavHere").Press();
                Check("...and Save here works as ever", bare.List("lstFav").RowCount == 3 && bare.Edit("txtFav").Text == "");
            }
            plugin.TestShutdown();
        }
        finally { ViewSystemSelector.Withheld.Clear(); }
        string logged = File.Exists(errors) ? File.ReadAllText(errors).Substring((int)errorBytes) : "";
        string[] entries = logged.Split(new string[] { "  WaypointMarker " + Engine.Version + "  " }, StringSplitOptions.None);
        Check("the only error on the way: the notebook that was withheld", entries.Length == 2 && entries[1].Contains("no control called nbMark"), logged);
    }

    // ============================================================================================
    // Midnight on a clock six hours behind UTC, as November 30, 2026 begins: 6:00 AM UTC.
    static readonly long T0 = (long)(new DateTime(2026, 11, 30, 6, 0, 0, DateTimeKind.Utc) - TrackRules.Epoch).TotalSeconds;
    static long utc;

    static string QLine(string key, int solves, long last, string message, int max, long delta)
    {
        return key + " - " + solves + " solves (" + last + ")\"" + message + "\" " + max + " " + delta + "\n";
    }

    /// <summary>What the server prints for /myquests, the way ACE formats it: seven timed flags, four kill counters, six one-time.</summary>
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

    /// <summary>The game prints lines in chat. Returns how many of them a plugin kept out of the chat window.</summary>
    static int Game(params string[] lines)
    {
        int eaten = 0;
        foreach (string line in lines) if (core.GameSays(line)) eaten++;
        return eaten;
    }

    // a row's three texts (the fourth column, where a list has one, is the row's button and has its own color)
    static bool Green(FakeList list, int row)
    {
        for (int c = 0; c < 3; c++) if (list.Rows[row].Cells[c].Tint.ToString() != "125,240,125") return false;
        return true;
    }

    static bool Plain(FakeList list, int row)
    {
        for (int c = 0; c < 3; c++) if (!list.Rows[row].Cells[c].Tint.IsEmpty) return false;
        return true;
    }

    /// <summary>The row has a button, in the buttons' color.</summary>
    static bool Gold(FakeList list, int row)
    {
        FakeList.Cell c = list.Rows[row].Cells[Engine.TrackGoColumn];
        return c.Text.Length > 0 && c.Tint.ToString() == "255,208,72";
    }

    /// <summary>The row has no button: nothing written where one would be, and no color.</summary>
    static bool NoButton(FakeList list, int row)
    {
        FakeList.Cell c = list.Rows[row].Cells[Engine.TrackGoColumn];
        return c.Text.Length == 0 && c.Tint.IsEmpty;
    }

    /// <summary>
    /// The quest tracker through the real plugin and the real window code: /myquests typed by the player and
    /// read from Decal's chat event, the three lists, the search box, timers, kill lines, the file per
    /// character, and Refresh, which sends /myquests through Decal only once the player has switched that on.
    /// </summary>
    static void TrackerSession()
    {
        section = "tracker";
        string errors = Path.Combine(dataDir, "errors.txt");
        long errorBytes = File.Exists(errors) ? new FileInfo(errors).Length : 0;
        Engine.UtcSource realClock = Engine.UtcClock;
        TrackRules.LocalTime realZone = TrackRules.Local;
        Engine.UtcClock = delegate { return utc; };
        TrackRules.Local = delegate(DateTime t) { return t.AddHours(-6); };
        try
        {
            utc = T0;
            NewPlugin();
            core.CharacterFilter.FakeName = "YourTrackerCharacter";
            plugin.TestStartup();
            StandAt(0xBC9E0019, EmilyX, EmilyY - 100, EmilyZ);
            FakeView w = Window;
            Check("before login the Tracker tab says how it gets filled", w.Label("lblTrack").Text == Engine.TrackNoList, w.Label("lblTrack").Text);
            core.CharacterFilter.Login();
            Frames(300);
            string file = Path.Combine(dataDir, "YourServer_YourTrackerCharacter_quests.txt");
            FakeNotebook top = w.Book("nbMain"), tabs = w.Book("nbTrack");
            FakeList timed = w.List("lstTimed"), kill = w.List("lstKillTask"), once = w.List("lstOnce");
            FakeStaticText line = w.Label("lblTrack");
            Check("the Tracker page: third of the window's tabs, with the three tabs asked for", top.Labels.IndexOf("Tracker") == MainView.TrackerPage
                && string.Join(" ", tabs.Labels.ToArray()) == "Timed KillTask Once" && tabs.Labels.Count == Engine.TrackTabs.Length
                && tabs.Labels[0] == Engine.TrackTabs[0] && tabs.Labels[1] == Engine.TrackTabs[1] && tabs.Labels[2] == Engine.TrackTabs[2]);
            Check("a list on each tab, in the tabs' order", timed.Pages[1] == 0 && kill.Pages[1] == 1 && once.Pages[1] == 2 && timed.Books[1] == tabs && kill.Books[1] == tabs
                && once.Books[1] == tabs && timed.Pages[0] == MainView.TrackerPage && timed.Books.Count == 2);
            bool cols = true;
            foreach (FakeList l in new FakeList[] { timed, kill })
                if (l.ColCount != 4 || l.ColumnWidths[0] != (l == timed ? WindowLayout.ColTimed : WindowLayout.ColKill)
                    || l.ColumnWidths[1] != (l == timed ? WindowLayout.ColTimedStatus : WindowLayout.ColTrackStatus)
                    || l.ColumnWidths[2] != (l == timed ? WindowLayout.ColTimedDetail : WindowLayout.ColTrackDetail)
                    || l.ColumnWidths[3] != (l == timed ? WindowLayout.ColTrackGo : WindowLayout.ColKillGo)) cols = false;
            if (once.ColCount != 3 || once.ColumnWidths[0] != WindowLayout.ColTrackOnce || once.ColumnWidths[1] != WindowLayout.ColTrackStatus || once.ColumnWidths[2] != WindowLayout.ColTrackDetail) cols = false;
            Check("name, status, time left or count, and on the Timed and KillTask lists a column for the row's button", cols);
            Check("the window is as wide as the engine fits its texts to", w.Width == WindowLayout.Width && w.Width == 520, w.Width.ToString());
            Check("the search box and Refresh stand on the Tracker page, outside its tabs", w.Edit("txtTrack").Books.Count == 1 && w.Button("btnTrackRefresh").Books.Count == 1
                && w.Edit("txtTrack").Pages[0] == MainView.TrackerPage && w.Button("btnTrackRefresh").Text == "Refresh" && line.Books.Count == 1);
            Check("no file, no list", !File.Exists(file) && line.Text == Engine.TrackNoList && timed.RowCount == 0);

            // ---- /myquests typed by hand: the game sends it, the server answers, the plugin reads along
            Chat.Clear();
            Check("/myquests is the game's command: not eaten", !core.Type("/myquests"));
            Check("nothing was sent by the plugin", core.Actions.Parsed.Count == 0);
            string[] lines = SampleQuests();
            Check("the server's answer stays in chat, every line of it", Game(lines) == 0);
            Frames(600);
            Check("while it comes in", line.Text == "Reading the list: 17 quests so far...", line.Text);
            Frames(1200);
            Check("a second and a half after the last line: one line in chat says the tracker has it", Chat.Count == 1 && Chat[0] == "[WP] Tracker: 17 quests. Timed 7 (4 on timer), KillTask 4, Once 6.", AllChat);
            Check("...the Tracker tab's line counts the tabs", line.Text == "Timed 7 (4 on timer), KillTask 4, Once 6. Listed just now.", line.Text);
            Check("...and the list is in the character's own file", File.Exists(file) && File.ReadAllLines(file).Length == 20
                && File.ReadAllLines(file)[3] == "Q\taerbaxcompletedwait\t3\t" + (T0 - 3600) + "\t-1\t72000\tPlayers wait time to receive rewards for Aerbax Citadel");

            // ---- the lists are filled when their tab is opened
            Check("the Main tab is open: no tracker list has been filled", timed.RowCount == 0 && kill.RowCount == 0 && once.RowCount == 0 && timed.Clears == 0 && !timed.Showing);
            top.Open("Tracker");
            Check("opening the Tracker tab fills the list in view", timed.Showing && timed.RowCount == 7 && kill.RowCount == 0 && once.RowCount == 0 && !kill.Showing);
            Check("Timed: name, status, time left; waiting ones first, soonest on top", timed.Line(0) == "killtasktormentedshadowswait | On timer | 10s"
                && timed.Line(1) == "* Wait time to receive rewards for Aerbax Citadel, 166M | On timer | 19h 0m" && timed.Line(2) == "abductedcompleted_0313 | On timer | 19h 58m"
                && timed.Line(3) == "Stipend Timer | On timer | 28d 0h", timed.Line(0) + " / " + timed.Line(1) + " / " + timed.Line(2) + " / " + timed.Line(3));
            Check("...then the ready ones, then what is used up", timed.Line(4) == "Completed Colosseum | Ready | " && timed.Line(5) == "Picked up Acolyte Herrens Key | Ready |  [Restart]"
                && timed.Line(6) == "Turn in Timer/Counter for Lucky Gold Letters | Done | 100 of 100", timed.Line(4) + " / " + timed.Line(5) + " / " + timed.Line(6));
            // (1.7.1: the key's pickup timer has a button now. The key is what a step of a hand-in loots, and the table says so.)
            Check("a row that has a button from the start: gold on the button, green on the row", Gold(timed, 5) && Green(timed, 5) && NoButton(timed, 4));
            Check("ready rows are green, the others the window's own color", Green(timed, 4) && Green(timed, 5) && Plain(timed, 0) && Plain(timed, 3) && Plain(timed, 6));
            tabs.Open("KillTask");
            Check("the KillTask tab: name, status, kill count", kill.RowCount == 4 && kill.Line(0) == "Tumerok Kill Counter | Complete | 25 of 25"
                && kill.Line(1) == "Drudge Raveners Kill Task | In progress | 12 of 50 [Waypoint]" && kill.Line(2) == "killtaskengineer1 | In progress | 0 of 1 [Waypoint]"
                && kill.Line(3) == "Killed a creature found in a Colo Arena | Counting | 37 kills", kill.RowCount > 3 ? kill.Line(0) + " / " + kill.Line(1) + " / " + kill.Line(2) + " / " + kill.Line(3) : "");
            Check("a complete kill task is green", Green(kill, 0) && Plain(kill, 1) && Plain(kill, 3));
            // 1.8: a kill task under way has Waypoint where the table knows its quest. (The complete one here is a
            // counter the table ties to nothing, and so is the one that only counts.)
            Check("a kill task under way has Waypoint: gold on the button, the row in the window's own color", Gold(kill, 1) && Plain(kill, 1) && Gold(kill, 2) && Plain(kill, 2)
                && NoButton(kill, 0) && NoButton(kill, 3));
            Check("the Once tab still waits for its turn", once.RowCount == 0);
            tabs.Open("Once");
            Check("the Once tab: name, done, and the day", once.RowCount == 6 && once.Line(0) == "Access granted to the Atlan's Laboratory | Done | Nov 12, 2026"
                && once.Line(1) == "eventdrudgekiller | Done | Nov 5, 2026" && once.Line(2) == "eventgolemkiller | Done | Nov 6, 2026" && once.Line(3) == "killtasksoldiercompleted | Done | Oct 14, 2026"
                && once.Line(4) == "Started Bellows | Not yet | " && once.Line(5) == "Theme Group of Exploration Markers found. | In progress | 23 of 63",
                once.RowCount > 5 ? once.Line(1) + " / " + once.Line(3) + " / " + once.Line(4) + " / " + once.Line(5) : "");
            Check("each list was filled once", timed.Clears == 1 && kill.Clears == 1 && once.Clears == 1 && timed.Added == 7 && kill.Added == 4 && once.Added == 6);

            // ---- the search box filters as you type, on every tab
            FakeTextBox box = w.Edit("txtTrack");
            box.Type("kill");
            Check("the lists wait for a pause in the typing", once.RowCount == 6 && once.Clears == 1);
            Frames(400);
            Check("a moment later the tab in view shows the matches", once.RowCount == 3 && once.First() == "eventdrudgekiller, eventgolemkiller, killtasksoldiercompleted" && once.Clears == 2, once.First());
            Check("the line counts the matches on every tab", line.Text == "\"kill\": Timed 1 (1 on timer), KillTask 4, Once 3. Listed just now.", line.Text);
            Check("tabs out of view are left alone until they are opened", timed.RowCount == 7 && kill.RowCount == 4 && timed.Clears == 1);
            tabs.Open("Timed");
            Check("...and show their matches then", timed.RowCount == 1 && timed.Line(0) == "killtasktormentedshadowswait | On timer | 10s" && timed.Clears == 2);
            tabs.Open("KillTask");
            Check("all four kill counters have kill in their names", kill.RowCount == 4 && kill.Clears == 2);
            box.Type("kill dru");
            Frames(400);
            Check("more words narrow it", kill.RowCount == 1 && kill.Line(0) == "Drudge Raveners Kill Task | In progress | 12 of 50 [Waypoint]" && line.Text == "\"kill dru\": Timed 0, KillTask 1, Once 1. Listed just now.", line.Text);
            box.Type("ready");
            Frames(400);
            tabs.Open("Timed");
            Check("a status finds what has it", timed.First() == "Completed Colosseum, Picked up Acolyte Herrens Key" && line.Text == "\"ready\": Timed 2, KillTask 0, Once 0. Listed just now.", timed.First() + " / " + line.Text);
            box.Type("");
            Frames(400);
            Check("an empty box shows everything again", timed.RowCount == 7 && line.Text == "Timed 7 (4 on timer), KillTask 4, Once 6. Listed just now.", line.Text);

            // ---- timers count down in place
            int clears = timed.Clears, added = timed.Added;
            int sets = timed.Rows[4].Cells[1].Sets;
            utc = T0 + 4;
            Frames(1100);
            Check("a second on the clock: the time left moves, in the same rows", timed.Line(0) == "killtasktormentedshadowswait | On timer | 6s"
                && timed.Line(1) == "* Wait time to receive rewards for Aerbax Citadel, 166M | On timer | 18h 59m" && timed.Clears == clears && timed.Added == added, timed.Line(0) + " / " + timed.Line(1));
            Check("rows that didn't change weren't written to", timed.Rows[4].Cells[1].Sets == sets && timed.Line(4) == "Completed Colosseum | Ready | ");
            Check("a row that counts down keeps its name and its color untouched", timed.Rows[1].Cells[0].Sets == 1 && Plain(timed, 1) && timed.Rows[1].Cells[2].Sets == 2, timed.Rows[1].Cells[0].Sets + " " + timed.Rows[1].Cells[2].Sets);
            utc = T0 + 10;
            Frames(1100);
            Check("the timer runs out: Ready, green, where it stood", timed.Line(0).StartsWith("killtasktormentedshadowswait | Ready | ", StringComparison.Ordinal) && Green(timed, 0)
                && timed.Clears == clears, timed.Line(0));
            // 1.7: that timer is a quest's own (the table in the DLL says which), so the row gets its button
            Check("...and with a button, since the plugin knows the quest it is the timer of", timed.Line(0) == "killtasktormentedshadowswait | Ready |  [Restart]" && Gold(timed, 0), timed.Line(0));
            Check("rows with nothing to restart have none: a timer still running, and a ready one with no quest on record", NoButton(timed, 1) && Plain(timed, 1)
                && timed.Line(4) == "Completed Colosseum | Ready | " && NoButton(timed, 4) && Green(timed, 4), timed.Line(4));
            Check("the Timed and KillTask lists have the column for it, the Once list doesn't", timed.ColCount == 4 && kill.ColCount == 4 && once.ColCount == 3);
            int buttonSets = timed.Rows[0].Cells[Engine.TrackGoColumn].Sets;
            Check("the button was written once (its word and its color), and where there is none nothing ever was", buttonSets == 2 && timed.Rows[1].Cells[Engine.TrackGoColumn].Sets == 0
                && timed.Rows[4].Cells[Engine.TrackGoColumn].Sets == 0, buttonSets.ToString());
            Check("the line follows", line.Text == "Timed 7 (3 on timer), KillTask 4, Once 6. Listed just now.", line.Text);
            utc = T0 + 300;
            Frames(1100);
            Check("the list's age shows", line.Text == "Timed 7 (3 on timer), KillTask 4, Once 6. Listed 5 min ago.", line.Text);
            Check("the button is left alone while other rows count down", timed.Rows[0].Cells[Engine.TrackGoColumn].Sets == buttonSets && timed.Line(0) == "killtasktormentedshadowswait | Ready |  [Restart]"
                && timed.Rows[1].Cells[Engine.TrackGoColumn].Sets == 0);

            // ---- a kill moves its count: in view at once, out of view when the tab is next opened
            tabs.Open("KillTask");
            clears = kill.Clears;
            int waySets = kill.Rows[1].Cells[Engine.TrackGoColumn].Sets;
            Check("the game's kill line stays in chat", Game("You have killed 13 Drudge Raveners! You must kill 50 to complete your task.\n") == 0);
            Check("the count moved in place", kill.Line(1) == "Drudge Raveners Kill Task | In progress | 13 of 50 [Waypoint]" && kill.Clears == clears, kill.Line(1));
            Check("...and its button, which says the same as before, was not written again", kill.Rows[1].Cells[Engine.TrackGoColumn].Sets == waySets && waySets > 0,
                kill.Rows[1].Cells[Engine.TrackGoColumn].Sets + " after " + waySets);

            // ---- 1.8: Waypoint, on a kill task under way. "Add a waypoint button on each active kill task to set a
            // waypoint to its target": the task's quest at its kill step, the marker on the monsters, the row's count on it.
            Chat.Clear();
            kill.ClickRow(1, 0);
            Check("a click on the name of a kill task under way says the row", Chat.Count == 1
                && Chat[0].StartsWith("[WP] Drudge Raveners Kill Task [killtaskdrudgeraveners_0507]: 13 of 50 killed", StringComparison.Ordinal) && w.Label("lblQuest").Text == "No quest"
                && w.Label("lblTarget").Text == "No waypoint", AllChat);
            Chat.Clear();
            kill.ClickRow(1, Engine.TrackGoColumn);
            Check("a click on Waypoint: the kill task, at its kill step, with the count the row shows", w.Label("lblQuest").Text == "Drudge Ravener kill task (Jarvis Hammerstone)"
                && w.Label("lblQuestStep").Text == "3 of 4: Kill 50 Drudge Ravener (13 of 50)" && Said("[WP] Step 3 of 4: Kill 50 Drudge Ravener (13 of 50)."),
                w.Label("lblQuestStep").Text + " / " + AllChat);
            Check("...the task itself, with no list to pick from (two quests on record count on this counter)", Chat.Count >= 6
                && Chat[0].StartsWith("[WP] Quest: Drudge Ravener kill task (Jarvis Hammerstone).", StringComparison.Ordinal) && Chat[3] == "[WP] 3. Kill 50 Drudge Ravener"
                && AllChat.IndexOf("quests on record", StringComparison.Ordinal) < 0, AllChat);
            Check("...a waypoint is set: the Main tab names what to kill", w.Label("lblTarget").Text.StartsWith("Drudge Ravener", StringComparison.Ordinal), w.Label("lblTarget").Text + " / " + w.Label("lblDistance").Text);
            Frames(300);
            Check("...and the marker is drawn", D3D.Live.Count > 0, Kinds());
            Check("nothing went to the server for it", core.Actions.Parsed.Count == 0);
            Game("You have killed 14 Drudge Raveners! You must kill 50 to complete your task.\n");
            Check("the next kill counts in the row and on the quest alike", kill.Line(1) == "Drudge Raveners Kill Task | In progress | 14 of 50 [Waypoint]"
                && w.Label("lblQuestStep").Text == "3 of 4: Kill 50 Drudge Ravener (14 of 50)", kill.Line(1) + " / " + w.Label("lblQuestStep").Text);
            // ---- 1.9: one of the step's monsters in sight. The marker goes on the nearest; Decal is only asked what it shows.
            {
                AcPos stand = new AcPos(0xBC9E0019, EmilyX, EmilyY - 100, EmilyZ);
                FakeStaticText far = w.Label("lblDistance");
                string placeLine = far.Text;
                int made = core.WorldFilter.CollectionsMade, sent = core.Actions.Parsed.Count;
                int npc = AddObject("Drudge Ravener", ObjectClass.Npc, stand.Offset(5, 0, 0));          // by that name, and no monster
                int lost = AddObject("Drudge Ravener", ObjectClass.Monster, stand.Offset(8, 0, 0));
                core.WorldFilter.Objects[lost].FakeLandblock = 0;                                       // one Decal has no place for
                int lurker = AddObject("Drudge Lurker", ObjectClass.Monster, stand.Offset(10, 0, 0));   // another kind
                AcPos ravenerAt = stand.Offset(40, 0, 0);
                int ravener = AddObject("Drudge Ravener", ObjectClass.Monster, ravenerAt);
                Chat.Clear();
                Frames(1300);
                D3DObj arrow = null;
                foreach (D3DObj o in D3D.Live) if (KindOf(o) == "arrow") arrow = o;
                Check("1.9, a Drudge Ravener in sight: the marker goes on it (not on an NPC of that name, another kind, or one with no place)",
                    arrow != null && Math.Abs(arrow.Lat - ravenerAt.NS) < 1e-4 && Math.Abs(arrow.Lng - ravenerAt.EW) < 1e-4
                    && far.Text.EndsWith(" (the nearest one in sight)", StringComparison.Ordinal) && far.Text.StartsWith("40 m ", StringComparison.Ordinal), far.Text + " / " + Kinds());
                Check("...said once, in one line", Chat.Count == 1
                    && Chat[0] == "[WP] Drudge Ravener in sight: the marker goes on the nearest one, a diamond on every other one within 75 m (/wp reach). /wp snap off keeps the marker on the step's place.", AllChat);
                Check("...only monsters of the step's kind are asked where they stand (an NPC is, since 1.12, for the icons over NPCs)",
                    core.WorldFilter.Objects[lurker].CoordReads == 0 && core.WorldFilter.Objects[ravener].CoordReads > 0,
                    core.WorldFilter.Objects[lurker].CoordReads + " " + core.WorldFilter.Objects[npc].CoordReads);
                Check("...Decal's lists are handed back, and nothing went to the server for it", core.WorldFilter.CollectionsMade > made
                    && core.WorldFilter.CollectionsDisposed == core.WorldFilter.CollectionsMade && core.Actions.Parsed.Count == sent,
                    (core.WorldFilter.CollectionsMade - made) + " made, " + core.Actions.Parsed.Count + " sent");
                Check("...the quest's step and count are as they were", w.Label("lblQuestStep").Text == "3 of 4: Kill 50 Drudge Ravener (14 of 50)", w.Label("lblQuestStep").Text);
                // it is killed: Decal has nothing by that id any more
                core.WorldFilter.Objects.Remove(ravener);
                Frames(300);
                Check("it is gone from Decal's list: the marker is back on the step's place", far.Text == placeLine, far.Text + " / " + placeLine);
                // Decal's world filter throws: the plugin answers "can't say", and after three looks the asking stops
                ravener = AddObject("Drudge Ravener", ObjectClass.Monster, ravenerAt);
                Frames(1300);
                Check("(another one in sight: on it again, without another line)", far.Text.EndsWith(" (the nearest one in sight)", StringComparison.Ordinal) && Chat.Count == 1, far.Text + " / " + AllChat);
                core.WorldFilter.Throw = true;
                Frames(4500);
                made = core.WorldFilter.CollectionsMade;
                Check("Decal's world filter throws: back on the step's place, nothing said, the marker still drawn", far.Text == placeLine && Chat.Count == 1 && D3D.Live.Count > 0,
                    far.Text + " / " + AllChat);
                core.WorldFilter.Throw = false;
                Frames(2500);
                Check("...and Decal isn't asked for its monsters again by itself", far.Text == placeLine && core.WorldFilter.CollectionsMade == made, (core.WorldFilter.CollectionsMade - made).ToString());
                core.Type("/wp status");
                Check("...status says so", Said(" Monsters in sight: not looked for after an error (the game didn't say which monsters it shows); /wp snap on tries again."), AllChat);
                Chat.Clear();
                core.Type("/wp snap on");
                Frames(300);
                Check("/wp snap on tries again", far.Text.EndsWith(" (the nearest one in sight)", StringComparison.Ordinal)
                    && Chat.Count == 1 && Chat[0] == "[WP] A step that has you kill something: when one of them is in sight, the marker goes on the nearest.", far.Text + " / " + AllChat);
                Chat.Clear();
                core.Type("/wp snap off");
                Frames(300);
                Check("/wp snap off: on the step's place, whatever is in sight", far.Text == placeLine
                    && Chat.Count == 1 && Chat[0] == "[WP] The marker stays on a step's place, also when one of its monsters is in sight.", far.Text + " / " + AllChat);
                core.Type("/wp snap on");
                core.WorldFilter.Objects.Remove(npc);
                core.WorldFilter.Objects.Remove(lost);
                core.WorldFilter.Objects.Remove(lurker);
                core.WorldFilter.Objects.Remove(ravener);
                Frames(300);
                Check("(none left: the step's place, for what follows)", far.Text == placeLine && core.Actions.Parsed.Count == sent, far.Text);
            }
            // ---- 1.11: every one of the step's monsters within reach gets a diamond of its own, through the real drawer;
            // and the icon over the marker says who stands under it
            {
                AcPos stand = new AcPos(0xBC9E0019, EmilyX, EmilyY - 100, EmilyZ);
                FakeStaticText far = w.Label("lblDistance");
                string placeLine = far.Text;
                int sent = core.Actions.Parsed.Count;
                Check("1.12, a kill task sized for level 45, you at 126: its marker's diamond is gray", Shown("pic:diamond_gray").Count == 1 && Count("pic:diamond") == 0, Kinds());
                core.CharacterFilter.FakeLevel = 50;            // (a match: what follows is as it was in 1.11; the colors have checks of their own)
                Frames(300);
                Check("1.11, a kill step with none of them in sight: one diamond, on the step's place, and no icon", Shown("pic:diamond").Count == 1
                    && Kinds().IndexOf("pic:bang", StringComparison.Ordinal) < 0 && Kinds().IndexOf("pic:question", StringComparison.Ordinal) < 0, Kinds());
                AcPos nearAt = stand.Offset(0, 20, 0), secondAt = stand.Offset(40, 0, 0), thirdAt = stand.Offset(-50, 0, 0), farAt = stand.Offset(0, -80, 0);
                int second = AddObject("Drudge Ravener", ObjectClass.Monster, secondAt);
                int near = AddObject("Drudge Ravener", ObjectClass.Monster, nearAt);
                int third = AddObject("Drudge Ravener", ObjectClass.Monster, thirdAt);
                int farOne = AddObject("Drudge Ravener", ObjectClass.Monster, farAt);
                int lurker = AddObject("Drudge Lurker", ObjectClass.Monster, stand.Offset(10, 0, 0));       // another kind
                int npc = AddObject("Drudge Ravener", ObjectClass.Npc, stand.Offset(5, 0, 0));             // by that name, and no monster
                Chat.Clear();
                Frames(1300);
                core.CharacterFilter.FakeLevel = 126;
                Frames(300);
                Check("1.12, at level 126 the task is far below you: the marker's diamond and the monsters' are gray, every one", Shown("pic:diamond_gray").Count == 3
                    && Count("pic:diamond") == 0 && Over(Shown("pic:diamond_gray"), nearAt) != null && Over(Shown("pic:diamond_gray"), secondAt) != null
                    && Over(Shown("pic:diamond_gray"), thirdAt) != null, Kinds());
                core.CharacterFilter.FakeLevel = 60;
                Frames(300);
                Check("...at level 60 green", Shown("pic:diamond_green").Count == 3 && Count("pic:diamond_gray") == 0 && Count("pic:diamond") == 0, Kinds());
                D3D.FailIconFile = true;
                core.CharacterFilter.FakeLevel = 126;
                Frames(300);
                Check("...the gray picture won't load: gray cubes stand in, for the marker and for the monsters", Kinds() == "arrow,cube,cube,cube,edge,edge,text,text"
                    && Cube() != null && Cube().ColorValue == unchecked((int)0xFFA0A09C), Kinds());
                core.CharacterFilter.FakeLevel = 60;
                Frames(300);
                Check("...green cubes for green", Cube() != null && Cube().ColorValue == unchecked((int)0xFF3CB43C) && Kinds() == "arrow,cube,cube,cube,edge,edge,text,text", Kinds());
                D3D.FailIconFile = false;
                core.CharacterFilter.FakeLevel = 50;
                Frames(300);
                Check("...at level 50 as they come", Shown("pic:diamond").Count == 3 && Count("pic:diamond_green") == 0 && Kinds().IndexOf("cube", StringComparison.Ordinal) < 0, Kinds());
                List<D3DObj> dia = Shown("pic:diamond");
                Check("four of them around you: a diamond over each of the three within 75 m, and over nothing else", dia.Count == 3
                    && Over(dia, nearAt) != null && Over(dia, secondAt) != null && Over(dia, thirdAt) != null, Kinds() + " / " + dia.Count + " shown");
                Check("...no icon over any of them; the label and the arrow are the nearest one's", Kinds() == "arrow,edge,edge,pic:diamond,pic:diamond,pic:diamond,text,text"
                    && Arrow() != null && Math.Abs(Arrow().Lat - nearAt.NS) < 1e-4 && Math.Abs(Arrow().Lng - nearAt.EW) < 1e-4
                    && far.Text.StartsWith("20 m ", StringComparison.Ordinal) && far.Text.EndsWith(" (the nearest one in sight)", StringComparison.Ordinal), Kinds() + " / " + far.Text);
                D3DObj at40 = Over(dia, secondAt), at20 = Over(dia, nearAt), at50 = Over(dia, thirdAt);
                Check("...each as big as a diamond that stands alone, for how far it is", at40 != null && at20 != null && at50 != null
                    && Math.Abs(at40.ScaleValue - (Math.Sqrt(40 * 40 + 0.7 * 0.7) + Engine.CameraBack) * Engine.LoneDiamondPerMeter) < 1e-3
                    && Math.Abs(at50.ScaleValue - (Math.Sqrt(50 * 50 + 0.7 * 0.7) + Engine.CameraBack) * Engine.LoneDiamondPerMeter) < 1e-3
                    && Math.Abs(at20.ScaleValue - (Math.Sqrt(20 * 20 + 0.7 * 0.7) + Engine.CameraBack) * Engine.LoneDiamondPerMeter) < 1e-3,
                    at40 == null || at20 == null || at50 == null ? "" : at40.ScaleValue + " " + at50.ScaleValue + " " + at20.ScaleValue);
                Check("...nothing new is said about it, and nothing went to the server", Chat.Count == 0 && core.Actions.Parsed.Count == sent, AllChat);
                Check("...only the step's monsters are asked where they stand", core.WorldFilter.Objects[lurker].CoordReads == 0
                    && core.WorldFilter.Objects[farOne].CoordReads > 0, core.WorldFilter.Objects[lurker].CoordReads + " " + core.WorldFilter.Objects[npc].CoordReads);

                // killed, and another one walks up: the diamond is put away and used again
                int pictures = D3D.IconFileCalls, objects = D3D.Made.Count;
                core.WorldFilter.Objects.Remove(second);
                Frames(200);
                Check("one of them is killed: its diamond is out of sight at the next pass, and kept", Shown("pic:diamond").Count == 2 && Over(Shown("pic:diamond"), secondAt) == null
                    && Count("pic:diamond") == 3, Kinds() + " / " + Shown("pic:diamond").Count + " shown");
                AcPos walkedUp = secondAt.Offset(0, 5, 0);
                second = AddObject("Drudge Ravener", ObjectClass.Monster, walkedUp);
                Frames(1300);
                Check("another one walks up: the diamond that was put away goes on it; no picture is read and no object made for it", Shown("pic:diamond").Count == 3
                    && Over(Shown("pic:diamond"), walkedUp) != null && D3D.IconFileCalls == pictures && D3D.Made.Count == objects, (D3D.Made.Count - objects) + " made");
                AcPos walked = thirdAt.Offset(0, 6, 0);
                core.WorldFilter.Objects[third].FakePos = new Vector3Object(walked.X, walked.Y, walked.Z);
                Frames(200);
                Check("one of them walks on: its diamond goes with it at the next pass", Over(Shown("pic:diamond"), walked) != null && Over(Shown("pic:diamond"), thirdAt) == null
                    && Shown("pic:diamond").Count == 3, Kinds());

                // a diamond's 3D object goes bad, the way they do when the game's device is reset: that one is made again
                D3DObj bad = Over(Shown("pic:diamond"), walked);
                if (bad != null) bad.Stale = true;
                walked = walked.Offset(0, 3, 0);
                core.WorldFilter.Objects[third].FakePos = new Vector3Object(walked.X, walked.Y, walked.Z);
                Frames(300);
                Check("a diamond's 3D object goes stale: it alone is thrown away and made again, the others are the objects they were", bad != null && bad.Disposed
                    && Shown("pic:diamond").Count == 3 && Over(Shown("pic:diamond"), walked) != null && D3D.Made.Count == objects + 1
                    && !at20.Disposed && Over(Shown("pic:diamond"), nearAt) == at20, (D3D.Made.Count - objects) + " made");
                // ...and again, and again: each time it is a failure by itself, not the third in a row that would end the trying
                for (int again = 0; again < 3; again++)
                {
                    bad = Over(Shown("pic:diamond"), walked);
                    if (bad != null) bad.Stale = true;
                    walked = walked.Offset(0, 1, 0);
                    core.WorldFilter.Objects[third].FakePos = new Vector3Object(walked.X, walked.Y, walked.Z);
                    Frames(300);
                }
                Check("...as often as it happens, with good passes between", Shown("pic:diamond").Count == 3 && Over(Shown("pic:diamond"), walked) != null
                    && D3D.Made.Count == objects + 4, (D3D.Made.Count - objects) + " made");

                // the reach is yours to set
                Chat.Clear();
                core.Type("/wp reach 0");
                Frames(200);
                Check("/wp reach 0: only the nearest one is marked", Shown("pic:diamond").Count == 1 && Over(Shown("pic:diamond"), nearAt) != null
                    && Chat.Count == 1 && Chat[0] == "[WP] A step that has you kill something: only the nearest one in sight is marked.", AllChat);
                Chat.Clear();
                core.Type("/wp status");
                Check("...status has no line about monster diamonds then (the ones put away don't count as showing)", !Said("Monster diamonds") && Count("pic:diamond") == 3
                    && Said(" The marker is on the nearest Drudge Ravener in sight. "), AllChat);
                Chat.Clear();
                core.Type("/wp reach 75");
                Frames(200);
                Check("/wp reach 75: the others again", Shown("pic:diamond").Count == 3
                    && Chat.Count == 1 && Chat[0] == "[WP] A step that has you kill something: every one of them within 75 m of you gets a diamond.", AllChat);
                Chat.Clear();
                core.Type("/wp status");
                Check("status counts them, and says what Decal shows", Said(" The marker is on the nearest Drudge Ravener in sight; 2 more within 75 m have a diamond.")
                    && Said(", range 60 m, reach 75 m, meters.") && Said("Monster diamonds: 2 showing."), AllChat);

                // Decal can make neither pictures nor shapes any more: the ones that are needed now go without, the rest stays
                D3D.FailIconFile = true;
                D3D.FailShape = true;
                int fourth = AddObject("Drudge Ravener", ObjectClass.Monster, stand.Offset(30, 30, 0));
                int fifth = AddObject("Drudge Ravener", ObjectClass.Monster, stand.Offset(-30, 30, 0));
                int live = D3D.Live.Count;
                Frames(1800);
                Check("two more walk up while Decal can't make a diamond: three diamonds stay, on the nearest of them, and the marker is as it was",
                    Shown("pic:diamond").Count == 3 && Over(Shown("pic:diamond"), nearAt) == at20 && Over(Shown("pic:diamond"), walkedUp) != null
                    && Over(Shown("pic:diamond"), stand.Offset(30, 30, 0)) != null && D3D.Live.Count == live && Arrow() != null, Kinds() + " / " + Shown("pic:diamond").Count + " shown");
                Chat.Clear();
                core.Type("/wp status");
                Check("...status says how many couldn't be made, and why; what it says of the marker's own diamond is as it was",
                    Said("[WP] Monster diamonds: 2 showing, 2 couldn't be made (no shapes today).") && Said("[WP] Diamond: picture."), AllChat);
                D3D.FailIconFile = false;
                D3D.FailShape = false;
                int tried = D3D.IconFileCalls;
                Frames(1500);
                Check("...and they are not tried at every pass from then on", D3D.IconFileCalls == tried && Shown("pic:diamond").Count == 3, (D3D.IconFileCalls - tried).ToString());
                Chat.Clear();
                core.Type("/wp snap off");
                Frames(300);
                Check("/wp snap off: the marker on the step's place, and the monsters' diamonds out of sight", Shown("pic:diamond").Count == 1 && far.Text == placeLine, Kinds() + " / " + far.Text);
                core.Type("/wp clear");
                Frames(200);
                Check("the marker cleared: every 3D object is gone, the monsters' diamonds too", D3D.Live.Count == 0, Kinds());
                core.Type("/wp snap on");
                core.Type("/wp quest");
                Frames(1500);
                Check("the quest's marker again: a fresh start, with a diamond for each of the five within reach", Shown("pic:diamond").Count == 5
                    && Over(Shown("pic:diamond"), stand.Offset(-30, 30, 0)) != null && Over(Shown("pic:diamond"), walked) != null, Kinds() + " / " + Shown("pic:diamond").Count + " shown");

                // a crowd: the marker's own diamond and sixteen more, on the nearest
                List<int> crowd = new List<int>();
                for (int i = 0; i < 20; i++) crowd.Add(AddObject("Drudge Ravener", ObjectClass.Monster, stand.Offset(3 + i, -12, 0)));
                Frames(1300);
                Check("twenty more walk up: seventeen diamonds, and none on the ones farther off", Shown("pic:diamond").Count == 17 && Count("pic:diamond") == 17
                    && Over(Shown("pic:diamond"), stand.Offset(3, -12, 0)) != null && Over(Shown("pic:diamond"), stand.Offset(17, -12, 0)) != null
                    && Over(Shown("pic:diamond"), walkedUp) == null && Over(Shown("pic:diamond"), stand.Offset(22, -12, 0)) == null, Shown("pic:diamond").Count + " shown");
                Chat.Clear();
                core.Type("/wp status");
                Check("...status counts them", Said("; 16 more within 75 m have a diamond.") && Said("[WP] Monster diamonds: 16 showing."), AllChat);
                foreach (int id in crowd) core.WorldFilter.Objects.Remove(id);
                Frames(1300);
                Check("the crowd gone: the five again, the other twelve diamonds put away", Shown("pic:diamond").Count == 5 && Count("pic:diamond") == 17, Shown("pic:diamond").Count + " shown");

                // none of them can be made from the start: the marker's own diamond was there before the trouble
                core.Type("/wp reach 0");
                core.Type("/wp clear");
                core.Type("/wp quest");
                Frames(1500);
                Check("(a fresh start with only the nearest one marked)", Shown("pic:diamond").Count == 1 && Count("pic:diamond") == 1, Kinds());
                D3D.FailIconFile = true;
                D3D.FailShape = true;
                core.Type("/wp reach 75");
                Frames(1500);
                Chat.Clear();
                core.Type("/wp status");
                Check("no monster diamond can be made at all: the marker stays as it is, and status says how many are missing",
                    Shown("pic:diamond").Count == 1 && Arrow() != null && Said("[WP] Monster diamonds: 0 showing, 4 couldn't be made (no shapes today)."), AllChat);
                D3D.FailIconFile = false;
                D3D.FailShape = false;
                core.Type("/wp clear");
                Chat.Clear();
                core.Type("/wp status");
                Check("...the marker cleared: status has no more to say about the diamonds that couldn't be made", !Said("Monster diamonds") && Said("[WP] 3D objects:"), AllChat);
                core.Type("/wp quest");
                Frames(1500);
                Check("...and after the next fresh start they are all there", Shown("pic:diamond").Count == 5, Kinds());
                foreach (int id in new int[] { second, near, third, farOne, lurker, npc, fourth, fifth }) core.WorldFilter.Objects.Remove(id);
                Frames(300);
                Check("all of them gone: one diamond, on the step's place", Shown("pic:diamond").Count == 1 && far.Text == placeLine && Count("pic:diamond") == 5, Kinds() + " / " + far.Text);

                // who stands under the marker: the ? on the NPC you go back to, the ! on him where the task begins
                QuestTable quests;
                using (Stream res = typeof(PluginCore).Assembly.GetManifestResourceStream("WaypointMarker.quests.tsv.gz")) quests = QuestTable.LoadGzip(res);
                Quest task = quests.ByName("Drudge Ravener kill task (Jarvis Hammerstone)");
                Check("(the task in the DLL's table: a portal, the talk, the killing, the way back)", task != null && task.Steps.Length == 4 && task.Steps[3].Spots.Length > 0);
                if (task != null && task.Steps.Length == 4 && task.Steps[3].Spots.Length > 0)
                {
                    core.Type("/wp quest next");
                    StandAt(task.Steps[3].Spots[0].Pos.Offset(12, 0, 0));
                    Frames(1500);
                    Check("the step after the killing, at the NPC: the ? over him, with the small diamond under it",
                        w.Label("lblQuestStep").Text == "4 of 4: Go back to Jarvis Hammerstone"
                        && ShownKinds() == "arrow,edge,edge,pic:diamond,pic:question,text,text", w.Label("lblQuestStep").Text + " / " + ShownKinds());
                    Check("...the monsters' diamonds are kept out of sight, for the next kill step", Count("pic:diamond") == 5 && Shown("pic:diamond").Count == 1, Kinds());
                    D3DObj mark = Pic("question"), spot = Shown("pic:diamond").Count == 1 ? Shown("pic:diamond")[0] : null;
                    Check("...the ? stands over the diamond, and is the bigger of the two", mark != null && spot != null && mark.Alt > spot.Alt && mark.ScaleValue > spot.ScaleValue * 2
                        && mark.VisibleValue && spot.VisibleValue);
                    core.CharacterFilter.FakeLevel = 126;
                    Frames(300);
                    Check("1.12, at level 126 the ? and its diamond are gray, like the task; the diamonds put away for monsters went with the old color",
                        ShownKinds() == "arrow,edge,edge,pic:diamond_gray,pic:question_gray,text,text" && Count("pic:diamond") == 0 && D3D.Live.Count == 7, Kinds());
                    core.CharacterFilter.FakeLevel = 60;
                    Frames(300);
                    Check("...at level 60 green", ShownKinds() == "arrow,edge,edge,pic:diamond_green,pic:question_green,text,text", ShownKinds());
                    core.CharacterFilter.FakeLevel = 50;
                    Frames(300);
                    Check("...and at level 50 as they come", ShownKinds() == "arrow,edge,edge,pic:diamond,pic:question,text,text", ShownKinds());
                    core.Type("/wp quest back");
                    core.Type("/wp quest back");
                    Frames(1500);
                    Check("the talk the task begins with: the ! over him, as it comes at level 50 (the task pays a quarter of a level up to 45: a match)",
                        w.Label("lblQuestStep").Text == "2 of 4: Talk to Jarvis Hammerstone" && core.CharacterFilter.FakeLevel == 50
                        && ShownKinds() == "arrow,edge,edge,pic:bang,pic:diamond,text,text", w.Label("lblQuestStep").Text + " / " + ShownKinds());
                    core.CharacterFilter.FakeLevel = 126;
                    Frames(300);
                    Check("1.12, at level 126 the ! and its diamond are gray: the task is far below you", ShownKinds() == "arrow,edge,edge,pic:bang_gray,pic:diamond_gray,text,text", ShownKinds());
                    core.CharacterFilter.FakeLevel = 60;
                    Frames(300);
                    Check("...at level 60 green: somewhat below you", ShownKinds() == "arrow,edge,edge,pic:bang_green,pic:diamond_green,text,text", ShownKinds());
                    core.CharacterFilter.FakeLevel = 50;
                    Frames(300);
                    core.Type("/wp icon question");
                    Frames(300);
                    Check("...whatever icon is chosen for your own waypoints", ShownKinds() == "arrow,edge,edge,pic:bang,pic:diamond,text,text", ShownKinds());
                    core.Type("/wp icon off");
                    Frames(300);
                    Check("/wp icon off: no ! either, a diamond alone", ShownKinds() == "arrow,edge,edge,pic:diamond,text,text", ShownKinds());
                    core.Type("/wp icon bang");
                    core.Type("/wp quest back");
                    Frames(1500);
                    Check("the portal on the way to him: a diamond, no icon", w.Label("lblQuestStep").Text == "1 of 4: Use Escape Portal"
                        && Kinds().IndexOf("pic:bang", StringComparison.Ordinal) < 0 && Kinds().IndexOf("pic:question", StringComparison.Ordinal) < 0
                        && Shown("pic:diamond").Count == 1, w.Label("lblQuestStep").Text + " / " + Kinds());
                    core.Type("/wp quest clear");
                    core.Type("/wp here");
                    StandAt(stand.Offset(30, 0, 0));
                    Frames(300);
                    core.CharacterFilter.FakeLevel = 126;
                    Frames(300);
                    Check("a waypoint of your own: the icon you chose and a diamond as it comes, at any level, and nothing kept from the quest", Kinds() == "arrow,edge,edge,pic:bang,pic:diamond,text,text", Kinds());
                    core.CharacterFilter.FakeLevel = 50;
                    core.Type("/wp clear");
                }
                // back to the kill step, the way a click on the row's button gets there
                StandAt(stand);
                kill.ClickRow(1, Engine.TrackGoColumn);
                Frames(300);
                Check("(the kill step again, for what follows)", w.Label("lblQuestStep").Text == "3 of 4: Kill 50 Drudge Ravener (14 of 50)" && far.Text == placeLine
                    && core.Actions.Parsed.Count == sent, w.Label("lblQuestStep").Text + " / " + far.Text + " / " + placeLine);
                core.CharacterFilter.FakeLevel = 126;
                Chat.Clear();
            }
            // the other one: the server's description says nothing ("kill counter"), so the row has the flag's name,
            // and the button still knows whose task it is
            Chat.Clear();
            kill.ClickRow(2, Engine.TrackGoColumn);
            Check("Waypoint on a task whose row has only the flag's name: its quest, at the kill step, none killed yet", w.Label("lblQuest").Text == "Isin Dule: Fortified Mana Forge Key #2"
                && w.Label("lblQuestStep").Text == "4 of 11: Kill 1 Shadow Engineer (0 of 1)" && Said("[WP] Step 4 of 11: Kill 1 Shadow Engineer (0 of 1)."),
                w.Label("lblQuest").Text + " / " + w.Label("lblQuestStep").Text + " / " + AllChat);
            core.Type("/wp quest clear");
            core.Type("/wp clear");
            Check("(the quest dropped again, for what follows)", w.Label("lblQuest").Text == "No quest" && w.Label("lblTarget").Text == "No waypoint", w.Label("lblQuest").Text + " / " + w.Label("lblTarget").Text);
            Chat.Clear();

            tabs.Open("Once");
            Game("You have killed 49 Drudge Raveners! You must kill 50 to complete your task.\n", "You have killed 50 Drudge Raveners! Your task is complete!\n");
            Check("out of view the list is not touched", kill.Line(1) == "Drudge Raveners Kill Task | In progress | 14 of 50 [Waypoint]");
            tabs.Open("KillTask");
            Check("back in view it is brought up to date: complete, green, and with its button", kill.Line(1) == "Drudge Raveners Kill Task | Complete | 50 of 50 [Hand in]" && Green(kill, 1)
                && Gold(kill, 1) && kill.Clears == clears, kill.Line(1));
            Check("the other complete one has no quest on record, so no button", kill.Line(0) == "Tumerok Kill Counter | Complete | 25 of 25" && Green(kill, 0) && NoButton(kill, 0), kill.Line(0));

            // ---- a click on a row says all about it in chat
            Chat.Clear();
            kill.ClickRow(1, 0);
            Check("a click on a kill task", Chat.Count == 1 && Chat[0] == "[WP] Drudge Raveners Kill Task [killtaskdrudgeraveners_0507]: 50 of 50 killed, complete. Last kill Nov 30, 12:05 AM.", AllChat);
            tabs.Open("Timed");
            Chat.Clear();
            timed.ClickRow(1, 2);
            Check("a click on a timer", Chat.Count == 1 && Chat[0] == "[WP] Wait time to receive rewards for Aerbax Citadel [aerbaxcompletedwait]: on a timer, 18h 55m left (ready Nov 30, 7:00 PM). "
                + "Solved 3 times, last Nov 29, 11:00 PM. Again after 20 hours.", AllChat);
            tabs.Open("Once");
            Chat.Clear();
            once.ClickRow(0, 0);
            Check("a click on a one-time quest", Chat.Count == 1 && Chat[0] == "[WP] Access granted to the Atlan's Laboratory [accessatlanslaboratory]: done Nov 12, 12:00 PM.", AllChat);

            // ---- 1.7: a click on a row's button. Restart: the quest whose timer ran out, from its first step
            tabs.Open("Timed");
            Chat.Clear();
            timed.ClickRow(4, Engine.TrackGoColumn);
            Check("a click where a button would be, on a row without one, is a click on the row", Chat.Count == 1 && Chat[0].StartsWith("[WP] Completed Colosseum [completedcolosseum]: ready.", StringComparison.Ordinal)
                && w.Label("lblQuest").Text == "No quest", AllChat);
            Chat.Clear();
            timed.ClickRow(0, 0);
            Check("a click on the name of a row that has a button is a click on the row too", Chat.Count == 1 && Chat[0].StartsWith("[WP] killtasktormentedshadowswait: ready.", StringComparison.Ordinal)
                && w.Label("lblQuest").Text == "No quest", AllChat);
            Chat.Clear();
            timed.ClickRow(0, Engine.TrackGoColumn);
            Check("a click on Restart starts the quest: said in chat with its steps", Chat.Count >= 5 && Chat[0].StartsWith("[WP] Quest: Corrupted Crystal of Torments: Crystal Artifact of Torment.", StringComparison.Ordinal)
                && Chat[2] == "[WP] 2. Kill 20 Tormented Shadow" && Chat[4].StartsWith("[WP] Step 1 of 3: Use Corrupted Crystal of Torments.", StringComparison.Ordinal), AllChat);
            Check("...and shown on the Quests tab", w.Label("lblQuest").Text == "Corrupted Crystal of Torments: Crystal Artifact of Torment"
                && w.Label("lblQuestStep").Text.StartsWith("1 of 3: Use Corrupted Crystal of Torments", StringComparison.Ordinal), w.Label("lblQuest").Text + " / " + w.Label("lblQuestStep").Text);
            Check("nothing went to the server for it", core.Actions.Parsed.Count == 0);
            // 1.7.1: the pickup timer of a key. A step of a hand-in loots that key, so the hand-in is the row's quest.
            Chat.Clear();
            timed.ClickRow(5, Engine.TrackGoColumn);
            Check("a pickup timer's Restart starts the quest that gets the thing", w.Label("lblQuest").Text == "Intercepted Note for Barsinni"
                && Said("[WP] Quest: Intercepted Note for Barsinni.") && Said("Acolyte Herren's Key") && AllChat.IndexOf("quests on record", StringComparison.Ordinal) < 0,
                w.Label("lblQuest").Text + " / " + AllChat);
            // Hand in: a kill task with its kills done. The table has two quests that count on this counter: the kill
            // task itself, and one that takes two of this NPC's tasks together. The one that counts on nothing else is it.
            tabs.Open("KillTask");
            Chat.Clear();
            kill.ClickRow(1, Engine.TrackGoColumn);
            Check("a click on Hand in starts the kill task at the step after the killing: back to the NPC", w.Label("lblQuest").Text == "Drudge Ravener kill task (Jarvis Hammerstone)"
                && w.Label("lblQuestStep").Text.StartsWith("4 of 4: Go back to Jarvis Hammerstone", StringComparison.Ordinal)
                && Said("[WP] Step 4 of 4: Go back to Jarvis Hammerstone."), w.Label("lblQuestStep").Text + " / " + AllChat);
            Check("...the task itself, with no list to pick from", Chat.Count >= 6 && Chat[0].StartsWith("[WP] Quest: Drudge Ravener kill task (Jarvis Hammerstone).", StringComparison.Ordinal)
                && Chat[3] == "[WP] 3. Kill 50 Drudge Ravener" && AllChat.IndexOf("quests on record", StringComparison.Ordinal) < 0, AllChat);
            core.Type("/wp quest clear");
            core.Type("/wp clear");
            Check("(the quest dropped again, for what follows)", w.Label("lblQuest").Text == "No quest" && w.Label("lblTarget").Text == "No waypoint", w.Label("lblQuest").Text + " / " + w.Label("lblTarget").Text);
            tabs.Open("Once");
            Chat.Clear();

            // ---- Refresh sends /myquests as it comes (since 1.6.1); the box on Options switches that off
            FakeCheckBox send = w.Box("chkTrackSend");
            Check("the switch is on the Options tab, ticked as it comes, and worded as the chat line quotes it", send.Checked && send.Text.IndexOf("Refresh sends /myquests", StringComparison.Ordinal) >= 0
                && send.Pages[0] == top.Labels.IndexOf("Options"), send.Text);
            Check("with it on, nothing has been sent so far: not at login, not for the list read from chat, not for a search or a click", core.Actions.Parsed.Count == 0);
            send.Tick();
            Frames(2200);
            Check("unticking it is a setting, saved for this character", !send.Checked && File.ReadAllText(Path.Combine(dataDir, "YourServer_YourTrackerCharacter.ini")).Contains("TrackerRefreshSends=false"));
            Chat.Clear();
            w.Button("btnTrackRefresh").Press();
            Check("Refresh with sending off: nothing goes to the server", core.Actions.Parsed.Count == 0);
            Check("...and two lines say how the tracker is filled and how to switch sending back on", Chat.Count == 2 && Chat[0] == "[WP] Refresh is set to send nothing. Type /myquests in chat and the tracker reads the answer."
                && Chat[1].IndexOf("tick \"Refresh sends /myquests\" on the Options tab", StringComparison.Ordinal) > 0, AllChat);
            send.Tick();
            Frames(2200);
            Check("ticking it again is saved too", send.Checked && File.ReadAllText(Path.Combine(dataDir, "YourServer_YourTrackerCharacter.ini")).Contains("TrackerRefreshSends=true"));
            Check("ticking it sends nothing by itself", core.Actions.Parsed.Count == 0);

            utc = T0 + 900;
            Chat.Clear();
            w.Button("btnTrackRefresh").Press();
            Check("Refresh with sending on: /myquests goes through Decal's chat line, once", core.Actions.Parsed.Count == 1 && core.Actions.Parsed[0] == "/myquests");
            Check("the window says it asked; chat says nothing", line.Text == "Asked the server for /myquests..." && Chat.Count == 0, line.Text);
            Frames(300);
            lines[7] = QLine("killtaskdrudgeraveners_0507", 3, T0 + 880, "Drudge Raveners Kill Task", 50, 0);        // handed in and taken again
            Check("the answer to the plugin's own question is kept out of chat, every line", Game(lines) == 17);
            w.Button("btnTrackRefresh").Press();
            Check("a click while the answer comes in sends nothing more", core.Actions.Parsed.Count == 1);
            Frames(1800);
            Check("one line says what came", Chat.Count == 2 && Chat[0] == "[WP] Still waiting for the last /myquests." && Chat[1] == "[WP] Tracker: 17 quests. Timed 7 (3 on timer), KillTask 4, Once 6.", AllChat);
            tabs.Open("KillTask");
            Check("the lists are the new ones", kill.Line(0) == "Tumerok Kill Counter | Complete | 25 of 25" && kill.Line(1) == "Drudge Raveners Kill Task | In progress | 3 of 50 [Waypoint]", kill.Line(1));
            Check("...the kill task that was taken again has Waypoint, not Hand in, and is no longer green", Gold(kill, 1) && Plain(kill, 1));
            tabs.Open("Timed");
            int shadows = -1;
            for (int i = 0; i < timed.RowCount; i++) if (timed.Rows[i].Cells[0].Text == "killtasktormentedshadowswait") shadows = i;
            Check("a list filled anew has its buttons from the start", shadows >= 0 && timed.Line(shadows) == "killtasktormentedshadowswait | Ready |  [Restart]" && Gold(timed, shadows)
                && Green(timed, shadows) && timed.Rows[shadows].Cells[Engine.TrackGoColumn].Sets == 2, shadows < 0 ? "not there" : timed.Line(shadows));
            // the kill task's own timer, long run out, on a list that has the task's counter: the task is under way again,
            // so its timer is ready and there is nothing to restart. (Three quests on record go by that timer; the two
            // that take several of this NPC's tasks together are not what the row is about.)
            List<string> chatBefore = new List<string>(Chat);
            string[] under = (string[])lines.Clone();
            under[5] = QLine("killtaskdrudgeravenerswait_0507", 1, T0 - 80000, "quest timer", -1, 72000);
            Game(under);
            Frames(1800);
            int wait = -1;
            for (int i = 0; i < timed.RowCount; i++) if (timed.Rows[i].Cells[0].Text == "killtaskdrudgeravenerswait_0507") wait = i;
            Check("a kill task that is under way has no Restart on its timer", wait >= 0 && timed.Line(wait) == "killtaskdrudgeravenerswait_0507 | Ready | " && Green(timed, wait)
                && NoButton(timed, wait), wait < 0 ? "not there" : timed.Line(wait));
            under[7] = QLine("killtasksoldiercount", 1, T0 - 4000000, "kill counter", 1, 0);                       // handed in: the server took the counter away
            Game(under);
            Frames(1800);
            wait = -1;
            for (int i = 0; i < timed.RowCount; i++) if (timed.Rows[i].Cells[0].Text == "killtaskdrudgeravenerswait_0507") wait = i;
            Check("...and once the counter is gone it has: the task can be taken again", wait >= 0 && timed.Line(wait) == "killtaskdrudgeravenerswait_0507 | Ready |  [Restart]"
                && Gold(timed, wait), wait < 0 ? "not there" : timed.Line(wait));
            Chat.Clear();
            timed.ClickRow(wait, Engine.TrackGoColumn);
            Check("...a click starts the kill task itself, from its first step, with no list", w.Label("lblQuest").Text == "Drudge Ravener kill task (Jarvis Hammerstone)"
                && AllChat.IndexOf("quests on record", StringComparison.Ordinal) < 0 && Said("[WP] 3. Kill 50 Drudge Ravener"), w.Label("lblQuest").Text + " / " + AllChat);
            core.Type("/wp quest clear");
            core.Type("/wp clear");
            Game(lines);                                    // the list as it was, and the chat, for what follows
            Frames(1800);
            Chat.Clear();
            Chat.AddRange(chatBefore);
            tabs.Open("KillTask");
            Check("a listing nobody asked the plugin for is not hidden", Game(lines) == 0);
            Frames(1800);
            Check("...and gets no line", Chat.Count == 2);
            Check("@myquests is the same command to the game, and to the plugin", !core.Type("@myquests") && Game(lines) == 0);
            Frames(1800);
            Check("...so its answer gets its line", Chat.Count == 3 && Chat[2] == "[WP] Tracker: 17 quests. Timed 7 (3 on timer), KillTask 4, Once 6.", AllChat);
            Check("other commands of the game's are none of the plugin's business", !core.Type("/myquests now") && !core.Type("/myquest") && Game(lines) == 0);
            Frames(1800);
            Check("...their answers get no line", Chat.Count == 3, AllChat);
            Check("the server's two short answers are never hidden", Game("Quest list is empty.\n") == 0 && Game("The command \"myquests\" is not currently enabled on this server.\n") == 0);
            Check("an empty list empties the lists", kill.RowCount == 0 && line.Text == "Timed 0, KillTask 0, Once 0. Listed just now.", line.Text);
            Game(lines);
            Frames(1800);

            // a chat line that can't be had
            core.Actions.ParseThrows = true;
            Chat.Clear();
            w.Button("btnTrackRefresh").Press();
            Check("Decal refusing the send is said, not thrown", Chat.Count == 1 && Chat[0].StartsWith("[WP] Couldn't send /myquests (the chat line is busy).", StringComparison.Ordinal), AllChat);
            core.Actions.ParseThrows = false;
            send.Tick();
            w.Button("btnTrackRefresh").Press();
            core.Type("/wp tracker refresh");
            Check("switched off again: nothing is sent", core.Actions.Parsed.Count == 1 && !send.Checked);
            core.Type("/wp tracker send on");
            Check("the command and the box are one setting", send.Checked);
            core.Type("/wp tracker refresh");
            Check("/wp tracker refresh sends it too", core.Actions.Parsed.Count == 2 && core.Actions.Parsed[1] == "/myquests");
            Game(lines);
            Frames(1800);
            core.Type("/wp tracker send off");
            Check("...and off", !send.Checked);

            // ---- the place in a list is kept when a new listing comes in, and let go when the search changes
            tabs.Open("Timed");
            timed.ScrollPosition = 3;
            Game(lines);
            Frames(1800);
            Check("a new listing: the list stays where it was scrolled to", timed.ScrollPosition == 3 && timed.RowCount == 7);
            box.Type("a");
            Frames(400);
            Check("a new search starts at the top", timed.ScrollPosition == 0);
            box.Type("");
            Frames(400);

            // ---- a view system that doesn't say when a tab is opened: the plugin looks for itself
            tabs.Mute = true;
            top.Mute = true;
            box.Type("drudge");
            Frames(400);
            Check("the search is in; the tab in view has it", timed.RowCount == 0);
            tabs.ActiveTab = 2;
            Check("a tab opened without a word: not filled at once", once.RowCount == 6);
            Frames(400);
            Check("...but within a moment", once.RowCount == 1 && once.Line(0) == "eventdrudgekiller | Done | Nov 5, 2026", once.RowCount.ToString());
            box.Type("");
            Frames(400);
            top.ActiveTab = 0;
            Game(lines);
            Frames(1800);
            int onceClears = once.Clears;
            top.ActiveTab = MainView.TrackerPage;
            Frames(400);
            Check("the same for the window's own tabs", once.Clears == onceClears + 1 && once.RowCount == 6);
            tabs.Mute = false;
            top.Mute = false;

            // ---- a view system that can't say which tab is open: every list is kept filled
            tabs.Blind = true;
            top.Blind = true;
            box.Type("kill");
            Frames(400);
            Check("no telling which tab is open: all three lists are kept up to date", timed.RowCount == 1 && kill.RowCount == 4 && once.RowCount == 3);
            tabs.Blind = false;
            top.Blind = false;
            box.Type("");
            Frames(400);

            // ---- another character has its own list; this one's comes back from its file
            core.CharacterFilter.LogOut();
            core.CharacterFilter.FakeName = "Other";
            core.CharacterFilter.Login();
            Frames(300);
            Check("another character: no list, and none shown", line.Text == Engine.TrackNoList && once.RowCount == 0 && !File.Exists(Path.Combine(dataDir, "YourServer_Other_quests.txt")), line.Text);
            Check("...and the switch is that character's own: the first has it off, this one never touched it", send.Checked);
            w.Button("btnTrackRefresh").Press();
            Check("a character new to the plugin: Refresh sends /myquests at the first click", core.Actions.Parsed.Count == 3 && core.Actions.Parsed[2] == "/myquests");
            Check("...and the answer is kept out of chat", Game(QLine("aercyno", 1, T0, "Aerlinthe Cynosure", -1, 72000)) == 1);
            Frames(1800);
            Check("its listing goes to its own file", File.ReadAllLines(Path.Combine(dataDir, "YourServer_Other_quests.txt")).Length == 4 && File.ReadAllLines(file).Length == 20);
            tabs.Open("Timed");
            Check("...and its own lists", timed.RowCount == 1 && timed.Line(0).StartsWith("Aerlinthe Cynosure | On timer | ", StringComparison.Ordinal), timed.RowCount > 0 ? timed.Line(0) : "");
            core.CharacterFilter.LogOut();
            core.CharacterFilter.FakeName = "YourTrackerCharacter";
            utc = T0 + 86400;
            core.CharacterFilter.Login();
            Frames(300);
            Check("back on the first: the list is there from the file, a day older", line.Text == "Timed 7 (1 on timer), KillTask 4, Once 6. Listed 23 h ago." && timed.RowCount == 7
                && timed.Line(0) == "Stipend Timer | On timer | 27d 0h", line.Text + " / " + (timed.RowCount > 0 ? timed.Line(0) : ""));
            Check("...and its switch is off, as it left it", !send.Checked);

            // ---- kills that moved are written down on the way out
            Game("You have killed 4 Drudge Raveners! You must kill 50 to complete your task.\n");
            plugin.TestShutdown();
            Check("shutdown writes the count that moved", File.ReadAllText(file).Contains("Q\tkilltaskdrudgeraveners_0507\t4\t" + (T0 + 86400) + "\t50\t0\tDrudge Raveners Kill Task"));
            Check("in all of that, the only thing ever sent was /myquests, on clicks on Refresh", core.Actions.Parsed.Count == 3 && core.Actions.Parsed[0] == "/myquests" && core.Actions.Parsed[1] == "/myquests"
                && core.Actions.Parsed[2] == "/myquests");

            // ---- no window: the tracker works by chat
            ViewSystemSelector.FailCreate = true;
            NewPlugin();
            core.CharacterFilter.FakeName = "YourTrackerCharacter";
            plugin.TestStartup();
            StandAt(0xBC9E0019, EmilyX, EmilyY - 100, EmilyZ);
            core.CharacterFilter.Login();
            Frames(300);
            ViewSystemSelector.FailCreate = false;
            Chat.Clear();
            core.Type("/wp tracker");
            Check("without the window: /wp tracker has the list from the file", Chat.Count == 2 && Chat[0] == "[WP] Tracker: 17 quests, listed 23 h ago. Timed 7 (1 on timer), KillTask 4, Once 6.", AllChat);
            Chat.Clear();
            core.Type("/wp tracker drudge raveners");
            Check("...and looks a quest up", Chat.Count == 1 && Chat[0].StartsWith("[WP] Drudge Raveners Kill Task [killtaskdrudgeraveners_0507]: 4 of 50 killed.", StringComparison.Ordinal), AllChat);
            Game(lines);
            Frames(1800);
            plugin.TestShutdown();

            // ---- a view system that won't hand over the notebooks: the window is made all the same, and
            // every list is kept filled, since there is no telling which tab is open
            ViewSystemSelector.Withheld.Add("nbMain");
            ViewSystemSelector.Withheld.Add("nbTrack");
            NewPlugin();
            core.CharacterFilter.FakeName = "YourTrackerCharacter";
            plugin.TestStartup();
            ViewSystemSelector.Withheld.Clear();
            StandAt(0xBC9E0019, EmilyX, EmilyY - 100, EmilyZ);
            core.CharacterFilter.Login();
            Frames(300);
            FakeView bare = Window;
            Check("no notebooks to ask: the window is there", bare != null && !bare.IsDisposed && bare != null && bare.Label("lblTarget").Text == "No waypoint");
            Check("...with all three lists filled from the file", bare.List("lstTimed").RowCount == 7 && bare.List("lstKillTask").RowCount == 4 && bare.List("lstOnce").RowCount == 6);
            bare.Edit("txtTrack").Type("kill");
            Frames(400);
            Check("...and all three following the search", bare.List("lstTimed").RowCount == 1 && bare.List("lstKillTask").RowCount == 4 && bare.List("lstOnce").RowCount == 3);
            plugin.TestShutdown();
        }
        finally
        {
            Engine.UtcClock = realClock;
            TrackRules.Local = realZone;
            ViewSystemSelector.FailCreate = false;
            ViewSystemSelector.Withheld.Clear();
        }
        string logged = File.Exists(errors) ? File.ReadAllText(errors).Substring((int)errorBytes) : "";
        string[] entries = logged.Split(new string[] { "  WaypointMarker " + Engine.Version + "  " }, StringSplitOptions.None);
        Check("the only errors on the way: the window that was made to fail, and the two notebooks that were withheld", entries.Length == 4
            && entries[1].Contains("no window today") && entries[2].Contains("no control called nbMain") && entries[3].Contains("no control called nbTrack"), logged);
    }

    // ============================================================================================
    /// <summary>
    /// The picks of experience through the real plugin and the real window code (1.13): the table out of the DLL,
    /// the level and the pack as Decal has them, the XP tab and its list, the tracker's stars, /wp xp, and what
    /// goes to the server in all of it: /myquests on a click on Refresh, and nothing else.
    /// </summary>
    static void XpSession()
    {
        section = "xp";
        string errors = Path.Combine(dataDir, "errors.txt");
        long errorBytes = File.Exists(errors) ? new FileInfo(errors).Length : 0;
        Engine.UtcSource realClock = Engine.UtcClock;
        TrackRules.LocalTime realZone = TrackRules.Local;
        Engine.UtcClock = delegate { return utc; };
        TrackRules.Local = delegate(DateTime t) { return t.AddHours(-6); };
        try
        {
            utc = T0;
            NewPlugin();
            core.CharacterFilter.FakeName = "YourXpCharacter";
            core.CharacterFilter.FakeLevel = 250;
            plugin.TestStartup();
            StandAt(0xBC9E0019, EmilyX, EmilyY - 100, EmilyZ);
            FakeView w = Window;
            core.CharacterFilter.Login();
            Frames(300);
            string ini = Path.Combine(dataDir, "YourServer_YourXpCharacter.ini");
            FakeNotebook top = w.Book("nbMain"), tabs = w.Book("nbTrack");
            FakeList xp = w.List("lstXp"), timed = w.List("lstTimed");
            FakeStaticText line = w.Label("lblXp");
            Check("the XP page: fourth of the window's tabs, between Tracker and Options", top.Labels.IndexOf("XP") == MainView.XpPage && MainView.XpPage == MainView.TrackerPage + 1
                && top.Labels.IndexOf("Options") == MainView.XpPage + 1 && xp.Pages[0] == MainView.XpPage && xp.Books.Count == 1);
            Check("its list: the pick, what it pays, where it stands, and a column for the button", xp.ColCount == 4 && xp.ColumnWidths[0] == WindowLayout.ColXp && xp.ColumnWidths[1] == WindowLayout.ColXpAmount
                && xp.ColumnWidths[2] == WindowLayout.ColXpStatus && xp.ColumnWidths[3] == WindowLayout.ColXpGo && Engine.XpGoColumn == 3);
            Check("a Refresh of its own, and a line under the list", w.Button("btnXpRefresh").Text == "Refresh" && w.Button("btnXpRefresh").Pages[0] == MainView.XpPage && line.Pages[0] == MainView.XpPage
                && w.Label("lblXpHint").Text == "Best XP for your level on top. Click Go to start, or a quest name for details.");
            int inventoryReads = core.WorldFilter.InventoryReads;
            Frames(8000);
            Check("on another tab: no list is made, and the pack is not looked into for it", xp.RowCount == 0 && xp.Clears == 0 && line.Text == "" && core.WorldFilter.InventoryReads == inventoryReads,
                xp.RowCount + " rows, " + (core.WorldFilter.InventoryReads - inventoryReads) + " reads");

            // ---- the tab is opened: every pick of the stock table, as it is to a level 250 character with no quest list
            top.Open("XP");
            Check("opening the XP tab fills the list at once: every pick is open, as far as anyone knows", xp.RowCount == 54 && core.WorldFilter.InventoryReads == inventoryReads + 1, xp.RowCount.ToString());
            Check("the best first: a whole level for the three that are worth saving (a name too long for its column is cut)", xp.Line(0) == "Arbitrator's Augmentation Token for Master Arbitrator | 2.37B | Save for 274 [Go]"
                && xp.Line(1) == "Experience Certificate for Agent Dravos or Agent of the... | 2.37B | Save for 274 [Go]" && xp.Line(2) == "Experience Orders for Royal Guard | 2.37B | Save for 274 [Go]",
                xp.Line(0) + " / " + xp.Line(1) + " / " + xp.Line(2));
            Check("...then the dailies by what they pay at 250", xp.Line(3) == "Corrupted Essence for Francois di Terli or 2 others | 1.63B | Ready [Go]"
                && xp.Line(4) == "Lesser Corrupted Essence for Francois di Terli or 2 others | 1.30B | Ready [Go]" && xp.Line(5) == "Shade of Antemy | 1.18B | Ready [Go]",
                xp.Line(3) + " / " + xp.Line(4) + " / " + xp.Line(5));
            Check("a timer that is off is green, one to save is not, and every row has its button in gold", Green(xp, 3) && Green(xp, 5) && Plain(xp, 0) && Gold(xp, 0) && Gold(xp, 3) && Gold(xp, 53));
            Check("the line under it: the level, the count, and what is missing", line.Text == "Level 250: 54 open. No quest list yet, so timers aren't known: click Refresh.", line.Text);
            Check("nothing in chat, nothing marked, nothing sent", Chat.Count == 0 && w.Label("lblTarget").Text == "No waypoint" && core.Actions.Parsed.Count == 0, AllChat);
            int xpClears = xp.Clears, xpAdded = xp.Added;
            Frames(2 * Engine.XpPackMs);
            Check("left alone, the list is filled once and stands", xpClears == 1 && xp.Clears == xpClears && xp.Added == xpAdded && xpAdded == 54, xp.Clears + " clears, " + xp.Added + " rows added");

            // ---- the pack, as Decal has it
            inventoryReads = core.WorldFilter.InventoryReads;
            FakeList.Cell[] essence = xp.Rows[3].Cells, shade = xp.Rows[5].Cells;
            int nameSets = essence[0].Sets, figureSets = essence[1].Sets, statusSets = essence[2].Sets, shadeSets = shade[0].Sets + shade[1].Sets + shade[2].Sets + shade[3].Sets;
            Carry("Corrupted Essence", 44470, 100);
            Carry("Pyreal", 273, 25000);
            Frames(Engine.XpPackMs + 1200);
            Check("a hundred essences in the pack: seen within a few seconds, and said", xp.Line(3) == "Corrupted Essence for Francois di Terli or 2 others | 1.63B | In pack [Go]" && Green(xp, 3), xp.Line(3));
            Check("...read in one go every few seconds, not item by item", core.WorldFilter.InventoryReads > inventoryReads && core.WorldFilter.InventoryReads <= inventoryReads + 2,
                (core.WorldFilter.InventoryReads - inventoryReads).ToString());
            Check("...and only the cell whose words changed was written: the list was not filled again, the row's other cells and the other rows were left alone", xp.Clears == xpClears
                && essence[2].Sets == statusSets + 1 && essence[1].Sets == figureSets && essence[0].Sets == nameSets && shade[0].Sets + shade[1].Sets + shade[2].Sets + shade[3].Sets == shadeSets,
                (xp.Clears - xpClears) + " clears; status cell " + (essence[2].Sets - statusSets) + ", figure cell " + (essence[1].Sets - figureSets));
            WorldObject orders = Carry("Experience Orders", 37536, 1);
            Frames(Engine.XpPackMs + 1200);
            Check("one to save that is in the pack: its row says so and turns green, where it stands", xp.Line(2) == "Experience Orders for Royal Guard | 2.37B | In pack [Go]" && Green(xp, 2) && Plain(xp, 0)
                && Gold(xp, 2) && xp.Clears == xpClears, xp.Line(2));
            core.WorldFilter.Inventory.Remove(orders);
            Frames(Engine.XpPackMs + 1200);
            Check("...and is plain again when the thing has left the pack", xp.Line(2) == "Experience Orders for Royal Guard | 2.37B | Save for 274 [Go]" && Plain(xp, 2) && Gold(xp, 2) && Green(xp, 3)
                && xp.Clears == xpClears, xp.Line(2));
            WorldObject lesser = Carry("Lesser Corrupted Essence", 44469, 10);
            Frames(Engine.XpPackMs + 1200);
            Dictionary<string, bool> names = new Dictionary<string, bool>();
            for (int i = 0; i < xp.RowCount; i++) names[xp.Rows[i].Cells[0].Text] = true;
            Check("ten of the lesser essence: its row moves down to what ten of them get, and the rows it passed move up, each written where it now stands",
                xp.Line(4) == "Shade of Antemy | 1.18B | Ready [Go]" && XpLine(xp, "Lesser Corrupted") == "Lesser Corrupted Essence for Francois di Terli or 2 others | 130M | In pack [Go]"
                && xp.RowCount == 54 && names.Count == 54 && xp.Clears == xpClears, xp.Line(4) + " / " + XpLine(xp, "Lesser Corrupted") + " / " + names.Count + " names");
            core.WorldFilter.Inventory.Remove(lesser);
            Frames(Engine.XpPackMs + 1200);
            Check("...and back up when they have left the pack", xp.Line(4) == "Lesser Corrupted Essence for Francois di Terli or 2 others | 1.30B | Ready [Go]"
                && xp.Line(5) == "Shade of Antemy | 1.18B | Ready [Go]" && xp.Clears == xpClears, xp.Line(4) + " / " + xp.Line(5));

            // ---- Refresh on this page is the tracker's: /myquests, once, and the answer read
            Chat.Clear();
            xp.ScrollPosition = 7;              // the player has scrolled down the list
            w.Button("btnXpRefresh").Press();
            Check("Refresh on the XP page sends /myquests through Decal's chat line, once", core.Actions.Parsed.Count == 1 && core.Actions.Parsed[0] == "/myquests");
            string[] answer =
            {
                QLine("cleansingthethronewaiting_1209", 4, T0 - 3600, "Cleansing the Throne wait timer", -1, 72000),
                QLine("corruptedessenceturnintimer", 2, T0 - 600, "Corrupted Essence turn in timer", -1, 86400),
                QLine("chdscompletedonce0608", 1, T0 - 900000, "Completed Colier Mine once", 1, 0),
                QLine("chdsfalatacotcharm0608", 7, T0 - 80000, "Falatacot charm timer", -1, 72000),
                QLine("jestermarkercomplete", 1, T0 - 900000, "Jester marker complete", 1, 0),
                QLine("celestialhandmember", 1, T0 - 9000000, "Celestial Hand member", 1, 0),
                QLine("stipendtimer_0812", 5, T0 - 172800, "Stipend Timer", -1, 2592000),
            };
            Check("the answer is kept out of chat", Game(answer) == 7);
            Frames(1800);
            Check("one line says what came", Chat.Count == 1 && Chat[0] == "[WP] Tracker: 7 quests. Timed 4 (3 on timer), KillTask 0, Once 3.", AllChat);
            Check("the list goes by it: two picks are done for this character", xp.RowCount == 52 && line.Text == "Level 250: 51 open, 1 on a timer. Quest list from just now.", xp.RowCount + " / " + line.Text);
            Check("...a list with fewer rows is filled anew, and stays where it was scrolled to", xp.Clears == xpClears + 1 && xp.ScrollPosition == 7, (xp.Clears - xpClears) + " clears, at " + xp.ScrollPosition);
            int row = xp.First().Split(new string[] { ", " }, StringSplitOptions.None).Length;     // (names have no commas)
            Check("(the list's names, to find rows by)", row == 52);
            Check("the hundred essences were handed in today: what the ones in the pack still get is ten at a time", XpLine(xp, "Corrupted Essence for") == "Corrupted Essence for Francois di Terli or 2 others | 163M | In pack [Go]",
                XpLine(xp, "Corrupted Essence for"));
            Check("...the lesser kind shares that timer: ten at a time too, and none in the pack", XpLine(xp, "Lesser Corrupted") == "Lesser Corrupted Essence for Francois di Terli or 2 others | 130M | Ready [Go]", XpLine(xp, "Lesser Corrupted"));
            Check("the first time had: what the times after pay", XpLine(xp, "Falatacot Blood") == "Falatacot Blood Prophetess Trinket for Roderick | 474M | Ready [Go]", XpLine(xp, "Falatacot Blood"));
            Check("the one on its timer is last, with how long", xp.Line(51) == "Shade of Antemy | 1.18B | in 19h 0m [Go]" && Plain(xp, 51) && Gold(xp, 51), xp.Line(51));
            Check("done for good: off the list", XpLine(xp, "Jester's Marker") == "" && XpLine(xp, "Corrupted Mana Shard") == "");

            // ---- the tracker's stars
            top.Open("Tracker");
            tabs.Open("Timed");
            Check("the Timed tab: a star and what it pays on the timers that are picks", timed.RowCount == 4 && timed.Line(0) == "* Cleansing the Throne wait timer, 1.18B | On timer | 19h 0m"
                && timed.Line(1) == "* Corrupted Essence turn in timer, 1.63B | On timer | 23h 50m" && timed.Line(2) == "Stipend Timer | On timer | 28d 0h"
                && timed.Line(3) == "* Falatacot charm timer, 474M | Ready |  [Restart]", timed.Line(0) + " / " + timed.Line(1) + " / " + timed.Line(2) + " / " + timed.Line(3));
            int clears = timed.Clears;
            Frames(600);                        // (the window has seen by now which tab is open: what follows is the engine's own telling)
            core.CharacterFilter.FakeLevel = 251;
            Frames(1200);
            Check("a level gained: the stars' figures move, in the rows as they stand", timed.Line(0) == "* Cleansing the Throne wait timer, 1.20B | On timer | 19h 0m" && timed.Line(2) == "Stipend Timer | On timer | 28d 0h"
                && timed.Line(3) == "* Falatacot charm timer, 481M | Ready |  [Restart]" && timed.Clears == clears, timed.Line(0) + " / " + timed.Line(3));
            core.CharacterFilter.FakeLevel = 250;
            Frames(1200);
            int reads = core.WorldFilter.InventoryReads;
            Frames(2 * Engine.XpPackMs);
            Check("with the XP tab closed again, the pack is left alone", core.WorldFilter.InventoryReads == reads);

            // ---- clicks
            top.Open("XP");
            Chat.Clear();
            xp.ClickRow(51, 0);
            Check("a click on a pick's name: what it is, in chat", Chat.Count == 1 && Chat[0] == "[WP] Shade of Antemy: 50% of a level (at most 1,695,225,700). Again after 20 hours. At level 250: 1.18B, in 19h 0m."
                && w.Label("lblQuest").Text == "No quest", AllChat);
            Chat.Clear();
            xp.ClickRow(51, Engine.XpGoColumn);
            Check("a click on Go: the same line, and its quest is started", Chat.Count >= 3 && Chat[0].StartsWith("[WP] Shade of Antemy: 50% of a level", StringComparison.Ordinal)
                && Chat[1].StartsWith("[WP] Quest: Shade of Antemy: ", StringComparison.Ordinal) && w.Label("lblQuest").Text.StartsWith("Shade of Antemy: ", StringComparison.Ordinal), AllChat);
            core.Type("/wp quest clear");
            core.Type("/wp clear");
            Chat.Clear();
            Check("/wp xp is the plugin's command", core.Type("/wp xp"));
            Check("the list in chat: the count, eight picks as links, and what comes off its timer next", Chat.Count == 10 && Chat[0] == "[WP] Best XP at level 250: 51 open, 1 on a timer."
                && Chat[1].StartsWith("[WP] 1. <Tell:IIDString:" + Engine.LinkId + ":X", StringComparison.Ordinal)
                && Chat[1].EndsWith(">Arbitrator's Augmentation Token for Master Arbitrator</Tell>: 2.37B. No timer. Save it for 274.", StringComparison.Ordinal)
                && Chat[9] == "[WP] 43 more open. Next off its timer: Shade of Antemy in 19h 0m. Click one, or /wp xp 1. /wp xp all lists every one.", AllChat);
            string link = Chat[4].Substring(Chat[4].IndexOf(":X", StringComparison.Ordinal) + 1, Chat[4].IndexOf('>') - Chat[4].IndexOf(":X", StringComparison.Ordinal) - 1);
            Chat.Clear();
            Check("a click on a line of it is ours, and starts that pick", core.ClickLink(Engine.LinkId, link) && Chat.Count >= 2 && w.Label("lblQuest").Text != "No quest", link + " / " + AllChat);
            core.Type("/wp quest clear");
            core.Type("/wp clear");

            // ---- a pick the server has switched off comes off the list; a bonus goes on every figure
            Chat.Clear();
            core.Type("/wp xp hide certificate");
            Check("/wp xp hide certificate: off the list at once", xp.RowCount == 51 && XpLine(xp, "Experience Certificate") == "" && Chat.Count == 1
                && Chat[0] == "[WP] Hidden: Experience Certificate for Agent Dravos or Agent of the Arcanum. /wp xp show certificate brings it back."
                && line.Text == "Level 250: 50 open, 1 on a timer, 1 hidden. Quest list from just now.", AllChat + " / " + line.Text);
            core.Type("/wp xp bonus 12");
            Check("/wp xp bonus 12: on every row", xp.Line(0) == "Arbitrator's Augmentation Token for Master Arbitrator | 2.65B | Save for 274 [Go]" && xp.Line(50) == "Shade of Antemy | 1.33B | in 19h 0m [Go]", xp.Line(0) + " / " + xp.Line(50));
            top.Open("Tracker");
            Check("...and on the tracker's stars", timed.Line(0) == "* Cleansing the Throne wait timer, 1.33B | On timer | 19h 0m", timed.Line(0));

            // ---- both are the character's own, and kept
            core.CharacterFilter.LogOut();
            Check("logging off writes them to the character's settings", File.Exists(ini) && File.ReadAllText(ini).Contains("XpBonus=12")
                && File.ReadAllText(ini).Contains("XpHide=experience certificate for agent dravos or agent of the arcanum"));
            core.CharacterFilter.FakeName = "AnotherXpCharacter";
            core.CharacterFilter.FakeLevel = 100;
            core.CharacterFilter.Login();
            Frames(300);
            top.Open("XP");
            Frames(1200);
            Check("another character: its own level (five picks are above it), nothing hidden, no bonus, no quest list", line.Text == "Level 100: 49 open. No quest list yet, so timers aren't known: click Refresh." && xp.RowCount == 49
                && XpLine(xp, "Experience Certificate").EndsWith(" | 68.8M | Save for 274 [Go]", StringComparison.Ordinal) && XpLine(xp, "Corrupted Essence for") == "", line.Text + " / " + XpLine(xp, "Experience Certificate"));
            core.CharacterFilter.LogOut();
            core.CharacterFilter.FakeName = "YourXpCharacter";
            core.CharacterFilter.FakeLevel = 250;
            core.CharacterFilter.Login();
            Frames(300);
            Frames(1200);
            Check("back on the first: its quest list from the file, its hidden pick and its bonus", xp.RowCount == 51 && line.Text == "Level 250: 50 open, 1 on a timer, 1 hidden, +12% counted. Quest list from just now."
                && XpLine(xp, "Experience Certificate") == "" && xp.Line(50) == "Shade of Antemy | 1.33B | in 19h 0m [Go]",
                xp.RowCount + " / " + line.Text);

            // ---- a view system that can't say which tab is open: the list is kept up to date all the same
            top.Blind = true;
            tabs.Blind = true;
            core.Type("/wp xp show all");
            Check("no telling which tab is open: the list follows anyway", xp.RowCount == 52 && XpLine(xp, "Experience Certificate") != "");
            top.Blind = false;
            tabs.Blind = false;
            core.Type("/wp xp bonus 0");
            plugin.TestShutdown();
            Check("in all of that, the only thing ever sent was /myquests, on the one click on Refresh", core.Actions.Parsed.Count == 1 && core.Actions.Parsed[0] == "/myquests");

            // ---- no window: by chat
            ViewSystemSelector.FailCreate = true;
            NewPlugin();
            core.CharacterFilter.FakeName = "YourXpCharacter";
            core.CharacterFilter.FakeLevel = 250;
            plugin.TestStartup();
            StandAt(0xBC9E0019, EmilyX, EmilyY - 100, EmilyZ);
            core.CharacterFilter.Login();
            Frames(300);
            Chat.Clear();
            core.Type("/wp xp");
            Check("no window: /wp xp works all the same, from the character's files", Chat.Count == 10 && Chat[0] == "[WP] Best XP at level 250: 51 open, 1 on a timer.", AllChat);
            Chat.Clear();
            core.Type("/wp xp shade");
            Check("...and starts a pick by its name", Chat.Count >= 3 && Chat[0].StartsWith("[WP] Shade of Antemy: 50% of a level", StringComparison.Ordinal) && Chat[1].StartsWith("[WP] Quest: Shade of Antemy: ", StringComparison.Ordinal), AllChat);
            plugin.TestShutdown();
            Check("nothing was sent without a window either", core.Actions.Parsed.Count == 0);
        }
        finally
        {
            Engine.UtcClock = realClock;
            TrackRules.Local = realZone;
            ViewSystemSelector.FailCreate = false;
        }
        string logged = File.Exists(errors) ? File.ReadAllText(errors).Substring((int)errorBytes) : "";
        Check("the only error on the way: the window that was made to fail", logged.Split(new string[] { "  WaypointMarker " + Engine.Version + "  " }, StringSplitOptions.None).Length == 2
            && logged.Contains("no window today"), logged);
    }

    /// <summary>The row of the XP list whose pick begins with these words, as the player reads it; "" when there is none.</summary>
    static string XpLine(FakeList list, string begins)
    {
        for (int i = 0; i < list.RowCount; i++)
            if (list.Rows[i].Cells[0].Text.StartsWith(begins, StringComparison.Ordinal)) return list.Line(i);
        return "";
    }

    // ============================================================================================
    /// <summary>A pixel of the picture the map's window shows, as red, green and blue.</summary>
    /// <summary>
    /// 1.17: is a pixel this color of the land as the map shows it (washed into the page at zoom mpp), under the
    /// page's fibre? The fibre takes a pixel up to 22% of the way to the rule's color, more or less as it lies.
    /// </summary>
    static bool Papered(int px, int rgb, double mpp)
    {
        int ground = MapAtlas.GradeOne(rgb, MapAtlas.WashAt(mpp));
        for (int shift = 16; shift >= 0; shift -= 8)
        {
            int g = (ground >> shift) & 255, r = (MapAtlas.Rule >> shift) & 255, v = (px >> shift) & 255;
            int far = g + (int)Math.Round((r - g) * MapAtlas.FibreStrength);
            if (v < Math.Min(g, far) - 2 || v > Math.Max(g, far) + 2) return false;
        }
        return px >= 0;
    }

    /// <summary>How many pixels in a box are near an ink of the page's (the letters', or the red one of a name the mouse is on).</summary>
    static int Inked(HudView v, int left, int top, int right, int bottom, int ink)
    {
        int n = 0;
        for (int y = top; y < bottom; y++)
            for (int x = left; x < right; x++)
            {
                int p = MapPixel(v, x, y);
                if (p < 0) continue;
                if (Math.Abs(((p >> 16) & 255) - ((ink >> 16) & 255)) <= 30 && Math.Abs(((p >> 8) & 255) - ((ink >> 8) & 255)) <= 30
                    && Math.Abs((p & 255) - (ink & 255)) <= 30) n++;
            }
        return n;
    }

    /// <summary>
    /// 1.19: the map window's controls laid out as they should be at a width: the buttons in one row in the bar, none
    /// over another and all inside the narrowest window; the filters' boxes, in their order, in so many rows under the
    /// bar, none over another, none past the window's width; the picture right under the last row.
    /// </summary>
    static bool MapControlsFit(HudView v, int width, int rows)
    {
        int right = 0, boxRight = 0, boxTop = -1, lastBottom = 0, rowsSeen = 0;
        foreach (HudControl c in v.Layout.Children)
        {
            if (c is HudPictureBox || c is HudStaticText) continue;
            if (c is HudButton)
            {
                if (c.Rect.Left < right || c.Rect.Top < 0 || c.Rect.Bottom > 24 || c.Rect.Right > 396 || c.Rect.Width < 20) return false;
                right = c.Rect.Right;
                continue;
            }
            if (c.Rect.Top != boxTop)
            {
                if (c.Rect.Top < 24 || (boxTop >= 0 && c.Rect.Top != boxTop + 18) || c.Rect.Left != 4) return false;
                boxTop = c.Rect.Top;
                boxRight = 0;
                rowsSeen++;
            }
            if ((boxRight > 0 && c.Rect.Left != boxRight + 4) || c.Rect.Right > width - 4 || c.Rect.Width != MapWindow.BoxWidth(((HudCheckBox)c).Text)) return false;
            boxRight = c.Rect.Right;
            lastBottom = c.Rect.Bottom;
        }
        return rowsSeen == rows && v.Picture.Rect.Top == 24 + 18 * rows && lastBottom <= v.Picture.Rect.Top;
    }

    static string MapControlsWhy(HudView v)
    {
        System.Text.StringBuilder b = new System.Text.StringBuilder();
        foreach (HudControl c in v.Layout.Children) b.Append(c.GetType().Name).Append(' ').Append(c.Rect.Left).Append(',').Append(c.Rect.Top).Append(',').Append(c.Rect.Width).Append(' ');
        return b.ToString();
    }

    static int MapPixel(HudView v, int x, int y)
    {
        ACImage image = v.Picture.Image;
        return image == null || x < 0 || y < 0 || x >= image.Width || y >= image.Height ? -1 : image.Pixels[y * image.Width + x] & 0xFFFFFF;
    }

    /// <summary>Frames until the line under the map no longer says the land is being read (it is read in a thread of its own).</summary>
    static bool WaitForLand(HudView v)
    {
        for (int i = 0; i < 1500; i++)
        {
            Frames(200);
            string line = v.Line.Text ?? "";
            if (!line.StartsWith("Reading the land", StringComparison.Ordinal) && MapPixel(v, 5, 5) != 0x6E8C55 && MapPixel(v, 5, 5) != -1) return true;
            System.Threading.Thread.Sleep(10);
        }
        return false;
    }

    /// <summary>
    /// The map through the real plugin and the real window code (1.16): the window of (a stand-in for) Virindi
    /// View Service, its picture from the made-up world's files, the mouse, the buttons and boxes, its size,
    /// closing and opening, logging off and in, shutting down, and no Virindi View Service at all.
    /// </summary>
    static void MapSession()
    {
        section = "map";
        string errors = Path.Combine(dataDir, "errors.txt");
        long errorBytes = File.Exists(errors) ? new FileInfo(errors).Length : 0;
        string folder = Path.Combine(Path.GetTempPath(), "wm-sim-map-" + Guid.NewGuid().ToString("N"));
        MapFixture.Write(folder, true);
        string cellFile = Path.Combine(folder, "client_cell_1.dat"), portalFile = Path.Combine(folder, "client_portal.dat");
        byte[] cellBefore = File.ReadAllBytes(cellFile), portalBefore = File.ReadAllBytes(portalFile);
        const int White = 0xFFFFFF, LitGrass = 0x7C9E57, Sea = 0x2D608B, Bar = 24, Line = 18;
        // 1.19: two rows of the filters' boxes under the buttons at the window's first width: the picture starts under them
        const int Rows = 18, Top = Bar + 2 * Rows;
        try
        {
            int windowsBefore = HudView.Created, picturesBefore = ACImage.Live, bitmapsBefore = Bitmap.Live, lookupsBefore = PluginCore.FolderLookups;
            NewPlugin();
            core.CharacterFilter.FakeName = "YourMapCharacter";
            plugin.TestStartup();
            HudView v = HudView.Last;
            Check("the map's window is made with the plugin: a window of Virindi's with a key of its own, hidden", HudView.Created == windowsBefore + 1 && v != null && v.Title == "Waypoint Map"
                && v.Key == "WaypointMarker.Map" && !v.Visible && !v.ShowInBar && v.UserResizeable && !v.UserMinimizable && v.Icon != null && v.Icon.Portal == 0x06000000 + 28630);
            if (v == null) return;
            Check("...430 by 436, and no smaller than 396 by 220", v.ClientArea.Width == 430 && v.ClientArea.Height == 436 && v.MinimumClientArea.Width == 396 && v.MinimumClientArea.Height == 220);
            string[] filterWords = { "Quests", "NPCs", "Vendors", "Towns", "Portals", "Dungeons", "Lifestones", "Landmarks", "Regions", "Favorites" };
            bool boxes = true;
            foreach (string w in filterWords) if (v.Box(w) == null || !v.Box(w).Checked) boxes = false;
            Check("its controls: seven buttons, a box for each of the ten filters (1.19; ticked, as the settings come), the picture and the line under it", v.Layout.Children.Count == 19
                && v.Button("-") != null && v.Button("+") != null && v.Button("Me") != null && v.Button("Mark") != null && v.Button("Up") != null && v.Button("Dn") != null && v.Button("Close") != null
                && boxes && v.Box("Places") == null && v.Picture != null && v.Line != null && v.Line.Text == "", v.Layout.Children.Count.ToString());
            Check("...the buttons in one row that fits the narrowest window, none over another; the boxes in rows under them, none over another, none past the window",
                MapControlsFit(v, 430, 2), MapControlsWhy(v));
            Check("...a box as wide as its word wants: the box and seven pixels a letter", MapWindow.BoxWidth("Quests") == 62 && v.Box("Lifestones").Rect.Width == 90 && MapWindow.FilterHeight == 18);
            Check("...the picture under them, the line under that", v.Picture.Rect.Left == 0 && v.Picture.Rect.Top == Top && v.Picture.Rect.Width == 430 && v.Picture.Rect.Height == 436 - Top - Line
                && v.Picture.Rect.Height == 358 && v.Line.Rect.Top == 436 - Line && v.Line.Rect.Bottom <= 436 && v.Line.Rect.Right <= 430);
            Check("the main window has a Map button, next to Clear", Window != null && Window.Button("btnMap").Text == "Map" && Window.Button("btnClear").Text == "Clear");

            // Westham of the made-up world: landblock 2030, in its middle
            StandAt(0x2030001C, 96, 96, 100);
            core.Actions.FakeHeading = 0;
            core.CharacterFilter.Login();
            Frames(500);
            core.Type("/wp status");
            Check("closed at login: nothing is drawn, and the game's files are not looked for (no folder, no registry), not by /wp status either", !v.Visible && v.Picture.Pictures == 0
                && v.Picture.Image == null && Bitmap.Live == bitmapsBefore && PluginCore.FolderLookups == lookupsBefore
                && Said("[WP] Map: the game's files aren't looked for before the map is opened. /wp map status looks now."), PluginCore.FolderLookups.ToString());
            Chat.Clear();
            Window.Button("btnMap").Press();
            Check("the Map button opens it, and says nothing", v.Visible && Chat.Count == 0);
            Frames(100);
            ACImage first = v.Picture.Image;
            Check("a picture comes at once, as big as the room for it", first != null && first.Width == 430 && first.Height == 358 && v.Picture.Pictures == 1);
            Check("...and now the plugin has looked for the game's folder: once", PluginCore.FolderLookups == lookupsBefore + 1, PluginCore.FolderLookups.ToString());
            Check("...you in its middle: the gold arrow", MapPixel(v, 215, 179) == Engine.YouGold);
            Check("the game's files aren't on this machine: the line under the map says so, and how to say where they are", v.Line.Text
                == "The game's files weren't found, so the land isn't drawn: /wp map dats <folder>. Drag to move, wheel to zoom, click to mark.", v.Line.Text);
            Frames(1500);
            Check("nothing changes: no more pictures are made, nothing more is looked for", v.Picture.Pictures == 1 && ReferenceEquals(v.Picture.Image, first) && Bitmap.Live == bitmapsBefore + 1
                && PluginCore.FolderLookups == lookupsBefore + 1);

            // where the files are
            Check("/wp map dats with the folder", core.Type("/wp map dats " + folder) && LastChat == "[WP] The game's files: " + folder + ". The map reads its land and rooms from there.", LastChat);
            string picked = Path.Combine(dataDir, "map_folder.txt");
            Check("...written down in the plugin's own folder, for the next time", File.Exists(picked) && File.ReadAllText(picked).Trim() == folder);
            Check("the land is read (in a thread of its own) and drawn, on the page", WaitForLand(v) && Papered(MapPixel(v, 195, 183), LitGrass, 6) && MapPixel(v, 215, 179) == Engine.YouGold
                && Papered(MapPixel(v, 120, 120), Sea, 6), v.Line.Text + " " + MapPixel(v, 195, 183).ToString("X6") + " " + MapPixel(v, 120, 120).ToString("X6"));
            // the page's aged edge and its rule (the pictures baked into the plugin): darker toward the corners
            int corner = MapPixel(v, 2, 2), inner = MapPixel(v, 120, 120);
            Check("...with the page's aged edge round it, out of the pictures baked into the plugin", corner >= 0 && ((corner >> 8) & 255) < ((inner >> 8) & 255) - 20,
                corner.ToString("X6") + " " + inner.ToString("X6"));
            Check("...the old picture was let go of", first.Disposed && !v.Picture.Image.Disposed && ACImage.Live == picturesBefore + 2);
            Check("...and the line under it is the usual one", v.Line.Text == "Drag to move, wheel to zoom, click to mark.", v.Line.Text);


            // the mouse: over the land, a click, a pull, the wheel
            v.MoveTo(100, Top + 300);
            Frames(200);
            // (pixel (100, 300) of the picture: 114.5 pixels west and 121.5 south of its middle, six meters each)
            Check("the mouse over the land: where that is, how far, what a click does", v.Line.Text == "66.2S 78.8W, 1.0 km from you. Click to mark.", v.Line.Text);
            Chat.Clear();
            v.Click(100, Top + 300);
            Frames(200);
            Check("a click marks the spot: said in chat, the marker in the world, its ring on the map", Chat.Count == 1 && LastChat == "[WP] Marked Map mark at 66.2S 78.8W." && D3D.Live.Count > 0
                && MapPixel(v, 100, 300) == 0xFFD23C && Window.Label("lblTarget").Text == "Map mark", LastChat + " " + MapPixel(v, 100, 300).ToString("X6"));
            // the mouse is resting on the ring: its name is written beside it, in the letters baked into the plugin
            int red = Inked(v, 112, 284, 220, 316, MapAtlas.Link), dark = Inked(v, 112, 284, 220, 316, MapAtlas.Ink);
            Check("...and what it is is written beside it, in the letters baked into the plugin: in the page's red ink, as the mouse is on it", red > 40 && dark < red, red + " " + dark);
            int pictures = v.Picture.Pictures;
            v.Press(200, Top + 200);
            v.MoveTo(203, Top + 201);
            Frames(100);
            Check("the button down and a wobble: nothing moves", v.Picture.Pictures == pictures || MapPixel(v, 215, 179) == Engine.YouGold);
            v.MoveTo(260, Top + 230);
            Frames(100);
            Check("pulled: the picture goes with the mouse", MapPixel(v, 275, 209) == Engine.YouGold && MapPixel(v, 215, 179) != Engine.YouGold && MapPixel(v, 160, 330) == 0xFFD23C, MapPixel(v, 275, 209).ToString("X6"));
            v.MoveTo(250, Top + 240);
            v.Release(250, Top + 240);
            Frames(100);
            Check("...to where the button comes up, and no click comes of it", MapPixel(v, 265, 219) == Engine.YouGold && Chat.Count == 1, MapPixel(v, 265, 219).ToString("X6"));
            v.Press(300, Top + 100);
            v.Release(300, 5);                                       // let go over the row of buttons, above the picture
            Frames(100);
            Check("the button comes up outside the picture: still the end of that pull", MapPixel(v, 265, 219 - (Top + 95)) == Engine.YouGold, MapPixel(v, 265, 219 - (Top + 95)).ToString("X6"));
            v.MoveTo(10, 10);
            Frames(100);
            Check("...and the mouse moving on moves nothing", MapPixel(v, 265, 219 - (Top + 95)) == Engine.YouGold && v.Line.Text == "Drag to move, wheel to zoom, click to mark.", v.Line.Text);
            v.Button("Me").Press();
            Frames(100);
            Check("the Me button: you in the middle again", MapPixel(v, 215, 179) == Engine.YouGold && Papered(MapPixel(v, 195, 183), LitGrass, 6));
            int[] atSix = (int[])v.Picture.Image.Pixels.Clone();
            v.Wheel(215, Top + 179, 120);
            Frames(100);
            Check("the wheel one notch forward: closer (four meters a pixel: what was sea at the picture's edge is land now)", !SameInts(v.Picture.Image.Pixels, atSix)
                && Papered(MapPixel(v, 150, 160), LitGrass, 4) && Papered(atSix[160 * 430 + 150] & 0xFFFFFF, Sea, 6) && MapPixel(v, 215, 179) == Engine.YouGold, MapPixel(v, 150, 160).ToString("X6"));
            v.Wheel(215, Top + 179, -120);
            Frames(100);
            Check("...one notch back: as it was", SameInts(v.Picture.Image.Pixels, atSix));
            v.Wheel(215, 5, 120);
            Frames(100);
            Check("the wheel over the buttons: nothing", SameInts(v.Picture.Image.Pixels, atSix));

            // the buttons and the boxes
            v.Button("-").Press();
            Frames(100);
            Check("the - button: further out", !SameInts(v.Picture.Image.Pixels, atSix) && Papered(MapPixel(v, 120, 120), Sea, 6 * Engine.MapZoomStep), MapPixel(v, 120, 120).ToString("X6"));
            v.Button("+").Press();
            Frames(100);
            Check("the + button: back in", SameInts(v.Picture.Image.Pixels, atSix));
            v.Button("Mark").Press();
            Frames(100);
            Check("the Mark button: the marked spot in the middle", MapPixel(v, 215, 179) == 0xFFD23C, MapPixel(v, 215, 179).ToString("X6"));
            v.Button("Up").Press();
            Frames(100);
            Check("the Up button on the land: says that levels are a dungeon's", v.Line.Text == "Levels are a dungeon's.", v.Line.Text);
            v.Button("Dn").Press();
            Frames(100);
            Check("...and Dn", v.Line.Text == "Levels are a dungeon's.");
            v.Button("Me").Press();
            Chat.Clear();
            v.Box("Towns").Click();
            core.Type("/wp map towns");
            Check("the Towns box unticked: its setting follows, and no other", LastChat == "[WP] The map doesn't show towns." && !v.Box("Towns").Checked && v.Box("NPCs").Checked
                && v.Box("Portals").Checked, LastChat);
            v.Box("Towns").Click();
            core.Type("/wp map towns");
            Check("...ticked again", LastChat == "[WP] The map shows towns." && v.Box("Towns").Checked, LastChat);
            v.Box("Favorites").Click();
            core.Type("/wp map favorites");
            Check("the Favorites box too", LastChat == "[WP] The map doesn't show your favorites." && !v.Box("Favorites").Checked, LastChat);
            v.Box("Favorites").Click();
            int changes = v.Box("Quests").Changes, dungeonsChanged = v.Box("Dungeons").Changes;
            core.Type("/wp map quests off");
            Check("/wp map quests off: the Quests box follows, and that is all", !v.Box("Quests").Checked && v.Box("Quests").Changes == changes + 1 && v.Box("Dungeons").Checked
                && v.Box("Dungeons").Changes == dungeonsChanged);
            core.Type("/wp map places off");
            bool allOff = true;
            foreach (string w in new string[] { "NPCs", "Vendors", "Towns", "Portals", "Dungeons", "Lifestones", "Landmarks" }) if (v.Box(w).Checked) allOff = false;
            Check("/wp map places off: the boxes of every kind of place follow; Regions and Favorites stay ticked", allOff && v.Box("Regions").Checked && v.Box("Favorites").Checked);
            core.Type("/wp map places on");
            core.Type("/wp map quests");
            Check("...the setting is as the command left it", LastChat == "[WP] The map doesn't show the NPCs that have a quest for you and the places of the quest you follow.", LastChat);
            v.Box("Quests").Click();
            core.Type("/wp map quests");
            Check("the Quests box ticked", LastChat == "[WP] The map shows the NPCs that have a quest for you and the places of the quest you follow.", LastChat);

            // its size
            Frames(200);
            v.ResizeTo(600, 500);
            Frames(100);
            Check("the window made bigger: the picture fills it, under two rows of boxes still; the line stays under it", v.Picture.Image.Width == 600 && v.Picture.Image.Height == 500 - Top - Line
                && v.Picture.Rect.Width == 600 && v.Picture.Rect.Top == Top && v.Picture.Rect.Height == 422 && v.Line.Rect.Top == 482 && MapPixel(v, 300, 211) == Engine.YouGold && MapControlsFit(v, 600, 2),
                v.Picture.Image.Width + "x" + v.Picture.Image.Height + " " + MapControlsWhy(v));
            v.ResizeTo(780, 500);
            Frames(100);
            Check("...wide enough for one row of boxes: the picture starts under it", v.Picture.Rect.Top == Bar + Rows && v.Picture.Image.Height == 500 - Bar - Rows - Line && MapControlsFit(v, 780, 1),
                v.Picture.Rect.Top + " " + MapControlsWhy(v));
            v.ResizeTo(100, 100);
            Frames(100);
            Check("...as small as it goes: three rows of boxes", v.Picture.Image.Width == 396 && v.Picture.Image.Height == 220 - Bar - 3 * Rows - Line && MapPixel(v, 198, 62) == Engine.YouGold
                && MapControlsFit(v, 396, 3), v.Picture.Image.Height + " " + MapControlsWhy(v));
            Bitmap.Pad = 12;
            v.ResizeTo(430, 436);
            Frames(100);
            Check("a bitmap whose rows are longer than their pixels: the picture is right all the same", SameInts(v.Picture.Image.Pixels, atSix) && Bitmap.Locked == 0);
            Bitmap.Pad = 0;
            Check("one bitmap at a time, one picture shown (and the two windows' icons)", Bitmap.Live == bitmapsBefore + 1 && ACImage.Live == picturesBefore + 2, Bitmap.Live + " " + ACImage.Live);

            // closed by its own button, opened by the command
            Frames(2500);
            string ini = Path.Combine(dataDir, "YourServer_YourMapCharacter.ini");
            Check("the settings file has it open", File.Exists(ini) && File.ReadAllText(ini).Contains("MapOpen=true") && File.ReadAllText(ini).Contains("MapQuests=true")
                && File.ReadAllText(ini).Contains("MapNear=10000"));
            // how far it looks for NPCs and quests: changed by command, kept in the settings file
            Chat.Clear();
            Check("/wp map near 2000", core.Type("/wp map near 2000") && LastChat.StartsWith("[WP] The map looks for NPCs with a quest, and for NPCs and vendors, within 2 km of you.", StringComparison.Ordinal), LastChat);
            Frames(2500);
            Check("...written to the settings file", File.ReadAllText(ini).Contains("MapNear=2000") && !File.ReadAllText(ini).Contains("MapNear=10000"));
            Check("/wp map near all", core.Type("/wp map near all") && LastChat.EndsWith("/wp map near <meters> looks closer to home.", StringComparison.Ordinal), LastChat);
            Frames(2500);
            Check("...and so is looking as far as the world goes", File.ReadAllText(ini).Contains("MapNear=0"));
            core.Type("/wp map near 10000");
            Frames(2500);
            // the Close button in the row: the window goes, the plugin knows, and it is written down as closed
            pictures = v.Picture.Pictures;
            v.Button("Close").Press();
            Frames(2500);
            Chat.Clear();
            core.Type("/wp map status");
            Check("the Close button closes it: the plugin knows, and no more pictures are made", !v.Visible && Chat.Count > 0
                && Chat[0].StartsWith("[WP] Map: closed, ", StringComparison.Ordinal) && v.Picture.Pictures == pictures && File.ReadAllText(ini).Contains("MapOpen=false"),
                Chat.Count > 0 ? Chat[0] : "");
            Chat.Clear();
            Check("...and /wp map opens it again, saying nothing", core.Type("/wp map") && v.Visible && Chat.Count == 0, Chat.Count + " " + LastChat);
            Frames(2500);
            Check("...with the settings holding it open again", File.ReadAllText(ini).Contains("MapOpen=true"));

            // ...and the same when the window says nothing about a hiding the plugin did itself
            v.QuietWhenHiddenByCode = true;
            pictures = v.Picture.Pictures;
            v.Button("Close").Press();
            Frames(2500);
            Chat.Clear();
            core.Type("/wp map status");
            Check("a window that says nothing of its own hiding: the Close button still closes the map", !v.Visible && Chat.Count > 0
                && Chat[0].StartsWith("[WP] Map: closed, ", StringComparison.Ordinal) && v.Picture.Pictures == pictures && File.ReadAllText(ini).Contains("MapOpen=false"),
                Chat.Count > 0 ? Chat[0] : "");
            Chat.Clear();
            Check("...and it opens again, once", core.Type("/wp map") && v.Visible && Chat.Count == 0, Chat.Count + " " + LastChat);
            Frames(2500);
            v.QuietWhenHiddenByCode = false;

            pictures = v.Picture.Pictures;
            v.CloseBox();                                            // the window's own close box, the player's hand on it
            Frames(2500);
            Chat.Clear();
            core.Type("/wp map status");
            Check("closed by its own button: the plugin knows, and makes no more pictures", Chat.Count > 0 && Chat[0].StartsWith("[WP] Map: closed, NPCs and quests within 10 km of you, every box ticked.", StringComparison.Ordinal)
                && v.Picture.Pictures == pictures && File.ReadAllText(ini).Contains("MapOpen=false"), Chat.Count > 0 ? Chat[0] : "");
            StandAt(0x2030001C, 126, 96, 100);
            Frames(500);
            Check("...none while you walk either", v.Picture.Pictures == pictures);
            core.Type("/wp map");
            Frames(100);
            Check("/wp map opens it: a picture of where you are now", v.Visible && v.Picture.Pictures == pictures + 1 && MapPixel(v, 215, 179) == Engine.YouGold && !SameInts(v.Picture.Image.Pixels, atSix));
            StandAt(0x2030001C, 96, 96, 100);
            Frames(2500);

            // in a dungeon: the Town Network of the made-up files
            StandAt(0x00070111, 70, -80, 0);
            Frames(300);
            Check("you step into a dungeon: its map, and the line says which and which level", v.Line.Text == "Town Network, level 2 of 2.", v.Line.Text);
            v.Button("Dn").Press();
            Frames(100);
            Check("the Dn button: the level below", v.Line.Text == "Level 1 of 2 (counted from the lowest).", v.Line.Text);
            v.Button("Up").Press();
            v.Button("Up").Press();
            Frames(100);
            Check("the Up button, twice: all levels", v.Line.Text == "All 2 levels.", v.Line.Text);
            StandAt(0x2030001C, 96, 96, 100);
            Frames(300);

            // logging off and in
            core.CharacterFilter.LogOut();
            Check("at logoff the window closes", !v.Visible);
            Frames(300);
            Check("...the settings still have it open", File.ReadAllText(ini).Contains("MapOpen=true"));
            core.CharacterFilter.Login();
            Frames(300);
            Check("...and at login it opens again, on the land that is read already", v.Visible && Papered(MapPixel(v, 195, 183), LitGrass, 6) && MapPixel(v, 215, 179) == Engine.YouGold);
            Check("the next session finds the files by itself", File.ReadAllText(picked).Trim() == folder);

            // shutting down
            ACImage last = v.Picture.Image;
            plugin.TestShutdown();
            Check("shutdown: the window and its pictures are let go of, the bitmap too", v.IsDisposed && last.Disposed && v.Icon.Disposed && Bitmap.Live == bitmapsBefore && Bitmap.Locked == 0
                && HudView.Disposals >= 1, Bitmap.Live + " " + ACImage.Live);
            core.Frame();
            Check("...and the game's two files are free again: they can be written to, renamed and put back", CanRename(cellFile) && CanRename(portalFile));
            Check("the game was sent nothing", core.Actions.Parsed.Count == 0);
            Check("the game's files are as they were, and alone in their folder", SameBytes(File.ReadAllBytes(cellFile), cellBefore) && SameBytes(File.ReadAllBytes(portalFile), portalBefore)
                && Directory.GetFiles(folder).Length == 2);
            Check("no errors were logged", (File.Exists(errors) ? new FileInfo(errors).Length : 0) == errorBytes, File.Exists(errors) ? File.ReadAllText(errors) : "");

            // a second session: the folder written down is found without being told
            NewPlugin();
            core.CharacterFilter.FakeName = "YourMapCharacter";
            plugin.TestStartup();
            HudView v2 = HudView.Last;
            StandAt(0x2030001C, 96, 96, 100);
            core.CharacterFilter.Login();
            Frames(200);
            Check("the next session: its own window, open as the last one was left", !ReferenceEquals(v2, v) && v2.Visible && v2.Picture.Image != null);
            Check("...the folder that was picked is used, and the land comes", WaitForLand(v2) && Papered(MapPixel(v2, 195, 183), LitGrass, 6), v2.Line.Text);
            Chat.Clear();
            core.Type("/wp map check");
            Check("/wp map check reads every shapes' file there", LastChat.StartsWith("[WP] Rooms' shapes: 1 of 3 files read whole, 5 shapes, 5 floors.", StringComparison.Ordinal), LastChat);
            core.Type("/wp map dats auto");
            Check("/wp map dats auto: the folder is forgotten; with none to be found, said so", !File.Exists(picked) && LastChat == "[WP] Can't use that: the game's files were not found.", LastChat);
            core.Type("/wp map off");
            Frames(2500);
            plugin.TestShutdown();

            // no Virindi View Service
            section = "map: no Virindi View Service";
            ViewSystemSelector.Virindi = false;
            int made = HudView.Created;
            NewPlugin();
            core.CharacterFilter.FakeName = "YourMapCharacter";
            plugin.TestStartup();
            StandAt(0x2030001C, 96, 96, 100);
            core.CharacterFilter.Login();
            Frames(300);
            Chat.Clear();
            Check("no window is made", HudView.Created == made && Window != null);
            core.Type("/wp map");
            Check("/wp map says what it needs, and that the rest works", LastChat == "[WP] The map window needs Virindi View Service (it isn't running). The rest of the plugin works without it.", LastChat);
            Window.Button("btnMap").Press();
            Check("...the Map button too", Chat.Count == 2 && Chat[1] == Chat[0]);
            core.Type("/wp here");
            Frames(300);
            Check("...and it does", D3D.Live.Count > 0 && Window.Label("lblTarget").Text == "Here");
            plugin.TestShutdown();
            ViewSystemSelector.Virindi = true;

            // Virindi is there, but the window can't be made
            section = "map: a window that can't be made";
            HudView.FailCreate = true;
            NewPlugin();
            core.CharacterFilter.FakeName = "YourMapCharacter";
            plugin.TestStartup();
            HudView.FailCreate = false;
            StandAt(0x2030001C, 96, 96, 100);
            core.CharacterFilter.Login();
            Frames(300);
            Chat.Clear();
            core.Type("/wp map on");
            Check("the plugin runs, and /wp map says why there is no map", LastChat == "[WP] The map window needs Virindi View Service (InvalidOperationException: no map window today). The rest of the plugin works without it.",
                LastChat);
            string log = File.Exists(errors) ? File.ReadAllText(errors) : "";
            Check("...the reason is in the log, once", (File.Exists(errors) ? new FileInfo(errors).Length : 0) > errorBytes && log.Contains("no map window today")
                && log.IndexOf("no map window today", StringComparison.Ordinal) == log.LastIndexOf("no map window today", StringComparison.Ordinal), log.Length > 400 ? log.Substring(log.Length - 400) : log);
            core.Type("/wp here");
            Frames(300);
            Check("...the marker works", D3D.Live.Count > 0);
            plugin.TestShutdown();

            // the window is there, but a picture can't be put into it
            section = "map: a picture that can't be shown";
            NewPlugin();
            core.CharacterFilter.FakeName = "YourMapCharacter";
            plugin.TestStartup();
            HudView v3 = HudView.Last;
            StandAt(0x2030001C, 96, 96, 100);
            core.CharacterFilter.Login();
            Frames(300);
            long before = File.Exists(errors) ? new FileInfo(errors).Length : 0;
            int live = ACImage.Live;
            HudPictureBox.FailImages = true;
            core.Type("/wp map on");
            Frames(3000);
            Check("the window is open, has no picture, and the line under it says so", v3.Visible && v3.Picture.Image == null
                && v3.Line.Text == "The map ran into an error (InvalidOperationException). /wp status and errors.txt say more.", v3.Line.Text);
            Chat.Clear();
            core.Type("/wp status");
            Check("...the status has the error", Said("[WP] Last drawing error: the map: InvalidOperationException: no pictures today"));
            string log3 = File.Exists(errors) ? File.ReadAllText(errors).Substring((int)before) : "";
            int times = 0;
            for (int at = log3.IndexOf("no pictures today", StringComparison.Ordinal); at >= 0; at = log3.IndexOf("no pictures today", at + 1, StringComparison.Ordinal)) times++;
            Check("...the log has it five times, not once for every try", times == 5, times.ToString());
            Check("...no picture is left lying about", ACImage.Live == live, (ACImage.Live - live).ToString());
            core.Type("/wp here");
            Frames(300);
            Check("...and the rest of the plugin goes on: the marker, the window", D3D.Live.Count > 0 && Window.Label("lblTarget").Text == "Here");
            HudPictureBox.FailImages = false;
            core.Type("/wp map in");
            Frames(400);
            Check("once pictures can be shown again, the map is back: its picture, and its own line", v3.Picture.Image != null
                && !v3.Line.Text.StartsWith("The map ran into an error", StringComparison.Ordinal), v3.Line.Text);
            core.Type("/wp map off");
            plugin.TestShutdown();
        }
        finally
        {
            ViewSystemSelector.Virindi = true;
            HudView.FailCreate = false;
            HudPictureBox.FailImages = false;
            Bitmap.Pad = 0;
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    static bool SameInts(int[] a, int[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    static bool SameBytes(byte[] a, byte[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    /// <summary>Is a file free: can it be renamed and put back?</summary>
    static bool CanRename(string file)
    {
        try
        {
            File.Move(file, file + ".moved");
            File.Move(file + ".moved", file);
            using (FileStream f = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return f.CanWrite;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    // ============================================================================================
    static void SettingsFileCannotBeWritten()
    {
        section = "no settings file";
        // a folder sits where the settings file should be: every save fails, the plugin carries on, and the log stays small
        string errors = Path.Combine(dataDir, "errors.txt");
        File.Delete(errors);
        NewPlugin();
        core.CharacterFilter.FakeName = "Blocked";
        Directory.CreateDirectory(Path.Combine(dataDir, "YourServer_Blocked.ini"));
        core.CharacterFilter.FakeLoginStatus = 3;
        StandAt(0xBC9E0019, EmilyX, EmilyY - 100, EmilyZ);
        plugin.TestStartup();
        Check("login with an unreadable settings file: defaults, no waypoint", D3D.Live.Count == 0);
        core.Type("/wp Emily Yarow");
        Frames(300);
        Check("marker works", Kinds() == Whole, Kinds());
        Frames(200000);                                              // 100 failed saves, one every 2 s
        Check("still drawing after 100 failed saves", D3D.Live.Count == All);
        string log = File.Exists(errors) ? File.ReadAllText(errors) : "";
        int entries = 0;
        string stamp = "  WaypointMarker " + Engine.Version + "  ";
        for (int i = log.IndexOf(stamp); i >= 0; i = log.IndexOf(stamp, i + 1)) entries++;
        Check("the log stops at 40 entries", entries == 40, entries.ToString());
        Check("and says so", log.Contains("(more errors this session are not written down)"));
        Check("each entry has the version and the reason", log.Contains("YourServer_Blocked.ini"), log.Length > 300 ? log.Substring(0, 300) : log);
        plugin.TestShutdown();
        Check("clean shutdown", D3D.Live.Count == 0 && core.Handlers == 0);
        Directory.Delete(Path.Combine(dataDir, "YourServer_Blocked.ini"));
    }

    // ============================================================================================
    static void DataFolderCannotBeMade()
    {
        section = "no data folder";
        // a file sits where the plugin's folder should be: no pictures on disk, no settings, no log. It must still run.
        Directory.Delete(dataDir, true);
        File.WriteAllText(dataDir, "in the way");
        NewPlugin();
        core.CharacterFilter.FakeName = "YourCharacter";
        core.CharacterFilter.FakeLoginStatus = 3;
        StandAt(0xBC9E0019, EmilyX, EmilyY - 100, EmilyZ);
        plugin.TestStartup();
        Check("starts anyway", core.Handlers == 9 && plugin.TestGraphicsHandlers == 1, core.Handlers.ToString());
        Check("command works", core.Type("/wp Emily Yarow") && Said("[WP] Marked Emily Yarow, Augmentation Trainer, at 24.9N 48.5E."), LastChat);
        Frames(300);
        Check("no picture files: the game's icon and a cube stand in", Kinds() == "arrow,cube,edge,edge,game,text,text", Kinds());
        Chat.Clear();
        core.Type("/wp status");
        Check("status explains", Said("because the picture didn't load (picture file missing)") && Said("bang.png MISSING, question.png MISSING, diamond.png MISSING, bang_green.png MISSING, bang_gray.png MISSING, question_green.png MISSING, question_gray.png MISSING, diamond_green.png MISSING, diamond_gray.png MISSING."), AllChat);
        core.Type("/wp icon question");
        core.Type("/wp here Spot");
        Chat.Clear();
        core.Type("/wp save");
        Check("saving a place says it couldn't", LastChat.StartsWith("[WP] Couldn't write the saved places file: "), LastChat);
        Frames(5000);
        // "here" is where you stand: the label is put away, the cube and the game's icon hang over you
        Check("still drawing", Kinds() == "arrow,cube,game" && Arrow() != null && !Arrow().VisibleValue, Kinds());
        core.CharacterFilter.LogOut();
        plugin.TestShutdown();
        Check("clean shutdown", D3D.Live.Count == 0 && core.Handlers == 0);
        Check("the file in the way was left alone", File.Exists(dataDir) && File.ReadAllText(dataDir) == "in the way");
        File.Delete(dataDir);
    }
}
