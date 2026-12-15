// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// Places.cs - the built-in table of NPCs, vendors, portals, lifestones, towns and dungeons, the saved places,
// and the search over both. Also what the table knows about travel: where each portal drops you, the recall
// spells with a fixed landing spot, and which landblocks are land. No Decal types.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace WaypointMarker
{
    public enum PlaceKind { Npc, Vendor, Portal, Town, Dungeon, Saved, Custom, Lifestone }

    /// <summary>Something you can put the marker on.</summary>
    public sealed class Place
    {
        public PlaceKind Kind;
        public string Name = "";
        public string Role = "";        // NPC template ("Blacksmith"), or where a portal goes
        public AcPos Pos;
        public bool HasZ = true;        // false = map coordinates only, height unknown
        public int Group;               // dungeon group it stands in, 0 = on the surface. For a Dungeon: the dungeon itself.
        public int Id = -1;             // index in the built-in table, -1 for anything else
        public PortalLink Link;         // a portal whose landing spot is known: where it takes you
        public string Title = "";       // what the marker's upper line says instead of the name (a quest step)
        internal string Key = "";       // name, lower case, punctuation stripped
        internal string RoleKey = "";

        public Place Clone()
        {
            return (Place)MemberwiseClone();
        }

        public string KindWord
        {
            get
            {
                switch (Kind)
                {
                    case PlaceKind.Vendor: return "vendor";
                    case PlaceKind.Portal: return "portal";
                    case PlaceKind.Town: return "town";
                    case PlaceKind.Dungeon: return "dungeon";
                    case PlaceKind.Saved: return "saved";
                    case PlaceKind.Custom: return "mark";
                    case PlaceKind.Lifestone: return "lifestone";
                    default: return "NPC";
                }
            }
        }
    }

    /// <summary>A portal as a way to travel: where it stands, where it drops you, who may take it.</summary>
    public sealed class PortalLink
    {
        public string Name = "";
        public AcPos From, To;
        public int FromZone, ToZone;    // PlaceTable.ZoneOf of the two ends
        public int MinLevel, MaxLevel;  // 0 = no limit
        public bool NoRecall;           // can't be tied to; walking through it doesn't change where Portal Recall goes
        public bool Quest;              // needs a quest flag
        public bool Closed;             // not a portal to travel by: destroyed, a floor trap, not for ordinary players
        public bool Learned;            // seen in the game on this server, not from the table
    }

    /// <summary>A recall spell that always lands on the same spot.</summary>
    public sealed class RecallSpell
    {
        public int Id;
        public string Name = "";
        public AcPos To;
    }

    /// <summary>A portal on the surface that gets you into a dungeon.</summary>
    public sealed class Entrance
    {
        public string Name = "";
        public string Via = "";         // dungeons you pass through first, empty if the portal leads straight in
        public AcPos Pos;
    }

    public sealed class SearchHit
    {
        public Place Place;
        public int Tier;                // 0 exact, 1 starts with, 2 words start with, 3 contains
        public double Distance;         // meters to it (or to the way in), double.MaxValue if unknown
        public bool ViaEntrance;        // Distance is to a dungeon entrance
    }

    public sealed class PlaceTable
    {
        public readonly List<Place> All = new List<Place>();
        /// <summary>Every portal whose landing spot the table has, closed ones included.</summary>
        public readonly List<PortalLink> Links = new List<PortalLink>();
        public readonly List<RecallSpell> Spells = new List<RecallSpell>();
        public string Stamp = "";
        // Which landmass each landblock (0xXXYY) is on: 0 = sea, or not known to be land. The world database has
        // no terrain; this comes from its wilderness spawn table (spawns only stand on land) and from what stands
        // outdoors. Landblocks that share an edge are one landmass.
        readonly byte[] land = new byte[0x10000];
        /// <summary>The table says which landblocks are land. Without that, all of the outdoors counts as one landmass.</summary>
        public bool HasLand;
        /// <summary>The dungeon group of the Town Network, 0 if the table has none. Routes pass through it freely.</summary>
        public int Hub;
        readonly Dictionary<int, int> blockGroup = new Dictionary<int, int>();          // landblock 0xXXYY -> dungeon group
        readonly Dictionary<int, string> groupName = new Dictionary<int, string>();
        readonly Dictionary<int, List<Entrance>> entrances = new Dictionary<int, List<Entrance>>();

        public int DungeonBlocks { get { return blockGroup.Count; } }

        public static PlaceTable LoadGzip(Stream gz)
        {
            using (GZipStream z = new GZipStream(gz, CompressionMode.Decompress))
            using (StreamReader r = new StreamReader(z, Encoding.UTF8))
                return Parse(r);
        }

        public static PlaceTable Parse(TextReader r)
        {
            PlaceTable t = new PlaceTable();
            List<string[]> placeRows = new List<string[]>();
            string line;
            while ((line = r.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                if (line[0] == '#') { if (t.Stamp.Length == 0) t.Stamp = line.Substring(1).Trim(); continue; }
                string[] f = line.Split('\t');
                try
                {
                    switch (f[0])
                    {
                        case "D":
                            {
                                int block = int.Parse(f[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                                int g = int.Parse(f[3], CultureInfo.InvariantCulture);
                                t.blockGroup[block] = g;
                                if (!t.groupName.ContainsKey(g) || t.groupName[g].Length == 0) t.groupName[g] = f[2];
                                break;
                            }
                        case "E":
                            {
                                int g = int.Parse(f[1], CultureInfo.InvariantCulture);
                                Entrance e = new Entrance();
                                e.Name = f[2];
                                e.Via = f[3];
                                e.Pos = ReadPos(f, 4);
                                List<Entrance> list;
                                if (!t.entrances.TryGetValue(g, out list)) t.entrances[g] = list = new List<Entrance>();
                                list.Add(e);
                                break;
                            }
                        case "N":
                        case "V":
                        case "P":
                        case "T":
                        case "L":
                            placeRows.Add(f);
                            break;
                        case "S":
                            {
                                RecallSpell sp = new RecallSpell();
                                sp.Id = int.Parse(f[1], CultureInfo.InvariantCulture);
                                sp.Name = f[2];
                                sp.To = ReadPos(f, 3);
                                t.Spells.Add(sp);
                                break;
                            }
                        case "M":
                            {
                                int x = int.Parse(f[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                                string col = f[2];
                                if (x < 0 || x > 255) break;
                                for (int y = 0; y < col.Length && y < 256; y++)
                                {
                                    int n = LandChars.IndexOf(col[y]);
                                    if (n > 0) { t.land[(x << 8) | y] = (byte)n; t.HasLand = true; }
                                }
                                break;
                            }
                    }
                }
                catch (FormatException) { }
                catch (OverflowException) { }
                catch (IndexOutOfRangeException) { }
            }

            foreach (string[] f in placeRows)
            {
                try
                {
                    Place p = new Place();
                    p.Kind = f[0] == "N" ? PlaceKind.Npc : f[0] == "V" ? PlaceKind.Vendor : f[0] == "P" ? PlaceKind.Portal
                           : f[0] == "L" ? PlaceKind.Lifestone : PlaceKind.Town;
                    p.Name = p.Kind == PlaceKind.Lifestone ? "Lifestone" : f[1];
                    p.Role = f[2] == "-" ? "" : f[2];
                    p.Pos = ReadPos(f, 3);
                    if (p.Kind == PlaceKind.Portal)
                    {
                        // Where a portal goes: the landcell it drops you in (older tables: just the landblock).
                        // Its role, for the search and the lists, is the name of the dungeon it leads into, if any.
                        uint dest;
                        string destText = p.Role;
                        p.Role = "";
                        if (uint.TryParse(destText, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out dest))
                        {
                            bool full = destText.Length > 4;
                            p.Role = t.GroupName(t.GroupOfBlock(full ? (int)(dest >> 16) : (int)dest));
                            if (full && f.Length >= 13)
                            {
                                PortalLink k = new PortalLink();
                                k.Name = p.Name;
                                k.From = p.Pos;
                                k.To = new AcPos(dest,
                                    double.Parse(f[7], CultureInfo.InvariantCulture),
                                    double.Parse(f[8], CultureInfo.InvariantCulture),
                                    double.Parse(f[9], CultureInfo.InvariantCulture));
                                k.NoRecall = f[10].IndexOf('r') >= 0;
                                k.Quest = f[10].IndexOf('q') >= 0;
                                k.Closed = f[10].IndexOf('x') >= 0;
                                k.MinLevel = int.Parse(f[11], CultureInfo.InvariantCulture);
                                k.MaxLevel = int.Parse(f[12], CultureInfo.InvariantCulture);
                                p.Link = k;
                            }
                        }
                    }
                    p.Group = t.GroupOf(p.Pos);
                    p.Key = Normalize(p.Name);
                    p.RoleKey = p.Kind == PlaceKind.Portal ? "" : Normalize(p.Role);
                    p.Id = t.All.Count;
                    t.All.Add(p);
                    if (p.Link != null) t.Links.Add(p.Link);
                }
                catch (FormatException) { }
                catch (OverflowException) { }
                catch (IndexOutOfRangeException) { }
            }
            // zones need the whole land map and every dungeon row, so they come last
            foreach (PortalLink k in t.Links)
            {
                k.FromZone = t.ZoneOf(k.From);
                k.ToZone = t.ZoneOf(k.To);
            }
            foreach (KeyValuePair<int, string> kv in t.groupName)
                if (kv.Value == "Town Network") { t.Hub = kv.Key; break; }

            // one entry per named dungeon, so "find mage academy" works
            Dictionary<int, bool> seen = new Dictionary<int, bool>();
            foreach (KeyValuePair<int, int> kv in t.blockGroup)
            {
                if (seen.ContainsKey(kv.Value)) continue;
                seen[kv.Value] = true;
                string name = t.GroupName(kv.Value);
                if (name.Length == 0) continue;
                Place p = new Place();
                p.Kind = PlaceKind.Dungeon;
                p.Name = name;
                p.Group = kv.Value;
                p.Pos = new AcPos(((uint)kv.Key << 16) | 0x0100, 0, 0, 0);
                p.Key = Normalize(name);
                p.Id = t.All.Count;
                t.All.Add(p);
            }
            return t;
        }

        /// <summary>One character per landmass in the table's M rows, the biggest landmass first. A dot is sea.</summary>
        const string LandChars = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

        static AcPos ReadPos(string[] f, int i)
        {
            uint cell = uint.Parse(f[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return new AcPos(cell,
                double.Parse(f[i + 1], CultureInfo.InvariantCulture),
                double.Parse(f[i + 2], CultureInfo.InvariantCulture),
                double.Parse(f[i + 3], CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Which dungeon a position is in, 0 for the surface. Surface landblocks tile the world, so any two
        /// surface positions can be compared by subtraction. A dungeon sits in its own landblock that has
        /// nothing to do with where its portal stands, so positions only compare inside the same group.
        /// </summary>
        public int GroupOf(AcPos p)
        {
            return p.Indoors ? GroupOfBlock(p.Block) : 0;
        }

        public int GroupOfBlock(int block)
        {
            int g;
            return blockGroup.TryGetValue(block, out g) ? g : 0;
        }

        // ------------------------------------------------------------------ travel

        /// <summary>
        /// Where a position is, for getting around on foot. 0 = the outdoors, and the inside of a building that
        /// stands on it. A positive number = that dungeon group. A negative number = an indoor landblock the table
        /// knows nothing about: positions there only compare with others in the same landblock. You can run between
        /// two positions only if their zones are equal.
        /// </summary>
        public int ZoneOf(AcPos p)
        {
            if (!p.Indoors) return 0;
            int g = GroupOfBlock(p.Block);
            if (g != 0) return g;
            if (!HasLand || land[p.Block & 0xFFFF] != 0) return 0;
            return -(p.Block & 0xFFFF) - 1;
        }

        /// <summary>Is this landblock known to be land (1.16: the map's ground when the game's files can't be read)?</summary>
        public bool IsLand(int blockX, int blockY)
        {
            return blockX >= 0 && blockX <= 255 && blockY >= 0 && blockY <= 255 && land[(blockX << 8) | blockY] != 0;
        }

        /// <summary>The landmass an outdoor position is on. 0 = its landblock isn't known to be land.</summary>
        public int MassOf(AcPos p)
        {
            return HasLand ? land[p.Block & 0xFFFF] : 1;
        }

        /// <summary>
        /// How much of the straight line between two outdoor points (meters from the world's south-west corner) lies
        /// over landblocks that aren't land, 0 to 1. The line is cut into pieces a landblock long, 16 pieces at
        /// most, and the middle of each piece is looked at: a rough count, but the planner asks tens of thousands
        /// of times for one map of the portals.
        /// </summary>
        public double WaterFraction(double ax, double ay, double bx, double by)
        {
            if (!HasLand) return 0;
            double dx = bx - ax, dy = by - ay;
            int n = (int)(Math.Sqrt(dx * dx + dy * dy) / 192.0);
            if (n < 2) return 0;
            if (n > WaterLooks) n = WaterLooks;
            int wet = 0;
            for (int i = 0; i < n; i++)
            {
                double t = (i + 0.5) / n;
                int x = (int)Math.Floor((ax + dx * t) / 192.0), y = (int)Math.Floor((ay + dy * t) / 192.0);
                if (x < 0 || x > 255 || y < 0 || y > 255 || land[(x << 8) | y] == 0) wet++;
            }
            return (double)wet / n;
        }

        public const int WaterLooks = 16;

        /// <summary>The portal of the table that stands at this spot (within so many meters), or null.</summary>
        public PortalLink LinkAt(AcPos spot, double within)
        {
            int zone = ZoneOf(spot);
            PortalLink best = null;
            double bestD = within;
            foreach (PortalLink k in Links)
            {
                if (k.FromZone != zone) continue;
                double d = Geo.Distance(spot, k.From);
                if (d <= bestD) { bestD = d; best = k; }
            }
            return best;
        }

        /// <summary>The lifestone of the table nearest to a spot, within so many meters, or null.</summary>
        public Place LifestoneNear(AcPos spot, double within)
        {
            int zone = ZoneOf(spot);
            Place best = null;
            double bestD = within;
            foreach (Place p in All)
            {
                if (p.Kind != PlaceKind.Lifestone || ZoneOf(p.Pos) != zone) continue;
                double d = Geo.Distance(spot, p.Pos);
                if (d <= bestD) { bestD = d; best = p; }
            }
            return best;
        }

        public string GroupName(int group)
        {
            string s;
            return group != 0 && groupName.TryGetValue(group, out s) ? s : "";
        }

        public List<Entrance> EntrancesOf(int group)
        {
            List<Entrance> list;
            return entrances.TryGetValue(group, out list) ? list : null;
        }

        /// <summary>The way into a dungeon that is closest to a surface position, or null.</summary>
        public Entrance NearestEntrance(int group, AcPos from)
        {
            List<Entrance> list = EntrancesOf(group);
            if (list == null) return null;
            Entrance best = null;
            double bestD = double.MaxValue;
            foreach (Entrance e in list)
            {
                double d = Geo.Distance2D(from, e.Pos);
                if (d < bestD) { bestD = d; best = e; }
            }
            return best;
        }

        // ------------------------------------------------------------------ search

        public static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder b = new StringBuilder(s.Length);
            bool space = false;
            foreach (char raw in s)
            {
                char c = char.ToLowerInvariant(raw);
                if (c == '\'' || c == '’') continue;                 // "Asheron's" -> "asherons"
                if (char.IsLetterOrDigit(c))
                {
                    if (space && b.Length > 0) b.Append(' ');
                    space = false;
                    b.Append(c);
                }
                else space = true;
            }
            return b.ToString();
        }

        /// <summary>0 exact, 1 starts with, 2 every word of the query starts a word of the text, 3 contains, -1 no match.</summary>
        public static int MatchTier(string key, string q)
        {
            if (key.Length == 0 || q.Length == 0) return -1;
            if (key == q) return 0;
            if (key.StartsWith(q, StringComparison.Ordinal)) return 1;
            string[] qw = q.Split(' ');
            string padded = " " + key;
            bool all = true;
            foreach (string w in qw)
                if (padded.IndexOf(" " + w, StringComparison.Ordinal) < 0) { all = false; break; }
            if (all) return 2;
            return key.IndexOf(q, StringComparison.Ordinal) >= 0 ? 3 : -1;
        }

        /// <summary>Distance from where you are to a place, going by its way in if it's in a dungeon you're not in.</summary>
        public double DistanceTo(Place p, bool haveMe, AcPos me, out bool viaEntrance)
        {
            viaEntrance = false;
            if (!haveMe) return double.MaxValue;
            int mine = GroupOf(me);
            if (p.Kind != PlaceKind.Dungeon && p.Group == mine) return Geo.Distance2D(me, p.Pos);
            if (p.Group != 0 && mine == 0)
            {
                Entrance e = NearestEntrance(p.Group, me);
                if (e == null) return double.MaxValue;
                viaEntrance = true;
                return Geo.Distance2D(me, e.Pos);
            }
            if (p.Kind == PlaceKind.Dungeon && p.Group == mine) return 0;
            return double.MaxValue;
        }

        /// <summary>
        /// Best matches first. extra = saved places to search too. The order:
        /// 1. how well the text fits (an NPC's job counts like its name, so "blacksmith" finds every blacksmith);
        /// 2. your own saved places;
        /// 3. for exact names: things you can get to from where you are, then a town or dungeon before
        ///    a portal or person of the same name ("holtburg" is the town, unless you're in a dungeon with a Holtburg portal);
        /// 4. nearest.
        /// </summary>
        public List<SearchHit> Search(string query, bool haveMe, AcPos me, IList<Place> extra, int max, out int total)
        {
            string q = Normalize(query);
            List<SearchHit> hits = new List<SearchHit>();
            total = 0;
            if (q.Length == 0) return hits;

            if (extra != null)
                foreach (Place p in extra) Consider(p, q, haveMe, me, hits);
            foreach (Place p in All) Consider(p, q, haveMe, me, hits);

            hits.Sort(delegate(SearchHit a, SearchHit b)
            {
                if (a.Tier != b.Tier) return a.Tier.CompareTo(b.Tier);
                bool sa = a.Place.Kind == PlaceKind.Saved, sb = b.Place.Kind == PlaceKind.Saved;
                if (sa != sb) return sa ? -1 : 1;
                int c;
                if (a.Tier == 0 && haveMe)
                {
                    bool ra = a.Distance < double.MaxValue, rb = b.Distance < double.MaxValue;
                    if (ra != rb) return ra ? -1 : 1;
                    c = PlaceRank(a.Place.Kind).CompareTo(PlaceRank(b.Place.Kind));
                    if (c != 0) return c;
                }
                else if (a.Tier == 0)
                {
                    c = PlaceRank(a.Place.Kind).CompareTo(PlaceRank(b.Place.Kind));
                    if (c != 0) return c;
                }
                c = Bucket(a.Distance).CompareTo(Bucket(b.Distance));       // nearest first, in 10 m steps
                if (c != 0) return c;
                c = KindRank(a.Place.Kind).CompareTo(KindRank(b.Place.Kind));   // same spot: the dungeon before its portal
                if (c != 0) return c;
                c = a.Distance.CompareTo(b.Distance);
                if (c != 0) return c;
                c = string.CompareOrdinal(a.Place.Name, b.Place.Name);
                return c != 0 ? c : a.Place.Id.CompareTo(b.Place.Id);
            });
            total = hits.Count;
            if (hits.Count > max) hits.RemoveRange(max, hits.Count - max);
            return hits;
        }

        static int PlaceRank(PlaceKind k)
        {
            return k == PlaceKind.Town ? 0 : (k == PlaceKind.Dungeon ? 1 : 2);
        }

        static long Bucket(double meters)
        {
            return meters >= 1e12 ? long.MaxValue : (long)(meters / 10.0);
        }

        static int KindRank(PlaceKind k)
        {
            switch (k)
            {
                case PlaceKind.Town: return 0;
                case PlaceKind.Dungeon: return 1;
                case PlaceKind.Portal: return 3;
                default: return 2;
            }
        }

        void Consider(Place p, string q, bool haveMe, AcPos me, List<SearchHit> hits)
        {
            int tier = MatchTier(p.Key.Length > 0 ? p.Key : Normalize(p.Name), q);
            if (p.RoleKey.Length > 0)
            {
                // An NPC's role is its job ("Blacksmith"): asking for the job means any of them, so it counts like the name.
                // A portal's role is where it leads: that never beats something actually called that.
                int rt = MatchTier(p.RoleKey, q);
                if (rt == 0 && p.Kind == PlaceKind.Portal) rt = 1;
                if (rt >= 0 && (tier < 0 || rt < tier)) tier = rt;
            }
            if (tier < 0) return;
            SearchHit h = new SearchHit();
            h.Place = p;
            h.Tier = tier;
            h.Distance = DistanceTo(p, haveMe, me, out h.ViaEntrance);
            hits.Add(h);
        }
    }

    /// <summary>Your own places, one file per server: name, landcell, x, y, z, tab separated.</summary>
    public sealed class SavedPlaces
    {
        public readonly List<Place> Items = new List<Place>();
        string path;

        public string Path { get { return path; } }

        DateTime stamp = DateTime.MinValue;     // the file's time and size when we last read or wrote it
        long size = -1;                         // -1: there was no file

        /// <summary>Reads the file. If it can't be read, the list is left empty and the error is passed on.</summary>
        public void Load(string file)
        {
            path = file;
            Items.Clear();
            stamp = DateTime.MinValue;
            size = -1;
            if (file == null) return;
            Items.AddRange(Read(file));
            Remember();
        }

        /// <summary>
        /// Reads the file again if it changed on disk, for example because a second game client on this PC
        /// saved or forgot a place. True if the list was reloaded.
        /// </summary>
        public bool Refresh()
        {
            if (path == null) return false;
            try
            {
                FileInfo fi = new FileInfo(path);
                if (fi.Exists ? (fi.LastWriteTimeUtc == stamp && fi.Length == size) : size == -1) return false;
                List<Place> fresh = Read(path);
                Items.Clear();
                Items.AddRange(fresh);
                Remember();
                return true;
            }
            catch (IOException) { return false; }                   // being written right now: next time
            catch (UnauthorizedAccessException) { return false; }
        }

        void Remember()
        {
            try
            {
                FileInfo fi = new FileInfo(path);
                if (fi.Exists) { stamp = fi.LastWriteTimeUtc; size = fi.Length; }
                else { stamp = DateTime.MinValue; size = -1; }
            }
            catch (IOException) { stamp = DateTime.MinValue; size = -1; }
            catch (UnauthorizedAccessException) { stamp = DateTime.MinValue; size = -1; }
        }

        static List<Place> Read(string file)
        {
            List<Place> list = new List<Place>();
            if (!File.Exists(file)) return list;
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                string[] f = line.Split('\t');
                if (f.Length < 5 || line.StartsWith("#")) continue;
                try
                {
                    Place p = new Place();
                    p.Kind = PlaceKind.Saved;
                    p.Name = f[0].Trim();
                    p.Pos = new AcPos(uint.Parse(f[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                        double.Parse(f[2], CultureInfo.InvariantCulture),
                        double.Parse(f[3], CultureInfo.InvariantCulture),
                        double.Parse(f[4], CultureInfo.InvariantCulture));
                    p.HasZ = f.Length < 6 || f[5] != "flat";
                    p.Key = PlaceTable.Normalize(p.Name);
                    if (p.Name.Length > 0) list.Add(p);
                }
                catch (FormatException) { }
                catch (OverflowException) { }
            }
            return list;
        }

        public void Save()
        {
            if (path == null) return;
            List<string> lines = new List<string>();
            lines.Add("# WaypointMarker saved places: name, landcell, x, y, z");
            foreach (Place p in Items)
                lines.Add(p.Name.Replace('\t', ' ') + "\t" + p.Pos.Cell.ToString("X8") + "\t"
                    + p.Pos.X.ToString("0.##", CultureInfo.InvariantCulture) + "\t"
                    + p.Pos.Y.ToString("0.##", CultureInfo.InvariantCulture) + "\t"
                    + p.Pos.Z.ToString("0.##", CultureInfo.InvariantCulture) + (p.HasZ ? "" : "\tflat"));
            string dir = System.IO.Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllLines(path, lines.ToArray(), Encoding.UTF8);
            Remember();
        }

        public Place Find(string name)
        {
            string k = PlaceTable.Normalize(name);
            foreach (Place p in Items) if (p.Key == k) return p;
            return null;
        }

        /// <summary>Adds or replaces by name. Returns true if it replaced one.</summary>
        public bool Put(string name, AcPos pos, bool hasZ, int group)
        {
            Place old = Find(name);
            Place p = old ?? new Place();
            p.Kind = PlaceKind.Saved;
            p.Name = name.Trim();
            p.Pos = pos;
            p.HasZ = hasZ;
            p.Group = group;
            p.Key = PlaceTable.Normalize(p.Name);
            if (old == null) Items.Add(p);
            return old != null;
        }

        public bool Remove(string name)
        {
            Place p = Find(name);
            if (p == null) return false;
            Items.Remove(p);
            return true;
        }
    }
}
