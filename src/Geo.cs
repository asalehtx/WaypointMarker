// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// Geo.cs - positions and distances. Pure math, no Decal types, so it runs in the offline tests.
using System;
using System.Globalization;

namespace WaypointMarker
{
    /// <summary>A position the way AC and ACE store it: landcell id + meters inside that landblock.</summary>
    public struct AcPos
    {
        public uint Cell;        // 0xXXYYCCCC: XX,YY = landblock, CCCC = cell (0x0001-0x0040 outdoors, 0x0100+ indoors)
        public double X, Y, Z;   // meters from the landblock's south-west corner; X east, Y north, Z up

        public AcPos(uint cell, double x, double y, double z) { Cell = cell; X = x; Y = y; Z = z; }

        public int BlockX { get { return (int)(Cell >> 24); } }
        public int BlockY { get { return (int)((Cell >> 16) & 0xFF); } }
        /// <summary>The landblock id, 0xXXYY.</summary>
        public int Block { get { return (int)(Cell >> 16); } }
        public bool Indoors { get { return (Cell & 0xFFFF) >= 0x0100; } }

        // Meters from the south-west corner of the world. One landblock is 192 m.
        public double GlobalX { get { return BlockX * 192.0 + X; } }
        public double GlobalY { get { return BlockY * 192.0 + Y; } }

        // In-game map coordinates (+ is north / east). One map unit is 240 m.
        public double NS { get { return Geo.ToMap(GlobalY); } }
        public double EW { get { return Geo.ToMap(GlobalX); } }

        /// <summary>Outdoor position from map coordinates (the wiki / GoArrow kind). Z has to come from somewhere else.</summary>
        public static AcPos FromMap(double ns, double ew, double z)
        {
            double gx = (ew + Geo.MapOffset) * 240.0, gy = (ns + Geo.MapOffset) * 240.0;
            int bx = Math.Max(0, Math.Min(254, (int)Math.Floor(gx / 192.0)));
            int by = Math.Max(0, Math.Min(254, (int)Math.Floor(gy / 192.0)));
            double x = gx - bx * 192.0, y = gy - by * 192.0;
            int cx = Math.Max(0, Math.Min(7, (int)(x / 24.0))), cy = Math.Max(0, Math.Min(7, (int)(y / 24.0)));
            uint cell = ((uint)bx << 24) | ((uint)by << 16) | (uint)(cx * 8 + cy + 1);
            return new AcPos(cell, x, y, z);
        }

        /// <summary>This position moved by some meters. Stays in the same landblock's numbering (X or Y may leave 0-192).</summary>
        public AcPos Offset(double east, double north, double up)
        {
            return new AcPos(Cell, X + east, Y + north, Z + up);
        }

        /// <summary>"24.9N 48.5E"</summary>
        public string MapText
        {
            get
            {
                double ns = NS, ew = EW;
                return Math.Abs(ns).ToString("0.0", CultureInfo.InvariantCulture) + (ns >= 0 ? "N " : "S ")
                     + Math.Abs(ew).ToString("0.0", CultureInfo.InvariantCulture) + (ew >= 0 ? "E" : "W");
            }
        }

        /// <summary>"0xBC9E0100 9.52 108.19 70.00": the form /wp takes back.</summary>
        public string LocText
        {
            get
            {
                return "0x" + Cell.ToString("X8") + " " + X.ToString("0.##", CultureInfo.InvariantCulture) + " "
                     + Y.ToString("0.##", CultureInfo.InvariantCulture) + " " + Z.ToString("0.##", CultureInfo.InvariantCulture);
            }
        }
    }

    public static class Geo
    {
        /// <summary>Decal's convention, the one its D3DService takes: map = meters / 240 - 101.95.</summary>
        public const double MapOffset = 101.95;
        public const double YardsPerMeter = 1.09361;

        public static double ToMap(double globalMeters) { return globalMeters / 240.0 - MapOffset; }

        /// <summary>Straight-line distance in meters, height included.</summary>
        public static double Distance(AcPos a, AcPos b)
        {
            double dx = b.GlobalX - a.GlobalX, dy = b.GlobalY - a.GlobalY, dz = b.Z - a.Z;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        /// <summary>
        /// Is b within that many meters of a, height included? The same answer as Distance(a, b) &lt;= meters, worked
        /// out without the square root: the map tests thousands of spots against one limit for every picture.
        /// </summary>
        public static bool Within(AcPos a, AcPos b, double meters)
        {
            double dx = b.GlobalX - a.GlobalX, dy = b.GlobalY - a.GlobalY, dz = b.Z - a.Z;
            return dx * dx + dy * dy + dz * dz <= meters * meters;
        }

        /// <summary>Distance on the map, ignoring height.</summary>
        public static double Distance2D(AcPos a, AcPos b)
        {
            double dx = b.GlobalX - a.GlobalX, dy = b.GlobalY - a.GlobalY;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// Where to draw the marker, as seen from an eye point: the game's camera, or your own eyes when the
        /// camera isn't known. Close targets get the marker at the real spot (hover meters above it).
        /// Far targets would sit past the client's draw distance, so the marker is pulled in along
        /// the line of sight to maxRange: same direction on screen, same size on screen.
        /// The marker stands in the 3D scene, so ground that rises between the eye and it would hide it. For far
        /// targets the aim is therefore tilted up a little (farLift meters per meter, fully from twice maxRange,
        /// fading in from maxRange so nothing jumps): the marker floats above the horizon in the right direction.
        /// The eye and the answer are in meters from the world's south-west corner (east, north, up).
        /// Returns how far from the eye it is drawn.
        /// </summary>
        public static double Place(double eyeX, double eyeY, double eyeZ, AcPos target, double hover, double maxRange, double farLift,
                                   out double x, out double y, out double z)
        {
            double ax = target.GlobalX - eyeX;
            double ay = target.GlobalY - eyeY;
            double az = (target.Z + hover) - eyeZ;
            double aim = Math.Sqrt(ax * ax + ay * ay + az * az);
            if (aim <= maxRange || aim < 0.001)
            {
                x = target.GlobalX;
                y = target.GlobalY;
                z = target.Z + hover;
                return aim;
            }

            double ux = ax / aim, uy = ay / aim, uz = az / aim;
            double w = Math.Min(1.0, (aim - maxRange) / maxRange);
            // The lift is for a level look across the land. Looking down on the spot from high above (the camera
            // zoomed far out), nothing stands in the way, and lifting the aim would only push the marker away from
            // the spot on screen: the steeper the look, the less of it.
            uz += farLift * w * Math.Sqrt(ux * ux + uy * uy);
            double n = Math.Sqrt(ux * ux + uy * uy + uz * uz);
            ux /= n; uy /= n; uz /= n;

            x = eyeX + ux * maxRange;
            y = eyeY + uy * maxRange;
            z = eyeZ + uz * maxRange;
            return maxRange;
        }

        public static string FormatDistance(double meters, bool yards)
        {
            if (yards)
            {
                double yd = meters * YardsPerMeter;
                if (yd >= 1760) return (yd / 1760.0).ToString("0.0", CultureInfo.InvariantCulture) + " mi";
                return Math.Round(yd).ToString("0", CultureInfo.InvariantCulture) + " yd";
            }
            if (meters >= 1000) return (meters / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " km";
            return Math.Round(meters).ToString("0", CultureInfo.InvariantCulture) + " m";
        }

        /// <summary>Compass word for a direction from a to b: "north-east".</summary>
        public static string Compass(AcPos a, AcPos b)
        {
            double dx = b.GlobalX - a.GlobalX, dy = b.GlobalY - a.GlobalY;
            if (Math.Abs(dx) < 0.5 && Math.Abs(dy) < 0.5) return "here";
            double deg = Math.Atan2(dx, dy) * 180.0 / Math.PI;       // 0 = north, 90 = east
            if (deg < 0) deg += 360.0;
            string[] names = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };
            return names[(int)Math.Floor((deg + 22.5) / 45.0) % 8];
        }
    }
}
