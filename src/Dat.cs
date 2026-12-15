// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// Dat.cs - reads one of the game's own data files (client_cell_1.dat, client_portal.dat) where it is, on your
// computer: the map's land and the dungeons' rooms come from there (1.16). Read only: the file is opened so
// that the game can go on using it, and nothing is ever written to it. Nothing from those files is inside
// the plugin. The file's layout (a header, a tree of records by id, each record a chain of blocks) is as ACE's
// DatLoader reads it (ACEmulator, AGPL-3.0; see NOTICE.md). No Decal types, so it runs in the offline tests.
using System;
using System.Collections.Generic;
using System.IO;

namespace WaypointMarker
{
    /// <summary>A data file that isn't what it should be: too short, a chain that runs off its end, a tree that loops.</summary>
    public sealed class DatException : Exception
    {
        public DatException(string message) : base(message) { }
    }

    /// <summary>One record of a data file's tree: its id, where its first block is, and how long it is.</summary>
    public delegate void DatVisit(uint id, uint offset, uint size);

    public sealed class DatFile : IDisposable
    {
        /// <summary>Where the header stands in the file.</summary>
        public const int HeaderAt = 0x140;
        /// <summary>A node of the tree: 62 branches, a count, and up to 61 records of six numbers each.</summary>
        public const int Branches = 62, EntrySize = 24, NodeSize = Branches * 4 + 4 + (Branches - 1) * EntrySize;
        /// <summary>No record is taken to be longer than this (the longest in the game's files is a few megabytes).</summary>
        public const int MaxRecord = 64 * 1024 * 1024;
        /// <summary>
        /// No walk of the tree reads more nodes than this (the game's biggest file has under thirty thousand):
        /// a damaged tree whose branches lead back into it ends in an error, not in a game that hangs.
        /// </summary>
        public const int MaxNodes = 400000;
        public const int MaxDepth = 24;
        const int KeptLeaves = 48;

        sealed class Node
        {
            public uint[] Branch = new uint[Branches];
            public uint[] Id, Offset, Size;
            public int Count;
            public bool Leaf;
        }

        readonly object gate = new object();
        Stream stream;
        readonly long length;
        readonly int blockSize;
        readonly uint root;
        readonly Dictionary<uint, Node> inner = new Dictionary<uint, Node>();   // every node above the leaves that was read
        readonly Dictionary<uint, Node> leaves = new Dictionary<uint, Node>();  // the leaves last read, a few of them
        readonly uint[] leafOrder = new uint[KeptLeaves];                       // ...in the order they came, the oldest overwritten first
        int leafNext, leafCount;
        readonly byte[] block;
        readonly byte[] nodeBytes = new byte[NodeSize];
        readonly byte[][] walkBytes = new byte[MaxDepth + 1][];     // a walk's node at each depth
        int work;                                                   // nodes read by the walk under way

        public readonly string Path;
        public int BlockSize { get { return blockSize; } }
        public long Length { get { return length; } }

        /// <summary>Opens a data file for reading, leaving it free for the game to read and write.</summary>
        public static DatFile Open(string path)
        {
            FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096);
            try { return new DatFile(fs, path); }
            catch { fs.Dispose(); throw; }
        }

        /// <summary>Over any stream that can seek (the tests hand in one they made).</summary>
        public DatFile(Stream s, string path)
        {
            if (s == null) throw new ArgumentNullException("s");
            stream = s;
            Path = path ?? "";
            length = s.Length;
            if (length < HeaderAt + 36) throw new DatException("too short to be a game data file");
            byte[] h = new byte[36];
            s.Seek(HeaderAt, SeekOrigin.Begin);
            Fill(s, h, 0, 36);
            long size = BitConverter.ToUInt32(h, 4);
            root = BitConverter.ToUInt32(h, 32);
            if (size < 64 || size > 65536 || (size & 3) != 0) throw new DatException("not a game data file (block size " + size + ")");
            blockSize = (int)size;
            if (root == 0 || root + (long)blockSize > length) throw new DatException("not a game data file (no tree)");
            block = new byte[blockSize];
        }

        static void Fill(Stream s, byte[] into, int at, int count)
        {
            while (count > 0)
            {
                int n = s.Read(into, at, count);
                if (n <= 0) throw new DatException("the file ends in the middle of a block");
                at += n;
                count -= n;
            }
        }

        /// <summary>A record's bytes from its chain of blocks: each block begins with where the next one is.</summary>
        void ReadChain(uint offset, byte[] into, int size)
        {
            int payload = blockSize - 4, at = 0, guard = size / payload + 2;
            while (at < size)
            {
                if (offset == 0 || offset + (long)blockSize > length || guard-- < 0) throw new DatException("a record's chain of blocks runs off the file");
                stream.Seek(offset, SeekOrigin.Begin);
                int n = Math.Min(size - at, payload);
                Fill(stream, block, 0, 4 + n);
                Buffer.BlockCopy(block, 4, into, at, n);
                at += n;
                offset = BitConverter.ToUInt32(block, 0);
            }
        }

        Node ReadNode(uint offset)
        {
            Node n;
            if (inner.TryGetValue(offset, out n) || leaves.TryGetValue(offset, out n)) return n;
            ReadChain(offset, nodeBytes, NodeSize);
            n = new Node();
            for (int i = 0; i < Branches; i++) n.Branch[i] = BitConverter.ToUInt32(nodeBytes, i * 4);
            uint count = BitConverter.ToUInt32(nodeBytes, Branches * 4);
            if (count > Branches - 1) throw new DatException("a node of the tree has too many records");
            n.Count = (int)count;
            n.Leaf = n.Branch[0] == 0;
            n.Id = new uint[n.Count];
            n.Offset = new uint[n.Count];
            n.Size = new uint[n.Count];
            for (int i = 0; i < n.Count; i++)
            {
                int at = Branches * 4 + 4 + i * EntrySize;
                n.Id[i] = BitConverter.ToUInt32(nodeBytes, at + 4);
                n.Offset[i] = BitConverter.ToUInt32(nodeBytes, at + 8);
                n.Size[i] = BitConverter.ToUInt32(nodeBytes, at + 12);
            }
            if (!n.Leaf) inner[offset] = n;
            else
            {
                // A look-up walks down through the few nodes above the leaves again and again: those stay. The
                // leaves are many (a file has tens of thousands), so only the last ones read are kept.
                if (leafCount == KeptLeaves) leaves.Remove(leafOrder[leafNext]);
                else leafCount++;
                leaves[offset] = n;
                leafOrder[leafNext] = offset;
                leafNext = (leafNext + 1) % KeptLeaves;
            }
            return n;
        }

        /// <summary>Where a record is. False when the file has none by that id.</summary>
        public bool TryFind(uint id, out uint offset, out uint size)
        {
            offset = size = 0;
            lock (gate)
            {
                if (stream == null) throw new ObjectDisposedException("DatFile");
                uint at = root;
                for (int depth = 0; depth <= MaxDepth && at != 0; depth++)
                {
                    Node n = ReadNode(at);
                    int lo = 0, hi = n.Count;
                    while (lo < hi)
                    {
                        int mid = (lo + hi) >> 1;
                        if (n.Id[mid] < id) lo = mid + 1;
                        else hi = mid;
                    }
                    if (lo < n.Count && n.Id[lo] == id)
                    {
                        offset = n.Offset[lo];
                        size = n.Size[lo];
                        return true;
                    }
                    if (n.Leaf) return false;
                    at = n.Branch[lo];
                }
                return false;
            }
        }

        public bool Has(uint id)
        {
            uint offset, size;
            return TryFind(id, out offset, out size);
        }

        /// <summary>A record's bytes, or null when the file has none by that id.</summary>
        public byte[] Read(uint id)
        {
            uint offset, size;
            if (!TryFind(id, out offset, out size)) return null;
            return ReadAt(offset, size);
        }

        /// <summary>The same, for a record that should be no longer than so many bytes: one that is longer is not read.</summary>
        public byte[] Read(uint id, uint most)
        {
            uint offset, size;
            if (!TryFind(id, out offset, out size)) return null;
            if (size > most) throw new DatException("record " + id.ToString("X8") + " is " + size + " bytes long, more than such a record should be");
            return ReadAt(offset, size);
        }

        /// <summary>A record's bytes from where a walk of the tree said it is.</summary>
        public byte[] ReadAt(uint offset, uint size)
        {
            if (size > MaxRecord) throw new DatException("a record is longer than any the game has");
            byte[] data = new byte[size];
            lock (gate)
            {
                if (stream == null) throw new ObjectDisposedException("DatFile");
                ReadChain(offset, data, (int)size);
            }
            return data;
        }

        /// <summary>The records whose ids lie from one id to another (both counted), lowest first: one landblock's rooms.</summary>
        public void Visit(uint from, uint to, DatVisit visit)
        {
            lock (gate)
            {
                if (stream == null) throw new ObjectDisposedException("DatFile");
                work = 0;
                Visit(root, from, to, visit, 0);
            }
        }

        void Visit(uint offset, uint from, uint to, DatVisit visit, int depth)
        {
            if (depth > MaxDepth) throw new DatException("the tree is deeper than a tree can be");
            if (++work > MaxNodes) throw new DatException("the tree has more nodes than a tree can have");
            Node n = ReadNode(offset);
            // the first record that isn't below the range: everything before it, and the branch before it, is too low
            int lo = 0, hi = n.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (n.Id[mid] < from) lo = mid + 1;
                else hi = mid;
            }
            for (int i = lo; i <= n.Count; i++)
            {
                if (!n.Leaf) Visit(n.Branch[i], from, to, visit, depth + 1);
                if (i == n.Count || n.Id[i] > to) return;
                visit(n.Id[i], n.Offset[i], n.Size[i]);
            }
        }

        /// <summary>
        /// Every record of the tree, lowest id first. Reads the whole tree once (for the cell file about 45 MB,
        /// a second or two) and keeps none of it: the land is loaded this way, in a thread of its own.
        /// </summary>
        public void Walk(DatVisit visit)
        {
            lock (gate)
            {
                if (stream == null) throw new ObjectDisposedException("DatFile");
                work = 0;
                Walk(root, visit, 0);
            }
        }

        void Walk(uint offset, DatVisit visit, int depth)
        {
            if (depth > MaxDepth) throw new DatException("the tree is deeper than a tree can be");
            if (++work > MaxNodes) throw new DatException("the tree has more nodes than a tree can have");
            // (read fresh, and not kept: a walk passes every leaf once. One buffer for each depth, used again.)
            byte[] raw = walkBytes[depth];
            if (raw == null) walkBytes[depth] = raw = new byte[NodeSize];
            ReadChain(offset, raw, NodeSize);
            uint count = BitConverter.ToUInt32(raw, Branches * 4);
            if (count > Branches - 1) throw new DatException("a node of the tree has too many records");
            bool leaf = BitConverter.ToUInt32(raw, 0) == 0;
            for (int i = 0; i < count; i++)
            {
                if (!leaf) Walk(BitConverter.ToUInt32(raw, i * 4), visit, depth + 1);
                int at = Branches * 4 + 4 + i * EntrySize;
                visit(BitConverter.ToUInt32(raw, at + 4), BitConverter.ToUInt32(raw, at + 8), BitConverter.ToUInt32(raw, at + 12));
            }
            if (!leaf) Walk(BitConverter.ToUInt32(raw, (int)count * 4), visit, depth + 1);
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (stream != null) stream.Dispose();
                stream = null;
            }
        }
    }
}
