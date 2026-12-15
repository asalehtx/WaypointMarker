// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// MapSource.cs - where the map's land and rooms come from (1.16): the game's own two data files, found on
// your computer and read there. The land is read once, in a thread of its own (the whole world is some tens
// of megabytes of the cell file); a dungeon's rooms are read when its map is first looked at. Nothing is
// written to those files, and nothing read from them leaves the game's process. No Decal types.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace WaypointMarker
{
    public sealed class MapSource : IDisposable
    {
        public const string CellName = "client_cell_1.dat", PortalName = "client_portal.dat";
        const int KeptDungeons = 6;
        /// <summary>A room's own record is small, a file of rooms' shapes can be some megabytes: nothing longer is read.</summary>
        public const uint MostRoom = 1024 * 1024, MostShapes = 32 * 1024 * 1024;

        /// <summary>The folder the files were found in; "" = not found (yet).</summary>
        public string Folder = "";
        /// <summary>What is in the way when the files or the land in them can't be used; "" = nothing.</summary>
        public string Why = "";
        /// <summary>What went wrong the last time a dungeon's rooms were read; "" = nothing.</summary>
        public string RoomsWhy = "";
        /// <summary>For the tests: told how far the reading of the land has come, from the thread that reads it.</summary>
#pragma warning disable 0649    // (nothing in the plugin sets it: the tests do)
        internal Action<int> LoadStep;
#pragma warning restore 0649
        /// <summary>The portal file is there too (the rooms' shapes and the table of heights come from it).</summary>
        public bool HasPortal;

        DatFile cell, portal;
        readonly object gate = new object();
        Thread loader;
        volatile int percent;
        volatile bool loading;
        volatile int generation;            // goes up when the files are closed: what a thread read for an older folder is dropped
        LandData readyLand;                 // handed over by the loading thread
        LandPainter readyPainter;
        string readyWhy;

        /// <summary>The land, once it is read; null before that and when it can't be.</summary>
        public LandData Land;
        public LandPainter Painter;
        public bool Loading { get { return loading; } }
        public int Percent { get { return percent; } }
        /// <summary>Goes up whenever the land, or what is known of the rooms, changed: pictures made before are stale.</summary>
        public int Serial;

        readonly Dictionary<int, DungeonMap> dungeons = new Dictionary<int, DungeonMap>();
        readonly List<int> dungeonOrder = new List<int>();
        readonly Dictionary<int, Dictionary<int, RoomShape>> shapes = new Dictionary<int, Dictionary<int, RoomShape>>();
        /// <summary>Shapes' files that couldn't be read to the end, and what was wrong (by the file's number).</summary>
        public readonly Dictionary<int, string> ShapeProblems = new Dictionary<int, string>();
        readonly Dictionary<uint, int> roomKinds = new Dictionary<uint, int>();        // 1 = a dungeon's room, 2 = a building's, 0 = not in the file

        /// <summary>The first of these folders that has the game's cell file in it; "" when none does.</summary>
        public static string Find(IList<string> candidates)
        {
            if (candidates == null) return "";
            foreach (string raw in candidates)
            {
                string dir = Clean(raw);
                if (dir.Length == 0) continue;
                try { if (File.Exists(Path.Combine(dir, CellName))) return dir; }
                catch (ArgumentException) { }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (NotSupportedException) { }
            }
            return "";
        }

        /// <summary>A folder as typed or as a registry has it: quotes and a file's name at its end taken off.</summary>
        public static string Clean(string raw)
        {
            string dir = (raw ?? "").Trim().Trim('"').Trim();
            if (dir.Length == 0) return "";
            if (dir.EndsWith(".dat", StringComparison.OrdinalIgnoreCase) || dir.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                int cut = dir.LastIndexOfAny(new char[] { '\\', '/' });
                dir = cut > 0 ? dir.Substring(0, cut) : "";
            }
            return dir.TrimEnd('\\', '/').Length > 2 ? dir.TrimEnd('\\', '/') : dir;
        }

        /// <summary>Opens the files of a folder. False (and Why says so) when the cell file can't be opened there.</summary>
        public bool Open(string folder)
        {
            Close();
            Why = "";
            folder = Clean(folder);
            if (folder.Length == 0) { Why = "the game's files were not found"; return false; }
            try
            {
                cell = DatFile.Open(Path.Combine(folder, CellName));
            }
            catch (Exception ex)
            {
                if (!Expected(ex)) throw;
                Why = "can't read " + CellName + " in " + folder + " (" + ex.Message + ")";
                cell = null;
                return false;
            }
            try
            {
                portal = DatFile.Open(Path.Combine(folder, PortalName));
                HasPortal = true;
            }
            catch (Exception ex)
            {
                if (!Expected(ex)) throw;
                portal = null;                  // the land still draws; rooms are plain squares without their shapes
                HasPortal = false;
            }
            Folder = folder;
            Serial++;
            return true;
        }

        static bool Expected(Exception ex)
        {
            return ex is IOException || ex is UnauthorizedAccessException || ex is DatException || ex is ArgumentException
                || ex is NotSupportedException || ex is System.Security.SecurityException;
        }

        public bool IsOpen { get { return cell != null; } }

        /// <summary>
        /// Starts reading the land. In the background by default: the answer comes with Poll. The tests read it
        /// on the spot (background false), so that nothing depends on a thread's timing.
        /// </summary>
        public void BeginLand(bool background)
        {
            if (cell == null || loading || Land != null) return;
            loading = true;
            percent = 0;
            string folder = Folder;
            int mine = generation;
            if (!background) { LoadLand(folder, mine); Poll(); return; }
            loader = new Thread(delegate() { LoadLand(folder, mine); });
            loader.IsBackground = true;
            loader.Name = "WaypointMarker map";
            try { loader.Priority = ThreadPriority.BelowNormal; } catch (ThreadStateException) { }
            loader.Start();
        }

        /// <summary>The loading thread's whole work, with files of its own so the game's thread never waits for it.</summary>
        void LoadLand(string folder, int mine)
        {
            LandData land = null;
            LandPainter painter = null;
            string why = null;
            try
            {
                using (DatFile c = DatFile.Open(Path.Combine(folder, CellName)))
                {
                    DatFile p = null;
                    try
                    {
                        try { p = DatFile.Open(Path.Combine(folder, PortalName)); }
                        catch (Exception ex) { if (!Expected(ex)) throw; }
                        land = LandData.Load(c, p, delegate(int done)
                        {
                            percent = done * 9 / 10;
                            Action<int> told = LoadStep;
                            if (told != null) told(done);
                        });
                    }
                    finally { if (p != null) p.Dispose(); }
                }
                if (land.Blocks == 0) { why = CellName + " has no land in it"; land = null; }
                else painter = new LandPainter(land);
            }
            catch (Exception ex)
            {
                // (whatever went wrong in there, it must not take the game down with it: a thread's own error would)
                why = "reading the land failed (" + ex.GetType().Name + ": " + ex.Message + ")";
                land = null;
                painter = null;
            }
            lock (gate)
            {
                // (the folder was changed while this was at work: its land is not the one wanted any more)
                if (mine == generation)
                {
                    readyLand = land;
                    readyPainter = painter;
                    readyWhy = why;
                }
            }
            percent = 100;
            loading = false;
        }

        /// <summary>Takes over what the loading thread finished. True when the land has just come (or failed to).</summary>
        public bool Poll()
        {
            if (loading) return false;
            lock (gate)
            {
                if (readyLand == null && readyWhy == null) return false;
                if (readyLand != null) { Land = readyLand; Painter = readyPainter; }
                else Why = readyWhy;
                readyLand = null;
                readyPainter = null;
                readyWhy = null;
            }
            loader = null;
            Serial++;
            return true;
        }

        /// <summary>For the tests: the land as given, without any file.</summary>
        public void SetLand(LandData land)
        {
            Land = land;
            Painter = land != null ? new LandPainter(land) : null;
            Serial++;
        }

        /// <summary>Is this indoor place a dungeon's room (1) or a building's, from which the land shows (2)? 0: the file can't say.</summary>
        public int RoomKind(uint cellId)
        {
            if (cell == null || (cellId & 0xFFFF) < 0x100) return 0;
            int kind;
            if (roomKinds.TryGetValue(cellId, out kind)) return kind;
            kind = 0;
            try
            {
                CellInfo c = CellInfo.Parse(cell.Read(cellId, MostRoom));
                if (c != null) kind = c.SeenOutside ? 2 : 1;
            }
            catch (Exception ex) { if (!Expected(ex)) throw; }
            if (roomKinds.Count > 4096) roomKinds.Clear();
            roomKinds[cellId] = kind;
            return kind;
        }

        RoomShape ShapeOf(int env, int shape)
        {
            if (portal == null) return null;
            Dictionary<int, RoomShape> file;
            if (!shapes.TryGetValue(env, out file))
            {
                string problem;
                try { file = RoomReader.Parse(portal.Read(0x0D000000u | (uint)env, MostShapes), out problem); }
                catch (Exception ex)
                {
                    if (!Expected(ex)) throw;
                    file = new Dictionary<int, RoomShape>();
                    problem = ex.Message;
                }
                if (problem.Length > 0) ShapeProblems[env] = problem;
                shapes[env] = file;
            }
            RoomShape s;
            return file.TryGetValue(shape, out s) ? s : null;
        }

        /// <summary>The map of a landblock's dungeon rooms (0xXXYY). Null when the files can't give one; a map with no floors when it has no such rooms.</summary>
        public DungeonMap Dungeon(int block)
        {
            DungeonMap map;
            if (dungeons.TryGetValue(block, out map)) return map;
            if (cell == null) return null;
            List<CellInfo> rooms = new List<CellInfo>();
            try
            {
                uint low = ((uint)block << 16) | 0x0100, high = ((uint)block << 16) | 0xFFFD;
                List<uint> at = new List<uint>(), size = new List<uint>();
                cell.Visit(low, high, delegate(uint id, uint offset, uint length) { at.Add(offset); size.Add(length); });
                for (int i = 0; i < at.Count; i++)
                {
                    if (size[i] > MostRoom) continue;
                    CellInfo c = CellInfo.Parse(cell.ReadAt(at[i], size[i]));
                    if (c != null) rooms.Add(c);
                }
                map = DungeonMap.Build(block, rooms, ShapeOf, true);
                RoomsWhy = "";
            }
            catch (Exception ex)
            {
                if (!Expected(ex)) throw;
                RoomsWhy = ex.Message;
                return null;
            }
            if (dungeonOrder.Count >= KeptDungeons)
            {
                dungeons.Remove(dungeonOrder[0]);
                dungeonOrder.RemoveAt(0);
            }
            dungeons[block] = map;
            dungeonOrder.Add(block);
            return map;
        }

        /// <summary>
        /// /wp map check: reads every shapes' file there is and says how many read whole. The one part of the
        /// map that could only be tried on the real portal file, so here is the trial, on yours.
        /// </summary>
        public string Check()
        {
            if (cell == null) return "The game's files aren't open: " + (Why.Length > 0 ? Why : "not found") + ".";
            if (portal == null) return "Found " + CellName + " in " + Folder + ", but not " + PortalName + ": the land draws, dungeon rooms are plain squares.";
            int files = 0, whole = 0, shapesRead = 0, floors = 0;
            string first = "";
            try
            {
                List<uint> ids = new List<uint>(), at = new List<uint>(), size = new List<uint>();
                portal.Visit(0x0D000000u, 0x0D00FFFFu, delegate(uint id, uint offset, uint length) { ids.Add(id); at.Add(offset); size.Add(length); });
                for (int i = 0; i < ids.Count; i++)
                {
                    files++;
                    string problem;
                    if (size[i] > MostShapes) { if (first.Length == 0) first = "0x" + ids[i].ToString("X8") + ": " + size[i] + " bytes long"; continue; }
                    Dictionary<int, RoomShape> file = RoomReader.Parse(portal.ReadAt(at[i], size[i]), out problem);
                    if (problem.Length == 0) whole++;
                    else if (first.Length == 0) first = "0x" + ids[i].ToString("X8") + ": " + problem;
                    foreach (RoomShape s in file.Values)
                    {
                        shapesRead++;
                        floors += s.Floors.Length;
                    }
                }
            }
            catch (Exception ex)
            {
                if (!Expected(ex)) throw;
                return "Reading the rooms' shapes failed after " + files + " files: " + ex.Message + ".";
            }
            return "Rooms' shapes: " + whole + " of " + files + " files read whole, " + shapesRead + " shapes, " + floors + " floors."
                + (first.Length > 0 ? " The first that didn't: " + first + "." : "")
                + (Land != null ? " Land: " + Land.Blocks + " landblocks, " + Land.BuildingX.Length + " buildings, heights "
                    + (Land.HeightsRead ? "from the game's table." : "from the stand-in table.")
                    + " The buildings' models: " + Land.ModelsWhole + " of " + Land.Models + " read whole, " + Land.ModelsShaped + " with their outline"
                    + (Land.ModelsShaped < Land.Models ? " (the rest are drawn as squares)" : "") + "."
                    + (Land.ModelWhy.Length > 0 ? " The first model that didn't read whole: " + Land.ModelWhy + "." : "") : "");
        }

        void Close()
        {
            // (a loading thread still at work has files of its own; what it brings for this folder is dropped)
            lock (gate)
            {
                generation++;
                readyLand = null;
                readyPainter = null;
                readyWhy = null;
            }
            if (cell != null) cell.Dispose();
            if (portal != null) portal.Dispose();
            cell = portal = null;
            HasPortal = false;
            Folder = "";
            Land = null;
            Painter = null;
            Serial++;
            dungeons.Clear();
            dungeonOrder.Clear();
            shapes.Clear();
            ShapeProblems.Clear();
            roomKinds.Clear();
            RoomsWhy = "";
        }

        public void Dispose()
        {
            Close();
        }
    }
}
