// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// MapTests.cs - the map (1.16), from the bottom up: reading a data file laid out like the game's (the tree of
// records, chains of blocks, files that are damaged), the land and the buildings on it, rooms and their shapes,
// a dungeon's map and its levels, and finding and opening the files. All of it on files made here from nothing
// (MapFixture.cs): the game's own files are not on the machine these tests run on.
// The drawing and the engine's side of the map are in MapEngineTests.cs.
// Part of the test program in Tests.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using WaypointMarker;

public static partial class Tests
{
    static string mapFontPath = "res/mapfont.bin.gz";
    static string mapWith, mapWithout;          // folders with the made-up world's two files, and with the first of them only

    static DatFile DatOf(byte[] file) { return new DatFile(new MemoryStream(file), "test"); }

    delegate void Risky();

    /// <summary>Does this end in an error of that kind (and no other)?</summary>
    static bool Throws<T>(Risky what) where T : Exception
    {
        try { what(); }
        catch (T) { return true; }
        catch (Exception) { return false; }
        return false;
    }

    /// <summary>The words of an error of that kind, or what came instead: so a test can say which check turned a file away.</summary>
    static string Why<T>(Risky what) where T : Exception
    {
        try { what(); }
        catch (T ex) { return ex.Message; }
        catch (Exception ex) { return "an error of another kind (" + ex.GetType().Name + "): " + ex.Message; }
        return "no error";
    }

    static bool SameBytes(byte[] a, byte[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    static bool SameFloats(float[] a, params float[] b)
    {
        if (a == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i] - b[i]) > 1e-3f) return false;
        return true;
    }

    static string Floats(float[] a)
    {
        if (a == null) return "null";
        StringBuilder b = new StringBuilder();
        foreach (float f in a) b.Append(f.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)).Append(' ');
        return b.ToString();
    }

    /// <summary>The folders with the made-up world's files, made once for the whole run.</summary>
    static void MapFolders()
    {
        if (mapWith != null) return;
        mapWith = Path.Combine(tmpDir, "game");
        mapWithout = Path.Combine(tmpDir, "game-one-file");
        MapFixture.Write(mapWith, true);
        MapFixture.Write(mapWithout, false);
    }

    static void MapTests()
    {
        MapFolders();
        MapDatTests();
        MapDamagedDatTests();
        MapLandTests();
        MapModelTests();
        MapRoomTests();
        MapDungeonTests();
        MapSourceTests();
        MapCanvasTests();
        MapFontTests();
        MapLettersExactTests();
        MapPainterTests();
        MapPainterExactTests();
        MapEngineTests();
        MapPickTests();
        MapNearTests();
        MapAtlasTests();
    }

    // ============================================================================================
    static void MapDatTests()
    {
        section = "map: a data file";
        int[] sizes = { 0, 1, 3, 251, 252, 253, 504, 505, 1000, 5000 };
        MapFixture.DatBuilder b = new MapFixture.DatBuilder();
        b.PerNode = 4;
        List<uint> ids = new List<uint>();
        for (int i = 0; i < 300; i++)
        {
            uint id = 0x10000000u + (uint)i * 37u;
            byte[] data = new byte[sizes[i % sizes.Length]];
            for (int k = 0; k < data.Length; k++) data[k] = (byte)(i * 7 + k * 13 + (k >> 8));
            b.Put(id, data);
            ids.Add(id);
        }
        byte[] big = new byte[70000];
        for (int k = 0; k < big.Length; k++) big[k] = (byte)(k * 31 + (k >> 7));
        b.Put(0x20000000u, big);
        ids.Add(0x20000000u);
        byte[] file = b.Build();
        Check("the made-up file: a tree four levels deep or more, of many nodes", b.Depth >= 4 && b.Nodes > 60, b.Depth + " levels, " + b.Nodes + " nodes");

        DatFile d = DatOf(file);
        Check("its block size and length", d.BlockSize == 256 && d.Length == file.Length && d.Path == "test");
        bool found = true, read = true, readAt = true;
        foreach (uint id in ids)
        {
            uint offset, size;
            if (!d.TryFind(id, out offset, out size) || offset != b.Where[id] || size != b.Get(id).Length || !d.Has(id)) found = false;
            if (!SameBytes(d.Read(id), b.Get(id))) read = false;
            if (!SameBytes(d.ReadAt(b.Where[id], (uint)b.Get(id).Length), b.Get(id))) readAt = false;
        }
        Check("every record is found where it was put, with its length", found);
        Check("every record reads back byte for byte: none, one block, a block to the byte, many blocks", read);
        Check("...and from the place a walk of the tree gives for it", readAt);
        uint none1, none2;
        Check("ids the file doesn't have: below the lowest, between two, above the highest", !d.Has(0x0FFFFFFFu) && !d.Has(0x10000001u) && !d.Has(0x20000001u)
            && !d.Has(0) && !d.Has(0xFFFFFFFFu) && d.Read(0x10000001u) == null && !d.TryFind(0x10000001u, out none1, out none2) && none1 == 0 && none2 == 0);
        Check("a record that may be so long is read; one longer than it should be is not", SameBytes(d.Read(ids[9], 5000), b.Get(ids[9]))
            && Throws<DatException>(delegate { d.Read(ids[9], 4999); }) && d.Read(0x10000001u, 10) == null);

        List<uint> walked = new List<uint>();
        bool sizesRight = true;
        d.Walk(delegate(uint id, uint offset, uint size) { walked.Add(id); if (offset != b.Where[id] || size != b.Get(id).Length) sizesRight = false; });
        Check("a walk passes every record once, lowest id first", walked.Count == ids.Count && sizesRight && SameIds(walked, ids), walked.Count.ToString());

        Check("the records from one id to another, both counted", SameIds(Visited(d, ids[10], ids[20]), ids.GetRange(10, 11)));
        Check("...from just above one to just below another", SameIds(Visited(d, ids[10] + 1, ids[20] - 1), ids.GetRange(11, 9)));
        Check("...one alone", SameIds(Visited(d, ids[7], ids[7]), ids.GetRange(7, 1)) && Visited(d, ids[7] + 1, ids[8] - 1).Count == 0);
        Check("...all of them, and none: below the lowest, above the highest", SameIds(Visited(d, 0, 0xFFFFFFFFu), ids) && SameIds(Visited(d, ids[0], ids[ids.Count - 1]), ids)
            && Visited(d, 0, ids[0] - 1).Count == 0 && Visited(d, ids[ids.Count - 1] + 1, 0xFFFFFFFFu).Count == 0);
        bool every = true;
        for (int from = 0; from < ids.Count; from += 13)
            for (int to = from; to < ids.Count; to += 29)
                if (!SameIds(Visited(d, ids[from], ids[to]), ids.GetRange(from, to - from + 1))) every = false;
        Check("...any stretch, wherever its ends fall in the tree", every);
        d.Dispose();
        Check("closed: nothing more is read", Throws<ObjectDisposedException>(delegate { d.Has(ids[0]); }) && Throws<ObjectDisposedException>(delegate { d.ReadAt(b.Where[ids[1]], 1); })
            && Throws<ObjectDisposedException>(delegate { d.Walk(delegate { }); }) && Throws<ObjectDisposedException>(delegate { d.Visit(0, 1, delegate { }); }));
        d.Dispose();

        // 61 records to a node, as the game's files have it, and bigger blocks
        b.PerNode = 61;
        b.BlockSize = 1024;
        file = b.Build();
        d = DatOf(file);
        read = true;
        foreach (uint id in ids) if (!SameBytes(d.Read(id), b.Get(id))) read = false;
        Check("61 records to a node and blocks of 1024 bytes: two levels, everything reads back", b.Depth == 2 && d.BlockSize == 1024 && read && SameIds(Visited(d, 0, 0xFFFFFFFFu), ids),
            b.Depth + " levels");
        d.Dispose();

        // one node only
        MapFixture.DatBuilder few = new MapFixture.DatBuilder();
        few.Put(5, new byte[] { 1, 2, 3 });
        few.Put(9, new byte[0]);
        d = DatOf(few.Build());
        Check("a file of two records: one node", few.Depth == 1 && SameBytes(d.Read(5), new byte[] { 1, 2, 3 }) && d.Read(9) != null && d.Read(9).Length == 0 && !d.Has(7)
            && Visited(d, 0, 0xFFFFFFFFu).Count == 2);
        d.Dispose();

        // from a file on the disk, left free for the game: it can be written to by another while it is open here
        string path = Path.Combine(tmpDir, "shared.dat");
        File.WriteAllBytes(path, file);
        using (DatFile open = DatFile.Open(path))
        {
            bool shared;
            try
            {
                using (FileStream other = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) shared = other.CanWrite;
            }
            catch (IOException) { shared = false; }
            Check("opened from the disk for reading only, and so that the game can go on using the file", shared && open.Path == path && SameBytes(open.Read(ids[8]), b.Get(ids[8])));
        }
        using (FileStream held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        using (DatFile open = DatFile.Open(path))
            Check("...and opens while another has it open for writing", open.Has(ids[3]));
        Check("the file is as it was", SameBytes(File.ReadAllBytes(path), file));
        Check("a file that isn't there", Throws<FileNotFoundException>(delegate { DatFile.Open(Path.Combine(tmpDir, "no-such.dat")); }));
        // files the reader turns away before it reads a thing, each by its own check
        int at = MapFixture.DatFileLayout.HeaderAt;
        Check("a file too short to hold a header", Why<DatException>(delegate { DatOf(new byte[at + 35]); }) == "too short to be a game data file"
            && Why<DatException>(delegate { DatOf(new byte[0]); }) == "too short to be a game data file", Why<DatException>(delegate { DatOf(new byte[at + 35]); }));
        Check("...and one just long enough is read", DatOf(file).BlockSize == 1024);
        bool blockSizes = true;
        string said = "";
        int[] notSizes = { 0, 4, 60, 63, 65, 1026, 65540, 1 << 20, -4 };
        foreach (int bad in notSizes)
        {
            byte[] wrong = (byte[])file.Clone();
            BitConverter.GetBytes((uint)bad).CopyTo(wrong, at + 4);
            byte[] hold = wrong;
            said = Why<DatException>(delegate { DatOf(hold); });
            if (said != "not a game data file (block size " + (uint)bad + ")") blockSizes = false;
        }
        Check("a block size no game data file has: under 64, over 64 KB, or not a whole number of four bytes", blockSizes, said);

        // the game's files leave something behind in a node's later branches: only the first tells a leaf from a node above it
        MapFixture.DatBuilder stale = new MapFixture.DatBuilder();
        for (uint i = 0; i < 3; i++) stale.Put(0x30u + i, new byte[] { (byte)(i + 1) });
        byte[] staleFile = stale.Build();
        BitConverter.GetBytes(0xDEADBEEFu).CopyTo(staleFile, (int)stale.Root + 4 + 4);     // the second branch of the one node, which is a leaf
        d = DatOf(staleFile);
        List<uint> staleWalk = null;
        bool stillWalks = true;
        try { staleWalk = Visited(d, 0, 0xFFFFFFFFu); }
        catch (DatException) { stillWalks = false; }
        Check("a leaf with something left behind in its second branch is still a leaf", stale.Depth == 1 && d.Has(0x31u) && SameBytes(d.Read(0x32u), new byte[] { 3 })
            && stillWalks && staleWalk != null && staleWalk.Count == 3, stillWalks ? (staleWalk == null ? "none" : staleWalk.Count.ToString()) : "the walk ran off the file");
        d.Dispose();

        Check("the layout's numbers", DatFile.HeaderAt == 0x140 && DatFile.Branches == 62 && DatFile.EntrySize == 24 && DatFile.NodeSize == 1716);
    }

    static List<uint> Visited(DatFile d, uint from, uint to)
    {
        List<uint> l = new List<uint>();
        d.Visit(from, to, delegate(uint id, uint offset, uint size) { l.Add(id); });
        return l;
    }

    static bool SameIds(List<uint> a, List<uint> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
        return true;
    }

    static void Poke(byte[] file, long at, uint value) { BitConverter.GetBytes(value).CopyTo(file, at); }

    // ============================================================================================
    static void MapDamagedDatTests()
    {
        section = "map: a damaged data file";
        MapFixture.DatBuilder b = new MapFixture.DatBuilder();
        b.PerNode = 4;
        for (int i = 0; i < 40; i++)
        {
            byte[] data = new byte[1000];
            for (int k = 0; k < data.Length; k++) data[k] = (byte)(i + k);
            b.Put(100 + (uint)i, data);
        }
        byte[] good = b.Build();
        int h = MapFixture.DatFileLayout.HeaderAt;
        Check("the made-up file is sound to begin with", Visited(DatOf(good), 0, 0xFFFFFFFFu).Count == 40);

        Check("too short to have a header", Throws<DatException>(delegate { DatOf(new byte[100]); }) && Throws<DatException>(delegate { DatOf(new byte[h + 35]); })
            && Throws<ArgumentNullException>(delegate { new DatFile(null, "x"); }));
        foreach (uint size in new uint[] { 0, 3, 60, 258, 70000 })
        {
            byte[] f = (byte[])good.Clone();
            Poke(f, h + 4, size);
            Check("a block size of " + size + " is no data file's", Throws<DatException>(delegate { DatOf(f); }));
        }
        {
            byte[] f = (byte[])good.Clone();
            Poke(f, h + 32, 0);
            byte[] g = (byte[])good.Clone();
            Poke(g, h + 32, (uint)good.Length - 100);
            byte[] zeros = new byte[4096];
            Check("no tree, or one that begins past the file's end", Throws<DatException>(delegate { DatOf(f); }) && Throws<DatException>(delegate { DatOf(g); })
                && Throws<DatException>(delegate { DatOf(zeros); }));
        }
        {
            // a record of four blocks: its first block says the next is past the end; another's says there is none
            byte[] f = (byte[])good.Clone();
            Poke(f, b.Where[105], 0xFFFFFF00u);
            Poke(f, b.Where[106], 0);
            DatFile d = DatOf(f);
            Check("a chain of blocks that runs off the file, or stops short: an error, and the next record still reads", Throws<DatException>(delegate { d.Read(105); })
                && Throws<DatException>(delegate { d.Read(106); }) && SameBytes(d.Read(107), b.Get(107)));
        }
        {
            // a chain that leads back into itself: it ends anyway (with the wrong bytes), since a record is only so long
            byte[] f = (byte[])good.Clone();
            Poke(f, b.Where[105], b.Where[105]);
            byte[] got = DatOf(f).Read(105);
            Check("a chain that leads back into itself ends", got != null && got.Length == 1000 && !SameBytes(got, b.Get(105)));
        }
        {
            byte[] f = (byte[])good.Clone();
            Poke(f, b.Root + 4 + 62 * 4, 62);
            DatFile d = DatOf(f);
            Check("a node that says it holds more records than a node can", Throws<DatException>(delegate { d.Has(100); }) && Throws<DatException>(delegate { d.Walk(delegate { }); })
                && Throws<DatException>(delegate { d.Visit(0, 500, delegate { }); }));
        }
        for (int branch = 0; branch < 5; branch += 4)
        {
            // the root's first (or last) branch leads back to the root
            byte[] f = (byte[])good.Clone();
            Poke(f, b.Root + 4 + branch * 4, b.Root);
            DatFile d = DatOf(f);
            bool hung = false, answered = false;
            try { d.Has(branch == 0 ? 1u : 0xFFFFFFF0u); answered = true; }
            catch (DatException) { answered = true; }
            int seen = 0;
            Check("a tree whose " + (branch == 0 ? "first" : "last") + " branch leads back into it: a look-up ends, a walk ends in an error", answered && !hung
                && Throws<DatException>(delegate { d.Walk(delegate { seen++; }); }) && Throws<DatException>(delegate { d.Visit(0, 0xFFFFFFFFu, delegate { }); }) && seen < 50000,
                seen.ToString());
        }
        {
            // a branch that points nowhere
            byte[] f = (byte[])good.Clone();
            Poke(f, b.Root + 4, 0xFFFFFF00u);
            DatFile d = DatOf(f);
            Check("a branch that points past the file's end", Throws<DatException>(delegate { d.Has(1); }) && Throws<DatException>(delegate { d.Walk(delegate { }); }));
        }
        {
            // a file cut off in the middle
            byte[] f = new byte[good.Length / 2];
            Buffer.BlockCopy(good, 0, f, 0, f.Length);
            bool ended = true;
            try
            {
                DatFile d = DatOf(f);
                for (uint id = 100; id < 140; id++) { try { d.Read(id); } catch (DatException) { } }
                try { d.Walk(delegate { }); } catch (DatException) { }
            }
            catch (DatException) { }
            catch (Exception) { ended = false; }
            Check("half a file: errors of the file's kind, nothing else", ended);
        }
        {
            // A file whose tree is one node (blocks big enough to hold a node whole, so its numbers can be got at):
            // a record that says it is longer than any the game has, and a node that says it holds too many.
            MapFixture.DatBuilder one = new MapFixture.DatBuilder();
            one.BlockSize = 4096;
            for (uint i = 0; i < 3; i++) one.Put(200 + i, new byte[] { 1, 2, 3, (byte)i });
            byte[] file = one.Build(), longer = (byte[])file.Clone(), crowded = (byte[])file.Clone();
            int node = (int)one.Root + 4, firstEntry = node + 62 * 4 + 4;
            Check("the made-up file of one node is sound", one.Depth == 1 && SameBytes(DatOf(file).Read(201), new byte[] { 1, 2, 3, 1 }) && BitConverter.ToUInt32(file, firstEntry + 4) == 200
                && BitConverter.ToUInt32(file, firstEntry + 12) == 4, one.Depth.ToString());
            Poke(longer, firstEntry + 12, 0x10000000u);
            string said = "", saidOfMost = "";
            try { DatOf(longer).Read(200); } catch (DatException ex) { said = ex.Message; }
            try { DatOf(longer).Read(200, 1000); } catch (DatException ex) { saidOfMost = ex.Message; }
            Check("a record that says it is 256 MB long is not read: said so, and nothing that big is asked for", said == "a record is longer than any the game has"
                && saidOfMost == "record 000000C8 is 268435456 bytes long, more than such a record should be" && SameBytes(DatOf(longer).Read(201), new byte[] { 1, 2, 3, 1 }), said + " / " + saidOfMost);
            Poke(crowded, node + 62 * 4, 62);
            DatFile cd = DatOf(crowded);
            Check("a tree of one node that says it holds more records than a node can: an error of the file's kind from a look-up, a range and a walk", Throws<DatException>(delegate { cd.Has(200); })
                && Throws<DatException>(delegate { cd.Visit(0, 500, delegate { }); }) && Throws<DatException>(delegate { cd.Walk(delegate { }); }));
        }
        Check("the limits a walk keeps to", DatFile.MaxDepth == 24 && DatFile.MaxNodes == 400000 && DatFile.MaxRecord == 64 * 1024 * 1024);
    }

    // ============================================================================================
    static void MapLandTests()
    {
        section = "map: the land";
        LandData land = new LandData();
        Check("before anything is read: sea, at two meters a step of height", land.GroundAt(0, 0) == LandData.NoLand && land.GroundAt(1000, 1000) == 20 && !land.RoadAt(5, 5)
            && land.Heights[10] == 20 && land.Heights[255] == 510 && !land.HeightsRead && land.Blocks == 0 && land.BuildingX.Length == 0 && LandData.Side == 2041);
        byte[] blk = MapFixture.Landblock(0x2030FFFFu,
            delegate(int vx, int vy) { return (vx * 3 + vy) % 32; },
            delegate(int vx, int vy) { return vx == 4 ? 1 : 0; },
            delegate(int vx, int vy) { return vx * 9 + vy; });
        Check("a landblock's record is 252 bytes", blk.Length == 252);
        Check("a landblock is taken", land.PutBlock(0x2030FFFFu, blk) && land.Blocks == 1);
        bool ground = true, road = true, height = true;
        for (int vx = 0; vx < 9; vx++)
            for (int vy = 0; vy < 9; vy++)
            {
                int gx = 0x20 * 8 + vx, gy = 0x30 * 8 + vy;
                if (land.GroundAt(gx, gy) != (vx * 3 + vy) % 32) ground = false;
                if (land.RoadAt(gx, gy) != (vx == 4)) road = false;
                if (land.HeightAt(gx, gy) != 2f * (vx * 9 + vy)) height = false;
            }
        Check("each of its 81 corners lands on the world's grid: the ground", ground);
        Check("...the roads", road);
        Check("...the heights", height);
        Check("...and nothing around it is touched", land.GroundAt(0x20 * 8 - 1, 0x30 * 8) == LandData.NoLand && land.GroundAt(0x20 * 8 + 9, 0x30 * 8) == LandData.NoLand
            && land.GroundAt(0x20 * 8, 0x30 * 8 + 9) == LandData.NoLand && land.HeightAt(0x20 * 8, 0x30 * 8 - 1) == 0);
        Check("not a landblock: too short, none, off the world's edge", !land.PutBlock(0x2031FFFFu, new byte[250]) && !land.PutBlock(0x2031FFFFu, null)
            && !land.PutBlock(0xFF30FFFFu, blk) && !land.PutBlock(0x20FFFFFFu, blk) && land.Blocks == 1);
        Check("the last landblock of the world fits", land.PutBlock(0xFEFEFFFFu, blk) && land.GroundAt(2040, 2040) == (8 * 3 + 8) % 32);

        // the height of the ground between corners
        int cx = 0x20 * 8 + 2, cy = 0x30 * 8 + 3;                  // corner (2, 3): heights 2 * (vx * 9 + vy)
        double x0 = cx * 24.0, y0 = cy * 24.0;
        Near("the ground's height at a corner", land.GroundHeight(x0, y0), 2 * 21, 1e-6);
        Near("...halfway to the next corner east (18 m higher)", land.GroundHeight(x0 + 12, y0), 2 * 21 + 9, 1e-6);
        Near("...a quarter of the way north (2 m higher)", land.GroundHeight(x0, y0 + 6), 2 * 21 + 0.5, 1e-6);
        Near("...in the middle of a cell: the middle of its four corners", land.GroundHeight(x0 + 12, y0 + 12), 2 * 21 + 9 + 1, 1e-6);
        Near("...off the world to the south-west: its corner", land.GroundHeight(-500, -500), land.HeightAt(0, 0), 1e-6);
        Near("...off the world to the north-east: its other corner", land.GroundHeight(1e7, 1e7), land.HeightAt(2040, 2040), 0.05);

        // the table of heights
        float[] steep = new float[256];
        for (int i = 0; i < 256; i++) steep[i] = i * 3 + 1;
        Check("the table of heights is taken from the world's record", land.PutHeights(MapFixture.Region("Dereth", steep)) && land.HeightsRead && land.Heights[0] == 1 && land.Heights[200] == 601
            && land.HeightAt(cx, cy) == 3 * 21 + 1);
        LandData other = new LandData();
        Check("...with a name of any length before it", other.PutHeights(MapFixture.Region("Dereth!", steep)) && other.Heights[255] == 766
            && new LandData().PutHeights(MapFixture.Region("", steep)) && new LandData().PutHeights(MapFixture.Region("ab", steep)));
        float[] bad = (float[])steep.Clone();
        bad[100] = bad[99] - 1;
        float[] nan = (float[])steep.Clone();
        nan[7] = float.NaN;
        float[] flat = new float[256];
        float[] huge = (float[])steep.Clone();
        huge[255] = 20000;
        float[] low = (float[])steep.Clone();
        low[0] = -3000;
        byte[] whole = MapFixture.Region("Dereth", steep), cut = new byte[whole.Length - 300];
        Buffer.BlockCopy(whole, 0, cut, 0, cut.Length);
        LandData keep = new LandData();
        Check("a table that goes down, has a hole, is flat, or reaches too high or low is not taken", !keep.PutHeights(MapFixture.Region("Dereth", bad))
            && !keep.PutHeights(MapFixture.Region("Dereth", nan)) && !keep.PutHeights(MapFixture.Region("Dereth", flat)) && !keep.PutHeights(MapFixture.Region("Dereth", huge))
            && !keep.PutHeights(MapFixture.Region("Dereth", low)));
        Check("...nor a record cut short, or none; the heights stay as they were", !keep.PutHeights(cut) && !keep.PutHeights(null) && !keep.PutHeights(new byte[5])
            && !keep.HeightsRead && keep.Heights[200] == 400);
        float[] level = new float[256];
        for (int i = 0; i < 256; i++) level[i] = i < 200 ? i : 199;          // a table may stay level; it climbs 199 m in all
        Check("a table that stays level in places is one", new LandData().PutHeights(MapFixture.Region("Dereth", level)));

        // what stands on a landblock
        List<float> bx = new List<float>(), by = new List<float>(), turn = new List<float>();
        List<uint> models = new List<uint>();
        byte[] info = MapFixture.LandblockInfo(0x4030FFFEu, 3, 1, 50, 60, 10, 0, 120, 100, 10, 90);
        Check("a landblock's buildings: where each stands in the world, its turn, and its model", land.PutInfo(0x4030FFFEu, info, bx, by, turn, models) && bx.Count == 2
            && models.Count == 2 && models[0] == 0x01000A00u && models[1] == 0x01000A04u
            && SameFloats(bx.ToArray(), 0x40 * 192 + 50, 0x40 * 192 + 120) && SameFloats(by.ToArray(), 0x30 * 192 + 60, 0x30 * 192 + 100)
            && SameFloats(turn.ToArray(), 0, (float)(Math.PI / 2)) && land.Rooms[0x4030] == 3, Floats(bx.ToArray()) + "/ " + Floats(by.ToArray()) + "/ " + Floats(turn.ToArray()));
        for (int things = 0; things <= 5; things += 5)
        {
            bx.Clear(); by.Clear(); turn.Clear(); models.Clear();
            Check("...with " + things + " things standing there before them in the record", land.PutInfo(0x1020FFFEu, MapFixture.LandblockInfoOf(0x1020FFFEu, 0, things,
                new uint[] { 0x01001234u, 0x0100ABCDu }, 7, 8, 9, 180, 1, 2, 3, -90), bx, by, turn, models) && models.Count == 2 && models[0] == 0x01001234u && models[1] == 0x0100ABCDu
                && SameFloats(bx.ToArray(), 0x10 * 192 + 7, 0x10 * 192 + 1) && SameFloats(by.ToArray(), 0x20 * 192 + 8, 0x20 * 192 + 2)
                && Math.Abs(Math.Abs(turn[0]) - Math.PI) < 1e-4 && Math.Abs(turn[1] + Math.PI / 2) < 1e-4, Floats(turn.ToArray()));
        }
        bx.Clear(); by.Clear(); turn.Clear(); models.Clear();
        Check("no buildings", land.PutInfo(0x1021FFFEu, MapFixture.LandblockInfo(0x1021FFFEu, 7, 2), bx, by, turn, models) && bx.Count == 0 && models.Count == 0 && land.Rooms[0x1021] == 7);
        byte[] many = (byte[])info.Clone();
        Poke(many, 8, 200000);
        byte[] shortInfo = new byte[info.Length - 20];
        Buffer.BlockCopy(info, 0, shortInfo, 0, shortInfo.Length);
        Check("not such a record: a few bytes, a count beyond belief, cut short, off the world, none", !land.PutInfo(0x4031FFFEu, new byte[5], bx, by, turn, models)
            && !land.PutInfo(0x4031FFFEu, many, bx, by, turn, models) && !land.PutInfo(0x4031FFFEu, shortInfo, bx, by, turn, models) && !land.PutInfo(0xFF31FFFEu, info, bx, by, turn, models)
            && !land.PutInfo(0x4031FFFEu, null, bx, by, turn, models));
        Check("...each building's model with it, even for one that was in a record cut short", models.Count == bx.Count && bx.Count == by.Count && by.Count == turn.Count, models.Count + " " + bx.Count);

        // the whole land from the two files
        section = "map: the land from the files";
        DatFile cell = DatOf(MapFixture.CellFile(4)), portal = DatOf(MapFixture.PortalFile(4));
        List<int> steps = new List<int>();
        LandData all = LandData.Load(cell, portal, delegate(int done) { steps.Add(done); });
        int w = 0x20 * 8, s0 = 0x30 * 8;
        Check("every landblock of the file, and nothing else", all.Blocks == 12 && all.GroundAt(w + 4, s0 + 4) == 1 && all.GroundAt(w + 4, s0 + 12) == 15 && all.GroundAt(w + 12, s0 + 4) == 10
            && all.GroundAt(0x30 * 8 + 4, s0 + 4) == 16 && all.GroundAt(0x40 * 8 + 4, s0 + 4) == 1 && all.GroundAt(0x50 * 8, s0) == LandData.NoLand && all.GroundAt(4, 4) == LandData.NoLand,
            all.Blocks.ToString());
        Check("the road through Westham: on its middle line, not beside it", all.RoadAt(w + 4, s0 + 3) && all.RoadAt(w + 4, s0) && !all.RoadAt(w + 5, s0 + 3) && !all.RoadAt(w + 3, s0 + 3)
            && !all.RoadAt(w + 4, s0 - 1));
        Check("the heights: the slope at Westham, the bay at zero, Eastwick level", all.HeightAt(w + 2, s0 + 4) == 2f * (20 + 10 * 3) && all.HeightAt(w + 3, s0 + 4) == 2f * (20 + 11 * 3)
            && all.HeightAt(0x30 * 8 + 4, s0 + 4) == 0 && all.HeightAt(0x40 * 8 + 4, s0 + 4) == 10 && all.HeightsRead);
        Check("the buildings of Eastwick, and how many rooms it has", all.BuildingX.Length == 2 && SameFloats(all.BuildingX, 0x40 * 192 + 50, 0x40 * 192 + 120)
            && SameFloats(all.BuildingY, 0x30 * 192 + 60, 0x30 * 192 + 100) && SameFloats(all.BuildingTurn, 0, (float)(Math.PI / 2)) && all.Rooms[0x4030] == 3 && all.Rooms[0x0007] == 0);
        Check("...and their shapes, out of their models in the portal file: the house's L, the wall's long box", all.BuildingModel.Length == 2 && all.BuildingModel[0] == 0x01000A00u
            && all.BuildingModel[1] == 0x01000A04u && all.BuildingShape.Length == 2 && SameFloats(all.BuildingShape[0].Outline, MapFixture.HouseOutline)
            && SameFloats(all.BuildingShape[1].Outline, -10, -0.5f, 10, -0.5f, 10, 0.5f, -10, 0.5f) && all.Models == 2 && all.ModelsWhole == 2 && all.ModelsShaped == 2
            && all.BuildingsShaped == 2 && all.ModelWhy == "", all.Models + " " + all.ModelsWhole + " " + all.ModelWhy + " " + (all.BuildingShape.Length > 0 ? Floats(all.BuildingShape[0].Outline) : ""));
        bool rising = steps.Count > 3 && steps[0] == 30 && steps[steps.Count - 1] == 100;
        for (int i = 1; i < steps.Count; i++) if (steps[i] < steps[i - 1]) rising = false;
        Check("how far the reading has come is told on the way, up to all of it", rising, steps.Count + " steps");
        LandData alone = LandData.Load(cell, null, null);
        Check("without the second file: the land all the same, heights at two meters a step", alone.Blocks == 12 && !alone.HeightsRead && alone.BuildingX.Length == 2
            && alone.HeightAt(w + 2, s0 + 4) == 2f * (20 + 10 * 3));
        Check("...and the buildings the stand-in squares, no models looked for", alone.BuildingShape.Length == 2 && alone.BuildingShape[0] == ModelShape.Square
            && alone.BuildingShape[1] == ModelShape.Square && alone.Models == 0 && alone.BuildingsShaped == 0 && alone.ModelWhy == "");
        cell.Dispose();
        portal.Dispose();

        {
            // A cell file with a damaged record: one landblock's land can't be read (its chain of blocks runs
            // off the file), another's list of buildings can't. The rest of the land still loads.
            MapFixture.DatBuilder b = new MapFixture.DatBuilder();
            b.BlockSize = 64;
            MapFixture.CornerValue grass = delegate { return 1; }, noRoad = delegate { return 0; }, evenGround = delegate { return 7; };
            b.Put(0x2030FFFFu, MapFixture.Landblock(0x2030FFFFu, grass, noRoad, evenGround));
            b.Put(0x2130FFFFu, MapFixture.Landblock(0x2130FFFFu, grass, noRoad, evenGround));
            b.Put(0x2230FFFFu, MapFixture.Landblock(0x2230FFFFu, grass, noRoad, evenGround));
            b.Put(0x2130FFFEu, MapFixture.LandblockInfo(0x2130FFFEu, 0, 0, 10, 20, 0, 0));
            b.Put(0x2230FFFEu, MapFixture.LandblockInfo(0x2230FFFEu, 0, 0, 30, 40, 0, 0));
            byte[] good = b.Build(), torn = (byte[])good.Clone();
            LandData sound = LandData.Load(DatOf(good), null, null);
            Poke(torn, b.Where[0x2030FFFFu], 0xFFFFFF00u);
            Poke(torn, b.Where[0x2230FFFEu], 0xFFFFFF00u);
            LandData hurt = LandData.Load(DatOf(torn), null, null);
            Check("the made-up file is sound to begin with: three landblocks, two buildings", sound.Blocks == 3 && sound.BuildingX.Length == 2 && sound.Damaged == 0
                && sound.GroundAt(0x20 * 8 + 4, 0x30 * 8 + 4) == 1);
            Check("a landblock whose record can't be read stays sea, one whose buildings can't be read has none; the rest loads, and the damage is counted", hurt.Blocks == 2
                && hurt.Damaged == 2 && hurt.GroundAt(0x20 * 8 + 4, 0x30 * 8 + 4) == LandData.NoLand && hurt.GroundAt(0x21 * 8 + 4, 0x30 * 8 + 4) == 1
                && hurt.GroundAt(0x22 * 8 + 4, 0x30 * 8 + 4) == 1 && hurt.BuildingX.Length == 1 && hurt.BuildingX[0] == 0x21 * 192f + 10, hurt.Blocks + " " + hurt.Damaged + " " + hurt.BuildingX.Length);
        }
    }

    // ============================================================================================
    /// <summary>1.18: the buildings' models, read for their outlines seen from above.</summary>
    static void MapModelTests()
    {
        section = "map: the buildings' models";
        // counts as the game packs them
        uint[] packedWant = { 0, 0x7F, 0x80, 0x3FFF, 0x4000, 0x123456, 0x3FFFFFFF };
        bool packed = true;
        string packedSaw = "";
        foreach (uint v in packedWant)
        {
            byte[] raw = new ByteWriter().Packed(v).U8(0xEE).Done();
            DatCursor pc = new DatCursor(raw, 0);
            uint back = pc.Packed();
            if (back != v || pc.At != raw.Length - 1) { packed = false; packedSaw += v.ToString("X") + "->" + back.ToString("X") + " "; }
        }
        DatCursor two = new DatCursor(new byte[] { 0x81, 0x02 }, 0), four = new DatCursor(new byte[] { 0xC1, 0x02, 0x04, 0x03 }, 0);
        Check("a count packed as the game packs it: one byte, two, or four, and no further", packed && two.Packed() == 0x0102 && two.At == 2 && four.Packed() == 0x01020304 && four.At == 4, packedSaw);
        bool shortPacked = false;
        try { new DatCursor(new byte[] { 0xC1, 0x02, 0x04 }, 0).Packed(); }
        catch (DatException) { shortPacked = true; }
        Check("...one cut short is no count", shortPacked);

        // the hull, as Mattekar's map makes it (the expected corners worked out by a port of its BuildingFootprints.cs)
        List<float> ring = new List<float>();
        for (int i = 0; i < 40; i++)
        {
            double a = 2 * Math.PI * i / 40;
            ring.Add((float)(Math.Round(160 * Math.Cos(a), MidpointRounding.AwayFromZero) / 16));
            ring.Add((float)(Math.Round(160 * Math.Sin(a), MidpointRounding.AwayFromZero) / 16));
        }
        int[] ringWant = { -160, 0, -158, -25, -152, -49, -143, -73, -113, -113, -73, -143, -49, -152, -25, -158, 0, -160, 25, -158, 49, -152, 73, -143, 113, -113, 143, -73,
                           152, -49, 158, -25, 160, 0, 158, 25, 152, 49, 143, 73, 113, 113, 73, 143, 49, 152, 25, 158, 0, 160, -25, 158, -49, 152, -73, 143, -113, 113, -143, 73, -152, 49, -158, 25 };
        float[] ringHull = ModelReader.Hull(ring);
        bool ringSame = ringHull != null && ringHull.Length == ringWant.Length;
        for (int i = 0; ringSame && i < ringWant.Length; i++) if (ringHull[i] != ringWant[i] / 16f) ringSame = false;
        Check("a ring of 40 corners: cut down to 32, the corners whose triangles are the smallest left out first (the first of equals first)", ringSame, Floats(ringHull));
        List<float> bowl = new List<float>();
        for (int i = -16; i <= 16; i++) { bowl.Add(i / 16f); bowl.Add(i * i / 16f); }
        float[] bowlHull = ModelReader.Hull(bowl);
        bool bowlLeft = bowlHull != null && bowlHull.Length == 64 && bowlHull[0] == -1 && bowlHull[1] == 16 && bowlHull[2] == -14 / 16f && bowlHull[3] == 196 / 16f;
        for (int i = 0; bowlLeft && i < 64; i += 2) if (bowlHull[i] == -15 / 16f || (i > 0 && bowlHull[i] == bowlHull[i - 2])) bowlLeft = false;
        Check("...of 33 corners whose triangles are all as small, the first of them left out", bowlLeft, Floats(bowlHull));
        float[] box = ModelReader.Hull(new List<float>(new float[] { 4, 3, 0, 0, 4, 0, 0, 3, 2, 1, 2, 1, 4, 0, 0.03125f, 0, 1 / 32f, 3, 1, 0 }));
        Check("a box: counter-clockwise from its lowest x (then its lowest y), no corner within it, none twice, none on a side", SameFloats(box, 0, 0, 4, 0, 4, 3, 0, 3), Floats(box));
        float[] grid = ModelReader.Hull(new List<float>(new float[] { 0.03125f, 0.0937f, 1, 0, 0, 1 }));
        Check("...its corners on the grid of a sixteenth of a meter first, halves away from zero", SameFloats(grid, 0, 1, 0.0625f, 0.0625f, 1, 0) && grid[2] == 0.0625f && grid[3] == 0.0625f, Floats(grid));
        Check("no hull: corners on a line, two corners, one, none", ModelReader.Hull(new List<float>(new float[] { 0, 0, 1, 1, 2, 2, 3, 3 })) == null
            && ModelReader.Hull(new List<float>(new float[] { 0, 0, 1, 1 })) == null && ModelReader.Hull(new List<float>(new float[] { 5, 5, 5, 5, 5, 5 })) == null
            && ModelReader.Hull(new List<float>()) == null);
        Check("...nor with a corner further out than the grid goes, or not a number", ModelReader.Hull(new List<float>(new float[] { 0, 0, 2048, 0, 0, 1 })) == null
            && ModelReader.Hull(new List<float>(new float[] { 0, 0, 1, 0, 0, float.NaN })) == null && ModelReader.Hull(new List<float>(new float[] { 0, 0, 1, 0, 0, float.PositiveInfinity })) == null
            && ModelReader.Hull(new List<float>(new float[] { 0, 0, 1, 0, 0, 1, float.NaN, 5 })) == null && ModelReader.Hull(new List<float>(new float[] { 0, 0, 1, 0, 0, 1, float.NegativeInfinity, 5 })) == null);
        float[] far = ModelReader.Hull(new List<float>(new float[] { -2048, 0, 2047.9375f, 0, 0, -2048 }));
        Check("...a corner as far out as the grid goes is on it", far != null && far[0] == -2048 && far[2] == 0 && far[3] == -2048, Floats(far));

        // the outline of a model
        string why;
        float[] house = ModelReader.Outline(MapFixture.House(0x01000A00u), out why);
        Check("a house's outline: the hull of the corners its faces draw, read to its last byte", SameFloats(house, MapFixture.HouseOutline) && why == "", why + " " + Floats(house));
        byte[] houseRaw = MapFixture.House(0x01000A00u);
        byte[] longer = new byte[houseRaw.Length + 4];
        Buffer.BlockCopy(houseRaw, 0, longer, 0, houseRaw.Length);
        float[] withMore = ModelReader.Outline(longer, out why);
        Check("...with four bytes left over: the same outline, and what was wrong", SameFloats(withMore, MapFixture.HouseOutline) && why == "4 bytes left over after the model", why);
        byte[] cutDrawn = new byte[houseRaw.Length - 30];
        Buffer.BlockCopy(houseRaw, 0, cutDrawn, 0, cutDrawn.Length);
        float[] fromCorners = ModelReader.Outline(cutDrawn, out why);
        Check("...cut short in its faces: the hull of all of its corners instead (the one no face has, too)", SameFloats(fromCorners, -6, -4, 6, -4, 40, 40, -6, 4) && why.Length > 0
            && why != "4 bytes left over after the model", why + " " + Floats(fromCorners));
        byte[] cutDegrade = new byte[houseRaw.Length - 2];
        Buffer.BlockCopy(houseRaw, 0, cutDegrade, 0, cutDegrade.Length);
        float[] facesWhole = ModelReader.Outline(cutDegrade, out why);
        Check("...cut short after its faces: their outline all the same, and what was wrong", SameFloats(facesWhole, MapFixture.HouseOutline) && why.Length > 0, why + " " + Floats(facesWhole));
        byte[] cutCorners = new byte[680];                              // (four of its corners read before the cut)
        Buffer.BlockCopy(houseRaw, 0, cutCorners, 0, cutCorners.Length);
        Check("...cut short in its corners: none", ModelReader.Outline(cutCorners, out why) == null && why.Length > 0, why);
        Check("...not a model at all, or nothing: none", ModelReader.Outline(new byte[40], out why) == null && why == "not a model of the kind buildings have"
            && ModelReader.Outline(null, out why) == null && why == "no such model" && ModelReader.Outline(new byte[11], out why) == null && why == "no such model");
        byte[] setup = MapFixture.House(0x02000A00u);
        Check("...a model made of models (0x02......): none (the retail world has no building of that kind)", ModelReader.Outline(setup, out why) == null && why == "not a model of the kind buildings have");
        float[] wall = ModelReader.Outline(MapFixture.Wall(0x01000A04u), out why);
        Check("a wall: faces it draws and nothing else (no faces that stop you, no model from afar)", SameFloats(wall, -10, -0.5f, 10, -0.5f, 10, 0.5f, -10, 0.5f) && why == "", why + " " + Floats(wall));
        float[] hc = MapFixture.HouseCorners;
        float[] onlyStops = ModelReader.Outline(MapFixture.Model(0x01000B00u, 1, 3, hc, null, new int[][] { new int[] { 0, 1, 2 } }), out why);
        Check("a model that draws nothing (only faces that stop you): all of its corners", SameFloats(onlyStops, -6, -4, 6, -4, 40, 40, -6, 4) && why == "", why + " " + Floats(onlyStops));
        float[] missing = ModelReader.Outline(MapFixture.Model(0x01000B00u, 2, 3, hc, new int[][] { new int[] { 0, 1, 2 }, new int[] { 3, 4, 77 } }, null), out why);
        Check("a face with a corner the model doesn't have: all of its corners, and what was wrong", SameFloats(missing, -6, -4, 6, -4, 40, 40, -6, 4)
            && why == "a face of it has a corner it doesn't", why);
        float[] noFace = ModelReader.Outline(MapFixture.Model(0x01000B00u, 2, 3, hc, new int[][] { new int[] { 0, 1 } }, null), out why);
        Check("faces of fewer than three corners only: all of its corners", SameFloats(noFace, -6, -4, 6, -4, 40, 40, -6, 4) && why == "", why);
        float[] withNan = (float[])hc.Clone();
        withNan[3 * 12] = float.NaN;
        float[] nanAway = ModelReader.Outline(MapFixture.Model(0x01000B00u, 2, 3, withNan, new int[][] { new int[] { 0, 1, 2, 12 }, new int[] { 0, 2, 5 } }, null), out why);
        Check("a corner that isn't a number is left out", SameFloats(nanAway, -6, -4, 6, -4, 6, 0, -6, 4) && why == "", why + " " + Floats(nanAway));
        float[] nanAll = (float[])hc.Clone();
        nanAll[3 * 12 + 1] = float.NaN;
        float[] nanAllOut = ModelReader.Outline(MapFixture.Model(0x01000B00u, 1, 3, nanAll, null, new int[][] { new int[] { 0, 1, 2 } }), out why);
        Check("...nor among all of its corners", SameFloats(nanAllOut, -6, -4, 6, -4, 6, 0, 0, 4, -6, 4) && why == "", why + " " + Floats(nanAllOut));
        float[] line = ModelReader.Outline(MapFixture.Model(0x01000B00u, 2, 3, new float[] { 0, 0, 0, 1, 1, 0, 2, 2, 0 }, new int[][] { new int[] { 0, 1, 2 } }, null), out why);
        Check("corners on a line: no outline, and what was wrong", line == null && why == "its corners don't make an outline", why);
        byte[] lots = new ByteWriter().U32(0x01000B00u).U32(2).Packed(70000).Done();
        Check("a count of pictures beyond belief", ModelReader.Outline(lots, out why) == null && why == "a model with more pictures than a model has", why);

        // the buildings in words
        LandData counted = new LandData();
        counted.BuildingX = new float[5];
        Check("the buildings in words: without models, the count alone", Engine.MapBuildingWords(counted) == "5 buildings");
        counted.Models = 3; counted.BuildingsShaped = 3;
        Check("...with them, how many are in their own shape", Engine.MapBuildingWords(counted) == "5 buildings (3 in their own shape)", Engine.MapBuildingWords(counted));
        counted.BuildingsShaped = 5;
        Check("...all of them", Engine.MapBuildingWords(counted) == "5 buildings (all in their own shape)");
        counted.BuildingX = new float[1]; counted.BuildingsShaped = 0; counted.Models = 1;
        Check("...one", Engine.MapBuildingWords(counted) == "1 building (0 in their own shape)", Engine.MapBuildingWords(counted));

        // what drawing wants to know of an outline
        ModelShape sq = ModelShape.Square;
        Check("the stand-in square: 9 m, as before 1.18", SameFloats(sq.Outline, -4.5f, -4.5f, 4.5f, -4.5f, 4.5f, 4.5f, -4.5f, 4.5f) && Math.Abs(sq.Reach - 6.3640f) < 1e-3
            && Math.Abs(sq.Size - 9) < 1e-4 && Math.Abs(sq.Width - 9) < 1e-4, sq.Reach + " " + sq.Size + " " + sq.Width);
        ModelShape hs = new ModelShape(MapFixture.HouseOutline);
        Check("the house's: how far it reaches, the square root of its area, how wide it is at its narrowest", Math.Abs(hs.Reach - Math.Sqrt(52)) < 1e-4 && Math.Abs(hs.Size - Math.Sqrt(84)) < 1e-4
            && Math.Abs(hs.Width - 8) < 1e-4, hs.Reach + " " + hs.Size + " " + hs.Width);
        ModelShape tri = new ModelShape(new float[] { 0, 0, 4, 0, 0, 3 });
        Check("...a triangle's narrowest is its height over its longest side", Math.Abs(tri.Width - 2.4f) < 1e-4 && Math.Abs(tri.Size - Math.Sqrt(6)) < 1e-4 && Math.Abs(tri.Reach - 4) < 1e-4, tri.Width.ToString());

        // the models of a whole land: each read once, a missing one and one of the wrong kind left squares
        MapFixture.DatBuilder cb = new MapFixture.DatBuilder();
        MapFixture.CornerValue grass = delegate { return 1; }, noRoad = delegate { return 0; }, even = delegate { return 7; };
        cb.Put(0x2030FFFFu, MapFixture.Landblock(0x2030FFFFu, grass, noRoad, even));
        cb.Put(0x2030FFFEu, MapFixture.LandblockInfoOf(0x2030FFFEu, 0, 0, new uint[] { 0x01000A00u, 0x01000B00u, 0x01000A00u, 0x02000C00u, 0x01000D00u },
            10, 10, 0, 0, 30, 30, 0, 0, 50, 50, 0, 45, 70, 70, 0, 0, 90, 90, 0, 0));
        MapFixture.DatBuilder pb = new MapFixture.DatBuilder();
        pb.Put(0x01000A00u, MapFixture.House(0x01000A00u));
        pb.Put(0x01000D00u, cutDrawn);
        pb.Put(0x02000C00u, MapFixture.House(0x01000C00u));            // (a record of the other kind that would read as a model: not read)
        LandData many = LandData.Load(DatOf(cb.Build()), DatOf(pb.Build()), null);
        Check("a land of five buildings on four models: each model read once; a missing one, and one made of models, left the square", many.BuildingX.Length == 5
            && many.Models == 4 && many.ModelsWhole == 1 && many.ModelsShaped == 2 && many.BuildingsShaped == 3
            && ReferenceEquals(many.BuildingShape[0], many.BuildingShape[2]) && many.BuildingShape[1] == ModelShape.Square && many.BuildingShape[3] == ModelShape.Square
            && many.BuildingShape[4] != ModelShape.Square && SameFloats(many.BuildingShape[4].Outline, -6, -4, 6, -4, 40, 40, -6, 4)
            && many.ModelWhy == "0x01000B00: no such model", many.Models + " " + many.ModelsWhole + " " + many.ModelsShaped + " " + many.BuildingsShaped + " " + many.ModelWhy);
        MapFixture.DatBuilder big = new MapFixture.DatBuilder();
        big.Put(0x01000A00u, new byte[ModelReader.MostModel + 1]);
        LandData tooBig = LandData.Load(DatOf(cb.Build()), DatOf(big.Build()), null);
        Check("...a model's record longer than any model is not read", tooBig.Models == 4 && tooBig.ModelsShaped == 0 && tooBig.BuildingsShaped == 0
            && tooBig.ModelWhy.StartsWith("0x01000A00: record 01000A00 is "), tooBig.ModelWhy);
    }

    // ============================================================================================
    static Dictionary<int, RoomShape> FixtureShapes(out string problem)
    {
        return RoomReader.Parse(MapFixture.Shapes(0x0D000123u, new int[] { 0, 7, 9 }, MapFixture.Box, MapFixture.Ramp, MapFixture.Pit), out problem);
    }

    /// <summary>Does a shape have a wall between these two spots (either way round), standing at this height?</summary>
    static bool HasWall(float[] walls, int stride, float ax, float ay, float bx, float by, float foot)
    {
        for (int at = WallAt(walls, stride, ax, ay, bx, by, 0); at >= 0; at = WallAt(walls, stride, ax, ay, bx, by, at + stride))
            if (Math.Abs(walls[at + 4] - foot) < 1e-3) return true;
        return false;
    }

    /// <summary>Where in the list the wall between two spots is (either way round, at whatever height); -1: there is none.</summary>
    static int WallAt(float[] walls, int stride, float ax, float ay, float bx, float by)
    {
        return WallAt(walls, stride, ax, ay, bx, by, 0);
    }

    static int WallAt(float[] walls, int stride, float ax, float ay, float bx, float by, int from)
    {
        for (int i = from; i + stride <= walls.Length; i += stride)
        {
            bool one = Math.Abs(walls[i] - ax) < 1e-3 && Math.Abs(walls[i + 1] - ay) < 1e-3 && Math.Abs(walls[i + 2] - bx) < 1e-3 && Math.Abs(walls[i + 3] - by) < 1e-3;
            bool two = Math.Abs(walls[i] - bx) < 1e-3 && Math.Abs(walls[i + 1] - by) < 1e-3 && Math.Abs(walls[i + 2] - ax) < 1e-3 && Math.Abs(walls[i + 3] - ay) < 1e-3;
            if (one || two) return i;
        }
        return -1;
    }

    /// <summary>The sixth number of a wall: for a shape, the floor it stands on; for a map, its level. -99: no such wall.</summary>
    static float WallOn(float[] walls, float ax, float ay, float bx, float by)
    {
        int at = WallAt(walls, 6, ax, ay, bx, by);
        return at < 0 ? -99 : walls[at + 5];
    }

    static void MapRoomTests()
    {
        section = "map: a room";
        CellInfo c = CellInfo.Parse(MapFixture.Room(0x00070123u, false, 0x123, 7, 110, -30, 0.5f, 90, 0x0100, 0xFFFF));
        Check("a room's record: its id, its shape's file and number, where it stands", c != null && c.Id == 0x00070123u && !c.SeenOutside && c.Env == 0x123 && c.Shape == 7
            && c.X == 110 && c.Y == -30 && c.Z == 0.5f);
        Check("...its turn, and where its doors lead", c != null && Math.Abs(c.Turn - Math.PI / 2) < 1e-5 && c.Others.Length == 2 && c.Others[0] == 0x0100 && c.Others[1] == 0xFFFF,
            c == null ? "" : c.Turn.ToString());
        CellInfo o = CellInfo.Parse(MapFixture.Room(0x40300100u, true, 1, 2, 3, 4, 5, 0));
        CellInfo half = CellInfo.Parse(MapFixture.Room(0x40300100u, true, 1, 2, 3, 4, 5, 180)), back = CellInfo.Parse(MapFixture.Room(0x40300100u, true, 1, 2, 3, 4, 5, -90));
        Check("a room the land shows from; no doors; no turn, half a turn, a quarter the other way", o != null && o.SeenOutside && o.Others.Length == 0 && Math.Abs(o.Turn) < 1e-6
            && Math.Abs(Math.Abs(half.Turn) - Math.PI) < 1e-5 && Math.Abs(back.Turn + Math.PI / 2) < 1e-5);
        byte[] whole = MapFixture.Room(0x00070123u, false, 0x123, 7, 110, -30, 0, 90, 0x0100, 0xFFFF), cut = new byte[60];
        Buffer.BlockCopy(whole, 0, cut, 0, cut.Length);
        byte[] nan = (byte[])whole.Clone();
        BitConverter.GetBytes(float.NaN).CopyTo(nan, 12 + 4 + 6 + 4);
        byte[] inf = (byte[])whole.Clone();
        BitConverter.GetBytes(float.PositiveInfinity).CopyTo(inf, 12 + 4 + 6 + 4 + 12);
        Check("not a room: none, a few bytes, cut off inside its doors, standing nowhere", CellInfo.Parse(null) == null && CellInfo.Parse(new byte[10]) == null
            && CellInfo.Parse(cut) == null && CellInfo.Parse(nan) == null && CellInfo.Parse(inf) == null && CellInfo.Parse(new byte[48]) != null);

        section = "map: rooms' shapes";
        string problem;
        Dictionary<int, RoomShape> shapes = FixtureShapes(out problem);
        Check("a file of three shapes reads whole, to its last byte: every kind of tree node is stepped over right", problem == "" && shapes.Count == 3
            && shapes.ContainsKey(0) && shapes.ContainsKey(7) && shapes.ContainsKey(9), problem);
        RoomShape box = shapes[0], ramp = shapes[7], pit = shapes[9];
        Check("the box: its floor is the one face that looks up (not the ceiling)", box.Floors.Length == 1 && SameFloats(box.Floors[0], -5, -5, 5, -5, 5, 5, -5, 5) && SameFloats(box.FloorZ, 0),
            box.Floors.Length > 0 ? Floats(box.Floors[0]) : "none");
        Check("...its walls are the three upright faces, south, north and west, each the line it stands on", box.Walls.Length == 3 * RoomShape.WallStride && RoomShape.WallStride == 6
            && HasWall(box.Walls, 6, -5, -5, 5, -5, 0) && HasWall(box.Walls, 6, -5, 5, 5, 5, 0) && HasWall(box.Walls, 6, -5, -5, -5, 5, 0), Floats(box.Walls));
        Check("...the south one drawn from both its sides, the north one from its front, the west one from its back alone: a wall each, standing on the floor",
            WallOn(box.Walls, -5, -5, 5, -5) == 0 && WallOn(box.Walls, -5, 5, 5, 5) == 0 && WallOn(box.Walls, -5, -5, -5, 5) == 0);
        Check("...and its east side, the opening to the next room, is no wall", WallAt(box.Walls, 6, 5, -5, 5, 5) < 0);
        Check("...its floor is level ground", box.FloorFlat.Length == 1 && box.FloorFlat[0]);
        Check("the ramp: a floor though it slopes, at the height of its middle, and marked as a slope; no walls", ramp.Floors.Length == 1 && SameFloats(ramp.Floors[0], -5, -2, 5, -2, 5, 2, -5, 2)
            && SameFloats(ramp.FloorZ, -3) && ramp.Walls.Length == 0 && ramp.FloorFlat.Length == 1 && !ramp.FloorFlat[0]);
        Check("the pit: no floor among the faces drawn, so the one among the faces that stop you; its drawn wall stands on it", pit.Floors.Length == 1
            && SameFloats(pit.Floors[0], -3, -3, 3, -3, 3, 3, -3, 3) && SameFloats(pit.FloorZ, 0) && pit.Walls.Length == 6 && HasWall(pit.Walls, 6, -3, -3, 3, -3, 0)
            && WallOn(pit.Walls, -3, -3, 3, -3) == 0 && pit.FloorFlat[0], Floats(pit.Walls));
        Check("the square that stands in for a shape", RoomShape.Plain.Floors.Length == 1 && SameFloats(RoomShape.Plain.Floors[0], -5, -5, 5, -5, 5, 5, -5, 5) && RoomShape.Plain.Walls.Length == 0
            && RoomShape.PlainSide == 10 && ReferenceEquals(RoomShape.Plain, RoomShape.Plain) && RoomShape.Plain.FloorFlat.Length == 1 && RoomShape.Plain.FloorFlat[0]);

        // What is a floor and what is a wall: a hall with a face of every kind the rules tell apart.
        Dictionary<int, RoomShape> halls = RoomReader.Parse(MapFixture.Shapes(0x0D000500u, new int[] { 2 }, MapFixture.Hall), out problem);
        RoomShape hall = halls.ContainsKey(2) ? halls[2] : new RoomShape();
        float[] hw = hall.Walls;
        Check("the hall reads whole", problem == "" && halls.Count == 1, problem);
        Check("its floors: the main floor, the ledge 2.8 m up, the shelf's top; all level ground", hall.Floors.Length == 3 && SameFloats(hall.FloorZ, 0, 2.8f, 3.2f)
            && SameFloats(hall.Floors[0], -5, -5, 2, -5, 2, 5, -5, 5) && SameFloats(hall.Floors[1], 2, -5, 5, -5, 5, 5, 2, 5) && hall.FloorFlat[0] && hall.FloorFlat[1] && hall.FloorFlat[2],
            Floats(hall.FloorZ));
        Check("...a face that looks up but is drawn from below only is no floor; nor is the ceiling, though it is drawn from both its sides; nor a face that names a corner the shape hasn't",
            hall.Floors.Length == 3);
        Check("its walls: seven", hw.Length == 7 * 6, (hw.Length / 6).ToString());
        Check("...the west, the north and the two pieces of the south wall stand on the main floor", WallOn(hw, -5, -5, -5, 5) == 0 && WallOn(hw, -5, 5, 2, 5) == 0
            && WallOn(hw, -5, -5, -2, -5) == 0 && WallOn(hw, 0, -5, 2, -5) == 0 && HasWall(hw, 6, -5, -5, -5, 5, 0));
        Check("...the doorway between those two pieces is open: neither the opening nor the piece of wall over it is a wall", WallAt(hw, 6, -2, -5, 0, -5) < 0);
        Check("...the ledge's front is a wall of the main floor (2.8 m high: no stepping up there)", WallOn(hw, 2, -5, 2, 5) == 0 && HasWall(hw, 6, 2, -5, 2, 5, 0));
        Check("...the wall along the ledge's far side stands on the ledge: its foot is 2.8 m up, and that is its floor", WallOn(hw, 5, -5, 5, 5) == 1 && HasWall(hw, 6, 5, -5, 5, 5, 2.8f));
        Check("...a wall with two floors beside it stands on the one nearer its foot: the south wall on the main floor, not on the shelf's top next to it", WallOn(hw, -5, -5, -2, -5) == 0
            && RoomShape.Inside(hall.Floors[2], -2.75, -4.4) && RoomShape.Inside(hall.Floors[0], -2.75, -4.4));
        Check("...a beam under the ceiling and a curb one steps over are no walls", WallAt(hw, 6, -5, 1, 2, 1) < 0 && WallAt(hw, 6, -5, 3, 2, 3) < 0);
        Check("...upright faces drawn from neither side are no walls: no list for the front, none for a back without a picture, both lists switched off, and one that is the same from both sides with no front",
            WallAt(hw, 6, -5, 4, 2, 4) < 0 && WallAt(hw, 6, -5, 2, 2, 2) < 0 && WallAt(hw, 6, -5, 0, 2, 0) < 0 && WallAt(hw, 6, -5, -2, 2, -2) < 0);

        // A wall goes by how high the floor is beside it, also where the floor slopes.
        Dictionary<int, RoomShape> chutes = RoomReader.Parse(MapFixture.Shapes(0x0D000600u, new int[] { 1 }, MapFixture.Chute), out problem);
        RoomShape chute = chutes.ContainsKey(1) ? chutes[1] : new RoomShape();
        Check("the chute: one sloping floor, and of its three upright faces the two that stand on the floor beside them", problem == "" && chute.Floors.Length == 1 && !chute.FloorFlat[0]
            && SameFloats(chute.FloorZ, -3) && chute.Walls.Length == 2 * 6, problem + " " + (chute.Walls.Length / 6));
        Check("...at the high end, from the floor there (0) up; at the low end, from the floor there (-6) up; each standing on the slope", HasWall(chute.Walls, 6, -5, 2, -3, 2, 0)
            && HasWall(chute.Walls, 6, 3, -2, 5, -2, -6) && WallOn(chute.Walls, -5, 2, -3, 2) == 0 && WallOn(chute.Walls, 3, -2, 5, -2) == 0);
        Check("...and the face over two meters above the low end's floor is none, though it reaches down to the floor's middle height", WallAt(chute.Walls, 6, 3, 2, 5, 2) < 0);
        Check("...an upright face with no floor of the room beside it is kept, standing on none", WallOn(hw, 20, -1, 20, 1) == -1 && HasWall(hw, 6, 20, -1, 20, 1, 0));
        Check("...a steep slope is neither floor nor wall", WallAt(hw, 6, 6, -1, 6, 1) < 0 && WallAt(hw, 6, 7, -1, 7, 1) < 0 && WallAt(hw, 6, 6, -1, 7, -1) < 0);
        Check("the numbers of the rule", RoomShape.WallFootMost == 2f && RoomShape.WallRiseLeast == 0.3f && RoomShape.WallProbe == 0.6f && RoomShape.FloorUp == 0.5f && RoomShape.WallUp == 0.3f
            && RoomShape.FlatUp == 0.995f);
        Check("inside an outline, and how much ground it covers", RoomShape.Inside(hall.Floors[0], 0, 0) && !RoomShape.Inside(hall.Floors[0], 3, 0) && RoomShape.Inside(hall.Floors[1], 3, 0)
            && !RoomShape.Inside(hall.Floors[0], 0, 5.1) && RoomShape.Area(hall.Floors[0]) == 70 && RoomShape.Area(hall.Floors[1]) == 30 && RoomShape.Area(hall.Floors[2]) == 1
            && RoomShape.Area(new float[] { 0, 0, 0, 4, 3, 0 }) == 6 && RoomShape.Area(new float[] { 3, 0, 0, 4, 0, 0 }) == 6);

        byte[] two = MapFixture.Shapes(0x0D000200u, new int[] { 0, 1 }, MapFixture.Box, MapFixture.Box), broken = new byte[two.Length - 100];
        Buffer.BlockCopy(two, 0, broken, 0, broken.Length);
        Dictionary<int, RoomShape> some = RoomReader.Parse(broken, out problem);
        Check("a file that breaks off in its second shape: said so, and the first shape is kept", problem == "a record ends before what it says it holds" && some.Count == 1
            && some.ContainsKey(0) && some[0].Floors.Length == 1, problem + " / " + some.Count);
        byte[] one = MapFixture.Shapes(0x0D000300u, new int[] { 4 }, MapFixture.Pit), longer = new byte[one.Length + 4];
        Buffer.BlockCopy(one, 0, longer, 0, one.Length);
        some = RoomReader.Parse(longer, out problem);
        Check("bytes left over after the last shape: said so, the shape is kept", problem == "4 bytes left over after the last shape" && some.Count == 1 && some[4].Floors.Length == 1, problem);
        Check("no file, or one too short to say how many shapes", RoomReader.Parse(null, out problem).Count == 0 && problem == "no such file"
            && RoomReader.Parse(new byte[7], out problem).Count == 0 && problem == "no such file");
        byte[] count = (byte[])one.Clone();
        Poke(count, 4, 5000);
        Check("more shapes than a file holds", RoomReader.Parse(count, out problem).Count == 0 && problem == "more shapes than a file holds", problem);
        byte[] kind = (byte[])one.Clone();
        Poke(kind, 8 + 4 + 12, 2);                                 // the kind of the shape's corners
        Check("corners of a kind this doesn't read", RoomReader.Parse(kind, out problem).Count == 0 && problem == "a shape's corners are of a kind this doesn't read", problem);
        byte[] faces = (byte[])one.Clone();
        Poke(faces, 12, 100001);
        Check("more faces than a shape has", RoomReader.Parse(faces, out problem).Count == 0 && problem == "a shape with more faces than a shape has", problem);
        {
            // a tree node whose name is no name (not four letters), and a tree deeper than any
            ByteWriter w = new ByteWriter();
            w.U32(0x0D000400u).U32(1).U32(0);
            w.U32(0).U32(0).U32(0).I32(1).U32(0);
            w.U32(0x41420044u).Zero(64);
            Check("a tree node of a kind this doesn't know", RoomReader.Parse(w.Done(), out problem).Count == 0 && problem == "a tree node of a kind this doesn't know", problem);
            // A node by a name that is none of the six with branches has none: that is how the game's files
            // end a branch (BPOL, BPFL), and how ACE's reader takes any other name. Here: a shape of no faces
            // whose three trees are one such node each, each with what its kind of tree has after the plane.
            foreach (uint name in new uint[] { 0x4270496Eu, 0x42504F4Cu, 0x4250464Cu, 0x5A7A5A7Au })
            {
                w = new ByteWriter();
                w.U32(0x0D000400u).U32(1).U32(3);
                w.U32(0).U32(0).U32(0).I32(name == 0x5A7A5A7Au ? 0 : 1).U32(0);     // (no corners: of whatever kind)
                w.U32(name).Zero(16);                               // the tree of rooms: the plane, no more
                w.U32(name).Zero(16).Zero(16);                      // the tree of what stops you: plane, ball
                w.U32(1);
                w.U32(name).Zero(16).Zero(16).U32(2).U16(0).U16(1); // the tree of what is drawn: plane, ball, faces
                Dictionary<int, RoomShape> got = RoomReader.Parse(w.Done(), out problem);
                Check("a node of no branches (" + (char)(name >> 24) + (char)(name >> 16 & 0xFF) + (char)(name >> 8 & 0xFF) + (char)(name & 0xFF) + ") is stepped over: the file reads whole",
                    problem == "" && got.Count == 1 && got.ContainsKey(3), problem);
            }
            w = new ByteWriter();
            w.U32(0x0D000400u).U32(1).U32(0);
            w.U32(0).U32(0).U32(0).I32(1).U32(0);
            for (int i = 0; i < 600; i++) w.U32(0x42506E6Eu).Zero(16);
            w.U32(0x4C454146u).U32(0);
            Check("a tree deeper than a shape's can be", RoomReader.Parse(w.Done(), out problem).Count == 0 && problem == "a tree deeper than a shape's can be", problem);
        }
        {
            // bytes of no meaning at all: whatever they are, the answer is a problem said in words
            uint seed = 12345;
            bool calm = true;
            int problems = 0;
            for (int trial = 0; trial < 300; trial++)
            {
                byte[] noise = new byte[40 + trial * 3];
                for (int i = 0; i < noise.Length; i++) { seed = seed * 1664525u + 1013904223u; noise[i] = (byte)(seed >> 24); }
                if (trial % 3 == 0) { Poke(noise, 4, 1); Poke(noise, 12, 2); Poke(noise, 16, 1); Poke(noise, 20, 0); Poke(noise, 24, 1); Poke(noise, 28, 3); }
                try { RoomReader.Parse(noise, out problem); if (problem.Length > 0) problems++; }
                catch (Exception) { calm = false; }
                try { CellInfo.Parse(noise); new LandData().PutInfo(0x1010FFFEu, noise, new List<float>(), new List<float>(), new List<float>(), new List<uint>()); new LandData().PutHeights(noise); }
                catch (Exception) { calm = false; }
                // (as a building's model: some of them made to look like one for its first bytes, so the reading goes further in)
                byte[] model = (byte[])noise.Clone();
                if (trial % 2 == 0) { Poke(model, 0, 0x01000A00u); Poke(model, 4, (uint)(trial % 11)); model[8] = (byte)(trial % 5); Poke(model, 9 + (trial % 5) * 4, 1); Poke(model, 13 + (trial % 5) * 4, (uint)(trial % 4)); }
                string modelWhy;
                try { if (ModelReader.Outline(model, out modelWhy) == null && modelWhy.Length == 0) calm = false; }
                catch (Exception) { calm = false; }
            }
            Check("bytes of no meaning: never an error let loose", calm && problems == 300, problems.ToString());
        }
    }

    // ============================================================================================
    static CellInfo RoomOf(uint id, bool outside, int shape, float x, float y, float z, double degrees)
    {
        return CellInfo.Parse(MapFixture.Room(id, outside, 0x123, shape, x, y, z, degrees));
    }

    static MapFloor FloorOf(DungeonMap m, int room)
    {
        foreach (MapFloor f in m.Floors) if (f.Room == room) return f;
        return null;
    }

    static void MapDungeonTests()
    {
        section = "map: a dungeon's map";
        string problem;
        Dictionary<int, RoomShape> shapes = FixtureShapes(out problem);
        List<string> asked = new List<string>();
        DungeonMap.ShapeSource source = delegate(int env, int shape)
        {
            asked.Add(env.ToString("X") + ":" + shape);
            RoomShape s;
            return env == 0x123 && shapes.TryGetValue(shape, out s) ? s : null;
        };
        List<CellInfo> rooms = new List<CellInfo>();
        rooms.Add(RoomOf(0x00070100u, false, 0, 50, -30, 0, 0));       // a box
        rooms.Add(RoomOf(0x00070101u, false, 0, 60, -30, 0, 90));      // a box turned a quarter to the left
        rooms.Add(RoomOf(0x00070102u, false, 0, 50, -30, -6, 0));      // a box under the first
        rooms.Add(RoomOf(0x00070103u, false, 7, 110, -30, 0, 90));     // the ramp, turned a quarter
        rooms.Add(RoomOf(0x00070104u, true, 0, 0, 0, 0, 0));           // a room the land shows from
        rooms.Add(RoomOf(0x00070105u, false, 55, 80, -30, 0, 45));     // no such shape
        rooms.Add(null);
        DungeonMap m = DungeonMap.Build(0x0007, rooms, source, true);
        Check("rooms counted: all, the ones left out, the ones drawn from their shape, the ones drawn as a square", m.Block == 7 && m.Rooms == 6 && m.Outside == 1 && m.Shaped == 4
            && m.Squares == 1 && m.Floors.Count == 5 && !m.Empty, m.Rooms + " " + m.Outside + " " + m.Shaped + " " + m.Squares + " " + m.Floors.Count);
        Check("each room's shape is asked for by its file and number; not for the room left out", asked.Count == 5 && asked[0] == "123:0" && asked[3] == "123:7" && asked[4] == "123:55",
            string.Join(",", asked.ToArray()));
        MapFloor a = FloorOf(m, 0x0100), b = FloorOf(m, 0x0101), c = FloorOf(m, 0x0102), r = FloorOf(m, 0x0103), q = FloorOf(m, 0x0105);
        Check("a floor stands where its room stands", a != null && SameFloats(a.Points, 45, -35, 55, -35, 55, -25, 45, -25) && a.Z == 0 && !a.Plain, a == null ? "" : Floats(a.Points));
        Check("a room turned a quarter to the left turns its floor with it", b != null && SameFloats(b.Points, 65, -35, 65, -25, 55, -25, 55, -35), b == null ? "" : Floats(b.Points));
        Check("...the ramp too: long from south to north now, its floor at the height of its middle", r != null && SameFloats(r.Points, 112, -35, 112, -25, 108, -25, 108, -35)
            && r.Z == -3, r == null ? "" : Floats(r.Points) + r.Z);
        Check("a room whose shape can't be had is a square ten meters across, turned as the room is (here by half a quarter)", q != null && q.Plain && q.Z == 0
            && SameFloats(q.Points, 80, -37.0711f, 87.0711f, -30, 80, -22.9289f, 72.9289f, -30), q == null ? "" : Floats(q.Points));
        Check("two levels, the lower one first: the floors six meters down are one, the rest (the ramp with them) the other", m.Levels.Length == 2 && m.Levels[0] == -6 && m.Levels[1] == 0
            && a.Level == 1 && b.Level == 1 && c.Level == 0 && r.Level == 1 && q.Level == 1, Floats(m.Levels));
        Check("the level a height belongs to: its band's; beyond the bands, the nearest", m.LevelOf(0.4) == 1 && m.LevelOf(-5) == 0 && m.LevelOf(-3.1) == 0 && m.LevelOf(-2.9) == 1
            && m.LevelOf(100) == 1 && m.LevelOf(-100) == 0);
        Check("...halfway between two levels: the one the main floor is on", m.LevelOf(-3.0) == 1 && m.LevelOf(-3.001) == 0);
        Check("how far the map reaches: to its outermost floor corners", m.MinX == 45 && m.MaxX == 112 && Math.Abs(m.MinY + 37.0711f) < 1e-3 && Math.Abs(m.MaxY + 22.9289f) < 1e-3,
            m.MinX + " " + m.MaxX + " " + m.MinY + " " + m.MaxY);
        float[] walls = m.Walls.ToArray();
        Check("walls stand where their rooms stand: nine of them, three for each box", walls.Length == 9 * DungeonMap.WallStride && HasWall(walls, 6, 45, -35, 55, -35, 0)
            && HasWall(walls, 6, 45, -25, 55, -25, 0) && HasWall(walls, 6, 45, -35, 45, -25, 0) && HasWall(walls, 6, 45, -35, 55, -35, -6), walls.Length.ToString());
        Check("...turned with a turned room: its open side looks north now, its south wall stands east", HasWall(walls, 6, 65, -35, 65, -25, 0) && HasWall(walls, 6, 55, -35, 55, -25, 0)
            && HasWall(walls, 6, 55, -35, 65, -35, 0) && !HasWall(walls, 6, 55, -25, 65, -25, 0));
        bool levels = true;
        for (int i = 0; i + 6 <= walls.Length; i += 6) if (walls[i + 5] != (walls[i + 4] == -6 ? 0 : 1)) levels = false;
        Check("...each on the level of the floor it stands on", levels);

        DungeonMap withAll = DungeonMap.Build(0x0007, rooms, source, false);
        Check("asked for every room: the one the land shows from is drawn too", withAll.Rooms == 6 && withAll.Outside == 0 && withAll.Floors.Count == 6 && FloorOf(withAll, 0x0104) != null);
        DungeonMap none = DungeonMap.Build(0x0008, new List<CellInfo>(), source, true);
        Check("no rooms: an empty map, no levels", none.Empty && none.Levels.Length == 0 && none.Rooms == 0 && none.MinX == 0 && none.MaxX == 0 && none.LevelOf(5) == 0);
        DungeonMap plain = DungeonMap.Build(0x0009, rooms, null, true);
        Check("no shapes to be had at all: every room a square", plain.Squares == 5 && plain.Shaped == 0 && plain.Floors.Count == 5 && plain.Walls.Count == 0 && plain.Levels.Length == 2);

        // levels: a step or a dais joins the level of its band; the level's height is the one most floors have
        List<CellInfo> stairs = new List<CellInfo>();
        uint id = 0x00080100u;
        foreach (float z in new float[] { 0, 0, 0, 0.75f, 1.5f, 2.5f, -2.5f, 6, 6, 6.5f, 12, -12, -12.25f, -12.25f, 30 })
            stairs.Add(RoomOf(id++, false, 0, (id & 0xFF) * 12, 0, z, 0));
        DungeonMap st = DungeonMap.Build(0x0008, stairs, source, true);
        Check("floors within three meters of the commonest height are its level; six meters on, the next; far above, one more",
            st.Levels.Length == 5 && st.Levels[0] == -12.25f && st.Levels[1] == 0 && st.Levels[2] == 6 && st.Levels[3] == 12 && st.Levels[4] == 30, Floats(st.Levels));
        Check("...each floor on its level", FloorOf(st, 0x0103).Level == 1 && FloorOf(st, 0x0105).Level == 1 && FloorOf(st, 0x0106).Level == 1 && FloorOf(st, 0x0107).Level == 2
            && FloorOf(st, 0x0109).Level == 2 && FloorOf(st, 0x010A).Level == 3 && FloorOf(st, 0x010B).Level == 0 && FloorOf(st, 0x010E).Level == 4);
        Check("the step between levels, and how much floor makes one", DungeonMap.LevelStep == 6f && DungeonMap.LevelLeastFloor == 20f);

        // the hall in a dungeon: by itself, and with a room a level above it
        Dictionary<int, RoomShape> more = RoomReader.Parse(MapFixture.Shapes(0x0D000500u, new int[] { 2 }, MapFixture.Hall), out problem);
        DungeonMap.ShapeSource both = delegate(int env, int shape)
        {
            RoomShape s;
            if (env == 0x500) return more.TryGetValue(shape, out s) ? s : null;
            return env == 0x123 && shapes.TryGetValue(shape, out s) ? s : null;
        };
        List<CellInfo> one = new List<CellInfo>();
        one.Add(CellInfo.Parse(MapFixture.Room(0x00090100u, false, 0x500, 2, 200, 0, 0, 0)));
        DungeonMap alone = DungeonMap.Build(0x0009, one, both, true);
        bool allOne = alone.Floors.Count == 3;
        foreach (MapFloor f in alone.Floors) if (f.Level != 0) allOne = false;
        Check("the hall alone is one level: its ledge joins it (2.8 m up, in the main floor's band), and a square meter of shelf 3.2 m up makes no level of its own",
            alone.Levels.Length == 1 && alone.Levels[0] == 0 && allOne && alone.LevelOf(3.2) == 0 && alone.LevelOf(40) == 0, Floats(alone.Levels));
        float[] aw = alone.Walls.ToArray();
        bool wallsOne = aw.Length == 7 * 6;
        for (int i = 0; i + 6 <= aw.Length; i += 6) if (aw[i + 5] != 0) wallsOne = false;
        Check("...its seven walls on that level, where the hall stands", wallsOne && HasWall(aw, 6, 195, -5, 195, 5, 0) && HasWall(aw, 6, 205, -5, 205, 5, 2.8f) && HasWall(aw, 6, 220, -1, 220, 1, 0),
            (aw.Length / 6).ToString());

        one.Add(RoomOf(0x00090101u, false, 0, 260, 0, 6, 0));          // a box a level up, off to the east
        DungeonMap twoUp = DungeonMap.Build(0x0009, one, both, true);
        float[] tw = twoUp.Walls.ToArray();
        MapFloor ledge = null, shelf = null, hallFloor = null;
        foreach (MapFloor f in twoUp.Floors)
        {
            if (f.Room != 0x0100) continue;
            if (f.Z == 2.8f) ledge = f; else if (f.Z == 3.2f) shelf = f; else hallFloor = f;
        }
        Check("with a room six meters up: two levels; the hall's floor and its ledge on the lower, the shelf's top (in the upper band now) on the upper",
            twoUp.Levels.Length == 2 && twoUp.Levels[0] == 0 && twoUp.Levels[1] == 6 && hallFloor != null && hallFloor.Level == 0 && ledge != null && ledge.Level == 0
            && shelf != null && shelf.Level == 1 && FloorOf(twoUp, 0x0101).Level == 1, Floats(twoUp.Levels));
        Check("...the wall on the ledge stays with the ledge, on the lower level, though by its foot alone it would be on the upper", WallOn(tw, 205, -5, 205, 5) == 0
            && HasWall(tw, 6, 205, -5, 205, 5, 2.8f) && twoUp.LevelOf(2.8 + 0.5) == 1);
        Check("...a wall with no floor beside it goes by its foot; the upper room's walls are on the upper level", WallOn(tw, 220, -1, 220, 1) == 0 && WallOn(tw, 255, -5, 265, -5) == 1);

        // The main floor is where the most floor is, not the most rooms: one box (100 square meters) at 0,
        // two pits (36 each) at 6, and a pit at 3, halfway. Halfway joins the main floor's side.
        List<CellInfo> halves = new List<CellInfo>();
        halves.Add(RoomOf(0x000A0100u, false, 0, 0, 0, 0, 0));
        halves.Add(RoomOf(0x000A0101u, false, 9, 20, 0, 6, 0));
        halves.Add(RoomOf(0x000A0102u, false, 9, 40, 0, 6, 0));
        halves.Add(RoomOf(0x000A0103u, false, 9, 60, 0, 3, 0));
        DungeonMap hv = DungeonMap.Build(0x000A, halves, source, true);
        Check("the main floor goes by how much floor there is: the pit halfway up joins the box's level, the lower one", hv.Levels.Length == 2 && hv.Levels[0] == 0 && hv.Levels[1] == 6
            && FloorOf(hv, 0x0103).Level == 0 && FloorOf(hv, 0x0101).Level == 1 && hv.LevelOf(3.0) == 0 && hv.LevelOf(3.01) == 1, Floats(hv.Levels));
        halves.Add(RoomOf(0x000A0104u, false, 9, 80, 0, 6, 0));
        halves.Add(RoomOf(0x000A0105u, false, 9, 100, 0, 6, 0));         // now 144 square meters at 6: that is the main floor
        hv = DungeonMap.Build(0x000A, halves, source, true);
        Check("...with more floor up there than down here, the pit halfway joins the upper level", hv.Levels.Length == 2 && FloorOf(hv, 0x0103).Level == 1 && hv.LevelOf(3.0) == 1
            && hv.LevelOf(2.99) == 0, Floats(hv.Levels));

        // The game's bigger rooms are several pieces on one spot. A piece with no opening to any other room is
        // one nobody can be in: it is left out where it stands on the spot of a room that has an opening.
        List<CellInfo> pieces = new List<CellInfo>();
        pieces.Add(CellInfo.Parse(MapFixture.Room(0x000D0100u, false, 0x123, 0, 50, 50, 0, 0, 0x0101)));
        pieces.Add(CellInfo.Parse(MapFixture.Room(0x000D0101u, false, 0x123, 9, 50, 50, 0, 0, 0x0100, 0xFFFF)));
        pieces.Add(CellInfo.Parse(MapFixture.Room(0x000D0102u, false, 0x123, 0, 50, 50, 0, 0)));        // closed all round, on their spot
        pieces.Add(CellInfo.Parse(MapFixture.Room(0x000D0103u, false, 0x123, 0, 52, 47, 2, 0)));        // the same, a little off: still their spot
        pieces.Add(CellInfo.Parse(MapFixture.Room(0x000D0104u, false, 0x123, 0, 50, 50, 6, 0)));        // closed all round, a level up: a room of its own
        pieces.Add(CellInfo.Parse(MapFixture.Room(0x000D0105u, false, 0x123, 0, 80, 50, 0, 0)));        // closed all round, somewhere else: one too
        pieces.Add(CellInfo.Parse(MapFixture.Room(0x000D0106u, false, 0x123, 0, 54, 50, 0, 0)));        // four meters off: no longer their spot
        pieces.Add(CellInfo.Parse(MapFixture.Room(0x000D0107u, true, 0x123, 0, 80, 50, 0, 0, 0x0105)));  // (a building's room is no room of the dungeon: its spot doesn't count)
        pieces.Add(CellInfo.Parse(MapFixture.Room(0x000D0108u, false, 0x123, 0, 50, 58, 0, 0)));        // closed all round, eight meters north: a room of its own
        DungeonMap pm = DungeonMap.Build(0x000D, pieces, source, true);
        Check("a closed-off piece on the spot of a room with an opening is left out, and counted", pm.Rooms == 9 && pm.Sealed == 2 && pm.Outside == 1 && FloorOf(pm, 0x0102) == null
            && FloorOf(pm, 0x0103) == null && FloorOf(pm, 0x0100) != null && FloorOf(pm, 0x0101) != null, pm.Rooms + " " + pm.Sealed + " " + pm.Outside);
        Check("...a closed-off room that stands by itself is a room: a level up, somewhere else, four meters off to the east, eight to the north", FloorOf(pm, 0x0104) != null
            && FloorOf(pm, 0x0105) != null && FloorOf(pm, 0x0106) != null && FloorOf(pm, 0x0108) != null && pm.Shaped == 6 && DungeonMap.SpotAcross == 4f && DungeonMap.SpotHeight == 3f);
        DungeonMap pmAll = DungeonMap.Build(0x000D, pieces, source, false);
        Check("...asked for every room, the building's room counts as one with an opening: the closed-off room on its spot goes too", pmAll.Sealed == 3 && FloorOf(pmAll, 0x0105) == null
            && FloorOf(pmAll, 0x0107) != null);

        // a shape that reads but has no floor in it (walls and a ceiling, say) is drawn as the square too
        RoomShape bare = new RoomShape();
        bare.Walls = new float[] { -5, -5, 5, -5, 0, -1 };
        DungeonMap.ShapeSource someBare = delegate(int env, int shape) { return shape == 3 ? bare : source(env, shape); };
        List<CellInfo> bareRooms = new List<CellInfo>();
        bareRooms.Add(RoomOf(0x000F0100u, false, 3, 10, 10, 0, 0));
        bareRooms.Add(RoomOf(0x000F0101u, false, 0, 30, 10, 0, 0));
        DungeonMap bm = DungeonMap.Build(0x000F, bareRooms, someBare, true);
        Check("a shape with no floor in it: its room is the plain square, and counted as one", bm.Squares == 1 && bm.Shaped == 1 && FloorOf(bm, 0x0100) != null && FloorOf(bm, 0x0100).Plain
            && SameFloats(FloorOf(bm, 0x0100).Points, 5, 5, 15, 5, 15, 15, 5, 15) && !FloorOf(bm, 0x0101).Plain && bm.Walls.Count == 3 * 6, bm.Squares + " " + bm.Shaped + " " + bm.Walls.Count);

        // a wall with no floor beside it goes by its own foot, on whatever level that is: the hall a level up
        List<CellInfo> upper = new List<CellInfo>();
        upper.Add(RoomOf(0x00100100u, false, 0, 0, 0, 0, 0));
        upper.Add(RoomOf(0x00100101u, false, 0, 20, 0, 0, 0));
        upper.Add(RoomOf(0x00100102u, false, 0, 40, 0, 0, 0));
        upper.Add(CellInfo.Parse(MapFixture.Room(0x00100103u, false, 0x500, 2, 200, 0, 6, 0)));
        DungeonMap um = DungeonMap.Build(0x0010, upper, both, true);
        float[] uw = um.Walls.ToArray();
        Check("the hall a level up: its wall with no floor beside it is on the upper level, by its foot", um.Levels.Length == 2 && um.Levels[0] == 0 && um.Levels[1] == 6
            && WallOn(uw, 220, -1, 220, 1) == 1 && HasWall(uw, 6, 220, -1, 220, 1, 6) && WallOn(uw, 195, -5, 195, 5) == 1 && WallOn(uw, -5, -5, 5, -5) == 0, Floats(um.Levels));

        // A band's level is at the height of its largest floor, which need not be the band's middle. A height
        // belongs to its band's level even where another level's height is nearer.
        List<CellInfo> off = new List<CellInfo>();
        off.Add(RoomOf(0x000E0100u, false, 0, 0, 0, 0, 0));
        off.Add(RoomOf(0x000E0101u, false, 0, 20, 0, 8.5f, 0));
        off.Add(RoomOf(0x000E0102u, false, 9, 40, 0, 4, 0));
        DungeonMap om = DungeonMap.Build(0x000E, off, source, true);
        Check("a level away from its band's middle: four meters up is the upper band's, though the lower level's height is nearer", om.Levels.Length == 2 && om.Levels[0] == 0
            && om.Levels[1] == 8.5f && om.LevelOf(4.0) == 1 && FloorOf(om, 0x0102).Level == 1 && om.LevelOf(2.9) == 0, Floats(om.Levels));

        // a height with little floor makes no level even in a band of its own: a pit's worth (36) does, a ramp doesn't
        List<CellInfo> thin = new List<CellInfo>();
        thin.Add(RoomOf(0x000B0100u, false, 0, 0, 0, 0, 0));
        thin.Add(RoomOf(0x000B0101u, false, 7, 20, 0, 9, 0));           // the ramp: its middle at 6
        DungeonMap th = DungeonMap.Build(0x000B, thin, source, true);
        Check("a slope makes no level, it joins the nearest: the box's", th.Levels.Length == 1 && th.Levels[0] == 0 && FloorOf(th, 0x0101).Level == 0 && !FloorOf(th, 0x0101).Flat
            && FloorOf(th, 0x0100).Flat, Floats(th.Levels));
        List<CellInfo> slopes = new List<CellInfo>();
        slopes.Add(RoomOf(0x000C0100u, false, 7, 0, 0, 0, 0));
        slopes.Add(RoomOf(0x000C0101u, false, 7, 20, 0, 12, 0));
        DungeonMap sl = DungeonMap.Build(0x000C, slopes, source, true);
        Check("a map of nothing but slopes: then they count, and make its levels", sl.Levels.Length == 2 && sl.Levels[0] == -3 && sl.Levels[1] == 9, Floats(sl.Levels));
    }

    // ============================================================================================
    static void MapSourceTests()
    {
        section = "map: finding the game's files";
        Check("a folder as typed or as a registry has it: quotes and spaces off, no slash at its end", MapSource.Clean("  \"C:\\Turbine\\Asheron's Call\\\"  ") == "C:\\Turbine\\Asheron's Call"
            && MapSource.Clean("/a/b/") == "/a/b" && MapSource.Clean("/a/b") == "/a/b" && MapSource.Clean(null) == "" && MapSource.Clean("   ") == "" && MapSource.Clean("\"\"") == "",
            MapSource.Clean("  \"C:\\Turbine\\Asheron's Call\\\"  "));
        Check("...a file's name at its end taken off: one of the data files, or the game itself", MapSource.Clean("C:\\AC\\client_portal.dat") == "C:\\AC"
            && MapSource.Clean("C:\\AC\\ACCLIENT.EXE") == "C:\\AC" && MapSource.Clean("/x/y/client_cell_1.dat") == "/x/y" && MapSource.Clean("client_cell_1.dat") == "",
            MapSource.Clean("C:\\AC\\client_portal.dat"));
        Check("...a drive's own folder stays whole", MapSource.Clean("C:\\") == "C:\\");
        string nowhere = Path.Combine(tmpDir, "nowhere");
        Check("of several folders, the first that has the cell file", MapSource.Find(new string[] { null, "", "   ", nowhere, mapWith, mapWithout }) == mapWith
            && MapSource.Find(new string[] { mapWithout, mapWith }) == mapWithout && MapSource.Find(new string[] { nowhere }) == "" && MapSource.Find(null) == ""
            && MapSource.Find(new string[0]) == "");
        Check("...given as one of the files in it, or in quotes", MapSource.Find(new string[] { Path.Combine(mapWith, "client_portal.dat") }) == mapWith
            && MapSource.Find(new string[] { "\"" + mapWith + Path.DirectorySeparatorChar + "\"" }) == mapWith);
        Check("...and a name that is no folder's is passed over", MapSource.Find(new string[] { "a\0b", "<>|?*", mapWith }) == mapWith);
        Check("the two files' names", MapSource.CellName == "client_cell_1.dat" && MapSource.PortalName == "client_portal.dat");

        section = "map: the game's files";
        byte[] cellBytes = File.ReadAllBytes(Path.Combine(mapWith, MapSource.CellName)), portalBytes = File.ReadAllBytes(Path.Combine(mapWith, MapSource.PortalName));
        MapSource src = new MapSource();
        Check("nothing open yet", !src.IsOpen && src.Land == null && src.Folder == "" && src.Why == "" && !src.Loading && src.Dungeon(7) == null && src.RoomKind(0x00070100u) == 0
            && src.Check() == "The game's files aren't open: not found.");
        Check("a folder without the files: not opened, and why", !src.Open(nowhere) && !src.IsOpen && src.Why.StartsWith("can't read client_cell_1.dat in " + nowhere + " (", StringComparison.Ordinal), src.Why);
        Check("no folder", !src.Open("") && src.Why == "the game's files were not found" && !src.Open(null) && src.Check() == "The game's files aren't open: the game's files were not found.");
        int serial = src.Serial;
        Check("a folder with both files", src.Open(mapWith) && src.IsOpen && src.HasPortal && src.Folder == mapWith && src.Why == "" && src.Serial > serial && src.Land == null);
        src.BeginLand(false);
        Check("the land, read on the spot", src.Land != null && src.Painter != null && !src.Loading && src.Percent == 100 && src.Land.Blocks == 12 && src.Land.HeightsRead && src.Why == "");
        LandData first = src.Land;
        serial = src.Serial;
        src.BeginLand(false);
        src.BeginLand(true);
        Check("...is read once", ReferenceEquals(src.Land, first) && !src.Loading && src.Serial == serial && !src.Poll());

        Check("which map a room belongs on: a dungeon's, a building's (the land's), and the cellar under the building", src.RoomKind(0x00070100u) == 1 && src.RoomKind(0x40300100u) == 2
            && src.RoomKind(0x40300101u) == 2 && src.RoomKind(0x40300102u) == 1);
        Check("...and what the file can't say: no such room, a place out of doors, bytes that are no room", src.RoomKind(0x00079999u) == 0 && src.RoomKind(0x2030001Au) == 0
            && src.RoomKind(0x0102010Eu) == 0 && src.RoomKind(0x00070100u) == 1 && src.RoomKind(0x00079999u) == 0);

        DungeonMap tn = src.Dungeon(0x0007);
        Check("a dungeon's map from the files: the Town Network's 59 rooms on two levels, each from its shape", tn != null && tn.Rooms == 59 && tn.Shaped == 59 && tn.Squares == 0
            && tn.Outside == 0 && tn.Levels.Length == 2 && tn.Levels[0] == -6 && tn.Levels[1] == 0 && tn.Floors.Count == 59, tn == null ? "none" : tn.Rooms + " " + tn.Shaped + " " + tn.Floors.Count);
        Check("...asked for again: the same map", ReferenceEquals(src.Dungeon(0x0007), tn));
        DungeonMap mine = src.Dungeon(0x0102);
        Check("the mine: 13 rooms (bytes that are no room passed over), three of them squares for want of a shape", mine != null && mine.Rooms == 13 && mine.Shaped == 10 && mine.Squares == 3
            && FloorOf(mine, 0x010A).Plain && FloorOf(mine, 0x010B).Plain && FloorOf(mine, 0x010C).Plain && !FloorOf(mine, 0x010D).Plain && !FloorOf(mine, 0x010F).Plain
            && FloorOf(mine, 0x010E) == null, mine == null ? "none" : mine.Rooms + " " + mine.Shaped + " " + mine.Squares);
        Check("...and which shapes' files didn't read: the one that breaks off, the one that isn't there", src.ShapeProblems.Count == 2 && src.ShapeProblems.ContainsKey(MapFixture.BrokenFile)
            && src.ShapeProblems[MapFixture.NoSuchFile] == "no such file", src.ShapeProblems.Count.ToString());
        DungeonMap cellar = src.Dungeon(0x4030);
        Check("a landblock with a building and a cellar: the cellar alone", cellar != null && cellar.Rooms == 3 && cellar.Outside == 2 && cellar.Floors.Count == 1 && cellar.Floors[0].Room == 0x0102
            && cellar.Floors[0].Z == 4);
        DungeonMap empty = src.Dungeon(0x0103);
        Check("a landblock without rooms: an empty map, not none", empty != null && empty.Empty && src.RoomsWhy == "");
        src.Dungeon(0x0150); src.Dungeon(0x0001); src.Dungeon(0x0002);
        DungeonMap two = src.Dungeon(0x0002);
        src.Dungeon(0x0003);
        Check("the last six maps are kept: the first is made anew, a late one is the same", !ReferenceEquals(src.Dungeon(0x0007), tn) && ReferenceEquals(src.Dungeon(0x0002), two));

        Check("/wp map check: every shapes' file read, and said how it went", src.Check() == "Rooms' shapes: 1 of 3 files read whole, 5 shapes, 5 floors. "
            + "The first that didn't: 0x0D000200: a record ends before what it says it holds. Land: 12 landblocks, 2 buildings, heights from the game's table. "
            + "The buildings' models: 2 of 2 read whole, 2 with their outline.", src.Check());

        {
            // a portal file without the wall's model: its building is a square, and the check says so
            string noWall = Path.Combine(tmpDir, "game-no-wall");
            Directory.CreateDirectory(noWall);
            File.WriteAllBytes(Path.Combine(noWall, "client_cell_1.dat"), MapFixture.CellFile(61));
            File.WriteAllBytes(Path.Combine(noWall, "client_portal.dat"), MapFixture.PortalFile(61, false));
            MapSource part = new MapSource();
            part.Open(noWall);
            part.BeginLand(false);
            string said = part.Check();
            Check("/wp map check: a model not there, the rest drawn as squares, and the first that didn't read", said.EndsWith(" The buildings' models: 1 of 2 read whole, 1 with their outline "
                + "(the rest are drawn as squares). The first model that didn't read whole: 0x01000A04: no such model.") && part.Land.BuildingShape[1] == ModelShape.Square, said);
            part.Dispose();
        }

        // the cell file alone
        serial = src.Serial;
        Check("another folder: the first one's land and maps are let go", src.Open(mapWithout) && src.Land == null && src.Painter == null && src.Serial > serial && !src.HasPortal
            && src.Folder == mapWithout && src.ShapeProblems.Count == 0);
        src.BeginLand(false);
        tn = src.Dungeon(0x0007);
        Check("without the second file: the land with heights at two meters a step, every room a square", src.Land != null && !src.Land.HeightsRead && src.Land.Blocks == 12
            && tn != null && tn.Squares == 59 && tn.Shaped == 0 && tn.Levels.Length == 2 && src.RoomKind(0x00070100u) == 1 && src.RoomKind(0x40300100u) == 2);
        Check("...and /wp map check says which file is missing", src.Check() == "Found client_cell_1.dat in " + mapWithout + ", but not client_portal.dat: the land draws, dungeon rooms are plain squares.",
            src.Check());

        // a cell file with rooms and no land; one that is no data file
        string noLand = Path.Combine(tmpDir, "game-no-land"), junk = Path.Combine(tmpDir, "game-junk");
        Directory.CreateDirectory(noLand);
        Directory.CreateDirectory(junk);
        MapFixture.DatBuilder rooms = new MapFixture.DatBuilder();
        rooms.Put(0x00070100u, MapFixture.Room(0x00070100u, false, 1, 0, 5, 5, 0, 0));
        File.WriteAllBytes(Path.Combine(noLand, MapSource.CellName), rooms.Build());
        File.WriteAllBytes(Path.Combine(junk, MapSource.CellName), new byte[5000]);
        Check("a cell file that is no data file: not opened, and why", !src.Open(junk) && !src.IsOpen && src.Why.StartsWith("can't read client_cell_1.dat in " + junk + " (not a game data file", StringComparison.Ordinal)
            && src.Land == null, src.Why);
        Check("a cell file with no land in it: opened", src.Open(noLand) && src.IsOpen);
        src.BeginLand(false);
        Check("...no land comes of it, and why; its rooms still do", src.Land == null && src.Why == "client_cell_1.dat has no land in it" && !src.Loading && src.Dungeon(7) != null
            && src.Dungeon(7).Rooms == 1, src.Why);

        // in a thread of its own, as in the game
        section = "map: the land read in its own thread";
        src.Open(mapWith);
        serial = src.Serial;
        src.BeginLand(true);
        bool polled = false;
        for (int i = 0; i < 2000 && !polled; i++) { polled = src.Poll(); if (!polled) Thread.Sleep(5); }
        Check("the land comes with a later look, and counts as a change (the picture is drawn anew for it)", polled && src.Land != null && src.Land.Blocks == 12 && src.Painter != null
            && !src.Loading && src.Percent == 100 && !src.Poll() && src.Serial > serial, (src.Serial - serial).ToString());

        // held at the last block: how far it has come stays under a hundred until the land is really there
        ManualResetEvent lastStep = new ManualResetEvent(false), goOn = new ManualResetEvent(false);
        src.Open(mapWith);
        src.LoadStep = delegate(int done) { if (done >= 100) { lastStep.Set(); goOn.WaitOne(20000); } };
        src.BeginLand(true);
        bool atEnd = lastStep.WaitOne(20000);
        Check("at the last block of the land: still reading, and under a hundred", atEnd && src.Loading && src.Land == null && src.Percent < 100 && !src.Poll(), src.Percent.ToString());
        goOn.Set();
        for (int i = 0; i < 4000 && src.Land == null; i++) { src.Poll(); if (src.Land == null) Thread.Sleep(5); }
        src.LoadStep = null;
        Check("...and a hundred once it is there", src.Land != null && !src.Loading && src.Percent == 100, src.Percent.ToString());

        // the folder is changed while the first one's land is still being read
        ManualResetEvent entered = new ManualResetEvent(false), go = new ManualResetEvent(false);
        int told = 0;
        src.Open(mapWith);
        src.LoadStep = delegate(int done) { if (Interlocked.Increment(ref told) == 1) { entered.Set(); go.WaitOne(20000); } };
        src.BeginLand(true);
        bool reached = entered.WaitOne(20000);
        Check("while it is read: no land yet, and it says so", reached && src.Loading && src.Land == null && !src.Poll() && src.Percent < 100);
        src.BeginLand(true);                                         // (asked again meanwhile: one reading is enough)
        src.Open(mapWithout);
        Check("another folder is opened meanwhile", src.IsOpen && src.Folder == mapWithout && src.Loading);
        go.Set();
        for (int i = 0; i < 4000 && src.Loading; i++) Thread.Sleep(5);
        Check("what the thread brings for the folder before is dropped", !src.Loading && !src.Poll() && src.Land == null && src.Painter == null && src.Why == "");
        src.LoadStep = null;
        src.BeginLand(false);
        Check("...and the land of the new folder is read", src.Land != null && !src.Land.HeightsRead && src.Folder == mapWithout);

        src.SetLand(null);
        Check("for the tests: land put in by hand, or taken out", src.Land == null && src.Painter == null);
        LandData made = new LandData();
        serial = src.Serial;
        src.SetLand(made);
        Check("...with its painter", ReferenceEquals(src.Land, made) && src.Painter != null && src.Serial == serial + 1);

        // another folder whose file knows nothing of that room: closing lets go of what the rooms were found to be
        string others = Path.Combine(tmpDir, "game-other-rooms");
        Directory.CreateDirectory(others);
        MapFixture.DatBuilder otherRooms = new MapFixture.DatBuilder();
        otherRooms.Put(0x00090100u, MapFixture.Room(0x00090100u, false, 1, 0, 5, 5, 0, 0));
        File.WriteAllBytes(Path.Combine(others, MapSource.CellName), otherRooms.Build());
        src.Open(mapWith);
        Check("a room's kind is found in the file that is open", src.RoomKind(0x00070100u) == 1 && src.RoomKind(0x00090100u) == 0);
        src.Open(others);
        Check("...and is found again in the next folder's file, not kept from the one before", src.RoomKind(0x00070100u) == 0 && src.RoomKind(0x00090100u) == 1,
            src.RoomKind(0x00070100u) + " " + src.RoomKind(0x00090100u));

        src.Dispose();
        Check("closed: nothing open, no land", !src.IsOpen && src.Land == null && src.Folder == "" && src.Dungeon(7) == null && src.RoomKind(0x00070100u) == 0);
        src.Dispose();
        Check("the files are as they were, and alone in their folder", SameBytes(File.ReadAllBytes(Path.Combine(mapWith, MapSource.CellName)), cellBytes)
            && SameBytes(File.ReadAllBytes(Path.Combine(mapWith, MapSource.PortalName)), portalBytes) && Directory.GetFiles(mapWith).Length == 2 && Directory.GetFiles(mapWithout).Length == 1
            && Directory.GetDirectories(mapWith).Length == 0);
        Check("the most that is read of one record", MapSource.MostRoom == 1024 * 1024 && MapSource.MostShapes == 32 * 1024 * 1024);
    }
}
