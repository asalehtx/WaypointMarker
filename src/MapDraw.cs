// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// MapDraw.cs - the map's picture (1.16), made pixel by pixel in plain numbers: a canvas with smooth-edged
// shapes and letters, the land in a mapmaker's colors with the hills shaded, and a dungeon's floors and walls
// as ink on vellum. No Decal types and no System.Drawing, so the offline tests draw the very same pictures.
// The land's colors by kind of ground and the way its hills are shaded follow the map style of Mattekar
// (MIT License, Copyright (c) 2026 Dan Wellman; see NOTICE.md). The letters are DejaVu Sans Bold (NOTICE.md).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;

namespace WaypointMarker
{
    /// <summary>A picture to draw on: W by H pixels as 0xFFRRGGBB, the top row first.</summary>
    public sealed class MapCanvas
    {
        public readonly int W, H;
        public readonly int[] Px;
        readonly int stride;
        readonly float[] acc;               // how much of each pixel the shape being laid down covers, as differences along the row
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;     // the pixels it touched
        float[] clipA = new float[64], clipB = new float[64];

        public MapCanvas(int w, int h)
        {
            if (w < 1 || h < 1 || w > 4096 || h > 4096) throw new ArgumentOutOfRangeException("w");
            W = w;
            H = h;
            Px = new int[w * h];
            stride = w + 2;
            acc = new float[stride * h];
        }

        public static int Rgb(int r, int g, int b) { return unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b; }

        public void Clear(int rgb)
        {
            rgb |= unchecked((int)0xFF000000);
            for (int i = 0; i < Px.Length; i++) Px[i] = rgb;
        }

        /// <summary>One pixel toward a color: alpha 0 leaves it, 255 replaces it. Off the picture: nothing.</summary>
        public void Blend(int x, int y, int rgb, int alpha)
        {
            if (x < 0 || y < 0 || x >= W || y >= H || alpha <= 0) return;
            Mix(y * W + x, rgb, alpha);
        }

        void Mix(int i, int rgb, int alpha)
        {
            if (alpha >= 255) { Px[i] = rgb | unchecked((int)0xFF000000); return; }
            int a = alpha + (alpha >> 7);       // 0..256
            int d = Px[i];
            int dr = (d >> 16) & 255, dg = (d >> 8) & 255, db = d & 255;
            int r = dr + ((((rgb >> 16) & 255) - dr) * a >> 8);
            int g = dg + ((((rgb >> 8) & 255) - dg) * a >> 8);
            int b = db + (((rgb & 255) - db) * a >> 8);
            Px[i] = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
        }

        /// <summary>A box of whole pixels, from (left, top) up to but not counting (right, bottom).</summary>
        public void Box(int left, int top, int right, int bottom, int rgb, int alpha)
        {
            if (left < 0) left = 0;
            if (top < 0) top = 0;
            if (right > W) right = W;
            if (bottom > H) bottom = H;
            for (int y = top; y < bottom; y++)
                for (int x = left; x < right; x++) Mix(y * W + x, rgb, alpha);
        }

        // ------------------------------------------------------------------ shapes with smooth edges

        /// <summary>
        /// Lays down a closed outline (x0, y0, x1, y1 ... for count corners) to be painted with Paint. Several
        /// outlines laid down before one Paint make one shape: where they overlap they are still one layer of
        /// paint, whichever way round each was given.
        /// </summary>
        public void Path(float[] xy, int count) { Lay(xy, count, false); }

        /// <summary>An outline that cuts its inside out of what Path laid down before the same Paint: a ring's middle.</summary>
        public void Hole(float[] xy, int count) { Lay(xy, count, true); }

        void Lay(float[] xy, int count, bool hole)
        {
            if (count < 3) return;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                float x = xy[i * 2], y = xy[i * 2 + 1];
                if (float.IsNaN(x) || float.IsNaN(y)) return;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
            if (maxX <= 0 || maxY <= 0 || minX >= W || minY >= H) return;
            float[] p = xy;
            int n = count;
            if (minX < 0 || minY < 0 || maxX > W || maxY > H)
            {
                // cut to the picture, one edge of it after another
                if (clipA.Length < (count + 8) * 4) { clipA = new float[(count + 8) * 4]; clipB = new float[(count + 8) * 4]; }
                n = Cut(xy, count, clipA, 0, 0f, true);
                n = Cut(clipA, n, clipB, 0, (float)W, false);
                n = Cut(clipB, n, clipA, 1, 0f, true);
                n = Cut(clipA, n, clipB, 1, (float)H, false);
                p = clipB;
                if (n < 3) return;
                minX = Math.Max(minX, 0); minY = Math.Max(minY, 0); maxX = Math.Min(maxX, W); maxY = Math.Min(maxY, H);
            }
            // Which way round it runs decides the sign of what it adds: every outline is laid down the same
            // way round (a hole the other way), so that they add up instead of cancelling.
            double area = 0;
            for (int i = 0; i < n; i++)
            {
                int j = i + 1 == n ? 0 : i + 1;
                area += p[i * 2] * (double)p[j * 2 + 1] - p[j * 2] * (double)p[i * 2 + 1];
            }
            bool flip = (area > 0) != hole;
            for (int i = 0; i < n; i++)
            {
                int j = i + 1 == n ? 0 : i + 1;
                if (flip) Edge(p[j * 2], p[j * 2 + 1], p[i * 2], p[i * 2 + 1]);
                else Edge(p[i * 2], p[i * 2 + 1], p[j * 2], p[j * 2 + 1]);
            }
            int bx0 = (int)Math.Floor(minX), by0 = (int)Math.Floor(minY), bx1 = (int)Math.Ceiling(maxX) + 1, by1 = (int)Math.Ceiling(maxY);
            if (bx0 < x0) x0 = bx0;
            if (by0 < y0) y0 = by0;
            if (bx1 > x1) x1 = bx1;
            if (by1 > y1) y1 = by1;
        }

        /// <summary>Keeps the part of an outline on one side of a line x = at or y = at (axis 0 or 1).</summary>
        static int Cut(float[] src, int n, float[] dst, int axis, float at, bool keepAbove)
        {
            int m = 0;
            for (int i = 0; i < n; i++)
            {
                int j = i + 1 == n ? 0 : i + 1;
                float ax = src[i * 2], ay = src[i * 2 + 1], bx = src[j * 2], by = src[j * 2 + 1];
                float av = axis == 0 ? ax : ay, bv = axis == 0 ? bx : by;
                bool ain = keepAbove ? av >= at : av <= at, bin = keepAbove ? bv >= at : bv <= at;
                if (ain) { dst[m * 2] = ax; dst[m * 2 + 1] = ay; m++; }
                if (ain != bin)
                {
                    float t = (at - av) / (bv - av);
                    dst[m * 2] = axis == 0 ? at : ax + (bx - ax) * t;
                    dst[m * 2 + 1] = axis == 1 ? at : ay + (by - ay) * t;
                    m++;
                }
            }
            return m;
        }

        /// <summary>
        /// One edge of an outline into the cover sums: for each row it crosses, how much of each pixel lies to
        /// its right, kept as differences so a row is summed up once when the shape is painted.
        /// </summary>
        void Edge(float ax, float ay, float bx, float by)
        {
            if (ay == by) return;
            float dir = 1f;
            if (ay > by)
            {
                float t = ax; ax = bx; bx = t;
                t = ay; ay = by; by = t;
                dir = -1f;
            }
            float dxdy = (bx - ax) / (by - ay);
            float x = ax < 0 ? 0 : ax > W ? W : ax;
            int yEnd = Math.Min(H, (int)Math.Ceiling(by));
            for (int y = (int)ay; y < yEnd; y++)
            {
                int row = y * stride;
                float dy = Math.Min(y + 1, by) - Math.Max(y, ay);
                float xNext = x + dxdy * dy;
                if (xNext < 0) xNext = 0;               // (rounding may carry it a hair past the picture's edge)
                else if (xNext > W) xNext = W;
                float d = dy * dir;
                float xa = x < xNext ? x : xNext, xb = x < xNext ? xNext : x;
                float xaFloor = (float)Math.Floor(xa);
                int xai = (int)xaFloor;
                float xbCeil = (float)Math.Ceiling(xb);
                int xbi = (int)xbCeil;
                if (xbi <= xai + 1)
                {
                    float mid = 0.5f * (x + xNext) - xaFloor;
                    acc[row + xai] += d - d * mid;
                    acc[row + xai + 1] += d * mid;
                }
                else
                {
                    float s = 1f / (xb - xa);
                    float f0 = xa - xaFloor;
                    float a0 = 0.5f * s * (1f - f0) * (1f - f0);
                    float f1 = xb - xbCeil + 1f;
                    float am = 0.5f * s * f1 * f1;
                    acc[row + xai] += d * a0;
                    if (xbi == xai + 2) acc[row + xai + 1] += d * (1f - a0 - am);
                    else
                    {
                        float a1 = s * (1.5f - f0);
                        acc[row + xai + 1] += d * (a1 - a0);
                        for (int xi = xai + 2; xi < xbi - 1; xi++) acc[row + xi] += d * s;
                        float a2 = a1 + (xbi - xai - 3) * s;
                        acc[row + xbi - 1] += d * (1f - a2 - am);
                    }
                    acc[row + xbi] += d * am;
                }
                x = xNext;
            }
        }

        /// <summary>Paints what was laid down with Path in one color, and starts afresh.</summary>
        public void Paint(int rgb, int alpha)
        {
            if (x1 < x0 || y1 < y0) { x0 = y0 = int.MaxValue; x1 = y1 = int.MinValue; return; }
            int left = Math.Max(0, x0), right = Math.Min(W + 1, x1), top = Math.Max(0, y0), bottom = Math.Min(H, y1);
            for (int y = top; y < bottom; y++)
            {
                int row = y * stride, line = y * W;
                float sum = 0;
                for (int x = left; x <= right; x++)
                {
                    sum += acc[row + x];
                    acc[row + x] = 0;
                    if (x >= W) continue;
                    float cover = sum < 0 ? -sum : sum;
                    if (cover < 0.004f) continue;
                    if (cover > 1f) cover = 1f;
                    int a = (int)(cover * alpha + 0.5f);
                    if (a > 0) Mix(line + x, rgb, a);
                }
            }
            x0 = y0 = int.MaxValue;
            x1 = y1 = int.MinValue;
        }

        public void Polygon(float[] xy, int count, int rgb, int alpha)
        {
            Path(xy, count);
            Paint(rgb, alpha);
        }

        readonly float[] quad = new float[8];

        /// <summary>A straight stroke so many pixels wide.</summary>
        public void Line(float ax, float ay, float bx, float by, float width, int rgb, int alpha)
        {
            LinePath(ax, ay, bx, by, width);
            Paint(rgb, alpha);
        }

        /// <summary>A stroke laid down for Paint: many of them painted at once don't darken where they cross.</summary>
        public void LinePath(float ax, float ay, float bx, float by, float width)
        {
            float dx = bx - ax, dy = by - ay;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 0.001f) return;
            float h = width * 0.5f, nx = -dy / len * h, ny = dx / len * h;
            quad[0] = ax + nx; quad[1] = ay + ny;
            quad[2] = bx + nx; quad[3] = by + ny;
            quad[4] = bx - nx; quad[5] = by - ny;
            quad[6] = ax - nx; quad[7] = ay - ny;
            Path(quad, 4);
        }

        float[] round = new float[2 * 64];

        /// <summary>A circle laid down for Paint; as a hole, it cuts its inside out of what was laid down before.</summary>
        public void DiscPath(float cx, float cy, float r, bool hole)
        {
            if (r <= 0) return;
            int n = Math.Max(8, Math.Min(64, (int)(8 + r * 2)));
            for (int i = 0; i < n; i++)
            {
                double t = i * 2 * Math.PI / n;
                round[i * 2] = cx + (float)(Math.Cos(t) * r);
                round[i * 2 + 1] = cy + (float)(Math.Sin(t) * r);
            }
            Lay(round, n, hole);
        }

        public void Disc(float cx, float cy, float r, int rgb, int alpha)
        {
            DiscPath(cx, cy, r, false);
            Paint(rgb, alpha);
        }

        /// <summary>A circle line: r to its outer edge, so many pixels thick.</summary>
        public void Ring(float cx, float cy, float r, float thick, int rgb, int alpha)
        {
            DiscPath(cx, cy, r, false);
            if (r - thick > 0.2f) DiscPath(cx, cy, r - thick, true);
            Paint(rgb, alpha);
        }
    }

    /// <summary>The map's letters: small pictures of each character at two sizes (res/mapfont.bin.gz, made by tools/make_font.py).</summary>
    public sealed class MapFont
    {
        sealed class Glyph
        {
            public int Advance, Left, Top, W, H;
            public byte[] Ink;
        }

        sealed class Face
        {
            public int Size, Ascent, Descent, Line;
            public readonly Glyph[] Glyphs = new Glyph[256];
        }

        Face[] faces = new Face[0];

        public int Faces { get { return faces.Length; } }

        public static MapFont LoadGzip(Stream gz)
        {
            using (GZipStream z = new GZipStream(gz, CompressionMode.Decompress))
            {
                MemoryStream all = new MemoryStream();
                byte[] buf = new byte[8192];
                int n;
                while ((n = z.Read(buf, 0, buf.Length)) > 0) all.Write(buf, 0, n);
                return Parse(all.ToArray());
            }
        }

        public static MapFont Parse(byte[] d)
        {
            if (d == null || d.Length < 5 || d[0] != 'W' || d[1] != 'M' || d[2] != 'F' || d[3] != '1') throw new FormatException("not the map's letters");
            MapFont font = new MapFont();
            int o = 5;
            font.faces = new Face[d[4]];
            for (int f = 0; f < font.faces.Length; f++)
            {
                Face face = new Face();
                face.Size = d[o]; face.Ascent = d[o + 1]; face.Descent = d[o + 2]; face.Line = d[o + 3];
                int count = d[o + 4] | (d[o + 5] << 8);
                o += 6;
                for (int i = 0; i < count; i++)
                {
                    int ch = d[o] | (d[o + 1] << 8);
                    Glyph g = new Glyph();
                    g.Advance = d[o + 2];
                    g.Left = (sbyte)d[o + 3];
                    g.Top = (sbyte)d[o + 4];
                    g.W = d[o + 5];
                    g.H = d[o + 6];
                    o += 7;
                    g.Ink = new byte[g.W * g.H];
                    Buffer.BlockCopy(d, o, g.Ink, 0, g.Ink.Length);
                    o += g.Ink.Length;
                    if (ch < 256) face.Glyphs[ch] = g;
                }
                font.faces[f] = face;
            }
            return font;
        }

        Glyph Of(Face face, char c)
        {
            if (c == '’' || c == '‘') c = '\'';         // curly quotes as the straight one
            Glyph g = c < 256 ? face.Glyphs[c] : null;
            return g ?? face.Glyphs['?'];
        }

        /// <summary>How tall a line of a face is, top of the tallest letter to the bottom of a g.</summary>
        public int LineHeight(int face) { return face < faces.Length ? faces[face].Line : 0; }
        public int Ascent(int face) { return face < faces.Length ? faces[face].Ascent : 0; }

        /// <summary>How many pixels wide a text comes out.</summary>
        public int Measure(int face, string text)
        {
            if (face >= faces.Length || text == null) return 0;
            int w = 0;
            foreach (char c in text)
            {
                Glyph g = Of(faces[face], c);
                if (g != null) w += g.Advance;
            }
            return w;
        }

        /// <summary>
        /// Writes a text with its top left corner at (x, y). With edgeAlpha above 0 the text gets a rim of the edge
        /// color one pixel wide first, so it reads on any ground: the letters' ink grown by a pixel each way, laid
        /// once (1.17; as Mattekar's labels are outlined), not the letters stamped eight times over.
        /// </summary>
        public void Draw(MapCanvas c, int face, int x, int y, string text, int rgb, int alpha, int edgeRgb, int edgeAlpha)
        {
            if (face >= faces.Length || text == null) return;
            Face f = faces[face];
            if (edgeAlpha <= 0) { Run(c, f, x, y, text, rgb, alpha); return; }
            // the text's ink in a box of its own, a pixel of room all round
            int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue, pen = 0;
            foreach (char ch in text)
            {
                Glyph g = Of(f, ch);
                if (g == null) continue;
                if (g.W > 0 && g.H > 0)
                {
                    int gx = pen + g.Left, gy = f.Ascent - g.Top;
                    if (gx < minX) minX = gx;
                    if (gx + g.W > maxX) maxX = gx + g.W;
                    if (gy < minY) minY = gy;
                    if (gy + g.H > maxY) maxY = gy + g.H;
                }
                pen += g.Advance;
            }
            if (minX == int.MaxValue) return;
            int bw = maxX - minX + 2, bh = maxY - minY + 2, ox = 1 - minX, oy = 1 - minY;
            byte[] ink = new byte[bw * bh];
            pen = 0;
            foreach (char ch in text)
            {
                Glyph g = Of(f, ch);
                if (g == null) continue;
                int gx = pen + g.Left + ox, gy = f.Ascent - g.Top + oy;
                for (int row = 0; row < g.H; row++)
                    for (int col = 0; col < g.W; col++)
                    {
                        int v = g.Ink[row * g.W + col];
                        if (v == 0) continue;
                        int at = (gy + row) * bw + gx + col;
                        int sum = ink[at] + v;
                        ink[at] = (byte)(sum > 255 ? 255 : sum);
                    }
                pen += g.Advance;
            }
            // the rim: under each pixel, the most ink within a pixel of it; then the letters over it
            int left = x - ox, top = y - oy;
            for (int py = 0; py < bh; py++)
            {
                int cy = top + py;
                if (cy < 0 || cy >= c.H) continue;
                for (int px = 0; px < bw; px++)
                {
                    int most = 0;
                    for (int dy = py - 1; dy <= py + 1; dy++)
                    {
                        if (dy < 0 || dy >= bh) continue;
                        for (int dx = px - 1; dx <= px + 1; dx++)
                        {
                            if (dx < 0 || dx >= bw) continue;
                            int v = ink[dy * bw + dx];
                            if (v > most) most = v;
                        }
                    }
                    if (most != 0) c.Blend(left + px, cy, edgeRgb, most * edgeAlpha / 255);
                }
            }
            for (int py = 0; py < bh; py++)
            {
                int cy = top + py;
                if (cy < 0 || cy >= c.H) continue;
                for (int px = 0; px < bw; px++)
                {
                    int v = ink[py * bw + px];
                    if (v != 0) c.Blend(left + px, cy, rgb, v * alpha / 255);
                }
            }
        }

        void Run(MapCanvas c, Face f, int x, int y, string text, int rgb, int alpha)
        {
            int pen = x;
            foreach (char ch in text)
            {
                Glyph g = Of(f, ch);
                if (g == null) continue;
                int gx = pen + g.Left, gy = y + f.Ascent - g.Top;
                for (int row = 0; row < g.H; row++)
                {
                    int py = gy + row;
                    if (py < 0 || py >= c.H) continue;
                    for (int col = 0; col < g.W; col++)
                    {
                        int ink = g.Ink[row * g.W + col];
                        if (ink != 0) c.Blend(gx + col, py, rgb, ink * alpha / 255);
                    }
                }
                pen += g.Advance;
            }
        }
    }

    /// <summary>What part of the world a picture shows: its middle in meters, and how many meters one pixel is.</summary>
    public struct MapLook
    {
        public double X, Y;             // the middle: meters east and north (of the world's corner, or of a dungeon's landblock)
        public double Mpp;              // meters per pixel
        public int W, H;

        public MapLook(double x, double y, double mpp, int w, int h) { X = x; Y = y; Mpp = mpp; W = w; H = h; }

        /// <summary>Where a spot comes on the picture: pixels from its left and top edges. North is up.</summary>
        public float Px(double east) { return (float)(W * 0.5 + (east - X) / Mpp); }
        public float Py(double north) { return (float)(H * 0.5 - (north - Y) / Mpp); }
        /// <summary>And the spot under a pixel.</summary>
        public double East(double px) { return X + (px - W * 0.5) * Mpp; }
        public double North(double py) { return Y - (py - H * 0.5) * Mpp; }
    }

    /// <summary>
    /// Paints the land. Each kind of ground has its color; the ground between corners of different kinds runs
    /// from one color to the other; hills are lit from the north-west. Seen from far, ready-made smaller
    /// pictures of the world are used (a half and a quarter as fine), so a pixel shows the average of the
    /// ground under it and not one corner picked from many.
    /// </summary>
    public sealed class LandPainter
    {
        /// <summary>The colors by kind of ground, 0-31 (Mattekar's map style: growing ground green, bare earth tan to brown, rock grey, sand pale, snow and ice white to blue).</summary>
        static readonly int[] Palette =
        {
            0x949088, 0x7A9C56, 0xCEE2E8, 0x548A44, 0x5E7A60, 0x6A6042, 0x483E46, 0xA48860,
            0x8E865C, 0x84985A, 0xCDB870, 0xC0BAA8, 0xB0A68C, 0x9C9484, 0x868A74, 0xF0F3F5,
            0x4585AA, 0x437E9D, 0x4E8FB2, 0x4282A6, 0x2D608B, 0x386038, 0x4585AA, 0x5C685A,
            0xAA7252, 0x4E4846, 0x563E36, 0xACD2E4, 0x6E8648, 0x4A623A, 0x847A54, 0x988C7A,
        };
        public const int RoadColor = 0xCDB884, BuildingFill = 0xE1D8C2, BuildingEdge = 0x4B443D, DeepSea = 0x2D608B;
        /// <summary>A road reaches this many meters to each side of the line between two road corners.</summary>
        public const float RoadHalf = 5f;
        public const float BuildingSide = 9f;

        readonly LandData land;
        readonly byte[] light;              // how bright each corner's slope is, in steps up or down from flat ground's
        public const float ShadeLow = 0.70f, ShadeHigh = 1.12f;
        /// <summary>Flat ground's light as it is kept (its brightness is 1: the color as it is), and what one step more is worth.</summary>
        public const int FlatLight = 182;
        public const float LightStep = (ShadeHigh - ShadeLow) / 255f;
        readonly int[] half, quarter;       // the world at 48 m and at 96 m a pixel
        const int HalfSide = 1020, QuarterSide = 510;
        readonly float[] roads;             // x0, y0, x1, y1 in meters for each stretch of road between two corners

        public int RoadStretches { get { return roads.Length / 4; } }

        public static int ColorOf(int ground) { return Palette[ground & 31]; }

        static bool Water(int ground) { return (ground >= 16 && ground <= 20) || ground == 22; }

        public LandPainter(LandData land)
        {
            this.land = land;
            // Each corner's light from the slope through it (its neighbors on both sides). A picture takes its
            // light from between the four corners around a spot, so hills come out rounded, not in facets.
            int n = LandData.Side;
            light = new byte[n * n];
            for (int gy = 0; gy < n; gy++)
                for (int gx = 0; gx < n; gx++)
                {
                    float s = 1f;
                    if (!Water(land.GroundAt(gx, gy)))
                    {
                        int xl = gx > 0 ? gx - 1 : gx, xr = gx + 1 < n ? gx + 1 : gx, yl = gy > 0 ? gy - 1 : gy, yr = gy + 1 < n ? gy + 1 : gy;
                        float ex = (land.HeightAt(xr, gy) - land.HeightAt(xl, gy)) / ((xr - xl) * 24f);
                        float ny = (land.HeightAt(gx, yr) - land.HeightAt(gx, yl)) / ((yr - yl) * 24f);
                        s = Shade(ex, ny);
                    }
                    double steps = Math.Round((s - 1f) / LightStep) + FlatLight;
                    light[gy * n + gx] = (byte)(steps < 0 ? 0 : steps > 255 ? 255 : steps);
                }
            half = new int[HalfSide * HalfSide];
            quarter = new int[QuarterSide * QuarterSide];
            for (int y = 0; y < HalfSide; y++)
                for (int x = 0; x < HalfSide; x++)
                {
                    int r = 0, g = 0, b = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        int c = CornerColor(x * 2 + (k & 1), y * 2 + (k >> 1));
                        r += (c >> 16) & 255; g += (c >> 8) & 255; b += c & 255;
                    }
                    half[y * HalfSide + x] = ((r + 2) >> 2 << 16) | ((g + 2) >> 2 << 8) | ((b + 2) >> 2);
                }
            for (int y = 0; y < QuarterSide; y++)
                for (int x = 0; x < QuarterSide; x++)
                {
                    int r = 0, g = 0, b = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        int c = half[(y * 2 + (k >> 1)) * HalfSide + x * 2 + (k & 1)];
                        r += (c >> 16) & 255; g += (c >> 8) & 255; b += c & 255;
                    }
                    quarter[y * QuarterSide + x] = ((r + 2) >> 2 << 16) | ((g + 2) >> 2 << 8) | ((b + 2) >> 2);
                }

            List<float> stretches = new List<float>();
            int S = LandData.Side;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    if (!land.RoadAt(x, y)) continue;
                    bool east = x + 1 < S && land.RoadAt(x + 1, y), north = y + 1 < S && land.RoadAt(x, y + 1);
                    if (east) Add(stretches, x, y, x + 1, y);
                    if (north) Add(stretches, x, y, x, y + 1);
                    // across a cell, where only the two opposite corners are road
                    if (!east && !north && x + 1 < S && y + 1 < S && land.RoadAt(x + 1, y + 1)) Add(stretches, x, y, x + 1, y + 1);
                    if (x > 0 && y + 1 < S && land.RoadAt(x - 1, y + 1) && !land.RoadAt(x - 1, y) && !north) Add(stretches, x, y, x - 1, y + 1);
                }
            roads = stretches.ToArray();
            ChainRoads();
        }

        // ---------------------------------------------------------------- the roads, close (1.17)

        /// <summary>The roads as lines through their corners, each rounded (three cuts of Chaikin's), for the close zooms.</summary>
        float[][] chains = new float[0][];
        float[] chainBox = new float[0];        // left, bottom, right, top of each, in meters
        public int RoadChains { get { return chains.Length; } }
        /// <summary>For the tests: chain k's points, x and y in meters.</summary>
        public float[] RoadChain(int k) { return chains[k]; }
        public const int RoadCuts = 3;

        /// <summary>
        /// Joins the stretches into lines that run from a road's end or fork to the next (or round a loop), and rounds
        /// each: a corner of the grid becomes a bend. A line's ends stay where they are, so the roads still meet.
        /// </summary>
        void ChainRoads()
        {
            chains = Chains(roads, LandData.Side, RoadCuts);
            chainBox = new float[chains.Length * 4];
            for (int k = 0; k < chains.Length; k++)
            {
                float[] c = chains[k];
                float l = float.MaxValue, b = float.MaxValue, r = float.MinValue, t = float.MinValue;
                for (int i = 0; i + 1 < c.Length; i += 2)
                {
                    if (c[i] < l) l = c[i];
                    if (c[i] > r) r = c[i];
                    if (c[i + 1] < b) b = c[i + 1];
                    if (c[i + 1] > t) t = c[i + 1];
                }
                chainBox[k * 4] = l; chainBox[k * 4 + 1] = b; chainBox[k * 4 + 2] = r; chainBox[k * 4 + 3] = t;
            }
        }

        /// <summary>
        /// Stretches of road (x0, y0, x1, y1 in meters, on corners 24 m apart, side corners a row) joined into lines that
        /// run from a road's end or fork to the next, or round a loop, each rounded by so many cuts.
        /// </summary>
        public static float[][] Chains(float[] stretches, int side, int cuts)
        {
            int n = stretches.Length / 4;
            Dictionary<int, List<int>> at = new Dictionary<int, List<int>>();
            for (int k = 0; k < n; k++)
            {
                for (int e = 0; e < 2; e++)
                {
                    int node = Node(stretches[k * 4 + e * 2], stretches[k * 4 + e * 2 + 1], side);
                    List<int> l;
                    if (!at.TryGetValue(node, out l)) { l = new List<int>(2); at[node] = l; }
                    l.Add(k);
                }
            }
            bool[] used = new bool[n];
            List<float[]> found = new List<float[]>();
            List<float> pts = new List<float>();
            // first from every end and fork, then round what is left (loops)
            for (int pass = 0; pass < 2; pass++)
                foreach (KeyValuePair<int, List<int>> kv in at)
                {
                    if (pass == 0 && kv.Value.Count == 2) continue;
                    foreach (int first in kv.Value)
                    {
                        if (used[first]) continue;
                        pts.Clear();
                        int node = kv.Key, edge = first;
                        pts.Add((node % side) * 24f); pts.Add((node / side) * 24f);
                        while (true)
                        {
                            used[edge] = true;
                            int a = Node(stretches[edge * 4], stretches[edge * 4 + 1], side), b = Node(stretches[edge * 4 + 2], stretches[edge * 4 + 3], side);
                            node = a == node ? b : a;
                            pts.Add((node % side) * 24f); pts.Add((node / side) * 24f);
                            List<int> next = at[node];
                            if (next.Count != 2) break;
                            edge = next[0] == edge ? next[1] : next[0];
                            if (used[edge]) break;
                        }
                        found.Add(Round(pts.ToArray(), cuts));
                    }
                }
            return found.ToArray();
        }

        static int Node(float x, float y, int side) { return (int)Math.Round(y / 24f) * side + (int)Math.Round(x / 24f); }

        /// <summary>
        /// A line rounded by Chaikin's cuts: each piece kept from a quarter to three quarters of its length, so a
        /// corner is cut off and, cut again, becomes a curve. A line that comes back to its start is a loop and is
        /// rounded all the way round; any other keeps its two ends.
        /// </summary>
        public static float[] Round(float[] line, int cuts)
        {
            int count = line.Length / 2;
            if (count < 3) return line;
            bool loop = line[0] == line[line.Length - 2] && line[1] == line[line.Length - 1];
            float[] p = line;
            for (int cut = 0; cut < cuts; cut++)
            {
                int m = p.Length / 2;
                List<float> o = new List<float>(m * 4);
                if (!loop) { o.Add(p[0]); o.Add(p[1]); }
                for (int i = 0; i + 1 < m; i++)
                {
                    float ax = p[i * 2], ay = p[i * 2 + 1], bx = p[i * 2 + 2], by = p[i * 2 + 3];
                    if (loop || i > 0) { o.Add(ax * 0.75f + bx * 0.25f); o.Add(ay * 0.75f + by * 0.25f); }
                    if (loop || i + 2 < m) { o.Add(ax * 0.25f + bx * 0.75f); o.Add(ay * 0.25f + by * 0.75f); }
                }
                if (loop) { o.Add(o[0]); o.Add(o[1]); }
                else { o.Add(p[p.Length - 2]); o.Add(p[p.Length - 1]); }
                p = o.ToArray();
            }
            return p;
        }

        /// <summary>
        /// Close in, the roads drawn along their rounded lines, the color softening off a road's edge over a couple
        /// of pixels (as on Mattekar's map, where a road is the ground's color worn into the grass). Each stretch of
        /// a road in sight is one outline, its two sides offset from the line through its corners, so a bend has no
        /// seams; a road's ends are round.
        /// </summary>
        void PaintRoundRoads(MapCanvas c, MapLook look, float width)
        {
            double left = look.East(-width - 4), right = look.East(c.W + width + 4), bottom = look.North(c.H + width + 4), top = look.North(-width - 4);
            for (int pass = 0; pass < 2; pass++)
            {
                float w = pass == 0 ? width + RoadSoft : width;
                bool any = false;
                for (int k = 0; k < chains.Length; k++)
                {
                    if (chainBox[k * 4 + 2] < left || chainBox[k * 4] > right || chainBox[k * 4 + 3] < bottom || chainBox[k * 4 + 1] > top) continue;
                    float[] pts = chains[k];
                    int count = pts.Length / 2, run = -1;
                    // (a long road is mostly out of sight: each run of pieces in it is laid down on its own)
                    for (int i = 1; i <= count; i++)
                    {
                        bool seen = false;
                        if (i < count)
                        {
                            float ax = pts[i * 2 - 2], ay = pts[i * 2 - 1], bx = pts[i * 2], by = pts[i * 2 + 1];
                            seen = !((ax < left && bx < left) || (ax > right && bx > right) || (ay < bottom && by < bottom) || (ay > top && by > top));
                        }
                        if (seen && run < 0) run = i - 1;
                        if (!seen && run >= 0)
                        {
                            Stroke(c, look, pts, run, i - 1, w * 0.5f, run == 0, i - 1 == count - 1);
                            run = -1;
                            any = true;
                        }
                    }
                }
                if (any) c.Paint(RoadColor, pass == 0 ? RoadSoftAlpha : RoadAlpha);
            }
        }

        float[] strokeLine = new float[64], strokeLeft = new float[64], strokeRight = new float[64], strokeOutline = new float[128];

        /// <summary>The line through points from to to (of a chain) on the picture, its outline half pixels to each side laid down; a round end at either end that is the road's own.</summary>
        void Stroke(MapCanvas c, MapLook look, float[] pts, int from, int to, float half, bool startEnd, bool lastEnd)
        {
            int n = to - from + 1;
            if (n < 2) return;
            if (strokeLine.Length < n * 2) { strokeLine = new float[n * 4]; strokeLeft = new float[n * 4]; strokeRight = new float[n * 4]; strokeOutline = new float[n * 8]; }
            for (int j = 0; j < n; j++) { strokeLine[j * 2] = look.Px(pts[(from + j) * 2]); strokeLine[j * 2 + 1] = look.Py(pts[(from + j) * 2 + 1]); }
            Outline(strokeLine, n, half, strokeLeft, strokeRight, strokeOutline);
            c.Path(strokeOutline, 2 * n);
            if (startEnd) c.DiscPath(strokeLine[0], strokeLine[1], half, false);
            if (lastEnd) c.DiscPath(strokeLine[n * 2 - 2], strokeLine[n * 2 - 1], half, false);
        }

        /// <summary>
        /// The outline of a line of n points (x, y), half to each side of it: left and right get the two sides, outline
        /// the one, the left side out and the right one back (2n points). At a bend a side's corner is as far out as keeps
        /// it half from both pieces, no further than twice that; a side that would fold back on itself at a tight bend is
        /// held where it was instead, so the outline never crosses itself.
        /// </summary>
        public static void Outline(float[] line, int n, float half, float[] left, float[] right, float[] outline)
        {
            float px = 0, py = 0;
            for (int j = 0; j < n; j++)
            {
                float x = line[j * 2], y = line[j * 2 + 1];
                // the way in and the way out (at an end, the one there is)
                float ix = 0, iy = 0, ox = 0, oy = 0;
                if (j > 0) { ix = x - px; iy = y - py; }
                if (j + 1 < n) { ox = line[j * 2 + 2] - x; oy = line[j * 2 + 3] - y; }
                if (j == 0) { ix = ox; iy = oy; }
                if (j + 1 == n) { ox = ix; oy = iy; }
                float li = (float)Math.Sqrt(ix * ix + iy * iy), lo = (float)Math.Sqrt(ox * ox + oy * oy);
                if (li > 1e-6f) { ix /= li; iy /= li; }
                if (lo > 1e-6f) { ox /= lo; oy /= lo; }
                float tx = ix + ox, ty = iy + oy, lt = (float)Math.Sqrt(tx * tx + ty * ty);
                if (lt < 1e-4f) { tx = ix; ty = iy; lt = 1f; }
                tx /= lt; ty /= lt;
                float cos = -ty * -iy + tx * ix;
                float reach = half / Math.Max(cos, 0.5f);
                float nx = -ty * reach, ny = tx * reach;
                float lx = x + nx, ly = y + ny, rx = x - nx, ry = y - ny;
                if (j > 0)
                {
                    // (a side that would run backwards here stays where it was)
                    float dx = x - px, dy = y - py;
                    if ((lx - left[j * 2 - 2]) * dx + (ly - left[j * 2 - 1]) * dy <= 0) { lx = left[j * 2 - 2]; ly = left[j * 2 - 1]; }
                    if ((rx - right[j * 2 - 2]) * dx + (ry - right[j * 2 - 1]) * dy <= 0) { rx = right[j * 2 - 2]; ry = right[j * 2 - 1]; }
                }
                left[j * 2] = lx; left[j * 2 + 1] = ly;
                right[j * 2] = rx; right[j * 2 + 1] = ry;
                px = x; py = y;
            }
            for (int j = 0; j < n; j++)
            {
                outline[j * 2] = left[j * 2]; outline[j * 2 + 1] = left[j * 2 + 1];
                outline[(2 * n - 1 - j) * 2] = right[j * 2]; outline[(2 * n - 1 - j) * 2 + 1] = right[j * 2 + 1];
            }
        }

        /// <summary>A road's soft edge: this many pixels wider in all than the road, at this strength; the road at its own.</summary>
        public const float RoadSoft = 3f;
        public const int RoadSoftAlpha = 90, RoadAlpha = 215;

        static void Add(List<float> list, int ax, int ay, int bx, int by)
        {
            list.Add(ax * 24f); list.Add(ay * 24f); list.Add(bx * 24f); list.Add(by * 24f);
        }

        /// <summary>How bright a slope is, lit from the north-west: 1 on the flat, up to 1.12 facing the light, down to 0.70 away from it.</summary>
        public static float Shade(float eastRise, float northRise)
        {
            double s = (0.55 * eastRise - 0.55 * northRise + 1.296) / Math.Sqrt(eastRise * eastRise + northRise * northRise + 3.24);
            double b = 0.82 + 0.25 * s;
            return (float)(b < ShadeLow ? ShadeLow : b > ShadeHigh ? ShadeHigh : b);
        }

        /// <summary>A corner's light as it is kept (for the tests).</summary>
        public float LightAt(int gx, int gy) { return 1f + (light[gy * LandData.Side + gx] - FlatLight) * LightStep; }

        static int Lit(int rgb, float shade)
        {
            int r = (int)(((rgb >> 16) & 255) * shade), g = (int)(((rgb >> 8) & 255) * shade), b = (int)((rgb & 255) * shade);
            return ((r > 255 ? 255 : r) << 16) | ((g > 255 ? 255 : g) << 8) | (b > 255 ? 255 : b);
        }

        /// <summary>One corner's color with its slope's light (for the smaller pictures).</summary>
        int CornerColor(int gx, int gy)
        {
            int rgb = Palette[land.GroundAt(gx, gy)];
            return light[gy * LandData.Side + gx] == FlatLight ? rgb : Lit(rgb, LightAt(gx, gy));
        }

        /// <summary>
        /// Which picture of the land a zoom is painted from: 0 the land itself, corner by corner (closer than
        /// 36 m a pixel), 1 the picture half as fine (closer than 72), 2 the one a quarter as fine.
        /// </summary>
        public static int Grain(double mpp) { return mpp < 36 ? 0 : mpp < 72 ? 1 : 2; }

        /// <summary>Fills the whole picture with the land it looks at. Off the world's edge is deep sea.</summary>
        public void Paint(MapCanvas c, MapLook look)
        {
            int grain = Grain(look.Mpp);
            if (grain == 0) PaintFine(c, look);
            else if (grain == 1) PaintCoarse(c, look, half, HalfSide, 2);
            else PaintCoarse(c, look, quarter, QuarterSide, 4);
            PaintRoads(c, look);
            if (look.Mpp <= 8) PaintBuildings(c, look);
        }

        // ---------------------------------------------------------------- the land, close (1.17: Mattekar's atlas look)

        /// <summary>Closer than this many meters a pixel the land is smoothed, the coast inked and the ground ruled with contours (Mattekar's close zooms).</summary>
        public const double CloseFrom = 6.0;
        /// <summary>The contours' interval in meters, and every how many of them a heavier one (Mattekar's map: 10 m, every fifth).</summary>
        public const float ContourMeters = 10f;
        public const int IndexEvery = 5;
        /// <summary>What a contour does to the ground under it: darkens it this much (the heavier ones more).</summary>
        public const float ContourShade = 0.88f, IndexShade = 0.78f;
        /// <summary>Closer than this many meters a pixel, a contour keeps the width it has here.</summary>
        public const double ContourLeastMpp = 1.5;
        /// <summary>The coastline's ink and its strength where it is full (Mattekar's atlas look: 58, 46, 34 at 230 of 255).</summary>
        public const int CoastInk = 0x3A2E22, CoastInkAlpha = 230;

        // Nine planes for each corner of a row, smoothed: the land's color times its weight and the weight, the
        // water's the same, and the height. A plane is the 5 x 5 binomial (1 4 6 4 1) of the corners around.
        const int Planes = 9;
        const int PlaneLandW = 3, PlaneWaterW = 7, PlaneHeight = 8;
        static readonly float[] Binomial = { 1f, 4f, 6f, 4f, 1f };
        float[][] across = new float[6][];  // the rows blurred across, for rows smoothRow - 2 to smoothRow + 3
        int[] acrossRow = new int[6];
        float[] smoothLo = new float[0], smoothHi = new float[0];   // the smoothed rows j and j + 1, Planes floats a corner
        int smoothFrom, smoothCount;

        static int Clamp(int v) { return v < 0 ? 0 : v >= LandData.Side ? LandData.Side - 1 : v; }

        /// <summary>One row of corners blurred across (east to west), for the corners smoothFrom - 2 on.</summary>
        float[] Across(int row)
        {
            for (int k = 0; k < 6; k++) if (acrossRow[k] == row && across[k] != null && across[k].Length == smoothCount * Planes) return across[k];
            // the slot of the row furthest from this one
            int slot = 0, far = -1;
            for (int k = 0; k < 6; k++)
            {
                int d = across[k] == null || across[k].Length != smoothCount * Planes ? int.MaxValue : Math.Abs(acrossRow[k] - row);
                if (d > far) { far = d; slot = k; }
            }
            if (across[slot] == null || across[slot].Length != smoothCount * Planes) across[slot] = new float[smoothCount * Planes];
            float[] o = across[slot];
            acrossRow[slot] = row;
            int S = LandData.Side, y = Clamp(row) * S;
            byte[] kind = land.Kind, height = land.Height;
            float[] heights = land.Heights;
            for (int k = 0; k < smoothCount; k++)
            {
                float lr = 0, lg = 0, lb = 0, lw = 0, wr = 0, wg = 0, wb = 0, ww = 0, h = 0;
                for (int d = 0; d < 5; d++)
                {
                    int at = y + Clamp(smoothFrom + k + d - 2);
                    int g = kind[at] & 31, rgb = Palette[g];
                    float b = Binomial[d];
                    if (Water(g)) { wr += ((rgb >> 16) & 255) * b; wg += ((rgb >> 8) & 255) * b; wb += (rgb & 255) * b; ww += b; }
                    else { lr += ((rgb >> 16) & 255) * b; lg += ((rgb >> 8) & 255) * b; lb += (rgb & 255) * b; lw += b; }
                    h += heights[height[at]] * b;
                }
                int o0 = k * Planes;
                o[o0] = lr; o[o0 + 1] = lg; o[o0 + 2] = lb; o[o0 + 3] = lw;
                o[o0 + 4] = wr; o[o0 + 5] = wg; o[o0 + 6] = wb; o[o0 + 7] = ww; o[o0 + 8] = h;
            }
            return o;
        }

        /// <summary>Row j of corners smoothed both ways, into into (Planes floats a corner, sums over 256).</summary>
        void SmoothRow(int j, float[] into)
        {
            float[] r0 = Across(j - 2), r1 = Across(j - 1), r2 = Across(j), r3 = Across(j + 1), r4 = Across(j + 2);
            int n = smoothCount * Planes;
            for (int q = 0; q < n; q++) into[q] = (r0[q] + 4f * r1[q] + 6f * r2[q] + 4f * r3[q] + r4[q]) * (1f / 256f);
        }

        void PaintFine(MapCanvas c, MapLook look)
        {
            if (look.Mpp < CloseFrom) PaintClose(c, look);
            else PaintMiddle(c, look);
        }

        /// <summary>
        /// Closer than 6 m a pixel: the land's colors and the water's are each smoothed over about a cell (24 m), so a
        /// field's edge or a river is no staircase of cells; the water is cut back to a crisp coast where its smoothed
        /// share passes a half, with a pixel of anti-aliasing, and the coast inked; the ground is shaded by the slope
        /// of the smoothed height and ruled with its contours.
        /// </summary>
        /// <summary>
        /// For the tests: with this off, every pixel is worked out the long way (its light and steepness at the pixel
        /// itself, the coast looked for everywhere), to hold the short ways to it.
        /// </summary>
        internal static bool Shortcuts = true;

        // What each corner of the two smoothed rows comes to, Derived floats a corner: the water's share, the land's
        // color, the water's color (each the other's where there is none of it), the height.
        const int Derived = 8;
        float[] lookLo = new float[0], lookHi = new float[0], lookMix = new float[0], shareRise = new float[0], heightRise = new float[0];

        /// <summary>A smoothed row's corners worked out: shares and colors, so a pixel only goes between them.</summary>
        void Derive(float[] planes, float[] into)
        {
            for (int k = 0; k < smoothCount; k++)
            {
                int p = k * Planes, o = k * Derived;
                float lw = planes[p + 3], ww = planes[p + 7], all = lw + ww;
                into[o] = all > 1e-4f ? ww / all : 0f;
                float wl = lw > 1e-4f ? 1f / lw : 0f, wo = ww > 1e-4f ? 1f / ww : 0f;
                if (wl > 0f) { into[o + 1] = planes[p] * wl; into[o + 2] = planes[p + 1] * wl; into[o + 3] = planes[p + 2] * wl; }
                else { into[o + 1] = planes[p + 4] * wo; into[o + 2] = planes[p + 5] * wo; into[o + 3] = planes[p + 6] * wo; }
                if (wo > 0f) { into[o + 4] = planes[p + 4] * wo; into[o + 5] = planes[p + 5] * wo; into[o + 6] = planes[p + 6] * wo; }
                else { into[o + 4] = into[o + 1]; into[o + 5] = into[o + 2]; into[o + 6] = into[o + 3]; }
                into[o + 7] = planes[p + PlaneHeight];
            }
        }

        void PaintClose(MapCanvas c, MapLook look)
        {
            int S = LandData.Side;
            int sea = DeepSea | unchecked((int)0xFF000000);
            double u0 = look.East(0.5) / 24.0, du = look.Mpp / 24.0;
            smoothFrom = Math.Max(0, (int)Math.Floor(u0) - 1);
            smoothCount = Math.Min(S - 1, (int)Math.Floor(u0 + du * c.W) + 2) - smoothFrom + 1;
            if (smoothCount < 2) { c.Clear(sea); return; }
            int n = smoothCount * Planes, nd = smoothCount * Derived;
            if (smoothLo.Length != n) { smoothLo = new float[n]; smoothHi = new float[n]; }
            if (lookLo.Length != nd) { lookLo = new float[nd]; lookHi = new float[nd]; lookMix = new float[nd]; shareRise = new float[smoothCount]; heightRise = new float[smoothCount]; }
            for (int k = 0; k < 6; k++) acrossRow[k] = int.MinValue;
            int smoothRow = int.MinValue;
            float perPixel = (float)(look.Mpp / 24.0);       // corners a pixel
            // a contour is drawn this many meters of the ground's run to each side (Mattekar's: 0.6 of its 1.5 m pixel
            // at the least, so close in a line is a couple of pixels wide), fading off it
            float slopeWidth = (float)(Math.Max(look.Mpp, ContourLeastMpp) * 0.6);
            float inkR = (CoastInk >> 16) & 255, inkG = (CoastInk >> 8) & 255, inkB = CoastInk & 255, inkA = CoastInkAlpha / 255f;
            for (int py = 0; py < c.H; py++)
            {
                double v = look.North(py + 0.5) / 24.0;
                int line = py * c.W;
                if (v < 0 || v >= S - 1)
                {
                    for (int px = 0; px < c.W; px++) c.Px[line + px] = sea;
                    continue;
                }
                int j = (int)v;
                float fv = (float)(v - j);
                if (j != smoothRow)
                {
                    if (j == smoothRow + 1)
                    {
                        float[] t = smoothLo; smoothLo = smoothHi; smoothHi = t; SmoothRow(j + 1, smoothHi);
                        t = lookLo; lookLo = lookHi; lookHi = t; Derive(smoothHi, lookHi);
                    }
                    else { SmoothRow(j, smoothLo); SmoothRow(j + 1, smoothHi); Derive(smoothLo, lookLo); Derive(smoothHi, lookHi); }
                    smoothRow = j;
                    for (int k = 0; k < smoothCount; k++)
                    {
                        shareRise[k] = lookHi[k * Derived] - lookLo[k * Derived];
                        heightRise[k] = lookHi[k * Derived + 7] - lookLo[k * Derived + 7];
                    }
                }
                for (int q = 0; q < nd; q++) lookMix[q] = lookLo[q] + (lookHi[q] - lookLo[q]) * fv;
                int span = int.MinValue;
                // the span's ends: share, the land's color, the water's, the height, the share's and the height's rise north
                float s0 = 0, s1 = 0, lr0 = 0, lg0 = 0, lb0 = 0, lr1 = 0, lg1 = 0, lb1 = 0, wr0 = 0, wg0 = 0, wb0 = 0, wr1 = 0, wg1 = 0, wb1 = 0;
                float h0 = 0, h1 = 0, rs0 = 0, rs1 = 0, shade0 = 1, shade1 = 1, slope0 = 0, slope1 = 0;
                bool dry = false, wetAll = false;
                for (int px = 0; px < c.W; px++)
                {
                    double u = u0 + px * du;
                    if (u < 0 || u >= S - 1) { c.Px[line + px] = sea; continue; }
                    int i = (int)u;
                    float fu = (float)(u - i);
                    if (i != span)
                    {
                        span = i;
                        int k = i - smoothFrom;
                        if (k < 0 || k + 1 >= smoothCount) { span = int.MinValue; c.Px[line + px] = sea; continue; }
                        int a = k * Derived, b = a + Derived;
                        s0 = lookMix[a]; s1 = lookMix[b];
                        lr0 = lookMix[a + 1]; lg0 = lookMix[a + 2]; lb0 = lookMix[a + 3];
                        lr1 = lookMix[b + 1]; lg1 = lookMix[b + 2]; lb1 = lookMix[b + 3];
                        wr0 = lookMix[a + 4]; wg0 = lookMix[a + 5]; wb0 = lookMix[a + 6];
                        wr1 = lookMix[b + 4]; wg1 = lookMix[b + 5]; wb1 = lookMix[b + 6];
                        h0 = lookMix[a + 7]; h1 = lookMix[b + 7];
                        rs0 = shareRise[k]; rs1 = shareRise[k + 1];
                        // the slope's light and steepness at the span's two ends; between them, between
                        float east = (h1 - h0) / 24f, n0 = heightRise[k] / 24f, n1 = heightRise[k + 1] / 24f;
                        shade0 = Shade(east, n0); shade1 = Shade(east, n1);
                        slope0 = (float)Math.Sqrt(east * east + n0 * n0); slope1 = (float)Math.Sqrt(east * east + n1 * n1);
                        // all land here (no water within reach of these corners), or all water
                        dry = Shortcuts && s0 == 0f && s1 == 0f && rs0 == 0f && rs1 == 0f;
                        wetAll = Shortcuts && s0 == 1f && s1 == 1f && rs0 == 0f && rs1 == 0f;
                    }
                    float R, G, B;
                    if (wetAll)
                    {
                        R = wr0 + (wr1 - wr0) * fu; G = wg0 + (wg1 - wg0) * fu; B = wb0 + (wb1 - wb0) * fu;
                    }
                    else
                    {
                        // the land: its color, lit by the slope, ruled with the contours
                        float shade = shade0 + (shade1 - shade0) * fu, slope = slope0 + (slope1 - slope0) * fu;
                        if (!Shortcuts)
                        {
                            // (for the tests: the light and the steepness worked out at this very pixel)
                            float east = (h1 - h0) / 24f, north = (heightRise[i - smoothFrom] + (heightRise[i - smoothFrom + 1] - heightRise[i - smoothFrom]) * fu) / 24f;
                            shade = Shade(east, north);
                            slope = (float)Math.Sqrt(east * east + north * north);
                        }
                        if (slope > 0.02f)
                        {
                            float h = h0 + (h1 - h0) * fu;
                            float lineAt = h / ContourMeters;
                            float nearest = (float)Math.Floor(lineAt + 0.5f);
                            float away = Math.Abs(lineAt - nearest) * ContourMeters;
                            float reach = slope * slopeWidth;
                            if (away < reach)
                            {
                                float t = away / reach, depth = 1f - (((int)nearest % IndexEvery == 0) ? IndexShade : ContourShade);
                                shade *= 1f - depth * (1f - t * t);
                            }
                        }
                        R = (lr0 + (lr1 - lr0) * fu) * shade; G = (lg0 + (lg1 - lg0) * fu) * shade; B = (lb0 + (lb1 - lb0) * fu) * shade;
                        if (!dry)
                        {
                            // the coast: cut where the water's share passes a half, a pixel of anti-aliasing, and inked
                            float share = s0 + (s1 - s0) * fu;
                            float dsu = s1 - s0, dsv = rs0 + (rs1 - rs0) * fu;
                            float grad = (float)Math.Sqrt(dsu * dsu + dsv * dsv) * perPixel;
                            float off = grad > 1e-4f ? (share - 0.5f) / grad : (share >= 0.5f ? 1e6f : -1e6f);   // pixels from the coast, + at sea
                            float wet = off <= -0.5f ? 0f : off >= 0.5f ? 1f : off + 0.5f;
                            if (wet > 0f)
                            {
                                R += (wr0 + (wr1 - wr0) * fu - R) * wet; G += (wg0 + (wg1 - wg0) * fu - G) * wet; B += (wb0 + (wb1 - wb0) * fu - B) * wet;
                            }
                            float ink = Math.Abs(off);
                            if (ink < 1.4f)
                            {
                                float aI = (ink <= 0.6f ? 1f : 1f - Smooth((ink - 0.6f) / 0.8f)) * inkA;
                                R += (inkR - R) * aI; G += (inkG - G) * aI; B += (inkB - B) * aI;
                            }
                        }
                    }
                    int r = (int)(R + 0.5f), g = (int)(G + 0.5f), bl = (int)(B + 0.5f);
                    c.Px[line + px] = unchecked((int)0xFF000000) | ((r > 255 ? 255 : r < 0 ? 0 : r) << 16) | ((g > 255 ? 255 : g < 0 ? 0 : g) << 8) | (bl > 255 ? 255 : bl < 0 ? 0 : bl);
                }
            }
        }

        /// <summary>Smoothstep from 0 to 1.</summary>
        static float Smooth(float t) { if (t <= 0f) return 0f; if (t >= 1f) return 1f; return t * t * (3f - 2f * t); }

        /// <summary>
        /// From 6 m to 36 m a pixel: each pixel between the four corners around it, the land's colors and the
        /// water's apart, the coast where the water's share passes a half (a pixel of anti-aliasing), the slope's light.
        /// </summary>
        void PaintMiddle(MapCanvas c, MapLook look)
        {
            int S = LandData.Side;
            byte[] kind = land.Kind;
            int sea = DeepSea | unchecked((int)0xFF000000);
            float perPixel = (float)(look.Mpp / 24.0);
            for (int py = 0; py < c.H; py++)
            {
                double v = look.North(py + 0.5) / 24.0;
                int line = py * c.W;
                if (v < 0 || v >= S - 1)
                {
                    for (int px = 0; px < c.W; px++) c.Px[line + px] = sea;
                    continue;
                }
                int j = (int)v;
                float fv = (float)(v - j);
                double u0 = look.East(0.5) / 24.0, du = look.Mpp / 24.0;
                for (int px = 0; px < c.W; px++)
                {
                    double u = u0 + px * du;
                    if (u < 0 || u >= S - 1) { c.Px[line + px] = sea; continue; }
                    int i = (int)u;
                    float fu = (float)(u - i);
                    int at = j * S + i;
                    int k00 = kind[at] & 31, k10 = kind[at + 1] & 31, k01 = kind[at + S] & 31, k11 = kind[at + S + 1] & 31;
                    float w00 = (1 - fu) * (1 - fv), w10 = fu * (1 - fv), w01 = (1 - fu) * fv, w11 = fu * fv;
                    int l00 = light[at], l10 = light[at + 1], l01 = light[at + S], l11 = light[at + S + 1];
                    bool x00 = Water(k00), x10 = Water(k10), x01 = Water(k01), x11 = Water(k11);
                    int rgb;
                    if (x00 == x10 && x00 == x01 && x00 == x11)
                    {
                        // all land or all water: as the painter has always done it
                        if (k00 == k10 && k00 == k01 && k00 == k11) rgb = Palette[k00];
                        else rgb = Mix4(Palette[k00], Palette[k10], Palette[k01], Palette[k11], w00, w10, w01, w11, 1f);
                    }
                    else
                    {
                        float share = (x00 ? w00 : 0) + (x10 ? w10 : 0) + (x01 ? w01 : 0) + (x11 ? w11 : 0);
                        float dsu = ((x10 ? 1 : 0) - (x00 ? 1 : 0)) * (1 - fv) + ((x11 ? 1 : 0) - (x01 ? 1 : 0)) * fv;
                        float dsv = ((x01 ? 1 : 0) - (x00 ? 1 : 0)) * (1 - fu) + ((x11 ? 1 : 0) - (x10 ? 1 : 0)) * fu;
                        float grad = (float)Math.Sqrt(dsu * dsu + dsv * dsv) * perPixel;
                        float off = grad > 1e-4f ? (share - 0.5f) / grad : (share >= 0.5f ? 1e6f : -1e6f);
                        float wet = off <= -0.5f ? 0f : off >= 0.5f ? 1f : off + 0.5f;
                        float lw = 1f - share;
                        int landRgb = Mix4(Palette[k00], Palette[k10], Palette[k01], Palette[k11], x00 ? 0 : w00, x10 ? 0 : w10, x01 ? 0 : w01, x11 ? 0 : w11, lw > 1e-4f ? 1f / lw : 0f);
                        int waterRgb = Mix4(Palette[k00], Palette[k10], Palette[k01], Palette[k11], x00 ? w00 : 0, x10 ? w10 : 0, x01 ? w01 : 0, x11 ? w11 : 0, share > 1e-4f ? 1f / share : 0f);
                        rgb = Blend(landRgb, waterRgb, wet);
                    }
                    if (l00 != FlatLight || l10 != FlatLight || l01 != FlatLight || l11 != FlatLight)
                        rgb = Lit(rgb, 1f + (l00 * w00 + l10 * w10 + l01 * w01 + l11 * w11 - FlatLight) * LightStep);
                    c.Px[line + px] = rgb | unchecked((int)0xFF000000);
                }
            }
        }

        static int Mix4(int c00, int c10, int c01, int c11, float w00, float w10, float w01, float w11, float scale)
        {
            int r = (int)((((c00 >> 16) & 255) * w00 + ((c10 >> 16) & 255) * w10 + ((c01 >> 16) & 255) * w01 + ((c11 >> 16) & 255) * w11) * scale + 0.5f);
            int g = (int)((((c00 >> 8) & 255) * w00 + ((c10 >> 8) & 255) * w10 + ((c01 >> 8) & 255) * w01 + ((c11 >> 8) & 255) * w11) * scale + 0.5f);
            int b = (int)(((c00 & 255) * w00 + (c10 & 255) * w10 + (c01 & 255) * w01 + (c11 & 255) * w11) * scale + 0.5f);
            return ((r > 255 ? 255 : r) << 16) | ((g > 255 ? 255 : g) << 8) | (b > 255 ? 255 : b);
        }

        static int Blend(int a, int b, float t)
        {
            if (t <= 0f) return a;
            if (t >= 1f) return b;
            int r = (int)(((a >> 16) & 255) + ((((b >> 16) & 255) - ((a >> 16) & 255)) * t) + 0.5f);
            int g = (int)(((a >> 8) & 255) + ((((b >> 8) & 255) - ((a >> 8) & 255)) * t) + 0.5f);
            int bl = (int)((a & 255) + (((b & 255) - (a & 255)) * t) + 0.5f);
            return (r << 16) | (g << 8) | bl;
        }

        /// <summary>From one of the smaller pictures: each pixel between the four of that picture nearest to it.</summary>
        static void PaintCoarse(MapCanvas c, MapLook look, int[] small, int side, int corners)
        {
            int sea = DeepSea | unchecked((int)0xFF000000);
            double cell = 24.0 * corners, first = (corners - 1) * 0.5 * 24.0;     // a small picture's pixel stands over the middle of its corners
            for (int py = 0; py < c.H; py++)
            {
                double v = (look.North(py + 0.5) - first) / cell;
                int line = py * c.W;
                for (int px = 0; px < c.W; px++)
                {
                    double u = (look.East(px + 0.5) - first) / cell;
                    if (u < -0.5 || v < -0.5 || u > side - 0.5 || v > side - 0.5) { c.Px[line + px] = sea; continue; }
                    int i = (int)Math.Floor(u), j = (int)Math.Floor(v);
                    float fu = (float)(u - i), fv = (float)(v - j);
                    int i0 = i < 0 ? 0 : i, j0 = j < 0 ? 0 : j, i1 = i + 1 >= side ? side - 1 : i + 1, j1 = j + 1 >= side ? side - 1 : j + 1;
                    int c00 = small[j0 * side + i0], c10 = small[j0 * side + i1], c01 = small[j1 * side + i0], c11 = small[j1 * side + i1];
                    float w00 = (1 - fu) * (1 - fv), w10 = fu * (1 - fv), w01 = (1 - fu) * fv, w11 = fu * fv;
                    int r = (int)(((c00 >> 16) & 255) * w00 + ((c10 >> 16) & 255) * w10 + ((c01 >> 16) & 255) * w01 + ((c11 >> 16) & 255) * w11 + 0.5f);
                    int g = (int)(((c00 >> 8) & 255) * w00 + ((c10 >> 8) & 255) * w10 + ((c01 >> 8) & 255) * w01 + ((c11 >> 8) & 255) * w11 + 0.5f);
                    int b = (int)((c00 & 255) * w00 + (c10 & 255) * w10 + (c01 & 255) * w01 + (c11 & 255) * w11 + 0.5f);
                    c.Px[line + px] = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
                }
            }
        }

        /// <summary>
        /// The roads: closer than 6 m a pixel along their rounded lines (PaintRoundRoads); from there out every stretch in
        /// sight as one stroke, at least a pixel and a bit wide so they stay on the map from far.
        /// </summary>
        void PaintRoads(MapCanvas c, MapLook look)
        {
            float width = Math.Max(1.3f, (float)(RoadHalf * 2 / look.Mpp));
            if (look.Mpp < CloseFrom && chains.Length > 0) { PaintRoundRoads(c, look, width); return; }
            double left = look.East(-width), right = look.East(c.W + width), bottom = look.North(c.H + width), top = look.North(-width);
            bool any = false;
            for (int i = 0; i + 4 <= roads.Length; i += 4)
            {
                float ax = roads[i], ay = roads[i + 1], bx = roads[i + 2], by = roads[i + 3];
                if ((ax < left && bx < left) || (ax > right && bx > right) || (ay < bottom && by < bottom) || (ay > top && by > top)) continue;
                // (from 6 m a pixel out a road is under two pixels wide: its stretches need no round joints)
                c.LinePath(look.Px(ax), look.Py(ay), look.Px(bx), look.Py(by), width);
                any = true;
            }
            if (any) c.Paint(RoadColor, look.Mpp > 20 ? 150 : RoadAlpha);
        }

        /// <summary>A building this many pixels across or more is drawn with a pale middle; a smaller one is a dark speck.</summary>
        public const float BuildingFilledFrom = 5f;
        /// <summary>
        /// The dark rim of a building drawn with its pale middle, inside its outline: three quarters of a meter,
        /// but never under a pixel nor over three (close in it reads as ink, as on Mattekar's map). And how dark a speck is.
        /// </summary>
        public const float BuildingRimMeters = 0.75f, BuildingRimLeast = 1f, BuildingRimMost = 3f;
        public const int BuildingSpeck = 200;

        public static float BuildingRimAt(double mpp)
        {
            float rim = (float)(BuildingRimMeters / mpp);
            return rim < BuildingRimLeast ? BuildingRimLeast : rim > BuildingRimMost ? BuildingRimMost : rim;
        }
        /// <summary>No building is drawn thinner than this, in pixels: a town's wall stays a line from afar.</summary>
        public const float BuildingThinnest = 1f;

        readonly float[] shapeAt = new float[2 * (ModelReader.HullMost + 4)];
        readonly float[] insetA = new float[4 * (ModelReader.HullMost + 4)], insetB = new float[4 * (ModelReader.HullMost + 4)];

        /// <summary>
        /// Every building in sight, as its model's outline seen from above (1.18, after Mattekar's map: its
        /// MattekarMapRuntimeFootprints.cpp, MIT), turned as it stands; a building whose model wasn't read is
        /// the stand-in square. Close in: a dark rim and a pale middle; from afar, a dark speck.
        /// </summary>
        void PaintBuildings(MapCanvas c, MapLook look)
        {
            float k = (float)(1 / look.Mpp), rim = BuildingRimAt(look.Mpp);
            double left = look.East(0), right = look.East(c.W), bottom = look.North(c.H), top = look.North(0);
            for (int i = 0; i < land.BuildingX.Length; i++)
            {
                ModelShape shape = i < land.BuildingShape.Length && land.BuildingShape[i] != null ? land.BuildingShape[i] : ModelShape.Square;
                float x = land.BuildingX[i], y = land.BuildingY[i], reach = shape.Reach;
                if (x + reach < left || x - reach > right || y + reach < bottom || y - reach > top) continue;
                float px = look.Px(x), py = look.Py(y);
                double t = land.BuildingTurn[i];
                float cos = (float)Math.Cos(t) * k, sin = (float)Math.Sin(t) * k;
                float[] o = shape.Outline;
                int n = o.Length / 2;
                for (int v = 0; v < n; v++)
                {
                    // (north is up on the picture, so a turn to the left in the world is one to the left here too: y is flipped)
                    float mx = o[v * 2], my = o[v * 2 + 1];
                    shapeAt[v * 2] = px + mx * cos - my * sin;
                    shapeAt[v * 2 + 1] = py - (mx * sin + my * cos);
                }
                float thin = BuildingThinnest - shape.Width * k;
                c.Path(shapeAt, n);
                if (thin > 0)
                    for (int v = 0; v < n; v++)
                    {
                        int w = v + 1 == n ? 0 : v + 1;
                        c.LinePath(shapeAt[v * 2], shapeAt[v * 2 + 1], shapeAt[w * 2], shapeAt[w * 2 + 1], thin);
                    }
                if (shape.Size * k >= BuildingFilledFrom)
                {
                    c.Paint(BuildingEdge, 255);
                    int m = Inset(shapeAt, n, rim, insetA, insetB);
                    if (m >= 3) c.Polygon(insetA, m, BuildingFill, 255);
                }
                else c.Paint(BuildingEdge, BuildingSpeck);
            }
        }

        /// <summary>
        /// A convex outline moved in by so many pixels all round, into dst (work is as long): how many corners it
        /// has left, fewer than three when nothing is left of it. Cut by each of its sides' lines, moved in (a
        /// shape with no inside, all its corners on a line, has nothing left after the first cut).
        /// </summary>
        public static int Inset(float[] src, int n, float by, float[] dst, float[] work)
        {
            double area = 0;
            for (int i = 0; i < n; i++)
            {
                int j = i + 1 == n ? 0 : i + 1;
                area += src[i * 2] * (double)src[j * 2 + 1] - src[j * 2] * (double)src[i * 2 + 1];
            }
            double turn = area > 0 ? 1 : -1;           // (which side of a side is inside: its left, the way the corners run)
            float[] a = dst, b = work;
            Array.Copy(src, a, n * 2);
            int m = n;
            for (int e = 0; e < n && m >= 3; e++)
            {
                int f = e + 1 == n ? 0 : e + 1;
                double ex = src[f * 2] - src[e * 2], ey = src[f * 2 + 1] - src[e * 2 + 1];
                double len = Math.Sqrt(ex * ex + ey * ey);
                if (len <= 0) continue;
                double nx = -ey * turn / len, ny = ex * turn / len;
                double keep = src[e * 2] * nx + src[e * 2 + 1] * ny + by;
                // keep what lies at least so far in from this side
                int kept = 0;
                for (int i = 0; i < m; i++)
                {
                    int j = i + 1 == m ? 0 : i + 1;
                    double di = a[i * 2] * nx + a[i * 2 + 1] * ny - keep, dj = a[j * 2] * nx + a[j * 2 + 1] * ny - keep;
                    if (di >= 0) { b[kept * 2] = a[i * 2]; b[kept * 2 + 1] = a[i * 2 + 1]; kept++; }
                    if ((di >= 0) != (dj >= 0))
                    {
                        double s = di / (di - dj);
                        b[kept * 2] = (float)(a[i * 2] + (a[j * 2] - a[i * 2]) * s);
                        b[kept * 2 + 1] = (float)(a[i * 2 + 1] + (a[j * 2 + 1] - a[i * 2 + 1]) * s);
                        kept++;
                    }
                }
                m = kept;
                float[] swap = a; a = b; b = swap;
            }
            if (a != dst) Array.Copy(a, dst, m * 2);
            return m;
        }
    }

    /// <summary>
    /// The atlas look (1.17, after Mattekar's map, MIT: AcMapAtlas.cpp): the land's picture washed into a page of
    /// vellum, so it reads as a drawn map, not a satellite's. Ink (a dark line, deep shade) keeps its strength; a
    /// color as light as the page or lighter is bare page.
    /// </summary>
    public static class MapAtlas
    {
        /// <summary>The page (Mattekar's theme: document.ground #e6dac0) and the inks on it.</summary>
        public const int Vellum = 0xE6DAC0, Rule = 0x8A6A2E, Ink = 0x2A2017, InkMuted = 0x5A4630, Link = 0x8E2A1E;
        /// <summary>How far a color washes into the page (0: bare page, 1: the color itself multiplied onto it), close in and far out.</summary>
        public const float CloseWash = 0.88f, FarWash = 0.76f;
        /// <summary>Closer than the first, the close wash; further than the second, the far one; between, between.</summary>
        public const double CloseWashTo = 6.0, FarWashFrom = 12.0;
        /// <summary>A channel this light (of 255) or lighter is bare page.</summary>
        public const float PaperLevel = 205f;

        public static float WashAt(double mpp)
        {
            if (mpp <= CloseWashTo) return CloseWash;
            if (mpp >= FarWashFrom) return FarWash;
            return CloseWash + (FarWash - CloseWash) * (float)((mpp - CloseWashTo) / (FarWashFrom - CloseWashTo));
        }

        static float tablesFor = -1f;
        static readonly byte[] fullR = new byte[256], fullG = new byte[256], fullB = new byte[256];

        /// <summary>One channel graded: the page's channel times between 1 and the color's share of the paper level.</summary>
        public static int GradeChannel(int value, int page, float wash)
        {
            float ratio = Math.Min(value / PaperLevel, 1f);
            int v = (int)Math.Round(page * (1f + (ratio - 1f) * wash));
            return v < 0 ? 0 : v > 255 ? 255 : v;
        }

        /// <summary>How much of the wash a color takes, by its luminance: ink (dark) none of it, a light color all of it.</summary>
        public static float WashOf(int r, int g, int b, float wash)
        {
            float lum = (0.2126f * r + 0.7152f * g + 0.0722f * b) / 255f;
            float t = lum <= 0.12f ? 0f : lum >= 0.32f ? 1f : Smooth01((lum - 0.12f) / 0.2f);
            return 1f + (wash - 1f) * t;
        }

        static float Smooth01(float t) { return t * t * (3f - 2f * t); }

        /// <summary>One color graded, as Grade does every pixel.</summary>
        public static int GradeOne(int rgb, float wash)
        {
            int r = (rgb >> 16) & 255, g = (rgb >> 8) & 255, b = rgb & 255;
            float w = WashOf(r, g, b, wash);
            return (GradeChannel(r, (Vellum >> 16) & 255, w) << 16) | (GradeChannel(g, (Vellum >> 8) & 255, w) << 8) | GradeChannel(b, Vellum & 255, w);
        }

        // ---------------------------------------------------------------- the page: fibre, aged edge, border, rose

        /// <summary>The fibre's strength (of the rule's color), and the finest period it is tiled with, in pixels.</summary>
        public const float FibreStrength = 0.22f;
        public const double FibreFinestPeriod = 512.0;
        /// <summary>The aged edge: its corners this many pixels each way, its strength, of the rule's color darkened to 0.8.</summary>
        public const int EdgeCorner = 100;
        public const float EdgeStrength = 0.75f;
        /// <summary>The compass rose: its margin, its size (a share of the picture's smaller side, within these), the smallest picture it is drawn on.</summary>
        public const int RoseMargin = 18, RoseLeast = 64, RoseMost = 112, RoseFromWidth = 420, RoseFromHeight = 315;
        public const float RoseShare = 0.16f;

        /// <summary>
        /// The page's fibre over the picture, pinned to the world: it moves with the land and grows with it as you
        /// zoom, its period kept between 512 and 1024 pixels by two layers, the coarse one fading as the fine one
        /// (which becomes the next coarse one) comes in, so the grain never pops.
        /// </summary>
        public static void Fibre(MapCanvas c, MapLook look, MapArt art)
        {
            MapArt.Picture f = art != null ? art.Get("fibre") : null;
            if (f == null || f.Channels != 1 || look.Mpp <= 0) return;
            double world = LandData.WorldMeters / look.Mpp;
            double octaves = Math.Log(world / FibreFinestPeriod, 2.0);
            if (octaves < 0) octaves = 0;
            double coarse = world / Math.Pow(2.0, Math.Floor(octaves));
            float handover = (float)(octaves - Math.Floor(octaves));
            // each layer's strength, in 256ths, of a sample that runs to 255 x 65536
            float kCoarse = FibreStrength * (1f - handover) * 256f / (255f * 65536f), kFine = FibreStrength * handover * 256f / (255f * 65536f);
            int rr = (Rule >> 16) & 255, rg = (Rule >> 8) & 255, rb = Rule & 255;
            // the picture's first pixel, in pixels of the world from its north-west corner
            double ox = look.East(0) / look.Mpp, oy = (LandData.WorldMeters - look.North(0)) / look.Mpp;
            double sc = f.W / coarse, sf = f.W / (coarse * 0.5);
            // where each column and each row falls in the two layers: two texels and how far between, in 256ths
            int[] colC = Texels(c.W, ox, sc, f.W), colF = Texels(c.W, ox, sf, f.W);
            int[] rowC = Texels(c.H, oy, sc, f.H), rowF = Texels(c.H, oy, sf, f.H);
            byte[] d = f.Data;
            int fw = f.W;
            for (int py = 0; py < c.H; py++)
            {
                int yc0 = rowC[py * 3] * fw, yc1 = rowC[py * 3 + 1] * fw, fyc = rowC[py * 3 + 2];
                int yf0 = rowF[py * 3] * fw, yf1 = rowF[py * 3 + 1] * fw, fyf = rowF[py * 3 + 2];
                int line = py * c.W;
                for (int px = 0; px < c.W; px++)
                {
                    int x0 = colC[px * 3], x1 = colC[px * 3 + 1], fx = colC[px * 3 + 2];
                    int top = d[yc0 + x0] * (256 - fx) + d[yc0 + x1] * fx, bottom = d[yc1 + x0] * (256 - fx) + d[yc1 + x1] * fx;
                    int vc = top * (256 - fyc) + bottom * fyc;
                    x0 = colF[px * 3]; x1 = colF[px * 3 + 1]; fx = colF[px * 3 + 2];
                    top = d[yf0 + x0] * (256 - fx) + d[yf0 + x1] * fx; bottom = d[yf1 + x0] * (256 - fx) + d[yf1 + x1] * fx;
                    int vf = top * (256 - fyf) + bottom * fyf;
                    int a = (int)(vc * kCoarse + vf * kFine + 0.5f);      // of 256
                    if (a <= 0) continue;
                    int p = c.Px[line + px];
                    int r = (p >> 16) & 255, g = (p >> 8) & 255, b = p & 255;
                    r += ((rr - r) * a + 128) >> 8;
                    g += ((rg - g) * a + 128) >> 8;
                    b += ((rb - b) * a + 128) >> 8;
                    c.Px[line + px] = (p & unchecked((int)0xFF000000)) | (r << 16) | (g << 8) | b;
                }
            }
        }

        /// <summary>For each of count pixels from origin on, at scale texels a pixel: the texel before, the one after (round the picture's edge), and how far between in 256ths.</summary>
        static int[] Texels(int count, double origin, double scale, int side)
        {
            int[] o = new int[count * 3];
            for (int i = 0; i < count; i++)
            {
                double t = Wrap((origin + i) * scale, side);
                int t0 = (int)t;
                if (t0 >= side) t0 = side - 1;
                o[i * 3] = t0;
                o[i * 3 + 1] = t0 + 1 >= side ? 0 : t0 + 1;
                o[i * 3 + 2] = (int)((t - t0) * 256.0);
            }
            return o;
        }

        static double Wrap(double v, int n) { double m = v % n; return m < 0 ? m + n : m; }

        static byte[] edgeMask;
        static int edgeW, edgeH;
        static MapArt.Picture edgeOf;

        /// <summary>
        /// The aged edge over a picture: a box whose corners keep their shape (EdgeCorner pixels each way) while its
        /// sides stretch to the picture's size. Fixed to the picture, not to the land.
        /// </summary>
        public static void Edge(MapCanvas c, MapArt art)
        {
            MapArt.Picture e = art != null ? art.Get("edge") : null;
            if (e == null || e.Channels != 1) return;
            if (edgeMask == null || edgeW != c.W || edgeH != c.H || !ReferenceEquals(edgeOf, e))
            {
                edgeMask = EdgeMask(e, c.W, c.H);
                edgeW = c.W; edgeH = c.H; edgeOf = e;
            }
            int tint = Darker(Rule, 0.8f);
            int tr = (tint >> 16) & 255, tg = (tint >> 8) & 255, tb = tint & 255;
            for (int i = 0; i < edgeMask.Length; i++)
            {
                int m = edgeMask[i];
                if (m == 0) continue;
                int a = (int)(m * EdgeStrength + 0.5f);
                int p = c.Px[i], r = (p >> 16) & 255, g = (p >> 8) & 255, b = p & 255;
                r += ((tr - r) * a + (tr >= r ? 127 : -127)) / 255;
                g += ((tg - g) * a + (tg >= g ? 127 : -127)) / 255;
                b += ((tb - b) * a + (tb >= b ? 127 : -127)) / 255;
                c.Px[i] = (p & unchecked((int)0xFF000000)) | (r << 16) | (g << 8) | b;
            }
        }

        /// <summary>The edge's coverage over a picture of w x h pixels (for the tests too).</summary>
        public static byte[] EdgeMask(MapArt.Picture e, int w, int h)
        {
            byte[] m = new byte[w * h];
            float cornerU = e.W * 0.25f, cornerV = e.H * 0.25f;
            float[] us = new float[w];
            for (int x = 0; x < w; x++) us[x] = EdgeCoord(x + 0.5f, w, cornerU, e.W);
            for (int y = 0; y < h; y++)
            {
                float v = EdgeCoord(y + 0.5f, h, cornerV, e.H);
                for (int x = 0; x < w; x++)
                {
                    float a = SampleClamped(e, us[x], v);
                    m[y * w + x] = (byte)(a > 255 ? 255 : a < 0 ? 0 : (int)(a + 0.5f));
                }
            }
            return m;
        }

        /// <summary>Where a pixel of a box's side falls in the picture: its corners at their own scale, its middle stretched.</summary>
        static float EdgeCoord(float at, int size, float corner, int side)
        {
            float screenCorner = Math.Min(EdgeCorner, size * 0.5f);
            if (at < screenCorner) return at / screenCorner * corner;
            if (at > size - screenCorner) return side - (size - at) / screenCorner * corner;
            float middle = size - 2 * screenCorner;
            return middle <= 0 ? side * 0.5f : corner + (at - screenCorner) / middle * (side - 2 * corner);
        }

        static float SampleClamped(MapArt.Picture f, float u, float v)
        {
            u -= 0.5f; v -= 0.5f;
            if (u < 0) u = 0;
            if (v < 0) v = 0;
            if (u > f.W - 1) u = f.W - 1;
            if (v > f.H - 1) v = f.H - 1;
            int x0 = (int)u, y0 = (int)v, x1 = Math.Min(x0 + 1, f.W - 1), y1 = Math.Min(y0 + 1, f.H - 1);
            float fu = u - x0, fv = v - y0;
            byte[] d = f.Data;
            float top = d[y0 * f.W + x0] + (d[y0 * f.W + x1] - d[y0 * f.W + x0]) * fu;
            float bottom = d[y1 * f.W + x0] + (d[y1 * f.W + x1] - d[y1 * f.W + x0]) * fu;
            return top + (bottom - top) * fv;
        }

        static int Darker(int rgb, float by)
        {
            return ((int)(((rgb >> 16) & 255) * by) << 16) | ((int)(((rgb >> 8) & 255) * by) << 8) | (int)((rgb & 255) * by);
        }

        /// <summary>A line of the rule's color round the picture, a pixel in from its edge.</summary>
        public static void Border(MapCanvas c)
        {
            if (c.W < 4 || c.H < 4) return;
            c.Box(1, 1, c.W - 1, 2, Rule, 204);
            c.Box(1, c.H - 2, c.W - 1, c.H - 1, Rule, 204);
            c.Box(1, 2, 2, c.H - 2, Rule, 204);
            c.Box(c.W - 2, 2, c.W - 1, c.H - 2, Rule, 204);
        }

        /// <summary>How wide the rose is on a picture of this size; 0 when the picture is too small for one.</summary>
        public static int RoseWidth(int w, int h)
        {
            if (w < RoseFromWidth || h < RoseFromHeight) return 0;
            float want = Math.Min(w, h) * RoseShare;
            return (int)Math.Round(want < RoseLeast ? RoseLeast : want > RoseMost ? RoseMost : want);
        }

        /// <summary>The compass rose in the lower right: its fill in the page's color warmed by the rule, its lines in ink.</summary>
        public static void Rose(MapCanvas c, MapArt art)
        {
            int width = RoseWidth(c.W, c.H);
            if (width == 0 || art == null) return;
            int h1, h2;
            byte[] fill = art.Mask("rose_fill", width, out h1), ink = art.Mask("rose_ink", width, out h2);
            if (fill == null || ink == null || h1 != h2) return;
            int left = c.W - RoseMargin - width, top = c.H - RoseMargin - h1;
            int fillRgb = Mix(Vellum, Rule, 0.10f);
            for (int y = 0; y < h1; y++)
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x;
                    if (fill[i] != 0) c.Blend(left + x, top + y, fillRgb, fill[i] * 230 / 255);
                    if (ink[i] != 0) c.Blend(left + x, top + y, Ink, ink[i] * 235 / 255);
                }
        }

        static int Mix(int a, int b, float t)
        {
            int r = (int)(((a >> 16) & 255) + (((b >> 16) & 255) - ((a >> 16) & 255)) * t + 0.5f);
            int g = (int)(((a >> 8) & 255) + (((b >> 8) & 255) - ((a >> 8) & 255)) * t + 0.5f);
            int bl = (int)((a & 255) + ((b & 255) - (a & 255)) * t + 0.5f);
            return (r << 16) | (g << 8) | bl;
        }

        /// <summary>A symbol (as MapArt.Symbol makes it) with its middle at a point, its strength alpha of 255.</summary>
        public static void Symbol(MapCanvas c, int[] sym, int side, float cx, float cy, int alpha)
        {
            if (sym == null || alpha <= 0) return;
            int left = (int)Math.Round(cx - side * 0.5f), top = (int)Math.Round(cy - side * 0.5f);
            for (int y = 0; y < side; y++)
            {
                int py = top + y;
                if (py < 0 || py >= c.H) continue;
                for (int x = 0; x < side; x++)
                {
                    int px = left + x;
                    if (px < 0 || px >= c.W) continue;
                    int s = sym[y * side + x];
                    int a = (int)((uint)s >> 24);
                    if (a == 0) continue;
                    a = a * alpha / 255;
                    int sr = (s >> 16) & 255, sg = (s >> 8) & 255, sb = s & 255;
                    if (alpha != 255) { sr = sr * alpha / 255; sg = sg * alpha / 255; sb = sb * alpha / 255; }
                    int at = py * c.W + px, d = c.Px[at];
                    int inv = 255 - a;
                    int r = sr + (((d >> 16) & 255) * inv + 127) / 255, g = sg + (((d >> 8) & 255) * inv + 127) / 255, b = sb + ((d & 255) * inv + 127) / 255;
                    c.Px[at] = (d & unchecked((int)0xFF000000)) | ((r > 255 ? 255 : r) << 16) | ((g > 255 ? 255 : g) << 8) | (b > 255 ? 255 : b);
                }
            }
        }

        /// <summary>Every pixel of the picture graded (its alpha is kept).</summary>
        public static void Grade(MapCanvas c, float wash)
        {
            if (wash != tablesFor)
            {
                for (int v = 0; v < 256; v++)
                {
                    fullR[v] = (byte)GradeChannel(v, (Vellum >> 16) & 255, wash);
                    fullG[v] = (byte)GradeChannel(v, (Vellum >> 8) & 255, wash);
                    fullB[v] = (byte)GradeChannel(v, Vellum & 255, wash);
                }
                tablesFor = wash;
            }
            int[] px = c.Px;
            for (int i = 0; i < px.Length; i++)
            {
                int p = px[i], r = (p >> 16) & 255, g = (p >> 8) & 255, b = p & 255;
                // (luminance of 0.32 or more, in whole numbers: the full wash, from the tables)
                if (2126 * r + 7152 * g + 722 * b >= 816000)
                    px[i] = (p & unchecked((int)0xFF000000)) | (fullR[r] << 16) | (fullG[g] << 8) | fullB[b];
                else
                {
                    float w = WashOf(r, g, b, wash);
                    px[i] = (p & unchecked((int)0xFF000000)) | (GradeChannel(r, (Vellum >> 16) & 255, w) << 16)
                          | (GradeChannel(g, (Vellum >> 8) & 255, w) << 8) | GradeChannel(b, Vellum & 255, w);
                }
            }
        }
    }

    /// <summary>
    /// The world's regions, named on the land's map from far out (1.17). Where each name sits, and from which
    /// zoom to which, are Mattekar's (its canonical_pois_v1.json, MIT; NOTICE.md). A zoom's level is Mattekar's:
    /// 0 when the whole world is 256 x 256 tiles of 256 pixels (0.75 m a pixel), each level twice as far out;
    /// 5 about 24 m a pixel, 6 about 48, 7 about 96.
    /// </summary>
    /// <summary>
    /// 1.19: the world's landmarks as Mattekar's map has them (its canonical_pois_v1.json at c0689d3, the records
    /// of the kind "landmark"; their names and where they are placed after the Asheron's Call Community Wiki's
    /// map, as Mattekar's own notice says: see NOTICE.md). Drawn with their symbol and name from Mattekar's
    /// level 5 inward, as it draws them.
    /// </summary>
    public static class MapLandmarks
    {
        public static readonly string[] Names = {
            "Aerlinthe Island", "Caulcano", "Fumarole Plain", "Mount Esper", "Obsidian Plains", "Obsidian Span", "Singularity Caul Island", "Ulgrim's Island" };
        /// <summary>Where each is: north and east, in map coordinates.</summary>
        public static readonly double[] NS = { 88.3, -94.8, 53.0, 65.9, -64.1, 34.6, -95.5, -95.0 };
        public static readonly double[] EW = { 46.4, -94.8, 46.0, 15.1, -63.8, 41.6, -94.5, -10.8 };
        /// <summary>The furthest out a landmark is drawn: Mattekar's level 5 (about 34 m a pixel).</summary>
        public const int MostLevel = 5;
    }

    public static class MapRegions
    {
        public static readonly string[] Names = {
            "Aerlinthe", "A'mun Desert", "Aphus Lassel", "Asheron's Island", "Dark Isle", "Direlands",
            "Halaetan Isles", "Inner Sea", "Linvak Mountain Range", "Lost Wish Mountain Range", "Marae Lassel",
            "Middle Osteth", "Northern Landbridge", "Northern Osteth", "Obsidian Plains", "Plains of Gaerwel",
            "Singularity Caul", "Southern Landbridge", "Southern Osteth", "Tiofor Woods", "Ulgrim's Island",
            "Vesayen Isles", "Vissidal", "Yushad Ridge" };
        /// <summary>Each name's middle: north and east, in map coordinates.</summary>
        public static readonly double[] NS = {
            85.5, -17.0, -8.5, 19.5, 91.0, -28.3, 90.1, -30.0, -69.7, 45.5, 35.7, 8.5, 17.0, 73.1, -64.1, 18.7,
            -92.0, -85.0, -57.0, 43.9, -95.0, -83.3, 78.2, -20.4 };
        public static readonly double[] EW = {
            42.0, 6.1, 90.1, 73.1, 57.8, -68.7, -81.0, -30.0, 38.8, 53.5, -78.2, 36.6, -52.7, -5.9, -63.8, 34.0,
            -86.0, -12.7, 47.6, 4.9, -10.8, 87.6, 64.6, 27.2 };
        /// <summary>The levels a name is written at, from and to.</summary>
        public static readonly byte[] From = { 6, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 6, 5, 6, 5, 5, 5, 6, 5, 5, 5 };
        public static readonly byte[] To = { 6, 7, 7, 7, 7, 7, 7, 7, 6, 6, 7, 7, 6, 7, 6, 6, 7, 6, 7, 6, 6, 7, 7, 5 };

        /// <summary>Meters a pixel at Mattekar's level 0: the world over 256 tiles of 256 pixels.</summary>
        public const double LevelZeroMpp = LandData.WorldMeters / 65536.0;

        /// <summary>Mattekar's zoom at so many meters a pixel: 0 at 0.75 m, one more for each doubling.</summary>
        public static double ZoomAt(double mpp) { return mpp <= 0 ? 0 : Math.Log(mpp / LevelZeroMpp, 2.0); }

        /// <summary>The level of the tiles at a zoom (0 to 8): the zoom rounded.</summary>
        public static int LevelAt(double mpp)
        {
            int level = (int)Math.Round(ZoomAt(mpp));
            return level < 0 ? 0 : level > 8 ? 8 : level;
        }

        /// <summary>How strongly a name is written at a level, of 255 (Mattekar's: 0.6, 0.8, 0.9).</summary>
        public static int AlphaAt(int level) { return level <= 5 ? 153 : level == 6 ? 204 : 230; }
    }

    /// <summary>
    /// The pictures the map is drawn with (1.17): Mattekar's symbols of the kinds of place, its compass rose, and
    /// its page's fibre and aged edge (MIT; NOTICE.md). Read from res/mapart.bin.gz (tools/make_mapart.py).
    /// </summary>
    public sealed class MapArt
    {
        public sealed class Picture
        {
            public string Name = "";
            public int W, H, Channels;
            public byte[] Data = new byte[0];
        }

        readonly Dictionary<string, Picture> pictures = new Dictionary<string, Picture>(StringComparer.Ordinal);
        readonly Dictionary<string, int[]> sized = new Dictionary<string, int[]>(StringComparer.Ordinal);
        readonly Dictionary<string, byte[]> sizedMask = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        public int Count { get { return pictures.Count; } }
        public Picture Get(string name) { Picture p; return pictures.TryGetValue(name, out p) ? p : null; }

        public static MapArt LoadGzip(Stream gz)
        {
            using (GZipStream z = new GZipStream(gz, CompressionMode.Decompress))
            using (MemoryStream m = new MemoryStream())
            {
                byte[] buf = new byte[8192];
                int n;
                while ((n = z.Read(buf, 0, buf.Length)) > 0) m.Write(buf, 0, n);
                return Parse(m.ToArray());
            }
        }

        public static MapArt Parse(byte[] d)
        {
            if (d == null || d.Length < 5 || d[0] != 'W' || d[1] != 'M' || d[2] != 'A' || d[3] != '1') throw new FormatException("not the map's pictures");
            MapArt art = new MapArt();
            int count = d[4], o = 5;
            for (int k = 0; k < count; k++)
            {
                if (o >= d.Length) throw new FormatException("the map's pictures end too soon");
                int len = d[o++];
                if (o + len + 5 > d.Length) throw new FormatException("the map's pictures end too soon");
                Picture p = new Picture();
                p.Name = System.Text.Encoding.ASCII.GetString(d, o, len);
                o += len;
                p.W = d[o] | (d[o + 1] << 8);
                p.H = d[o + 2] | (d[o + 3] << 8);
                p.Channels = d[o + 4];
                o += 5;
                if ((p.Channels != 1 && p.Channels != 4) || p.W == 0 || p.H == 0) throw new FormatException("a picture of the map's that isn't one: " + p.Name);
                int bytes = p.W * p.H * p.Channels;
                if (o + bytes > d.Length) throw new FormatException("the map's pictures end too soon");
                p.Data = new byte[bytes];
                Buffer.BlockCopy(d, o, p.Data, 0, bytes);
                o += bytes;
                art.pictures[p.Name] = p;
            }
            return art;
        }

        /// <summary>
        /// A symbol (symbol_city, ...) made side x side pixels, as colors multiplied by coverage and coverage
        /// (0xAARRGGBB): each pixel the mean of the part of the picture under it. Kept for the next time. Null
        /// when there is no such symbol.
        /// </summary>
        public int[] Symbol(string name, int side)
        {
            if (side < 1) side = 1;
            if (side > 96) side = 96;
            string key = name + "@" + side.ToString(CultureInfo.InvariantCulture);
            int[] done;
            if (sized.TryGetValue(key, out done)) return done;
            Picture p = Get(name);
            if (p == null || p.Channels != 4) return null;
            float[] acc = new float[side * side * 4];
            Resample(p, side, side, acc);
            int[] o = new int[side * side];
            for (int i = 0; i < o.Length; i++)
            {
                int a = (int)(acc[i * 4 + 3] + 0.5f), r = (int)(acc[i * 4] + 0.5f), g = (int)(acc[i * 4 + 1] + 0.5f), b = (int)(acc[i * 4 + 2] + 0.5f);
                if (a > 255) a = 255;
                if (r > a) r = a;
                if (g > a) g = a;
                if (b > a) b = a;
                o[i] = (a << 24) | (r << 16) | (g << 8) | b;
            }
            sized[key] = o;
            return o;
        }

        /// <summary>A one-channel picture (rose_ink, rose_fill) made width pixels wide, its height in keeping; kept for the next time.</summary>
        public byte[] Mask(string name, int width, out int height)
        {
            height = 0;
            Picture p = Get(name);
            if (p == null || p.Channels != 1 || width < 1) return null;
            height = Math.Max(1, (width * p.H + p.W / 2) / p.W);      // (rounded half up, the same on every runtime)
            string key = name + "@" + width.ToString(CultureInfo.InvariantCulture);
            byte[] done;
            if (sizedMask.TryGetValue(key, out done)) return done;
            float[] acc = new float[width * height];
            Resample(p, width, height, acc);
            byte[] o = new byte[width * height];
            for (int i = 0; i < o.Length; i++) { int v = (int)(acc[i] + 0.5f); o[i] = (byte)(v > 255 ? 255 : v); }
            sizedMask[key] = o;
            return o;
        }

        /// <summary>
        /// The picture onto w x h pixels, each the mean of the source under it (the part of each source pixel that
        /// lies under it counted). Four channels come out multiplied by coverage, one channel as it is.
        /// </summary>
        static void Resample(Picture p, int w, int h, float[] into)
        {
            int ch = p.Channels;
            double sx = p.W / (double)w, sy = p.H / (double)h;
            for (int y = 0; y < h; y++)
            {
                double y0 = y * sy, y1 = (y + 1) * sy;
                for (int x = 0; x < w; x++)
                {
                    double x0 = x * sx, x1 = (x + 1) * sx, area = 0;
                    double r = 0, g = 0, b = 0, a = 0;
                    for (int v = (int)y0; v < y1 && v < p.H; v++)
                    {
                        double wy = Math.Min(y1, v + 1) - Math.Max(y0, v);
                        if (wy <= 0) continue;
                        for (int u = (int)x0; u < x1 && u < p.W; u++)
                        {
                            double wx = Math.Min(x1, u + 1) - Math.Max(x0, u);
                            if (wx <= 0) continue;
                            double wgt = wx * wy;
                            int at = (v * p.W + u) * ch;
                            if (ch == 4)
                            {
                                double cov = p.Data[at + 3] / 255.0;
                                r += p.Data[at] * cov * wgt; g += p.Data[at + 1] * cov * wgt; b += p.Data[at + 2] * cov * wgt;
                                a += p.Data[at + 3] * wgt;
                            }
                            else a += p.Data[at] * wgt;
                            area += wgt;
                        }
                    }
                    if (area <= 0) continue;
                    int o = (y * w + x) * ch;
                    if (ch == 4) { into[o] = (float)(r / area); into[o + 1] = (float)(g / area); into[o + 2] = (float)(b / area); into[o + 3] = (float)(a / area); }
                    else into[o] = (float)(a / area);
                }
            }
        }
    }

    /// <summary>Paints a dungeon: ink on vellum. The level you look at is drawn full, the others faintly under it.</summary>
    public static class DungeonPainter
    {
        public const int Vellum = 0xE2D6B8, Wash = 0xC9B98F, Ink = 0x3F3226, Faint = 0xD6C8A4, Square = 0xBFB08A;

        readonly static float[] pts = new float[2 * 64];

        /// <summary>level: which of the map's levels is drawn full; -1 draws them all full.</summary>
        public static void Paint(MapCanvas c, MapLook look, DungeonMap map, int level)
        {
            c.Clear(Vellum);
            if (map == null || map.Empty) return;
            float wall = (float)Math.Max(1.2, Math.Min(3.0, 0.45 / look.Mpp));
            if (level >= 0)
            {
                // the other levels first, as a faint wash with no walls: enough to see what lies above and below
                bool any = false;
                foreach (MapFloor f in map.Floors)
                    if (f.Level != level && Lay(c, look, f)) any = true;
                if (any) c.Paint(Faint, 255);
            }
            bool some = false, squares = false;
            foreach (MapFloor f in map.Floors)
            {
                if (level >= 0 && f.Level != level) continue;
                if (f.Plain) { squares = true; continue; }
                if (Lay(c, look, f)) some = true;
            }
            if (some) c.Paint(Wash, 255);
            if (squares)
            {
                // rooms whose shape couldn't be read: plain squares, a shade apart and with a rim, since they have no walls
                foreach (MapFloor f in map.Floors)
                {
                    if (!f.Plain || (level >= 0 && f.Level != level)) continue;
                    if (!Lay(c, look, f)) continue;
                    c.Paint(Square, 255);
                    for (int i = 0; i + 1 < f.Points.Length; i += 2)
                    {
                        int j = i + 2 < f.Points.Length ? i + 2 : 0;
                        c.LinePath(look.Px(f.Points[i]), look.Py(f.Points[i + 1]), look.Px(f.Points[j]), look.Py(f.Points[j + 1]), 1f);
                    }
                    c.Paint(Ink, 110);
                }
            }
            bool walls = false;
            List<float> w = map.Walls;
            for (int i = 0; i + DungeonMap.WallStride <= w.Count; i += DungeonMap.WallStride)
            {
                if (level >= 0 && (int)w[i + 5] != level) continue;
                float ax = look.Px(w[i]), ay = look.Py(w[i + 1]), bx = look.Px(w[i + 2]), by = look.Py(w[i + 3]);
                if ((ax < -4 && bx < -4) || (ay < -4 && by < -4) || (ax > c.W + 4 && bx > c.W + 4) || (ay > c.H + 4 && by > c.H + 4)) continue;
                c.LinePath(ax, ay, bx, by, wall);
                walls = true;
            }
            if (walls) c.Paint(Ink, 255);
        }

        static bool Lay(MapCanvas c, MapLook look, MapFloor f)
        {
            int n = f.Points.Length / 2;
            if (n < 3 || n > 64) return false;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                float x = look.Px(f.Points[i * 2]), y = look.Py(f.Points[i * 2 + 1]);
                pts[i * 2] = x; pts[i * 2 + 1] = y;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
            if (maxX < 0 || maxY < 0 || minX > c.W || minY > c.H) return false;
            c.Path(pts, n);
            return true;
        }
    }
}
