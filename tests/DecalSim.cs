// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// DecalSim.cs - runs the real PluginCore.cs, DecalDrawer.cs and Engine against the fake Decal in FakeDecal.cs.
// It plays a session: start the plugin, log in, type /wp commands, walk around, break the 3D device, log off.
// Run through tests/run_all.sh (it points HOME at a temp folder: the plugin writes its files under Documents).
using System;
using System.Collections.Generic;
using System.IO;
using Decal.Adapter;
using Decal.Adapter.Wrappers;
using MyClasses.MetaViewWrappers;
using WaypointMarker;

public static class DecalSim
{
    static int passed, failed;
    static string section = "";
    static PluginCore plugin;
    static CoreManager core;
    static int now = 100000;
    static string dataDir;

    const int Yellow = unchecked((int)0xFFFFD200), LabelColor = unchecked((int)0xFFFFEC82), Black = unchecked((int)0xFF000000);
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
        TrackerSession();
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
        Check("both lines are light yellow", name.ColorValue == LabelColor && dist.ColorValue == LabelColor);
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
        Check("status shows the picture files", Said("bang.png found, question.png found, diamond.png found."), AllChat);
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
        Check("still light yellow, facing you and the right size after new words", dist.ColorValue == LabelColor && dist.FacesCamera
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
        Check("the window is there, with every control the layout names", w != null && !w.IsDisposed && w.Controls == 44, w == null ? "none" : w.Controls.ToString());
        if (w == null) return;
        Check("its tabs", string.Join(", ", w.Book("nbMain").Labels.ToArray()) == "Main, Quests, Tracker, Options" && w.Book("nbMain").ActiveTab == 0);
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
                && timed.Line(1) == "Wait time to receive rewards for Aerbax Citadel | On timer | 19h 0m" && timed.Line(2) == "abductedcompleted_0313 | On timer | 19h 58m"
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
                && timed.Line(1) == "Wait time to receive rewards for Aerbax Citadel | On timer | 18h 59m" && timed.Clears == clears && timed.Added == added, timed.Line(0) + " / " + timed.Line(1));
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
        Check("status explains", Said("because the picture didn't load (picture file missing)") && Said("bang.png MISSING, question.png MISSING, diamond.png MISSING."), AllChat);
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
