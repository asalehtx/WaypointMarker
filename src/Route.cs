// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// Route.cs - getting to a far place fast: which portals and recalls to take, and what this server taught us
// about its portals. Pure logic, no Decal types, so it runs in the offline tests.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace WaypointMarker
{
    /// <summary>A way to jump from wherever you are: /ls, a tie recall, a recall spell with a fixed landing spot.</summary>
    public sealed class Recall
    {
        public string Key = "";         // "ls", or the recall spell's number
        public string Name = "";        // "Lifestone recall", "Primary Portal Recall", "Aerlinthe Recall"
        public string How = "";         // what to do: "type /ls", "cast it"
        public AcPos To;                // where it lands
        public double Seconds;          // from starting it to standing there
    }

    public enum StepKind { Run, Portal, Recall }

    /// <summary>One leg of a route. Portal: run to it and go through. Recall: do it where you stand. Run: the last leg.</summary>
    public sealed class RouteStep
    {
        public StepKind Kind;
        public string Name = "";
        public AcPos Spot;              // Portal: where the portal stands. Run: the target. Recall: where it lands.
        public int Zone;                // PlaceTable.ZoneOf(Spot)
        public PortalLink Link;         // Portal
        public Recall Recall;           // Recall
        public double Meters;           // Portal and Run: the straight line from where the step before leaves you

        /// <summary>The same leg of a trip, whatever the distances say today.</summary>
        public bool Same(RouteStep o)
        {
            if (o == null || o.Kind != Kind) return false;
            if (Kind == StepKind.Portal) return ReferenceEquals(Link, o.Link);
            if (Kind == StepKind.Recall) return Recall.Key == o.Recall.Key;
            return true;
        }
    }

    public sealed class Route
    {
        public readonly List<RouteStep> Steps = new List<RouteStep>();
        public double Seconds;          // the whole trip
        public double Direct;           // running straight there instead; double.PositiveInfinity when that can't be done
    }

    /// <summary>
    /// Finds the fastest way to one goal from anywhere. Setting the goal works out, once, how long it takes from
    /// every portal (Dijkstra, backward from the goal over the portals); after that, asking for the way from a
    /// position only has to look at the portals you could run to and the recalls you have.
    /// Running is only possible between two positions in the same zone (PlaceTable.ZoneOf): outdoors on the same
    /// landmass, or inside the same dungeon.
    /// </summary>
    public sealed class RoutePlanner
    {
        // ---- what a trip costs, in seconds. Guesses, but the same guesses for every route, and it is the order
        //      of the routes that matters.
        public const double OutDetour = 1.2;        // a run over land is this much longer than the straight line
        public const double InDetour = 1.5;         // corridors more so
        public const double Hop = 8.0;              // walking into a portal and standing on the other side
        public const double Water = 2.0;            // a straight line half over water: the run counts double
        public const double Near = 600.0;           // m. A spot whose landblock isn't known to be land can still be run to from this close
        public const double QuestWait = 600.0;      // a portal that needs a quest flag is a last resort
        public const double Through = 180.0;        // going through a dungeon to come out by another of its portals: who knows
                                                    // its corridors. Not counted for the Town Network (it's a hallway) and for
                                                    // a dungeon where you taught the plugin a portal: you know your way there.
        public const double DefaultSpeed = 10.0;    // m/s, when the Run skill isn't known
        const double Inf = double.PositiveInfinity;

        readonly PlaceTable table;
        PortalLink[] links = new PortalLink[0];
        // the portals again as plain numbers, for the inner loop
        double[] fx, fy, fz, tx, ty, tz, extra, cost;
        int[] fzone, tzone, fmass, tmass, next;
        readonly Dictionary<int, int[]> byFrom = new Dictionary<int, int[]>();     // zone -> portals standing in it
        readonly Dictionary<int, int[]> byTo = new Dictionary<int, int[]>();       // zone -> portals that drop you in it
        readonly Dictionary<int, bool> familiar = new Dictionary<int, bool>();     // zones with a portal seen in the game
        double speed = DefaultSpeed;

        bool haveGoal, goalWhole, planned;
        AcPos goal;
        string goalName = "";
        int goalZone, goalMass;
        double gx, gy, gz;

        /// <summary>How often the whole map was worked through, and how long the last time took. For /wp status and the tests.</summary>
        public int Plans;
        public double LastPlanMs;

        public RoutePlanner(PlaceTable table)
        {
            this.table = table;
            SetLinks(new PortalLink[0]);
        }

        public int LinkCount { get { return links.Length; } }
        public bool HasGoal { get { return haveGoal; } }

        /// <summary>Meters per second on foot. A change under 5% is ignored: it wouldn't change any route.</summary>
        public double Speed
        {
            get { return speed; }
            set
            {
                if (!(value > 0.5)) value = DefaultSpeed;
                if (Math.Abs(value - speed) <= speed * 0.05) return;
                speed = value;
                planned = false;
            }
        }

        /// <summary>The run speed ACE gives a character with this (buffed) Run skill and nothing weighing them down.</summary>
        public static double SpeedForRunSkill(double runSkill)
        {
            if (!(runSkill > 0)) return DefaultSpeed;
            if (runSkill >= 800) return 18.0;
            return 4.0 + 11.0 * runSkill / (runSkill + 200.0);
        }

        /// <summary>The portals a trip may use. Their zones must be filled in.</summary>
        public void SetLinks(IList<PortalLink> usable)
        {
            int n = usable.Count;
            links = new PortalLink[n];
            fx = new double[n]; fy = new double[n]; fz = new double[n];
            tx = new double[n]; ty = new double[n]; tz = new double[n];
            extra = new double[n]; cost = new double[n];
            fzone = new int[n]; tzone = new int[n]; fmass = new int[n]; tmass = new int[n]; next = new int[n];
            Dictionary<int, List<int>> from = new Dictionary<int, List<int>>(), to = new Dictionary<int, List<int>>();
            familiar.Clear();
            for (int i = 0; i < n; i++)
            {
                PortalLink k = usable[i];
                links[i] = k;
                if (k.Learned) familiar[k.FromZone] = true;
                fx[i] = k.From.GlobalX; fy[i] = k.From.GlobalY; fz[i] = k.From.Z;
                tx[i] = k.To.GlobalX; ty[i] = k.To.GlobalY; tz[i] = k.To.Z;
                fzone[i] = k.FromZone; tzone[i] = k.ToZone;
                fmass[i] = k.FromZone == 0 ? table.MassOf(k.From) : 0;
                tmass[i] = k.ToZone == 0 ? table.MassOf(k.To) : 0;
                extra[i] = k.Quest ? QuestWait : 0;
                cost[i] = Inf;
                next[i] = -1;
                Add(from, k.FromZone, i);
                Add(to, k.ToZone, i);
            }
            byFrom.Clear();
            byTo.Clear();
            foreach (KeyValuePair<int, List<int>> kv in from) byFrom[kv.Key] = kv.Value.ToArray();
            foreach (KeyValuePair<int, List<int>> kv in to) byTo[kv.Key] = kv.Value.ToArray();
            planned = false;
        }

        static void Add(Dictionary<int, List<int>> d, int key, int i)
        {
            List<int> l;
            if (!d.TryGetValue(key, out l)) d[key] = l = new List<int>();
            l.Add(i);
        }

        /// <summary>
        /// Where the trip goes. wholeZone: getting into that zone (a dungeon) is the goal, wherever in it;
        /// otherwise the goal is the position itself.
        /// </summary>
        public void SetGoal(string name, AcPos pos, int zone, bool wholeZone)
        {
            haveGoal = true;
            goalName = name ?? "";
            goal = pos;
            goalZone = zone;
            goalWhole = wholeZone;
            goalMass = zone == 0 ? table.MassOf(pos) : 0;
            gx = pos.GlobalX; gy = pos.GlobalY; gz = pos.Z;
            planned = false;
        }

        public void ClearGoal()
        {
            haveGoal = false;
            planned = false;
        }

        // ------------------------------------------------------------------ running

        /// <summary>
        /// Seconds to run from a to b, or infinity when you can't. bound: an answer that isn't under it doesn't
        /// matter to the caller, and may come back as infinity without the costly part of the sum being done.
        /// </summary>
        double Run(double ax, double ay, double az, int azone, int amass,
                   double bx, double by, double bz, int bzone, int bmass, double bound)
        {
            if (azone != bzone) return Inf;
            double dx = bx - ax, dy = by - ay;
            if (azone != 0)
            {
                double dz = bz - az;
                return Math.Sqrt(dx * dx + dy * dy + dz * dz) * InDetour / speed;
            }
            double d2 = dx * dx + dy * dy;
            if (bound < Inf)
            {
                // too far to matter: said without the square root, this is asked a million times for one map
                double reach = bound * speed / OutDetour;
                if (reach <= 0 || d2 >= reach * reach) return Inf;
            }
            double d = Math.Sqrt(d2);
            double t = d * OutDetour / speed;
            // a landblock not known to be land (a pier, a bridge, a mistake in the map): only from close by
            if (amass == 0 || bmass == 0) return d <= Near ? t : Inf;
            if (amass != bmass) return Inf;                      // another island: no running there
            if (d > Near) t *= 1.0 + Water * table.WaterFraction(ax, ay, bx, by);
            return t;
        }

        double ToGoal(double ax, double ay, double az, int zone, int mass)
        {
            if (goalWhole) return zone == goalZone ? 0 : Inf;
            return Run(ax, ay, az, zone, mass, gx, gy, gz, goalZone, goalMass, Inf);
        }

        /// <summary>Is leaving this zone by one of its portals, after arriving in it by another, a trip through unknown corridors?</summary>
        double ThroughCost(int zone)
        {
            return zone != 0 && zone != table.Hub && !familiar.ContainsKey(zone) ? Through : 0;
        }

        // ------------------------------------------------------------------ the map, backward from the goal

        // a binary heap of (seconds, portal); stale entries are skipped when they come up
        double[] heapKey = new double[64];
        int[] heapVal = new int[64];
        int heapSize;

        void Push(double key, int val)
        {
            if (heapSize == heapKey.Length)
            {
                Array.Resize(ref heapKey, heapSize * 2);
                Array.Resize(ref heapVal, heapSize * 2);
            }
            int i = heapSize++;
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (heapKey[parent] <= key) break;
                heapKey[i] = heapKey[parent];
                heapVal[i] = heapVal[parent];
                i = parent;
            }
            heapKey[i] = key;
            heapVal[i] = val;
        }

        int Pop(out double key)
        {
            key = heapKey[0];
            int top = heapVal[0];
            heapSize--;
            if (heapSize > 0)
            {
                double k = heapKey[heapSize];
                int v = heapVal[heapSize];
                int i = 0;
                for (;;)
                {
                    int child = i * 2 + 1;
                    if (child >= heapSize) break;
                    if (child + 1 < heapSize && heapKey[child + 1] < heapKey[child]) child++;
                    if (heapKey[child] >= k) break;
                    heapKey[i] = heapKey[child];
                    heapVal[i] = heapVal[child];
                    i = child;
                }
                heapKey[i] = k;
                heapVal[i] = v;
            }
            return top;
        }

        /// <summary>
        /// cost[i] = seconds from standing at portal i to the goal, going through it; next[i] = the portal to take
        /// after it, -1 when the run to the goal comes next.
        /// </summary>
        void Ensure()
        {
            if (planned) return;
            planned = true;
            int n = links.Length;
            if (!haveGoal)
            {
                for (int i = 0; i < n; i++) { cost[i] = Inf; next[i] = -1; }
                return;
            }
            DateTime started = DateTime.UtcNow;
            heapSize = 0;
            bool[] done = new bool[n];
            for (int i = 0; i < n; i++)
            {
                cost[i] = Hop + extra[i] + ToGoal(tx[i], ty[i], tz[i], tzone[i], tmass[i]);
                next[i] = -1;
                if (cost[i] < Inf) Push(cost[i], i);
            }
            while (heapSize > 0)
            {
                double c;
                int j = Pop(out c);
                if (done[j] || c > cost[j]) continue;
                done[j] = true;
                int[] into;
                if (!byTo.TryGetValue(fzone[j], out into)) continue;
                double after = Hop + ThroughCost(fzone[j]) + cost[j];
                double jx = fx[j], jy = fy[j], jz = fz[j];
                int jzone = fzone[j], jmass = fmass[j];
                for (int a = 0; a < into.Length; a++)
                {
                    int i = into[a];
                    if (done[i]) continue;
                    double fixedPart = after + extra[i];
                    if (fixedPart >= cost[i]) continue;
                    double run = Run(tx[i], ty[i], tz[i], tzone[i], tmass[i], jx, jy, jz, jzone, jmass, cost[i] - fixedPart);
                    if (fixedPart + run < cost[i])
                    {
                        cost[i] = fixedPart + run;
                        next[i] = j;
                        Push(cost[i], i);
                    }
                }
            }
            Plans++;
            LastPlanMs = (DateTime.UtcNow - started).TotalMilliseconds;
        }

        // ------------------------------------------------------------------ the way from here

        /// <summary>
        /// The fastest way from a position. Null: no goal, or no way on record (you can't run there, and no portal
        /// or recall you have leads there). A route with no steps: you're already there.
        /// </summary>
        public Route Plan(AcPos me, IList<Recall> recalls)
        {
            if (!haveGoal) return null;
            Ensure();
            int zone = table.ZoneOf(me), mass = zone == 0 ? table.MassOf(me) : 0;
            double mx = me.GlobalX, my = me.GlobalY, mz = me.Z;
            double direct = ToGoal(mx, my, mz, zone, mass);
            double best = direct;
            int first = -1;
            Recall recall = null;

            int[] here;
            if (byFrom.TryGetValue(zone, out here))
                for (int a = 0; a < here.Length; a++)
                {
                    int i = here[a];
                    if (cost[i] >= best) continue;
                    double c = Run(mx, my, mz, zone, mass, fx[i], fy[i], fz[i], fzone[i], fmass[i], best - cost[i]) + cost[i];
                    if (c < best) { best = c; first = i; }
                }
            if (recalls != null)
                foreach (Recall r in recalls)
                {
                    int via;
                    double c = r.Seconds + Rest(r.To, out via);
                    if (c < best) { best = c; recall = r; first = via; }
                }
            if (double.IsPositiveInfinity(best)) return null;

            Route route = new Route();
            route.Seconds = best;
            route.Direct = direct;
            AcPos at = me;
            if (recall != null)
            {
                RouteStep s = new RouteStep();
                s.Kind = StepKind.Recall;
                s.Name = recall.Name;
                s.Recall = recall;
                s.Spot = recall.To;
                s.Zone = table.ZoneOf(recall.To);
                route.Steps.Add(s);
                at = recall.To;
            }
            for (int i = first, guard = 0; i >= 0 && guard < 64; i = next[i], guard++)
            {
                RouteStep s = new RouteStep();
                s.Kind = StepKind.Portal;
                s.Name = links[i].Name;
                s.Link = links[i];
                s.Spot = links[i].From;
                s.Zone = links[i].FromZone;
                s.Meters = Straight(at, links[i].From);
                route.Steps.Add(s);
                at = links[i].To;
            }
            if (!goalWhole)
            {
                RouteStep s = new RouteStep();
                s.Kind = StepKind.Run;
                s.Name = goalName;
                s.Spot = goal;
                s.Zone = goalZone;
                s.Meters = Straight(at, goal);
                route.Steps.Add(s);
            }
            return route;
        }

        /// <summary>From a spot a recall drops you on: seconds to the goal, and the first portal to take (-1: run).</summary>
        double Rest(AcPos spot, out int via)
        {
            int zone = table.ZoneOf(spot), mass = zone == 0 ? table.MassOf(spot) : 0;
            double x = spot.GlobalX, y = spot.GlobalY, z = spot.Z;
            double rest = ToGoal(x, y, z, zone, mass);
            via = -1;
            double through = ThroughCost(zone);
            int[] here;
            if (byFrom.TryGetValue(zone, out here))
                for (int a = 0; a < here.Length; a++)
                {
                    int i = here[a];
                    if (through + cost[i] >= rest) continue;
                    double c = through + Run(x, y, z, zone, mass, fx[i], fy[i], fz[i], fzone[i], fmass[i], rest - through - cost[i]) + cost[i];
                    if (c < rest) { rest = c; via = i; }
                }
            return rest;
        }

        /// <summary>Seconds for the trip from a position if it starts with this step. Infinity: it can't, from here.</summary>
        public double Via(AcPos me, RouteStep step)
        {
            if (!haveGoal || step == null) return Inf;
            Ensure();
            int zone = table.ZoneOf(me), mass = zone == 0 ? table.MassOf(me) : 0;
            double mx = me.GlobalX, my = me.GlobalY, mz = me.Z;
            switch (step.Kind)
            {
                case StepKind.Run:
                    return ToGoal(mx, my, mz, zone, mass);
                case StepKind.Recall:
                    {
                        int via;
                        return step.Recall.Seconds + Rest(step.Recall.To, out via);
                    }
                default:
                    {
                        int i = Array.IndexOf(links, step.Link);
                        if (i < 0) return Inf;
                        return Run(mx, my, mz, zone, mass, fx[i], fy[i], fz[i], fzone[i], fmass[i], Inf) + cost[i];
                    }
            }
        }

        /// <summary>
        /// Seconds to run straight to the goal from a position; infinity when you can't. Costs next to nothing:
        /// it doesn't need the map of the portals.
        /// </summary>
        public double DirectSeconds(AcPos me)
        {
            if (!haveGoal) return Inf;
            int zone = table.ZoneOf(me);
            return ToGoal(me.GlobalX, me.GlobalY, me.Z, zone, zone == 0 ? table.MassOf(me) : 0);
        }

        /// <summary>Seconds to run straight from one position to another, the way the planner counts it. Infinity: you can't.</summary>
        public double RunSeconds(AcPos a, AcPos b)
        {
            int az = table.ZoneOf(a), bz = table.ZoneOf(b);
            return Run(a.GlobalX, a.GlobalY, a.Z, az, az == 0 ? table.MassOf(a) : 0,
                       b.GlobalX, b.GlobalY, b.Z, bz, bz == 0 ? table.MassOf(b) : 0, Inf);
        }

        /// <summary>Meters between two points for telling a person: on the map outdoors, height included indoors.</summary>
        static double Straight(AcPos a, AcPos b)
        {
            return a.Indoors || b.Indoors ? Geo.Distance(a, b) : Geo.Distance2D(a, b);
        }
    }

    /// <summary>
    /// What a server taught us about its portals, one file per server: portals seen in the game that the table
    /// doesn't have (or has landing somewhere else), and portals taken off the routes with /wp route skip.
    /// </summary>
    public sealed class TravelNotes
    {
        public sealed class Gone
        {
            public string Name = "";
            public AcPos Pos;
        }

        public readonly List<PortalLink> Learned = new List<PortalLink>();
        public readonly List<Gone> Closed = new List<Gone>();
        string path;

        public string Path { get { return path; } }

        /// <summary>Reads the file. If it can't be read, both lists are left empty and the error is passed on.</summary>
        public void Load(string file)
        {
            path = file;
            Learned.Clear();
            Closed.Clear();
            if (file == null || !File.Exists(file)) return;
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                string[] f = line.Split('\t');
                try
                {
                    if (f[0] == "P" && f.Length >= 10)
                    {
                        PortalLink k = new PortalLink();
                        k.Name = f[1].Trim();
                        k.From = ReadPos(f, 2);
                        k.To = ReadPos(f, 6);
                        k.Learned = true;
                        if (k.Name.Length > 0) Learned.Add(k);
                    }
                    else if (f[0] == "X" && f.Length >= 6)
                    {
                        Gone g = new Gone();
                        g.Name = f[1].Trim();
                        g.Pos = ReadPos(f, 2);
                        Closed.Add(g);
                    }
                }
                catch (FormatException) { }
                catch (OverflowException) { }
            }
        }

        static AcPos ReadPos(string[] f, int i)
        {
            return new AcPos(uint.Parse(f[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                double.Parse(f[i + 1], CultureInfo.InvariantCulture),
                double.Parse(f[i + 2], CultureInfo.InvariantCulture),
                double.Parse(f[i + 3], CultureInfo.InvariantCulture));
        }

        static string PosText(AcPos p)
        {
            return p.Cell.ToString("X8") + "\t" + p.X.ToString("0.##", CultureInfo.InvariantCulture) + "\t"
                 + p.Y.ToString("0.##", CultureInfo.InvariantCulture) + "\t" + p.Z.ToString("0.##", CultureInfo.InvariantCulture);
        }

        public void Save()
        {
            if (path == null) return;
            List<string> lines = new List<string>();
            lines.Add("# WaypointMarker travel notes for this server.");
            lines.Add("# P = a portal seen in the game: name, where it stands, where it lands. X = a portal taken off the routes.");
            foreach (PortalLink k in Learned)
                lines.Add("P\t" + k.Name.Replace('\t', ' ') + "\t" + PosText(k.From) + "\t" + PosText(k.To));
            foreach (Gone g in Closed)
                lines.Add("X\t" + g.Name.Replace('\t', ' ') + "\t" + PosText(g.Pos));
            string dir = System.IO.Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllLines(path, lines.ToArray(), Encoding.UTF8);
        }

        /// <summary>Two spots are the same portal's spot: the same landblock, within so many meters.</summary>
        public static bool SameSpot(AcPos a, AcPos b, double within)
        {
            if (a.Indoors != b.Indoors) return false;
            if (a.Indoors && a.Block != b.Block) return false;      // dungeon landblocks share no coordinates
            return Geo.Distance(a, b) <= within;
        }

        public bool IsClosed(AcPos portalSpot)
        {
            foreach (Gone g in Closed) if (SameSpot(g.Pos, portalSpot, 3.0)) return true;
            return false;
        }

        /// <summary>The portal seen in the game that stands on this spot, or null.</summary>
        public PortalLink LearnedAt(AcPos portalSpot, double within)
        {
            foreach (PortalLink k in Learned) if (SameSpot(k.From, portalSpot, within)) return k;
            return null;
        }

        /// <summary>Notes a portal seen in the game. One already noted on the same spot is replaced.</summary>
        public PortalLink Learn(string name, AcPos from, AcPos to)
        {
            PortalLink k = LearnedAt(from, 2.0);
            if (k == null) { k = new PortalLink(); Learned.Add(k); }
            k.Name = string.IsNullOrEmpty(name) ? "Portal" : name;
            k.From = from;
            k.To = to;
            k.Learned = true;
            return k;
        }

        public void Close(string name, AcPos portalSpot)
        {
            if (IsClosed(portalSpot)) return;
            Gone g = new Gone();
            g.Name = name ?? "";
            g.Pos = portalSpot;
            Closed.Add(g);
        }
    }
}
