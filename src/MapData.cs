// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// MapData.cs - what the map is drawn from (1.16), read out of the game's own data files on your computer:
// the land (each landblock's heights, ground and roads, and where buildings stand), a dungeon's rooms (where
// each stands and which rooms it opens to), a room's shape seen from above (its floors and walls), and since
// 1.18 a building's outline seen from above (out of its model). The records' layouts are as ACE's DatLoader
// reads them (ACEmulator, AGPL-3.0; see NOTICE.md). No Decal types.
using System;
using System.Collections.Generic;

namespace WaypointMarker
{
    /// <summary>Little-endian reads that say so when a record ends early.</summary>
    sealed class DatCursor
    {
        public readonly byte[] Data;
        public int At;

        public DatCursor(byte[] data, int at) { Data = data; At = at; }

        void Need(int n)
        {
            if (n < 0 || At < 0 || At + n > Data.Length) throw new DatException("a record ends before what it says it holds");
        }

        public byte U8() { Need(1); return Data[At++]; }
        public ushort U16() { Need(2); ushort v = BitConverter.ToUInt16(Data, At); At += 2; return v; }
        public uint U32() { Need(4); uint v = BitConverter.ToUInt32(Data, At); At += 4; return v; }
        public int I32() { Need(4); int v = BitConverter.ToInt32(Data, At); At += 4; return v; }
        public float F32() { Need(4); float v = BitConverter.ToSingle(Data, At); At += 4; return v; }
        public void Skip(int n) { Need(n); At += n; }
        public void Align() { int over = At & 3; if (over != 0) Skip(4 - over); }

        /// <summary>A count as the game packs it: one byte under 0x80; two with the top bit set; four with the top two.</summary>
        public uint Packed()
        {
            int first = U8();
            if (first < 0x80) return (uint)first;
            uint high = (uint)((first << 8) | U8());
            if ((first & 0x40) == 0) return high & 0x7FFF;
            return ((high & 0x3FFF) << 16) | U16();
        }
    }

    /// <summary>One room of a building or dungeon as the cell file has it: where it stands and what it opens to.</summary>
    public sealed class CellInfo
    {
        public uint Id;
        /// <summary>The land shows from inside it: a room of a building, not of a dungeon.</summary>
        public bool SeenOutside;
        /// <summary>Which shape it has: the shapes' file (0x0D00 and this) and the shape's number in that file.</summary>
        public int Env, Shape;
        /// <summary>Meters from the landblock's south-west corner, and its turn as the game stores it (w, x, y, z).</summary>
        public float X, Y, Z, Qw, Qx, Qy, Qz;
        /// <summary>The rooms its openings lead to, by their number in the landblock (0xFFFF = out of doors).</summary>
        public ushort[] Others = new ushort[0];

        /// <summary>Its turn about the upright, radians, counter-clockwise seen from above.</summary>
        public double Turn { get { return 2.0 * Math.Atan2(Qz, Qw); } }

        /// <summary>Reads one room. Null when the bytes aren't a room's.</summary>
        public static CellInfo Parse(byte[] raw)
        {
            if (raw == null || raw.Length < 16 + 4 + 28) return null;
            try
            {
                DatCursor c = new DatCursor(raw, 0);
                CellInfo cell = new CellInfo();
                cell.Id = c.U32();
                uint flags = c.U32();
                c.Skip(4);                              // (the id once more)
                int surfaces = c.U8(), portals = c.U8(), seen = c.U16();
                c.Skip(surfaces * 2);
                cell.Env = c.U16();
                cell.Shape = c.U16();
                cell.X = c.F32(); cell.Y = c.F32(); cell.Z = c.F32();
                cell.Qw = c.F32(); cell.Qx = c.F32(); cell.Qy = c.F32(); cell.Qz = c.F32();
                cell.Others = new ushort[portals];
                for (int i = 0; i < portals; i++)
                {
                    c.Skip(4);                          // flags, and the opening's face in the shape
                    cell.Others[i] = c.U16();
                    c.Skip(2);
                }
                c.Skip(seen * 2);
                cell.SeenOutside = (flags & 1) != 0;
                if (!Finite(cell.X) || !Finite(cell.Y) || !Finite(cell.Z) || !Finite(cell.Qw) || !Finite(cell.Qz)) return null;
                return cell;
            }
            catch (DatException) { return null; }
        }

        internal static bool Finite(float v) { return !float.IsNaN(v) && !float.IsInfinity(v); }
    }

    /// <summary>
    /// A room's shape seen from above, in the room's own space (meters, x east and y north before the room is
    /// turned): the faces one walks on, and the upright faces as the lines they stand on.
    /// </summary>
    public sealed class RoomShape
    {
        /// <summary>Each floor: x0, y0, x1, y1 ... (three corners or more).</summary>
        public float[][] Floors = new float[0][];
        /// <summary>Each floor's height: the middle of its corners' heights.</summary>
        public float[] FloorZ = new float[0];
        /// <summary>Each floor: level ground (true), or a slope such as a ramp.</summary>
        public bool[] FloorFlat = new bool[0];
        /// <summary>
        /// Each wall: x0, y0, x1, y1, the height of its foot, and which of the floors above it stands on
        /// (its number among them; -1 when none of this room's floors lies beside it).
        /// </summary>
        public float[] Walls = new float[0];
        public const int WallStride = 6;

        /// <summary>A face is a floor when it looks this much upward, a wall when it looks this little up or down.</summary>
        public const float FloorUp = 0.5f, WallUp = 0.3f;
        /// <summary>A floor is level ground, not a slope, when it looks this much upward.</summary>
        public const float FlatUp = 0.995f;
        /// <summary>
        /// An upright face is a wall on the map when it stands in the space one walks through: its foot no
        /// more than this above the floor beside it (so not the piece of wall over a doorway, nor a beam under
        /// the ceiling), and its top at least this much above that floor (so not a curb).
        /// </summary>
        public const float WallFootMost = 2.0f, WallRiseLeast = 0.3f;
        /// <summary>The floor beside an upright face is looked for this far to either side of it.</summary>
        public const float WallProbe = 0.6f;
        /// <summary>What a room is drawn as when its shape can't be read: a square this many meters across.</summary>
        public const float PlainSide = 10f;

        static RoomShape plain;

        /// <summary>The square that stands in for a shape that can't be read.</summary>
        public static RoomShape Plain
        {
            get
            {
                if (plain == null)
                {
                    RoomShape s = new RoomShape();
                    float h = PlainSide / 2;
                    s.Floors = new float[][] { new float[] { -h, -h, h, -h, h, h, -h, h } };
                    s.FloorZ = new float[] { 0 };
                    s.FloorFlat = new bool[] { true };
                    plain = s;
                }
                return plain;
            }
        }

        /// <summary>Is a point inside an outline (x0, y0, x1, y1 ...)? By counting the edges a line from it crosses.</summary>
        public static bool Inside(float[] p, double x, double y)
        {
            bool inside = false;
            int n = p.Length / 2;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double xi = p[i * 2], yi = p[i * 2 + 1], xj = p[j * 2], yj = p[j * 2 + 1];
                if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi) inside = !inside;
            }
            return inside;
        }

        /// <summary>How much ground an outline covers, seen from above.</summary>
        public static double Area(float[] p)
        {
            double twice = 0;
            int n = p.Length / 2;
            for (int i = 0, j = n - 1; i < n; j = i++) twice += p[j * 2] * (double)p[i * 2 + 1] - p[i * 2] * (double)p[j * 2 + 1];
            return Math.Abs(twice) * 0.5;
        }
    }

    /// <summary>Reads the shapes' files of the portal file (0x0D000000 and up): every shape in one of them.</summary>
    public static class RoomReader
    {
        const uint Port = 0x504F5254, Leaf = 0x4C454146, BPnn = 0x42506E6E, BPIn = 0x4250496E, BpIN = 0x4270494E,
                   BpnN = 0x42706E4E, BPIN = 0x4250494E, BPnN = 0x42506E4E;
        internal const int Drawing = 0, Physics = 1, Cell = 2;

        /// <summary>
        /// The shapes of one file, by their number. problem says what was wrong when the file couldn't be read
        /// to its last byte ("" = read whole): the shapes read up to there are still handed back.
        /// </summary>
        public static Dictionary<int, RoomShape> Parse(byte[] raw, out string problem)
        {
            Dictionary<int, RoomShape> shapes = new Dictionary<int, RoomShape>();
            problem = "";
            if (raw == null || raw.Length < 8) { problem = "no such file"; return shapes; }
            DatCursor c = new DatCursor(raw, 0);
            try
            {
                c.U32();                                // the file's own id
                uint count = c.U32();
                if (count > 4096) throw new DatException("more shapes than a file holds");
                for (uint i = 0; i < count; i++)
                {
                    int key = (int)c.U32();
                    shapes[key] = ReadShape(c);
                }
                if (c.At != raw.Length) problem = (raw.Length - c.At) + " bytes left over after the last shape";
            }
            catch (DatException ex) { problem = ex.Message; }
            return shapes;
        }

        static RoomShape ReadShape(DatCursor c)
        {
            uint polygons = c.U32(), physical = c.U32(), portals = c.U32();
            if (polygons > 100000 || physical > 100000 || portals > 100000) throw new DatException("a shape with more faces than a shape has");
            // the corners
            int kind = c.I32();
            uint corners = c.U32();
            // (corners of the one kind the files have; a list of none may call itself any kind)
            if ((kind != 1 && corners != 0) || corners > 100000) throw new DatException("a shape's corners are of a kind this doesn't read");
            Dictionary<int, float[]> at = new Dictionary<int, float[]>();
            for (uint i = 0; i < corners; i++)
            {
                int id = c.U16();
                int uvs = c.U16();
                float[] p = new float[] { c.F32(), c.F32(), c.F32() };
                c.Skip(12 + uvs * 8);                   // the corner's own up, and where the pictures on it lie
                at[id] = p;
            }
            List<Face> faces = new List<Face>();
            List<int> faceIds = new List<int>();
            for (uint i = 0; i < polygons; i++)
            {
                faceIds.Add(c.U16());
                faces.Add(ReadFace(c));
            }
            Dictionary<int, bool> open = new Dictionary<int, bool>();
            for (uint i = 0; i < portals; i++) open[c.U16()] = true;
            c.Align();
            SkipTree(c, Cell, 0);
            List<Face> solid = new List<Face>();
            for (uint i = 0; i < physical; i++)
            {
                c.Skip(2);
                solid.Add(ReadFace(c));
            }
            SkipTree(c, Physics, 0);
            if (c.U32() != 0) SkipTree(c, Drawing, 0);
            c.Align();

            RoomShape shape = new RoomShape();
            List<float[]> floors = new List<float[]>(), planes = new List<float[]>(), uprights = new List<float[]>();
            List<float> floorZ = new List<float>(), walls = new List<float>();
            List<bool> floorFlat = new List<bool>();
            for (int i = 0; i < faces.Count; i++)
            {
                if (open.ContainsKey(faceIds[i])) continue;          // an opening to the next room: no floor, no wall
                Take(faces[i], at, false, floors, floorZ, floorFlat, planes, uprights);
            }
            // A shape whose drawn faces have no floor among them (it is drawn by something standing in it):
            // what one walks on there is in the faces that stop you.
            if (floors.Count == 0)
                foreach (Face f in solid) Take(f, at, true, floors, floorZ, floorFlat, planes, null);
            // Of the upright faces, the ones that stand where one walks are the map's walls.
            foreach (float[] u in uprights)
            {
                int on;
                if (!Stands(u, floors, planes, out on)) continue;
                walls.Add(u[0]); walls.Add(u[1]); walls.Add(u[2]); walls.Add(u[3]); walls.Add(u[4]);
                walls.Add(on);
            }
            shape.Floors = floors.ToArray();
            shape.FloorZ = floorZ.ToArray();
            shape.FloorFlat = floorFlat.ToArray();
            shape.Walls = walls.ToArray();
            return shape;
        }

        /// <summary>One face: the ids of its corners in order, and which of its two sides are drawn.</summary>
        internal sealed class Face
        {
            public int[] Ids;
            public bool Front, Back;
        }

        internal static Face ReadFace(DatCursor c)
        {
            int points = c.U8();
            int stippling = c.U8();
            int sides = c.I32();
            c.Skip(2);                                  // the picture on its front
            int backPicture = (short)c.U16();           // ...and the one on its back
            Face f = new Face();
            f.Ids = new int[points];
            for (int i = 0; i < points; i++) f.Ids[i] = c.U16();
            // For each side that is drawn the face has a list of where the picture lies on it. A face with no
            // such list for a side is not drawn from that side: with none at all it is an opening.
            bool frontList = (stippling & 4) == 0, backList = sides == 2 && (stippling & 8) == 0;
            if (frontList) c.Skip(points);
            if (backList) c.Skip(points);
            f.Front = frontList;
            f.Back = (sides == 1 && frontList) || (backList && backPicture >= 0);    // (kind 1: the same from both sides)
            return f;
        }

        /// <summary>
        /// A face as a floor (it looks up) or as an upright face that may be a wall, or neither (a ceiling, a
        /// steep slope, an opening). whatStops: the face is one of those that stop you, which have no sides to
        /// draw: their front counts. A floor counts when its front is drawn, an upright face from either side.
        /// </summary>
        static void Take(Face face, Dictionary<int, float[]> at, bool whatStops, List<float[]> floors, List<float> floorZ, List<bool> floorFlat,
                         List<float[]> planes, List<float[]> uprights)
        {
            int[] ids = face.Ids;
            int n = ids.Length;
            if (n < 3) return;
            bool front = whatStops || face.Front, back = !whatStops && face.Back;
            if (!front && !back) return;
            float[][] p = new float[n][];
            for (int i = 0; i < n; i++)
                if (!at.TryGetValue(ids[i], out p[i])) return;
            // the face's direction, by Newell's sum: right for faces of any number of corners
            double nx = 0, ny = 0, nz = 0, x = 0, y = 0, z = 0, lowest = double.MaxValue, highest = double.MinValue;
            for (int i = 0; i < n; i++)
            {
                float[] a = p[i], b = p[(i + 1) % n];
                nx += (a[1] - b[1]) * (double)(a[2] + b[2]);
                ny += (a[2] - b[2]) * (double)(a[0] + b[0]);
                nz += (a[0] - b[0]) * (double)(a[1] + b[1]);
                x += a[0];
                y += a[1];
                z += a[2];
                if (a[2] < lowest) lowest = a[2];
                if (a[2] > highest) highest = a[2];
                if (!CellInfo.Finite(a[0]) || !CellInfo.Finite(a[1]) || !CellInfo.Finite(a[2])) return;
            }
            double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (len < 1e-9) return;
            nx /= len; ny /= len; nz /= len;
            x /= n; y /= n; z /= n;
            if (nz >= RoomShape.FloorUp)
            {
                if (!front) return;                     // (it looks up, but is drawn from below only)
                float[] xy = new float[n * 2];
                for (int i = 0; i < n; i++) { xy[i * 2] = p[i][0]; xy[i * 2 + 1] = p[i][1]; }
                floors.Add(xy);
                floorZ.Add((float)z);
                floorFlat.Add(nz >= RoomShape.FlatUp);
                // how high the floor is at a spot: z = a * x + b * y + c (through the middle of its corners)
                planes.Add(new float[] { (float)(-nx / nz), (float)(-ny / nz), (float)(z + (nx * x + ny * y) / nz) });
            }
            else if (uprights != null && Math.Abs(nz) < RoomShape.WallUp)
            {
                // seen from above, an upright face is the line it stands on: from its corner furthest one way
                // along that line to the one furthest the other way
                double flat = Math.Sqrt(nx * nx + ny * ny);
                double tx = -ny / flat, ty = nx / flat, min = double.MaxValue, max = double.MinValue;
                int lo = 0, hi = 0;
                for (int i = 0; i < n; i++)
                {
                    double along = p[i][0] * tx + p[i][1] * ty;
                    if (along < min) { min = along; lo = i; }
                    if (along > max) { max = along; hi = i; }
                }
                if (max - min < 0.05) return;
                uprights.Add(new float[] { p[lo][0], p[lo][1], p[hi][0], p[hi][1], (float)lowest, (float)highest });
            }
        }

        /// <summary>
        /// Does an upright face (x0, y0, x1, y1, its lowest and its highest point) stand where one walks? That
        /// goes by the room's own floors beside it, looked for a little to either side of it at three spots
        /// along it: it does when, measured from such a floor, its foot is within reach and its top is above
        /// the floor. The piece of wall over a doorway, a beam under the ceiling and a curb don't. on: the
        /// floor it stands on (the one nearest its foot), or -1. A face with no floor of the room beside it at
        /// all is kept: there is nothing to say it isn't a wall.
        /// </summary>
        static bool Stands(float[] u, List<float[]> floors, List<float[]> planes, out int on)
        {
            on = -1;
            double dx = u[2] - u[0], dy = u[3] - u[1], len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-6) return false;
            double sx = -dy / len * RoomShape.WallProbe, sy = dx / len * RoomShape.WallProbe;
            bool beside = false;
            double nearest = double.MaxValue;
            for (int k = 1; k <= 3; k++)
            {
                double mx = u[0] + dx * k / 4, my = u[1] + dy * k / 4;
                for (int side = -1; side <= 1; side += 2)
                {
                    double px = mx + sx * side, py = my + sy * side;
                    for (int i = 0; i < floors.Count; i++)
                    {
                        if (!RoomShape.Inside(floors[i], px, py)) continue;
                        beside = true;
                        double z = planes[i][0] * px + planes[i][1] * py + planes[i][2];
                        if (u[4] > z + RoomShape.WallFootMost || u[5] < z + RoomShape.WallRiseLeast) continue;
                        double off = Math.Abs(u[4] - z);
                        if (off < nearest) { nearest = off; on = i; }
                    }
                }
            }
            return on >= 0 || !beside;
        }

        static bool FourLetters(uint name)
        {
            for (int i = 0; i < 4; i++)
            {
                uint ch = (name >> (i * 8)) & 0xFF;
                if (!((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z'))) return false;
            }
            return true;
        }

        /// <summary>Passes over one of a shape's three trees (they say what hides what, and what stops you): only their length matters here.</summary>
        internal static void SkipTree(DatCursor c, int kind, int depth)
        {
            if (depth > 512) throw new DatException("a tree deeper than a shape's can be");
            uint type = c.U32();
            if (type == Leaf)
            {
                c.Skip(4);
                if (kind == Physics)
                {
                    c.Skip(4 + 16);
                    uint n = c.U32();
                    if (n > 100000) throw new DatException("a leaf with more faces than a shape has");
                    c.Skip((int)n * 2);
                }
                return;
            }
            c.Skip(16);                                 // the plane it splits by
            if (type == Port)
            {
                SkipTree(c, kind, depth + 1);
                SkipTree(c, kind, depth + 1);
                if (kind == Drawing)
                {
                    c.Skip(16);
                    uint polys = c.U32(), portals = c.U32();
                    if (polys > 100000 || portals > 100000) throw new DatException("a node with more faces than a shape has");
                    c.Skip((int)polys * 2 + (int)portals * 4);
                }
                return;
            }
            if (type == BPnn || type == BPIn || type == BpIN || type == BpnN) SkipTree(c, kind, depth + 1);
            else if (type == BPIN || type == BPnN)
            {
                SkipTree(c, kind, depth + 1);
                SkipTree(c, kind, depth + 1);
            }
            // A node by any other name has no branches: the game's files have three such (BpIn, and at the end
            // of a branch BPOL in the tree of what is drawn and BPFL in the tree of rooms). Four letters it
            // must be, though: anything else is not a node, and the file is not what this takes it for.
            else if (!FourLetters(type)) throw new DatException("a tree node of a kind this doesn't know");
            if (kind == Cell) return;
            c.Skip(16);
            if (kind == Physics) return;
            uint count = c.U32();
            if (count > 100000) throw new DatException("a node with more faces than a shape has");
            c.Skip((int)count * 2);
        }
    }

    /// <summary>
    /// 1.18: a building's outline seen from above, out of its model in the portal file (a GfxObj, 0x01......), the
    /// way Mattekar's map has it (its BuildingFootprints.cs, MIT; NOTICE.md): the convex hull of the corners its
    /// drawn faces use, the corners first put on a grid of a sixteenth of a meter, the hull counter-clockwise,
    /// cut down to 32 corners by leaving out, again and again, the one whose triangle with its two neighbors is
    /// the smallest. In the model's own meters: x east and y north when the building stands unturned.
    /// </summary>
    public static class ModelReader
    {
        public const int HullMost = 32, PerMeter = 16;
        /// <summary>A model's record is some kilobytes; nothing longer than this is read.</summary>
        public const uint MostModel = 4 * 1024 * 1024;
        const uint Physical = 1, Drawn = 2, Degrades = 8;

        /// <summary>
        /// The outline of a model, x and y one corner after another; null when it has none (not a model, its
        /// corners not read whole, fewer than three of them apart). problem says what was wrong ("" = nothing:
        /// the record was read to its last byte, the outline is its drawn faces'). When its corners were read
        /// but not the faces it draws, the outline is all of its corners' instead: much the same, a building's
        /// corners being nearly all on its faces.
        /// </summary>
        public static float[] Outline(byte[] raw, out string problem)
        {
            problem = "";
            if (raw == null || raw.Length < 12) { problem = "no such model"; return null; }
            DatCursor c = new DatCursor(raw, 0);
            Dictionary<int, float[]> corners = new Dictionary<int, float[]>();
            List<int> drawn = null;
            bool cornersWhole = false;
            try
            {
                if (c.U32() >> 24 != 1) throw new DatException("not a model of the kind buildings have");
                uint flags = c.U32();
                uint pictures = c.Packed();
                if (pictures > 65536) throw new DatException("a model with more pictures than a model has");
                c.Skip((int)pictures * 4);
                int kind = c.I32();
                uint count = c.U32();
                if ((kind != 1 && count != 0) || count > 100000) throw new DatException("a model's corners are of a kind this doesn't read");
                for (uint i = 0; i < count; i++)
                {
                    int id = c.U16();
                    int uvs = c.U16();
                    float x = c.F32(), y = c.F32();
                    c.Skip(4 + 12 + uvs * 8);           // its height, its own up, and where the pictures on it lie
                    corners[id] = new float[] { x, y };
                }
                cornersWhole = true;
                if ((flags & Physical) != 0)
                {
                    // the faces that stop you, and their tree: only their length matters here
                    uint faces = c.Packed();
                    if (faces > 100000) throw new DatException("a model with more faces than a model has");
                    for (uint i = 0; i < faces; i++) { c.Skip(2); RoomReader.ReadFace(c); }
                    RoomReader.SkipTree(c, RoomReader.Physics, 0);
                }
                c.Skip(12);                             // the point it is sorted by
                if ((flags & Drawn) != 0)
                {
                    uint faces = c.Packed();
                    if (faces > 100000) throw new DatException("a model with more faces than a model has");
                    List<int> ids = new List<int>();
                    for (uint i = 0; i < faces; i++)
                    {
                        c.Skip(2);
                        RoomReader.Face f = RoomReader.ReadFace(c);
                        if (f.Ids.Length >= 3) ids.AddRange(f.Ids);     // (a face of fewer corners draws nothing)
                    }
                    RoomReader.SkipTree(c, RoomReader.Drawing, 0);
                    drawn = ids;
                }
                if ((flags & Degrades) != 0) c.Skip(4);
                if (c.At != raw.Length) problem = (raw.Length - c.At) + " bytes left over after the model";
            }
            catch (DatException ex) { problem = ex.Message; }      // (drawn is there only once its faces and their tree were read whole)
            if (!cornersWhole) return null;
            List<float> xy = new List<float>();
            if (drawn != null)
            {
                foreach (int id in drawn)
                {
                    float[] p;
                    if (!corners.TryGetValue(id, out p))
                    {
                        if (problem.Length == 0) problem = "a face of it has a corner it doesn't";
                        xy.Clear();
                        drawn = null;
                        break;
                    }
                    if (CellInfo.Finite(p[0]) && CellInfo.Finite(p[1])) { xy.Add(p[0]); xy.Add(p[1]); }
                }
            }
            if (drawn == null || xy.Count == 0)
            {
                // (the faces it draws couldn't be read, or there are none: all of its corners, then)
                xy.Clear();
                foreach (float[] p in corners.Values)
                    if (CellInfo.Finite(p[0]) && CellInfo.Finite(p[1])) { xy.Add(p[0]); xy.Add(p[1]); }
            }
            float[] outline = Hull(xy);
            if (outline == null && problem.Length == 0) problem = "its corners don't make an outline";
            return outline;
        }

        /// <summary>
        /// The convex hull of points (x, y one after another), on the grid of a sixteenth of a meter, counter-
        /// clockwise from the lowest x (then the lowest y), with no corner twice and none on a straight line
        /// between its neighbors, at most HullMost corners. Null for fewer than three corners apart, or a point
        /// off by more than two kilometers (or not a number).
        /// </summary>
        public static float[] Hull(List<float> xy)
        {
            // each point on the grid, as one number that sorts by x and then by y (both kept apart from their signs)
            List<long> keys = new List<long>();
            for (int i = 0; i + 1 < xy.Count; i += 2)
            {
                double x = Math.Round(xy[i] * (double)PerMeter, MidpointRounding.AwayFromZero), y = Math.Round(xy[i + 1] * (double)PerMeter, MidpointRounding.AwayFromZero);
                if (!(x >= -GridMost - 1 && x <= GridMost && y >= -GridMost - 1 && y <= GridMost)) return null;     // (not a number either)
                keys.Add(((long)x + GridShift) << 20 | ((long)y + GridShift));
            }
            keys.Sort();
            int n = keys.Count;
            int[] px = new int[n], py = new int[n];
            for (int i = 0; i < n; i++)
            {
                px[i] = (int)(keys[i] >> 20) - GridShift;
                py[i] = (int)(keys[i] & 0xFFFFF) - GridShift;
            }
            // Andrew's monotone chain: the lower half left to right, then the upper half back. (A corner twice, or
            // on a side between two others, is dropped by it: whatever turns no way at all is taken back off.)
            int[] hx = new int[2 * n], hy = new int[2 * n];
            int k = 0;
            for (int i = 0; i < n; i++)
            {
                while (k >= 2 && Cross(hx[k - 2], hy[k - 2], hx[k - 1], hy[k - 1], px[i], py[i]) <= 0) k--;
                hx[k] = px[i]; hy[k] = py[i]; k++;
            }
            for (int i = n - 2, lower = k + 1; i >= 0; i--)
            {
                while (k >= lower && Cross(hx[k - 2], hy[k - 2], hx[k - 1], hy[k - 1], px[i], py[i]) <= 0) k--;
                hx[k] = px[i]; hy[k] = py[i]; k++;
            }
            k--;                                        // (the chain comes back to where it began)
            if (k < 3) return null;
            List<int> ox = new List<int>(k), oy = new List<int>(k);
            for (int i = 0; i < k; i++) { ox.Add(hx[i]); oy.Add(hy[i]); }
            while (ox.Count > HullMost)
            {
                int best = 0;
                long least = long.MaxValue;
                for (int i = 0; i < ox.Count; i++)
                {
                    int a = (i + ox.Count - 1) % ox.Count, b = (i + 1) % ox.Count;
                    long area = Math.Abs(Cross(ox[a], oy[a], ox[i], oy[i], ox[b], oy[b]));
                    if (area < least) { least = area; best = i; }
                }
                ox.RemoveAt(best);
                oy.RemoveAt(best);
            }
            float[] o = new float[ox.Count * 2];
            for (int i = 0; i < ox.Count; i++) { o[i * 2] = ox[i] / (float)PerMeter; o[i * 2 + 1] = oy[i] / (float)PerMeter; }
            return o;
        }

        /// <summary>The grid's reach either way (two kilometers in sixteenths), and what is added to keep a number's sign out of the sort.</summary>
        const int GridMost = 32767, GridShift = 65536;

        static long Cross(int ox, int oy, int ax, int ay, int bx, int by)
        {
            return (long)(ax - ox) * (by - oy) - (long)(ay - oy) * (bx - ox);
        }

    }

    /// <summary>1.18: a building's outline seen from above, and what drawing it wants to know of it.</summary>
    public sealed class ModelShape
    {
        /// <summary>Its corners, x and y one after another, counter-clockwise, in its model's own meters.</summary>
        public readonly float[] Outline;
        /// <summary>How far it reaches from the model's middle, the square root of its area, and how wide it is at its narrowest.</summary>
        public readonly float Reach, Size, Width;

        /// <summary>The stand-in for a building whose model couldn't be read: a square of 9 m, as before 1.18.</summary>
        public static readonly ModelShape Square = new ModelShape(new float[] {
            -LandPainter.BuildingSide / 2, -LandPainter.BuildingSide / 2, LandPainter.BuildingSide / 2, -LandPainter.BuildingSide / 2,
            LandPainter.BuildingSide / 2, LandPainter.BuildingSide / 2, -LandPainter.BuildingSide / 2, LandPainter.BuildingSide / 2 });

        /// <summary>A convex outline of three corners or more.</summary>
        public ModelShape(float[] outline)
        {
            Outline = outline;
            int n = outline.Length / 2;
            double reach = 0, area = 0, width = double.MaxValue;
            for (int i = 0; i < n; i++)
            {
                double x = outline[i * 2], y = outline[i * 2 + 1];
                int j = i + 1 == n ? 0 : i + 1;
                double ex = outline[j * 2] - x, ey = outline[j * 2 + 1] - y;
                reach = Math.Max(reach, x * x + y * y);
                area += x * outline[j * 2 + 1] - outline[j * 2] * y;
                // (how far the corner furthest from this side's line is from it: the narrowest of these is how wide it is)
                double len = Math.Sqrt(ex * ex + ey * ey), far = 0;
                if (len <= 0) continue;
                for (int k = 0; k < n; k++)
                    far = Math.Max(far, Math.Abs((outline[k * 2] - x) * ey - (outline[k * 2 + 1] - y) * ex) / len);
                width = Math.Min(width, far);
            }
            Reach = (float)Math.Sqrt(reach);
            Size = (float)Math.Sqrt(Math.Abs(area) / 2);
            Width = width == double.MaxValue ? 0 : (float)width;
        }
    }

    /// <summary>
    /// The land of the whole world at the game's own grain: one height and one kind of ground for each corner
    /// of each 24 m cell (2041 corners a side), and where the buildings stand. About 8 MB once loaded.
    /// </summary>
    public sealed class LandData
    {
        /// <summary>Corners along one side of the world: 255 landblocks of 8 cells, and one more.</summary>
        public const int Side = 255 * 8 + 1;
        public const double CellMeters = 24.0, WorldMeters = 255 * 192.0;
        /// <summary>In Kind: the low five bits are the ground (0-31), this bit says a road runs through the corner.</summary>
        public const byte RoadBit = 0x80, GroundMask = 0x1F;

        public readonly byte[] Height = new byte[Side * Side];     // which of Heights
        public readonly byte[] Kind = new byte[Side * Side];
        public readonly float[] Heights = new float[256];
        /// <summary>The heights came from the game's own table (else they are the stand-in: two meters a step).</summary>
        public bool HeightsRead;
        /// <summary>Each building: meters east and north of the world's south-west corner, and its turn in radians.</summary>
        public float[] BuildingX = new float[0], BuildingY = new float[0], BuildingTurn = new float[0];
        /// <summary>1.18: each building's model, its record in the portal file (0x01......).</summary>
        public uint[] BuildingModel = new uint[0];
        /// <summary>
        /// 1.18: each building's outline seen from above, out of its model (ModelReader.Outline); the stand-in
        /// square, ModelShape.Square, for one whose model wasn't read (or without the portal file).
        /// </summary>
        public ModelShape[] BuildingShape = new ModelShape[0];
        /// <summary>1.18: the buildings' models: how many there are, how many read whole, how many gave an outline.</summary>
        public int Models, ModelsWhole, ModelsShaped;
        /// <summary>How many buildings are drawn in their own shape (the rest: the stand-in square).</summary>
        public int BuildingsShaped;
        /// <summary>The first model that didn't read whole, and why ("" = none).</summary>
        public string ModelWhy = "";
        /// <summary>How many landblocks the cell file had land for (all 65,025 in the game's own).</summary>
        public int Blocks;
        /// <summary>Records of the land that couldn't be read (a chain of blocks that runs off the file): those landblocks stay sea.</summary>
        public int Damaged;
        /// <summary>For each landblock (0xXXYY): how many rooms it has indoors, as its record says (0 = none).</summary>
        public readonly ushort[] Rooms = new ushort[0x10000];

        /// <summary>What a corner is before its landblock is read, and where the file has none: deep sea.</summary>
        public const byte NoLand = 20;

        public LandData()
        {
            for (int i = 0; i < 256; i++) Heights[i] = i * 2f;
            for (int i = 0; i < Kind.Length; i++) Kind[i] = NoLand;
        }

        /// <summary>One landblock's 81 corners into the world's grid. False when the record isn't a landblock's.</summary>
        public bool PutBlock(uint id, byte[] raw)
        {
            int bx = (int)(id >> 24), by = (int)((id >> 16) & 0xFF);
            if (raw == null || raw.Length < 8 + 162 + 81 || bx > 254 || by > 254) return false;
            for (int vx = 0; vx < 9; vx++)
                for (int vy = 0; vy < 9; vy++)
                {
                    int src = vx * 9 + vy;                              // (the file goes column by column)
                    int word = raw[8 + src * 2] | (raw[9 + src * 2] << 8);
                    int at = (by * 8 + vy) * Side + bx * 8 + vx;
                    Kind[at] = (byte)(((word >> 2) & GroundMask) | ((word & 3) != 0 ? RoadBit : 0));
                    Height[at] = raw[8 + 162 + src];
                }
            Blocks++;
            return true;
        }

        /// <summary>A landblock's list of what stands on it: its buildings are added, its count of rooms is noted. False when it can't be read.</summary>
        public bool PutInfo(uint id, byte[] raw, List<float> bx, List<float> by, List<float> turn, List<uint> model)
        {
            int blockX = (int)(id >> 24), blockY = (int)((id >> 16) & 0xFF);
            if (raw == null || blockX > 254 || blockY > 254) return false;
            try
            {
                DatCursor c = new DatCursor(raw, 4);
                uint rooms = c.U32();
                uint things = c.U32();
                if (things > 100000) return false;
                c.Skip((int)things * 32);
                int buildings = c.U16();
                c.Skip(2);
                Rooms[id >> 16] = (ushort)Math.Min(rooms, 0xFFFF);
                for (int i = 0; i < buildings; i++)
                {
                    uint shape = c.U32();
                    float x = c.F32(), y = c.F32();
                    c.Skip(4);
                    float qw = c.F32();
                    c.Skip(8);
                    float qz = c.F32();
                    c.Skip(4);
                    uint doors = c.U32();
                    if (doors > 10000) return false;
                    for (uint d = 0; d < doors; d++)
                    {
                        c.Skip(6);
                        int seen = c.U16();
                        c.Skip(seen * 2);
                        c.Align();
                    }
                    if (!CellInfo.Finite(x) || !CellInfo.Finite(y)) continue;
                    bx.Add(blockX * 192f + x);
                    by.Add(blockY * 192f + y);
                    turn.Add((float)(2.0 * Math.Atan2(qz, qw)));
                    model.Add(shape);
                }
                return true;
            }
            catch (DatException) { return false; }
        }

        /// <summary>
        /// 1.18: every building's outline, out of its model in the portal file: each model read once, however
        /// many buildings stand on it. A model that can't be read leaves its buildings the stand-in square, and
        /// without the portal file they all are.
        /// </summary>
        public void PutModels(DatFile portal)
        {
            Dictionary<uint, ModelShape> shapes = new Dictionary<uint, ModelShape>();
            int n = BuildingModel.Length;
            BuildingShape = new ModelShape[n];
            for (int i = 0; i < n; i++)
            {
                uint id = BuildingModel[i];
                ModelShape shape;
                if (portal != null && !shapes.TryGetValue(id, out shape))
                {
                    string why = "";
                    float[] outline = null;
                    if (id >> 24 != 1) why = "not a model of the kind buildings have";
                    else
                    {
                        try { outline = ModelReader.Outline(portal.Read(id, ModelReader.MostModel), out why); }
                        catch (DatException ex) { why = ex.Message; }
                        catch (System.IO.IOException ex) { why = ex.Message; }
                    }
                    Models++;
                    if (why.Length == 0) ModelsWhole++;
                    else if (ModelWhy.Length == 0) ModelWhy = "0x" + id.ToString("X8") + ": " + why;
                    if (outline != null) ModelsShaped++;
                    shapes[id] = outline != null ? new ModelShape(outline) : ModelShape.Square;
                }
                BuildingShape[i] = portal != null ? shapes[id] : ModelShape.Square;
                if (BuildingShape[i] != ModelShape.Square) BuildingsShaped++;
            }
        }

        /// <summary>
        /// The game's table of heights, out of the portal file's record of the world (0x13000000): the 256
        /// heights a corner's byte can stand for. False (and the stand-in table stays) when it isn't there.
        /// </summary>
        public bool PutHeights(byte[] region)
        {
            if (region == null) return false;
            try
            {
                DatCursor c = new DatCursor(region, 12);
                int name = c.U16();
                c.Skip(name);
                c.Align();
                c.Skip(32);                             // the world's sizes: blocks, cells, the sky, the roads' width
                float[] h = new float[256];
                for (int i = 0; i < 256; i++)
                {
                    h[i] = c.F32();
                    if (!CellInfo.Finite(h[i]) || h[i] < -2000 || h[i] > 10000) return false;
                    if (i > 0 && h[i] < h[i - 1]) return false;         // a table of heights only climbs
                }
                if (h[255] - h[0] < 50) return false;
                Array.Copy(h, Heights, 256);
                HeightsRead = true;
                return true;
            }
            catch (DatException) { return false; }
        }

        /// <summary>
        /// How high the ground is at a spot (meters east and north of the world's corner): between the four
        /// corners of its cell. The game folds each cell along one diagonal or the other, so on a slope this
        /// can be off by a step's height: near enough to stand a marker on.
        /// </summary>
        public double GroundHeight(double east, double north)
        {
            double u = east / CellMeters, v = north / CellMeters;
            if (u < 0) u = 0;
            if (v < 0) v = 0;
            if (u > Side - 1.001) u = Side - 1.001;
            if (v > Side - 1.001) v = Side - 1.001;
            int i = (int)u, j = (int)v;
            double fu = u - i, fv = v - j;
            double south = HeightAt(i, j) * (1 - fu) + HeightAt(i + 1, j) * fu, northEdge = HeightAt(i, j + 1) * (1 - fu) + HeightAt(i + 1, j + 1) * fu;
            return south * (1 - fv) + northEdge * fv;
        }

        public int GroundAt(int gx, int gy) { return Kind[gy * Side + gx] & GroundMask; }
        public bool RoadAt(int gx, int gy) { return (Kind[gy * Side + gx] & RoadBit) != 0; }
        public float HeightAt(int gx, int gy) { return Heights[Height[gy * Side + gx]]; }

        /// <summary>
        /// Reads the whole land out of a cell file: one pass over its tree for where each landblock's two records
        /// are, then the records. step is told 0 to 100 as it goes. The portal file gives the table of heights
        /// and the buildings' outlines; null leaves the stand-in table and squares.
        /// </summary>
        public static LandData Load(DatFile cell, DatFile portal, Action<int> step)
        {
            LandData land = new LandData();
            uint[] landAt = new uint[0x10000], infoAt = new uint[0x10000], infoSize = new uint[0x10000];
            cell.Walk(delegate(uint id, uint offset, uint size)
            {
                uint low = id & 0xFFFF;
                if (low == 0xFFFF) landAt[id >> 16] = offset;
                else if (low == 0xFFFE) { infoAt[id >> 16] = offset; infoSize[id >> 16] = size; }
            });
            if (step != null) step(30);
            List<float> bx = new List<float>(), by = new List<float>(), turn = new List<float>();
            List<uint> model = new List<uint>();
            for (int x = 0; x < 255; x++)
            {
                for (int y = 0; y < 255; y++)
                {
                    int word = (x << 8) | y;
                    uint id = ((uint)word << 16) | 0xFFFF;
                    // (one record that can't be read is one landblock without its land, or without its buildings: the rest still loads)
                    try { if (landAt[word] != 0) land.PutBlock(id, cell.ReadAt(landAt[word], 252)); }
                    catch (DatException) { land.Damaged++; }
                    try
                    {
                        if (infoAt[word] != 0 && infoSize[word] <= 4 * 1024 * 1024)
                            land.PutInfo(((uint)word << 16) | 0xFFFE, cell.ReadAt(infoAt[word], infoSize[word]), bx, by, turn, model);
                    }
                    catch (DatException) { land.Damaged++; }
                }
                if (step != null && (x & 7) == 7) step(30 + x * 68 / 255);
            }
            land.BuildingX = bx.ToArray();
            land.BuildingY = by.ToArray();
            land.BuildingTurn = turn.ToArray();
            land.BuildingModel = model.ToArray();
            if (portal != null)
            {
                try { land.PutHeights(portal.Read(0x13000000, 32 * 1024 * 1024)); }
                catch (DatException) { }
                catch (System.IO.IOException) { }
            }
            if (step != null) step(97);
            land.PutModels(portal);
            if (step != null) step(100);
            return land;
        }
    }

    /// <summary>A floor of a dungeon map: its corners in the landblock's meters, its height, its level.</summary>
    public sealed class MapFloor
    {
        public float[] Points;          // x0, y0, x1, y1 ...
        public float Z;
        public int Level;               // which of DungeonMap.Levels
        public int Room;                // the room's number in the landblock (0x0100 and up)
        public bool Plain;              // the stand-in square: this room's shape couldn't be read
        public bool Flat = true;        // level ground; false: a slope (a ramp), which joins a level and makes none
    }

    /// <summary>
    /// A dungeon's map: the floors and walls of one landblock's rooms, in the landblock's own meters (the same
    /// numbers a position there has), sorted into levels.
    /// </summary>
    public sealed class DungeonMap
    {
        public int Block;                               // 0xXXYY
        public readonly List<MapFloor> Floors = new List<MapFloor>();
        /// <summary>Each wall: x0, y0, x1, y1, the height of its foot, its level.</summary>
        public readonly List<float> Walls = new List<float>();
        public const int WallStride = 6;
        /// <summary>The levels' heights, lowest first: one for each 6 m band that has a large floor in it, at the height most of that floor has.</summary>
        public float[] Levels = new float[0];
        int[] levelBands = new int[0];                  // each level's band of the grid, counted from the main floor's
        float anchor;                                   // the main floor's height: the grid starts from it
        public float MinX, MinY, MaxX, MaxY;
        /// <summary>Rooms in all, rooms drawn from their own shape, and rooms drawn as the stand-in square.</summary>
        public int Rooms, Shaped, Squares;
        /// <summary>Rooms left out because the land shows from inside them: a building's, on a landblock that has both.</summary>
        public int Outside;
        /// <summary>
        /// Rooms left out because nobody can be in them: a room with no opening to any other that stands on the
        /// spot of one that has. (The game's bigger rooms are made of several such pieces on one spot, and
        /// some of the pieces are closed all round.)
        /// </summary>
        public int Sealed;
        /// <summary>Two rooms stand on one spot when they are this near each other on the map, and this near in height.</summary>
        public const float SpotAcross = 4f, SpotHeight = 3f;

        /// <summary>Dungeon rooms stand on a 6 m grid of heights: floors within one band are one level.</summary>
        public const float LevelStep = 6f;
        /// <summary>
        /// A height makes a level once this much level floor lies at it, in square meters (one room of a
        /// corridor has about 30): the top of a ledge or a landing joins a level, it doesn't make one.
        /// </summary>
        public const float LevelLeastFloor = 20f;

        public bool Empty { get { return Floors.Count == 0; } }

        /// <summary>The level a height belongs to: the one of its band of the grid; in a band that is no level, the nearest one.</summary>
        public int LevelOf(double z)
        {
            if (Levels.Length == 0) return 0;
            int at = Array.BinarySearch(levelBands, BandOf(z, anchor));
            if (at >= 0) return at;
            int best = 0;
            double bestD = double.MaxValue;
            for (int i = 0; i < Levels.Length; i++)
            {
                double d = Math.Abs(Levels[i] - z);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        /// <summary>A room's shape by its file and number, or null when it can't be had.</summary>
        public delegate RoomShape ShapeSource(int env, int shape);

        /// <summary>
        /// Builds the map of one landblock from its rooms. rooms: each room of the landblock as the cell file has
        /// it. With dungeonOnly, rooms the land shows from (a building's) are left out.
        /// </summary>
        public static DungeonMap Build(int block, IList<CellInfo> rooms, ShapeSource shapes, bool dungeonOnly)
        {
            DungeonMap map = new DungeonMap();
            map.Block = block;
            map.MinX = map.MinY = float.MaxValue;
            map.MaxX = map.MaxY = float.MinValue;
            List<CellInfo> joined = new List<CellInfo>();          // the rooms that open to another room, or out of doors
            foreach (CellInfo cell in rooms)
                if (cell != null && cell.Others.Length > 0 && !(dungeonOnly && cell.SeenOutside)) joined.Add(cell);
            foreach (CellInfo cell in rooms)
            {
                if (cell == null) continue;
                map.Rooms++;
                if (dungeonOnly && cell.SeenOutside) { map.Outside++; continue; }
                if (cell.Others.Length == 0 && OnSpotOf(cell, joined)) { map.Sealed++; continue; }
                RoomShape shape = shapes != null ? shapes(cell.Env, cell.Shape) : null;
                bool plain = shape == null || shape.Floors.Length == 0;
                if (plain) { shape = RoomShape.Plain; map.Squares++; }
                else map.Shaped++;
                double turn = cell.Turn, cos = Math.Cos(turn), sin = Math.Sin(turn);
                int firstFloor = map.Floors.Count;
                for (int f = 0; f < shape.Floors.Length; f++)
                {
                    float[] local = shape.Floors[f];
                    MapFloor floor = new MapFloor();
                    floor.Points = new float[local.Length];
                    for (int i = 0; i + 1 < local.Length; i += 2)
                    {
                        float x = (float)(cell.X + local[i] * cos - local[i + 1] * sin);
                        float y = (float)(cell.Y + local[i] * sin + local[i + 1] * cos);
                        floor.Points[i] = x;
                        floor.Points[i + 1] = y;
                        if (x < map.MinX) map.MinX = x;
                        if (x > map.MaxX) map.MaxX = x;
                        if (y < map.MinY) map.MinY = y;
                        if (y > map.MaxY) map.MaxY = y;
                    }
                    floor.Z = cell.Z + shape.FloorZ[f];
                    floor.Room = (int)(cell.Id & 0xFFFF);
                    floor.Plain = plain;
                    floor.Flat = f >= shape.FloorFlat.Length || shape.FloorFlat[f];
                    map.Floors.Add(floor);
                }
                for (int w = 0; w + RoomShape.WallStride <= shape.Walls.Length; w += RoomShape.WallStride)
                {
                    float[] s = shape.Walls;
                    map.Walls.Add((float)(cell.X + s[w] * cos - s[w + 1] * sin));
                    map.Walls.Add((float)(cell.Y + s[w] * sin + s[w + 1] * cos));
                    map.Walls.Add((float)(cell.X + s[w + 2] * cos - s[w + 3] * sin));
                    map.Walls.Add((float)(cell.Y + s[w + 2] * sin + s[w + 3] * cos));
                    map.Walls.Add(cell.Z + s[w + 4]);
                    // (for now: which of the map's floors it stands on; SortLevels makes that its level)
                    map.Walls.Add(s[w + 5] >= 0 ? firstFloor + s[w + 5] : -1);
                }
            }
            if (map.Floors.Count == 0) { map.MinX = map.MinY = map.MaxX = map.MaxY = 0; return map; }
            map.SortLevels();
            return map;
        }

        static bool OnSpotOf(CellInfo cell, List<CellInfo> others)
        {
            foreach (CellInfo o in others)
                if (Math.Abs(o.X - cell.X) < SpotAcross && Math.Abs(o.Y - cell.Y) < SpotAcross && Math.Abs(o.Z - cell.Z) < SpotHeight) return true;
            return false;
        }

        /// <summary>
        /// Floors into levels. The height with the most level floor at it is the main floor, and a grid of 6 m
        /// bands starts from it. Each band that has a large floor in it is a level, at the height most of that
        /// floor has. Every floor is on the level of its band: a step, a dais or a landing joins a level and
        /// makes none; neither does a slope. (The rule, and its numbers, follow the dungeon map of Mattekar,
        /// which was made with the game's own rooms at hand: see NOTICE.md.)
        /// </summary>
        void SortLevels()
        {
            // how much level floor lies at each height (to a tenth of a meter), and where exactly
            Dictionary<int, double> floorAt = new Dictionary<int, double>(), heightAt = new Dictionary<int, double>();
            for (int pass = 0; pass < 2 && floorAt.Count == 0; pass++)
                foreach (MapFloor f in Floors)
                {
                    if (pass == 0 && !f.Flat) continue;             // (a map of nothing but slopes: then those count)
                    int key = (int)Math.Round(f.Z * 10.0);
                    double area = RoomShape.Area(f.Points), a, h;
                    floorAt.TryGetValue(key, out a);
                    heightAt.TryGetValue(key, out h);
                    floorAt[key] = a + area;
                    heightAt[key] = h + f.Z * area;
                }
            int main = 0;
            double most = -1;
            foreach (KeyValuePair<int, double> kv in floorAt)
                if (kv.Value > most || (kv.Value == most && kv.Key < main)) { most = kv.Value; main = kv.Key; }
            anchor = most > 0 ? (float)(heightAt[main] / most) : main / 10f;
            Dictionary<int, int> keyOf = new Dictionary<int, int>();
            foreach (KeyValuePair<int, double> kv in floorAt)
            {
                if (kv.Key != main && (kv.Value < LevelLeastFloor || kv.Value <= 0)) continue;
                int band = BandOf(heightAt[kv.Key] / kv.Value, anchor), had;
                if (!keyOf.TryGetValue(band, out had) || kv.Value > floorAt[had] || (kv.Value == floorAt[had] && kv.Key < had)) keyOf[band] = kv.Key;
            }
            List<int> order = new List<int>(keyOf.Keys);
            order.Sort();
            levelBands = order.ToArray();
            Levels = new float[order.Count];
            for (int i = 0; i < order.Count; i++)
            {
                int key = keyOf[order[i]];
                Levels[i] = floorAt[key] > 0 ? (float)(heightAt[key] / floorAt[key]) : key / 10f;
            }
            foreach (MapFloor f in Floors) f.Level = LevelOf(f.Z);
            for (int w = 0; w + WallStride <= Walls.Count; w += WallStride)
            {
                // a wall is on the level of the floor it stands on; one with no floor beside it, on the level of its foot
                int on = (int)Walls[w + 5];
                Walls[w + 5] = on >= 0 && on < Floors.Count ? Floors[on].Level : LevelOf(Walls[w + 4] + 0.5);
            }
        }

        /// <summary>
        /// Which band of the grid a height is in, counted from the main floor's. Up to half a step (3 m) from a
        /// band's middle is that band, the half itself on the side of the main floor: a floor halfway between
        /// two levels joins the one nearer the main floor.
        /// </summary>
        static int BandOf(double z, double anchor)
        {
            int n = (int)Math.Floor(Math.Abs(z - anchor) / LevelStep + 0.5 - 1e-4);
            return z >= anchor ? n : -n;
        }
    }
}
