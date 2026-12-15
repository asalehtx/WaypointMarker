// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// MapFixture.cs - small files laid out like the game's two data files, made here from nothing, for the map's
// tests (1.16): a tree of records in chains of blocks, a few landblocks, buildings, rooms, the rooms' shapes
// and the table of heights. They hold a made-up world (the one of RouteTests.cs: Westham, Eastwick, the bay,
// the Town Network, a mine), and nothing of the game's own.
// Part of the test program in Tests.cs, and of the simulation in DecalSim.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

/// <summary>Bytes written one number after another, the way the game's files have them (low byte first).</summary>
sealed class ByteWriter
{
    readonly MemoryStream s = new MemoryStream();

    public int At { get { return (int)s.Length; } }
    public ByteWriter U8(int v) { s.WriteByte((byte)v); return this; }
    public ByteWriter U16(int v) { s.WriteByte((byte)v); s.WriteByte((byte)(v >> 8)); return this; }
    public ByteWriter U32(uint v) { byte[] b = BitConverter.GetBytes(v); s.Write(b, 0, 4); return this; }
    public ByteWriter I32(int v) { byte[] b = BitConverter.GetBytes(v); s.Write(b, 0, 4); return this; }
    public ByteWriter F32(float v) { byte[] b = BitConverter.GetBytes(v); s.Write(b, 0, 4); return this; }
    public ByteWriter Raw(byte[] b) { s.Write(b, 0, b.Length); return this; }
    public ByteWriter Zero(int n) { for (int i = 0; i < n; i++) s.WriteByte(0); return this; }
    public ByteWriter Align() { while ((s.Length & 3) != 0) s.WriteByte(0); return this; }
    /// <summary>A count packed as the game packs it: one byte under 0x80, two under 0x4000, else four.</summary>
    public ByteWriter Packed(uint v)
    {
        if (v < 0x80) return U8((int)v);
        if (v < 0x4000) return U8((int)(0x80 | (v >> 8))).U8((int)(v & 0xFF));
        return U8((int)(0xC0 | ((v >> 24) & 0x3F))).U8((int)((v >> 16) & 0xFF)).U16((int)(v & 0xFFFF));
    }
    public byte[] Done() { return s.ToArray(); }
}

static class MapFixture
{
    // ================================================================== the container

    /// <summary>
    /// Builds a data file: a header at 0x140, every record a chain of blocks (the blocks of one record are
    /// not next to each other, and not in rising order), and the tree of records, as many to a node as asked.
    /// </summary>
    public sealed class DatBuilder
    {
        public int BlockSize = 256;
        /// <summary>Records a node of the tree holds. The game's files have 61; fewer gives a deep tree from few records.</summary>
        public int PerNode = 61;
        public const int First = 1024;
        readonly SortedDictionary<uint, byte[]> records = new SortedDictionary<uint, byte[]>();
        readonly List<byte[]> blocks = new List<byte[]>();
        /// <summary>Where each record's first block came to stand, after Build.</summary>
        public readonly Dictionary<uint, uint> Where = new Dictionary<uint, uint>();
        /// <summary>Where the tree's root came to stand, and how many nodes and levels the tree has.</summary>
        public uint Root;
        public int Nodes, Depth;

        public void Put(uint id, byte[] data) { records[id] = data; }
        public int Count { get { return records.Count; } }
        public IEnumerable<uint> Ids { get { return records.Keys; } }
        public byte[] Get(uint id) { return records[id]; }

        // Blocks are handed out in groups of seven, the last of a group first: a chain runs backward through a
        // group and forward from group to group.
        uint Address(int index) { return (uint)(First + ((index / 7) * 7 + (6 - index % 7)) * BlockSize); }

        uint Chain(byte[] data)
        {
            int payload = BlockSize - 4;
            int n = Math.Max(1, (data.Length + payload - 1) / payload);
            int first = blocks.Count;
            for (int k = 0; k < n; k++) blocks.Add(null);
            for (int k = 0; k < n; k++)
            {
                byte[] b = new byte[BlockSize];
                uint next = k + 1 < n ? Address(first + k + 1) : 0;
                BitConverter.GetBytes(next).CopyTo(b, 0);
                int from = k * payload, count = Math.Min(payload, data.Length - from);
                if (count > 0) Buffer.BlockCopy(data, from, b, 4, count);
                blocks[first + k] = b;
            }
            return Address(first);
        }

        struct Entry { public uint Id, Offset, Size; }

        uint Tree(List<Entry> all, int from, int to, int depth)
        {
            int n = to - from;
            byte[] node = new byte[DatFileLayout.NodeSize];
            Nodes++;
            if (depth + 1 > Depth) Depth = depth + 1;
            if (n <= PerNode)
            {
                BitConverter.GetBytes((uint)n).CopyTo(node, DatFileLayout.Branches * 4);
                for (int i = 0; i < n; i++) Put(node, i, all[from + i]);
                return Chain(node);
            }
            int k = Math.Min(PerNode, (n - 1) / 2);         // records in this node; one more branch than that, none of them empty
            int rest = n - k, at = from;
            BitConverter.GetBytes((uint)k).CopyTo(node, DatFileLayout.Branches * 4);
            for (int i = 0; i <= k; i++)
            {
                int size = rest / (k + 1) + (i < rest % (k + 1) ? 1 : 0);
                BitConverter.GetBytes(Tree(all, at, at + size, depth + 1)).CopyTo(node, i * 4);
                at += size;
                if (i < k) Put(node, i, all[at++]);
            }
            return Chain(node);
        }

        static void Put(byte[] node, int i, Entry e)
        {
            int at = DatFileLayout.Branches * 4 + 4 + i * DatFileLayout.EntrySize;
            BitConverter.GetBytes(0x00020000u).CopyTo(node, at);            // (flags: not looked at)
            BitConverter.GetBytes(e.Id).CopyTo(node, at + 4);
            BitConverter.GetBytes(e.Offset).CopyTo(node, at + 8);
            BitConverter.GetBytes(e.Size).CopyTo(node, at + 12);
            BitConverter.GetBytes(0x5F000000u).CopyTo(node, at + 16);       // (a date)
            BitConverter.GetBytes(1u).CopyTo(node, at + 20);                // (how often it was changed)
        }

        public byte[] Build()
        {
            blocks.Clear();
            Where.Clear();
            Nodes = Depth = 0;
            List<Entry> all = new List<Entry>();
            foreach (KeyValuePair<uint, byte[]> kv in records)
            {
                Entry e;
                e.Id = kv.Key;
                e.Size = (uint)kv.Value.Length;
                e.Offset = Chain(kv.Value);
                Where[e.Id] = e.Offset;
                all.Add(e);
            }
            Root = Tree(all, 0, all.Count, 0);
            while (blocks.Count % 7 != 0) blocks.Add(null);
            byte[] file = new byte[First + blocks.Count * BlockSize];
            for (int i = 0; i < blocks.Count; i++)
                if (blocks[i] != null) Buffer.BlockCopy(blocks[i], 0, file, (int)Address(i), BlockSize);
            int h = DatFileLayout.HeaderAt;
            BitConverter.GetBytes(0x00005442u).CopyTo(file, h);             // "BT"
            BitConverter.GetBytes((uint)BlockSize).CopyTo(file, h + 4);
            BitConverter.GetBytes((uint)file.Length).CopyTo(file, h + 8);
            BitConverter.GetBytes(1u).CopyTo(file, h + 12);
            BitConverter.GetBytes(Root).CopyTo(file, h + 32);
            return file;
        }
    }

    /// <summary>The file's layout by the numbers, said again here: the tests must not take them from the code they test.</summary>
    public static class DatFileLayout
    {
        public const int HeaderAt = 0x140, Branches = 62, EntrySize = 24, NodeSize = 62 * 4 + 4 + 61 * 24;
    }

    // ================================================================== the land

    public delegate int CornerValue(int vx, int vy);

    /// <summary>A landblock: 81 corners, each a kind of ground (0-31), whether a road runs through it, and a height (0-255).</summary>
    public static byte[] Landblock(uint id, CornerValue ground, CornerValue road, CornerValue height)
    {
        ByteWriter w = new ByteWriter();
        w.U32(id).U32(1);
        for (int vx = 0; vx < 9; vx++)
            for (int vy = 0; vy < 9; vy++)                  // column by column
                w.U16((ground(vx, vy) << 2) | (road(vx, vy) != 0 ? 1 : 0) | (5 << 11));     // (the top bits: which trees grow there)
        for (int vx = 0; vx < 9; vx++)
            for (int vy = 0; vy < 9; vy++)
                w.U8(height(vx, vy));
        w.U8(0);
        return w.Done();
    }

    /// <summary>What stands on a landblock: how many rooms it has, things (each 32 bytes here), and buildings: x, y, z, turn in degrees.</summary>
    public static byte[] LandblockInfo(uint id, int rooms, int things, params float[] buildings)
    {
        return LandblockInfoOf(id, rooms, things, null, buildings);
    }

    /// <summary>The same, with each building's model said (null: 0x01000A00 and on, four apart: Eastwick's house and wall).</summary>
    public static byte[] LandblockInfoOf(uint id, int rooms, int things, uint[] models, params float[] buildings)
    {
        ByteWriter w = new ByteWriter();
        w.U32(id).U32((uint)rooms).U32((uint)things);
        for (int i = 0; i < things; i++) w.U32(0x02000100u + (uint)i).F32(10 + i).F32(20).F32(0).F32(1).F32(0).F32(0).F32(0);
        w.U16(buildings.Length / 4).U16(0);
        for (int i = 0; i + 4 <= buildings.Length; i += 4)
        {
            double half = buildings[i + 3] * Math.PI / 360.0;
            w.U32(models != null ? models[i / 4] : 0x01000A00u + (uint)i);
            w.F32(buildings[i]).F32(buildings[i + 1]).F32(buildings[i + 2]);
            w.F32((float)Math.Cos(half)).F32(0).F32(0).F32((float)Math.Sin(half));
            w.U32(2);                                       // (how many parts its inside is cut into)
            // its doors: one with three rooms seen through it (an odd count: the reader has to step to the next four bytes), one with none
            w.U32(2);
            w.U16(3).U16(0x0100).U16(0).U16(3).U16(0x0100).U16(0x0101).U16(0x0102).Align();
            w.U16(1).U16(0x0101).U16(7).U16(0).Align();
        }
        return w.Done();
    }

    /// <summary>A room: where it stands in its landblock, its turn in degrees, the file and number of its shape, the rooms its doors lead to.</summary>
    public static byte[] Room(uint id, bool seenOutside, int env, int shape, float x, float y, float z, double degrees, params int[] others)
    {
        ByteWriter w = new ByteWriter();
        double half = degrees * Math.PI / 360.0;
        uint flags = (seenOutside ? 1u : 0u) | 2u | 8u;     // with things standing in it, and a lock on it: both come after what the map reads
        w.U32(id).U32(flags).U32(id);
        w.U8(3).U8(others.Length).U16(2);                   // three pictures, the doors, two rooms seen from here
        w.U16(0x0801).U16(0x0802).U16(0x0803);
        w.U16(env).U16(shape);
        w.F32(x).F32(y).F32(z);
        w.F32((float)Math.Cos(half)).F32(0).F32(0).F32((float)Math.Sin(half));
        for (int i = 0; i < others.Length; i++) w.U16(0).U16(5).U16(others[i]).U16(0);
        w.U16(0x0100).U16(0x0101);
        w.U32(1).U32(0x02000200u).F32(1).F32(1).F32(0).F32(1).F32(0).F32(0).F32(0);
        w.U32(0x7A000001u);
        return w.Done();
    }

    /// <summary>The world's own record of the portal file: its name, eight numbers about the land, the 256 heights.</summary>
    public static byte[] Region(string name, float[] heights)
    {
        ByteWriter w = new ByteWriter();
        w.U32(0x13000000u).U32(1).U32(1);
        byte[] n = Encoding.ASCII.GetBytes(name);
        w.U16(n.Length).Raw(n).Align();
        w.I32(255).I32(255).F32(24).I32(8).I32(1).F32(200).F32(1000).F32(5);
        for (int i = 0; i < 256; i++) w.F32(heights[i]);
        w.U32(0x21).F32(0.5f).Zero(40);                     // (what comes after: the hours of the day, the sky ...)
        return w.Done();
    }

    public static float[] Heights()
    {
        float[] h = new float[256];
        for (int i = 0; i < 256; i++) h[i] = i * 2f;
        return h;
    }

    // ================================================================== rooms' shapes

    // The names of a shape's tree nodes, as the file has them (four letters, last first).
    const uint Port = 0x504F5254, Leaf = 0x4C454146, BPnn = 0x42506E6E, BPIn = 0x4250496E, BpIN = 0x4270494E,
               BpnN = 0x42706E4E, BPIN = 0x4250494E, BPnN = 0x42506E4E;
    // ...and the three that have no branches under them: BpIn, and at a branch's end BPOL (in the tree of what
    // is drawn) and BPFL (in the tree of rooms).
    const uint BpInEnd = 0x4270496E, BPOL = 0x42504F4C, BPFL = 0x4250464C;

    static void Plane(ByteWriter w) { w.F32(0).F32(0).F32(1).F32(-2); }
    static void Ball(ByteWriter w) { w.F32(0).F32(0).F32(2).F32(8); }

    /// <summary>The tree that says which room a spot is in: every kind of node that has no extras in such a tree.</summary>
    static void CellTree(ByteWriter w)
    {
        w.U32(BPIN); Plane(w);
        {
            w.U32(BPnn); Plane(w);
            { w.U32(BPFL); Plane(w); }                  // the end of a branch, as the game's files have it
            w.U32(BpIN); Plane(w);
            {
                w.U32(Port); Plane(w);
                { w.U32(Leaf).U32(1); }
                { w.U32(BPIn); Plane(w); { w.U32(BpInEnd); Plane(w); } }
            }
        }
    }

    /// <summary>The tree that says what stops you: after its branches a node has a ball; a leaf has whether it is solid, a ball, and its faces.</summary>
    static void PhysicsTree(ByteWriter w, params int[] faces)
    {
        w.U32(BPnN); Plane(w);
        {
            w.U32(Leaf).U32(0).U32(1); Ball(w); w.U32((uint)faces.Length);
            foreach (int f in faces) w.U16(f);
        }
        {
            w.U32(BpnN); Plane(w);
            {
                w.U32(Port); Plane(w);
                { w.U32(BpInEnd); Plane(w); Ball(w); }  // no branches: its plane, then its ball
                { w.U32(Leaf).U32(2).U32(0); Ball(w); w.U32(1).U16(0); }
            }
            Ball(w);
        }
        Ball(w);
    }

    /// <summary>The tree that says what is drawn: a node has a ball and its faces after its branches; a node at a doorway has doors too.</summary>
    static void DrawingTree(ByteWriter w)
    {
        w.U32(BPIn); Plane(w);
        {
            w.U32(Port); Plane(w);
            { w.U32(Leaf).U32(0); }
            { w.U32(BPnn); Plane(w); { w.U32(BPOL); Plane(w); Ball(w); w.U32(2).U16(4).U16(5); } Ball(w); w.U32(1).U16(3); }
            Ball(w);
            w.U32(2).U32(1);
            w.U16(0).U16(1);
            w.U16(5).U16(0);
        }
        Ball(w);
        w.U32(3).U16(0).U16(1).U16(2);
    }

    static void Corner(ByteWriter w, int id, float x, float y, float z, int pictures)
    {
        w.U16(id).U16(pictures).F32(x).F32(y).F32(z).F32(0).F32(0).F32(1);
        for (int i = 0; i < pictures; i++) w.F32(0.25f * i).F32(0.5f);
    }

    /// <summary>
    /// A face. stippling 4: no list of where the picture lies on its front (it is not drawn from the front);
    /// sides 2 and not stippling 8: such a list for its back. sides 1: the same from both sides.
    /// </summary>
    static void Face(ByteWriter w, int id, int stippling, int sides, params int[] corners)
    {
        FaceWith(w, id, stippling, sides, 2, corners);
    }

    /// <summary>The same, with the picture on its back said (0xFFFF: none).</summary>
    static void FaceWith(ByteWriter w, int id, int stippling, int sides, int backPicture, params int[] corners)
    {
        w.U16(id).U8(corners.Length).U8(stippling).I32(sides).U16(1).U16(backPicture);
        foreach (int c in corners) w.U16(c);
        if ((stippling & 4) == 0) for (int i = 0; i < corners.Length; i++) w.U8(i);
        if (sides == 2 && (stippling & 8) == 0) for (int i = 0; i < corners.Length; i++) w.U8(i);
    }

    /// <summary>
    /// 1.18: a building's model (a GfxObj): its flags (1: faces that stop you, 2: faces it draws, 8: a model
    /// to draw from afar), so many pictures, its corners (x, y, z each; their ids 0 and on), the faces it
    /// draws and the faces that stop you (each a list of corners' ids).
    /// </summary>
    public static byte[] Model(uint id, uint flags, int pictures, float[] corners, int[][] drawn, int[][] physical)
    {
        ByteWriter w = new ByteWriter();
        w.U32(id).U32(flags).Packed((uint)pictures);
        for (int i = 0; i < pictures; i++) w.U32(0x08000100u + (uint)i);
        w.I32(1).U32((uint)(corners.Length / 3));
        for (int i = 0; i * 3 + 2 < corners.Length; i++) Corner(w, i, corners[i * 3], corners[i * 3 + 1], corners[i * 3 + 2], i % 3);
        if ((flags & 1) != 0)
        {
            w.Packed((uint)physical.Length);
            for (int k = 0; k < physical.Length; k++) Face(w, k, 4, 0, physical[k]);
            PhysicsTree(w, 0, 1);
        }
        w.F32(0).F32(0).F32(2);                                 // the point it is sorted by
        if ((flags & 2) != 0)
        {
            w.Packed((uint)drawn.Length);
            for (int k = 0; k < drawn.Length; k++) Face(w, k, k % 3 == 1 ? 8 : 0, k % 3 == 0 ? 2 : 0, drawn[k]);
            DrawingTree(w);
        }
        if ((flags & 8) != 0) w.U32(0x11000100u);
        return w.Done();
    }

    /// <summary>
    /// Eastwick's house (0x01000A00): an L, 12 m by 8, its north-east quarter missing, a roof 5 m up, 130
    /// pictures (a count of two bytes), and a corner (40, 40) that none of its faces has: seen from above it
    /// is the L's hull, (-6, -4) (6, -4) (6, 0) (0, 4) (-6, 4), and nothing reaches to that corner.
    /// </summary>
    public static readonly float[] HouseCorners = {
        -6, -4, 0,  6, -4, 0,  6, 0, 0,  0, 0, 0,  0, 4, 0,  -6, 4, 0,
        -6, -4, 5,  6, -4, 5,  6, 0, 5,  0, 0, 5,  0, 4, 5,  -6, 4, 5,
        40, 40, 0 };
    public static readonly int[][] HouseFaces = {
        new int[] { 0, 1, 2, 3, 4, 5 }, new int[] { 11, 10, 9, 8, 7, 6 },
        new int[] { 0, 1, 7, 6 }, new int[] { 1, 2, 8, 7 }, new int[] { 2, 3, 9, 8 }, new int[] { 3, 4, 10, 9 }, new int[] { 4, 5, 11, 10 }, new int[] { 5, 0, 6, 11 },
        new int[] { 12, 0 } };                                  // (a face of two corners draws nothing: its corners don't count)
    public static readonly float[] HouseOutline = { -6, -4, 6, -4, 6, 0, 0, 4, -6, 4 };

    public static byte[] House(uint id)
    {
        return Model(id, 1 | 2 | 8, 130, HouseCorners, HouseFaces, new int[][] { new int[] { 0, 1, 2 }, new int[] { 3, 4, 5 } });
    }

    /// <summary>Eastwick's wall (0x01000A04): 20 m long, 1 thick, 3 high, along its own x; faces it draws and nothing else.</summary>
    public static byte[] Wall(uint id)
    {
        float[] corners = { -10, -0.5f, 0, 10, -0.5f, 0, 10, 0.5f, 0, -10, 0.5f, 0, -10, -0.5f, 3, 10, -0.5f, 3, 10, 0.5f, 3, -10, 0.5f, 3 };
        int[][] faces = { new int[] { 0, 1, 2, 3 }, new int[] { 4, 5, 6, 7 }, new int[] { 0, 1, 5, 4 }, new int[] { 1, 2, 6, 5 }, new int[] { 2, 3, 7, 6 }, new int[] { 3, 0, 4, 7 } };
        return Model(id, 2, 1, corners, faces, null);
    }

    /// <summary>
    /// A room ten meters square and four high, its middle at the room's own zero: a floor, a ceiling, walls
    /// south, north and west, and its whole east side an opening to the next room.
    /// </summary>
    public static void Box(ByteWriter w)
    {
        w.U32(6).U32(1).U32(1);
        w.I32(1).U32(8);
        Corner(w, 0, -5, -5, 0, 0); Corner(w, 1, 5, -5, 0, 1); Corner(w, 2, 5, 5, 0, 2); Corner(w, 3, -5, 5, 0, 3);
        Corner(w, 4, -5, -5, 4, 0); Corner(w, 5, 5, -5, 4, 1); Corner(w, 6, 5, 5, 4, 0); Corner(w, 7, -5, 5, 4, 2);
        Face(w, 0, 0, 1, 0, 1, 2, 3);           // the floor: it looks up
        Face(w, 1, 4, 1, 7, 6, 5, 4);           // the ceiling: it looks down
        Face(w, 2, 0, 2, 1, 0, 4, 5);           // south
        Face(w, 3, 8, 2, 3, 2, 6, 7);           // north
        Face(w, 4, 0x14, 2, 0, 3, 7, 4);        // west
        Face(w, 5, 0, 1, 2, 1, 5, 6);           // east: the opening
        w.U16(5).Align();
        CellTree(w);
        Face(w, 0, 4, 1, 0, 1, 2, 3);
        PhysicsTree(w, 0);
        w.U32(1);
        DrawingTree(w);
        w.Align();
    }

    /// <summary>A ramp ten meters long and four wide that goes down six meters toward its east end. No walls.</summary>
    public static void Ramp(ByteWriter w)
    {
        w.U32(1).U32(0).U32(0);
        w.I32(1).U32(4);
        Corner(w, 10, -5, -2, 0, 1); Corner(w, 11, 5, -2, -6, 1); Corner(w, 12, 5, 2, -6, 1); Corner(w, 13, -5, 2, 0, 1);
        Face(w, 0, 0, 1, 10, 11, 12, 13);
        w.Align();
        w.U32(Leaf).U32(0);
        w.U32(Leaf).U32(0).U32(0); Ball(w); w.U32(0);
        w.U32(0);
        w.Align();
    }

    /// <summary>A pit: the only face drawn is one wall; what you stand on (six meters square) is among the faces that stop you.</summary>
    public static void Pit(ByteWriter w)
    {
        w.U32(1).U32(2).U32(0);
        w.I32(1).U32(6);
        Corner(w, 0, -3, -3, 0, 0); Corner(w, 1, 3, -3, 0, 0); Corner(w, 2, 3, 3, 0, 0); Corner(w, 3, -3, 3, 0, 0);
        Corner(w, 4, -3, -3, 5, 0); Corner(w, 5, 3, -3, 5, 0);
        Face(w, 0, 0, 1, 1, 0, 4, 5);           // the south wall
        w.Align();
        w.U32(Leaf).U32(0);
        Face(w, 0, 4, 1, 0, 1, 2, 3);           // the floor (a face that stops you has no sides to draw)
        Face(w, 1, 4, 1, 1, 0, 4, 5);           // and that wall again: upright, so not a floor
        w.U32(Leaf).U32(0).U32(1); Ball(w); w.U32(2).U16(0).U16(1);
        w.U32(0);
        w.Align();
    }

    /// <summary>
    /// A hall for the rules of what is a floor and what is a wall. Its main floor (7 m by 10) and, 2.8 m up
    /// along its east side, a ledge (3 m by 10); a shelf's top of one square meter 3.2 m up. Faces, by number:
    ///   0 the main floor, 1 the ledge's floor, 16 the shelf's top: floors
    ///   2 the ledge's front, 4 the west wall, 7 and 8 the south wall left and right of a doorway, 15 the north
    ///     wall: walls that stand on the main floor; 3 the wall along the ledge's far side: stands on the ledge
    ///   14 an upright face 15 m off, with no floor beside it: kept
    ///   5 the doorway (an opening: on the list of them), 6 the piece of wall over it, 9 a beam under the
    ///     ceiling, 10 a curb 0.2 m high: no walls
    ///   11, 17, 18, 20 upright faces drawn from neither side: no walls. 12 a face that looks up but is drawn
    ///     from below only: no floor. 13 the ceiling, the same from both sides: no floor. 19 a steep slope: neither.
    ///   21 a face that names a corner the shape hasn't: no face at all.
    /// </summary>
    public static void Hall(ByteWriter w)
    {
        List<float[]> corners = new List<float[]>();
        ByteWriter faces = new ByteWriter();
        int count = 0;
        // (a face of four corners of its own: its number, stippling, sides, the picture on its back, the corners)
        HallFace quad = delegate(int stippling, int sides, int back, float[] xyz)
        {
            int first = corners.Count;
            for (int i = 0; i < 4; i++) corners.Add(new float[] { xyz[i * 3], xyz[i * 3 + 1], xyz[i * 3 + 2] });
            FaceWith(faces, count++, stippling, sides, back, first, first + 1, first + 2, first + 3);
        };
        quad(0, 0, 2, new float[] { -5, -5, 0, 2, -5, 0, 2, 5, 0, -5, 5, 0 });                          // 0
        quad(0, 0, 2, new float[] { 2, -5, 2.8f, 5, -5, 2.8f, 5, 5, 2.8f, 2, 5, 2.8f });                // 1
        quad(0, 0, 2, new float[] { 2, -5, 0, 2, 5, 0, 2, 5, 2.8f, 2, -5, 2.8f });                      // 2
        quad(0, 0, 2, new float[] { 5, -5, 2.8f, 5, 5, 2.8f, 5, 5, 6, 5, -5, 6 });                      // 3
        quad(0, 0, 2, new float[] { -5, 5, 0, -5, -5, 0, -5, -5, 6, -5, 5, 6 });                        // 4
        quad(4, 0, 2, new float[] { -2, -5, 0, 0, -5, 0, 0, -5, 2.7f, -2, -5, 2.7f });                  // 5
        quad(0, 0, 2, new float[] { -2, -5, 2.7f, 0, -5, 2.7f, 0, -5, 6, -2, -5, 6 });                  // 6
        quad(0, 0, 2, new float[] { -5, -5, 0, -2, -5, 0, -2, -5, 6, -5, -5, 6 });                      // 7
        quad(0, 0, 2, new float[] { 0, -5, 0, 2, -5, 0, 2, -5, 6, 0, -5, 6 });                          // 8
        quad(0, 0, 2, new float[] { -5, 1, 5, 2, 1, 5, 2, 1, 6, -5, 1, 6 });                            // 9
        quad(0, 0, 2, new float[] { -5, 3, 0, 2, 3, 0, 2, 3, 0.2f, -5, 3, 0.2f });                      // 10
        quad(4, 0, 2, new float[] { -5, 4, 0, 2, 4, 0, 2, 4, 6, -5, 4, 6 });                            // 11
        quad(0x14, 2, 2, new float[] { -4, -4, 1, -3, -4, 1, -3, -3, 1, -4, -3, 1 });                   // 12
        quad(0, 1, 2, new float[] { -5, 5, 6, 2, 5, 6, 2, -5, 6, -5, -5, 6 });                          // 13
        quad(0, 0, 2, new float[] { 20, -1, 0, 20, 1, 0, 20, 1, 3, 20, -1, 3 });                        // 14
        quad(0, 0, 2, new float[] { 2, 5, 0, -5, 5, 0, -5, 5, 6, 2, 5, 6 });                            // 15
        quad(0, 0, 2, new float[] { -3.25f, -4.5f, 3.2f, -2.25f, -4.5f, 3.2f, -2.25f, -3.5f, 3.2f, -3.25f, -3.5f, 3.2f });   // 16
        quad(4, 2, 0xFFFF, new float[] { -5, 2, 0, 2, 2, 0, 2, 2, 6, -5, 2, 6 });                       // 17
        quad(0xC, 2, 2, new float[] { -5, 0, 0, 2, 0, 0, 2, 0, 6, -5, 0, 6 });                          // 18
        quad(0, 0, 2, new float[] { 6, -1, 0, 7, -1, 2.29f, 7, 1, 2.29f, 6, 1, 0 });                    // 19
        quad(4, 1, 2, new float[] { -5, -2, 0, 2, -2, 0, 2, -2, 6, -5, -2, 6 });                        // 20: the same from both sides, and not drawn from the front
        int odd = corners.Count;                                                                        // 21: three corners of its own, and number 999
        corners.Add(new float[] { 10, 10, 0 }); corners.Add(new float[] { 12, 10, 0 }); corners.Add(new float[] { 12, 12, 0 });
        FaceWith(faces, count++, 0, 0, 2, odd, odd + 1, odd + 2, 999);
        w.U32((uint)count).U32(0).U32(1);
        w.I32(1).U32((uint)corners.Count);
        for (int i = 0; i < corners.Count; i++) Corner(w, i, corners[i][0], corners[i][1], corners[i][2], 0);
        w.Raw(faces.Done());
        w.U16(5).Align();
        w.U32(BPFL); Plane(w);
        w.U32(Leaf).U32(0).U32(0); Ball(w); w.U32(0);
        // a tree of what is drawn that ends on an odd count of faces: the shape's end is two bytes short of
        // a whole four, and the file steps on to the next four
        w.U32(1);
        w.U32(BPOL); Plane(w); Ball(w); w.U32(1).U16(0);
        w.Align();
    }

    delegate void HallFace(int stippling, int sides, int back, float[] xyz);

    /// <summary>
    /// A chute: a floor ten meters long and four wide that slopes from 0 at its west end down to -6 at its east
    /// end, with three upright faces along its sides. How high the floor is beside each decides:
    ///   1 north side, at the high end, from 0 up to 3: a wall (the floor there is near 0)
    ///   2 south side, at the low end, from -6 up to -2: a wall (the floor there is near -6)
    ///   3 north side, at the low end, from -3 up to -2: no wall, over two meters above the floor there (though
    ///     it reaches down to the floor's middle height)
    /// </summary>
    public static void Chute(ByteWriter w)
    {
        w.U32(4).U32(0).U32(0);
        w.I32(1).U32(16);
        Corner(w, 0, -5, -2, 0, 0); Corner(w, 1, 5, -2, -6, 0); Corner(w, 2, 5, 2, -6, 0); Corner(w, 3, -5, 2, 0, 0);
        Corner(w, 4, -5, 2, 0, 0); Corner(w, 5, -3, 2, 0, 0); Corner(w, 6, -3, 2, 3, 0); Corner(w, 7, -5, 2, 3, 0);
        Corner(w, 8, 3, -2, -6, 0); Corner(w, 9, 5, -2, -6, 0); Corner(w, 10, 5, -2, -2, 0); Corner(w, 11, 3, -2, -2, 0);
        Corner(w, 12, 3, 2, -3, 0); Corner(w, 13, 5, 2, -3, 0); Corner(w, 14, 5, 2, -2, 0); Corner(w, 15, 3, 2, -2, 0);
        Face(w, 0, 0, 0, 0, 1, 2, 3);
        Face(w, 1, 0, 0, 4, 5, 6, 7);
        Face(w, 2, 0, 0, 8, 9, 10, 11);
        Face(w, 3, 0, 0, 12, 13, 14, 15);
        w.Align();
        w.U32(BPFL); Plane(w);
        w.U32(Leaf).U32(0).U32(0); Ball(w); w.U32(0);
        w.U32(0);
        w.Align();
    }

    public delegate void ShapeWriter(ByteWriter w);

    /// <summary>A file of shapes: its id, how many, and each under its number.</summary>
    public static byte[] Shapes(uint id, int[] numbers, params ShapeWriter[] shapes)
    {
        ByteWriter w = new ByteWriter();
        w.U32(id).U32((uint)numbers.Length);
        for (int i = 0; i < numbers.Length; i++)
        {
            w.U32((uint)numbers[i]);
            shapes[i](w);
        }
        return w.Done();
    }

    // ================================================================== the made-up world's two files

    public const int ShapesFile = 0x123, BrokenFile = 0x200, LongFile = 0x300, NoSuchFile = 0x999;
    public const int BoxShape = 0, RampShape = 7, PitShape = 9;

    /// <summary>Which kind of ground a landblock of the made-up world has; -1: it is not in the file at all.</summary>
    public static int GroundOf(int bx, int by)
    {
        if (bx == 0x20 && by == 0x31) return 15;                            // snow, north of Westham
        if (bx == 0x21 && by == 0x30) return 10;                            // sand, east of Westham
        if (bx >= 0x1F && bx <= 0x21 && by >= 0x2F && by <= 0x31) return 1; // grass, around Westham
        if (bx == 0x30 && by == 0x30) return 16;                            // the bay
        if ((bx == 0x40 || bx == 0x41) && by == 0x30) return 1;             // Eastwick, and Bea's
        return -1;
    }

    /// <summary>The height (as its number in the table) of a landblock's corner, by the landblock and the corner's column in it (0-8).</summary>
    public static int HeightOf(int bx, int vx)
    {
        if (bx >= 0x1F && bx <= 0x21) return 20 + ((bx - 0x1F) * 8 + vx) * 3;   // around Westham the land climbs to the east, six meters a corner
        if (bx == 0x30) return 0;
        return 5;
    }

    public static byte[] CellFile(int perNode)
    {
        DatBuilder d = new DatBuilder();
        d.PerNode = perNode;
        for (int bx = 0; bx < 255; bx++)
            for (int by = 0; by < 255; by++)
            {
                int ground = GroundOf(bx, by);
                if (ground < 0) continue;
                int block = bx, kind = ground;
                bool westham = bx == 0x20 && by == 0x30;
                uint id = ((uint)bx << 24) | ((uint)by << 16) | 0xFFFFu;
                d.Put(id, Landblock(id,
                    delegate(int vx, int vy) { return kind; },
                    delegate(int vx, int vy) { return westham && vx == 4 ? 1 : 0; },        // a road north to south through Westham's middle
                    delegate(int vx, int vy) { return HeightOf(block, vx); }));
            }
        // Eastwick: two buildings (the second turned a quarter), a thing, and three rooms
        d.Put(0x4030FFFEu, LandblockInfo(0x4030FFFEu, 3, 1, 50, 60, 10, 0, 120, 100, 10, 90));
        d.Put(0x40300100u, Room(0x40300100u, true, ShapesFile, BoxShape, 50, 60, 10, 0, 0x0101));
        d.Put(0x40300101u, Room(0x40300101u, true, ShapesFile, BoxShape, 120, 100, 10, 90));
        d.Put(0x40300102u, Room(0x40300102u, false, ShapesFile, BoxShape, 50, 60, 4, 0));      // the cellar under the first
        // the Town Network: a floor of rooms ten meters apart, two rooms on a level below it (south of that floor), and a ramp turned a quarter
        uint room = 0x00070100u;
        for (int gx = 4; gx <= 10; gx++)
            for (int gy = -9; gy <= -2; gy++)
                d.Put(room, Room(room++, false, ShapesFile, BoxShape, gx * 10, gy * 10, 0, 0, 0x0100));
        d.Put(room, Room(room++, false, ShapesFile, BoxShape, 50, -110, -6, 0));
        d.Put(room, Room(room++, false, ShapesFile, BoxShape, 60, -110, -6, 180));
        d.Put(room, Room(room++, false, ShapesFile, RampShape, 110, -30, 0, 90));
        // the mine: a row of rooms, and ones whose shape can't be had
        room = 0x01020100u;
        for (int gx = 0; gx <= 7; gx++) d.Put(room, Room(room++, false, ShapesFile, BoxShape, gx * 10, 10, 0, 0));
        d.Put(0x0102010Au, Room(0x0102010Au, false, ShapesFile, 99, 55, 20, 0, 0));            // no such shape in its file
        d.Put(0x0102010Bu, Room(0x0102010Bu, false, NoSuchFile, 0, 65, 20, 0, 0));             // no such file
        d.Put(0x0102010Cu, Room(0x0102010Cu, false, BrokenFile, 1, 45, 20, 0, 0));             // its file breaks off before this shape
        d.Put(0x0102010Du, Room(0x0102010Du, false, BrokenFile, 0, 35, 20, 0, 0));             // ...and after this one
        d.Put(0x0102010Eu, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 });                      // not a room at all
        d.Put(0x0102010Fu, Room(0x0102010Fu, false, ShapesFile, PitShape, 25, 20, 0, 0));
        // an indoor landblock nobody has a name for
        d.Put(0x01500100u, Room(0x01500100u, false, ShapesFile, BoxShape, 5, 5, 0, 0));
        d.Put(0x01500101u, Room(0x01500101u, false, ShapesFile, BoxShape, 15, 5, 0, 0));
        d.Put(0xFFFF0001u, new byte[64]);                                                       // (the file's own record of what it holds)
        return d.Build();
    }

    public static byte[] PortalFile(int perNode) { return PortalFile(perNode, true); }

    /// <summary>The same; withWall false leaves out the model of Eastwick's wall (its building then the stand-in square).</summary>
    public static byte[] PortalFile(int perNode, bool withWall)
    {
        DatBuilder d = new DatBuilder();
        d.PerNode = perNode;
        d.Put(0x13000000u, Region("Dereth", Heights()));
        d.Put(0x0D000000u | ShapesFile, Shapes(0x0D000000u | ShapesFile, new int[] { BoxShape, RampShape, PitShape }, Box, Ramp, Pit));
        // a file that breaks off inside its second shape
        byte[] whole = Shapes(0x0D000000u | BrokenFile, new int[] { 0, 1 }, Box, Box);
        byte[] cut = new byte[whole.Length - 100];
        Buffer.BlockCopy(whole, 0, cut, 0, cut.Length);
        d.Put(0x0D000000u | BrokenFile, cut);
        // a file with four bytes after its last shape
        byte[] one = Shapes(0x0D000000u | LongFile, new int[] { 0 }, Box);
        byte[] longer = new byte[one.Length + 4];
        Buffer.BlockCopy(one, 0, longer, 0, one.Length);
        d.Put(0x0D000000u | LongFile, longer);
        // other kinds of records around the shapes' files: just below them, and just above
        d.Put(0x0CFFFFFFu, new byte[300]);
        d.Put(0x0D010000u, new byte[300]);
        d.Put(0x01000001u, new byte[10]);
        d.Put(0x06000001u, new byte[2000]);
        // 1.18: the models of Eastwick's two buildings
        d.Put(0x01000A00u, House(0x01000A00u));
        if (withWall) d.Put(0x01000A04u, Wall(0x01000A04u));
        return d.Build();
    }

    /// <summary>Writes the two files into a folder (the second only when asked) under the names the game gives them.</summary>
    public static void Write(string folder, bool withShapes)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "client_cell_1.dat"), CellFile(61));
        if (withShapes) File.WriteAllBytes(Path.Combine(folder, "client_portal.dat"), PortalFile(61));
    }
}
