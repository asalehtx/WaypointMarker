// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// Offline tests for WaypointMarker. No game client and no Decal: the Engine runs against a fake game and a fake drawer.
// Build and run: tests/run_all.sh
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using WaypointMarker;

sealed class FakeGame : IGame
{
    public bool HavePlayer = true;
    public AcPos Me = new AcPos(0x7F7F0019, 100, 100, 10);
    public double Heading;
    public bool HaveSelection;
    public AcPos SelPos;
    public string SelName = "";
    public readonly List<string> Chat = new List<string>();

    // the game's camera: off unless a test turns it on
    public bool HaveCamera;
    public CameraPose Cam;
    public string CamWhy = "no camera in this test";
    public bool CameraThrows;
    public int CameraReads;

    public bool TryGetPlayer(out AcPos pos, out double headingDegrees) { pos = Me; headingDegrees = Heading; return HavePlayer; }
    public bool TryGetCamera(out CameraPose cam, out string why)
    {
        CameraReads++;
        if (CameraThrows) throw new InvalidOperationException("camera read blew up");
        cam = Cam;
        why = HaveCamera ? "" : CamWhy;
        return HaveCamera;
    }
    public bool TryGetSelection(out AcPos pos, out string name) { pos = SelPos; name = SelName; return HaveSelection; }
    public void Say(string text) { Chat.Add(text); }

    // who is travelling, for the fast routes
    public string Name = "YourCharacter";
    public int MyLevel = 126;
    public double Run = 300;
    public bool WhoThrows;
    public readonly List<int> Spellbook = new List<int>();
    public readonly Dictionary<int, AcPos> ObjectPos = new Dictionary<int, AcPos>();
    public readonly Dictionary<int, string> ObjectName = new Dictionary<int, string>();
    /// <summary>The portals the game shows around you: name and spot.</summary>
    public readonly List<KeyValuePair<string, AcPos>> Portals = new List<KeyValuePair<string, AcPos>>();
    public bool PortalLookThrows;
    public int PortalLooks;

    public string CharacterName { get { if (WhoThrows) throw new InvalidOperationException("who am I"); return Name; } }
    public int LevelReads;                  // how often the plugin asked for the level
    public int Level { get { LevelReads++; if (WhoThrows) throw new InvalidOperationException("no level"); return MyLevel; } }
    public double RunSkill { get { if (WhoThrows) throw new InvalidOperationException("no skills"); return Run; } }
    public bool KnowsSpell(int spellId) { if (WhoThrows) throw new InvalidOperationException("no spellbook"); return Spellbook.Contains(spellId); }
    public bool ObjectLookThrows;
    public bool TryGetObject(int id, out AcPos pos, out string name)
    {
        if (ObjectLookThrows) throw new InvalidOperationException("no such thing");
        name = ObjectName.ContainsKey(id) ? ObjectName[id] : "";
        return ObjectPos.TryGetValue(id, out pos);
    }

    /// <summary>The monsters the game shows around you: ids of things in ObjectPos and ObjectName.</summary>
    public readonly List<int> Monsters = new List<int>();
    public bool CreatureLookThrows, CreatureLookFails;
    /// <summary>Hands over every monster, asked for or not: the engine has to tell them apart itself.</summary>
    public bool CreaturesUnfiltered;
    public int CreatureLooks;
    public bool TryGetCreatures(string[] names, List<Creature> into)
    {
        CreatureLooks++;
        if (CreatureLookThrows) throw new InvalidOperationException("the world went away");
        if (CreatureLookFails) return false;
        foreach (int id in Monsters)
        {
            string name = ObjectName.ContainsKey(id) ? ObjectName[id] : "";
            AcPos pos;
            if ((!CreaturesUnfiltered && !Engine.Wanted(name, names)) || !ObjectPos.TryGetValue(id, out pos)) continue;
            Creature c = new Creature();
            c.Id = id;
            c.Name = name;
            c.Pos = pos;
            into.Add(c);
        }
        return true;
    }
    /// <summary>Puts a monster in the world the game shows, or moves it.</summary>
    public void Monster(int id, string name, AcPos pos)
    {
        if (!Monsters.Contains(id)) Monsters.Add(id);
        ObjectName[id] = name;
        ObjectPos[id] = pos;
    }
    /// <summary>A monster dies or goes out of sight: the game has nothing by that id any more.</summary>
    public void Gone(int id)
    {
        Monsters.Remove(id);
        ObjectName.Remove(id);
        ObjectPos.Remove(id);
    }

    /// <summary>The NPCs the game shows around you (1.12): ids of things in ObjectPos and ObjectName.</summary>
    public readonly List<int> Npcs = new List<int>();
    public bool NpcLookThrows, NpcLookFails, PackReadFails;
    public int NpcLooks, PackReads;
    public bool TryGetNpcs(List<Creature> into)
    {
        NpcLooks++;
        if (NpcLookThrows) throw new InvalidOperationException("the world went away");
        if (NpcLookFails) return false;
        foreach (int id in Npcs)
        {
            AcPos pos;
            if (!ObjectPos.TryGetValue(id, out pos)) continue;
            Creature c = new Creature();
            c.Id = id;
            c.Name = ObjectName.ContainsKey(id) ? ObjectName[id] : "";
            c.Pos = pos;
            into.Add(c);
        }
        return true;
    }
    /// <summary>Puts an NPC in the world the game shows, or moves it.</summary>
    public void Npc(int id, string name, AcPos pos)
    {
        if (!Npcs.Contains(id)) Npcs.Add(id);
        ObjectName[id] = name;
        ObjectPos[id] = pos;
    }
    public void NpcGone(int id)
    {
        Npcs.Remove(id);
        ObjectName.Remove(id);
        ObjectPos.Remove(id);
    }
    /// <summary>The pack in one read (1.12): every thing in it, by class id or by name.</summary>
    public bool TryGetPack(List<PackItem> into)
    {
        PackReads++;
        if (PackThrows) throw new InvalidOperationException("no inventory");
        if (PackReadFails) return false;
        foreach (KeyValuePair<int, int> kv in Pack)
        {
            PackItem item = new PackItem();
            item.ClassId = kv.Key; item.Name = ""; item.Count = kv.Value;
            into.Add(item);
        }
        foreach (KeyValuePair<string, int> kv in PackByName)
        {
            PackItem item = new PackItem();
            item.ClassId = 0; item.Name = kv.Key; item.Count = kv.Value;
            into.Add(item);
        }
        return true;
    }

    /// <summary>What is in your packs: class id -> how many. And by name, for things without a known id.</summary>
    public readonly Dictionary<int, int> Pack = new Dictionary<int, int>();
    public readonly Dictionary<string, int> PackByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    // what the engine had the game type for it: the quest tracker's /myquests when asked to, and nothing else ever
    public readonly List<string> Typed = new List<string>();
    public bool TypeThrows;
    public void TypeCommand(string text)
    {
        if (TypeThrows) throw new InvalidOperationException("the chat line is busy");
        Typed.Add(text);
    }
    public bool PackThrows;
    public int PackLooks;
    public int CountItem(int classId, string name)
    {
        PackLooks++;
        if (PackThrows) throw new InvalidOperationException("no inventory");
        int n = 0, m;
        if (classId != 0 && Pack.TryGetValue(classId, out m)) n += m;
        if (!string.IsNullOrEmpty(name) && PackByName.TryGetValue(name, out m)) n += m;
        return n;
    }
    public bool TryGetPortalNear(AcPos spot, double within, out AcPos pos, out string name)
    {
        PortalLooks++;
        if (PortalLookThrows) throw new InvalidOperationException("world filter broke");
        pos = default(AcPos); name = "";
        bool found = false;
        double best = within;
        foreach (KeyValuePair<string, AcPos> kv in Portals)
        {
            if (kv.Value.Indoors != spot.Indoors || (kv.Value.Indoors && kv.Value.Block != spot.Block)) continue;
            double d = Geo.Distance(spot, kv.Value);
            if (d > best) continue;
            best = d; pos = kv.Value; name = kv.Key; found = true;
        }
        return found;
    }

    public string Last { get { return Chat.Count > 0 ? Chat[Chat.Count - 1] : ""; } }
    public bool Said(string part) { foreach (string s in Chat) if (s.IndexOf(part, StringComparison.Ordinal) >= 0) return true; return false; }
    public int Count(string part) { int n = 0; foreach (string s in Chat) if (s.IndexOf(part, StringComparison.Ordinal) >= 0) n++; return n; }
}

sealed class FakeDrawer : IDrawer
{
    public readonly List<MarkerFrame> Frames = new List<MarkerFrame>();
    public int Clears, TestClears, FailNext;
    public bool AlwaysFail;
    public List<TestItem> TestRow;

    public void Apply(MarkerFrame f)
    {
        if (AlwaysFail || FailNext > 0) { if (FailNext > 0) FailNext--; throw new InvalidOperationException("device lost"); }
        Frames.Add(Copy(f));
    }
    public void Clear() { Clears++; }
    public void ShowTest(IList<TestItem> items) { TestRow = new List<TestItem>(items); }
    public void ClearTest() { TestClears++; TestRow = null; }
    public string Describe() { return "3D objects: fake.\nIcon files: fake."; }

    public MarkerFrame Last { get { return Frames.Count > 0 ? Frames[Frames.Count - 1] : null; } }

    static MarkerFrame Copy(MarkerFrame f)
    {
        MarkerFrame c = new MarkerFrame();
        c.Visible = f.Visible; c.Flat = f.Flat; c.Pinned = f.Pinned; c.Edge = f.Edge;
        c.Diamond = f.Diamond; c.Icon = f.Icon; c.TextLine = f.TextLine; c.TitleLine = f.TitleLine;
        c.TextEdge = f.TextEdge; c.TitleEdge = f.TitleEdge;
        c.DiamondSize = f.DiamondSize; c.IconSize = f.IconSize; c.TextSize = f.TextSize;
        c.IconKey = f.IconKey; c.Text = f.Text; c.Title = f.Title;
        c.Pointer = f.Pointer; c.PointerLat = f.PointerLat; c.PointerLng = f.PointerLng; c.PointerAlt = f.PointerAlt;
        c.PointerSerial = f.PointerSerial;
        c.DiamondKey = f.DiamondKey;
        c.MarkCount = f.MarkCount;
        for (int i = 0; i < f.MarkCount; i++) { c.Marks[i] = f.Marks[i]; c.MarkSizes[i] = f.MarkSizes[i]; }
        for (int i = 0; i < MarkerFrame.MaxNpcs; i++) { c.Npcs[i] = f.Npcs[i]; c.NpcSizes[i] = f.NpcSizes[i]; c.NpcKeys[i] = f.NpcKeys[i] ?? ""; }
        return c;
    }
}

public static partial class Tests
{
    static int passed, failed;
    static string section = "";

    static void Check(string name, bool ok) { Check(name, ok, ""); }

    static void Check(string name, bool ok, string detail)
    {
        if (ok) passed++;
        else { failed++; Console.WriteLine("FAIL [" + section + "] " + name + (detail.Length > 0 ? "   " + detail : "")); }
    }

    /// <summary>What a part's size comes to without the camera: it is taken to sit CameraBack meters behind you.</summary>
    static double SizeAt(double range, double perMeter) { return (range + Engine.CameraBack) * perMeter; }

    /// <summary>Geo.Place from your own eyes, answered in what Decal takes.</summary>
    static double PlaceFrom(AcPos me, AcPos target, double eyeHeight, double hover, double maxRange, double farLift,
                            out float lat, out float lng, out float alt)
    {
        double x, y, z;
        double r = Geo.Place(me.GlobalX, me.GlobalY, me.Z + eyeHeight, target, hover, maxRange, farLift, out x, out y, out z);
        lng = (float)Geo.ToMap(x); lat = (float)Geo.ToMap(y); alt = (float)z;
        return r;
    }

    static void Near(string name, double got, double want, double tol)
    {
        Check(name, Math.Abs(got - want) <= tol, "got " + got.ToString("0.#####", CultureInfo.InvariantCulture)
            + " want " + want.ToString("0.#####", CultureInfo.InvariantCulture));
    }

    // the same conversion UtilityBelt uses (Lib/Geometry.cs), as an independent reference
    static double UbNS(uint landcell, double y) { uint l = (uint)((landcell & 0x00FF0000) / 0x2000); return ((y / 24) + l - 1019.5) / 10; }
    static double UbEW(uint landcell, double x) { uint l = (uint)((landcell & 0xFF000000) / 0x200000); return ((x / 24) + l - 1019.5) / 10; }

    static PlaceTable table;
    static string tmpDir;

    static Engine NewEngine(out FakeGame game, out FakeDrawer drawer)
    {
        game = new FakeGame();
        drawer = new FakeDrawer();
        Engine e = new Engine(game, drawer);
        e.SetTable(table);
        return e;
    }

    /// <summary>Runs the engine's clock forward, one frame every 16 ms.</summary>
    static int Run(Engine e, int from, int ms)
    {
        for (int t = from; t <= from + ms; t += 16) e.Tick(t);
        return from + ms;
    }

    /// <summary>Meters from your eyes to where the frame draws the marker's base.</summary>
    static double DrawnRange(FakeGame g, MarkerFrame f, float alt)
    {
        double gx = (f.Diamond.Lng + Geo.MapOffset) * 240.0, gy = (f.Diamond.Lat + Geo.MapOffset) * 240.0;
        double dx = gx - g.Me.GlobalX, dy = gy - g.Me.GlobalY, dz = alt - (g.Me.Z + 1.5);
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    public static int Main(string[] args)
    {
        if ((args.Length == 2 || args.Length == 3) && args[0] == "--stock")
        {
            // only this: the quest tracker's rules against every quest flag of the stock server data, and with the
            // quest table as a third argument, how many of those flags it ties to a quest
            StockFlagTests(args[1], args.Length == 3 ? args[2] : null);
            Console.WriteLine(passed + " passed, " + failed + " failed");
            return failed == 0 ? 0 : 1;
        }
        // "--tracker" in front: only the quest tracker's tests and the window's layout (quick: for the mutation check)
        // "--xp" in front: the same for the picks of experience
        // "--take" in front: the quests' own tests on the small made-up worlds, with what an NPC hands out (1.14, 1.15)
        // "--fav" in front: the saved places, the window's layout and the Favorites list (1.15)
        bool trackerOnly = args.Length > 0 && args[0] == "--tracker", xpOnly = args.Length > 0 && args[0] == "--xp", takeOnly = args.Length > 0 && args[0] == "--take";
        // "--map" in front: the map (1.16): the data files, the land, rooms, the drawing, the engine's side of it
        bool favOnly = args.Length > 0 && args[0] == "--fav", mapOnly = args.Length > 0 && args[0] == "--map";
        if (trackerOnly || xpOnly || takeOnly || favOnly || mapOnly) args = new List<string>(args).GetRange(1, args.Length - 1).ToArray();
        string tablePath = args.Length > 0 ? args[0] : "res/places.tsv.gz";
        mapFontPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(tablePath)), "mapfont.bin.gz");
        using (FileStream fs = File.OpenRead(tablePath)) table = PlaceTable.LoadGzip(fs);
        tmpDir = Path.Combine(Path.GetTempPath(), "wm-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        try
        {
            if (takeOnly)
            {
                SettingsTests();
                QuestFollowTests();
                LevelTests();
                QuestNpcTests();
                QuestTakeTests();
                QuestTakeFollowTests();
                QuestOfferTests();
                Console.WriteLine(passed + " passed, " + failed + " failed");
                return failed == 0 ? 0 : 1;
            }
            if (mapOnly)
            {
                SettingsTests();
                MapTests();
                Console.WriteLine(passed + " passed, " + failed + " failed");
                return failed == 0 ? 0 : 1;
            }
            if (favOnly)
            {
                SavedTests();
                TextFitTests();
                WindowLayoutTests(args.Length > 2 ? args[2] : "res/mainView.xml");
                FavoritesTests();
                Console.WriteLine(passed + " passed, " + failed + " failed");
                return failed == 0 ? 0 : 1;
            }
            if (trackerOnly || xpOnly)
            {
                SettingsTests();
                TextFitTests();
                WindowLayoutTests(args.Length > 2 ? args[2] : "res/mainView.xml");
                if (trackerOnly) TrackerTests();
                else XpTests(args.Length > 1 ? args[1] : "res/quests.tsv.gz");
                Console.WriteLine(passed + " passed, " + failed + " failed");
                return failed == 0 ? 0 : 1;
            }
            GeoTests();
            TableTests();
            SearchTests();
            SettingsTests();
            SavedTests();
            MarkerTests();
            HeightNoteTests();
            CameraReaderTests();
            CameraTests();
            PinTests();
            OverheadTests();
            DungeonTests();
            CommandTests();
            OptionTests();
            RobustnessTests();
            TestRowTests();
            WindowTests();
            TextFitTests();
            WindowLayoutTests(args.Length > 2 ? args[2] : "res/mainView.xml");
            FavoritesTests();
            RouteTableTests();
            PlannerTests();
            PlannerAgainstSlowTests();
            RouteFollowTests();
            RouteChoiceTests();
            RouteDungeonTests();
            RecallLearningTests();
            RecallSpellTests();
            LearnedPortalTests();
            RouteSessionTests();
            LearningSafetyTests();
            RoutesOffTests();
            RouteFaultTests();
            RealRouteTests();
            QuestTableTests();
            QuestFollowTests();
            QuestChestTests();
            QuestPreyTests();
            QuestPortalAfterTests();
            QuestLookTests();
            QuestMarksTests();
            LevelTests();
            QuestNpcTests();
            QuestTakeTests();
            QuestTakeFollowTests();
            QuestOfferTests();
            WindowLongStepTests();
            QuestRouteTests();
            RealQuestTests(args.Length > 1 ? args[1] : "res/quests.tsv.gz");
            TrackerTests();
            XpTests(args.Length > 1 ? args[1] : "res/quests.tsv.gz");
            MapTests();
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { }
        }
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }

    // ============================================================================================
    static void GeoTests()
    {
        section = "geo";
        // three NPCs straight from the ACE world database, with the map coordinates players' notes give for them
        AcPos emily = new AcPos(0xBC9E0100, 9.52482, 108.187, 70.005);
        AcPos donatello = new AcPos(0x27EC0102, 67.8788, 138.759, 84.005);
        AcPos neela = new AcPos(0xBDD2012B, 146.047, 80.8557, 190.005);
        Near("emily NS", emily.NS, 24.9, 0.05); Near("emily EW", emily.EW, 48.5, 0.05);
        Near("donatello NS", donatello.NS, 87.4, 0.05); Near("donatello EW", donatello.EW, -70.5, 0.05);
        Near("neela NS", neela.NS, 66.4, 0.05); Near("neela EW", neela.EW, 49.8, 0.07);
        Check("map text", emily.MapText == "24.9N 48.5E", emily.MapText);
        Check("map text south-west", new AcPos(0x10100001, 0, 0, 0).MapText.EndsWith("W") && new AcPos(0x10100001, 0, 0, 0).MapText.Contains("S "));
        Check("loc text", emily.LocText == "0xBC9E0100 9.52 108.19 70.01" || emily.LocText == "0xBC9E0100 9.52 108.19 70", emily.LocText);
        Check("block", emily.Block == 0xBC9E && emily.BlockX == 0xBC && emily.BlockY == 0x9E && emily.Indoors);

        Random rng = new Random(4711);
        double worst = 0;
        for (int i = 0; i < 2000; i++)
        {
            uint cell = ((uint)rng.Next(0, 255) << 24) | ((uint)rng.Next(0, 255) << 16) | (uint)rng.Next(1, 65);
            AcPos p = new AcPos(cell, rng.NextDouble() * 192, rng.NextDouble() * 192, 0);
            worst = Math.Max(worst, Math.Max(Math.Abs(p.NS - UbNS(cell, p.Y)), Math.Abs(p.EW - UbEW(cell, p.X))));
        }
        Near("same as UtilityBelt's formula", worst, 0, 1e-9);

        AcPos fm = AcPos.FromMap(24.9, 48.5, 70);
        Check("FromMap block", fm.Block == 0xBC9E, fm.Cell.ToString("X8"));
        Near("FromMap back NS", fm.NS, 24.9, 1e-9); Near("FromMap back EW", fm.EW, 48.5, 1e-9);
        Check("FromMap outdoor cell", !fm.Indoors && (fm.Cell & 0xFFFF) == (uint)(((int)(fm.X / 24) << 3 | (int)(fm.Y / 24)) + 1));

        Near("seam east", Geo.Distance(new AcPos(0xBC9E0001, 190, 50, 10), new AcPos(0xBD9E0001, 2, 50, 10)), 4.0, 1e-9);
        Near("seam north", Geo.Distance(new AcPos(0x7F7F0001, 10, 191, 0), new AcPos(0x7F800001, 10, 1, 0)), 2.0, 1e-9);
        Near("3-4-5", Geo.Distance(new AcPos(0x7F7F0001, 0, 0, 0), new AcPos(0x7F7F0001, 3, 0, 4)), 5.0, 1e-9);

        // Within: the same answer as Distance <= limit, height and all, without the square root
        AcPos from = new AcPos(0x7F7F0001, 0, 0, 0);
        Check("within: just as far off as the limit counts as within it", Geo.Within(from, new AcPos(0x7F7F0001, 3, 0, 4), 5.0)
            && !Geo.Within(from, new AcPos(0x7F7F0001, 3, 0, 4), 4.999) && Geo.Within(from, new AcPos(0x7F7F0001, 3, 0, 4), 5.001));
        Check("within: height counts", !Geo.Within(from, new AcPos(0x7F7F0001, 0, 0, 40), 30.0) && Geo.Within(from, new AcPos(0x7F7F0001, 0, 0, 40), 40.0));
        Check("within: across the seam, as the distance has it", Geo.Within(new AcPos(0xBC9E0001, 190, 50, 10), new AcPos(0xBD9E0001, 2, 50, 10), 4.0)
            && !Geo.Within(new AcPos(0xBC9E0001, 190, 50, 10), new AcPos(0xBD9E0001, 2, 50, 10), 3.9));
        bool sameAnswer = true;
        for (int i = 0; i < 400; i++)
        {
            AcPos b = new AcPos((uint)(0x7F7F0001 + ((i % 7) << 24) + ((i % 5) << 16)), i * 0.37, i * 1.13, i * 0.05 - 10);
            for (int lim = 1; lim <= 20000; lim *= 7)
                if (Geo.Within(from, b, lim) != Geo.Distance(from, b) <= lim) sameAnswer = false;
        }
        Check("within: four hundred spots, the same answer as the distance at every limit", sameAnswer);
        Near("2D ignores height", Geo.Distance2D(new AcPos(0x7F7F0001, 0, 0, 0), new AcPos(0x7F7F0001, 3, 4, 99)), 5.0, 1e-9);
        Near("offset", Geo.Distance(emily, emily.Offset(3, 4, 0)), 5.0, 1e-9);

        Check("fmt m", Geo.FormatDistance(341.6, false) == "342 m");
        Check("fmt km", Geo.FormatDistance(1240, false) == "1.2 km");
        Check("fmt yd", Geo.FormatDistance(100, true) == "109 yd");
        Check("fmt mi", Geo.FormatDistance(3218.7, true) == "2.0 mi", Geo.FormatDistance(3218.7, true));

        AcPos o = new AcPos(0x7F7F0019, 100, 100, 0);
        Check("compass north", Geo.Compass(o, o.Offset(0, 50, 0)) == "north");
        Check("compass east", Geo.Compass(o, o.Offset(50, 0, 0)) == "east");
        Check("compass south-west", Geo.Compass(o, o.Offset(-50, -50, 0)) == "south-west");
        Check("compass north-west", Geo.Compass(o, o.Offset(-40, 45, 0)) == "north-west");
        Check("compass here", Geo.Compass(o, o) == "here");

        float lat, lng, alt;
        double range = PlaceFrom(o, o.Offset(10, 0, 2), 1.5, 2.5, 60, 0.1, out lat, out lng, out alt);
        Near("place close: exact spot", lng, o.Offset(10, 0, 0).EW, 1e-5); Near("place close: alt", alt, 4.5, 1e-4);
        Near("place close: range", range, Math.Sqrt(100 + 9), 1e-6);
        range = PlaceFrom(o, emily, 1.5, 2.5, 60, 0.1, out lat, out lng, out alt);
        Near("place far: capped", range, 60, 1e-9);

        // far targets float a little above the line of sight so rising ground doesn't bury them
        AcPos flat = o.Offset(0, 5000, 0);                                  // 5 km north, same height
        range = PlaceFrom(o, flat, 1.5, 1.5, 60, 0.1, out lat, out lng, out alt);
        double up = alt - (o.Z + 1.5), north = (lat + Geo.MapOffset) * 240.0 - o.GlobalY;
        Near("far lift: still exactly 60 m from your eyes", Math.Sqrt(up * up + north * north), 60, 1e-3);
        Near("far lift: 6 m above eye level", up, 60 * 0.1 / Math.Sqrt(1.01), 0.01);
        Near("far lift: straight north still", lng, o.EW, 1e-6);
        PlaceFrom(o, flat, 1.5, 1.5, 60, 0.0, out lat, out lng, out alt);
        Near("no lift asked: on the line of sight", alt, o.Z + 1.5, 1e-3);
        // it fades in: at the edge of the range nothing moves, at 1.5 x the range it's half
        PlaceFrom(o, o.Offset(0, 60.5, 0), 1.5, 1.5, 60, 0.1, out lat, out lng, out alt);
        Near("far lift: none just past the range", alt - (o.Z + 1.5), 0.05, 0.03);
        PlaceFrom(o, o.Offset(0, 90, 0), 1.5, 1.5, 60, 0.1, out lat, out lng, out alt);
        Near("far lift: half at 1.5 x the range", alt - (o.Z + 1.5), 3.0, 0.02);
        PlaceFrom(o, o.Offset(0, 59.9, 0), 1.5, 1.5, 60, 0.1, out lat, out lng, out alt);
        Near("inside the range: the real spot, no lift", alt, o.Z + 1.5, 1e-4);
        // a target far below still reads as below
        PlaceFrom(o, o.Offset(0, 1000, -400), 1.5, 1.5, 60, 0.1, out lat, out lng, out alt);
        Check("far lift: a target far below is still drawn below you", alt < o.Z - 10, alt.ToString());
        // straight overhead: no division by zero, still 60 m up
        range = PlaceFrom(o, o.Offset(0, 0, 500), 1.5, 1.5, 60, 0.1, out lat, out lng, out alt);
        Near("straight up", alt - (o.Z + 1.5), 60, 1e-3);
        range = PlaceFrom(o, o, 1.5, 1.5, 60, 0.1, out lat, out lng, out alt);
        Near("same spot: zero range", range, 0, 1e-9);
    }

    // ============================================================================================
    static void TableTests()
    {
        section = "table";
        int npc = 0, vendor = 0, portal = 0, town = 0, dungeon = 0, inDungeon = 0;
        foreach (Place p in table.All)
        {
            switch (p.Kind)
            {
                case PlaceKind.Npc: npc++; break;
                case PlaceKind.Vendor: vendor++; break;
                case PlaceKind.Portal: portal++; break;
                case PlaceKind.Town: town++; break;
                case PlaceKind.Dungeon: dungeon++; break;
            }
            if (p.Kind != PlaceKind.Dungeon && p.Group != 0) inDungeon++;
        }
        Check("npc count", npc > 2000 && npc < 4000, npc.ToString());
        Check("vendor count", vendor > 800 && vendor < 1500, vendor.ToString());
        Check("portal count", portal > 3000, portal.ToString());
        Check("town count", town >= 40, town.ToString());
        Check("dungeon names", dungeon > 700, dungeon.ToString());
        Check("dungeon blocks", table.DungeonBlocks > 900, table.DungeonBlocks.ToString());
        Check("some places are in dungeons", inDungeon > 500, inDungeon.ToString());
        Check("stamp names the data", table.Stamp.Contains("ACE-World-16PY"), table.Stamp);

        bool ids = true, keys = true, sane = true;
        for (int i = 0; i < table.All.Count; i++)
        {
            Place p = table.All[i];
            if (p.Id != i) ids = false;
            if (p.Key.Length == 0 && p.Name.Length > 0 && PlaceTable.Normalize(p.Name).Length > 0) keys = false;
            if (p.Kind != PlaceKind.Dungeon && (Math.Abs(p.Pos.X) > 3000 || Math.Abs(p.Pos.Y) > 3000 || Math.Abs(p.Pos.Z) > 3000)) sane = false;
        }
        Check("ids are indexes", ids); Check("search keys set", keys); Check("positions sane", sane);

        Place emily = null;
        foreach (Place p in table.All) if (p.Name == "Emily Yarow") emily = p;
        Check("emily present", emily != null);
        if (emily != null)
        {
            Check("emily is an NPC with her role", emily.Kind == PlaceKind.Npc && emily.Role == "Augmentation Trainer", emily.Role);
            Check("emily cell", emily.Pos.Cell == 0xBC9E0100, emily.Pos.Cell.ToString("X8"));
            Near("emily x", emily.Pos.X, 9.52, 0.01); Near("emily z", emily.Pos.Z, 70.0, 0.01);
            Check("emily on the surface (a building, not a dungeon)", emily.Group == 0);
        }

        // NPCs the server spawns from generators are in the table too: the Holtburg trophy collector stands
        // where its generator stands (0xA9B40000 87.27 156.12 66), and town criers stand by the town signs
        AcPos holtburgCollectorGen = new AcPos(0xA9B40000, 87.2695, 156.115, 66.005);
        Place collector = null, crier = null;
        bool traps = false, stopgaps = false, helpers = false;
        foreach (Place p in table.All)
        {
            if (p.Kind != PlaceKind.Npc && p.Kind != PlaceKind.Vendor) continue;
            if (p.Name == "Collector" && Geo.Distance(p.Pos, holtburgCollectorGen) < 1.0) collector = p;
            if (p.Name == "Town Crier" && p.Group == 0 && Geo.Distance2D(p.Pos, holtburgCollectorGen) < 800) crier = p;
            if (p.Name.EndsWith(" Trap") || p.Name == "Trap") traps = true;
            if (p.Role == "Stopgap" || p.Name.IndexOf("Booter", StringComparison.OrdinalIgnoreCase) >= 0) stopgaps = true;
            if (p.Name.EndsWith(" Caster")) helpers = true;
        }
        Check("spawned NPC: the Holtburg collector", collector != null && collector.Role == "Trophy Collector" && collector.Group == 0,
            collector == null ? "missing" : collector.Role);
        Check("spawned NPC: a town crier at Holtburg", crier != null && crier.Role == "Herald", crier == null ? "missing" : crier.Role);
        Check("no traps, stopgaps or helper casters listed as NPCs", !traps && !stopgaps && !helpers, traps + " " + stopgaps + " " + helpers);

        Check("surface cell has no group", table.GroupOf(new AcPos(0x7F7F0019, 1, 1, 1)) == 0);
        Check("indoor cell of a town block has no group", table.GroupOf(new AcPos(0xBC9E0100, 1, 1, 1)) == 0);

        // every way in stands on the surface, and every group that has a way in is a real dungeon group
        bool ok = true; int withWay = 0, noWay = 0;
        Dictionary<int, bool> groups = new Dictionary<int, bool>();
        foreach (Place p in table.All) if (p.Group != 0) groups[p.Group] = true;
        foreach (int g in groups.Keys)
        {
            List<Entrance> es = table.EntrancesOf(g);
            if (es == null) { noWay++; continue; }
            withWay++;
            foreach (Entrance en in es) if (table.GroupOf(en.Pos) != 0 || en.Name.Length == 0) ok = false;
        }
        Check("ways in stand on the surface", ok);
        Check("most dungeons with places have a way in", withWay > noWay, withWay + " vs " + noWay);

        // a dungeon everyone knows, by landblock from UtilityBelt's list
        Check("0x0139 is Mage Academy", table.GroupName(table.GroupOfBlock(0x0139)) == "Mage Academy", table.GroupName(table.GroupOfBlock(0x0139)));
        Check("Marketplace is a dungeon block", table.GroupOfBlock(0x016C) != 0 && table.GroupName(table.GroupOfBlock(0x016C)) == "Marketplace");
        List<Entrance> mk = table.EntrancesOf(table.GroupOfBlock(0x016C));
        Check("Marketplace is reached through the Town Network", mk != null && mk.Count > 0 && mk[0].Via.Contains("Town Network"), mk == null ? "none" : mk[0].Via);

        // nearest way in
        int academy = table.GroupOfBlock(0x0139);
        List<Entrance> ways = table.EntrancesOf(academy);
        if (ways != null && ways.Count > 0)
        {
            Entrance near = table.NearestEntrance(academy, ways[0].Pos.Offset(5, 5, 0));
            Check("nearest way in is the one you stand next to", ReferenceEquals(near, ways[0]));
        }
        Check("no way in for an unknown group", table.NearestEntrance(999999, new AcPos(0x7F7F0019, 0, 0, 0)) == null);

        // parsing a small hand-made table
        PlaceTable t = PlaceTable.Parse(new StringReader(
            "# test table\nN\tBob\tBaker\t7F7F0019\t10\t20\t5\nV\tAnn's Arms\t\t7F7F0105\t1\t2\t3\nP\tCave Portal\t0200\t7F800020\t50\t60\t7\n"
          + "T\tSmallville\t-\t7F7F0001\t0\t0\t0\nD\t0200\tThe Cave\t7\nD\t0201\tThe Cave\t7\nD\t0300\t\t8\nE\t7\tCave Portal\t\t7F800020\t50\t60\t7\n"
          + "broken line\nN\tNo Numbers\t\tZZZZ\tx\ty\tz\nN\tDeep Dan\tHermit\t02000110\t5\t5\t-6\n"));
        Check("mini: places", t.All.Count == 6, t.All.Count.ToString());                // 5 placed + 1 named dungeon
        Check("mini: stamp", t.Stamp == "test table");
        Check("mini: portal role is the dungeon's name", t.All[2].Kind == PlaceKind.Portal && t.All[2].Role == "The Cave", t.All[2].Role);
        Check("mini: two blocks, one dungeon", t.GroupOfBlock(0x0200) == 7 && t.GroupOfBlock(0x0201) == 7 && t.GroupName(7) == "The Cave");
        Check("mini: unnamed dungeon has no search entry", t.GroupName(8) == "");
        Check("mini: dan is in the cave", t.All[4].Name == "Deep Dan" && t.All[4].Group == 7);
        Check("mini: dungeon entry", t.All[5].Kind == PlaceKind.Dungeon && t.All[5].Name == "The Cave" && t.All[5].Group == 7);
        Check("mini: apostrophe key", t.All[1].Key == "anns arms", t.All[1].Key);
        Check("mini: empty table works", PlaceTable.Parse(new StringReader("")).All.Count == 0);
    }

    // ============================================================================================
    static void SearchTests()
    {
        section = "search";
        Check("normalize", PlaceTable.Normalize("  Asheron's   Lesser-Benediction! ") == "asherons lesser benediction", PlaceTable.Normalize("  Asheron's   Lesser-Benediction! "));
        Check("tier exact", PlaceTable.MatchTier("emily yarow", "emily yarow") == 0);
        Check("tier prefix", PlaceTable.MatchTier("emily yarow", "emily") == 1);
        Check("tier words", PlaceTable.MatchTier("emily yarow", "yar em") == 2);
        Check("tier word start", PlaceTable.MatchTier("ginkyo the blacksmith", "black") == 2);
        Check("tier contains", PlaceTable.MatchTier("emily yarow", "aro") == 3);
        Check("tier none", PlaceTable.MatchTier("emily yarow", "bob") == -1);
        Check("tier empty", PlaceTable.MatchTier("emily yarow", "") == -1);

        AcPos cragstone = new AcPos(0xBB9D0019, 100, 100, 60);       // next to Emily's landblock
        int total;
        List<SearchHit> hits = table.Search("emily yarow", true, cragstone, null, 5, out total);
        Check("exact name first", hits.Count >= 1 && hits[0].Place.Name == "Emily Yarow" && hits[0].Tier == 0);
        Check("distance is filled in", hits.Count >= 1 && hits[0].Distance > 50 && hits[0].Distance < 600, hits.Count > 0 ? hits[0].Distance.ToString() : "");

        hits = table.Search("EMILY", true, cragstone, null, 5, out total);
        Check("prefix, any case", hits.Count >= 1 && hits[0].Place.Name == "Emily Yarow");

        hits = table.Search("blacksmith", true, cragstone, null, 8, out total);
        Check("role search finds many", total > 20, total.ToString());
        bool sorted = true;
        for (int i = 1; i < hits.Count; i++)
            if (hits[i].Tier == hits[i - 1].Tier && hits[i].Distance < hits[i - 1].Distance) sorted = false;
        Check("same-quality hits are nearest first", sorted);
        Check("max respected", hits.Count == 8);
        bool allBlack = true;
        foreach (SearchHit h in hits) if (PlaceTable.Normalize(h.Place.Name + " " + h.Place.Role).IndexOf("blacksmith") < 0) allBlack = false;
        Check("every hit is a blacksmith", allBlack);

        // nearest blacksmith changes with where you stand
        List<SearchHit> far = table.Search("blacksmith", true, new AcPos(0x27EC0019, 50, 50, 80), null, 1, out total);
        Check("different place, different nearest", far.Count == 1 && hits.Count > 0 && far[0].Place.Id != hits[0].Place.Id);

        // two trainers share the Cragstone windmill (Emily Yarow and Gustuv Lansdown, 2 m apart): the nearer one wins
        hits = table.Search("augmentation trainer", true, new AcPos(0xBC9E0100, 9.52, 108.19, 70), null, 3, out total);
        Check("nearest augmentation trainer on Emily's spot is Emily", hits.Count > 1 && hits[0].Place.Name == "Emily Yarow" && hits[1].Place.Name == "Gustuv Lansdown", hits.Count > 0 ? hits[0].Place.Name : "none");
        hits = table.Search("augmentation trainer", true, new AcPos(0xBC9E0100, 10.09, 106.21, 70), null, 3, out total);
        Check("and on Gustuv's spot it's Gustuv", hits.Count > 1 && hits[0].Place.Name == "Gustuv Lansdown" && hits[1].Place.Name == "Emily Yarow", hits.Count > 0 ? hits[0].Place.Name : "none");
        Check("there are trainers elsewhere too", total > 10, total.ToString());

        hits = table.Search("mage academy", true, cragstone, null, 5, out total);
        Check("dungeon by name", hits.Count > 0 && hits[0].Place.Kind == PlaceKind.Dungeon && hits[0].Tier == 0, hits.Count > 0 ? hits[0].Place.Kind.ToString() : "none");
        Check("dungeon distance goes by the way in", hits.Count > 0 && hits[0].ViaEntrance && hits[0].Distance < double.MaxValue);

        hits = table.Search("holtburg", true, cragstone, null, 5, out total);
        Check("town by name", hits.Count > 0 && hits[0].Place.Kind == PlaceKind.Town && hits[0].Place.Name == "Holtburg", hits.Count > 0 ? hits[0].Place.Name : "none");

        // asking for a job finds the nearest one doing it, whether it's their name or their role
        AcPos holtburg = new AcPos(0xA9B40019, 100, 100, 94);
        hits = table.Search("blacksmith", true, holtburg, null, 8, out total);
        Check("nearest blacksmith in Holtburg is the Holtburg blacksmith", hits.Count > 0 && hits[0].Place.Name == "Sedor Wystan the Blacksmith" && hits[0].Distance < 100,
            hits.Count > 0 ? hits[0].Place.Name + " " + hits[0].Distance : "none");
        bool nearestFirst = true;
        for (int i = 1; i < hits.Count; i++) if (hits[i].Distance < hits[i - 1].Distance - 10) nearestFirst = false;
        Check("and the rest follow by distance, named Blacksmith or not", nearestFirst && hits.Count == 8);
        bool sawNamed = false, sawRole = false;
        List<SearchHit> all = table.Search("blacksmith", true, holtburg, null, 500, out total);
        foreach (SearchHit h in all)
        {
            if (h.Tier != 0) continue;
            if (h.Place.Key == "blacksmith") sawNamed = true; else sawRole = true;
        }
        Check("both kinds count as exact", sawNamed && sawRole);

        // a portal's destination is a weaker match than a name: "holtburg" is the town even next to a portal that leads there
        Place toHoltburg = null, namedHoltburgInDungeon = null;
        foreach (Place p in table.All)
        {
            if (p.Kind != PlaceKind.Portal) continue;
            if (p.Group == 0 && p.RoleKey == "holtburg" && p.Key != "holtburg" && toHoltburg == null) toHoltburg = p;
            if (p.Group != 0 && p.Key == "holtburg" && namedHoltburgInDungeon == null) namedHoltburgInDungeon = p;
        }
        if (toHoltburg != null)
        {
            hits = table.Search("holtburg", true, toHoltburg.Pos.Offset(2, 0, 0), null, 5, out total);
            Check("next to a portal leading to Holtburg, holtburg is still the town", hits.Count > 0 && hits[0].Place.Kind == PlaceKind.Town, hits.Count > 0 ? hits[0].Place.Name + " " + hits[0].Place.Kind : "none");
        }
        // but inside a dungeon you can't walk to the town: a portal called Holtburg in that dungeon is what you want
        Check("there is a portal called Holtburg inside a dungeon", namedHoltburgInDungeon != null);
        if (namedHoltburgInDungeon != null)
        {
            hits = table.Search("holtburg", true, namedHoltburgInDungeon.Pos.Offset(2, 0, 0), null, 5, out total);
            Check("inside that dungeon, holtburg is the portal next to you", hits.Count > 0 && hits[0].Place.Kind == PlaceKind.Portal && hits[0].Place.Id == namedHoltburgInDungeon.Id
                && hits[0].Distance < 5, hits.Count > 0 ? hits[0].Place.Name + " " + hits[0].Place.Kind + " " + hits[0].Distance : "none");
            bool townListed = false;
            foreach (SearchHit h in hits) if (h.Place.Kind == PlaceKind.Town) townListed = true;
            Check("the town is still offered", townListed);
        }
        // without a position there's no "reachable": the town comes first again
        hits = table.Search("holtburg", false, default(AcPos), null, 5, out total);
        Check("no position: town first", hits.Count > 0 && hits[0].Place.Kind == PlaceKind.Town);

        hits = table.Search("zzzz no such thing", true, cragstone, null, 5, out total);
        Check("no match", hits.Count == 0 && total == 0);
        hits = table.Search("   ", true, cragstone, null, 5, out total);
        Check("blank query", hits.Count == 0);

        // without knowing where you are, it still finds things
        hits = table.Search("emily yarow", false, default(AcPos), null, 5, out total);
        Check("no position: still found", hits.Count > 0 && hits[0].Place.Name == "Emily Yarow" && hits[0].Distance == double.MaxValue);

        // your own saved places come first among equally good matches
        List<Place> mine = new List<Place>();
        Place home = new Place(); home.Kind = PlaceKind.Saved; home.Name = "Emily Yarow"; home.Pos = new AcPos(0x10100019, 1, 1, 1); home.Key = PlaceTable.Normalize(home.Name);
        mine.Add(home);
        hits = table.Search("emily yarow", true, cragstone, mine, 5, out total);
        Check("saved place first", hits.Count >= 2 && hits[0].Place.Kind == PlaceKind.Saved && hits[1].Place.Kind == PlaceKind.Npc);

        // a place inside a dungeon: distance is to the way in, or unknown if there is none
        Place deepWith = null, deepWithout = null;
        foreach (Place p in table.All)
        {
            if (p.Kind != PlaceKind.Npc || p.Group == 0) continue;
            if (table.EntrancesOf(p.Group) != null) { if (deepWith == null) deepWith = p; }
            else if (deepWithout == null) deepWithout = p;
        }
        bool via;
        Check("found a dungeon NPC with a way in", deepWith != null);
        Check("found a dungeon NPC without", deepWithout != null);
        if (deepWith != null)
        {
            double d = table.DistanceTo(deepWith, true, cragstone, out via);
            Check("dungeon NPC: distance via the way in", via && d < double.MaxValue);
            AcPos inside = deepWith.Pos.Offset(3, 4, 0);
            d = table.DistanceTo(deepWith, true, inside, out via);
            Near("dungeon NPC from inside: direct", d, 5.0, 1e-6);
            Check("dungeon NPC from inside: not via", !via);
            Place town = null;
            foreach (Place p in table.All) if (p.Kind == PlaceKind.Town) { town = p; break; }
            d = table.DistanceTo(town, true, inside, out via);
            Check("surface place from inside a dungeon: unknown", d == double.MaxValue);
        }
        if (deepWithout != null)
        {
            double d = table.DistanceTo(deepWithout, true, cragstone, out via);
            Check("no way in: distance unknown", d == double.MaxValue && !via);
        }
    }

    // ============================================================================================
    static void SettingsTests()
    {
        section = "settings";
        Settings s = new Settings();
        Check("defaults", s.ShowIcon && s.ShowDiamond && s.ShowArrow && s.ShowLabel && s.Icon == "bang" && !s.Yards && s.SizePercent == 100 && s.MaxRange == 60 && s.ClickCoords
            && s.MapNear == 10000);
        s.ShowIcon = false; s.Icon = "question"; s.Yards = true; s.SizePercent = 175; s.MaxRange = 90; s.ClickCoords = false; s.Shadow = false; s.MapNear = 2500;
        s.LastTarget = "Npc|Emily Yarow|Augmentation Trainer|BC9E0100|9.52|108.19|70|1";
        Settings r = new Settings();
        r.FromLines(s.ToLines());
        Check("round trip", !r.ShowIcon && r.Icon == "question" && r.Yards && r.SizePercent == 175 && r.MaxRange == 90 && !r.ClickCoords && !r.Shadow && r.LastTarget == s.LastTarget
            && r.MapNear == 2500);
        r = new Settings();
        r.FromLines(new string[] { "SizePercent=9999", "MaxRange=1", "Icon=banana", "Nonsense=1", "garbage", "", "# comment", "Yards=maybe", "ShowArrow=off", "MapNear=400000" });
        Check("clamped and tolerant", r.SizePercent == 300 && r.MaxRange == 20 && r.Icon == "bang" && !r.Yards && !r.ShowArrow && r.MapNear == 100000);
        r = new Settings();
        r.FromLines(new string[] { "MapNear=-200" });
        Check("...and below nothing is nothing: as far as the world goes", r.MapNear == 0);
        r = new Settings();
        r.FromLines(new string[] { "MapNear=what" });
        Check("...a value that isn't a number leaves it as it comes", r.MapNear == 10000);
        string file = Path.Combine(tmpDir, "sub", "Server_Char.ini");
        s.Save(file);
        r = new Settings();
        r.Load(file);
        Check("file round trip (makes the folder)", r.Icon == "question" && r.SizePercent == 175);
        r = new Settings();
        r.Load(Path.Combine(tmpDir, "missing.ini"));
        Check("missing file = defaults", r.Icon == "bang");
        // Load replaces everything: the next character must not inherit the last one's settings or waypoint
        r.Load(file);
        r.Load(Path.Combine(tmpDir, "missing.ini"));
        Check("load from a missing file resets a used object", r.ShowIcon && r.Icon == "bang" && !r.Yards && r.SizePercent == 100 && r.MaxRange == 60
            && r.ClickCoords && r.Shadow && r.LastTarget == "");
        string partial = Path.Combine(tmpDir, "partial.ini");
        File.WriteAllText(partial, "Yards=true\n");
        r.Load(file);
        r.Load(partial);
        Check("a key the file lacks is the default", r.Yards && r.Icon == "bang" && r.SizePercent == 100 && r.LastTarget == "");
        r.SizePercent = 250; r.Icon = "contract"; r.LastTarget = "x";
        r.Reset();
        Check("reset", r.SizePercent == 100 && r.Icon == "bang" && r.LastTarget == "" && r.ShowIcon && r.ShowDiamond && r.ShowArrow && r.ShowLabel);
        Check("icon list", Settings.IsIcon("bang") && Settings.IsIcon("question") && Settings.IsIcon("contract") && !Settings.IsIcon("contract16") && !Settings.IsIcon("x"));
        // a settings file written by 1.0: the short-id contract icon and the 2D text switch are gone
        Settings old = new Settings();
        old.FromLines(new string[] { "Icon=contract16", "Text2D=true", "Yards=true" });
        Check("1.0 file: contract16 becomes contract, Text2D is ignored", old.Icon == "contract" && old.Yards && old.ShowLabel);
        Check("and it isn't written back", string.Join("|", old.ToLines()).IndexOf("Text2D", StringComparison.Ordinal) < 0);
        // the camera switch: on unless the file says otherwise (a 1.2 file doesn't say)
        Check("1.2 file: no Camera line means on", old.Camera && new Settings().Camera);
        old.FromLines(new string[] { "Camera=false" });
        Check("camera off is read", !old.Camera);
        Settings back = new Settings();
        back.FromLines(old.ToLines());
        Check("camera off survives a save and a load", !back.Camera && string.Join("|", old.ToLines()).IndexOf("Camera=false", StringComparison.Ordinal) >= 0);
        back.Reset();
        Check("reset turns the camera back on", back.Camera);
    }

    // ============================================================================================
    static void SavedTests()
    {
        section = "saved";
        string file = Path.Combine(tmpDir, "YourServer_places.txt");
        SavedPlaces sp = new SavedPlaces();
        sp.Load(file);
        Check("no file yet", sp.Items.Count == 0);
        Check("put new", !sp.Put("Darkbeat", new AcPos(0x016C0105, 10.5, -20.25, 0.01), true, 0));
        Check("put replaces by name, any case", sp.Put("darkbeat", new AcPos(0x016C0105, 11, -20, 0), true, 0) && sp.Items.Count == 1);
        sp.Put("Farm spot", AcPos.FromMap(10, 20, 0), false, 0);
        sp.Save();
        SavedPlaces again = new SavedPlaces();
        again.Load(file);
        Check("reloaded", again.Items.Count == 2);
        Place d = again.Find("DARKBEAT");
        Check("find", d != null && d.Pos.Cell == 0x016C0105 && Math.Abs(d.Pos.X - 11) < 1e-9 && d.HasZ && d.Kind == PlaceKind.Saved);
        Place f = again.Find("farm spot");
        Check("flat place keeps its flag", f != null && !f.HasZ);
        Check("remove", again.Remove("Darkbeat") && !again.Remove("Darkbeat") && again.Items.Count == 1);
        File.WriteAllText(file, "# header\nGood\t7F7F0019\t1\t2\t3\nbad line\nAlso Bad\tXYZ\t1\t2\t3\n\n");
        again.Load(file);
        Check("bad lines skipped", again.Items.Count == 1 && again.Items[0].Name == "Good");

        // Refresh: reload only when the file changed on disk
        Check("refresh: unchanged file is left alone", !again.Refresh());
        SavedPlaces other = new SavedPlaces();
        other.Load(file);
        other.Put("From the other client", AcPos.FromMap(1, 2, 0), false, 0);
        other.Save();
        Check("refresh: picks up another writer's change", again.Refresh() && again.Items.Count == 2 && again.Find("from the other client") != null);
        Check("refresh: then quiet again", !again.Refresh() && !other.Refresh());
        File.Delete(file);
        Check("refresh: file deleted = empty list", again.Refresh() && again.Items.Count == 0);
        Check("refresh: still no file, nothing to do", !again.Refresh());
        again.Put("Back", AcPos.FromMap(3, 4, 0), false, 0);
        again.Save();
        Check("refresh: own save isn't a change", !again.Refresh() && again.Items.Count == 1);
        Check("refresh: the other one sees the file come back", other.Refresh() && other.Items.Count == 1 && other.Items[0].Name == "Back");
        SavedPlaces none = new SavedPlaces();
        Check("refresh: never loaded", !none.Refresh());
        none.Load(Path.Combine(tmpDir, "no-such-places.txt"));
        Check("refresh: no file from the start", !none.Refresh() && none.Items.Count == 0);
        File.WriteAllText(file, "Huge\t7F7F0019\t1e999\t2\t3\nOver\tFFFFFFFFFF\t1\t2\t3\nFine\t7F7F0019\t1\t2\t3\n");
        again.Load(file);
        Check("numbers that overflow are skipped, not fatal", again.Items.Count >= 1 && again.Find("Fine") != null && again.Find("Over") == null, again.Items.Count.ToString());
    }

    // ============================================================================================
    static void MarkerTests()
    {
        section = "marker";
        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);

        // stand 2 km south of Emily, on the surface
        AcPos emily = new AcPos(0xBC9E0100, 9.52482, 108.187, 70.005);
        g.Me = emily.Offset(0, -2000, -10);
        g.Me.Cell = 0xBC9E0019;                                    // outdoor cell number; the math only uses the block
        e.Command("Emily Yarow");
        Check("says what it marked", g.Said("[WP] Marked Emily Yarow, Augmentation Trainer, at 24.9N 48.5E."), g.Last);
        Check("has target", e.HasTarget && e.Target.Name == "Emily Yarow");
        Near("table position is the database's, to the centimeter", Geo.Distance(e.Target.Pos, emily), 0, 0.01);
        emily = e.Target.Pos;
        Check("target saved for next login", e.SettingsDirty && e.Settings.LastTarget.StartsWith("Npc|Emily Yarow|"));
        Check("window line", e.TargetLine == "Emily Yarow (Augmentation Trainer)", e.TargetLine);

        int t = Run(e, 1000, 300);
        MarkerFrame f = d.Last;
        Check("drew", f != null && f.Visible);
        Near("far: drawn 60 m out", DrawnRange(g, f, f.Diamond.Alt), 60, 0.05);
        // direction: due north and slightly up
        Near("far: same east-west as you", f.Diamond.Lng, g.Me.EW, 1e-5);
        Check("far: north of you", f.Diamond.Lat > g.Me.NS);
        Check("parts stack upward: diamond, icon, distance, name", f.Diamond.Alt < f.Icon.Alt && f.Icon.Alt < f.TextLine.Alt && f.TextLine.Alt < f.TitleLine.Alt);
        Near("icon size at 60 m", f.IconSize, SizeAt(60, Engine.IconPerMeter), 0.01);
        Near("small diamond under the icon", f.DiamondSize, SizeAt(60, Engine.DiamondPerMeter), 0.01);
        Near("text size at 60 m", f.TextSize, SizeAt(60, Engine.TextPerMeter), 0.01);
        Near("which is the 3.9 m icon the screenshots were sized for", f.IconSize, 3.9, 0.01);
        Check("label: name above", f.Title == "Emily Yarow", f.Title);
        Check("label: distance below, no height note this far out", f.Text == "2.0 km", f.Text);
        Check("no camera here: parts face the camera the old way", !f.Flat);
        // nothing overlaps: a picture of size s is s tall around its middle, text has capitals 0.7 s tall around its middle
        Check("icon clears the diamond", f.Icon.Alt - f.IconSize / 2 >= f.Diamond.Alt + f.DiamondSize / 2);
        Check("distance clears the icon", f.TextLine.Alt - 0.36 * f.TextSize > f.Icon.Alt + f.IconSize / 2);
        Check("name clears the distance", f.TitleLine.Alt - 0.36 * f.TextSize > f.TextLine.Alt + 0.36 * f.TextSize + 0.2 * f.TextSize);
        Check("and sits within two lines of it", f.TitleLine.Alt - f.TextLine.Alt < 1.5 * f.TextSize);
        // the dark copy of each line: you look north at it, so a little east (right), a little north (behind), a little lower
        Near("dark copy: to the right", (f.TextEdge.Lng - f.Diamond.Lng) * 240, Engine.ShadowRight * f.TextSize, 0.004);
        Near("dark copy: behind", (f.TextEdge.Lat - f.Diamond.Lat) * 240, Engine.ShadowBack * f.TextSize, 0.004);
        double lower = f.TextLine.Alt - f.TextEdge.Alt;
        Near("dark copy: lower", lower, Engine.ShadowDown * f.TextSize, 1e-4);
        Near("dark copy: the name's is as much lower", f.TitleLine.Alt - f.TitleEdge.Alt, lower, 1e-4);
        Check("dark copy: both stand at the same spot on the map", f.TitleEdge.Lat == f.TextEdge.Lat && f.TitleEdge.Lng == f.TextEdge.Lng);
        Check("dark copy: small next to the letters", lower < 0.1 * f.TextSize && lower > 0.05 * f.TextSize);
        // a letter's stroke in Arial is about 0.09 of the letter height: the copy has to stay inside that on screen,
        // or the words look doubled (that's what 1.1 did up close)
        double sideways = Engine.ShadowRight, drop = Engine.ShadowDown;
        Check("dark copy: closer than a stroke's width", Math.Sqrt(sideways * sideways + drop * drop) < 0.085, Math.Sqrt(sideways * sideways + drop * drop).ToString());
        Check("icon key", f.IconKey == "bang");
        Check("pointer on, aimed at the real spot", f.Pointer && Math.Abs(f.PointerLat - emily.NS) < 1e-4 && Math.Abs(f.PointerLng - emily.EW) < 1e-4 && Math.Abs(f.PointerAlt - (emily.Z + 2.2)) < 1e-3);
        Check("window distance line", e.DistanceLine == "2.0 km north", e.DistanceLine);
        Check("about 10 draws a second", d.Frames.Count >= 3 && d.Frames.Count <= 5, d.Frames.Count.ToString());

        // 30 m away: the marker sits on the real spot, 2.2 m over her
        g.Me = emily.Offset(0, -30, 0);
        t = Run(e, t + 16, 400);
        f = d.Last;
        Near("near: on the spot NS", f.Diamond.Lat, emily.NS, 1e-5); Near("near: on the spot EW", f.Diamond.Lng, emily.EW, 1e-5);
        Near("near: base 2.2 m over the target", f.Diamond.Alt, emily.Z + 2.2, 1e-3);
        Check("near: label without height note", f.Title == "Emily Yarow" && f.Text == "30 m", f.Title + " / " + f.Text);
        // seen from the east now (walk round her): right is north, behind is west
        g.Me = emily.Offset(30, 0, 0);
        t = Run(e, t + 16, 400);
        MarkerFrame side = d.Last;
        Near("from the east: dark copy to the right is north", (side.TextEdge.Lat - side.Diamond.Lat) * 240, Engine.ShadowRight * side.TextSize, 0.004);
        Near("from the east: behind is west", (side.TextEdge.Lng - side.Diamond.Lng) * 240, -Engine.ShadowBack * side.TextSize, 0.004);
        // standing right under it (two floors down) there is no "toward it": the way you face decides (east here: right is south)
        g.Me = emily.Offset(0, 0, -12);
        g.Heading = 90;
        t = Run(e, t + 16, 400);
        side = d.Last;
        Near("under it, facing east: behind is east", (side.TextEdge.Lng - side.Diamond.Lng) * 240, Engine.ShadowBack * side.TextSize, 0.004);
        Near("under it, facing east: right is south", (side.TextEdge.Lat - side.Diamond.Lat) * 240, -Engine.ShadowRight * side.TextSize, 0.004);
        g.Heading = 0;
        g.Me = emily.Offset(0, -30, 0);
        t = Run(e, t + 16, 400);
        f = d.Last;
        double range = Math.Sqrt(30 * 30 + (2.2 - 1.5) * (2.2 - 1.5));
        Near("near: icon size follows range", f.IconSize, SizeAt(range, Engine.IconPerMeter), 0.01);

        // walking: the label changes at most 4 times a second
        int changes = 0; string last = f.Text; int start = d.Frames.Count;
        for (int ms = 0; ms < 2000; ms += 16)
        {
            g.Me = emily.Offset(0, -30 + ms * 0.006, 0);            // 6 m/s
            e.Tick(t + 16 + ms);
        }
        t += 16 + 2000;
        for (int i = start; i < d.Frames.Count; i++) if (d.Frames[i].Text != last) { changes++; last = d.Frames[i].Text; }
        Check("label rebuilt at most 4 times a second", changes >= 4 && changes <= 9, changes.ToString());

        // arrive
        g.Chat.Clear();
        g.Me = emily.Offset(0, -2, 0);
        t = Run(e, t + 16, 400);
        Check("arrival said once", g.Count("You're at Emily Yarow.") == 1);
        Check("pointer off when you're close", !d.Last.Pointer);
        // up close the size counts from the camera, taken to be 10 m behind you: never smaller than that
        double closeRange = Math.Sqrt(2 * 2 + (2.2 - 1.5) * (2.2 - 1.5));
        Near("icon size up close", d.Last.IconSize, SizeAt(closeRange, Engine.IconPerMeter), 1e-3);
        Check("about two thirds of a meter", d.Last.IconSize > 0.6 && d.Last.IconSize < 0.75, d.Last.IconSize.ToString());
        // you're there: the name and distance are put away, the icon and the diamond stay
        Check("arrived: label put away", d.Last.TextSize == 0 && d.Last.Text == "" && d.Last.Title == "" && !d.Last.Edge);
        Check("arrived: icon and diamond stay", d.Last.IconSize > 0 && d.Last.DiamondSize > 0 && d.Last.Visible);
        Check("the window still has the distance", e.DistanceLine.StartsWith("2 m"), e.DistanceLine);
        t = Run(e, t + 16, 800);
        Check("arrival not repeated", g.Count("You're at Emily Yarow.") == 1);
        // the label goes at 4 m and comes back at 6 m, so it doesn't flicker when you stand at the edge
        g.Me = emily.Offset(0, -5, 0);
        t = Run(e, t + 16, 300);
        Check("5 m out again: still put away", d.Last.TextSize == 0);
        g.Me = emily.Offset(0, -6.5, 0);
        t = Run(e, t + 16, 300);
        Check("6.5 m: label back", d.Last.TextSize > 0 && d.Last.Text == "6 m" && d.Last.Title == "Emily Yarow", d.Last.Text);
        g.Me = emily.Offset(0, -5, 0);
        t = Run(e, t + 16, 300);
        Check("5 m coming in: label still there", d.Last.TextSize > 0 && d.Last.Text == "5 m");
        g.Me = emily.Offset(0, -3.9, 0);
        t = Run(e, t + 16, 300);
        Check("3.9 m: put away", d.Last.TextSize == 0);
        // directly under it but two floors down counts as far: the real distance decides
        g.Me = emily.Offset(0, 0, -12);
        t = Run(e, t + 16, 300);
        Check("12 m below: label shown with the height note", d.Last.TextSize > 0 && d.Last.Text == "12 m  (12 m up)", d.Last.Text);
        g.Me = emily.Offset(0, -2, 0);
        t = Run(e, t + 16, 300);
        g.Me = emily.Offset(0, -40, 0);
        t = Run(e, t + 16, 300);
        g.Me = emily.Offset(0, -1, 0);
        t = Run(e, t + 16, 300);
        Check("arrival said again after leaving and coming back", g.Count("You're at Emily Yarow.") == 2);

        // below her: "down"
        g.Me = emily.Offset(0, -20, 12);
        t = Run(e, t + 16, 400);
        Check("down note", d.Last.Text == "23 m  (12 m down)" && d.Last.Title == "Emily Yarow", d.Last.Text);

        // clear
        int clears = d.Clears;
        e.Command("clear");
        Check("clear clears", !e.HasTarget && d.Clears > clears && g.Last == "[WP] Cleared." && e.Settings.LastTarget == "");
        int frames = d.Frames.Count;
        t = Run(e, t + 16, 300);
        Check("nothing drawn without a target", d.Frames.Count == frames);
        e.Command("clear");
        Check("clear twice", g.Last == "[WP] Nothing was marked.");

        // map coordinates only: marker stays at your height, no height note
        // (this far out the fast route would take the marker; that has tests of its own)
        e.Settings.Routes = false;
        g.Me = new AcPos(0x7F7F0019, 100, 100, 33);
        e.Command("24.9N 48.5E");
        Check("coords marked", g.Last == "[WP] Marked Waypoint at 24.9N 48.5E (height unknown).", g.Last);
        t = Run(e, t + 16, 300);
        f = d.Last;
        Check("flat target: no up/down", f.Title == "Waypoint" && !f.Text.Contains("up") && !f.Text.Contains("down"), f.Title + " / " + f.Text);
        // no height known: the target counts as level with you. Far away, so the marker floats 6 m over eye level, 60 m out
        Near("flat target, far: floats just above eye level", f.Diamond.Alt, 33 + 1.5 + 5.97, 0.1);
        g.Me = AcPos.FromMap(24.9, 48.5, 33).Offset(0, -20, 0);
        t = Run(e, t + 16, 300);
        Near("flat target, close: 2.2 m over your own height", d.Last.Diamond.Alt, 33 + 2.2, 0.01);
        g.Me = new AcPos(0x7F7F0019, 100, 100, 33);

        // marking the spot you stand on, or something right next to you, doesn't answer "You're at ..."
        g.Me = new AcPos(0x7F7F0019, 50, 50, 20);
        g.Chat.Clear();
        e.Command("here Camp");
        t = Run(e, t + 16, 500);
        Check("here: marked, no arrival line", g.Count("Marked Camp") == 1 && g.Count("You're at") == 0, g.Last);
        g.Me = new AcPos(0x7F7F0019, 50, 90, 20);                  // walk 40 m off
        t = Run(e, t + 16, 300);
        g.Me = new AcPos(0x7F7F0019, 50, 51, 20);                  // and back
        t = Run(e, t + 16, 300);
        Check("here: coming back to it does say so", g.Count("You're at Camp.") == 1);
        g.Chat.Clear();
        g.Me = emily.Offset(0, -6, 0);
        e.Command("Emily Yarow");
        g.Me = emily.Offset(0, -1, 0);
        t = Run(e, t + 16, 300);
        Check("marked from 6 m away: no arrival line for the last steps", g.Count("You're at") == 0);

        // restoring after a relog: same target, no chat line, no "you're there" spam
        e.Command("Emily Yarow");
        FakeGame g2; FakeDrawer d2;
        Engine e2 = NewEngine(out g2, out d2);
        e2.Settings.FromLines(e.Settings.ToLines());
        g2.Me = emily.Offset(0, -1, 0);
        e2.RestoreTarget();
        Check("restored quietly", e2.HasTarget && e2.Target.Name == "Emily Yarow" && e2.Target.Role == "Augmentation Trainer" && g2.Chat.Count == 0);
        Run(e2, 5000, 300);
        Check("restored target draws", d2.Last != null && d2.Last.Visible);
        Check("no arrival line right after login", g2.Count("You're at") == 0);
        Engine e3 = NewEngine(out g2, out d2);
        e3.Settings.LastTarget = "rubbish|x";
        e3.RestoreTarget();
        Check("bad saved target ignored", !e3.HasTarget);

        // another character logs in on the same client: their settings have no waypoint, so the old one must go
        Run(e2, 6000, 300);
        int clearsBefore = d2.Clears;
        e3 = NewEngine(out g2, out d2);
        e3.Command("Emily Yarow");
        Run(e3, 1000, 300);
        Check("has a marker", e3.HasTarget && d2.Last != null && d2.Last.Visible);
        clearsBefore = d2.Clears;
        int chat = g2.Chat.Count, frameCount = d2.Frames.Count;
        e3.Settings.Reset();                               // what Settings.Load does for a character with no file
        e3.RestoreTarget();
        Check("next character: old waypoint dropped", !e3.HasTarget && d2.Clears > clearsBefore && e3.TargetLine == "No waypoint", e3.TargetLine);
        Check("next character: quietly", g2.Chat.Count == chat);
        Run(e3, 2000, 300);
        Check("next character: nothing drawn", d2.Frames.Count == frameCount);

        // a login clears "stuck in portal space" and "drawing is broken" from the session before
        e3.Command("Emily Yarow");
        e3.PortalEnter();
        e3.Logoff();
        e3.RestoreTarget();
        frameCount = d2.Frames.Count;
        Run(e3, 3000, 300);
        Check("login after a logoff in portal space still draws", d2.Frames.Count > frameCount);

        // leaving portal space rebuilds everything, not just the arrow
        clearsBefore = d2.Clears;
        e3.PortalEnter();
        Check("portal enter clears", d2.Clears == clearsBefore + 1);
        e3.PortalExit();
        Check("portal exit clears again (objects made early are remade)", d2.Clears == clearsBefore + 2);
        frameCount = d2.Frames.Count;
        Run(e3, 4000, 200);
        Check("not at once: it takes a moment to see where you came out", d2.Frames.Count == frameCount);
        Run(e3, 4216, 300);
        Check("and draws", d2.Frames.Count > frameCount);
    }

    // ============================================================================================
    // A made-up game memory for the camera reader: blocks of bytes at addresses.
    sealed class FakeMemory
    {
        public readonly Dictionary<uint, byte[]> Blocks = new Dictionary<uint, byte[]>();
        public int Reads;
        public bool Throws;

        public bool Read(uint address, byte[] buffer, int count)
        {
            Reads++;
            if (Throws) throw new DllNotFoundException("kernel32.dll");
            foreach (KeyValuePair<uint, byte[]> b in Blocks)
            {
                if (address >= b.Key && address + (uint)count <= b.Key + (uint)b.Value.Length)
                {
                    Array.Copy(b.Value, (int)(address - b.Key), buffer, 0, count);
                    return true;
                }
            }
            return false;
        }

        public void Point(uint to)
        {
            Blocks[GameCamera.SmartBoxPointer] = BitConverter.GetBytes(to);
        }
    }

    static void PutFloat(byte[] b, int at, double v) { Array.Copy(BitConverter.GetBytes((float)v), 0, b, at, 4); }

    /// <summary>Rotates v by the quaternion (w, x, y, z): q v q*, written out. Independent of the plugin's formulas.</summary>
    static double[] Rotate(double[] q, double[] v)
    {
        double w = q[0], x = q[1], y = q[2], z = q[3];
        // t = 2 q_vec x v ; v' = v + w t + q_vec x t
        double tx = 2 * (y * v[2] - z * v[1]), ty = 2 * (z * v[0] - x * v[2]), tz = 2 * (x * v[1] - y * v[0]);
        return new double[] { v[0] + w * tx + (y * tz - z * ty), v[1] + w * ty + (z * tx - x * tz), v[2] + w * tz + (x * ty - y * tx) };
    }

    /// <summary>Quaternion for a view turned headingDeg clockwise from north, then tipped downDeg down.</summary>
    static double[] ViewQuat(double headingDeg, double downDeg)
    {
        double a = -headingDeg * Math.PI / 360.0, b = -downDeg * Math.PI / 360.0;   // half angles: about up, then about the view's own right
        double[] yaw = { Math.Cos(a), 0, 0, Math.Sin(a) }, pitch = { Math.Cos(b), Math.Sin(b), 0, 0 };
        // yaw * pitch
        return new double[] {
            yaw[0] * pitch[0] - yaw[1] * pitch[1] - yaw[2] * pitch[2] - yaw[3] * pitch[3],
            yaw[0] * pitch[1] + yaw[1] * pitch[0] + yaw[2] * pitch[3] - yaw[3] * pitch[2],
            yaw[0] * pitch[2] - yaw[1] * pitch[3] + yaw[2] * pitch[0] + yaw[3] * pitch[1],
            yaw[0] * pitch[3] + yaw[1] * pitch[2] - yaw[2] * pitch[1] + yaw[3] * pitch[0] };
    }

    /// <summary>The 256 bytes of a SmartBox the way the 2015 client lays them out.</summary>
    static byte[] SmartBox(uint cell, double[] q, double ox, double oy, double oz, int playerId, double fov)
    {
        byte[] b = new byte[GameCamera.BoxSize];
        for (int i = 0; i < b.Length; i++) b[i] = 0xCD;                       // whatever else is in there
        Array.Copy(BitConverter.GetBytes(cell), 0, b, GameCamera.CellAt, 4);
        for (int i = 0; i < 4; i++) PutFloat(b, GameCamera.QuatAt + i * 4, q[i]);
        double[] right = Rotate(q, new double[] { 1, 0, 0 }), ahead = Rotate(q, new double[] { 0, 1, 0 }), up = Rotate(q, new double[] { 0, 0, 1 });
        for (int i = 0; i < 3; i++)
        {
            PutFloat(b, GameCamera.AxesAt + i * 4, right[i]);
            PutFloat(b, GameCamera.AxesAt + 12 + i * 4, ahead[i]);
            PutFloat(b, GameCamera.AxesAt + 24 + i * 4, up[i]);
        }
        PutFloat(b, GameCamera.OriginAt, ox); PutFloat(b, GameCamera.OriginAt + 4, oy); PutFloat(b, GameCamera.OriginAt + 8, oz);
        PutFloat(b, GameCamera.FovAt, fov);
        b[GameCamera.FovOverrideAt] = 0;                                      // the field of view is the one in use
        Array.Copy(BitConverter.GetBytes(playerId), 0, b, GameCamera.PlayerAt, 4);
        return b;
    }

    static void CameraReaderTests()
    {
        section = "camera reader";
        GameCamera.MemoryReader real = GameCamera.Reader;
        try
        {
            const int Me = 0x50001234;
            const uint At = 0x0A3F2000;
            FakeMemory mem = new FakeMemory();
            GameCamera.Reader = new GameCamera.MemoryReader(mem.Read);
            GameCamera cam = new GameCamera();
            CameraPose p;

            Check("layout: the viewer's parts sit where the client's symbols put them",
                GameCamera.CellAt == 8 + 4 && GameCamera.QuatAt == 8 + 8 && GameCamera.AxesAt == 8 + 8 + 16 && GameCamera.OriginAt == 8 + 8 + 16 + 36
                && GameCamera.FovAt == 0xC0 && GameCamera.FovOverrideAt == 0xC8 && GameCamera.PlayerAt == 0xF4 && GameCamera.SmartBoxPointer == 0x0083DA58);

            // nothing there at all
            Check("no memory: no camera", !cam.TryRead(Me, out p) && cam.Why.Contains("can't be read"), cam.Why);
            mem.Point(0);
            Check("null pointer: the 3D view isn't up", !cam.TryRead(Me, out p) && cam.Why.Contains("3D view"), cam.Why);
            mem.Point(0x1234);
            Check("pointer to nowhere", !cam.TryRead(Me, out p) && cam.Why.Contains("doesn't point anywhere"), cam.Why);
            mem.Point(At);
            Check("pointer to memory that isn't there", !cam.TryRead(Me, out p) && cam.Why.Contains("where the camera should be"), cam.Why);

            // looking north, level: the identity rotation
            mem.Blocks[At] = SmartBox(0xBC9E0019, new double[] { 1, 0, 0, 0 }, 100.5, 20.25, 73.0, Me, Math.PI / 2);
            Check("reads", cam.TryRead(Me, out p) && cam.Why == "", cam.Why);
            Check("position", p.Pos.Cell == 0xBC9E0019 && Math.Abs(p.Pos.X - 100.5) < 1e-5 && Math.Abs(p.Pos.Y - 20.25) < 1e-5 && Math.Abs(p.Pos.Z - 73.0) < 1e-5);
            Check("north: into the screen is north", Math.Abs(p.Fx) < 1e-6 && Math.Abs(p.Fy - 1) < 1e-6 && Math.Abs(p.Fz) < 1e-6);
            Check("north: right is east, up is up", Math.Abs(p.Rx - 1) < 1e-6 && Math.Abs(p.Ry) < 1e-6 && Math.Abs(p.Uz - 1) < 1e-6);
            Near("field of view", p.Fov, Math.PI / 2, 1e-6);

            // looking east the way ACE writes it: w 0.7071, z -0.7071
            mem.Blocks[At] = SmartBox(0xBC9E0019, new double[] { 0.70710678, 0, 0, -0.70710678 }, 1, 2, 3, Me, 1.2);
            Check("east: reads", cam.TryRead(Me, out p));
            Check("east: into the screen is east, right is south", Math.Abs(p.Fx - 1) < 1e-6 && Math.Abs(p.Fy) < 1e-6 && Math.Abs(p.Ry + 1) < 1e-6 && Math.Abs(p.Rx) < 1e-6);

            // any heading and tilt: the three directions are the quaternion's, at right angles, right-handed, and without roll
            Random rng = new Random(77);
            bool axesOk = true, rightHanded = true, noRoll = true, looks = true;
            for (int i = 0; i < 300; i++)
            {
                double heading = rng.NextDouble() * 360, down = rng.NextDouble() * 170 - 85;
                double[] q = ViewQuat(heading, down);
                mem.Blocks[At] = SmartBox(0x7F7F0001 + (uint)rng.Next(60), q, rng.NextDouble() * 192, rng.NextDouble() * 192, rng.NextDouble() * 400 - 100, Me, 1.5708);
                if (!cam.TryRead(Me, out p)) { axesOk = false; break; }
                double h = heading * Math.PI / 180, d = down * Math.PI / 180;
                double fx = Math.Sin(h) * Math.Cos(d), fy = Math.Cos(h) * Math.Cos(d), fz = -Math.Sin(d);
                if (Math.Abs(p.Fx - fx) > 1e-5 || Math.Abs(p.Fy - fy) > 1e-5 || Math.Abs(p.Fz - fz) > 1e-5) looks = false;
                if (Math.Abs(p.Rz) > 1e-5) noRoll = false;
                double dot = p.Rx * p.Fx + p.Ry * p.Fy + p.Rz * p.Fz, dot2 = p.Ux * p.Fx + p.Uy * p.Fy + p.Uz * p.Fz;
                if (Math.Abs(dot) > 1e-5 || Math.Abs(dot2) > 1e-5) axesOk = false;
                // right x ahead = up
                double cx = p.Ry * p.Fz - p.Rz * p.Fy, cy = p.Rz * p.Fx - p.Rx * p.Fz, cz = p.Rx * p.Fy - p.Ry * p.Fx;
                if (Math.Abs(cx - p.Ux) > 1e-5 || Math.Abs(cy - p.Uy) > 1e-5 || Math.Abs(cz - p.Uz) > 1e-5) rightHanded = false;
            }
            Check("300 views: looks where the heading and tilt say", looks);
            Check("300 views: the three directions are at right angles", axesOk);
            Check("300 views: right-handed (right x ahead = up)", rightHanded);
            Check("300 views: no roll, the screen's right stays level", noRoll);

            // it has to add up before it is used
            double[] north = { 1, 0, 0, 0 };
            mem.Blocks[At] = SmartBox(0xBC9E0019, north, 1, 2, 3, Me + 1, 1.5708);
            Check("another character's id: not this client's layout", !cam.TryRead(Me, out p) && cam.Why.Contains("isn't laid out"), cam.Why);
            Check("...unless the id isn't known yet", cam.TryRead(0, out p));
            mem.Blocks[At] = SmartBox(0xBC9E0019, north, 1, 2, 3, 0, 1.5708);
            Check("no character in the world yet", !cam.TryRead(Me, out p) && cam.Why.Contains("character"), cam.Why);
            mem.Blocks[At] = SmartBox(0, north, 1, 2, 3, Me, 1.5708);
            Check("no cell", !cam.TryRead(Me, out p) && cam.Why.Contains("isn't in the world"), cam.Why);
            mem.Blocks[At] = SmartBox(0xBC9E0000, north, 1, 2, 3, Me, 1.5708);
            Check("a landblock but no cell in it", !cam.TryRead(Me, out p));
            mem.Blocks[At] = SmartBox(0xBC9E0019, new double[] { 1, 0.2, 0, 0 }, 1, 2, 3, Me, 1.5708);
            Check("quaternion that isn't a rotation", !cam.TryRead(Me, out p) && cam.Why.Contains("rotation"), cam.Why);
            byte[] bent = SmartBox(0xBC9E0019, north, 1, 2, 3, Me, 1.5708);
            PutFloat(bent, GameCamera.AxesAt + 12, 0.3);                       // the line of sight no longer the quaternion's
            mem.Blocks[At] = bent;
            Check("matrix that isn't the quaternion's", !cam.TryRead(Me, out p) && cam.Why.Contains("rotation"), cam.Why);
            bent = SmartBox(0xBC9E0019, north, 1, 2, 3, Me, 1.5708);
            PutFloat(bent, GameCamera.QuatAt, double.NaN);
            mem.Blocks[At] = bent;
            Check("not a number in the rotation", !cam.TryRead(Me, out p));
            mem.Blocks[At] = SmartBox(0xBC9E0019, north, double.NaN, 2, 3, Me, 1.5708);
            Check("not a number in the position", !cam.TryRead(Me, out p) && cam.Why.Contains("position"), cam.Why);
            mem.Blocks[At] = SmartBox(0xBC9E0019, north, 1, 2e6, 3, Me, 1.5708);
            Check("a position nowhere near the world", !cam.TryRead(Me, out p));
            byte[] junk = new byte[GameCamera.BoxSize];
            new Random(5).NextBytes(junk);
            mem.Blocks[At] = junk;
            Check("random bytes", !cam.TryRead(Me, out p));
            mem.Blocks[At] = new byte[GameCamera.BoxSize];
            Check("all zeros", !cam.TryRead(Me, out p));
            mem.Blocks[At] = SmartBox(0xBC9E0019, north, 1, 2, 3, Me, 99.0);
            Check("odd field of view: camera still good, field of view unknown", cam.TryRead(Me, out p) && p.Fov == 0);
            byte[] overridden = SmartBox(0xBC9E0019, north, 1, 2, 3, Me, 1.5708);
            overridden[GameCamera.FovOverrideAt] = 1;
            mem.Blocks[At] = overridden;
            Check("the game overriding its field of view: camera still good, field of view unknown", cam.TryRead(Me, out p) && p.Fov == 0);
            Check("the reader leaves the screen's reach to whoever knows the screen", p.TanUp == 0 && p.TanRight == 0);
            mem.Blocks[At] = SmartBox(0xBC9E0019, north, 1, 2, 3, Me, 1.5708);
            Check("good again after bad ones", cam.TryRead(Me, out p) && cam.Why == "");
            Check("two reads a time: the pointer and the box", mem.Reads > 0 && ReadsFor(cam, mem, Me) == 2);

            // a short box: the read must not half succeed
            mem.Blocks[At] = new byte[GameCamera.BoxSize - 1];
            Check("box cut short", !cam.TryRead(Me, out p));

            // the read call itself not there (no Windows): once, then never again
            GameCamera broken = new GameCamera();
            mem.Throws = true;
            int before = mem.Reads;
            Check("read call missing: no camera, no exception", !broken.TryRead(Me, out p) && broken.Why.Contains("kernel32.dll"), broken.Why);
            for (int i = 0; i < 50; i++) broken.TryRead(Me, out p);
            Check("...and it isn't asked again", mem.Reads == before + 1, (mem.Reads - before).ToString());
            mem.Throws = false;

            GameCamera.Reader = null;
            Check("no reader at all", !new GameCamera().TryRead(Me, out p));
        }
        finally { GameCamera.Reader = real; }
    }

    static int ReadsFor(GameCamera cam, FakeMemory mem, int me)
    {
        CameraPose p;
        int before = mem.Reads;
        cam.TryRead(me, out p);
        return mem.Reads - before;
    }

    // ============================================================================================
    const double Focal = 1067.0;      // px: the game's default view on a 1920 x 1080 screen

    /// <summary>A camera the way the game holds it: at pos, turned headingDeg from north, tipped downDeg down, no roll.</summary>
    static CameraPose View(AcPos pos, double headingDeg, double downDeg)
    {
        double h = headingDeg * Math.PI / 180, p = downDeg * Math.PI / 180;
        CameraPose c = new CameraPose();
        c.Pos = pos;
        c.Fx = Math.Sin(h) * Math.Cos(p); c.Fy = Math.Cos(h) * Math.Cos(p); c.Fz = -Math.Sin(p);
        c.Rx = Math.Cos(h); c.Ry = -Math.Sin(h); c.Rz = 0;
        c.Ux = Math.Sin(h) * Math.Sin(p); c.Uy = Math.Cos(h) * Math.Sin(p); c.Uz = Math.Cos(p);
        c.Fov = Math.PI / 2;
        return c;
    }

    /// <summary>Where a point lands on screen (px right of and above the middle) and how deep it is, the way the client projects.</summary>
    static void Project(CameraPose c, double gx, double gy, double gz, out double sx, out double sy, out double depth)
    {
        double x = gx - c.Pos.GlobalX, y = gy - c.Pos.GlobalY, z = gz - c.Pos.Z;
        depth = x * c.Fx + y * c.Fy + z * c.Fz;
        sx = Focal * (x * c.Rx + y * c.Ry + z * c.Rz) / depth;
        sy = Focal * (x * c.Ux + y * c.Uy + z * c.Uz) / depth;
    }

    static void Project(CameraPose c, PartPose p, out double sx, out double sy, out double depth)
    {
        Project(c, ((double)p.Lng + Geo.MapOffset) * 240.0, ((double)p.Lat + Geo.MapOffset) * 240.0, p.Alt, out sx, out sy, out depth);
    }

    /// <summary>How far a part's face point is from "straight back along the line of sight, FaceAway meters".</summary>
    static double FaceError(CameraPose c, PartPose p)
    {
        double x = ((double)p.FaceLng - p.Lng) * 240.0, y = ((double)p.FaceLat - p.Lat) * 240.0, z = (double)p.FaceAlt - p.Alt;
        // straight back along the line of sight, and FaceTurn meters against the camera's heading (see Engine.FaceTurn)
        double ex = x + c.Fx * Engine.FaceAway - c.Ry * Engine.FaceTurn, ey = y + c.Fy * Engine.FaceAway + c.Rx * Engine.FaceTurn, ez = z + c.Fz * Engine.FaceAway;
        return Math.Sqrt(ex * ex + ey * ey + ez * ez);
    }

    static bool SamePose(PartPose a, PartPose b)
    {
        return a.Lat == b.Lat && a.Lng == b.Lng && a.Alt == b.Alt;
    }

    static void CameraTests()
    {
        section = "camera";
        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        AcPos emily = new AcPos(0xBC9E0100, 9.52482, 108.187, 70.005);

        // ---- far target, the camera behind you: 2 km south of her, camera 10 m further south and 2.5 m up, looking north, 12 degrees down
        g.Me = emily.Offset(0, -2000, -10);
        g.Me.Cell = 0xBC9E0019;
        g.Cam = View(g.Me.Offset(0, -10, 4), 0, 12);
        g.HaveCamera = true;
        e.Command("Emily Yarow");
        emily = e.Target.Pos;
        int t = Run(e, 1000, 300);
        MarkerFrame f = d.Last;
        Check("drew flat", f != null && f.Visible && f.Flat);
        double sx, sy, depth, tx, ty, tdepth;
        Project(g.Cam, f.Diamond, out sx, out sy, out depth);
        double cx = ((double)f.Diamond.Lng + Geo.MapOffset) * 240.0 - g.Cam.Pos.GlobalX, cy = ((double)f.Diamond.Lat + Geo.MapOffset) * 240.0 - g.Cam.Pos.GlobalY,
               cz = f.Diamond.Alt - g.Cam.Pos.Z;
        Near("far: drawn 60 m from the camera, not from you", Math.Sqrt(cx * cx + cy * cy + cz * cz), 60, 0.02);
        Project(g.Cam, emily.GlobalX, emily.GlobalY, emily.Z + Engine.Hover, out tx, out ty, out tdepth);
        Near("far: straight above where she is on screen", sx, tx, 0.5);
        Check("far: lifted over the horizon", sy > ty + 50, (sy - ty).ToString("0"));
        Near("icon size goes by the depth into the screen", f.IconSize, depth * Engine.IconPerMeter, 1e-3);
        Near("diamond size", f.DiamondSize, depth * Engine.DiamondPerMeter, 1e-3);
        Near("text size", f.TextSize, depth * Engine.TextPerMeter, 1e-3);
        Check("label", f.Title == "Emily Yarow" && f.Text == "2.0 km", f.Title + " / " + f.Text);

        // the whole stack in one column of the screen, at one depth, bottom to top
        PartPose[] stack = { f.Diamond, f.Icon, f.TextLine, f.TitleLine };
        double worstX = 0, worstDepth = 0; bool rising = true; double lastY = double.MinValue;
        foreach (PartPose part in stack)
        {
            double px, py, pd;
            Project(g.Cam, part, out px, out py, out pd);
            worstX = Math.Max(worstX, Math.Abs(px - sx));
            worstDepth = Math.Max(worstDepth, Math.Abs(pd - depth));
            if (py <= lastY) rising = false;
            lastY = py;
        }
        Check("stack: one column on screen", worstX < 0.3, worstX.ToString("0.000"));
        Check("stack: one depth", worstDepth < 0.01, worstDepth.ToString("0.0000"));
        Check("stack: diamond, icon, distance, name going up the screen", rising);
        // the camera looks down, so "up the screen" leans away from it in the world
        Check("stack leans back in the world", f.TitleLine.Lat > f.Diamond.Lat && f.TitleLine.Alt > f.Diamond.Alt);
        // nothing overlaps on screen: pictures are 0.9 s tall, capitals 0.71 s
        double px0, py0, pd0, px1, py1, pd1, px2, py2, pd2;
        Project(g.Cam, f.Icon, out px0, out py0, out pd0);
        Project(g.Cam, f.TextLine, out px1, out py1, out pd1);
        Project(g.Cam, f.TitleLine, out px2, out py2, out pd2);
        double perMeter = Focal / depth;
        Check("icon clears the diamond on screen", py0 - 0.5 * f.IconSize * perMeter >= sy + 0.5 * f.DiamondSize * perMeter - 0.5);
        Check("distance clears the icon on screen", py1 - 0.36 * f.TextSize * perMeter > py0 + 0.5 * f.IconSize * perMeter);
        Check("name clears the distance on screen", py2 - 0.36 * f.TextSize * perMeter > py1 + 0.56 * f.TextSize * perMeter);

        // every part turned straight back along the line of sight
        double worstFace = 0;
        foreach (PartPose part in new PartPose[] { f.Diamond, f.Icon, f.TextLine, f.TitleLine, f.TextEdge, f.TitleEdge })
            worstFace = Math.Max(worstFace, FaceError(g.Cam, part));
        Check("every part faces straight back along the line of sight", worstFace < 0.02, worstFace.ToString("0.0000"));

        // the dark copies: right and down on the screen, a little deeper
        Check("dark copies on", f.Edge);
        double ex, ey, ed, em = f.TextSize * perMeter;
        Project(g.Cam, f.TextEdge, out ex, out ey, out ed);
        Near("dark copy: right on screen, in letter heights", (ex - px1) / em, Engine.ShadowRight, 0.004);
        Near("dark copy: down on screen", (py1 - ey) / em, Engine.ShadowDown, 0.004);
        Near("dark copy: behind", ed - pd1, Engine.ShadowBack * f.TextSize, 0.003);
        Check("dark copy: closer than a stroke's width on screen", Math.Sqrt((ex - px1) * (ex - px1) + (py1 - ey) * (py1 - ey)) / em < 0.085);
        Project(g.Cam, f.TitleEdge, out ex, out ey, out ed);
        Near("name's dark copy: right", (ex - px2) / em, Engine.ShadowRight, 0.004);
        Near("name's dark copy: down", (py2 - ey) / em, Engine.ShadowDown, 0.004);

        // ---- the 1.2 screenshot: the camera turned so the marker is off to the right and high. Still one column, still flat.
        g.Cam = View(g.Me.Offset(-5.4, -8.4, 3.9), -21, 13);
        t = Run(e, t + 16, 200);
        f = d.Last;
        Project(g.Cam, f.Diamond, out sx, out sy, out depth);
        Check("off to the side: it is off to the right and above the middle", sx > 300 && sy > 150, sx.ToString("0") + " " + sy.ToString("0"));
        worstX = 0; worstFace = 0;
        foreach (PartPose part in new PartPose[] { f.Diamond, f.Icon, f.TextLine, f.TitleLine })
        {
            double px, py, pd;
            Project(g.Cam, part, out px, out py, out pd);
            worstX = Math.Max(worstX, Math.Abs(px - sx));
            worstFace = Math.Max(worstFace, FaceError(g.Cam, part));
        }
        Check("off to the side: still one column on screen", worstX < 0.3, worstX.ToString("0.000"));
        Check("off to the side: still facing straight back", worstFace < 0.02, worstFace.ToString("0.0000"));
        // same compass bearing from the camera as she is (on a tilted view "straight above" in the world leans a little)
        cx = ((double)f.Diamond.Lng + Geo.MapOffset) * 240.0 - g.Cam.Pos.GlobalX; cy = ((double)f.Diamond.Lat + Geo.MapOffset) * 240.0 - g.Cam.Pos.GlobalY;
        Near("off to the side: on her compass bearing from the camera", Math.Atan2(cx, cy) * 180 / Math.PI,
            Math.Atan2(emily.GlobalX - g.Cam.Pos.GlobalX, emily.GlobalY - g.Cam.Pos.GlobalY) * 180 / Math.PI, 0.01);
        // the dark copy keeps its place by its line out here too: that is what "behind along the line of sight" is for
        double qx, qy, qd, rx2, ry2, rd2;
        Project(g.Cam, f.TextLine, out qx, out qy, out qd);
        Project(g.Cam, f.TextEdge, out rx2, out ry2, out rd2);
        double em2 = f.TextSize * Focal / qd;
        Near("off to the side: dark copy right", (rx2 - qx) / em2, Engine.ShadowRight, 0.004);
        Near("off to the side: dark copy down", (qy - ry2) / em2, Engine.ShadowDown, 0.004);
        Near("off to the side: dark copy behind", rd2 - qd, Engine.ShadowBack * f.TextSize, 0.003);
        Near("off to the side: same size on screen", f.IconSize / depth, Engine.IconPerMeter, 1e-6);

        // ---- it follows the camera on every frame, not ten times a second
        int before = d.Frames.Count, readsBefore = g.CameraReads;
        for (int ms = 0; ms < 1000; ms += 16)
        {
            g.Cam = View(g.Me.Offset(-5.4, -8.4, 3.9), -21 + ms * 0.02, 13);     // turning
            e.Tick(t + 16 + ms);
        }
        t += 16 + 1000;
        Check("a frame for every frame of the game", d.Frames.Count - before >= 60, (d.Frames.Count - before).ToString());
        Check("one camera read a frame", g.CameraReads - readsBefore >= 60 && g.CameraReads - readsBefore <= 70, (g.CameraReads - readsBefore).ToString());
        bool tracked = true;
        for (int i = before + 1; i < d.Frames.Count; i++) if (SamePose(d.Frames[i].Icon, d.Frames[i - 1].Icon) && d.Frames[i].Icon.FaceLat == d.Frames[i - 1].Icon.FaceLat) tracked = false;
        Check("each one laid out for that frame's view", tracked);

        // ---- zoom: the same size on screen whether the camera is in your head or far behind
        g.Me = emily.Offset(0, -10, 0);
        double[] backs = { 0.2, 2, 10, 25, 40 };
        double firstPx = 0; bool sameSize = true, onSpot = true;
        foreach (double back in backs)
        {
            g.Cam = View(g.Me.Offset(0, -back, 1.5 + back * 0.3), 0, 16);
            t = Run(e, t + 16, 200);
            f = d.Last;
            Project(g.Cam, f.Icon, out sx, out sy, out depth);
            double px = f.IconSize * Focal / depth;
            if (firstPx == 0) firstPx = px;
            if (Math.Abs(px - firstPx) > 0.05) sameSize = false;
            if (Math.Abs(f.Diamond.Lat - emily.NS) > 1e-5 || Math.Abs(f.Diamond.Lng - emily.EW) > 1e-5 || Math.Abs(f.Diamond.Alt - (emily.Z + 2.2)) > 1e-3) onSpot = false;
        }
        Check("zoomed in or out: the icon is the same size on screen", sameSize);
        Near("which is the size 1.2 gave a far marker", firstPx, Focal * Engine.IconPerMeter, 0.05);
        Check("near: the diamond stays on the real spot, 2.2 m over her", onSpot);
        Check("near: flat, with the distance", f.Flat && f.Text == "10 m", f.Text);
        // 30 m from you, but the camera is zoomed far out: past 60 m from the camera the marker comes in along its line of sight
        g.Me = emily.Offset(0, -30, 0);
        g.Cam = View(g.Me.Offset(0, -40, 13.5), 0, 16);
        t = Run(e, t + 16, 200);
        f = d.Last;
        cx = ((double)f.Diamond.Lng + Geo.MapOffset) * 240.0 - g.Cam.Pos.GlobalX; cy = ((double)f.Diamond.Lat + Geo.MapOffset) * 240.0 - g.Cam.Pos.GlobalY;
        cz = f.Diamond.Alt - g.Cam.Pos.Z;
        Near("camera far out: never drawn more than 60 m from the camera", Math.Sqrt(cx * cx + cy * cy + cz * cz), 60, 0.02);
        Project(g.Cam, f.Diamond, out sx, out sy, out depth);
        Project(g.Cam, emily.GlobalX, emily.GlobalY, emily.Z + Engine.Hover, out tx, out ty, out tdepth);
        Check("camera far out: still over her on screen", Math.Abs(sx - tx) < 0.5 && sy >= ty - 0.5 && sy < ty + 25, (sy - ty).ToString("0.0"));

        // right beside or behind the camera a part still gets a size
        g.Cam = View(emily.Offset(0, 5, 2.2), 0, 0);                             // she is 5 m behind the camera
        t = Run(e, t + 16, 200);
        Near("behind the camera: sized as if 1 m deep", d.Last.IconSize, Engine.MinDepth * Engine.IconPerMeter, 1e-6);
        Check("behind the camera: nothing is not a number", !float.IsNaN(d.Last.Icon.Lat) && !float.IsNaN(d.Last.TitleLine.Alt) && !float.IsNaN(d.Last.Icon.FaceAlt));

        // ---- arriving works as before: label away inside 4 m
        g.Me = emily.Offset(0, -2, 0);
        g.Cam = View(g.Me.Offset(0, -8, 4), 0, 15);
        t = Run(e, t + 16, 300);
        Check("there: label put away, icon and diamond stay, still flat", d.Last.TextSize == 0 && d.Last.IconSize > 0 && d.Last.DiamondSize > 0 && d.Last.Flat);

        // ---- without the camera everything is as 1.2 had it
        g.Me = emily.Offset(0, -2000, -10);
        g.Me.Cell = 0xBC9E0019;
        g.Cam = View(g.Me.Offset(-5.4, -8.4, 3.9), -21, 13);
        t = Run(e, t + 16, 300);
        Check("camera back: flat again", d.Last.Flat);
        FakeGame g2; FakeDrawer d2;
        Engine plain = NewEngine(out g2, out d2);                               // an engine whose game has no camera
        g2.Me = g.Me;
        g2.Chat.Clear();
        plain.Command("Emily Yarow");
        Run(plain, 1000, 300);
        MarkerFrame want = d2.Last;
        Check("no camera: not flat", want != null && !want.Flat);

        g.Chat.Clear();
        e.Command("camera off");
        Check("camera off: says so and saves it", g.Last.StartsWith("[WP] Not going by the game's camera") && !e.Settings.Camera && e.SettingsDirty, g.Last);
        readsBefore = g.CameraReads;
        before = d.Frames.Count;
        t = Run(e, t + 16, 1000);
        f = d.Last;
        Check("camera off: the camera isn't read", g.CameraReads == readsBefore);
        Check("camera off: back to ten draws a second", d.Frames.Count - before >= 9 && d.Frames.Count - before <= 12, (d.Frames.Count - before).ToString());
        Check("camera off: the frame is the one an engine without a camera makes",
            !f.Flat && SamePose(f.Diamond, want.Diamond) && SamePose(f.Icon, want.Icon) && SamePose(f.TextLine, want.TextLine) && SamePose(f.TitleLine, want.TitleLine)
            && SamePose(f.TextEdge, want.TextEdge) && SamePose(f.TitleEdge, want.TitleEdge)
            && f.IconSize == want.IconSize && f.DiamondSize == want.DiamondSize && f.TextSize == want.TextSize && f.Text == want.Text && f.Title == want.Title && f.Edge == want.Edge);
        g.Chat.Clear();
        e.Command("status");
        Check("camera off: status", g.Said("[WP] Camera: not used (/wp camera on turns it on); sizes assume it sits 10 m behind you."), string.Join(" | ", g.Chat.ToArray()));
        e.Command("camera on");
        Check("camera on: says so", g.Last.StartsWith("[WP] Going by the game's camera") && e.Settings.Camera, g.Last);
        t = Run(e, t + 16, 300);
        Check("camera on: flat again", d.Last.Flat);
        g.Chat.Clear();
        e.Command("status");
        Check("status: the camera as read", g.Said("[WP] Camera: read from the game. It is 10.3 m from you, looking 13 degrees down, field of view 90 degrees. The marker is laid out flat to the screen; it can't be kept on screen, because the screen's size or field of view isn't known."),
            string.Join(" | ", g.Chat.ToArray()));
        e.Command("camera sideways");
        Check("camera with a word that isn't on or off: a name to look up, setting untouched", e.Settings.Camera);
        e.Command("Emily Yarow");
        t = Run(e, t + 16, 300);

        // ---- a camera a long way off is still the camera that draws the screen (1.5.1; 1.3 to 1.5 went by you past 150 m)
        g.Cam = View(g.Me.Offset(0, -400, 30), 0, 5);                           // zoomed far out, or a free camera: 400 m off
        t = Run(e, t + 16, 300);
        f = d.Last;
        Check("camera 400 m away: the marker is laid out for it", f.Flat && FaceError(g.Cam, f.Icon) < 0.02 && !SamePose(f.Icon, want.Icon));
        g.Chat.Clear();
        e.Command("status");
        Check("camera 400 m away: status says so", g.Said("[WP] Camera: read from the game. It is 401.0 m from you, looking 5 degrees down"),
            string.Join(" | ", g.Chat.ToArray()));

        // ---- a camera that can't be right, or can't be read: go by you, and say why
        g.Cam = View(g.Me.Offset(0, -6000, 30), 0, 5);                          // 6 km off: not this stretch of the world
        t = Run(e, t + 16, 300);
        f = d.Last;
        Check("camera 6 km away: go by you", !f.Flat && SamePose(f.Icon, want.Icon) && f.IconSize == want.IconSize);
        g.Chat.Clear();
        e.Command("status");
        Check("camera 6 km away: status says why", g.Said("[WP] Camera: not read from the game: it is 6000 m from you. The marker goes by you instead; sizes assume it sits 10 m behind you."),
            string.Join(" | ", g.Chat.ToArray()));
        g.Cam = View(g.Me.Offset(0, -4900, 30), 0, 5);
        t = Run(e, t + 16, 300);
        Check("just under 5 km: still used", d.Last.Flat);
        g.Cam = View(g.Me.Offset(0, -10, 4), 0, 12);
        t = Run(e, t + 16, 300);
        Check("camera near again: flat", d.Last.Flat);

        g.HaveCamera = false;
        g.CamWhy = "the game hasn't set up its 3D view yet";
        t = Run(e, t + 16, 300);
        f = d.Last;
        Check("camera gone: go by you", !f.Flat && SamePose(f.Icon, want.Icon) && SamePose(f.TitleEdge, want.TitleEdge));
        g.Chat.Clear();
        e.Command("status");
        Check("camera gone: status passes the reason on", g.Said("[WP] Camera: not read from the game: the game hasn't set up its 3D view yet. The marker goes by you instead; sizes assume it sits 10 m behind you."),
            string.Join(" | ", g.Chat.ToArray()));
        before = d.Frames.Count;
        t = Run(e, t + 16, 1000);
        Check("camera gone: ten draws a second, and it keeps asking", d.Frames.Count - before >= 9 && d.Frames.Count - before <= 12, (d.Frames.Count - before).ToString());
        g.HaveCamera = true;
        t = Run(e, t + 16, 300);
        Check("camera back: picked up again", d.Last.Flat);

        g.CameraThrows = true;
        bool threw = false;
        try { t = Run(e, t + 16, 300); } catch (Exception) { threw = true; }
        Check("camera read blows up: no exception, go by you", !threw && !d.Last.Flat);
        g.Chat.Clear();
        try { e.Command("status"); } catch (Exception) { threw = true; }
        Check("camera read blows up: status still answers", !threw && g.Said("Camera: not read from the game: camera read blew up."), string.Join(" | ", g.Chat.ToArray()));
        g.CameraThrows = false;

        // ---- no waypoint: the camera is left alone
        e.Command("clear");
        readsBefore = g.CameraReads;
        before = d.Frames.Count;
        t = Run(e, t + 16, 500);
        Check("no waypoint: no camera reads, no frames", g.CameraReads == readsBefore && d.Frames.Count == before);
        g.Chat.Clear();
        e.Command("status");
        Check("no waypoint: status still tells the camera", g.Said("[WP] Camera: read from the game."), string.Join(" | ", g.Chat.ToArray()));

        // ---- clearing between two looks: the marker must not come back on the frames in between
        // (a command makes the very next frame a look; the 100 ms after it are in-between frames)
        t += 1000;
        e.Command("Emily Yarow");
        before = d.Frames.Count;
        e.Tick(t); e.Tick(t + 16); e.Tick(t + 32);
        Check("a look, then a frame for each frame", d.Frames.Count == before + 3, (d.Frames.Count - before).ToString());
        int clears = d.Clears;
        e.Clear(false);                                                     // the window's Clear button: no chat line, no look forced
        before = d.Frames.Count;
        e.Tick(t + 48); e.Tick(t + 64); e.Tick(t + 80);
        Check("cleared between looks: nothing drawn after", d.Frames.Count == before && d.Clears > clears);
        t = Run(e, t + 96, 300);
        Check("...nor on the looks that follow", d.Frames.Count == before);

        // ---- a drawer that fails on an in-between frame: dropped, tried again on the next look
        t += 1000;
        e.Command("Emily Yarow");
        e.Tick(t); e.Tick(t + 16);
        before = d.Frames.Count; clears = d.Clears;
        d.FailNext = 1;
        e.Tick(t + 32);
        Check("drawer fails between looks: cleared", d.Clears == clears + 1 && d.Frames.Count == before);
        e.Tick(t + 48); e.Tick(t + 64); e.Tick(t + 80);
        Check("...and nothing more until the next look", d.Frames.Count == before);
        e.Tick(t + 100);
        Check("...then it is back", d.Frames.Count == before + 1 && d.Last.Flat);
        t += 100;

        // ---- portal space: nothing is read or drawn
        e.PortalEnter();
        readsBefore = g.CameraReads; before = d.Frames.Count;
        t = Run(e, t + 16, 300);
        Check("in portal space: no reads, no frames", g.CameraReads == readsBefore && d.Frames.Count == before);
        e.PortalExit();
        t = Run(e, t + 16, 500);
        Check("out of portal space: back, flat", d.Frames.Count > before && d.Last.Flat);

        // ---- indoors: the camera in a dungeon cell of the same landblock
        g.Me = emily.Offset(0, -15, 0);
        g.Cam = View(emily.Offset(0, -22, 2.5), 0, 10);                         // cell id 0xBC9E0100: indoors
        t = Run(e, t + 16, 300);
        f = d.Last;
        Project(g.Cam, f.Diamond, out sx, out sy, out depth);
        Check("indoors: flat, in the middle of the view, 22 m off", f.Flat && Math.Abs(sx) < 1 && Math.Abs(depth - 21.72) < 0.05, sx.ToString("0.0") + " " + depth.ToString("0.00"));

        // ---- the camera in the next landblock over (you're at a landblock's edge)
        AcPos edge = new AcPos(0x7F7F0001, 1, 100, 20);
        g.Me = edge;
        AcPos camPos = new AcPos(0x7E7F0039, 191, 100, 23);                     // one landblock west: 2 m behind you
        g.Cam = View(camPos, 90, 10);
        e.Command("0x7F7F0001 31 100 20 Edge");
        t = Run(e, t + 16, 300);
        f = d.Last;
        Project(g.Cam, f.Diamond, out sx, out sy, out depth);
        Check("across a landblock edge: flat, straight ahead, 32 m deep", f.Flat && Math.Abs(sx) < 1 && Math.Abs(depth - 32 * Math.Cos(10 * Math.PI / 180) - (20 + 2.2 - 23) * -Math.Sin(10 * Math.PI / 180)) < 0.1,
            sx.ToString("0.0") + " " + depth.ToString("0.00"));
    }

    // ============================================================================================
    /// <summary>The same camera with the screen known: 1920 x 1080 at the game's default field of view.</summary>
    static CameraPose OnScreen(CameraPose c)
    {
        GameCamera.SetScreen(ref c, 1920, 1080);
        return c;
    }

    /// <summary>Meters from the camera to the foot of the marker.</summary>
    static double RangeFrom(CameraPose c, MarkerFrame f)
    {
        double x = ((double)f.Diamond.Lng + Geo.MapOffset) * 240.0 - c.Pos.GlobalX, y = ((double)f.Diamond.Lat + Geo.MapOffset) * 240.0 - c.Pos.GlobalY, z = f.Diamond.Alt - c.Pos.Z;
        return Math.Sqrt(x * x + y * y + z * z);
    }

    static void PinTests()
    {
        section = "keep on screen";
        // how far the screen reaches, from the field of view and the screen's shape
        CameraPose shape = new CameraPose();
        shape.Fov = Math.PI / 2;
        GameCamera.SetScreen(ref shape, 1920, 1080);
        Near("1920 x 1080: up", shape.TanUp, 0.50559, 2e-5);
        Near("1920 x 1080: right", shape.TanRight, 0.50559 * 1920 / 1080, 4e-5);
        Near("1920 x 1080: one meter at one meter is 1068 px, as the screenshots have it", 540 / shape.TanUp, 1068, 0.5);
        Check("1920 x 1080: size kept for status", shape.ViewWidth == 1920 && shape.ViewHeight == 1080);
        GameCamera.SetScreen(ref shape, 1024, 768);
        Near("4:3: the view is taller", shape.TanUp, Math.Tan(Math.PI / 2 / (4.0 / 3 - 0.1) / 2), 1e-9);
        Near("4:3: right", shape.TanRight, shape.TanUp * 4 / 3, 1e-9);
        GameCamera.SetScreen(ref shape, 3440, 1440);
        Check("21:9: the view is flatter than 16:9", shape.TanUp < 0.40 && shape.TanUp > 0.30 && shape.TanRight > 0.8, shape.TanUp + " " + shape.TanRight);
        GameCamera.SetScreen(ref shape, 0, 0);
        Check("no size: nothing known", shape.TanUp == 0 && shape.TanRight == 0 && shape.ViewWidth == 0);
        GameCamera.SetScreen(ref shape, 100, 80);
        Check("a size too small to be the game: nothing known", shape.TanUp == 0 && shape.ViewWidth == 0);
        GameCamera.SetScreen(ref shape, 1920, -5);
        Check("a negative size: nothing known", shape.TanUp == 0 && shape.ViewHeight == 0);
        shape.Fov = 0;
        GameCamera.SetScreen(ref shape, 1920, 1080);
        Check("no field of view: the size is kept, the reach isn't known", shape.TanUp == 0 && shape.TanRight == 0 && shape.ViewWidth == 1920);

        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        e.Settings.Routes = false;              // this is about keeping the marker on screen, wherever it stands
        AcPos emily = new AcPos(0xBC9E0100, 9.52482, 108.187, 70.005);
        g.Me = emily.Offset(0, -2000, -10);
        g.Me.Cell = 0xBC9E0019;
        AcPos camAt = g.Me.Offset(0, -10, 4);
        g.Cam = OnScreen(View(camAt, 0, 12));
        g.HaveCamera = true;
        e.Command("Emily Yarow");
        emily = e.Target.Pos;
        int t = Run(e, 1000, 300);
        MarkerFrame f = d.Last;
        double TX = g.Cam.TanRight, TY = g.Cam.TanUp, M = Engine.ScreenMargin;
        // Decal takes map coordinates as 32-bit numbers: a position is good to about 2 mm, which a few meters from the
        // camera is a third of a pixel. The checks on where a pinned marker sits allow for that.
        const double Q = 1.5e-3;
        // what the whole marker takes per meter of depth (the default look, 100 %)
        double roomUp = Engine.DiamondPerMeter * 0.5 + Engine.IconPerMeter * 1.05 + Engine.TextPerMeter * 2.15;
        double top = TY - roomUp - M, floor = -Engine.PinFloor * TY;
        double side = TX - Engine.TextPerMeter * (0.25 * "Emily Yarow".Length + 0.1) - M;

        // straight ahead: on screen, so it stands where it would anyway
        double sx, sy, depth;
        Project(g.Cam, f.Diamond, out sx, out sy, out depth);
        Check("ahead: not pinned, flat", f.Flat && !f.Pinned);
        Check("ahead: in the upper middle of the screen", Math.Abs(sx) < 2 && sy / Focal > 0.25 && sy / Focal < top, (sy / Focal).ToString("0.000"));
        double far = Math.Sqrt(Math.Pow(((double)f.Diamond.Lng + Geo.MapOffset) * 240 - camAt.GlobalX, 2) + Math.Pow(((double)f.Diamond.Lat + Geo.MapOffset) * 240 - camAt.GlobalY, 2)
            + Math.Pow(f.Diamond.Alt - camAt.Z, 2));
        Near("ahead: 60 m out as before", far, 60, 0.02);
        g.Chat.Clear();
        e.Command("status");
        Check("status: screen known, kept on it", g.Said("field of view 90 degrees, screen 1920 x 1080. The marker is laid out flat to the screen and kept on it."), string.Join(" | ", g.Chat.ToArray()));

        // the camera turned 70 degrees left: she is off the right side. The marker waits at the right edge.
        g.Cam = OnScreen(View(camAt, -70, 12));
        t = Run(e, t + 16, 200);
        f = d.Last;
        Project(g.Cam, f.Diamond, out sx, out sy, out depth);
        Check("off to the right: pinned", f.Pinned && f.Flat);
        Near("off to the right: at the right edge, with room for the name", sx / Focal, side, 1e-3);
        Check("off to the right: between the floor and the top", sy / Focal >= floor - 1e-6 && sy / Focal <= top + 1e-6, (sy / Focal).ToString("0.000"));
        double range = Math.Sqrt(Math.Pow(((double)f.Diamond.Lng + Geo.MapOffset) * 240 - camAt.GlobalX, 2) + Math.Pow(((double)f.Diamond.Lat + Geo.MapOffset) * 240 - camAt.GlobalY, 2)
            + Math.Pow(f.Diamond.Alt - camAt.Z, 2));
        Near("off to the right: as far out as a far marker, 60 m (it points above the horizon)", range, 60.0, 0.02);
        Near("off to the right: same size on screen", f.IconSize / depth, Engine.IconPerMeter, 5e-5);
        Check("off to the right: the label still has the real distance", f.Text == "2.0 km" && f.Title == "Emily Yarow");
        // the whole marker is on screen: name's right end, name's top
        double nx, ny, nd;
        Project(g.Cam, f.TitleLine, out nx, out ny, out nd);
        Check("off to the right: the name's top is on screen", ny / Focal + 0.36 * Engine.TextPerMeter <= TY - M + 1e-6);
        Check("off to the right: the name's end is on screen", nx / Focal + 0.25 * 11 * Engine.TextPerMeter <= TX - M + 1e-6, (nx / Focal).ToString("0.000"));
        Check("off to the right: one column, facing straight back", Math.Abs(nx - sx) < 0.3 && FaceError(g.Cam, f.TitleLine) < 0.02);

        // off the left side
        g.Cam = OnScreen(View(camAt, 70, 12));
        t = Run(e, t + 16, 200);
        Project(g.Cam, d.Last.Diamond, out sx, out sy, out depth);
        Near("off to the left: at the left edge", sx / Focal, -side, 1e-3);

        // straight behind: bottom middle
        g.Cam = OnScreen(View(camAt, 180, 12));
        t = Run(e, t + 16, 200);
        f = d.Last;
        Project(g.Cam, f.Diamond, out sx, out sy, out depth);
        Check("behind: pinned", f.Pinned);
        Near("behind: in the middle", sx / Focal, 0, 0.01);
        Near("behind: at the floor, above the chat and the bars", sy / Focal, floor, 1e-3);
        // down there the line of sight runs into the ground: the marker stops 0.7 of the way to it
        // (the camera is 4 m above your feet, looking 12 degrees down; the floor of the area is 12.8 degrees below that)
        double downAngle = 12 * Math.PI / 180 + Math.Atan(Engine.PinFloor * TY);
        range = Math.Sqrt(Math.Pow(((double)f.Diamond.Lng + Geo.MapOffset) * 240 - camAt.GlobalX, 2) + Math.Pow(((double)f.Diamond.Lat + Geo.MapOffset) * 240 - camAt.GlobalY, 2)
            + Math.Pow(f.Diamond.Alt - camAt.Z, 2));
        Near("behind: stops short of the ground", range, 0.7 * 4.0 / Math.Sin(downAngle), 0.02);
        Check("behind: above the ground you stand on", f.Diamond.Alt > g.Me.Z + 1.0 && f.Diamond.Alt < camAt.Z, (f.Diamond.Alt - g.Me.Z).ToString("0.00"));
        // behind and a little to the right: along the bottom, right of the middle
        g.Cam = OnScreen(View(camAt, -160, 12));
        t = Run(e, t + 16, 200);
        Project(g.Cam, d.Last.Diamond, out sx, out sy, out depth);
        Check("behind to the right: on the floor, right of the middle", Math.Abs(sy / Focal - floor) < 1e-3 && sx / Focal > 0.05 && sx / Focal < side - 0.05, (sx / Focal).ToString("0.000"));

        // the camera looks steeply down: she is above the top of the screen. The marker waits at the top.
        g.Cam = OnScreen(View(camAt, 0, 45));
        t = Run(e, t + 16, 200);
        f = d.Last;
        Project(g.Cam, f.Diamond, out sx, out sy, out depth);
        Check("looking down: pinned at the top, in the middle", f.Pinned && Math.Abs(sx) < 2 && Math.Abs(sy / Focal - top) < 1e-3, (sy / Focal).ToString("0.000"));
        Project(g.Cam, f.TitleLine, out nx, out ny, out nd);
        Check("looking down: the name isn't cut off", ny / Focal + 0.36 * Engine.TextPerMeter <= TY - M + 1e-6, (ny / Focal).ToString("0.000"));
        // a little less steep: the far marker's lift alone would carry the label off the top. It is held at the top instead.
        g.Cam = OnScreen(View(camAt, 0, 17));
        t = Run(e, t + 16, 200);
        f = d.Last;
        Project(g.Cam, f.Diamond, out sx, out sy, out depth);
        Check("17 degrees down: held at the top", f.Pinned && Math.Abs(sy / Focal - top) < 1e-3, (sy / Focal).ToString("0.000"));
        g.Cam = OnScreen(View(camAt, 0, 13));
        t = Run(e, t + 16, 200);
        Check("13 degrees down: fits, stands where it would anyway", !d.Last.Pinned);

        // turning all the way round: the marker slides, it never jumps and never leaves the area
        double lastX = 0, lastY = 0, worstJump = 0; bool first = true, inside = true, finite = true;
        int pins = 0, frees = 0;
        for (double yaw = 0; yaw <= 360.0001; yaw += 0.5)
        {
            g.Cam = OnScreen(View(camAt, yaw, 12));
            t += 16;
            e.Tick(t);
            f = d.Last;
            Project(g.Cam, f.Diamond, out sx, out sy, out depth);
            if (double.IsNaN(sx) || double.IsNaN(sy) || depth <= 0) { finite = false; break; }
            if (Math.Abs(sx / Focal) > side + Q || sy / Focal > top + Q || sy / Focal < floor - Q) inside = false;
            if (!first) worstJump = Math.Max(worstJump, Math.Sqrt((sx - lastX) * (sx - lastX) + (sy - lastY) * (sy - lastY)));
            first = false; lastX = sx; lastY = sy;
            if (f.Pinned) pins++; else frees++;
        }
        Check("turning round: always a place on screen", finite && inside);
        Check("turning round: slides, never jumps", worstJump < 40, worstJump.ToString("0.0") + " px in half a degree");
        Check("turning round: pinned most of the way, free when she is in view", pins > 500 && frees > 60, pins + " " + frees);

        // tipping from straight down to straight up: same
        first = true; worstJump = 0; inside = true;
        for (double down = 85; down >= -85; down -= 0.5)
        {
            g.Cam = OnScreen(View(camAt, 20, down));
            t += 16;
            e.Tick(t);
            Project(g.Cam, d.Last.Diamond, out sx, out sy, out depth);
            if (Math.Abs(sx / Focal) > side + Q || sy / Focal > top + Q || sy / Focal < floor - Q) inside = false;
            if (!first) worstJump = Math.Max(worstJump, Math.Sqrt((sx - lastX) * (sx - lastX) + (sy - lastY) * (sy - lastY)));
            first = false; lastX = sx; lastY = sy;
        }
        Check("tipping up and down: always inside, never jumps", inside && worstJump < 40, worstJump.ToString("0.0"));

        // any view, any target: every part of the marker is on screen. And when it isn't pinned it is exactly where
        // an engine that doesn't pin puts it.
        FakeGame g2; FakeDrawer d2;
        Engine free = NewEngine(out g2, out d2);
        free.Settings.Routes = false;
        free.Settings.Pin = false;
        g2.HaveCamera = true;
        Random rng = new Random(20261129);
        int bad = 0, moved = 0, pinnedCount = 0, wrongRange = 0, offLine = 0, underground = 0;
        string worstCase = "";
        int t2 = 5000;
        for (int i = 0; i < 1500; i++)
        {
            AcPos me = new AcPos(0x7F7F0019, 20 + rng.NextDouble() * 150, 20 + rng.NextDouble() * 150, rng.NextDouble() * 60);
            double away = 0.2 + rng.NextDouble() * 20, around = rng.NextDouble() * 2 * Math.PI;
            AcPos cp = me.Offset(Math.Sin(around) * away * 0.9, Math.Cos(around) * away * 0.9, 1.5 + away * 0.35);
            CameraPose c = OnScreen(View(cp, rng.NextDouble() * 360, rng.NextDouble() * 150 - 70));
            double tDist = i % 3 == 0 ? 3000 : 6 + rng.NextDouble() * 80, tDir = rng.NextDouble() * 2 * Math.PI;
            AcPos target = me.Offset(Math.Sin(tDir) * tDist, Math.Cos(tDir) * tDist, rng.NextDouble() * 40 - 20);
            g.Me = me; g.Cam = c; g2.Me = me; g2.Cam = c;
            string where = "0x7F7F0019 " + target.X.ToString("0.###", CultureInfo.InvariantCulture) + " " + target.Y.ToString("0.###", CultureInfo.InvariantCulture) + " "
                + target.Z.ToString("0.###", CultureInfo.InvariantCulture) + " Spot number " + i;
            e.Command(where); free.Command(where);
            t += 16; e.Tick(t);
            t2 += 16; free.Tick(t2);
            f = d.Last;
            MarkerFrame u = d2.Last;
            Project(c, f.Diamond, out sx, out sy, out depth);
            double letters = Math.Max(f.Title.Length, f.Text.Length);
            double sideHere = Math.Max(0, TX - Engine.TextPerMeter * (0.25 * letters + 0.1) - M);
            bool ok = depth > 0 && Math.Abs(sx / Focal) <= sideHere + Q && sy / Focal <= top + Q && sy / Focal >= floor - Q;
            Project(c, f.TitleLine, out nx, out ny, out nd);
            if (ny / Focal + 0.36 * Engine.TextPerMeter > TY - M + Q) ok = false;
            if (float.IsNaN(f.Diamond.Lat) || float.IsNaN(f.TitleEdge.Alt) || float.IsNaN(f.IconSize)) ok = false;
            if (!ok) { bad++; if (worstCase.Length == 0) worstCase = i + ": " + (sx / Focal).ToString("0.000") + " " + (sy / Focal).ToString("0.000") + " depth " + depth.ToString("0.00"); }
            if (f.Pinned)
            {
                pinnedCount++;
                double r = Math.Sqrt(Math.Pow(((double)f.Diamond.Lng + Geo.MapOffset) * 240 - cp.GlobalX, 2) + Math.Pow(((double)f.Diamond.Lat + Geo.MapOffset) * 240 - cp.GlobalY, 2)
                    + Math.Pow(f.Diamond.Alt - cp.Z, 2));
                // 60 m out, or short of the ground where it points down: the ground is level with your feet
                double slope = (f.Diamond.Alt - cp.Z) / r, want = 60;
                if (slope < -0.001) want = Math.Min(want, Engine.PinGroundClear * Math.Max(cp.Z - me.Z, 0.5) / -slope);
                want = Math.Max(Engine.PinNear, want);
                if (Math.Abs(r - want) > 0.02 + 0.01 * want) wrongRange++;
                if (r > 2.6 && f.Diamond.Alt < me.Z - 0.01) underground++;
                // on the edge of the area: at one of its four sides
                bool onEdge = Math.Abs(Math.Abs(sx / Focal) - sideHere) < Q || Math.Abs(sy / Focal - top) < Q || Math.Abs(sy / Focal - floor) < Q;
                if (!onEdge) offLine++;
            }
            else if (!SamePose(f.Diamond, u.Diamond) || !SamePose(f.TitleLine, u.TitleLine) || f.IconSize != u.IconSize) moved++;
            if (u.Pinned) moved++;
        }
        Check("1500 views: every part of the marker on screen", bad == 0, bad + " off, first " + worstCase);
        Check("1500 views: left alone when it fits", moved == 0, moved.ToString());
        Check("1500 views: a pinned marker sits on an edge of the area", offLine == 0, offLine.ToString());
        Check("1500 views: a pinned marker is 60 m out, or short of the ground", wrongRange == 0, wrongRange.ToString());
        Check("1500 views: never under the ground you stand on", underground == 0, underground.ToString());
        Check("1500 views: most are pinned (most spots aren't in view)", pinnedCount > 700 && pinnedCount < 1450, pinnedCount.ToString());

        // how far from the camera a pinned marker stands
        g.Me = emily.Offset(0, -2000, -10); g.Me.Cell = 0xBC9E0019;
        e.Command("Emily Yarow");
        g.Cam = OnScreen(View(g.Me.Offset(0, -10, 4), 90, 0));            // level view, she is off to the left
        t = Run(e, t + 16, 200);
        f = d.Last;
        Near("level view, off to the side: 60 m out", RangeFrom(g.Cam, f), 60, 0.02);
        e.Command("range 120");
        t = Run(e, t + 16, 200);
        Near("range 120: pinned markers go out to 120 m too", RangeFrom(g.Cam, d.Last), 120, 0.05);
        e.Command("range 60");
        g.Cam = OnScreen(View(g.Me.Offset(0, -0.1, 0.6), 180, 10));        // the camera at knee height, she is behind: it points into the ground at once
        t = Run(e, t + 16, 200);
        f = d.Last;
        Near("low camera, pointing down: never nearer than 2.5 m", RangeFrom(g.Cam, f), Engine.PinNear, 0.01);
        Check("low camera: the letters are small", f.Pinned && f.TextSize < 0.07 && f.TextSize > 0.04, f.TextSize.ToString());
        // indoors the walls are close: 6 m at most
        g.Me = new AcPos(0x01E50112, 30, -40, 6);
        g.Cam = OnScreen(View(g.Me.Offset(0, -3, 2), 90, 0));
        e.Command("0x01E50112 30 20 6 Down the hall");
        t = Run(e, t + 16, 200);
        f = d.Last;
        Check("indoors: pinned", f.Pinned);
        Near("indoors: 6 m from the camera at most", RangeFrom(g.Cam, f), Engine.PinIndoors, 0.01);
        g.Me = emily.Offset(0, -2000, -10); g.Me.Cell = 0xBC9E0019;
        e.Command("Emily Yarow");

        // small text close to the camera: its dark copy is still a clear 2 cm behind it (coordinates are only good to 2 mm)
        g.Cam = OnScreen(View(g.Me.Offset(0, -0.1, 0.6), 180, 10));
        t = Run(e, t + 16, 200);
        f = d.Last;
        double ld, ed2, lx, ly, ex2, ey2;
        Project(g.Cam, f.TitleLine, out lx, out ly, out ld);
        Project(g.Cam, f.TitleEdge, out ex2, out ey2, out ed2);
        Check("pinned 2.5 m out: the letters are small", f.Pinned && f.TextSize < 0.07, f.TextSize.ToString());
        Near("pinned 2.5 m out: dark copy 2 cm behind, not 2 mm", ed2 - ld, Engine.EdgeMinBack, 0.002);
        Near("pinned 2.5 m out: still right of its line by the same share of a letter", (ex2 - lx) / (f.TextSize * Focal / ld), Engine.ShadowRight, 0.03);
        Near("pinned 2.5 m out: and below it", (ly - ey2) / (f.TextSize * Focal / ld), Engine.ShadowDown, 0.03);

        // you're there (label away): the marker needs less room, so it may sit nearer the edge
        g.Me = emily.Offset(0, -2, 0);
        g.Cam = OnScreen(View(g.Me.Offset(0, -8, 4), 100, 15));
        t = Run(e, t + 16, 300);
        f = d.Last;
        Project(g.Cam, f.Diamond, out sx, out sy, out depth);
        Check("no label: pinned nearer the edge than the name would allow", f.Pinned && f.TextSize == 0 && sx / Focal < -side - 0.03 && Math.Abs(sx / Focal + (TX - Engine.IconPerMeter * 0.5 - M)) < 1e-3,
            (sx / Focal).ToString("0.000"));

        // /wp pin off: only shown when the spot itself is on screen (the 1.2 way, flat)
        g.Me = emily.Offset(0, -2000, -10); g.Me.Cell = 0xBC9E0019;
        g.Cam = OnScreen(View(camAt, -70, 12));
        t = Run(e, t + 16, 300);
        Check("pin on: pinned", d.Last.Pinned);
        g.Chat.Clear();
        e.Command("pin off");
        Check("pin off: says so, saved", g.Last == "[WP] The marker only shows when the spot itself is on screen." && !e.Settings.Pin && e.SettingsDirty, g.Last);
        t = Run(e, t + 16, 300);
        f = d.Last;
        Project(g.Cam, f.Diamond, out sx, out sy, out depth);
        Check("pin off: not pinned, 60 m out where she is, off the screen", !f.Pinned && f.Flat && sx / Focal > TX, (sx / Focal).ToString("0.000"));
        g.Chat.Clear();
        e.Command("status");
        Check("pin off: status", g.Said("The marker is laid out flat to the screen; keeping it on screen is off (/wp pin on)."), string.Join(" | ", g.Chat.ToArray()));
        e.Command("pin on");
        Check("pin on: says so", g.Last.StartsWith("[WP] The marker stays on screen") && e.Settings.Pin, g.Last);
        t = Run(e, t + 16, 300);
        Check("pin on: pinned again", d.Last.Pinned);

        // the screen not known: nothing to pin to
        g.Cam = View(camAt, -70, 12);
        t = Run(e, t + 16, 300);
        Check("screen unknown: not pinned, still flat", !d.Last.Pinned && d.Last.Flat);
        // the camera not known: not pinned either
        g.HaveCamera = false;
        t = Run(e, t + 16, 300);
        Check("no camera: not pinned, not flat", !d.Last.Pinned && !d.Last.Flat);
        g.HaveCamera = true;

        // everything three times as big: the marker is taller than the room there is. Still on screen, no nonsense numbers.
        e.Command("size 300");
        bool sane = true;
        for (double yaw = 0; yaw < 360; yaw += 7)
        {
            g.Cam = OnScreen(View(camAt, yaw, 12));
            t += 16; e.Tick(t);
            f = d.Last;
            Project(g.Cam, f.Diamond, out sx, out sy, out depth);
            if (double.IsNaN(sx) || depth <= 0 || Math.Abs(sx / Focal) > TX || Math.Abs(sy / Focal) > TY) sane = false;
        }
        Check("size 300: still somewhere on screen all the way round", sane);
        e.Command("size 100");

        // settings
        Settings st = new Settings();
        Check("pin: on unless the file says otherwise", st.Pin);
        st.FromLines(new string[] { "Pin=off" });
        Settings back = new Settings();
        back.FromLines(st.ToLines());
        Check("pin off survives a save and a load", !st.Pin && !back.Pin);
    }

    static void HeightNoteTests()
    {
        section = "height note";
        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        e.Settings.Routes = false;                                  // straight to the target: the route has tests of its own
        AcPos emily = new AcPos(0xBC9E0100, 9.52482, 108.187, 70.005);
        g.Me = emily.Offset(0, -13000, 23);
        g.Me.Cell = 0xBC9E0019;
        e.Command("Emily Yarow");
        int t = Run(e, 1000, 300);
        Check("13 km out: just the distance", d.Last.Text == "13.0 km", d.Last.Text);
        Check("13 km out: the window too", e.DistanceLine == "13.0 km north", e.DistanceLine);
        g.Me = emily.Offset(0, -250, 23);
        t = Run(e, t + 16, 400);
        Check("251 m out: still just the distance", d.Last.Text == "251 m", d.Last.Text);
        g.Me = emily.Offset(0, -150, 23);
        t = Run(e, t + 16, 400);
        Check("152 m out: the note joins", d.Last.Text == "152 m  (23 m down)", d.Last.Text);
        Check("152 m out: in the window too", e.DistanceLine == "152 m north, 23 m below you", e.DistanceLine);
        g.Me = emily.Offset(0, -150, 2);
        t = Run(e, t + 16, 400);
        Check("2 m of height is not worth a note", d.Last.Text == "150 m", d.Last.Text);
        g.Me = emily.Offset(0, -198, -20);
        t = Run(e, t + 16, 400);
        Check("199 m, 20 m under her: up", d.Last.Text == "199 m  (20 m up)", d.Last.Text);
        g.Me = emily.Offset(0, -199.5, -20);
        t = Run(e, t + 16, 400);
        Check("a hair past 200 m: gone again", d.Last.Text == "201 m" || d.Last.Text == "200 m", d.Last.Text);
        g.Me = emily.Offset(0, -198, -20);
        e.Command("yards");
        t = Run(e, t + 16, 400);
        Check("in yards", d.Last.Text == "218 yd  (22 yd up)", d.Last.Text);
    }

    // ============================================================================================
    static void DungeonTests()
    {
        section = "dungeon";
        Place deepWith = null, deepWithout = null;
        foreach (Place p in table.All)
        {
            if (p.Kind != PlaceKind.Npc || p.Group == 0) continue;
            List<Entrance> es = table.EntrancesOf(p.Group);
            if (es != null) { if (deepWith == null && es.Count == 1 && es[0].Via.Length == 0 && table.GroupName(p.Group).Length > 0) deepWith = p; }
            else if (deepWithout == null && table.GroupName(p.Group).Length > 0) deepWithout = p;
        }
        Check("test subjects found", deepWith != null && deepWithout != null);
        if (deepWith == null || deepWithout == null) return;
        Entrance way = table.EntrancesOf(deepWith.Group)[0];
        string dungeon = table.GroupName(deepWith.Group);

        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        e.Settings.Routes = false;                                  // the plain way in; routes are tested in RouteTests
        g.Me = way.Pos.Offset(-300, -400, 0);                       // 500 m from the way in, on the surface
        e.Command(deepWith.Name);
        Check("marked the dungeon NPC", e.HasTarget && e.Target.Group == deepWith.Group, g.Last);
        Check("says it's inside", g.Said("inside " + dungeon), g.Last);
        int t = Run(e, 1000, 300);
        Check("explains the way in", g.Said(deepWith.Name + " is inside " + dungeon + ". The marker shows the way in: " + way.Name + " at " + way.Pos.MapText + "."), g.Last);
        MarkerFrame f = d.Last;
        Check("marker drawn toward the way in", f != null && f.Visible);
        Check("pointer aims at the way in, not at dungeon coordinates", Math.Abs(f.PointerLat - way.Pos.NS) < 1e-4 && Math.Abs(f.PointerLng - way.Pos.EW) < 1e-4);
        Check("label names target and way in", f.Title.Contains(" via ") && f.Text == "500 m", f.Title + " / " + f.Text);
        Check("window line says way in", e.DistanceLine.StartsWith("Way in: " + way.Name + ", 500 m"), e.DistanceLine);
        int said = g.Chat.Count;
        t = Run(e, t + 16, 500);
        Check("way-in line said once", g.Chat.Count == said);

        // step through the portal: now you're in the dungeon, next to the NPC
        e.PortalEnter();
        int clears = d.Clears;
        g.Me = deepWith.Pos.Offset(12, 0, 0);
        int before = d.Frames.Count;
        t = Run(e, t + 16, 300);
        Check("nothing drawn in portal space", d.Frames.Count == before);
        e.PortalExit();
        t = Run(e, t + 16, 500);
        Check("says you're in", g.Said("You're in " + dungeon + ". The marker is on " + deepWith.Name + " now."), g.Last);
        f = d.Last;
        Near("marker now on the NPC", f.Diamond.Lat, deepWith.Pos.NS, 1e-5);
        Check("label is direct", (deepWith.Name.Length > 28 || f.Title == deepWith.Name) && !f.Title.Contains(" via ") && f.Text == "12 m", f.Title + " / " + f.Text);
        Check("new pointer after the portal", f.PointerSerial != d.Frames[before - 1].PointerSerial);

        // walk out into a different dungeon: marker hides
        Place other = null;
        foreach (Place p in table.All) if (p.Kind == PlaceKind.Npc && p.Group != 0 && p.Group != deepWith.Group && table.GroupName(p.Group).Length > 0) { other = p; break; }
        g.Me = other.Pos.Offset(1, 1, 0);
        clears = d.Clears; before = d.Frames.Count;
        t = Run(e, t + 16, 300);
        Check("other dungeon: says so", g.Said(deepWith.Name + " isn't in " + table.GroupName(other.Group) + ". The marker comes back when you leave."), g.Last);
        Check("other dungeon: marker removed, nothing drawn", d.Clears > clears && d.Frames.Count == before);
        Check("other dungeon: window line", e.DistanceLine == "Not in the dungeon you're in", e.DistanceLine);
        g.Me = way.Pos.Offset(0, -50, 0);
        t = Run(e, t + 16, 300);
        Check("back outside: marker returns on the way in", d.Frames.Count > before && d.Last.Text == "50 m", d.Last.Text);

        // a dungeon with no way in on record
        e = NewEngine(out g, out d);
        e.Settings.Routes = false;
        g.Me = new AcPos(0x7F7F0019, 100, 100, 10);
        e.SetTarget(deepWithout);
        t = Run(e, 1000, 300);
        Check("no way in: says so", g.Said("no way in on record"), g.Last);
        Check("no way in: nothing drawn", d.Frames.Count == 0);
        Check("no way in: window line", e.DistanceLine == "Inside a dungeon with no way in on record", e.DistanceLine);
        g.Me = deepWithout.Pos.Offset(5, 0, 0);
        t = Run(e, t + 16, 300);
        Check("no way in: marker comes on once you're inside", d.Frames.Count > 0 && d.Last.Text == "5 m", d.Frames.Count > 0 ? d.Last.Text : "none");

        // the dungeon itself as the target
        e = NewEngine(out g, out d);
        e.Settings.Routes = false;
        g.Me = way.Pos.Offset(0, -200, 0);
        e.Command(dungeon);
        Check("dungeon marked", e.HasTarget && e.Target.Kind == PlaceKind.Dungeon && g.Said("[WP] Marked " + dungeon + " (dungeon)."), g.Last);
        t = Run(e, 1000, 300);
        Check("dungeon target: way in", g.Said("The marker shows the way in: " + way.Name), g.Last);
        Check("dungeon target: label is its name", d.Last != null && d.Last.Title.StartsWith(dungeon.Length <= 28 ? dungeon : dungeon.Substring(0, 10)) && d.Last.Text == "200 m", d.Last == null ? "none" : d.Last.Title + " / " + d.Last.Text);
        g.Me = deepWith.Pos;
        clears = d.Clears;
        t = Run(e, t + 16, 300);
        Check("dungeon target: inside says so and hides", g.Said("[WP] You're in " + dungeon + ".") && d.Clears > clears, g.Last);
        e.Command("save");
        Check("can't save a dungeon as a spot", g.Last.Contains("no single spot"), g.Last);

        // two ways in about equally far: no flip-flopping
        PlaceTable t2 = PlaceTable.Parse(new StringReader(
            "N\tDeep Dan\tHermit\t02000110\t5\t5\t-6\nD\t0200\tThe Cave\t7\n"
          + "E\t7\tWest Door\t\t7F7F0019\t0\t100\t0\nE\t7\tEast Door\t\t7F7F0019\t180\t100\t0\n"));
        g = new FakeGame(); d = new FakeDrawer();
        e = new Engine(g, d);
        e.SetTable(t2);
        g.Me = new AcPos(0x7F7F0019, 80, 100, 0);                   // 80 m from West, 100 m from East
        e.Command("deep dan");
        t = Run(e, 1000, 200);
        Check("picked the nearer door", g.Said("way in: West Door"), g.Last);
        int lines = g.Chat.Count;
        for (int i = 0; i < 40; i++)
        {
            g.Me.X = 90 + (i % 2 == 0 ? 6 : -6);                    // wobble around the middle: 84..96, East is nearer by less than 25 m
            t = Run(e, t + 16, 120);
        }
        Check("no flip-flop around the middle", g.Chat.Count == lines, (g.Chat.Count - lines) + " extra lines");
        g.Me.X = 150;                                               // 30 m from East, 150 m from West
        t = Run(e, t + 16, 200);
        Check("switches when clearly nearer", g.Said("way in: East Door"), g.Last);
    }

    // ============================================================================================
    static void CommandTests()
    {
        section = "commands";
        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        g.Me = new AcPos(0xBB9D0019, 100, 100, 60);

        e.Command("");
        Check("help", g.Said("WaypointMarker " + Engine.Version + ", ") && g.Count("/wp") >= 5 && !g.Said("contract16") && !g.Said("2d") && g.Said("label|shadow|camera|pin|snap|npcs|autostart on|off"));

        // 1.12.1: whose it is. The words are held letter for letter: they are the notices NOTICE.md says have to stay.
        Check("the copyright line, where the source is, and the version", Engine.Copyright == "Copyright (C) 2026 asalehtx"
            && Engine.Home == "https://github.com/asalehtx/WaypointMarker" && Engine.Version == "1.19");
        Check("help starts with whose it is", g.Chat.Count == 12 && g.Chat[0] == "[WP] WaypointMarker 1.19, Copyright (C) 2026 asalehtx. Type a name and it finds it:", g.Chat[0]);
        Check("...and ends with the command that has the rest", g.Last == "[WP] /wp about: who made this, the license (GNU AGPL v3, no warranty) and where the source is.", g.Last);
        g.Chat.Clear();
        int clearsBefore = d.Clears, framesBefore = d.Frames.Count;
        e.Command("about");
        Check("/wp about: three lines, and nothing else happens", g.Chat.Count == 3 && e.Target == null && d.Clears == clearsBefore && d.Frames.Count == framesBefore, g.Chat.Count.ToString());
        Check("...the plugin, its version and the copyright line", g.Chat.Count == 3 && g.Chat[0] == "[WP] WaypointMarker 1.19. Copyright (C) 2026 asalehtx.", g.Chat.Count > 0 ? g.Chat[0] : "");
        Check("...the license by its name, that you may pass it on under it, and that there is no warranty", g.Chat.Count == 3 && g.Chat[1]
            == "[WP] Free software under the GNU Affero General Public License, version 3: you may use it, change it and share it under that license. There is no warranty.",
            g.Chat.Count > 1 ? g.Chat[1] : "");
        Check("...where the license is, what a changed version owes, and where the source is", g.Chat.Count == 3 && g.Chat[2]
            == "[WP] The license is LICENSE.txt in the zip. A changed version keeps these lines and says that it is changed (NOTICE.txt). Source: https://github.com/asalehtx/WaypointMarker",
            g.Chat.Count > 2 ? g.Chat[2] : "");
        g.Chat.Clear();
        e.Command("ABOUT");
        Check("in any case of letters", g.Chat.Count == 3 && g.Chat[0].EndsWith("Copyright (C) 2026 asalehtx."), g.Last);
        g.Chat.Clear();
        e.Command("about face");
        Check("with words after it, it is a name to look up like any other", g.Chat.Count > 0 && !g.Said("Free software") && !g.Said("Copyright"), g.Last);
        g.Chat.Clear();
        e.Command("status");
        Check("status: the copyright line comes second, with the license and the command that has the rest", g.Chat.Count > 3
            && g.Chat[0].StartsWith("[WP] WaypointMarker 1.19. ") && g.Chat[1] == "[WP] Copyright (C) 2026 asalehtx. GNU AGPL v3, no warranty: /wp about."
            && g.Count("Copyright") == 1, g.Chat.Count > 1 ? g.Chat[1] : "");
        g.Chat.Clear();

        g.Chat.Clear();
        e.Command("0xBC9E0100 9.52 108.19 70.0 Emily Yarow");
        Check("landcell form", e.Target.Pos.Cell == 0xBC9E0100 && e.Target.Name == "Emily Yarow" && e.Target.HasZ && g.Last.Contains("at 24.9N 48.5E"), g.Last);
        e.Command("Your location is: 0xA9B4001F [117.992668 162.021820 94.005005] -0.989830 0.000000 0.000000 0.142253");
        Check("pasted /loc line", e.Target.Pos.Cell == 0xA9B4001F && Math.Abs(e.Target.Pos.Z - 94.005005) < 1e-6 && e.Target.Name == "Waypoint", e.Target.Name);
        e.Command("87.4N, 70.5W 84 Donatello");
        Check("map form with height and name", e.Target.HasZ && Math.Abs(e.Target.Pos.Z - 84) < 1e-9 && e.Target.Name == "Donatello" && e.Target.Pos.Block == 0x27EC, e.Target.Pos.Cell.ToString("X8"));
        e.Command("32.7S 45.5W");
        Check("south-west", e.Target.Pos.NS < 0 && e.Target.Pos.EW < 0 && !e.Target.HasZ);

        e.Command("here Bank spot");
        Check("here", e.Target.Name == "Bank spot" && e.Target.Pos.Cell == g.Me.Cell && e.Target.Pos.X == g.Me.X);
        e.Command("here");
        Check("here default name", e.Target.Name == "Here");
        g.HavePlayer = false;
        e.Command("here");
        Check("here without a position", g.Last == "[WP] Can't read your position yet.");
        g.HavePlayer = true;

        e.Command("sel");
        Check("sel with nothing selected", g.Last == "[WP] Select something first.");
        g.HaveSelection = true; g.SelName = "Town Crier"; g.SelPos = new AcPos(0xBB9D0019, 120, 130, 61);
        e.Command("sel");
        Check("sel", e.Target.Name == "Town Crier" && e.Target.Pos.Y == 130);

        // lookups
        g.Chat.Clear();
        e.Command("find blacksmith");
        Check("find header", g.Chat[0].Contains("matches for \"blacksmith\"") && g.Chat[0].Contains("best 8 first"), g.Chat[0]);
        Check("find lists 8 clickable lines", g.Chat.Count == 9 && g.Chat[1].StartsWith("[WP] 1. <Tell:IIDString:" + Engine.LinkId + ":T") && g.Chat[1].Contains("</Tell>"), g.Chat.Count > 1 ? g.Chat[1] : "");
        Check("find doesn't change the target", e.Target.Name == "Town Crier");
        Check("results kept for the window", e.Results.Count == 8);

        // click the second result
        string line = g.Chat[2];
        int a = line.IndexOf(":T") + 1, b = line.IndexOf('>', a);
        string payload = line.Substring(a, b - a);
        e.Click(payload);
        Check("click marks that place", e.Target.Id == e.Results[1].Place.Id && e.Target.Id >= 0, payload);
        e.Click("T999999999"); e.Click("Tabc"); e.Click(""); e.Click("X1");
        Check("bad clicks ignored", e.Target.Id == e.Results[1].Place.Id);

        g.Chat.Clear();
        e.Command("go emily");
        Check("go marks the best", e.Target.Name == "Emily Yarow");
        e.Command("npc donatello");
        Check("npc is the same as go", e.Target.Name == "Donatello Linante");
        g.Chat.Clear();
        e.Command("royal guard");
        Check("bare name works, others offered", e.Target.Name == "Royal Guard" && g.Count("Other matches: ") == 1 && g.Last.Contains("more (/wp find royal guard)"), g.Last);
        e.Command("zzqq nothing here");
        Check("unknown name", g.Last.StartsWith("[WP] Nothing called \"zzqq nothing here\"."), g.Last);
        e.Command("find");
        Check("find with nothing", g.Last.StartsWith("[WP] Find what?"));
        e.Command("go");
        Check("go with nothing", g.Last.StartsWith("[WP] Mark what?"));

        // coordinates clicked in chat (the links GoArrow / UtilityBelt make)
        e.CoordClick("12.3N, 45.6E");
        Check("coordinate click", Math.Abs(e.Target.Pos.NS - 12.3) < 1e-6 && Math.Abs(e.Target.Pos.EW - 45.6) < 1e-6);
        e.Command("click off");
        e.CoordClick("1.0N, 1.0E");
        Check("coordinate click off", Math.Abs(e.Target.Pos.NS - 12.3) < 1e-6 && e.Settings.ClickCoords == false);
        e.CoordClick("not coordinates"); e.CoordClick(null);
        Check("junk coordinate click ignored", Math.Abs(e.Target.Pos.NS - 12.3) < 1e-6);

        // saved places
        e.Saved.Load(Path.Combine(tmpDir, "Test_places.txt"));
        e.Command("here Darkbeat");
        e.Command("save");
        Check("save uses the target's name", g.Last == "[WP] Saved \"Darkbeat\". /wp Darkbeat marks it again.", g.Last);
        e.Command("save My vendor");
        Check("save under another name", e.Saved.Items.Count == 2);
        e.Command("save Darkbeat");
        Check("save again updates", g.Last.StartsWith("[WP] Updated \"Darkbeat\"") && e.Saved.Items.Count == 2);
        e.Command("clear");
        e.Command("save");
        Check("save with nothing marked", g.Last.StartsWith("[WP] Nothing is marked."));
        g.Chat.Clear();
        e.Command("darkbeat");
        Check("saved place found by name", e.Target.Kind == PlaceKind.Saved && e.Target.Name == "Darkbeat", g.Last);
        e.Command("places");
        Check("places lists links", g.Last.StartsWith("[WP] Saved places: ") && g.Last.Contains(":Sdarkbeat>Darkbeat</Tell>") && g.Last.Contains("My vendor"), g.Last);
        e.Click("Smy vendor");
        Check("click a saved place", e.Target.Name == "My vendor");
        e.Command("forget my VENDOR");
        Check("forget", e.Saved.Items.Count == 1 && g.Last == "[WP] Forgot \"my VENDOR\".");
        e.Command("forget nobody");
        Check("forget unknown", g.Last == "[WP] No saved place called \"nobody\".");
        SavedPlaces disk = new SavedPlaces();
        disk.Load(Path.Combine(tmpDir, "Test_places.txt"));
        Check("saved places are on disk", disk.Items.Count == 1 && disk.Items[0].Name == "Darkbeat");

        // two game clients on one PC share the file: each sees the other's places without a relog, and neither wipes the other's
        FakeGame gB; FakeDrawer dB;
        Engine eB = NewEngine(out gB, out dB);
        eB.Saved.Load(Path.Combine(tmpDir, "Test_places.txt"));
        Check("second client reads the same file", eB.Saved.Items.Count == 1);
        e.Command("here Alpha spot");
        e.Command("save");
        eB.Command("alpha spot");
        Check("second client finds what the first just saved", eB.HasTarget && eB.Target.Kind == PlaceKind.Saved && eB.Target.Name == "Alpha spot", gB.Last);
        eB.Command("here Beta spot");
        eB.Command("save");
        e.Command("places");
        Check("first client lists the second's place", g.Last.Contains("Beta spot") && g.Last.Contains("Alpha spot") && g.Last.Contains("Darkbeat"), g.Last);
        e.Command("forget alpha spot");
        eB.Click("Salpha spot");
        Check("a forgotten place is gone for the other client too", eB.Target.Name == "Beta spot" && eB.Saved.Items.Count == 2, eB.Target.Name);
        eB.FindQuiet("spot");
        bool sawBeta = false, sawAlpha = false;
        foreach (SearchHit h in eB.Results)
        {
            if (h.Place.Kind != PlaceKind.Saved) continue;
            if (h.Place.Name == "Beta spot") sawBeta = true;
            if (h.Place.Name == "Alpha spot") sawAlpha = true;
        }
        Check("the window's search sees the current list", sawBeta && !sawAlpha, eB.Results.Count.ToString());
        disk.Load(Path.Combine(tmpDir, "Test_places.txt"));
        Check("nothing was lost on disk", disk.Items.Count == 2 && disk.Find("Darkbeat") != null && disk.Find("Beta spot") != null);
        e.Command("forget beta spot");

        // status
        g.Chat.Clear();
        e.Command("Emily Yarow");
        Run(e, 1000, 300);
        g.Chat.Clear();
        e.Command("status");
        Check("status: version and table", g.Chat[0].StartsWith("[WP] WaypointMarker " + Engine.Version + ". ") && g.Chat[0].Contains("places") && g.Chat[0].Contains("ACE-World-16PY"), g.Chat[0]);
        Check("status: waypoint with its position", g.Said("Waypoint: Emily Yarow (Augmentation Trainer), 0xBC9E0100 9.52 108.19 70"), g.Chat.Count > 1 ? g.Chat[1] : "");
        Check("status: state", g.Said("State: marker on the target."));
        Check("status: marker settings", g.Said("Marker: icon bang, diamond on, arrow on, label on, size 100%, range 60 m, reach 75 m, meters."));
        Check("status: drawer lines", g.Said("[WP] 3D objects: fake.") && g.Said("[WP] Icon files: fake."));
    }

    // ============================================================================================
    static void OptionTests()
    {
        section = "options";
        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        AcPos emily = new AcPos(0xBC9E0100, 9.52482, 108.187, 70.005);
        g.Me = emily.Offset(0, -500, 0);
        e.Command("Emily Yarow");
        int t = Run(e, 1000, 300);
        MarkerFrame f0 = d.Last;

        e.Command("icon off");
        t = Run(e, t + 16, 300);
        Check("icon off: no icon, big diamond", d.Last.IconSize == 0 && Math.Abs(d.Last.DiamondSize - 60 * 0.05) < 0.01, d.Last.DiamondSize.ToString());
        e.Command("diamond off");
        t = Run(e, t + 16, 300);
        Check("icon and diamond off: the diamond stays so there's something to see", d.Last.DiamondSize > 0);
        e.Command("icon question");
        t = Run(e, t + 16, 300);
        Check("icon question, diamond off", d.Last.IconKey == "question" && d.Last.IconSize > 0 && d.Last.DiamondSize == 0 && e.Settings.ShowIcon);
        Check("icon sits just over the spot without the diamond", d.Last.Icon.Alt < f0.Icon.Alt);
        e.Command("icon ?"); Check("? is question", e.Settings.Icon == "question");
        e.Command("icon !"); Check("! is bang", e.Settings.Icon == "bang");
        e.Command("icon contract"); Check("contract", e.Settings.Icon == "contract");
        e.Command("icon nonsense"); Check("bad icon name lists them", g.Last.StartsWith("[WP] Icons: bang") && e.Settings.Icon == "contract");
        e.Command("icon bang");
        e.Command("diamond on");

        e.Command("arrow off");
        t = Run(e, t + 16, 300);
        Check("arrow off", !d.Last.Pointer);
        e.Command("arrow on");
        t = Run(e, t + 16, 300);
        Check("arrow on", d.Last.Pointer);

        e.Command("label off");
        t = Run(e, t + 16, 300);
        Check("label off: both lines", d.Last.TextSize == 0 && d.Last.Text == "" && d.Last.Title == "");
        e.Command("label on");
        t = Run(e, t + 16, 300);
        Check("label on: both lines back", d.Last.TextSize > 0 && d.Last.Text == "500 m" && d.Last.Title == "Emily Yarow" && d.Last.Edge);
        e.Command("shadow off");
        t = Run(e, t + 16, 300);
        Check("shadow off: no dark copies", !d.Last.Edge && d.Last.TextSize > 0 && g.Last == "[WP] Dark edge on the label off." && !e.Settings.Shadow, g.Last);
        g.Chat.Clear();
        e.Command("status");
        Check("status says so", g.Said("label on, no dark edge, size"));
        e.Command("shadow on");
        t = Run(e, t + 16, 300);
        Check("shadow on", d.Last.Edge && g.Last == "[WP] Dark edge on the label on.");
        e.Command("label off");
        t = Run(e, t + 16, 300);
        Check("label off takes the dark copies with it", !d.Last.Edge);
        e.Command("label on");
        t = Run(e, t + 16, 300);
        // 1.0's "/wp text 2d" is gone (Decal can't draw 2D text): it's a name search now, and changes nothing
        g.Chat.Clear();
        e.Command("text 2d");
        Check("text 2d is no longer a setting", g.Last.StartsWith("[WP] Nothing called \"text 2d\"") && e.HasTarget && e.Target.Name == "Emily Yarow", g.Last);

        e.Command("size 200");
        t = Run(e, t + 16, 300);
        Near("size 200% doubles the icon", d.Last.IconSize, f0.IconSize * 2, 0.01);
        Near("and the text", d.Last.TextSize, f0.TextSize * 2, 0.01);
        e.Command("size 5");
        Check("size clamps low", e.Settings.SizePercent == 50 && g.Last == "[WP] Marker size 50%.");
        e.Command("size 100");

        e.Command("range 120");
        t = Run(e, t + 16, 300);
        Near("range 120: drawn 120 m out", DrawnRange(g, d.Last, d.Last.Diamond.Alt), 120, 0.1);
        e.Command("range 9999");
        Check("range clamps high", e.Settings.MaxRange == 200);
        e.Command("range 60");

        e.Command("yards");
        t = Run(e, t + 16, 300);
        Check("yards in the label", d.Last.Text == "547 yd", d.Last.Text);
        Check("yards in the window", e.DistanceLine.StartsWith("547 yd north"), e.DistanceLine);
        e.Command("meters");
        t = Run(e, t + 16, 300);
        Check("meters again", d.Last.Text == "500 m", d.Last.Text);

        Check("settings marked for saving", e.SettingsDirty);
        Check("size word alone is a name search, not a crash", NoThrow(delegate { e.Command("size"); }));
        Check("unknown toggles fall through to search", NoThrow(delegate { e.Command("arrow sideways"); }));
    }

    delegate void Act();

    static bool NoThrow(Act a)
    {
        try { a(); return true; }
        catch (Exception ex) { Console.WriteLine("   threw: " + ex.Message); return false; }
    }

    // ============================================================================================
    static void RobustnessTests()
    {
        section = "robust";
        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        AcPos emily = new AcPos(0xBC9E0100, 9.52482, 108.187, 70.005);
        g.Me = emily.Offset(0, -100, 0);
        e.Command("Emily Yarow");

        // the drawer fails twice (3D objects went stale), then works
        d.FailNext = 2;
        int clears = d.Clears;
        int t = Run(e, 1000, 500);
        Check("recovers after two failures", d.Frames.Count > 0 && d.Clears >= clears + 2 && !g.Said("Can't draw"));

        // it keeps failing: stop after 5, say so once, keep the waypoint
        d.AlwaysFail = true;
        int frames = d.Frames.Count;
        t = Run(e, t + 16, 3000);
        Check("gives up after 5 in a row, says so once", g.Count("Can't draw the marker: device lost") == 1);
        Check("waypoint kept", e.HasTarget);
        g.Chat.Clear();
        e.Command("status");
        Check("status explains", g.Said("Drawing stopped after 5 errors in a row") && g.Said("Last drawing error: device lost"));
        d.AlwaysFail = false;
        e.Command("size 100");                                      // any setting change tries again
        t = Run(e, t + 16, 300);
        Check("a setting change tries again", d.Frames.Count > frames);

        // no player position yet (login, portal): quiet
        g.HavePlayer = false;
        frames = d.Frames.Count;
        t = Run(e, t + 16, 300);
        Check("no position: nothing drawn, nothing thrown", d.Frames.Count == frames);
        g.HavePlayer = true;

        // portal space
        e.PortalEnter();
        frames = d.Frames.Count;
        t = Run(e, t + 16, 300);
        Check("portal: nothing drawn", d.Frames.Count == frames);
        e.PortalExit();
        t = Run(e, t + 16, 500);
        Check("after portal: draws again", d.Frames.Count > frames);

        // logoff clears
        clears = d.Clears;
        e.Logoff();
        Check("logoff clears", d.Clears > clears);

        // the clock wraps (Environment.TickCount goes negative after 24.9 days)
        e = NewEngine(out g, out d);
        g.Me = emily.Offset(0, -100, 0);
        e.Command("Emily Yarow");
        int near = int.MaxValue - 150;
        for (int i = 0; i < 40; i++) e.Tick(unchecked(near + i * 16));
        Check("clock wrap: keeps drawing", d.Frames.Count >= 5, d.Frames.Count.ToString());
        e = NewEngine(out g, out d);
        g.Me = emily.Offset(0, -100, 0);
        e.Command("Emily Yarow");
        for (int i = 0; i < 40; i++) e.Tick(-500000 + i * 16);
        Check("negative clock: draws", d.Frames.Count >= 5, d.Frames.Count.ToString());

        // a table swap keeps things consistent
        e.SetTable(null);
        Check("null table is an empty table", e.Table.All.Count == 0 && NoThrow(delegate { e.Command("find x"); e.Tick(99999999); }));

        // odd input never throws
        e = NewEngine(out g, out d);
        string[] odd = { null, "   ", "0x", "0xZZZZZZZZ 1 2 3", "99999999 1", "N E", "1N", "<Tell:IIDString:1:x>", "find <", "save", "forget", "icon", "text", "range x",
                         "test off", "status", "places", "sel", "clear", "yards extra words", "24.9N 48.5E 70 A name with 24.9N in it", new string('x', 500) };
        bool fine = true;
        foreach (string s in odd) if (!NoThrow(delegate { e.Command(s); e.Tick(123456); })) fine = false;
        Check("odd input never throws", fine);
    }

    // ============================================================================================
    static void TestRowTests()
    {
        section = "test row";
        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        g.Me = new AcPos(0x7F7F0019, 100, 100, 10);
        g.Heading = 90;                                             // facing east
        e.Tick(1000);
        e.Command("test");
        Check("row made", d.TestRow != null && d.TestRow.Count == 7);
        Check("legend", g.Said("Test row, 12 m in front of you. Left to right: 1 the ! icon, 2 the ? icon, 3 the game's contract icon, 4 the diamond, ")
            && g.Said("Above them: 6 text, 7 its dark edge.") && g.Said("A screenshot of it says the most."));
        if (d.TestRow != null && d.TestRow.Count == 7)
        {
            Check("order", d.TestRow[0].What == "iconfile" && d.TestRow[0].Arg == "bang" && d.TestRow[1].What == "iconfile" && d.TestRow[1].Arg == "question"
                && d.TestRow[2].What == "icongame" && d.TestRow[3].What == "iconfile" && d.TestRow[3].Arg == "diamond"
                && d.TestRow[4].What == "shape" && d.TestRow[5].What == "text" && d.TestRow[5].Arg == "Text 123"
                && d.TestRow[6].What == "textdark" && d.TestRow[6].Arg == "Text 123" && d.TestRow[6].Size == d.TestRow[5].Size);
            // facing east: the dark copy is behind (east), to the right (south) and below
            TestItem lightText = d.TestRow[5], darkText = d.TestRow[6];
            Near("dark copy of the sample: behind", (darkText.Lng - lightText.Lng) * 240, Engine.ShadowBack * lightText.Size, 0.003);
            Near("dark copy of the sample: right", (darkText.Lat - lightText.Lat) * 240, -Engine.ShadowRight * lightText.Size, 0.003);
            Near("dark copy of the sample: below", lightText.Alt - darkText.Alt, Engine.ShadowDown * lightText.Size, 1e-4);
            // facing east: all 12 m east of you; left to right runs north to south
            double worstEast = 0, widest = 0; bool leftToRight = true;
            for (int i = 0; i < 6; i++)
            {
                double east = (d.TestRow[i].Lng + Geo.MapOffset) * 240 - g.Me.GlobalX;
                worstEast = Math.Max(worstEast, Math.Abs(east - 12.0));
                widest = Math.Max(widest, Math.Abs((d.TestRow[i].Lat + Geo.MapOffset) * 240 - g.Me.GlobalY));
                if (i > 0 && i < 5 && d.TestRow[i].Lat >= d.TestRow[i - 1].Lat) leftToRight = false;
            }
            Near("12 m ahead", worstEast, 0, 0.02);
            Check("five samples left to right as you look at them", leftToRight);
            Near("spacing 1.6 m", (d.TestRow[0].Lat - d.TestRow[1].Lat) * 240, 1.6, 0.02);
            Near("chest height", d.TestRow[0].Alt, 11.6, 1e-4);
            // the whole row has to fit on screen without turning: within 20 degrees of straight ahead
            Check("fits on screen", Math.Atan2(widest, 12.0) * 180 / Math.PI < 20, widest.ToString());
            Check("the text sits above the middle of the row", d.TestRow[5].Alt > d.TestRow[0].Alt + 1.5
                && Math.Abs((d.TestRow[5].Lat + Geo.MapOffset) * 240 - g.Me.GlobalY) < 0.02);
        }
        int t = Run(e, 1016, 80000);
        Check("still there after 80 s", d.TestRow != null);
        t = Run(e, t + 16, 12000);
        Check("gone after 90 s", d.TestRow == null);
        e.Command("test");
        e.Command("test off");
        Check("test off", d.TestRow == null && g.Last == "[WP] Test row removed.");

        // facing north: row is 12 m north, left (west) to right (east)
        g.Heading = 0;
        e.Command("test");
        Near("facing north: 12 m north", (d.TestRow[3].Lat + Geo.MapOffset) * 240 - g.Me.GlobalY, 12.0, 0.02);
        Check("facing north: west to east", d.TestRow[0].Lng < d.TestRow[1].Lng && d.TestRow[3].Lng < d.TestRow[4].Lng);
        g.HavePlayer = false;
        e.Command("test");
        Check("test without a position", g.Last == "[WP] Can't read your position yet.");
    }

    // ============================================================================================
    /// <summary>
    /// A view seen in the game: zoomed all the way out, the camera about 460 m overhead
    /// looking straight down, south at the top of the screen, the quest's NPC 2.1 km south and a little east. 1.5
    /// took a camera more than 150 m away for somebody else's and laid the marker out for one 10 m behind you: from
    /// up there the whole label came out 27 px wide, the "!" 5 px tall.
    /// </summary>
    static void OverheadTests()
    {
        section = "camera overhead";
        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        e.Settings.Routes = false;
        g.Me = new AcPos(0x4A3D0019, 100, 100, 20);
        AcPos lohrn = g.Me.Offset(504, -2040, 0);
        e.Command(lohrn.Cell.ToString("X8") + " " + N(lohrn.X) + " " + N(lohrn.Y) + " " + N(lohrn.Z) + " Lohrn");
        g.Cam = OnScreen(View(g.Me.Offset(0, 0, 460), 180, 90));
        g.HaveCamera = true;
        int t = Run(e, 1000, 300);
        MarkerFrame f = d.Last;
        Check("460 m up: the marker is laid out for that camera, and pinned", f.Visible && f.Flat && f.Pinned, f.Flat + " " + f.Pinned);
        double sx, sy, depth, dx, dy, dd, ix, iy, id, nx, ny, nd;
        Project(g.Cam, f.Diamond, out dx, out dy, out dd);
        Project(g.Cam, f.Icon, out ix, out iy, out id);
        Project(g.Cam, f.TitleLine, out nx, out ny, out nd);
        Check("it stands at the top of the screen, where south is, all of it on screen", dy > 300 && ny < 540 && ny > dy && iy > dy && Math.Abs(dx) < 900,
              "diamond " + dx.ToString("0") + "," + dy.ToString("0") + " name " + nx.ToString("0") + "," + ny.ToString("0"));
        Check("a little left of the middle: the target is east of south, and east is left when you face south", dx < -20 && dx > -400, dx.ToString("0"));
        Check("one column up the screen", Math.Abs(ix - dx) < 0.5 && Math.Abs(nx - dx) < 0.5);
        Near("60 m from the camera, like any far marker", RangeFrom(g.Cam, f), 60, 0.5);
        Near("so the icon is its usual size on screen", f.IconSize, Engine.IconPerMeter * id, 0.01);
        Near("and so are the words", f.TextSize, Engine.TextPerMeter * nd, 0.01);
        Check("the words are the size they are from 10 m behind you, not a seventh of it", f.TextSize * Focal / nd > 25 && f.TextSize * Focal / nd < 30,
              (f.TextSize * Focal / nd).ToString("0.0") + " px");
        g.Chat.Clear();
        e.Command("status");
        Check("status: the camera, 458 m from your eyes and straight down", g.Said("It is 458.5 m from you, looking 90 degrees down"), string.Join(" | ", g.Chat.ToArray()));

        // straight down, the point a flat part is turned toward would sit right over it: that says "face up" and
        // nothing about which way the top of the words goes. It is nudged against the camera's heading.
        string bad = "";
        foreach (double heading in new double[] { 0, 90, 180, 225, 300 })
        {
            g.Cam = OnScreen(View(g.Me.Offset(0, 0, 460), heading, 90));
            t = Run(e, t + 16, 300);
            f = d.Last;
            double h = heading * Math.PI / 180;
            foreach (PartPose p in new PartPose[] { f.Diamond, f.Icon, f.TextLine, f.TitleLine, f.TextEdge, f.TitleEdge })
            {
                double fx = ((double)p.FaceLng - p.Lng) * 240.0, fy = ((double)p.FaceLat - p.Lat) * 240.0, fz = (double)p.FaceAlt - p.Alt;
                double along = fx * Math.Sin(h) + fy * Math.Cos(h), across = fx * Math.Cos(h) - fy * Math.Sin(h);
                if (Math.Abs(along + Engine.FaceTurn) > 0.03 || Math.Abs(across) > 0.03 || Math.Abs(fz - Engine.FaceAway) > 0.01)
                    bad += " " + heading + ":" + along.ToString("0.00") + "/" + across.ToString("0.00");
            }
            if (!f.Flat) bad += " notflat" + heading;
        }
        Check("straight down, any heading: every part is turned up, its top the way the screen's top points", bad.Length == 0, bad);
        g.Cam = OnScreen(View(g.Me.Offset(0, 0, 460), 225, 89.9));
        t = Run(e, t + 16, 300);
        f = d.Last;
        double ax = ((double)f.Icon.FaceLng - f.Icon.Lng) * 240.0, ay = ((double)f.Icon.FaceLat - f.Icon.Lat) * 240.0, a225 = 225 * Math.PI / 180;
        Check("a hair off straight down: turned the same way", Math.Abs(ax * Math.Cos(a225) - ay * Math.Sin(a225)) < 0.03 && ax * Math.Sin(a225) + ay * Math.Cos(a225) < -1.0,
              ax.ToString("0.00") + " " + ay.ToString("0.00"));
        // the nudge is next to nothing at an ordinary tilt
        double worst = 0;
        foreach (double down in new double[] { 0, 17, 45, 80 })
        {
            g.Cam = OnScreen(View(g.Me.Offset(0, 14, 4), 180, down));
            t = Run(e, t + 16, 300);
            PartPose p = d.Last.Icon;
            double fx = ((double)p.FaceLng - p.Lng) * 240.0, fy = ((double)p.FaceLat - p.Lat) * 240.0, fz = (double)p.FaceAlt - p.Alt;
            double len = Math.Sqrt(fx * fx + fy * fy + fz * fz);
            double cos = -(fx * g.Cam.Fx + fy * g.Cam.Fy + fz * g.Cam.Fz) / len;
            worst = Math.Max(worst, Math.Acos(Math.Min(1.0, cos)) * 180 / Math.PI);
        }
        Check("at an ordinary tilt the nudge turns a part by half a degree at most", worst < 0.6 && worst > 0, worst.ToString("0.00") + " degrees");

        // something right beside you, seen from up there: the marker sits over it on screen, full size
        AcPos near = g.Me.Offset(-30, 40, 0);
        e.Command(near.Cell.ToString("X8") + " " + N(near.X) + " " + N(near.Y) + " " + N(near.Z) + " Cart");
        g.Cam = OnScreen(View(g.Me.Offset(0, 0, 460), 180, 90));
        t = Run(e, t + 16, 300);
        f = d.Last;
        Project(g.Cam, near.GlobalX, near.GlobalY, near.Z, out sx, out sy, out depth);
        Project(g.Cam, f.Diamond, out dx, out dy, out dd);
        Check("a spot 50 m from you, from 460 m up: the marker is over the spot on screen", f.Flat && !f.Pinned && Math.Abs(dx - sx) < 2 && Math.Abs(dy - sy) < 2,
              "spot " + sx.ToString("0") + "," + sy.ToString("0") + " marker " + dx.ToString("0") + "," + dy.ToString("0"));
        Near("pulled in to 60 m from the camera, so it is its usual size", RangeFrom(g.Cam, f), 60, 0.5);
        Near("the icon's size goes by that", f.IconSize, Engine.IconPerMeter * dd, 0.01);
    }

    // ============================================================================================
    static void WindowTests()
    {
        section = "window";
        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        g.Me = new AcPos(0xBB9D0019, 100, 100, 60);
        int changed = 0;
        e.Changed += delegate { changed++; };

        Check("starts empty", e.TargetLine == "No waypoint" && e.DistanceLine == "");
        int chat = g.Chat.Count;
        e.FindQuiet("blacksmith");
        Check("quiet find fills the list without chat", e.Results.Count > 8 && e.Results.Count <= 30 && g.Chat.Count == chat && changed > 0);
        SearchHit h = e.Results[0];
        Check("row name", e.RowName(h).Contains("lacksmith"), e.RowName(h));
        Check("row where is coordinates or a dungeon", e.RowWhere(h).Length > 0);
        Check("row distance", e.RowDistance(h).EndsWith(" m") || e.RowDistance(h).EndsWith(" km"), e.RowDistance(h));
        e.MarkResult(0);
        Check("clicking a row marks it", e.HasTarget && e.Target.Id == h.Place.Id);
        e.MarkResult(-1); e.MarkResult(999);
        Check("bad rows ignored", e.Target.Id == h.Place.Id);
        e.FindQuiet("");
        Check("empty find empties the list", e.Results.Count == 0);

        // a setting changed in the window
        changed = 0;
        e.Settings.ShowArrow = false;
        e.Settings.SizePercent = 1000;
        e.Touch();
        Check("touch clamps, flags, notifies", e.Settings.SizePercent == 300 && e.SettingsDirty && changed == 1);

        // the two lines follow you around
        e.Command("Emily Yarow");
        Run(e, 1000, 300);
        string before = e.DistanceLine;
        g.Me = g.Me.Offset(0, 150, 0);
        Run(e, 2000, 300);
        Check("distance line updates as you move", e.DistanceLine != before && e.DistanceLine.Length > 0, e.DistanceLine);
        e.Command("clear");
        Check("cleared lines", e.TargetLine == "No waypoint" && e.DistanceLine == "");
    }
}
