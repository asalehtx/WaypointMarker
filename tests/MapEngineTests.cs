// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// MapEngineTests.cs - the map (1.16), the upper half: the canvas it is drawn on, its letters, the land's
// picture and a dungeon's, and the engine's side: opening and closing, where the game's files are, what is
// marked on the map (you, the marker, places, favorites, the quest you follow, NPCs with a quest for you),
// and what the mouse does (a pull, the wheel, a click). On the made-up world of RouteTests.cs, with the
// files of MapFixture.cs for its land and rooms.
// Part of the test program in Tests.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Text;
using WaypointMarker;

public static partial class Tests
{
    const int White = 0xFFFFFF, Sea = 0x2D608B, Grass = 0x7A9C56, LitGrass = 0x7C9E57, LitGrassClose = 0x7C9F57, Vellum = 0xE2D6B8, Wash = 0xC9B98F;

    /// <summary>1.17: a color of the land as the map shows it, washed into the page at the zoom the engine looks at.</summary>
    static int Ground(Engine e, int rgb) { return MapAtlas.GradeOne(rgb, MapAtlas.WashAt(e.MapLookNow.Mpp)); }

    static int Rgb(MapCanvas c, int x, int y) { return c.Px[y * c.W + x] & 0xFFFFFF; }

    /// <summary>Are two pictures the same, pixel for pixel? (-1: they are, else the first pixel that differs.)</summary>
    static int FirstApart(MapCanvas a, MapCanvas b)
    {
        if (a.W != b.W || a.H != b.H) return 0;
        for (int i = 0; i < a.Px.Length; i++) if (a.Px[i] != b.Px[i]) return i;
        return -1;
    }

    static bool Close(int rgb, int want, int slack)
    {
        return Math.Abs(((rgb >> 16) & 255) - ((want >> 16) & 255)) <= slack && Math.Abs(((rgb >> 8) & 255) - ((want >> 8) & 255)) <= slack
            && Math.Abs((rgb & 255) - (want & 255)) <= slack;
    }

    static string Hex(int rgb) { return (rgb & 0xFFFFFF).ToString("X6"); }

    /// <summary>How many pixels of a canvas are not this color.</summary>
    static int Others(MapCanvas c, int rgb)
    {
        int n = 0;
        foreach (int p in c.Px) if ((p & 0xFFFFFF) != rgb) n++;
        return n;
    }

    /// <summary>White paint on black: how much paint lies on the canvas, in whole pixels' worth.</summary>
    static double Paint(MapCanvas c)
    {
        double sum = 0;
        foreach (int p in c.Px) sum += (p & 255) / 255.0;
        return sum;
    }

    static MapCanvas Blank(int w, int h, int rgb)
    {
        MapCanvas c = new MapCanvas(w, h);
        c.Clear(rgb);
        return c;
    }

    // ============================================================================================
    static void MapCanvasTests()
    {
        section = "map: the canvas";
        MapCanvas c = new MapCanvas(20, 10);
        Check("a canvas of the size asked for", c.W == 20 && c.H == 10 && c.Px.Length == 200 && MapCanvas.Rgb(1, 2, 3) == unchecked((int)0xFF010203));
        Check("no canvas of no size, or of a size beyond use", Throws<ArgumentOutOfRangeException>(delegate { new MapCanvas(0, 5); }) && Throws<ArgumentOutOfRangeException>(delegate { new MapCanvas(5, 0); })
            && Throws<ArgumentOutOfRangeException>(delegate { new MapCanvas(4097, 1); }) && new MapCanvas(4096, 1).W == 4096);
        c.Clear(0x123456);
        Check("cleared to a color: every pixel, solid", Others(c, 0x123456) == 0 && c.Px[0] == unchecked((int)0xFF123456));
        c.Clear(0);
        c.Blend(3, 4, White, 0);
        c.Blend(4, 4, White, 255);
        c.Blend(5, 4, White, 128);
        c.Blend(-1, 4, White, 255); c.Blend(20, 4, White, 255); c.Blend(3, -1, White, 255); c.Blend(3, 10, White, 255);
        Check("a pixel toward a color: not at all, all the way, halfway; off the canvas nothing happens", Rgb(c, 3, 4) == 0 && Rgb(c, 4, 4) == White && Close(Rgb(c, 5, 4), 0x808080, 1)
            && Others(c, 0) == 2 && (c.Px[4 * 20 + 5] >> 24 & 255) == 255, Hex(Rgb(c, 5, 4)));
        c.Clear(0);
        c.Box(2, 3, 5, 6, White, 255);
        Check("a box of whole pixels: its right and bottom edges not counted", Others(c, 0) == 9 && Rgb(c, 2, 3) == White && Rgb(c, 4, 5) == White && Rgb(c, 5, 5) == 0 && Rgb(c, 4, 6) == 0 && Rgb(c, 1, 3) == 0);
        c.Clear(0);
        c.Box(-5, -5, 3, 2, White, 255);
        c.Box(18, 8, 50, 50, White, 128);
        Check("...cut at the canvas's edges; half-strength paint", Rgb(c, 0, 0) == White && Rgb(c, 2, 1) == White && Rgb(c, 3, 1) == 0 && Close(Rgb(c, 19, 9), 0x808080, 1) && Others(c, 0) == 6 + 4);

        // shapes with smooth edges
        c.Clear(0);
        c.Polygon(new float[] { 2, 2, 6, 2, 6, 5, 2, 5 }, 4, White, 255);
        int[] one = (int[])c.Px.Clone();
        Check("a shape on whole pixels fills them and no other", Others(c, 0) == 12 && Rgb(c, 2, 2) == White && Rgb(c, 5, 4) == White && Rgb(c, 6, 4) == 0 && Rgb(c, 5, 5) == 0 && Rgb(c, 1, 2) == 0);
        c.Clear(0);
        c.Polygon(new float[] { 2, 5, 6, 5, 6, 2, 2, 2 }, 4, White, 255);
        Check("...given the other way round: the same picture", SamePixels(c.Px, one));
        c.Clear(White);
        c.Polygon(new float[] { 2.5f, 2, 5.5f, 2, 5.5f, 4, 2.5f, 4 }, 4, 0, 255);
        Check("a pixel half inside the shape gets half the paint", Close(Rgb(c, 2, 2), 0x7F7F7F, 2) && Close(Rgb(c, 5, 3), 0x7F7F7F, 2) && Rgb(c, 3, 2) == 0 && Rgb(c, 4, 3) == 0 && Rgb(c, 1, 2) == White
            && Rgb(c, 6, 2) == White && Rgb(c, 3, 4) == White, Hex(Rgb(c, 2, 2)));
        c.Clear(White);
        c.Polygon(new float[] { 2, 2.25f, 6, 2.25f, 6, 4, 2, 4 }, 4, 0, 255);
        Check("...three quarters inside, three quarters of it", Close(Rgb(c, 3, 2), 0x404040, 2) && Rgb(c, 3, 3) == 0, Hex(Rgb(c, 3, 2)));
        MapCanvas big = Blank(60, 50, 0);
        big.Polygon(new float[] { 5.3f, 4.1f, 51.7f, 9.9f, 20.2f, 44.4f }, 3, White, 255);
        double area = Math.Abs((51.7 - 5.3) * (44.4 - 4.1) - (20.2 - 5.3) * (9.9 - 4.1)) / 2;
        Check("a triangle anywhere: as much paint as its area", Math.Abs(Paint(big) - area) < area * 0.01, Paint(big).ToString("0.0") + " of " + area.ToString("0.0"));
        big.Clear(0);
        big.Polygon(new float[] { 10, 10, 40, 10, 40, 40, 25, 20, 10, 40 }, 5, White, 255);     // an M: a notch cut into its bottom edge
        Check("a shape with a notch: nothing in the notch", Rgb(big, 25, 35) == 0 && Rgb(big, 25, 15) == White && Rgb(big, 12, 35) == White && Rgb(big, 38, 35) == White
            && Math.Abs(Paint(big) - (900 - 300)) < 8, Paint(big).ToString("0.0"));

        // off the canvas
        c.Clear(0);
        c.Polygon(new float[] { -100, -100, 200, -100, 200, 200, -100, 200 }, 4, White, 255);
        Check("a shape bigger than the canvas covers it", Others(c, White) == 0);
        c.Clear(0);
        c.Polygon(new float[] { -30, 2, -10, 2, -10, 8, -30, 8 }, 4, White, 255);
        c.Polygon(new float[] { 30, 2, 50, 2, 50, 8, 30, 8 }, 4, White, 255);
        c.Polygon(new float[] { 2, -30, 8, -30, 8, -10, 2, -10 }, 4, White, 255);
        c.Polygon(new float[] { 2, 30, 8, 30, 8, 50, 2, 50 }, 4, White, 255);
        Check("a shape wholly off it, to any side, paints nothing", Others(c, 0) == 0);
        c.Polygon(new float[] { -3, 2, 3, 2, 3, 5, -3, 5 }, 4, White, 255);
        c.Polygon(new float[] { 17, 7, 25, 7, 25, 15, 17, 15 }, 4, White, 255);
        c.Polygon(new float[] { 8, -4, 10, -4, 10, 1, 8, 1 }, 4, White, 255);
        Check("a shape half off it: the half that is on", Others(c, 0) == 9 + 9 + 2 && Rgb(c, 0, 2) == White && Rgb(c, 2, 4) == White && Rgb(c, 3, 4) == 0 && Rgb(c, 19, 9) == White
            && Rgb(c, 17, 7) == White && Rgb(c, 16, 7) == 0 && Rgb(c, 8, 0) == White && Rgb(c, 8, 1) == 0, Others(c, 0).ToString());
        c.Clear(0);
        c.Polygon(new float[] { 5, 5, 6, 6 }, 2, White, 255);
        c.Polygon(new float[] { 5, 5, 5, 5, 5, 5 }, 3, White, 255);
        c.Paint(White, 255);
        Check("no shape at all: two corners, three in one spot, nothing laid down", Others(c, 0) == 0);

        // several outlines, one coat of paint
        c.Clear(0);
        c.Path(new float[] { 2, 2, 8, 2, 8, 6, 2, 6 }, 4);
        c.Path(new float[] { 5, 6, 5, 2, 12, 2, 12, 6 }, 4);                 // overlaps the first, and runs the other way round
        c.Paint(White, 128);
        Check("outlines that overlap, painted at once: one coat where they do", Close(Rgb(c, 3, 3), 0x808080, 1) && Close(Rgb(c, 6, 3), 0x808080, 1) && Close(Rgb(c, 10, 3), 0x808080, 1)
            && Others(c, 0) == 40, Hex(Rgb(c, 6, 3)));
        c.Clear(0);
        c.Path(new float[] { 2, 2, 12, 2, 12, 8, 2, 8 }, 4);
        c.Hole(new float[] { 4, 4, 10, 4, 10, 6, 4, 6 }, 4);
        c.Paint(White, 255);
        Check("a hole cuts its inside out", Rgb(c, 5, 5) == 0 && Rgb(c, 9, 4) == 0 && Rgb(c, 3, 5) == White && Rgb(c, 5, 3) == White && Rgb(c, 10, 5) == White && Others(c, 0) == 60 - 12);

        // strokes and circles
        c.Clear(0);
        c.Line(2, 5, 12, 5, 2, White, 255);
        Check("a stroke two pixels wide: its length times its width", Others(c, 0) == 20 && Rgb(c, 2, 4) == White && Rgb(c, 11, 5) == White && Rgb(c, 12, 5) == 0 && Rgb(c, 5, 3) == 0 && Rgb(c, 5, 6) == 0);
        c.Clear(0);
        c.Line(5, 5, 5, 5, 3, White, 255);
        Check("a stroke of no length is none", Others(c, 0) == 0);
        big.Clear(0);
        big.Line(10, 10, 40, 40, 3, White, 255);
        Check("a slanted stroke: as much paint as its length times its width", Math.Abs(Paint(big) - 3 * Math.Sqrt(1800)) < 2, Paint(big).ToString("0.0"));
        big.Clear(0);
        big.LinePath(10, 20, 40, 20, 4);
        big.LinePath(25, 5, 25, 35, 4);
        big.Paint(White, 128);
        Check("two strokes that cross, painted at once: no darker where they cross", Close(Rgb(big, 25, 20), 0x808080, 1) && Close(Rgb(big, 12, 20), 0x808080, 1) && Close(Rgb(big, 25, 8), 0x808080, 1));
        big.Clear(0);
        big.Disc(30, 25, 10, White, 255);
        double sides = 28, round = sides / 2 * 100 * Math.Sin(2 * Math.PI / sides);
        Check("a disc: its middle, not its corners, and about a circle's worth of paint", Rgb(big, 30, 25) == White && Rgb(big, 38, 25) == White && Rgb(big, 38, 33) == 0 && Rgb(big, 30, 36) == 0
            && Math.Abs(Paint(big) - round) < 2 && round > Math.PI * 100 * 0.98, Paint(big).ToString("0.0") + " of " + round.ToString("0.0"));
        big.Clear(0);
        big.Ring(30, 25, 10, 3, White, 255);
        Check("a ring: its line, not its middle", Rgb(big, 30, 25) == 0 && Rgb(big, 34, 25) == 0 && Rgb(big, 38, 25) == White && Rgb(big, 30, 16) == White && Rgb(big, 30, 36) == 0
            && Math.Abs(Paint(big) - round * (1 - 0.49)) < 3, Paint(big).ToString("0.0"));
        big.Clear(0);
        big.Ring(30, 25, 2, 5, White, 255);
        big.Disc(10, 10, 0, White, 255);
        Check("a ring thicker than it is wide is a disc; a disc of no size is none", Rgb(big, 30, 25) == White && Rgb(big, 10, 10) == 0);
    }

    static bool SamePixels(int[] a, int[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    static MapFont TheFont()
    {
        using (FileStream f = File.OpenRead(mapFontPath)) return MapFont.LoadGzip(f);
    }

    // ============================================================================================
    static void MapFontTests()
    {
        section = "map: its letters";
        MapFont font = TheFont();
        Check("five sizes of letters: places, towns (bigger), and regions from close to far (biggest first)", font.Faces == 5 && font.LineHeight(0) >= 10 && font.LineHeight(0) <= 16
            && font.LineHeight(1) > font.LineHeight(0) && font.LineHeight(2) > font.LineHeight(3) && font.LineHeight(3) > font.LineHeight(4) && font.LineHeight(4) > font.LineHeight(0)
            && font.Ascent(0) > 6 && font.Ascent(0) < font.LineHeight(0) && font.LineHeight(5) == 0 && font.Ascent(5) == 0,
            font.LineHeight(0) + " " + font.LineHeight(1) + " " + font.LineHeight(2) + " " + font.LineHeight(3) + " " + font.LineHeight(4));
        int w = font.Measure(0, "Holtburg");
        Check("how wide a text comes out: letter by letter", w > 30 && w < 70 && font.Measure(0, "") == 0 && font.Measure(0, null) == 0 && font.Measure(5, "x") == 0
            && font.Measure(0, "ab") == font.Measure(0, "a") + font.Measure(0, "b") && font.Measure(1, "Holtburg") > w && font.Measure(0, "i") < font.Measure(0, "W"), w.ToString());
        Check("a curly quote is the straight one; a letter it doesn't have is a question mark", font.Measure(0, "Elders’ Gate") == font.Measure(0, "Elders' Gate")
            && font.Measure(0, "‘") == font.Measure(0, "'") && font.Measure(0, "中") == font.Measure(0, "?") && font.Measure(0, "é") > 0);

        MapCanvas c = Blank(120, 40, White);
        font.Draw(c, 0, 10, 8, "Holtburg", 0, 255, 0, 0);
        int left = 999, right = -1, top = 999, bottom = -1, inked = 0, solid = 0;
        for (int y = 0; y < c.H; y++)
            for (int x = 0; x < c.W; x++)
            {
                int p = Rgb(c, x, y);
                if (p == White) continue;
                inked++;
                if (Close(p, 0, 64)) solid++;          // (mostly inked: three quarters or more)
                if (x < left) left = x;
                if (x > right) right = x;
                if (y < top) top = y;
                if (y > bottom) bottom = y;
            }
        Check("a text is written where it is put: inside the box it measures", inked > 80 && solid > 10 && left >= 10 && left <= 12 && right <= 10 + w && right > 10 + w - 5
            && top >= 8 && bottom <= 8 + font.LineHeight(0), inked + " pixels, " + left + ".." + right + " x " + top + ".." + bottom + " solid " + solid + " w " + w + " line " + font.LineHeight(0));
        MapCanvas rim = Blank(120, 40, White);
        font.Draw(rim, 0, 10, 8, "Holtburg", 0, 255, 0xFF0000, 255);
        int red = 0;
        bool asBefore = true;
        for (int i = 0; i < rim.Px.Length; i++)
        {
            int p = rim.Px[i] & 0xFFFFFF, plain = c.Px[i] & 0xFFFFFF;
            if (plain == White) { if (p != White) red++; }
            else if (((p >> 8) & 255) > ((plain >> 8) & 255)) asBefore = false;      // (over a red rim a letter's pixel is no lighter than over white)
        }
        int redder = 0;
        bool near = true;
        for (int i = 0; i < rim.Px.Length; i++)
        {
            int p = rim.Px[i] & 0xFFFFFF, plain = c.Px[i] & 0xFFFFFF;
            if (plain != White && ((p >> 8) & 255) < ((plain >> 8) & 255)) redder++;
            if (plain == White && p != White)
            {
                // a pixel of the rim: a letter's ink within a pixel of it
                bool beside = false;
                int x = i % rim.W, y = i / rim.W;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (x + dx >= 0 && y + dy >= 0 && x + dx < rim.W && y + dy < rim.H && (c.Px[(y + dy) * rim.W + x + dx] & 0xFFFFFF) != White) beside = true;
                if (!beside) near = false;
            }
        }
        Check("...with a rim: the letters as before, and a line of the rim's color around them, a pixel wide, under the letters' own edges too", asBefore && red > 60 && Rgb(rim, left - 1, top + 3) != White
            && Rgb(rim, left - 2, top + 3) == White && redder > 20 && near, red + " " + redder + " " + near);
        MapCanvas none = Blank(120, 40, White);
        font.Draw(none, 0, 10, 8, "Holtburg", 0, 0, 0, 0);
        font.Draw(none, 0, 10, 8, "", 0, 255, 0, 0);
        font.Draw(none, 0, 10, 8, null, 0, 255, 0, 0);
        font.Draw(none, 7, 10, 8, "Holtburg", 0, 255, 0, 0);
        font.Draw(none, 0, 500, 8, "Holtburg", 0, 255, 0, 0);
        font.Draw(none, 0, 10, -200, "Holtburg", 0, 255, 0, 0);
        Check("nothing is written: no ink, no text, no such size, off the canvas", Others(none, White) == 0);
        font.Draw(none, 1, -8, -4, "Holtburg", 0, 255, 0, 255);
        font.Draw(none, 1, 100, 34, "Holtburg", 0, 255, 0, 255);
        Check("half off the canvas: the half that is on", Others(none, White) > 20);
        Check("not the letters' file", Throws<FormatException>(delegate { MapFont.Parse(null); }) && Throws<FormatException>(delegate { MapFont.Parse(new byte[] { 1, 2, 3, 4, 5, 6 }); })
            && Throws<FormatException>(delegate { MapFont.Parse(new byte[3]); }) && MapFont.Parse(new byte[] { (byte)'W', (byte)'M', (byte)'F', (byte)'1', 0 }).Faces == 0);
    }

    // ============================================================================================
    static void MapPainterTests()
    {
        section = "map: the land's picture";
        Near("flat ground is as bright as its color", LandPainter.Shade(0, 0), 1.0, 1e-6);
        Near("a slope that climbs to the east faces the light from the north-west", LandPainter.Shade(0.25f, 0), 1.017204, 1e-5);
        Near("...one that falls to the east is in the shade", LandPainter.Shade(-0.25f, 0), 0.979373, 1e-5);
        Near("...one that climbs to the north is in the shade", LandPainter.Shade(0, 0.25f), 0.979373, 1e-5);
        Near("...one that falls to the north faces the light", LandPainter.Shade(0, -0.25f), 1.017204, 1e-5);
        Near("a cliff away from the light: no darker than the darkest", LandPainter.Shade(-10, 10), 0.70, 1e-6);
        Near("a cliff toward it", LandPainter.Shade(10, -10), 1.035625, 1e-5);
        Check("the colors of the ground: grass, sand, snow, a bay, deep sea; 32 of them", LandPainter.ColorOf(1) == Grass && LandPainter.ColorOf(10) == 0xCDB870 && LandPainter.ColorOf(15) == 0xF0F3F5
            && LandPainter.ColorOf(16) == 0x4585AA && LandPainter.ColorOf(20) == Sea && LandPainter.DeepSea == Sea && LandPainter.ColorOf(33) == Grass);

        MapSource src = new MapSource();
        src.Open(mapWith);
        src.BeginLand(false);
        LandPainter p = src.Painter;
        int wx = 0x20 * 8, wy = 0x30 * 8;
        Check("the roads: a stretch between each two road corners next to each other", p.RoadStretches == 7, p.RoadStretches.ToString());
        Near("each corner's light: on the slope at Westham, ten steps brighter than flat ground", p.LightAt(wx + 3, wy + 3), 1 + 10 * 0.42 / 255, 1e-6);
        Near("...on Eastwick's level ground: the color as it is", p.LightAt(0x40 * 8 + 3, wy + 3), 1.0, 1e-9);
        Near("...on water, whatever lies under it", p.LightAt(0x30 * 8 + 3, wy + 3), 1.0, 1e-9);
        Near("...where the land drops 178 m over two cells at the patch's east edge: in the shade", p.LightAt(0x22 * 8, wy + 3), 1 - 137 * 0.42 / 255, 1e-6);
        Check("flat ground's light, and a step's worth", LandPainter.FlatLight == 182 && LandPainter.ShadeLow == 0.70f && LandPainter.ShadeHigh == 1.12f
            && Math.Abs(LandPainter.LightStep - 0.42f / 255f) < 1e-9);

        // a meter a pixel, Westham's middle in the middle of the picture: pixel (x, y) is x - 100 m east and 100 - y m north of it
        MapCanvas c = new MapCanvas(200, 200);
        double westX = 0x20 * 192 + 96, westY = 0x30 * 192 + 96;
        p.Paint(c, new MapLook(westX, westY, 1, 200, 200));
        Check("grass on the slope: its color, lit", Rgb(c, 40, 100) == LitGrassClose && Rgb(c, 40, 160) == LitGrassClose && Rgb(c, 70, 150) == LitGrassClose,
            Hex(Rgb(c, 40, 160)) + " " + Hex(Rgb(c, 70, 150)));
        Check("every pixel is solid", AllSolid(c.Px));
        // the road: ten meters of it at full strength, a pixel and a half each side of it soft (1.17)
        int roadSoft = Mixed(LitGrassClose, LandPainter.RoadColor, LandPainter.RoadSoftAlpha), road = Mixed(roadSoft, LandPainter.RoadColor, LandPainter.RoadAlpha);
        Check("the road through the middle: ten meters wide, over the grass, its edge soft", Rgb(c, 100, 100) == road && Rgb(c, 95, 150) == road && Rgb(c, 104, 80) == road
            && Rgb(c, 94, 100) == roadSoft && Rgb(c, 105, 100) == roadSoft && Rgb(c, 90, 100) == LitGrassClose && Rgb(c, 108, 100) == LitGrassClose
            && Rgb(c, 106, 100) != LitGrassClose && Rgb(c, 106, 100) != roadSoft, Hex(Rgb(c, 100, 100)) + " " + Hex(Rgb(c, 94, 100)) + " " + Hex(Rgb(c, 106, 100))
            );
        Check("...and it ends where its last corner is (72 m north), with a round end", Close(Rgb(c, 100, 30), road, 8) && Close(Rgb(c, 100, 25), road, 12) && !Close(Rgb(c, 100, 20), road, 12)
            && !Close(Rgb(c, 95, 24), road, 12) && Rgb(c, 100, 199) == road, Hex(Rgb(c, 100, 25)) + " " + Hex(Rgb(c, 100, 20)) + " " + Hex(Rgb(c, 95, 24)));
        MapCanvas again = new MapCanvas(200, 200);
        p.Paint(again, new MapLook(westX, westY, 1, 200, 200));
        p.Paint(c, new MapLook(westX, westY, 1, 200, 200));
        Check("painted again: the same picture", SamePixels(c.Px, again.Px));
        p.Paint(c, new MapLook(westX, westY + 192, 1, 200, 200));
        Check("snow to the north, lit", Rgb(c, 100, 100) == 0xF4F7F9 && Rgb(c, 100, 140) == 0xF4F7F9, Hex(Rgb(c, 100, 100)));
        p.Paint(c, new MapLook(westX + 192, westY, 1, 200, 200));
        Check("sand to the east, lit", Rgb(c, 120, 100) == 0xD1BB72 && Rgb(c, 120, 120) == 0xD1BB72, Hex(Rgb(c, 120, 100)) + " " + Hex(Rgb(c, 120, 120)));
        p.Paint(c, new MapLook(westX + 96, westY, 1, 200, 200));
        // smoothed over two corners each way (1.17): the grass gives way to the sand over the 48 m each side of where they meet
        // (between the contours, every 40 m: 20, 60, ... are clear of them)
        int r20 = (Rgb(c, 20, 100) >> 16) & 255, r60 = (Rgb(c, 60, 100) >> 16) & 255, r100 = (Rgb(c, 100, 100) >> 16) & 255, r140 = (Rgb(c, 140, 100) >> 16) & 255, r180 = (Rgb(c, 180, 100) >> 16) & 255;
        Check("where two kinds of ground meet, one runs into the other over the cells around (its red rising all the way)", Rgb(c, 20, 100) == LitGrassClose && Rgb(c, 180, 100) == 0xD1BB72
            && r20 < r60 && r60 < r100 && r100 < r140 && r140 <= r180 && !Close(Rgb(c, 60, 100), LitGrassClose, 2) && !Close(Rgb(c, 100, 100), 0xD1BB72, 10),
            Hex(Rgb(c, 20, 100)) + " " + Hex(Rgb(c, 60, 100)) + " " + Hex(Rgb(c, 100, 100)) + " " + Hex(Rgb(c, 140, 100)) + " " + Hex(Rgb(c, 180, 100)));
        p.Paint(c, new MapLook(0x30 * 192 + 96, westY, 1, 200, 200));
        Check("the bay: water, level, no light or shade on it", Rgb(c, 100, 100) == 0x4585AA && Rgb(c, 60, 140) == 0x4585AA && Rgb(c, 140, 60) == 0x4585AA,
            Hex(Rgb(c, 100, 100)) + " " + Hex(Rgb(c, 60, 140)));
        Check("...and where it meets the deep sea, no coast: the one water runs into the other", !Close(Rgb(c, 2, 100), 0x4585AA, 3) && !Close(Rgb(c, 2, 100), Sea, 3)
            && Close(Rgb(c, 2, 100), Mixed(0x4585AA, Sea, 128), 20), Hex(Rgb(c, 2, 100)));
        p.Paint(c, new MapLook(0x50 * 192 + 96, westY, 1, 200, 200));
        Check("where the file has no land: deep sea", Others(c, Sea) == 0);
        p.Paint(c, new MapLook(-50, -50, 1, 200, 200));
        Check("off the world's edge: deep sea", Others(c, Sea) == 0);
        p.Paint(c, new MapLook(LandData.WorldMeters + 20, LandData.WorldMeters + 20, 1, 200, 200));
        Check("...off its far edge too", Others(c, Sea) == 0);

        // the coast west of Westham's land, a meter a pixel: the deep sea, a line of ink two pixels wide, the land
        MapCanvas pc = new MapCanvas(200, 3);
        p.Paint(pc, new MapLook(0x1F * 192, westY, 1, 200, 3));
        Check("the coast: the deep sea right up to it, a line of the coast's ink two pixels wide where land and water meet, then the land",
            Rgb(pc, 70, 1) == Sea && Rgb(pc, 86, 1) == Sea && Close(Rgb(pc, 87, 1), LandPainter.CoastInk, 16) && Close(Rgb(pc, 88, 1), LandPainter.CoastInk, 16)
            && Rgb(pc, 87, 1) == 0x39332C && Rgb(pc, 88, 1) == 0x413927
            && !Close(Rgb(pc, 89, 1), LandPainter.CoastInk, 60) && ((Rgb(pc, 89, 1) >> 8) & 255) > ((Rgb(pc, 89, 1) >> 16) & 255) && ((Rgb(pc, 89, 1) >> 8) & 255) > (Rgb(pc, 89, 1) & 255),
            Hex(Rgb(pc, 86, 1)) + " " + Hex(Rgb(pc, 87, 1)) + " " + Hex(Rgb(pc, 88, 1)) + " " + Hex(Rgb(pc, 89, 1)));
        // the contours on Westham's slope (it climbs 6 m a corner, so 10 m of height are 40 m apart)
        MapCanvas pk = new MapCanvas(200, 3);
        p.Paint(pk, new MapLook(westX, westY, 1, 200, 3));
        Check("contours: every 10 m of height a darker line a couple of pixels wide, fading off it; every fifth darker still", Rgb(pk, 91, 1) == 0x729250 && Rgb(pk, 92, 1) == 0x729250
            && Rgb(pk, 51, 1) == 0x69874A && Rgb(pk, 52, 1) == 0x69874A && Rgb(pk, 89, 1) == LitGrassClose && Rgb(pk, 50, 1) == LitGrassClose && Rgb(pk, 53, 1) == LitGrassClose
            && LandPainter.ContourMeters == 10f && LandPainter.IndexEvery == 5, Hex(Rgb(pk, 91, 1)) + " " + Hex(Rgb(pk, 51, 1)));
        // the short ways (a cell all land or all water, the light once a cell) change nothing: the coast and the slopes at several zooms
        bool asLong = true;
        string longOff = "";
        foreach (double z in new double[] { 1, 1.7, 2.5, 3.3, 4.4, 5.6 })
        {
            foreach (double cx in new double[] { 0x1F * 192, 0x22 * 192, 0x30 * 192 + 96 })
            {
                MapCanvas fast = new MapCanvas(240, 160), slow = new MapCanvas(240, 160);
                MapLook lk = new MapLook(cx, westY + 30, z, 240, 160);
                p.Paint(fast, lk);
                LandPainter.Shortcuts = false;
                try { p.Paint(slow, lk); }
                finally { LandPainter.Shortcuts = true; }
                int worst = 0;
                for (int i = 0; i < fast.Px.Length; i++)
                    for (int shift = 0; shift <= 16; shift += 8)
                        worst = Math.Max(worst, Math.Abs(((fast.Px[i] >> shift) & 255) - ((slow.Px[i] >> shift) & 255)));
                if (worst > 2) { asLong = false; longOff += z + " m at " + cx + ": " + worst + "; "; }
            }
        }
        Check("the short ways (a cell all land or all water skipped, the light worked out once a cell) come to what the long way does, within a hair", asLong, longOff);
        // a stretch of the road with both its ends out of sight
        MapCanvas mid = new MapCanvas(200, 200);
        p.Paint(mid, new MapLook(westX, westY, 0.5, 200, 200));
        Check("a stretch of a road with neither end in sight is drawn all the same", Close(Rgb(mid, 100, 100), Mixed(Mixed(LitGrassClose, LandPainter.RoadColor, LandPainter.RoadSoftAlpha),
            LandPainter.RoadColor, LandPainter.RoadAlpha), 3), Hex(Rgb(mid, 100, 100)));
        Check("the road is one line through its corners, rounded by three cuts (8 corners: 50 points)", p.RoadChains == 1 && p.RoadChain(0).Length == 100 && LandPainter.RoadCuts == 3,
            p.RoadChains + " " + (p.RoadChains > 0 ? p.RoadChain(0).Length : 0));

        // the roads' lines: rounded, joined, outlined
        float[] ell = LandPainter.Round(new float[] { 0, 0, 24, 0, 24, 24 }, 1);
        Check("a bend rounded once: its ends kept, its corner cut off a quarter of the way along each piece", ell.Length == 8 && ell[0] == 0 && ell[1] == 0 && ell[2] == 18 && ell[3] == 0
            && ell[4] == 24 && ell[5] == 6 && ell[6] == 24 && ell[7] == 24, string.Join(",", Array.ConvertAll(ell, delegate(float v) { return v.ToString(); })));
        Check("...a line of two points is left as it is", LandPainter.Round(new float[] { 0, 0, 24, 0 }, 3).Length == 4);
        float[] ring = LandPainter.Round(new float[] { 0, 0, 24, 0, 24, 24, 0, 24, 0, 0 }, 1);
        bool cornerLeft = false;
        for (int i = 0; i + 1 < ring.Length; i += 2) if ((ring[i] == 0 || ring[i] == 24) && (ring[i + 1] == 0 || ring[i + 1] == 24)) cornerLeft = true;
        Check("a loop rounded all the way round: no corner of it is left, and it still closes", ring.Length > 10 && !cornerLeft && ring[0] == ring[ring.Length - 2] && ring[1] == ring[ring.Length - 1]);
        // a figure of eight: two loops through one corner, C at (1, 1)
        float[] eight = { 48, 24, 48, 48,  48, 48, 24, 48,  24, 48, 24, 24,  24, 24, 48, 24,
                          24, 24, 0, 24,  0, 24, 0, 0,  0, 0, 24, 0,  24, 0, 24, 24 };
        float[][] loops = LandPainter.Chains(eight, 10, 0);
        bool atC = loops.Length == 2;
        foreach (float[] l in loops) if (l.Length != 10 || l[0] != 24 || l[1] != 24 || l[8] != 24 || l[9] != 24) atC = false;
        Check("two loops through one fork: two lines, each from the fork round to it", atC, loops.Length.ToString());
        float[] tee = { 0, 0, 24, 0,  24, 0, 48, 0,  24, 0, 24, 24 };
        float[][] arms = LandPainter.Chains(tee, 10, 3);
        bool fromFork = arms.Length == 3;
        foreach (float[] l in arms) if (l.Length != 4 || !((l[0] == 24 && l[1] == 0) || (l[2] == 24 && l[3] == 0))) fromFork = false;
        Check("a fork of three roads: three lines, each to the fork", fromFork, arms.Length.ToString());
        float[] lft = new float[8], rgt = new float[8], outl = new float[16];
        LandPainter.Outline(new float[] { 0, 0, 10, 0, 10, 10 }, 3, 2f, lft, rgt, outl);
        Check("a road's outline: two pixels each side, and at a right-angle bend its corners as far out as keep them two from both pieces", lft[0] == 0 && lft[1] == 2 && rgt[0] == 0 && rgt[1] == -2
            && Math.Abs(lft[2] - 8) < 1e-4 && Math.Abs(lft[3] - 2) < 1e-4 && Math.Abs(rgt[2] - 12) < 1e-4 && Math.Abs(rgt[3] + 2) < 1e-4 && Math.Abs(lft[4] - 8) < 1e-4 && lft[5] == 10
            && outl[0] == lft[0] && outl[8] == rgt[2] && outl[9] == rgt[3] && outl[10] == rgt[0], lft[2] + "," + lft[3] + " " + rgt[2] + "," + rgt[3]);
        float[] l4 = new float[8], r4 = new float[8], o4 = new float[16];
        LandPainter.Outline(new float[] { 0, 0, 10, 0, 10, 1, 0, 1 }, 4, 3f, l4, r4, o4);
        Check("...at a turn too tight for its width, the inner side holds where it was instead of folding back", Math.Abs(l4[2] - 7) < 1e-4 && Math.Abs(l4[3] - 3) < 1e-4 && l4[4] == l4[2] && l4[5] == l4[3],
            l4[4] + "," + l4[5]);

        Check("a building's rim: three quarters of a meter, at least a pixel, at most three", LandPainter.BuildingRimAt(0.5) == 1.5f && LandPainter.BuildingRimAt(0.75) == 1f
            && LandPainter.BuildingRimAt(3) == 1f && LandPainter.BuildingRimAt(0.25) == 3f && LandPainter.BuildingRimAt(0.1) == 3f && LandPainter.BuildingRimAt(0.3) == 2.5f);
        float[] ins = new float[64], insWork = new float[64];
        int insN = LandPainter.Inset(new float[] { 0, 0, 10, 0, 10, 10, 0, 10 }, 4, 1f, ins, insWork);
        bool insBox = insN == 4;
        for (int i = 0; insBox && i < 8; i++) if (ins[i] != 1 && ins[i] != 9) insBox = false;
        int insCw = LandPainter.Inset(new float[] { 0, 0, 0, 10, 10, 10, 10, 0 }, 4, 1f, ins, insWork);
        bool insBoxCw = insCw == 4;
        for (int i = 0; insBoxCw && i < 8; i++) if (ins[i] != 1 && ins[i] != 9) insBoxCw = false;
        Check("a building's outline moved in a pixel all round, whichever way round its corners run", insBox && insBoxCw, insN + " " + insCw);
        int insTri = LandPainter.Inset(new float[] { 0, 0, 10, 0, 0, 10 }, 3, 1f, ins, insWork);
        double hyp = 10 - Math.Sqrt(2);
        bool tri3 = insTri == 3;
        for (int i = 0; tri3 && i < 3; i++)
        {
            float x = ins[i * 2], y = ins[i * 2 + 1];
            if (!(Math.Abs(x - 1) < 1e-4 && Math.Abs(y - 1) < 1e-4) && !(Math.Abs(x - hyp + 1) < 1e-4 && Math.Abs(y - 1) < 1e-4) && !(Math.Abs(x - 1) < 1e-4 && Math.Abs(y - hyp + 1) < 1e-4)) tri3 = false;
        }
        Check("...a triangle's: its slanted side moved in as far as the others", tri3, insTri + " " + ins[0] + "," + ins[1] + " " + ins[2] + "," + ins[3] + " " + ins[4] + "," + ins[5]);
        Check("...one thinner than twice that: nothing is left of it, nor of a line or of two corners", LandPainter.Inset(new float[] { 0, 0, 1, 0, 1, 10, 0, 10 }, 4, 1f, ins, insWork) < 3
            && LandPainter.Inset(new float[] { 0, 0, 5, 5, 10, 10 }, 3, 1f, ins, insWork) < 3 && LandPainter.Inset(new float[] { 0, 0, 5, 5 }, 2, 1f, ins, insWork) < 3);

        // Eastwick's two buildings, half a meter a pixel: drawn as their models' outlines (1.18), a dark rim inside, a pale middle
        double houseX = 0x40 * 192 + 50, houseY = 0x30 * 192 + 60;
        p.Paint(c, new MapLook(houseX, houseY, 0.5, 200, 200));
        int halfRim = Mixed(LandPainter.BuildingEdge, LandPainter.BuildingFill, 128);
        Check("a building: its model's outline, a pale middle with a dark rim just inside it (three quarters of a meter: a pixel and a half here), on the grass",
            Rgb(c, 100, 100) == LandPainter.BuildingFill && Rgb(c, 90, 100) == LandPainter.BuildingFill && Rgb(c, 89, 100) == halfRim && Rgb(c, 88, 100) == LandPainter.BuildingEdge
            && Rgb(c, 87, 100) == Grass && Rgb(c, 111, 104) == LandPainter.BuildingEdge && Rgb(c, 110, 104) == halfRim && Rgb(c, 112, 104) == Grass
            && Rgb(c, 100, 107) == LandPainter.BuildingEdge && Rgb(c, 100, 106) == halfRim && Rgb(c, 100, 105) == LandPainter.BuildingFill && Rgb(c, 100, 108) == Grass,
            Hex(Rgb(c, 100, 100)) + " " + Hex(Rgb(c, 89, 100)) + " " + Hex(Rgb(c, 88, 100)) + " " + Hex(Rgb(c, 111, 104)) + " " + Hex(Rgb(c, 100, 107)) + " " + Hex(halfRim));
        Check("...an L's hull, not a square: the ground where the L's missing quarter is cut off, the house where a square of 9 m wouldn't reach",
            Rgb(c, 108, 92) == Grass && Rgb(c, 90, 99) == LandPainter.BuildingFill && Rgb(c, 100, 92) != Grass, Hex(Rgb(c, 108, 92)) + " " + Hex(Rgb(c, 90, 99)));
        Check("...and the corner of the model no face has is nowhere in it", Rgb(c, 120, 80) == Grass && Rgb(c, 150, 60) == Grass, Hex(Rgb(c, 120, 80)));
        p.Paint(c, new MapLook(houseX + 70, houseY + 40, 0.5, 200, 200));
        Check("...the other one, a wall 20 m long and 1 thick turned a quarter: a dark line two pixels wide, its length north and south, too thin for a pale middle",
            Rgb(c, 99, 100) == LandPainter.BuildingEdge && Rgb(c, 100, 100) == LandPainter.BuildingEdge && Rgb(c, 98, 100) == Grass && Rgb(c, 101, 100) == Grass
            && Rgb(c, 100, 80) == LandPainter.BuildingEdge && Rgb(c, 100, 79) == Grass && Rgb(c, 100, 119) == LandPainter.BuildingEdge && Rgb(c, 100, 120) == Grass,
            Hex(Rgb(c, 99, 100)) + " " + Hex(Rgb(c, 98, 100)) + " " + Hex(Rgb(c, 100, 80)) + " " + Hex(Rgb(c, 100, 79)));
        p.Paint(c, new MapLook(houseX, houseY, 4, 200, 200));
        Check("from further off a building is a dark speck of its shape, no pale middle", Rgb(c, 100, 100) == Mixed(Grass, LandPainter.BuildingEdge, LandPainter.BuildingSpeck)
            && Rgb(c, 102, 100) == Grass && Rgb(c, 104, 100) == Grass, Hex(Rgb(c, 100, 100)));
        p.Paint(c, new MapLook(houseX + 68, houseY + 40, 4, 200, 200));
        Check("...and the wall, a quarter of a pixel thick from there, a whole pixel's line all the same", Rgb(c, 100, 100) == Mixed(Grass, LandPainter.BuildingEdge, LandPainter.BuildingSpeck)
            && Rgb(c, 99, 100) == Grass && Rgb(c, 101, 100) == Grass, Hex(Rgb(c, 100, 100)) + " " + Hex(Rgb(c, 99, 100)) + " " + Hex(Rgb(c, 101, 100)));
        p.Paint(c, new MapLook(houseX, houseY, 9, 200, 200));
        Check("...and from further still it is left off", Rgb(c, 100, 100) == Grass);

        // from far: the smaller pictures
        p.Paint(c, new MapLook(westX, westY, 48, 200, 200));
        Check("48 m a pixel: the slope's grass, the snow north of it, the sand east, the sea around", Close(Rgb(c, 98, 100), LitGrass, 2) && Close(Rgb(c, 100, 96), 0xF3F7F9, 6)
            && Close(Rgb(c, 104, 100), 0xD0BB71, 6) && Rgb(c, 60, 100) == Sea && Rgb(c, 100, 150) == Sea, Hex(Rgb(c, 98, 100)) + " " + Hex(Rgb(c, 100, 96)) + " " + Hex(Rgb(c, 104, 100))
            + " " + Hex(Rgb(c, 60, 100)) + " " + Hex(Rgb(c, 100, 150)));
        Check("...and the road still shows, thin and faint", Rgb(c, 100, 100) != Rgb(c, 98, 100) && Close(Rgb(c, 100, 100), 0xABAD71, 40), Hex(Rgb(c, 100, 100)));
        p.Paint(c, new MapLook(westX, westY, 100, 200, 200));
        int land = Rgb(c, 100, 100), bay = Rgb(c, 131, 100), eastwick = Rgb(c, 161, 100);
        Check("100 m a pixel: Westham's land green, the bay blue, Eastwick's land green, sea between", ((land >> 8) & 255) > (land & 255) && (bay & 255) > ((bay >> 16) & 255) + 30
            && ((eastwick >> 8) & 255) > (eastwick & 255) && Rgb(c, 115, 100) == Sea && Rgb(c, 100, 60) == Sea, Hex(land) + " " + Hex(bay) + " " + Hex(eastwick)
            + " " + Hex(Rgb(c, 115, 100)) + " " + Hex(Rgb(c, 100, 60)));
        Check("every pixel is solid, from far too", AllSolid(c.Px));

        section = "map: a dungeon's picture";
        DungeonMap tn = src.Dungeon(0x0007);
        MapLook look = new MapLook(75, -55, 0.5, 300, 240);        // pixel (x, y) is (x - 150) / 2 m east and (120 - y) / 2 m north of (75, -55)
        DungeonPainter.Paint(c = new MapCanvas(300, 240), look, tn, -1);
        Check("all levels: a floor is washed in, what is no room is bare vellum", Rgb(c, 144, 114) == Wash && Rgb(c, 20, 120) == Vellum && Rgb(c, 150, 10) == Vellum, Hex(Rgb(c, 144, 114)));
        Check("...a wall is a line of ink along a room's side", Close(Rgb(c, 70, 110), DungeonPainter.Ink, 60) && Rgb(c, 74, 110) == Wash && Rgb(c, 66, 110) == Vellum, Hex(Rgb(c, 70, 110)));
        Check("...and the rooms a level down are washed in the same", Rgb(c, 100, 230) == Wash, Hex(Rgb(c, 100, 230)));
        DungeonPainter.Paint(c, look, tn, 1);
        Check("the upper level alone: its floors as before, the rooms below it faint and without walls", Rgb(c, 144, 114) == Wash && Rgb(c, 100, 230) == DungeonPainter.Faint
            && Rgb(c, 90, 230) == DungeonPainter.Faint && Close(Rgb(c, 70, 110), DungeonPainter.Ink, 60), Hex(Rgb(c, 100, 230)) + " " + Hex(Rgb(c, 90, 230)));
        DungeonPainter.Paint(c, look, tn, 0);
        Check("the lower level alone: its floors washed in with their walls, the rooms above faint", Rgb(c, 100, 230) == Wash && Close(Rgb(c, 90, 230), DungeonPainter.Ink, 60)
            && Rgb(c, 144, 114) == DungeonPainter.Faint && Rgb(c, 70, 110) == DungeonPainter.Faint && Rgb(c, 20, 120) == Vellum, Hex(Rgb(c, 90, 230)) + " " + Hex(Rgb(c, 70, 110)));
        Check("every pixel is solid", AllSolid(c.Px));
        DungeonMap mine = src.Dungeon(0x0102);
        DungeonPainter.Paint(c, new MapLook(50, 15, 0.5, 300, 240), mine, -1);
        Check("a room without a shape: a square a shade apart, with a thin rim and no walls", Rgb(c, 160, 110) == DungeonPainter.Square && Rgb(c, 150, 130) == Wash
            && Rgb(c, 160, 110) != Wash && Rgb(c, 150, 110) != DungeonPainter.Square && Rgb(c, 150, 110) != Vellum, Hex(Rgb(c, 160, 110)) + " " + Hex(Rgb(c, 150, 110)));
        DungeonPainter.Paint(c, look, null, -1);
        Check("no map: bare vellum", Others(c, Vellum) == 0);
        DungeonPainter.Paint(c, look, src.Dungeon(0x0103), 0);
        Check("no rooms: bare vellum", Others(c, Vellum) == 0);
        DungeonPainter.Paint(c, new MapLook(5000, 5000, 0.5, 300, 240), tn, -1);
        Check("looking past the rooms: bare vellum", Others(c, Vellum) == 0);
        Check("the look of a place: where a spot comes on the picture, and back", look.Px(75) == 150 && look.Py(-55) == 120 && look.Px(76) == 152 && look.Py(-54) == 118
            && look.East(152) == 76 && look.North(118) == -54);
        src.Dispose();
    }

    // ============================================================================================
    /// <summary>What one channel-by-channel blend of the canvas comes to (written out here a second time, to hold the canvas to it).</summary>
    static int Mixed(int under, int over, int alpha)
    {
        if (alpha >= 255) return over & 0xFFFFFF;
        int a = alpha + (alpha >> 7), result = 0;
        for (int shift = 16; shift >= 0; shift -= 8)
        {
            int d = (under >> shift) & 255, s = (over >> shift) & 255;
            result |= (d + ((s - d) * a >> 8)) << shift;
        }
        return result;
    }

    /// <summary>Two colors run into each other: so much of the second (0-1), each channel rounded.</summary>
    static int Run2(int first, int second, double ofSecond)
    {
        int result = 0;
        for (int shift = 16; shift >= 0; shift -= 8)
        {
            int a = (first >> shift) & 255, b = (second >> shift) & 255;
            result |= (int)(a * (1 - ofSecond) + b * ofSecond + 0.5) << shift;
        }
        return result;
    }

    static void MapLettersExactTests()
    {
        section = "map: its letters, pixel by pixel";
        // The letters' file read here a second time, straight from its bytes, and a text drawn from that by
        // hand: the plugin's own drawing has to come to the same picture, pixel for pixel.
        byte[] raw;
        using (FileStream f = File.OpenRead(mapFontPath))
        using (System.IO.Compression.GZipStream z = new System.IO.Compression.GZipStream(f, System.IO.Compression.CompressionMode.Decompress))
        {
            MemoryStream all = new MemoryStream();
            byte[] buf = new byte[4096];
            int n;
            while ((n = z.Read(buf, 0, buf.Length)) > 0) all.Write(buf, 0, n);
            raw = all.ToArray();
        }
        MapFont font = MapFont.Parse(raw);
        string[] texts = { "Holtburg", "Wj,gÉ!", "Elders' Gate 12", "i" };
        bool allSame = true, allWide = true;
        string firstOff = "";
        int at = 5;
        for (int face = 0; face < raw[4]; face++)
        {
            int ascent = raw[at + 1], line = raw[at + 3], count = raw[at + 4] | (raw[at + 5] << 8);
            at += 6;
            Dictionary<int, int> where = new Dictionary<int, int>();
            for (int i = 0; i < count; i++)
            {
                where[raw[at] | (raw[at + 1] << 8)] = at;
                at += 7 + raw[at + 5] * raw[at + 6];
            }
            foreach (string text in texts)
            {
                MapCanvas want = Blank(140, 30, White), got = Blank(140, 30, White);
                int pen = 12, wide = 0;
                foreach (char ch in text)
                {
                    int g = where[ch];
                    int advance = raw[g + 2], left = (sbyte)raw[g + 3], top = (sbyte)raw[g + 4], gw = raw[g + 5], gh = raw[g + 6];
                    for (int row = 0; row < gh; row++)
                        for (int col = 0; col < gw; col++)
                        {
                            int ink = raw[g + 7 + row * gw + col], x = pen + left + col, y = 6 + ascent - top + row;
                            if (ink == 0 || x < 0 || y < 0 || x >= want.W || y >= want.H) continue;
                            want.Px[y * want.W + x] = unchecked((int)0xFF000000) | Mixed(want.Px[y * want.W + x] & 0xFFFFFF, 0x204060, ink * 255 / 255);
                        }
                    pen += advance;
                    wide += advance;
                }
                font.Draw(got, face, 12, 6, text, 0x204060, 255, 0, 0);
                if (!SamePixels(want.Px, got.Px) && firstOff.Length == 0) firstOff = "size " + face + " \"" + text + "\"";
                if (!SamePixels(want.Px, got.Px)) allSame = false;
                if (font.Measure(face, text) != wide || font.LineHeight(face) != line || font.Ascent(face) != ascent) allWide = false;
            }
        }
        Check("every text comes out as the file's own pictures of its letters, each where its place in the file says, each pixel as strong as its ink", allSame, firstOff);
        Check("...and as wide as its letters' steps add up to (not their pictures' widths); a line as high as the file says", allWide);
        MapCanvas half = Blank(60, 30, White), halfWant = Blank(60, 30, White);
        font.Draw(half, 0, 5, 5, "W", 0x000000, 128, 0, 0);
        font.Draw(halfWant, 0, 5, 5, "W", 0x000000, 255, 0, 0);
        bool weaker = true;
        int inked = 0;
        for (int i = 0; i < half.Px.Length; i++)
        {
            int full = halfWant.Px[i] & 255, part = half.Px[i] & 255;
            if (full == 255) { if (part != 255) weaker = false; continue; }
            inked++;
            // (some ink, but less than at full strength; a speck too faint to halve may come to nothing)
            if (part <= full || (part >= 255 && full < 250)) weaker = false;
        }
        Check("a text at half strength: ink where the full one has it, and less of it", weaker && inked > 20, inked.ToString());
    }

    static void MapPainterExactTests()
    {
        section = "map: the land's picture, on a land made by hand";
        // Level ground (so every color is the ground's own, unlit), laid out corner by corner:
        //   rows 30-60: grass west of corner 80, sand from there on east; from corner 100 on, grass and sand by
        //     turns, column by column; from corner 140 on, two columns of each by turns
        //   rows 70-100: grass, with roads: three corners in a row (east to west), three up a slant to the
        //     north-east, three up a slant to the north-west, three round a corner, and a block four wide
        //   rows 110-120: water west of corner 60 and grass east of it, on a slope
        int S = LandData.Side, Sand = LandPainter.ColorOf(10);
        LandData land = new LandData();
        for (int gy = 25; gy <= 125; gy++)
            for (int gx = 25; gx <= 180; gx++)
            {
                int kind = 1;
                if (gy <= 62)
                {
                    if (gx >= 140) kind = (gx & 2) == 0 ? 1 : 10;
                    else if (gx >= 100) kind = (gx & 1) == 0 ? 1 : 10;
                    else if (gx >= 80) kind = 10;
                }
                else if (gy >= 108) kind = gx < 60 ? 16 : 1;
                land.Kind[gy * S + gx] = (byte)kind;
                land.Height[gy * S + gx] = (byte)(gy >= 108 ? 20 + (gx - 25) : 50);
            }
        int[][] roads = { new int[] { 40, 75 }, new int[] { 41, 75 }, new int[] { 42, 75 },
                          new int[] { 50, 75 }, new int[] { 51, 76 }, new int[] { 52, 77 },
                          new int[] { 62, 75 }, new int[] { 61, 76 }, new int[] { 60, 77 },
                          new int[] { 70, 75 }, new int[] { 71, 75 }, new int[] { 71, 76 } };
        foreach (int[] r in roads) land.Kind[r[1] * S + r[0]] |= LandData.RoadBit;
        for (int gy = 80; gy <= 90; gy++)
            for (int gx = 90; gx <= 93; gx++) land.Kind[gy * S + gx] |= LandData.RoadBit;
        land.BuildingX = new float[] { 60 * 24f, 65 * 24f };
        land.BuildingY = new float[] { 45 * 24f, 50 * 24f };
        land.BuildingTurn = new float[] { (float)(Math.PI / 4), 0 };
        LandPainter p = new LandPainter(land);

        Check("which picture a zoom is painted from: the land itself closer than 36 m a pixel, the half as fine closer than 72, then the quarter", LandPainter.Grain(0.25) == 0
            && LandPainter.Grain(35.9) == 0 && LandPainter.Grain(36) == 1 && LandPainter.Grain(71.9) == 1 && LandPainter.Grain(72) == 2 && LandPainter.Grain(160) == 2);
        Check("the roads' stretches: two east to west, two up each slant, two round the corner and none across it, and the block's 73", p.RoadStretches == 8 + 73, p.RoadStretches.ToString());
        Near("water is not lit, though it lies on a slope", p.LightAt(40, 115), 1.0, 1e-9);
        Check("...the grass next to it on the same slope is", Math.Abs(p.LightAt(100, 115) - 1.0) > 0.005, p.LightAt(100, 115).ToString());

        // six meters a pixel: four pixels to a cell, their middles 1/8, 3/8, 5/8 and 7/8 of the way across it
        MapCanvas c = new MapCanvas(40, 8);
        p.Paint(c, new MapLook(79 * 24, 45 * 24 + 12, 6, 40, 8));
        Check("grass runs into sand from west to east over the one cell between them: an eighth, three, five, seven eighths sand", Rgb(c, 19, 3) == Grass && Close(Rgb(c, 20, 3), Run2(Grass, Sand, 0.125), 1)
            && Close(Rgb(c, 21, 3), Run2(Grass, Sand, 0.375), 1) && Close(Rgb(c, 22, 3), Run2(Grass, Sand, 0.625), 1) && Close(Rgb(c, 23, 3), Run2(Grass, Sand, 0.875), 1)
            && Rgb(c, 24, 3) == Sand && Rgb(c, 20, 0) == Rgb(c, 20, 7), Hex(Rgb(c, 20, 3)) + " " + Hex(Rgb(c, 21, 3)) + " " + Hex(Rgb(c, 22, 3)) + " " + Hex(Rgb(c, 23, 3)));
        c = new MapCanvas(8, 40);
        MapLook upright = new MapLook(50 * 24 + 12, 62 * 24, 6, 8, 40);          // (rows up to 62 are grass here, row 63 too: turn it on its side instead)
        // ...and from south to north: the same land seen with north and east changed over would be another
        // land, so a second hand-made strip: sand north of row 100 in columns 150-160
        for (int gy = 100; gy <= 105; gy++)
            for (int gx = 150; gx <= 160; gx++) land.Kind[gy * S + gx] = 10;
        p = new LandPainter(land);
        p.Paint(c, new MapLook(155 * 24 + 12, 99 * 24, 6, 8, 40));
        Check("...and from south to north the same (north is up: the sand is in the upper rows)", Rgb(c, 3, 20) == Grass && Close(Rgb(c, 3, 19), Run2(Grass, Sand, 0.125), 1)
            && Close(Rgb(c, 3, 18), Run2(Grass, Sand, 0.375), 1) && Close(Rgb(c, 3, 17), Run2(Grass, Sand, 0.625), 1) && Close(Rgb(c, 3, 16), Run2(Grass, Sand, 0.875), 1)
            && Rgb(c, 3, 15) == Sand, Hex(Rgb(c, 3, 19)) + " " + Hex(Rgb(c, 3, 18)) + " " + Hex(Rgb(c, 3, 17)) + " " + Hex(Rgb(c, 3, 16)));

        // From further off the smaller pictures are used: a pixel of the half-size one is the average of its
        // four corners and stands over their middle. 48 m a pixel, each pixel's middle on such a middle:
        c = new MapCanvas(8, 4);
        p.Paint(c, new MapLook(1908, 1044, 48, 8, 4));
        bool edge = true;
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 8; x++) if (Rgb(c, x, y) != (x < 4 ? Grass : Sand)) edge = false;
        Check("48 m a pixel, pixel on pixel of the half-size picture: grass to the west of the edge, sand to the east of it, nothing between", edge, Hex(Rgb(c, 3, 1)) + " " + Hex(Rgb(c, 4, 1)));
        int mix = Run2(Grass, Sand, 0.5);
        // where grass and sand take turns column by column: each pixel of the half-size picture is half of each
        p.Paint(c, new MapLook(110 * 24 + 12, 1044, 48, 8, 4));
        bool evenMix = true;
        for (int x = 0; x < 8; x++) if (!Close(Rgb(c, x, 1), mix, 1)) evenMix = false;
        // ...the same spot seen from 30 m a pixel is painted from the land itself: a pixel whose middle is on a corner has that corner's color
        MapCanvas near = new MapCanvas(8, 4);
        p.Paint(near, new MapLook(111 * 24 + 15, 1044, 30, 8, 4));
        Check("grass and sand by turns: from 48 m a pixel each pixel is the two mixed; from 30 the corner under a pixel shows, sand here", evenMix && Rgb(near, 3, 1) == Sand,
            Hex(Rgb(c, 3, 1)) + " " + Hex(Rgb(near, 3, 1)));
        // where two columns of each take turns: the half-size picture has them apart, the quarter-size one mixed
        p.Paint(c, new MapLook(150 * 24 + 12 + 24, 1044, 48, 8, 4));
        MapCanvas far = new MapCanvas(8, 4);
        p.Paint(far, new MapLook(150 * 24 + 12 + 24, 1044, 96, 8, 4));
        Check("two columns of each by turns: apart from 48 m a pixel, mixed from 96", (Rgb(c, 3, 1) == Grass || Rgb(c, 3, 1) == Sand) && Rgb(c, 3, 1) != Rgb(c, 4, 1)
            && (Rgb(c, 4, 1) == Grass || Rgb(c, 4, 1) == Sand) && Close(Rgb(far, 3, 1), mix, 2) && Close(Rgb(far, 4, 1), mix, 2), Hex(Rgb(c, 3, 1)) + " " + Hex(Rgb(c, 4, 1)) + " " + Hex(Rgb(far, 3, 1)));

        // roads: one that runs up a slant, and how strong a road is painted from near and from far
        c = new MapCanvas(60, 60);
        p.Paint(c, new MapLook(51 * 24, 76 * 24, 1, 60, 60));
        Check("a road up a slant to the north-east: on the line from corner to corner, not beside it", Rgb(c, 30, 29) != Grass && Rgb(c, 40, 19) != Grass && Rgb(c, 20, 39) != Grass
            && Rgb(c, 40, 39) == Grass && Rgb(c, 20, 19) == Grass, Hex(Rgb(c, 30, 29)) + " " + Hex(Rgb(c, 40, 39)));
        p.Paint(c, new MapLook(61 * 24, 76 * 24, 1, 60, 60));
        Check("...and one to the north-west", Rgb(c, 30, 29) != Grass && Rgb(c, 20, 19) != Grass && Rgb(c, 40, 39) != Grass && Rgb(c, 20, 39) == Grass && Rgb(c, 40, 19) == Grass,
            Hex(Rgb(c, 30, 29)) + " " + Hex(Rgb(c, 20, 39)));
        p.Paint(c, new MapLook(70 * 24 + 12, 75 * 24 + 12, 1, 60, 60));
        Check("...a road round a corner runs along the two sides, not across", Rgb(c, 30, 41) != Grass && Rgb(c, 41, 30) != Grass && Rgb(c, 30, 29) == Grass,
            Hex(Rgb(c, 30, 41)) + " " + Hex(Rgb(c, 41, 30)) + " " + Hex(Rgb(c, 30, 29)));
        c = new MapCanvas(20, 20);
        p.Paint(c, new MapLook(91 * 24 + 3, 85 * 24 + 9, 6, 20, 20));
        Check("from near a road is painted strong", Rgb(c, 9, 9) == Mixed(Grass, LandPainter.RoadColor, 215), Hex(Rgb(c, 9, 9)) + " " + Hex(Mixed(Grass, LandPainter.RoadColor, 215)));
        p.Paint(c, new MapLook(91 * 24 + 12, 85 * 24 + 12, 24, 20, 20));
        Check("...from further than 20 m a pixel, fainter (here, where roads lie side by side, a pixel is all road)", Rgb(c, 9, 9) == Mixed(Grass, LandPainter.RoadColor, 150)
            && Rgb(c, 2, 9) == Grass, Hex(Rgb(c, 9, 9)) + " " + Hex(Mixed(Grass, LandPainter.RoadColor, 150)));

        // buildings: one turned by half a quarter, and one seen from 4 m a pixel
        c = new MapCanvas(60, 60);
        p.Paint(c, new MapLook(60 * 24, 45 * 24, 0.5, 60, 60));
        Check("a building turned by half a quarter stands on its corner: pale in its middle, its tips where a square's sides would end, the ground where a square's corners would be",
            Rgb(c, 30, 30) == LandPainter.BuildingFill && Rgb(c, 41, 30) != Grass && Rgb(c, 30, 41) != Grass && Rgb(c, 38, 38) == Grass && Rgb(c, 21, 21) == Grass && Rgb(c, 38, 21) == Grass,
            Hex(Rgb(c, 30, 30)) + " " + Hex(Rgb(c, 41, 30)) + " " + Hex(Rgb(c, 38, 38)));
        c = new MapCanvas(20, 20);
        p.Paint(c, new MapLook(65 * 24 + 2, 50 * 24 - 2, 4, 20, 20));
        Check("a building from 4 m a pixel: a dark dot and no pale middle, the pixel under it all dot", Rgb(c, 9, 9) == Mixed(Grass, LandPainter.BuildingEdge, 200) && Rgb(c, 12, 9) == Grass,
            Hex(Rgb(c, 9, 9)) + " " + Hex(Mixed(Grass, LandPainter.BuildingEdge, 200)));

        {
            // a house turned a quarter to the left, and a wall whose end reaches into the picture from further than a square would
            LandData hl = new LandData();
            hl.BuildingX = new float[] { 1000, 2000 };
            hl.BuildingY = new float[] { 1000, 1000 };
            hl.BuildingTurn = new float[] { (float)(Math.PI / 2), (float)(Math.PI / 2) };
            hl.BuildingModel = new uint[] { 1, 2 };
            hl.BuildingShape = new ModelShape[] { new ModelShape(MapFixture.HouseOutline), new ModelShape(new float[] { -10, -0.5f, 10, -0.5f, 10, 0.5f, -10, 0.5f }) };
            LandPainter hp = new LandPainter(hl);
            MapCanvas hc = new MapCanvas(60, 60);
            hp.Paint(hc, new MapLook(1000, 1000, 0.5, 60, 60));
            int nw = Rgb(hc, 24, 21), ne = Rgb(hc, 34, 24);
            Check("a house turned a quarter to the left: its missing quarter now to the north-west, the house to the north-east", nw != LandPainter.BuildingFill
                && nw != LandPainter.BuildingEdge && ne == LandPainter.BuildingFill, Hex(nw) + " " + Hex(ne));
            hp.Paint(hc, new MapLook(2000 - 0.75, 1000, 1.5, 60, 60));
            Check("...the wall from 1.5 m a pixel: under five pixels across for its area (if not for its length), a speck's line", Rgb(hc, 30, 30) == Mixed(Rgb(hc, 5, 5), LandPainter.BuildingEdge, LandPainter.BuildingSpeck)
                && Rgb(hc, 29, 30) == Rgb(hc, 5, 5) && Rgb(hc, 31, 30) == Rgb(hc, 5, 5), Hex(Rgb(hc, 30, 30)) + " " + Hex(Rgb(hc, 5, 5)));
            hp.Paint(hc, new MapLook(2000, 1023, 0.5, 60, 60));
            Check("...a wall whose middle is off the picture by more than a square's reach: its end drawn all the same", Rgb(hc, 30, 58) == LandPainter.BuildingEdge, Hex(Rgb(hc, 30, 58)));
        }

        section = "map: a dungeon's picture, more of it";
        // two rooms without shapes (plain squares), one six meters above the other and off to the east
        List<CellInfo> rooms = new List<CellInfo>();
        rooms.Add(CellInfo.Parse(MapFixture.Room(0x00110100u, false, 0x123, 0, 10, 10, 0, 0)));
        rooms.Add(CellInfo.Parse(MapFixture.Room(0x00110101u, false, 0x123, 0, 40, 10, 6, 0)));
        DungeonMap squares = DungeonMap.Build(0x0011, rooms, null, true);
        MapCanvas d = new MapCanvas(120, 60);
        MapLook look = new MapLook(25, 10, 0.5, 120, 60);
        DungeonPainter.Paint(d, look, squares, 0);
        Check("squares on two levels, the lower one looked at: its square a shade apart with a rim, the upper level's faint and rimless", squares.Levels.Length == 2
            && Rgb(d, 30, 30) == DungeonPainter.Square && Rgb(d, 90, 30) == DungeonPainter.Faint && Rgb(d, 60, 30) == Vellum
            && Close(Rgb(d, 20, 30), Mixed(DungeonPainter.Square, DungeonPainter.Ink, 55), 2) && Close(Rgb(d, 19, 30), Mixed(Vellum, DungeonPainter.Ink, 55), 2)
            && Rgb(d, 80, 30) == DungeonPainter.Faint && Rgb(d, 79, 30) == Vellum,
            Hex(Rgb(d, 19, 30)) + " " + Hex(Rgb(d, 20, 30)) + " " + Hex(Rgb(d, 79, 30)) + " " + Hex(Rgb(d, 80, 30)));
        DungeonPainter.Paint(d, look, squares, -1);
        Check("...all levels looked at: both squares a shade apart", Rgb(d, 30, 30) == DungeonPainter.Square && Rgb(d, 90, 30) == DungeonPainter.Square);

        // one level only: looking at that level and looking at all of them must give the very same picture - nothing
        // of the faint wash for other levels goes under it. The look is half a pixel off, so the edges are blended.
        List<CellInfo> alone = new List<CellInfo>();
        alone.Add(CellInfo.Parse(MapFixture.Room(0x00110100u, false, 0x123, 0, 10, 10, 0, 0)));
        DungeonMap oneLevel = DungeonMap.Build(0x0011, alone, null, true);
        MapCanvas pickOne = new MapCanvas(60, 40), pickAll = new MapCanvas(60, 40);
        MapLook halfOff = new MapLook(10.25, 10.25, 0.5, 60, 40);
        DungeonPainter.Paint(pickOne, halfOff, oneLevel, 0);
        DungeonPainter.Paint(pickAll, halfOff, oneLevel, -1);
        Check("a dungeon of one level: that level alone and all of them give the same picture, blended edges and all", oneLevel.Levels.Length == 1 && FirstApart(pickOne, pickAll) < 0
            && Rgb(pickOne, 30, 20) == DungeonPainter.Square && Rgb(pickOne, 5, 5) == Vellum,
            FirstApart(pickOne, pickAll) < 0 ? "the same" : "apart at " + FirstApart(pickOne, pickAll) % 60 + "," + FirstApart(pickOne, pickAll) / 60);

        // a wall's line: thicker from near (up to three pixels), a pixel and a bit from far
        string problem;
        Dictionary<int, RoomShape> shapes = FixtureShapes(out problem);
        List<CellInfo> one = new List<CellInfo>();
        one.Add(RoomOf(0x00120100u, false, 0, 0, 0, 0, 0));
        DungeonMap box = DungeonMap.Build(0x0012, one, delegate(int env, int shape) { RoomShape s; return shapes.TryGetValue(shape, out s) ? s : null; }, true);
        MapCanvas w = new MapCanvas(80, 80);
        DungeonPainter.Paint(w, new MapLook(-5, 0, 0.1, 80, 80), box, -1);           // the west wall runs down the picture's middle: its line's middle between pixels 39 and 40
        Check("a wall from ten pixels a meter: three pixels of ink across", Rgb(w, 39, 40) == DungeonPainter.Ink && Rgb(w, 40, 40) == DungeonPainter.Ink
            && Close(Rgb(w, 38, 40), Mixed(Vellum, DungeonPainter.Ink, 128), 2) && Close(Rgb(w, 41, 40), Mixed(Wash, DungeonPainter.Ink, 128), 2) && Rgb(w, 37, 40) == Vellum && Rgb(w, 42, 40) == Wash,
            Hex(Rgb(w, 38, 40)) + " " + Hex(Rgb(w, 39, 40)) + " " + Hex(Rgb(w, 40, 40)) + " " + Hex(Rgb(w, 41, 40)));
        DungeonPainter.Paint(w, new MapLook(-5, 0, 1, 80, 80), box, -1);
        Check("...from a meter a pixel: a pixel and a bit", Rgb(w, 39, 40) != Vellum && Rgb(w, 40, 40) != Wash && Rgb(w, 38, 40) == Vellum && Rgb(w, 41, 40) == Wash,
            Hex(Rgb(w, 39, 40)) + " " + Hex(Rgb(w, 40, 40)));
    }

    static bool AllSolid(int[] px)
    {
        foreach (int p in px) if (((p >> 24) & 255) != 255) return false;
        return true;
    }

    // ============================================================================================
    const int MapW = 300, MapH = 240;

    /// <summary>An engine on the made-up world with its quests, the map's letters, and the folder with the made-up files (or none).</summary>
    static Engine MapEngine(out FakeGame g, out FakeDrawer d, string folder)
    {
        return MapEngine(out g, out d, folder, null);
    }

    /// <summary>The same, with rows of the place table added to the made-up world.</summary>
    static Engine MapEngine(out FakeGame g, out FakeDrawer d, string folder, string extra)
    {
        Engine e = RouteEngine(MiniWorld(extra), out g, out d);
        e.SetQuests(MiniQuests());
        e.Settings.Routes = false;
        e.MapFolders = folder == null ? new string[0] : new string[] { folder };
        e.MapBackground = false;
        e.SetMapFont(new Engine.MapFontLoader(TheFont));
        g.Me = West;
        return e;
    }

    static MapMark Mark(Engine e, char icon, string name)
    {
        foreach (MapMark m in e.MapMarks) if (m.Icon == icon && (name == null || m.Name == name)) return m;
        return null;
    }

    static int Marks(Engine e, char icon)
    {
        int n = 0;
        foreach (MapMark m in e.MapMarks) if (m.Icon == icon) n++;
        return n;
    }

    static string MarkList(Engine e)
    {
        StringBuilder b = new StringBuilder();
        foreach (MapMark m in e.MapMarks) b.Append(m.Icon).Append(':').Append(m.Name).Append(' ');
        return b.ToString();
    }

    /// <summary>The next picture, a fifth of a second on. Null when it is the same as the last.</summary>
    static int[] Frame(Engine e, ref int now)
    {
        now += 200;
        e.Tick(now);
        return e.MapFrame(MapW, MapH, now);
    }

    static int Shown(Engine e, int x, int y) { return e.MapPicture[y * e.MapWidth + x] & 0xFFFFFF; }

    static bool At(MapMark m, double px, double py) { return m != null && Math.Abs(m.Px - px) <= 0.6 && Math.Abs(m.Py - py) <= 0.6; }

    static void MapEngineTests()
    {
        MapOpenCloseTests();
        MapFilesCommandTests();
        MapPictureTests();
        MapPlacesTests();
        MapMarkerTests();
        MapQuestTests();
        MapGiverTests();
        MapMouseTests();
        MapDungeonViewTests();
        MapSessionTests();
    }

    // ============================================================================================
    static void MapOpenCloseTests()
    {
        section = "map: opening and closing";
        FakeGame g; FakeDrawer d;
        Engine e = MapEngine(out g, out d, mapWith);
        int changes = 0;
        e.Changed += delegate { changes++; };
        Check("as it comes: closed, everything drawn on it (every filter on)", !e.MapWanted && e.MapAvailable && AllShown(e) && !e.Settings.MapOpen && e.MapStatusLine == "");
        e.SettingsDirty = false;
        e.Command("map");
        Check("/wp map opens it: the window is told, the setting is kept, nothing is said", e.MapWanted && e.Settings.MapOpen && e.SettingsDirty && changes == 1 && g.Chat.Count == 0);
        e.Command("map");
        Check("...and closes it again", !e.MapWanted && !e.Settings.MapOpen && changes == 2 && g.Chat.Count == 0);
        foreach (string word in new string[] { "on", "open", "show" })
        {
            e.Command("map " + word);
            Check("/wp map " + word, e.MapWanted && g.Chat.Count == 0);
            e.Command("MAP " + word.ToUpperInvariant());
            Check("...again: it says so, and nothing else happens", e.MapWanted && g.Chat.Count == 1 && g.Last == "[WP] The map is open already.", g.Last);
            g.Chat.Clear();
            e.Command("map " + (word == "on" ? "off" : word == "open" ? "close" : "hide"));
            Check("...and its opposite", !e.MapWanted && g.Chat.Count == 0);
        }
        e.Command("map off");
        Check("closing what is closed", g.Last == "[WP] The map is closed already." && !e.MapWanted, g.Last);
        g.Chat.Clear();

        // the window's own close button, and its being opened from outside
        e.Command("map on");
        changes = 0;
        e.SettingsDirty = false;
        e.MapShown(false);
        Check("closed by its own button: the engine follows", !e.MapWanted && !e.Settings.MapOpen && e.SettingsDirty && changes == 1);
        e.MapShown(false);
        Check("...told twice: once is enough", changes == 1);
        e.MapShown(true);
        Check("...and opened", e.MapWanted && e.Settings.MapOpen && changes == 2);
        e.MapShown(false);

        // no window to show it in
        e.MapAvailable = false;
        e.MapUnavailableWhy = "it isn't running";
        e.Command("map");
        Check("no Virindi View Service: it stays closed and says why", !e.MapWanted && !e.Settings.MapOpen
            && g.Last == "[WP] The map window needs Virindi View Service (it isn't running). The rest of the plugin works without it.", g.Last);
        e.MapUnavailableWhy = "";
        e.Command("map on");
        Check("...with no reason given", g.Last == "[WP] The map window needs Virindi View Service. The rest of the plugin works without it." && !e.MapWanted, g.Last);
        e.Command("map off");
        Check("...closing still answers", g.Last == "[WP] The map is closed already.");
        e.MapAvailable = true;
        g.Chat.Clear();

        // help, and what it doesn't know
        e.Command("map help");
        Check("/wp map help: four lines", g.Chat.Count == 4 && g.Chat[0].StartsWith("[WP] /wp map: opens or closes the map window.", StringComparison.Ordinal)
            && g.Chat[1].StartsWith("[WP] /wp map me | mark | in | out | up | down:", StringComparison.Ordinal)
            && g.Chat[2].StartsWith("[WP] /wp map quests | npcs | vendors | towns | portals | dungeons | lifestones | landmarks | regions | favorites on|off: what is drawn on it, as the boxes over it have it. "
                + "/wp map places on|off: every kind of place at once.", StringComparison.Ordinal) && g.Chat[2].EndsWith("how far it looks for NPCs and quests.")
            && g.Chat[3].StartsWith("[WP] /wp map dats [folder|auto]:", StringComparison.Ordinal) && g.Chat[3].EndsWith("/wp map check | status") && !e.MapWanted, AllOf(g));
        g.Chat.Clear();
        e.Command("map ?");
        Check("/wp map ?: the same", g.Chat.Count == 4);
        g.Chat.Clear();
        e.Command("map sideways");
        Check("a word it doesn't know: said so, then the help", g.Chat.Count == 5 && g.Chat[0] == "[WP] /wp map sideways? That isn't one of the map's commands." && !e.MapWanted, AllOf(g));
        g.Chat.Clear();
        e.Command("");
        Check("the plugin's help has a line for the map", g.Said("[WP] /wp map: a map of the land and of the dungeon you're in, with your quests, their items and your marks on it. /wp map help"));
        g.Chat.Clear();

        // what is drawn on it: a filter for each kind (1.19)
        string[] words = e.MapFilterWords;
        Check("the filters, in the order of their boxes", string.Join(",", words) == "Quests,NPCs,Vendors,Towns,Portals,Dungeons,Lifestones,Landmarks,Regions,Favorites", string.Join(",", words));
        words[0] = "Changed";
        Check("...a copy: the engine's own can't be changed from outside", e.MapFilterWords[0] == "Quests");
        e.SettingsDirty = false;
        e.Command("map quests off");
        Check("/wp map quests off: that one only", !e.Settings.MapQuests && ShownFilters(e) == "NPCs,Vendors,Towns,Portals,Dungeons,Lifestones,Landmarks,Regions,Favorites" && e.SettingsDirty
            && g.Last == "[WP] The map doesn't show the NPCs that have a quest for you and the places of the quest you follow.", g.Last);
        e.Command("map quests");
        Check("...asked how it stands: said, not changed", !e.Settings.MapQuests && g.Chat.Count == 2 && g.Chat[1] == g.Chat[0]);
        e.Command("map quests ON");
        Check("...on", e.Settings.MapQuests && g.Last == "[WP] The map shows the NPCs that have a quest for you and the places of the quest you follow.", g.Last);
        string[] said = { "NPCs", "vendors", "towns", "portals", "the ways into dungeons", "lifestones", "landmarks", "the regions' names", "your favorites" };
        for (int f = 1; f < words.Length; f++)
        {
            string name = e.MapFilterWords[f];
            e.SettingsDirty = false;
            e.Command("map " + name.ToLowerInvariant() + " off");
            bool off = !e.MapShows(f) && e.SettingsDirty && ShownFilters(e).Split(',').Length == words.Length - 1 && g.Last == "[WP] The map doesn't show " + said[f - 1] + ".";
            e.Command("map " + name.ToUpperInvariant().Substring(0, name.Length - 1) + " on");
            Check("/wp map " + name.ToLowerInvariant() + " off and on (by its word without its s, in any letters): that one only", off && AllShown(e) && g.Last == "[WP] The map shows " + said[f - 1] + ".", g.Last);
        }
        e.Command("map places off");
        Check("/wp map places off: every kind of place, the quests, the regions' names and your favorites still on", ShownFilters(e) == "Quests,Regions,Favorites"
            && g.Last == "[WP] The map doesn't show NPCs, vendors, towns, portals, the ways into dungeons, lifestones or landmarks.", g.Last);
        e.Command("map towns on");
        e.Command("map places");
        Check("...one of them back, asked how they stand: which are shown, which not", g.Last == "[WP] The map shows towns, and not NPCs, vendors, portals, the ways into dungeons, lifestones or landmarks.", g.Last);
        e.Command("map places on");
        Check("...on", AllShown(e) && g.Last == "[WP] The map shows NPCs, vendors, towns, portals, the ways into dungeons, lifestones and landmarks.", g.Last);
        g.Chat.Clear();
        e.Command("map places maybe");
        Check("neither on nor off: the help", AllShown(e) && g.Chat.Count == 4 && g.Chat[0].StartsWith("[WP] /wp map: opens", StringComparison.Ordinal), AllOf(g));
        g.Chat.Clear();
        e.Command("map lifestone maybe");
        Check("...a filter's too", AllShown(e) && g.Chat.Count == 4, AllOf(g));
        g.Chat.Clear();
        e.SettingsDirty = false;
        e.MapShow(MapEngineFilterNone, false);
        Check("a filter there isn't: nothing changes, and it isn't shown", AllShown(e) && !e.SettingsDirty && !e.MapShows(MapEngineFilterNone) && !e.MapShows(-1));
        e.MapShow(Engine.MapFilterRegions, false);
        Check("a box unticked through the engine: that one, kept", !e.Settings.MapRegions && e.SettingsDirty && !e.MapShows(Engine.MapFilterRegions));
        e.MapShow(Engine.MapFilterRegions, true);

        // the settings' file
        string file = Path.Combine(tmpDir, "map-settings.ini");
        e.Settings.MapQuests = false;
        e.Settings.MapVendors = false;
        e.Settings.MapOpen = true;
        e.Settings.Save(file);
        Settings back = new Settings();
        back.Load(file);
        string text = File.ReadAllText(file);
        Check("the map's settings are kept in the character's file, each filter with its own key", !back.MapQuests && !back.MapVendors && back.MapNpcs && back.MapTowns && back.MapPortals
            && back.MapDungeons && back.MapLifestones && back.MapLandmarks && back.MapRegions && back.MapFavorites && back.MapOpen && text.Contains("MapQuests=false")
            && text.Contains("MapVendors=false") && text.Contains("MapNpcs=true") && text.Contains("MapFavorites=true") && text.Contains("MapOpen=true") && !text.Contains("MapPlaces"), text);
        Settings none = new Settings();
        none.MapQuests = none.MapNpcs = none.MapVendors = none.MapTowns = none.MapPortals = none.MapDungeons = none.MapLifestones = none.MapLandmarks = none.MapRegions = none.MapFavorites = false;
        none.Save(file);
        back = new Settings();
        back.Load(file);
        Check("...every filter of them, each read back as it was kept", !back.MapQuests && !back.MapNpcs && !back.MapVendors && !back.MapTowns && !back.MapPortals && !back.MapDungeons
            && !back.MapLifestones && !back.MapLandmarks && !back.MapRegions && !back.MapFavorites, File.ReadAllText(file));
        File.WriteAllText(file, "SizePercent=120\n");
        back = new Settings();
        back.MapNpcs = back.MapRegions = back.MapFavorites = false;
        back.MapOpen = true;
        back.Load(file);
        Check("a file from before the map: everything shown, the window closed", AllOn(back) && !back.MapOpen && back.SizePercent == 120);
        File.WriteAllText(file, "MapPlaces=false\n");
        back = new Settings();
        back.Load(file);
        Check("a file from 1.16 to 1.18 with its one box for places unticked: every kind of place off, the quests, the regions' names and favorites on",
            back.MapQuests && !back.MapNpcs && !back.MapVendors && !back.MapTowns && !back.MapPortals && !back.MapDungeons && !back.MapLifestones && !back.MapLandmarks
            && back.MapRegions && back.MapFavorites);
        File.WriteAllText(file, "MapPlaces=false\nMapTowns=true\n");
        back = new Settings();
        back.Load(file);
        Check("...a key of its own after it wins", back.MapTowns && !back.MapNpcs);
        File.WriteAllText(file, "MapPlaces=true\n");
        back = new Settings();
        back.MapPortals = false;
        back.Load(file);
        Check("...ticked: on", back.MapPortals && AllOn(back));
        Settings fresh = new Settings();
        Check("as the settings come", AllOn(fresh) && !fresh.MapOpen);

        // logging off and in
        e.Settings.MapOpen = false;
        e.Settings.MapQuests = true;
        e.Command("map on");
        changes = 0;
        e.Logoff();
        Check("at logoff the window closes; that it was open stays in the settings", !e.MapWanted && e.Settings.MapOpen && changes >= 1);
        e.RestoreTarget();
        Check("...and it opens again at login", e.MapWanted);
        e.Command("map off");
        e.Logoff();
        e.RestoreTarget();
        Check("closed at logoff: closed at login", !e.MapWanted);
        e.Settings.MapOpen = true;
        e.MapAvailable = false;
        e.RestoreTarget();
        Check("open in the settings, but no window to be had: closed", !e.MapWanted);

        // a character leaves the map pulled aside; at the next login it is on you again
        e.MapAvailable = true;
        e.Command("map on");
        int when = 1000;
        Frame(e, ref when);
        e.MapMouseDown(100, 100);
        e.MapMouseMove(140, 130);
        e.MapMouseUp(140, 130);
        Frame(e, ref when);
        Check("pulled aside before logging off: it doesn't follow you", !e.MapFollows && e.MapLookNow.X != 6240, e.MapLookNow.X.ToString());
        e.Logoff();
        e.RestoreTarget();
        Frame(e, ref when);
        Check("...at login it follows you again, from where you stand", e.MapFollows && e.MapLookNow.X == 6240 && e.MapLookNow.Y == 9312, e.MapLookNow.X + " " + e.MapLookNow.Y);

        Check("nothing was typed for you in all this", g.Typed.Count == 0);
    }

    static string AllOf(FakeGame g) { return string.Join(" | ", g.Chat.ToArray()); }

    // ============================================================================================
    static void MapFilesCommandTests()
    {
        section = "map: a picture that wasn't shown";
        FakeGame g; FakeDrawer d;
        {
            Engine shown = MapEngine(out g, out d, mapWith);
            shown.Command("map");
            int[] first = shown.MapFrame(300, 240, 1000);
            Check("a picture is handed out once: asked again with nothing changed, there is none", first != null && shown.MapFrame(300, 240, 1100) == null);
            shown.MapNotShown();
            int[] again = shown.MapFrame(300, 240, 1200);
            Check("told that it couldn't be shown, the engine hands the same picture out again, once", ReferenceEquals(again, first) && shown.MapFrame(300, 240, 1300) == null);
            Engine never = MapEngine(out g, out d, mapWith);
            never.MapNotShown();
            never.MapFailed("Oops: it broke");
            g.Chat.Clear();
            never.Command("status");
            Check("...before any picture was made there is nothing to hand out again; an error of the window's is the status's last error", never.MapWidth == 0
                && g.Said("[WP] Last drawing error: the map: Oops: it broke"), AllOf(g));
        }
        section = "map: where the game's files are";
        {
            // The plugin's way to find the folders is asked when the files are first looked for, not before, and once.
            Engine lazy = MapEngine(out g, out d, null);
            int asked = 0;
            lazy.MapFindFolders = delegate { asked++; return new string[] { mapWith }; };
            lazy.Command("help");
            lazy.Command("blacksmith");
            lazy.Command("quest find gem");
            lazy.Command("tracker");
            Run(lazy, 1000, 2000);
            g.Chat.Clear();
            lazy.Command("status");
            Check("with the map closed, the folders are never looked for: commands, frames, a marker, the plugin's status", asked == 0 && !lazy.MapFiles.IsOpen && lazy.MapFolders.Length == 0
                && g.Said("[WP] Map: closed, NPCs and quests within 10 km of you, every box ticked. Looking at the land, following you.")
                && g.Said("[WP] Map: the game's files aren't looked for before the map is opened. /wp map status looks now."), AllOf(g));
            lazy.Command("map");
            Check("...nor by opening the window alone, before its first picture", asked == 0 && lazy.MapWanted);
            lazy.MapFrame(300, 240, 3000);
            Check("the first picture looks for them, and finds them where the plugin said", asked == 1 && lazy.MapFiles.IsOpen && lazy.MapFiles.Folder == mapWith && lazy.MapFolders.Length == 1);
            lazy.MapFrame(300, 240, 3200);
            lazy.Command("map status");
            lazy.Command("map dats");
            lazy.Command("map dats auto");
            lazy.Command("status");
            Check("...and that was the one time: more pictures, status, dats, dats auto ask no more", asked == 1 && lazy.MapFiles.Folder == mapWith);

            Engine asks = MapEngine(out g, out d, null);
            asked = 0;
            asks.MapFindFolders = delegate { asked++; return new string[] { mapWith }; };
            asks.Command("map status");
            Check("asking about the map looks for them too (the window still closed)", asked == 1 && asks.MapFiles.IsOpen && !asks.MapWanted);

            Engine broken = MapEngine(out g, out d, mapWithout);
            asked = 0;
            broken.MapFindFolders = delegate { asked++; throw new InvalidOperationException("no registry today"); };
            broken.Command("map");
            int[] px = broken.MapFrame(300, 240, 1000);
            g.Chat.Clear();
            broken.Command("status");
            Check("a way to find them that fails: the folders known before still serve, and the status has the error", asked == 1 && px != null && broken.MapFiles.Folder == mapWithout
                && g.Said("[WP] Last drawing error: looking for the game's files: no registry today"), AllOf(g));
            Engine none = MapEngine(out g, out d, mapWithout);
            none.MapFindFolders = delegate { return null; };
            none.Command("map dats");
            Check("...and one that has nothing to say leaves them as they were", none.MapFiles.Folder == mapWithout);

            // as in the game: the land is read in a thread of its own, and every picture looks whether it has come
            Engine thread = MapEngine(out g, out d, mapWith);
            thread.MapBackground = true;
            thread.Command("map on");
            int beat = 1000;
            Frame(thread, ref beat);
            Check("the land read in a thread: a map is drawn meanwhile, and it says how far the reading has come", thread.MapFiles.IsOpen && thread.MapFiles.Loading
                && thread.MapFiles.Land == null && thread.MapWidth == MapW
                && thread.MapStatusLine.StartsWith("Reading the land from the game's files: ", StringComparison.Ordinal), thread.MapStatusLine);
            bool came = false;
            for (int i = 0; i < 2000 && !came; i++)
            {
                Frame(thread, ref beat);
                came = thread.MapFiles.Land != null;
                if (!came) Thread.Sleep(5);
            }
            Check("...and a later picture takes it up", came && !thread.MapFiles.Loading && thread.MapFiles.Land.Blocks == 12
                && thread.MapStatusLine.IndexOf("Reading the land", StringComparison.Ordinal) < 0, came ? thread.MapStatusLine : "it never came");
        }
        Engine e = MapEngine(out g, out d, null);
        string picked = Path.Combine(tmpDir, "map_folder.txt"), nowhere = Path.Combine(tmpDir, "nowhere");
        e.MapFolderFile = picked;
        e.Command("map dats");
        Check("no folder known: said so, and how to say where they are", g.Chat.Count == 1 && g.Last
            == "[WP] The game's files (client_cell_1.dat, client_portal.dat) weren't found. /wp map dats <folder> says where they are: the folder acclient.exe is in." && !e.MapFiles.IsOpen, g.Last);
        e.Command("map status");
        Check("...the status says it too", g.Said("[WP] Map: closed, NPCs and quests within 10 km of you, every box ticked. Looking at the land, following you.")
            && g.Last == "[WP] Map: the game's files can't be used: the game's files were not found. /wp map dats <folder> says where they are.", AllOf(g));
        e.Command("map check");
        Check("...and so does the check", g.Last == "[WP] The game's files aren't open: the game's files were not found.", g.Last);
        e.Command("map dats " + nowhere);
        Check("a folder without them: not taken, nothing written down", g.Last == "[WP] There is no client_cell_1.dat in " + nowhere + ". The folder is the one acclient.exe is in."
            && !File.Exists(picked) && !e.MapFiles.IsOpen, g.Last);
        e.Command("map dats \"" + mapWith + "\"");
        Check("a folder with them, in quotes: taken, opened and written down", g.Last == "[WP] The game's files: " + mapWith + ". The map reads its land and rooms from there."
            && e.MapFiles.IsOpen && e.MapFiles.Folder == mapWith && File.Exists(picked) && File.ReadAllText(picked).Trim() == mapWith, g.Last);
        e.Command("map dats");
        Check("asked where they are", g.Last == "[WP] The game's files: " + mapWith + ". /wp map dats <folder> picks another, /wp map dats auto looks for them again.", g.Last);
        e.Command("map folder " + Path.Combine(mapWithout, "client_cell_1.dat"));
        Check("given as one of the files; said as /wp map folder", e.MapFiles.Folder == mapWithout && File.ReadAllText(picked).Trim() == mapWithout && !e.MapFiles.HasPortal);
        e.Command("map dats");
        Check("...the second file isn't there, and it says what that means", g.Last == "[WP] The game's files: " + mapWithout
            + " (no client_portal.dat there: dungeon rooms are plain squares). /wp map dats <folder> picks another, /wp map dats auto looks for them again.", g.Last);
        e.Command("map check");
        Check("/wp map check", g.Last == "[WP] Found client_cell_1.dat in " + mapWithout + ", but not client_portal.dat: the land draws, dungeon rooms are plain squares.", g.Last);

        // the next session finds the folder that was picked, before the ones the plugin thought of
        FakeGame g2; FakeDrawer d2;
        Engine e2 = MapEngine(out g2, out d2, mapWith);
        e2.MapFolderFile = picked;
        e2.Command("map dats");
        Check("the folder picked by hand is used the next time, before the others", e2.MapFiles.Folder == mapWithout && g2.Last.StartsWith("[WP] The game's files: " + mapWithout, StringComparison.Ordinal), g2.Last);
        int now = 1000;
        Frame(e2, ref now);
        Check("...its land is read with the first picture", e2.MapFiles.Land != null && !e2.MapFiles.Land.HeightsRead);
        e2.Command("map dats auto");
        Check("/wp map dats auto: what was picked is forgotten, the plugin's own folders are looked through again", !File.Exists(picked) && e2.MapFiles.Folder == mapWith
            && e2.MapFiles.Land == null && g2.Last == "[WP] The game's files: " + mapWith + ". The map reads its land and rooms from there.", g2.Last);
        Frame(e2, ref now);
        Check("...and the land is read from there", e2.MapFiles.Land != null && e2.MapFiles.Land.HeightsRead);
        e2.Command("map check");
        Check("/wp map check with both files", g2.Last == "[WP] Rooms' shapes: 1 of 3 files read whole, 5 shapes, 5 floors. The first that didn't: 0x0D000200: a record ends before what it says it holds. "
            + "Land: 12 landblocks, 2 buildings, heights from the game's table. The buildings' models: 2 of 2 read whole, 2 with their outline.", g2.Last);
        g2.Chat.Clear();
        e2.Command("map status");
        Check("the status: the map, and the files with the land", g2.Chat.Count == 2 && g2.Chat[0] == "[WP] Map: closed, NPCs and quests within 10 km of you, every box ticked. Looking at the land, following you."
            && g2.Chat[1] == "[WP] Map: the game's files are in " + mapWith + ". Land: 12 landblocks, 2 buildings (all in their own shape), heights from the game's table.", AllOf(g2));
        g2.Chat.Clear();
        e2.Command("status");
        Check("the plugin's own status has those lines", g2.Said("[WP] Map: closed, NPCs and quests within 10 km of you, every box ticked. Looking at the land, following you.") && g2.Said("[WP] Map: the game's files are in " + mapWith));

        // a file that can't be written must not stop it
        FakeGame g3; FakeDrawer d3;
        Engine e3 = MapEngine(out g3, out d3, null);
        e3.MapFolderFile = Path.Combine(Path.Combine(tmpDir, "no-such-folder"), "map_folder.txt");
        e3.Command("map dats " + mapWith);
        Check("the folder can't be written down: it is used all the same", e3.MapFiles.IsOpen && e3.MapFiles.Folder == mapWith && g3.Last.StartsWith("[WP] The game's files: ", StringComparison.Ordinal), g3.Last);
        e3.MapFolderFile = null;
        e3.Command("map dats " + mapWithout);
        e3.Command("map dats auto");
        Check("no file to write it down in: used, and forgotten when asked", !e3.MapFiles.IsOpen && g3.Last == "[WP] Can't use that: the game's files were not found.", g3.Last);
        e3.MapFiles.Dispose();
        e2.MapFiles.Dispose();
        e.MapFiles.Dispose();
        Check("nothing was typed for you, and the game's files are as they were", g.Typed.Count == 0 && g2.Typed.Count == 0 && Directory.GetFiles(mapWith).Length == 2 && Directory.GetFiles(mapWithout).Length == 1);
    }

    // ============================================================================================
    static void MapPictureTests()
    {
        section = "map: the picture";
        FakeGame g; FakeDrawer d;
        Engine e = MapEngine(out g, out d, mapWith);
        PlacesOn(e.Settings, false);
        e.Settings.MapQuests = false;
        int now = 1000;
        int[] px = Frame(e, ref now);
        Check("a picture of the size asked for, every pixel solid", px != null && px.Length == MapW * MapH && e.MapWidth == MapW && e.MapHeight == MapH && AllSolid(px) && ReferenceEquals(px, e.MapPicture));
        Check("the game's files are found and the land read with the first picture", e.MapFiles.IsOpen && e.MapFiles.Land != null && e.MapFiles.Folder == mapWith);
        Check("it follows you: Westham's middle is the picture's, six meters to a pixel", e.MapFollows && e.MapBlock == 0 && e.MapLookNow.X == 6240 && e.MapLookNow.Y == 9312 && e.MapLookNow.Mpp == 6
            && Engine.MapOutStart == 6);
        Check("the line under it", e.MapStatusLine == "Drag to move, wheel to zoom, click to mark.", e.MapStatusLine);
        Check("asked again with nothing changed: no new picture", Frame(e, ref now) == null && Frame(e, ref now) == null);
        MapMark me = Mark(e, 'A', "You");
        Check("you are the one mark, in the middle", e.MapMarks.Count == 1 && At(me, 150, 120) && me.Info == "63.2S 76.0W" && me.Rank == 100, MarkList(e));
        // 1.17: Mattekar's arrow: gold, edged in black, on a dark disc
        int disc = Mixed(Ground(e, LitGrass), 0, 140);
        Check("...drawn as a gold arrow with a black edge, pointing north, on a dark disc", Shown(e, 150, 120) == Engine.YouGold && Shown(e, 150, 113) == Engine.YouGold
            && Shown(e, 157, 120) != Engine.YouGold && Shown(e, 150, 106) != Engine.YouGold && Shown(e, 140, 120) == disc && Shown(e, 160, 121) == disc && Shown(e, 136, 120) == Ground(e, LitGrass)
            && Shown(e, 150, 134) != disc && Close(Shown(e, 150, 109), 0, 30),
            Hex(Shown(e, 150, 113)) + " " + Hex(Shown(e, 140, 120)) + " " + Hex(Shown(e, 150, 109)) + " | 157:" + Hex(Shown(e, 157, 120)) + " 106:" + Hex(Shown(e, 150, 106))
            + " 160,121:" + Hex(Shown(e, 160, 121)) + " 136:" + Hex(Shown(e, 136, 120)) + " 134:" + Hex(Shown(e, 150, 134)) + " disc " + Hex(disc) + " ground " + Hex(Ground(e, LitGrass)));
        Check("the land around you, washed into the page: the slope's grass, the snow to the north (as light as the page), the sea beyond", Shown(e, 130, 124) == Ground(e, LitGrass)
            && Shown(e, 150, 96) == Ground(e, 0xF3F7F9) && Ground(e, 0xF3F7F9) == MapAtlas.Vellum && Shown(e, 40, 30) == Ground(e, Sea) && Shown(e, 250, 200) == Ground(e, Sea),
            Hex(Shown(e, 130, 124)) + " " + Hex(Shown(e, 150, 96)));
        g.Heading = 90;
        px = Frame(e, ref now);
        Check("you turn to the east: a new picture, the arrow points east", px != null && Shown(e, 155, 120) == Engine.YouGold && Shown(e, 150, 113) != Engine.YouGold && Shown(e, 150, 120) == Engine.YouGold,
            (px != null) + " " + Hex(Shown(e, 155, 120)) + " " + Hex(Shown(e, 150, 113)));
        g.Heading = 91;
        Check("a turn too small to see: no new picture", Frame(e, ref now) == null);
        int paints = e.MapBasePaints, scrolls = e.MapBaseScrolls;
        g.Me = West.Offset(6, 0, 0);
        px = Frame(e, ref now);
        Check("you walk a pixel's worth east: a new picture, moved by a pixel, cut from the ground painted before", px != null && e.MapLookNow.X == 6246 && e.MapBasePaints == paints
            && e.MapBaseScrolls == scrolls && Shown(e, 129, 124) == Ground(e, LitGrass) && At(Mark(e, 'A', null), 150, 120));
        g.Me = West.Offset(6, -1, 0);
        Check("a step too small to see: none", Frame(e, ref now) == null);
        g.Me = West.Offset(6 * Engine.MapMargin, -6 * Engine.MapMargin, 0);
        Check("as far as the painted ground reaches: still cut from it", Frame(e, ref now) != null && e.MapBasePaints == paints && e.MapBaseScrolls == scrolls);
        g.Me = West.Offset(6 * Engine.MapMargin + 6, 0, 0);
        Check("a pixel further: the ground is moved along, and only the strip new to it painted (1.17)", Frame(e, ref now) != null && e.MapBasePaints == paints && e.MapBaseScrolls == scrolls + 1);
        g.Me = West;
        Frame(e, ref now);
        int[] before = (int[])e.MapPicture.Clone();
        g.Me = West.Offset(-60, 30, 0);
        g.HavePlayer = true;
        px = Frame(e, ref now);
        bool shifted = px != null;
        // 10 pixels west and 5 north: what was at (x, y) is at (x + 10, y + 5) now. Away from the arrowhead, pixel for pixel.
        for (int y = 0; y < MapH - 5 && shifted; y += 7)
            for (int x = 0; x < MapW - 10; x += 7)
            {
                if (Math.Abs(x - 150) < 16 && Math.Abs(y - 120) < 16) continue;
                if (Math.Abs(x + 10 - 150) < 16 && Math.Abs(y + 5 - 120) < 16) continue;
                if (px[(y + 5) * MapW + x + 10] != before[y * MapW + x]) { shifted = false; break; }
            }
        Check("the picture cut from the painted ground is the ground's own, pixel for pixel", shifted && e.MapBasePaints == paints && e.MapBaseScrolls == scrolls + 2);

        // sizes
        Check("a size too small is brought up to the least, one too big down to the most", e.MapFrame(10, 5, now) != null && e.MapWidth == Engine.MapMinSide && e.MapHeight == Engine.MapMinSide
            && e.MapFrame(5000, 5000, now) != null && e.MapWidth == Engine.MapMaxSide && e.MapHeight == Engine.MapMaxSide && e.MapPicture.Length == 1600 * 1600 && Engine.MapMinSide == 96);
        px = e.MapFrame(MapW, MapH, now);
        Check("back to the size before: a picture of that size", px != null && px.Length == MapW * MapH);

        // no position
        g.HavePlayer = false;
        px = Frame(e, ref now);
        Check("the game doesn't say where you are: the picture stays where it was, without you", px != null && e.MapMarks.Count == 0 && e.MapLookNow.X == 6180);
        g.HavePlayer = true;
        e.PortalEnter();
        px = Frame(e, ref now);
        Check("in portal space: without you too", e.MapMarks.Count == 0);
        e.PortalExit();
        g.Me = West;
        Frame(e, ref now);
        Check("out of it: you again", Marks(e, 'A') == 1 && e.MapLookNow.X == 6240);

        // without the game's files
        section = "map: without the game's files";
        FakeGame g2; FakeDrawer d2;
        Engine e2 = MapEngine(out g2, out d2, null);
        PlacesOn(e2.Settings, false);
        e2.Settings.MapQuests = false;
        now = 1000;
        px = Frame(e2, ref now);
        Check("a picture all the same: the land the place table knows of as plain ground, the rest sea", px != null && !e2.MapFiles.IsOpen && Shown(e2, 130, 124) == Ground(e2, 0x6E8C55)
            && Shown(e2, 40, 30) == Ground(e2, 0x6E8C55) && Shown(e2, 150, 20) == Ground(e2, 0x6E8C55) && AllSolid(px), Hex(Shown(e2, 130, 124)));
        e2.MapZoom(-6, 150, 120);
        Frame(e2, ref now);
        Check("...from far: Westham's land, the bay east of it, the sea west of it", Shown(e2, 150, 120) == Engine.YouGold && Shown(e2, 140, 100) == Ground(e2, 0x6E8C55) && Shown(e2, 100, 120) == Ground(e2, Sea)
            && Shown(e2, 190, 150) == Ground(e2, Sea) && Shown(e2, 240, 120) == Ground(e2, 0x6E8C55), Hex(Shown(e2, 100, 120)) + " " + Hex(Shown(e2, 190, 150)) + " " + Hex(Shown(e2, 240, 120)));
        Check("...and the line under it says what is missing, and what to do", e2.MapStatusLine
            == "The game's files weren't found, so the land isn't drawn: /wp map dats <folder>. Drag to move, wheel to zoom, click to mark.", e2.MapStatusLine);

        // a file with no land in it
        string noLand = Path.Combine(tmpDir, "game-no-land");
        FakeGame g3; FakeDrawer d3;
        Engine e3 = MapEngine(out g3, out d3, noLand);
        now = 1000;
        Frame(e3, ref now);
        Frame(e3, ref now);
        Check("a cell file with no land in it: said under the map, and not read over and over", e3.MapFiles.IsOpen && e3.MapFiles.Land == null
            && e3.MapStatusLine == "The land can't be drawn: client_cell_1.dat has no land in it. Drag to move, wheel to zoom, click to mark.", e3.MapStatusLine);
        e3.MapFiles.Dispose();

        // the letters can't be had
        FakeGame g4; FakeDrawer d4;
        Engine e4 = MapEngine(out g4, out d4, mapWith);
        int asked = 0;
        e4.SetMapFont(delegate { asked++; throw new FileNotFoundException("no letters today"); });
        now = 1000;
        px = Frame(e4, ref now);
        g4.Me = West.Offset(12, 0, 0);
        int[] px2 = Frame(e4, ref now);
        Check("the map's letters can't be had: the map without names, asked for once", px != null && px2 != null && asked == 1 && Marks(e4, 'T') == 1);
        e4.SetMapFont((MapFont)null);
        g4.Me = West;
        Check("...or none given at all", Frame(e4, ref now) != null);
        e4.MapFiles.Dispose();
        e.MapFiles.Dispose();
    }

    // ============================================================================================
    /// <summary>A filter number no filter has.</summary>
    const int MapEngineFilterNone = 99;

    /// <summary>The words of the filters the map shows, in order.</summary>
    static string ShownFilters(Engine e)
    {
        List<string> on = new List<string>();
        string[] words = e.MapFilterWords;
        for (int i = 0; i < words.Length; i++) if (e.MapShows(i)) on.Add(words[i]);
        return string.Join(",", on.ToArray());
    }

    static bool AllShown(Engine e)
    {
        return ShownFilters(e) == string.Join(",", e.MapFilterWords);
    }

    /// <summary>Every kind of place on or off, as /wp map places does (what 1.16 to 1.18 had as one setting, and the landmarks).</summary>
    static void PlacesOn(Settings s, bool on)
    {
        s.MapNpcs = s.MapVendors = s.MapTowns = s.MapPortals = s.MapDungeons = s.MapLifestones = s.MapLandmarks = on;
    }

    static bool AllOn(Settings s)
    {
        return s.MapQuests && s.MapNpcs && s.MapVendors && s.MapTowns && s.MapPortals && s.MapDungeons && s.MapLifestones && s.MapLandmarks && s.MapRegions && s.MapFavorites;
    }

    static void MapPlacesTests()
    {
        section = "map: places on the land";
        FakeGame g; FakeDrawer d;
        Engine e = MapEngine(out g, out d, mapWith);
        e.Settings.MapQuests = false;
        int now = 1000;
        Frame(e, ref now);
        MapMark town = Mark(e, 'T', "Westham"), tn = Mark(e, 'P', "Town Network"), door = Mark(e, 'P', "Secret Door"), stone = Mark(e, 'L', "Lifestone");
        Check("six meters a pixel: the town with its name, seven portals and a lifestone without, no NPCs", Marks(e, 'T') == 1 && Marks(e, 'P') == 7 && Marks(e, 'L') == 1 && Marks(e, 'N') == 0
            && Marks(e, 'V') == 0 && Marks(e, 'A') == 1 && e.MapMarks.Count == 10, MarkList(e));
        Check("the town: in the middle, named in the bigger letters", At(town, 150, 120) && town.Label && town.Face == 1 && town.Info == "town" && town.Place != null && town.Place.Kind == PlaceKind.Town);
        Check("a portal into a dungeon goes by the dungeon's name; its own name is on the line under the map", At(tn, 150, 120 - 50 / 6.0) && !tn.Label && tn.Info == "Portal to Town Network"
            && tn.Place.Name == "Portal to Town Network" && Mark(e, 'P', "Cave") != null && Mark(e, 'P', "Cave").Info == "Cave Mouth");
        Check("...another portal by its own", door != null && door.Info == "portal" && Mark(e, 'P', "Odd Door") != null && At(Mark(e, 'P', "Odd Door"), 150 + 40 / 6.0, 120));
        Check("the lifestone, north-east of the middle", At(stone, 150 + 20 / 6.0, 120 - 20 / 6.0) && stone.Info == "lifestone" && !stone.Label);
        Check("the order they are drawn in: you last, the town over the portals", e.MapMarks[e.MapMarks.Count - 1].Icon == 'A' && e.MapMarks[e.MapMarks.Count - 2].Icon == 'T' && e.MapMarks[0].Icon == 'L');
        Check("the town's name is written beside its mark, in ink", HasNear(e, 158, 108, 230, 132, MapAtlas.Ink, 24) && !HasNear(e, 158, 60, 215, 100, MapAtlas.Ink, 24));

        // 1.19: each kind of place under its own filter
        e.Command("map dungeons off");
        Frame(e, ref now);
        Check("dungeons off: the portals on the land that lead into a dungeon go, the others stay", Marks(e, 'P') == 5 && Mark(e, 'P', "Town Network") == null && Mark(e, 'P', "Cave") == null
            && Mark(e, 'P', "Secret Door") != null && Marks(e, 'T') == 1 && Marks(e, 'L') == 1, MarkList(e));
        e.Command("map dungeons on");
        e.Command("map portals off");
        Frame(e, ref now);
        Check("portals off: the ways into dungeons alone, with the dungeon's symbol", Marks(e, 'P') == 2 && Mark(e, 'P', "Town Network").Symbol == "symbol_dungeon"
            && Mark(e, 'P', "Cave").Symbol == "symbol_dungeon" && Mark(e, 'P', "Secret Door") == null, MarkList(e));
        e.Command("map portals on");
        e.Command("map towns off");
        e.Command("map lifestones off");
        Frame(e, ref now);
        Check("towns off, lifestones off: theirs go, the portals stay", Marks(e, 'T') == 0 && Marks(e, 'L') == 0 && Marks(e, 'P') == 7, MarkList(e));
        e.Command("map towns on");
        e.Command("map lifestones on");
        Frame(e, ref now);
        Check("...on again: as before", Marks(e, 'T') == 1 && Marks(e, 'L') == 1 && Marks(e, 'P') == 7 && e.MapMarks.Count == 10, MarkList(e));

        e.MapZoom(1, 150, 120);
        Frame(e, ref now);
        MapMark willa = Mark(e, 'N', "Willa");
        Check("a step closer (four meters a pixel): the NPCs too, by what they do", e.MapLookNow.Mpp == 4 && willa != null && At(willa, 157.5, 120) && willa.Info == "Weaver" && !willa.Label
            && Marks(e, 'P') == 7 && Engine.MapNpcsFrom == 4, MarkList(e));
        e.MapZoom(1, 150, 120);
        Frame(e, ref now);
        Check("closer still: the portals get their names", Mark(e, 'P', "Town Network").Label && Mark(e, 'P', "Secret Door").Label && !Mark(e, 'N', "Willa").Label && e.MapLookNow.Mpp < 3);
        e.MapZoom(3, 150, 120);
        Frame(e, ref now);
        Check("and closer: the NPCs get theirs", Mark(e, 'N', "Willa").Label && e.MapLookNow.Mpp < 1.2);
        e.MapZoom(-8, 150, 120);
        Frame(e, ref now);
        Check("back out, past twelve meters a pixel: no lifestones, no NPCs; portals still", Marks(e, 'L') == 0 && Marks(e, 'N') == 0 && Marks(e, 'P') == 7 && e.MapLookNow.Mpp > 12 && e.MapLookNow.Mpp < 24,
            e.MapLookNow.Mpp.ToString());
        e.MapZoom(-1, 150, 120);
        Frame(e, ref now);
        Check("past twenty-four: no portals; the towns stay", Marks(e, 'P') == 0 && Marks(e, 'T') >= 1 && e.MapLookNow.Mpp > 24);
        e.MapZoom(-9, 150, 120);
        Frame(e, ref now);
        Check("as far out as it goes: all three towns", e.MapLookNow.Mpp == Engine.MapOutFar && Marks(e, 'T') == 3 && Mark(e, 'T', "Eastwick") != null && Mark(e, 'T', "Isle") != null, MarkList(e));
        e.MapZoom(40, 150, 120);
        Frame(e, ref now);
        Check("as close as it goes", e.MapLookNow.Mpp == Engine.MapOutNear && Engine.MapOutNear == 0.25 && Engine.MapOutFar == 160);
        e.MapButton("out");
        Check("the window's buttons zoom a step: out", Math.Abs(e.MapLookNow.Mpp - 0.25) < 1e-9 && Frame(e, ref now) != null && Math.Abs(e.MapLookNow.Mpp - 0.375) < 1e-9);
        e.MapButton("in");
        Frame(e, ref now);
        Check("...and in", Math.Abs(e.MapLookNow.Mpp - 0.25) < 1e-9 && Engine.MapZoomStep == 1.5);

        e.MapZoom(-8, 150, 120);
        // places off
        e.Command("map places off");
        Frame(e, ref now);
        Check("places off: you alone", e.MapMarks.Count == 1 && Marks(e, 'A') == 1, MarkList(e));
        // a favorite stays
        e.Saved.Load(Path.Combine(tmpDir, "map-places.txt"));
        g.Me = West.Offset(120, 60, 0);
        e.Command("here");
        e.Command("save Hunting Spot");
        e.Command("clear");
        g.Me = West;
        Frame(e, ref now);
        MapMark fav = Mark(e, 'S', "Hunting Spot");
        Check("a favorite stays with every kind of place off: a star with its name", fav != null && At(fav, 150 + 120 / e.MapLookNow.Mpp, 120 - 60 / e.MapLookNow.Mpp) && fav.Label && fav.Info == "favorite"
            && fav.Place != null && fav.Place.Kind == PlaceKind.Saved && e.MapMarks.Count == 2 && fav.Symbol == "symbol_star" && fav.Side == Engine.MapSymbolSide(e.MapLookNow.Mpp)
            && Math.Abs(fav.Radius - fav.Side * 0.42f) < 1e-4, MarkList(e));
        e.Command("map favorites off");
        Frame(e, ref now);
        Check("favorites off (1.19): the star goes too, you stay", Mark(e, 'S', null) == null && e.MapMarks.Count == 1, MarkList(e));
        e.Command("map favorites on");
        Frame(e, ref now);
        Check("...on: back", Mark(e, 'S', "Hunting Spot") != null);
        e.Command("map places on");
        e.Command("forget Hunting Spot");
        Frame(e, ref now);
        Check("...forgotten: gone from the map", Mark(e, 'S', null) == null && Marks(e, 'T') >= 1);

        {
            // 1.19: NPCs and vendors, each under a filter of its own (the made-up world with a vendor in Westham for it)
            FakeGame gv; FakeDrawer dv;
            Engine ev = MapEngine(out gv, out dv, mapWith, "V\tVera\tGrocer\t" + PosCols(West.Offset(20, 10, 0)) + "\n");
            ev.Settings.MapQuests = false;
            int nv = 1000;
            Frame(ev, ref nv);
            ev.MapZoom(1, 150, 120);
            Frame(ev, ref nv);
            MapMark vera = Mark(ev, 'V', "Vera");
            Check("four meters a pixel: the NPCs and the vendor, hers with the vendor's symbol", ev.MapLookNow.Mpp == 4 && Mark(ev, 'N', "Willa") != null && vera != null
                && vera.Symbol == "symbol_vendor" && vera.Info == "Grocer", MarkList(ev));
            int npcs = Marks(ev, 'N');
            ev.Command("map npcs off");
            Frame(ev, ref nv);
            Check("NPCs off: no NPC, the vendor stays", npcs > 0 && Marks(ev, 'N') == 0 && Mark(ev, 'V', "Vera") != null, MarkList(ev));
            ev.Command("map npcs on");
            ev.Command("map vendors off");
            Frame(ev, ref nv);
            Check("...vendors off: the NPCs back, no vendor", Marks(ev, 'N') == npcs && Marks(ev, 'V') == 0, MarkList(ev));
            ev.Command("map places off");
            ev.Command("map npcs on");
            Frame(ev, ref nv);
            Check("...every other kind of place off: the NPCs alone", Marks(ev, 'N') == npcs && Marks(ev, 'T') == 0 && Marks(ev, 'P') == 0 && Marks(ev, 'V') == 0, MarkList(ev));
            ev.MapFiles.Dispose();
        }

        {
            // 1.19: a portal in a dungeon that leads into another dungeon is a portal there (only on the land is it the dungeon's way in)
            FakeGame gd; FakeDrawer dd;
            Engine ed = MapEngine(out gd, out dd, mapWith, PortalRow("Portal to the Cave", Inside(0x0007, 60, -80, 0), Inside(0x0101, 10, 10, 0), "-", 0, 0));
            ed.Settings.MapQuests = false;
            gd.Me = HubDrop;
            int nd = 1000;
            Frame(ed, ref nd);
            MapMark toCave = Mark(ed, 'P', "Portal to the Cave");
            Check("a portal in the Town Network into the Cave: by its own name, with the portal's symbol", ed.MapBlock == 7 && toCave != null && toCave.Symbol == "symbol_portal", MarkList(ed));
            ed.Command("map dungeons off");
            Frame(ed, ref nd);
            Check("...dungeons off: it stays", Mark(ed, 'P', "Portal to the Cave") != null, MarkList(ed));
            ed.Command("map dungeons on");
            ed.Command("map portals off");
            Frame(ed, ref nd);
            Check("...portals off: it goes, with the others", Marks(ed, 'P') == 0, MarkList(ed));
            ed.MapFiles.Dispose();
        }

        // 1.19: the world's landmarks (Mattekar's): a symbol and its name from its level 5 inward, a click marks one
        AcPos esper = AcPos.FromMap(65.9, 15.1, 0);
        g.Me = esper.Offset(30, 0, 0);
        e.MapButton("me");
        Frame(e, ref now);
        MapMark peak = Mark(e, 'G', "Mount Esper");
        Check("a landmark: its symbol, named, at its place", peak != null && At(peak, 150 - 30 / e.MapLookNow.Mpp, 120) && peak.Label && peak.Info == "landmark" && peak.Symbol == "symbol_landmark"
            && peak.Side == Engine.MapSymbolSide(e.MapLookNow.Mpp) && Math.Abs(peak.Radius - peak.Side * 0.42f) < 1e-4 && peak.Place != null && peak.Place.Name == "Mount Esper", MarkList(e));
        Check("...all eight, and ranked under the towns and favorites, over the portals", MapLandmarks.Names.Length == 8 && MapLandmarks.NS.Length == 8 && MapLandmarks.EW.Length == 8
            && MapLandmarks.MostLevel == 5 && peak.Rank == 50 && peak.Rank < Mark(e, 'A', null).Rank, peak.Rank.ToString());
        e.MapClick((int)Math.Round(peak.Px), (int)Math.Round(peak.Py));
        Check("...a click marks it", e.Target != null && e.Target.Name == "Mount Esper" && e.Target.Kind == PlaceKind.Custom && Math.Abs(e.Target.Pos.GlobalX - esper.GlobalX) < 1e-6, e.Target != null ? e.Target.Name : "none");
        e.Command("clear");
        while (MapRegions.LevelAt(e.MapLookNow.Mpp) <= 5) { e.MapZoom(-1, 150, 120); Frame(e, ref now); }
        Check("...further out than level 5: none", Mark(e, 'G', null) == null && MapRegions.LevelAt(e.MapLookNow.Mpp) == 6, MarkList(e) + " " + e.MapLookNow.Mpp);
        e.MapZoom(1, 150, 120);
        Frame(e, ref now);
        Check("...level 5 again: there", Mark(e, 'G', "Mount Esper") != null && MapRegions.LevelAt(e.MapLookNow.Mpp) == 5, e.MapLookNow.Mpp.ToString());
        e.Command("map landmarks off");
        Frame(e, ref now);
        Check("landmarks off: gone", Mark(e, 'G', null) == null);
        e.Command("map landmarks on");
        e.Command("map places off");
        Frame(e, ref now);
        Check("...and with every kind of place", Mark(e, 'G', null) == null);
        e.Command("map places on");
        e.MapFiles.Dispose();
    }

    /// <summary>Is there a pixel of this color in a box of the picture?</summary>
    /// <summary>Is there a pixel within slack of this color in the box (letters' ink is that color only where a pixel is wholly inked)?</summary>
    static bool HasNear(Engine e, int left, int top, int right, int bottom, int rgb, int slack)
    {
        for (int y = top; y < bottom; y++)
            for (int x = left; x < right; x++)
                if (Close(Shown(e, x, y), rgb, slack)) return true;
        return false;
    }

    static bool HasColor(Engine e, int left, int top, int right, int bottom, int rgb)
    {
        for (int y = top; y < bottom; y++)
            for (int x = left; x < right; x++)
                if (Shown(e, x, y) == rgb) return true;
        return false;
    }

    // ============================================================================================
    static void MapMarkerTests()
    {
        section = "map: the marker";
        FakeGame g; FakeDrawer d;
        Engine e = MapEngine(out g, out d, mapWith);
        e.Settings.MapQuests = false;
        int now = 1000;
        Frame(e, ref now);
        e.MapButton("mark");
        Frame(e, ref now);
        Check("nothing is marked: the Mark button says so, for a while", e.MapStatusLine == "Nothing is marked." && e.MapFollows && Mark(e, 'M', null) == null);
        now += 5000;
        Check("...still", Frame(e, ref now) == null && e.MapStatusLine == "Nothing is marked.");
        now += 600;
        Frame(e, ref now);
        Check("...six seconds on, the usual line is back", e.MapStatusLine == "Drag to move, wheel to zoom, click to mark.");
        e.Command("map mark");
        Check("/wp map mark says it in chat too", g.Last == "[WP] Nothing is marked.", g.Last);
        now += 7000;

        g.Me = Bea.Offset(-60, 30, 0);
        e.Command("Bea");
        PlacesOn(e.Settings, false);                                // (Eastwick's name would lie right across her)
        Frame(e, ref now);
        MapMark m = Mark(e, 'M', "Bea");
        Check("something marked in sight: the marker's ring on it, with its name in the bigger letters", m != null && At(m, 160, 125) && m.Label && m.Face == 1 && m.Info == "the marker"
            && m.Rank == Engine.MapMarkerRank && Shown(e, 160, 125) == Mixed(0xFFD23C, 0, 140) && Shown(e, 160 + m.Side - 3, 125) == 0xFFD23C && Shown(e, 160, 125 + m.Side - 3) == 0xFFD23C
            && Shown(e, 165, 125) == Ground(e, Grass) && m.Side == 15 && m.Radius == 14.5f, MarkList(e) + Hex(Shown(e, 160 + m.Side - 2, 125)) + " " + Hex(Shown(e, 165, 125)) + " " + m.Side
            + " (the ring's middle under the dark disc round you, who are drawn last)");
        Check("...and her name is written beside it, in ink", HasNear(e, 173, 114, 230, 136, MapAtlas.Ink, 24));
        Check("...and no second ring on her: the marker is where it sends you first", Mark(e, 'W', null) == null, MarkList(e));
        PlacesOn(e.Settings, true);
        g.Me = West;
        Frame(e, ref now);
        Check("out of sight: no ring", Mark(e, 'M', null) == null && e.MapFollows);
        e.MapButton("mark");
        Frame(e, ref now);
        Check("the Mark button brings the map to it, and stops following you", !e.MapFollows && At(Mark(e, 'M', "Bea"), 150 + (12584 - e.MapLookNow.X) / 6, 120) && Math.Abs(e.MapLookNow.X - 12584) <= 3
            && e.MapLookNow.Y == 9312 && Mark(e, 'A', null) == null && e.MapBlock == 0);
        g.Me = West.Offset(50, 0, 0);
        Frame(e, ref now);
        Check("...you walk, the map stays", Math.Abs(e.MapLookNow.X - 12584) <= 3);
        e.MapButton("me");
        Frame(e, ref now);
        Check("the Me button: back to you, following again", e.MapFollows && e.MapLookNow.X == 6288 && At(Mark(e, 'A', null), 150, 120));
        e.Command("clear");
        Frame(e, ref now);
        Check("cleared: no ring anywhere", Mark(e, 'M', null) == null);

        // something inside a dungeon, seen from the land
        g.Me = East;
        e.Command("Digger");
        Frame(e, ref now);
        m = Mark(e, 'M', "Digger");
        Check("marked inside a dungeon, seen on the land: the ring on the way in", m != null && At(m, 150 + 300 / 6.0, 120 - 300 / 6.0) && m.Info == "the marker: inside Mine, this is the way in" && !m.Faded,
            MarkList(e));
        e.MapButton("mark");
        Frame(e, ref now);
        m = Mark(e, 'M', "Digger");
        Check("the Mark button goes into the dungeon: its map, the marked spot in the middle", e.MapBlock == 0x0102 && !e.MapFollows && At(m, 150, 120) && m.Info == "the marker" && e.MapLookNow.X == 50
            && e.MapLookNow.Y == 10 && e.MapLookNow.Mpp == Engine.MapInStart && e.MapStatusLine == "Mine.", MarkList(e) + e.MapStatusLine);
        Check("...with what the table knows in there: Digger, the way out, the shaft down, each by its name", At(Mark(e, 'N', "Digger"), 150, 120) && Mark(e, 'N', "Digger").Label
            && At(Mark(e, 'P', "Mine Exit"), 150 + (12 - 50) / 0.4, 120) && At(Mark(e, 'P', "Deep Shaft"), 150 + (60 - 50) / 0.4, 120) && Mark(e, 'P', "Mine Exit").Label && e.MapMarks.Count == 4,
            MarkList(e));
        Check("...on the dungeon's own ground", Shown(e, 110, 100) == Wash && Shown(e, 150, 20) == Vellum, Hex(Shown(e, 110, 100)));
        e.MapButton("me");
        Frame(e, ref now);
        Check("back to you, on the land", e.MapBlock == 0 && e.MapFollows && e.MapLookNow.X == 12384 && e.MapLookNow.Mpp == 6);

        // a whole dungeon
        e.Command("Mine");
        Frame(e, ref now);
        m = Mark(e, 'M', "Mine");
        Check("a dungeon itself is marked: the ring on its way in", e.Target != null && e.Target.Kind == PlaceKind.Dungeon && m != null && At(m, 200, 70) && m.Info == "the marker: the way in", MarkList(e));
        e.MapButton("mark");
        Frame(e, ref now);
        Check("...the Mark button shows all of it: far enough out, all levels, its middle in the middle", e.MapBlock == 0x0102 && e.MapLookNow.Mpp == 0.34 && Math.Abs(e.MapLookNow.X - 35) < 0.2
            && Math.Abs(e.MapLookNow.Y - 15) < 0.2 && Mark(e, 'M', null) == null && Marks(e, 'P') == 2, e.MapLookNow.Mpp + " " + e.MapLookNow.X + " " + e.MapLookNow.Y);
        e.Command("map me");
        e.Command("clear");

        // the fast way: where the marker sends you first
        g.Me = West;
        e.Settings.Routes = true;
        e.Command("Bea");
        Frame(e, ref now);
        Frame(e, ref now);
        MapMark stop = Mark(e, 'W', null);
        Check("a far target with the fast way on: a ring where the marker sends you first", stop != null && At(stop, 150, 120 - 50 / 6.0) && stop.Name == "Portal to Town Network"
            && stop.Info == "where the marker sends you first" && Mark(e, 'M', null) == null, MarkList(e));
        e.MapClick((int)stop.Px, (int)(stop.Py - stop.Radius + 1));       // (on the ring, clear of the portal's symbol inside it)
        Frame(e, ref now);
        Check("...a click on it says what it is, and marks nothing new", e.Target != null && e.Target.Name == "Bea" && e.MapStatusLine == "Portal to Town Network: where the marker sends you first.",
            e.MapStatusLine);
        e.MapFiles.Dispose();
        Check("nothing was typed for you", g.Typed.Count == 0);
    }

    // ============================================================================================
    static void MapQuestTests()
    {
        section = "map: the quest you follow";
        FakeGame g; FakeDrawer d;
        Engine e = MapEngine(out g, out d, mapWith);
        PlacesOn(e.Settings, false);
        int now = 1000;
        g.Me = BearsNear.Offset(-90, 0, 0);
        Frame(e, ref now);
        Check("no quest: only the NPCs that have one for you", MarksOfQuest(e) == 0);
        e.Command("quest Bear Fang for Bea");
        Frame(e, ref now);
        // You are 90 m west of the nearer bears. Bea is 148 m west and 156 m south of them, the grizzlies 20 m east.
        MapMark near = Mark(e, 'k', "Cave Bear"), grizzly = Mark(e, 'k', "Grizzly");
        MapMark bea = null;
        foreach (MapMark k in e.MapMarks) if (k.Icon == '?' && k.OfQuest) bea = k;
        Check("the step you are on: each place it can be done at, as something to kill, named", MarksOfQuest(e) == 3 && At(near, 150 + 90 / 6.0, 120) && near.Tone == 0 && near.Spot == 1 && near.Label
            && At(grizzly, 150 + 110 / 6.0, 120) && grizzly.Spot == 2 && near.Rank == 80, MarkList(e));
        Check("...what the line under the map says of one", near.Info == "step 1 of 2: Loot Bear Fang from Cave Bear or Grizzly (drops about 1 in 20) (about 40 around here)"
            && grizzly.Info.EndsWith("(about 12 around here)", StringComparison.Ordinal), near.Info);
        Check("the step after it: where you hand the fang in, smaller and paler, without a name", bea != null && At(bea, 150 + (90 - 148) / 6.0, 120 + 156 / 6.0) && bea.Tone == 1 && bea.Spot == -1
            && !bea.Label && bea.Name == "Bea" && bea.Info == "step 2 of 2: Give Bear Fang to Bea" && bea.Rank == 40, MarkList(e));
        MapMark ring = Mark(e, 'M', null);
        Check("the marker's ring is on the place nearest you", ring != null && At(ring, near.Px, near.Py) && ring.Name.StartsWith("Loot Bear Fang", StringComparison.Ordinal));
        Check("...the kill marks are red diamonds", HasColor(e, (int)grizzly.Px - 3, 117, (int)grizzly.Px + 4, 124, 0xE2543F));

        // a click on another of the step's places: the marker goes there, the quest stays on
        g.Chat.Clear();
        e.MapClick((int)grizzly.Px + 5, (int)grizzly.Py + 3);
        Frame(e, ref now);
        Check("a click on another of its places: the marker goes there, the quest goes on", e.Quest != null && e.Quest.Name == "Bear Fang for Bea" && e.QuestFollowed && e.Target != null
            && Math.Abs(e.Target.Pos.GlobalX - BearsNear.Offset(20, 0, 0).GlobalX) < 0.01 && At(Mark(e, 'M', null), grizzly.Px, grizzly.Py), e.TargetLine + " / " + AllOf(g));
        Check("...and the marker's ring lies under the place's own mark, which still shows", HasColor(e, (int)grizzly.Px - 3, 117, (int)grizzly.Px + 4, 124, 0xE2543F));
        g.Me = BearsNear.Offset(-90, 60, 0);
        Frame(e, ref now);
        Check("...and stays there though another is nearer now", Math.Abs(e.Target.Pos.GlobalX - BearsNear.Offset(20, 0, 0).GlobalX) < 0.01);

        // the next step
        e.Command("quest next");
        Frame(e, ref now);
        bea = Mark(e, '?', "Bea");
        Check("the next step: its place alone, bright now and named; what is behind you is off the map", MarksOfQuest(e) == 1 && bea != null && bea.Tone == 0 && bea.Spot == 0 && bea.Label && bea.OfQuest
            && Mark(e, 'k', null) == null && HasColor(e, (int)bea.Px - 4, (int)bea.Py - 4, (int)bea.Px + 5, (int)bea.Py + 5, 0xFFD23C), MarkList(e));
        e.Command("map quests off");
        Frame(e, ref now);
        Check("quests off: none of it; the marker's ring stays", MarksOfQuest(e) == 0 && Mark(e, '?', null) == null && Mark(e, 'M', null) != null, MarkList(e));
        e.Command("map quests on");
        e.Command("quest clear");
        Frame(e, ref now);
        Check("the quest dropped: its places are off the map", MarksOfQuest(e) == 0, MarkList(e));

        // kinds of steps: a chest in a dungeon, a portal, a thing to use
        g.Me = MineIn;
        e.Command("quest Digger: Miner's Pick");
        Frame(e, ref now);
        MapMark chest = Mark(e, 'i', "Ore Chest");
        Check("in the mine, a quest with a chest: the chest as a thing to open, where it stands", e.MapBlock == 0x0102 && chest != null && At(chest, 150 + 45 / 0.4, 120 - 2 / 0.4) && chest.Tone == 0
            && chest.Spot == 0 && chest.Label, MarkList(e));
        MapMark digger = Mark(e, '?', "Digger");
        Check("...and Digger, whom you talk to after it, with the ? of a talk that ends a quest: smaller and paler", digger != null && digger.Tone == 1 && digger.OfQuest && digger.Rank == 40
            && HasColor(e, (int)digger.Px - 4, (int)digger.Py - 4, (int)digger.Px + 5, (int)digger.Py + 5, 0xC8B88C), MarkList(e));
        Check("...the chest a yellow square", HasColor(e, (int)chest.Px - 3, (int)chest.Py - 5, (int)chest.Px + 4, (int)chest.Py - 1, 0xF2C14E));
        e.Command("quest clear");
        g.Me = East;
        e.Command("quest Shrine: Blessing");
        Frame(e, ref now);
        MapMark gate = null;
        foreach (MapMark k in e.MapMarks) if (k.OfQuest && k.Name == "Old Gate") gate = k;
        Check("a quest that begins with a portal: the portal's mark for it", gate != null && gate.Icon == 'P' && gate.Tone == 0 && At(gate, 160, 120), MarkList(e));
        e.MapFiles.Dispose();
        Check("nothing was typed for you", g.Typed.Count == 0);
    }

    static int MarksOfQuest(Engine e)
    {
        int n = 0;
        foreach (MapMark m in e.MapMarks) if (m.OfQuest) n++;
        return n;
    }

    // ============================================================================================
    static void MapGiverTests()
    {
        section = "map: NPCs with a quest for you";
        FakeGame g; FakeDrawer d;
        Engine e = MapEngine(out g, out d, mapWith);
        PlacesOn(e.Settings, false);
        int now = 1000;
        g.Me = West.Offset(-60, 0, 0);
        Frame(e, ref now);
        MapMark willa = Mark(e, '!', "Willa");
        Check("an NPC whose quest you can take has a ! on the map, in the color of the quest's level", e.MapGiverCount == 3 && willa != null && At(willa, 165, 120) && willa.Tone == 0
            && willa.Info == "quest: Honey" && willa.Begins != null && willa.Begins.Count == 1 && willa.Begins[0].Quest.Name == "Honey" && willa.Waits == "" && !willa.OfQuest && !willa.Label,
            MarkList(e) + e.MapGiverCount);
        Check("...a yellow disc with a dark !", HasColor(e, 162, 117, 169, 124, 0xFFD23C) && HasColor(e, 163, 114, 168, 126, 0x1C1814) && !HasNear(e, 140, 85, 190, 108, MapAtlas.Ink, 24));
        e.MapHover(166, 121);
        Frame(e, ref now);
        Check("the mouse over it: the line under the map says whose it is and what a click does", e.MapStatusLine == "Willa (quest: Honey). Click: mark and see the quest.", e.MapStatusLine);
        Check("...and its name is shown over it, in ink on a slip of the page", HasNear(e, 140, 85, 190, 108, MapAtlas.Ink, 24) && HasNear(e, 140, 85, 190, 108, MapAtlas.Vellum, 12));
        g.Chat.Clear();
        e.MapClick(166, 121);
        Frame(e, ref now);
        Check("a click marks the NPC and shows the quest with a link that starts it; it doesn't start by itself", e.Target != null && e.Target.Name == "Willa" && e.Target.Kind == PlaceKind.Npc
            && e.Quest == null && g.Chat.Count == 2 && g.Chat[0] == "[WP] Marked Willa at 63.2S 75.8W."
            && g.Chat[1] == "[WP] Willa has a quest for you: " + Engine.Link("R5.0", "Honey") + ". Reward: Honey Drop x3. Again after 10 minutes. Step 1 of 1: Talk to Willa. Click the name to start it.",
            AllOf(g));
        e.Click("R5.0");
        Frame(e, ref now);
        MapMark own = null;
        foreach (MapMark k in e.MapMarks) if (k.OfQuest && k.Name == "Willa") own = k;
        Check("...a click on that link starts it, and the talk it begins with is on the map as the step you are on", e.Quest != null && e.Quest.Name == "Honey" && e.QuestFollowed
            && own != null && own.Icon == '!' && own.Tone == 0 && own.Spot == 0, MarkList(e));
        e.Command("quest clear");
        e.Command("clear");
        e.MapHover(-1, -1);
        now += 7000;

        // from far: dots
        e.MapZoom(-3, 150, 120);
        Frame(e, ref now);
        MapMark dot = Mark(e, '.', "Willa");
        Check("from far (past twenty meters a pixel) a dot instead of the !", e.MapLookNow.Mpp > 20 && dot != null && Mark(e, '!', null) == null && dot.Begins.Count == 1 && dot.Radius == 4
            && Engine.MapGiverIconsFrom == 20, MarkList(e));
        e.MapZoom(-2, 150, 120);
        Frame(e, ref now);
        MapMark bea = Mark(e, '.', "Bea"), bear = Mark(e, '.', "Cave Bear");
        Check("...and the ones further off come into sight: Bea with her kill task, gray for your level", bea != null && bea.Tone == 2 && bea.Info == "quest: Cave Bear kill task (Bea)" && bear != null
            && Marks(e, '.') == 3, MarkList(e));
        Check("...a gray dot", bea != null && HasColor(e, (int)bea.Px - 2, (int)bea.Py - 2, (int)bea.Px + 3, (int)bea.Py + 3, 0xB8B8B8));
        e.MapZoom(5, 150, 120);

        // what you carry
        g.Me = Bea.Offset(-30, 0, 0);
        Frame(e, ref now);
        bea = Mark(e, '!', "Bea");
        Check("at Bea: her ! for the kill task", bea != null && bea.Tone == 2 && bea.Waits == "" && bea.Begins.Count == 1, MarkList(e));
        g.Pack[501] = 1;
        Frame(e, ref now);
        Check("a fang in your pack: not seen at once (the pack is looked at every half minute)", Mark(e, '!', "Bea") != null && Mark(e, '?', "Bea") == null);
        now += Engine.MapGiversMs;
        Frame(e, ref now);
        bea = Mark(e, '?', "Bea");
        Check("...then: a ? on Bea, who takes it, and the quest she hands out still said", bea != null && bea.Info == "waits for you: Bear Fang for Bea; quest: Cave Bear kill task (Bea)"
            && bea.Waits == "Bear Fang for Bea" && bea.Begins.Count == 1 && bea.Rank == 52 && Mark(e, '!', "Bea") == null && At(bea, 155, 120), bea == null ? MarkList(e) : bea.Info);
        if (bea == null) return;
        g.Chat.Clear();
        e.MapClick((int)bea.Px, (int)bea.Py);
        Check("a click: marked, what she waits for, and her quest with its link", g.Chat.Count == 3 && g.Chat[0] == "[WP] Marked Bea at 63.2S 49.5W." && g.Chat[1] == "[WP] Bea waits for you: Bear Fang for Bea."
            && g.Chat[2].StartsWith("[WP] Bea has a quest for you: " + Engine.Link("R3.0", "Cave Bear kill task (Bea)") + ". Level 20+.", StringComparison.Ordinal) && e.Quest == null, AllOf(g));
        e.Command("clear");

        // your level
        g.MyLevel = 10;
        Frame(e, ref now);
        bea = Mark(e, '?', "Bea");
        Check("level 10: her kill task (level 20 and up) isn't offered; the fang she still takes", bea != null && bea.Info == "waits for you: Bear Fang for Bea" && bea.Begins.Count == 0, bea == null ? MarkList(e) : bea.Info);
        g.Chat.Clear();
        e.MapClick((int)bea.Px, (int)bea.Py);
        Check("...a click: marked, and what she waits for", g.Chat.Count == 2 && g.Chat[1] == "[WP] Bea waits for you: Bear Fang for Bea." && e.Target.Name == "Bea", AllOf(g));
        e.Command("clear");
        g.Pack.Clear();
        now += Engine.MapGiversMs;
        Frame(e, ref now);
        Check("...without the fang: nothing for you there", Mark(e, '?', "Bea") == null && Mark(e, '!', "Bea") == null, MarkList(e));
        g.MyLevel = 126;
        Frame(e, ref now);
        Check("level 126 again: her ! is back at once", Mark(e, '!', "Bea") != null);

        // the game won't say what you carry
        g.Pack[501] = 1;
        g.PackReadFails = true;
        now += Engine.MapGiversMs;
        Frame(e, ref now);
        Check("the game doesn't say what you carry: no ? for a fang", Mark(e, '?', "Bea") == null && Mark(e, '!', "Bea") != null);
        g.PackReadFails = false;

        // the quest you follow, past its first talk
        e.Command("quest Cave Bear kill task (Bea)");
        e.Command("quest next");
        now += Engine.MapGiversMs;
        Frame(e, ref now);
        MapMark again = null;
        foreach (MapMark k in e.MapMarks) if (k.Name == "Bea" && !k.OfQuest && k.Begins != null && k.Begins.Count > 0) again = k;
        Check("a quest you follow, past its first talk: not offered again", again == null, MarkList(e));
        e.Command("quest clear");
        e.Command("map quests off");
        Frame(e, ref now);
        Check("quests off: no marks of them", Marks(e, '!') == 0 && Marks(e, '?') == 0 && Marks(e, '.') == 0);
        e.MapFiles.Dispose();

        // your quest list: a timer that runs, a quest handed out already
        section = "map: NPCs with a quest for you, by your quest list";
        int t;
        QuestTable table;
        FakeGame g2; FakeDrawer d2;
        Engine e2 = OfferEngine(out g2, out d2, out t, out table);
        e2.MapFolders = new string[] { mapWith };
        e2.MapBackground = false;
        PlacesOn(e2.Settings, false);
        e2.SetMapFont(new Engine.MapFontLoader(TheFont));
        g2.Me = TakeAnn.Offset(0, -20, 0);
        Engine.UtcClock = delegate { return utcNow; };
        now = t;
        Frame(e2, ref now);
        int open = Marks(e2, '!') + Marks(e2, '?');
        MapMark ann = Mark(e2, '!', "Ann");
        Check("the hand-out world: Ann's ! among the others", ann != null && ann.Begins.Count >= 1 && open >= 5, MarkList(e2));
        Check("...her wolf task is what she hands out", table.ByName("Wolf task (Ann)") != null && ann != null && ann.Info == "quest: Wolf task (Ann)", ann == null ? "" : ann.Info);
        Feed(e2, QLine("wolfwait", 1, utcNow - 50, "Wolf task wait", -1, 72000));
        now = Run(e2, now + 16, Engine.TrackQuietMs + 1300);
        Frame(e2, ref now);
        Check("its timer on your quest list is running: her ! goes with the list, not half a minute later", Mark(e2, '!', "Ann") == null && Marks(e2, '!') + Marks(e2, '?') == open - 1
            && Engine.TrackQuietMs + 1300 < Engine.MapGiversMs, MarkList(e2));
        utcNow += 72001;
        Frame(e2, ref now);
        Check("the timer runs out: not seen at once", Mark(e2, '!', "Ann") == null);
        now += Engine.MapGiversMs;
        Frame(e2, ref now);
        Check("...half a minute on she offers it again", Mark(e2, '!', "Ann") != null && Mark(e2, '!', "Ann").Info == "quest: Wolf task (Ann)", MarkList(e2));
        Feed(e2, QLine("wolfkillcount", 2, utcNow - 5, "Wolf Kill Task", 5, 0));
        now = Run(e2, now + 16, Engine.TrackQuietMs + 1300);
        Frame(e2, ref now);
        Check("the task's kill counter is on your list: handed out already, no !", Mark(e2, '!', "Ann") == null && Mark(e2, '?', "Ann") == null, MarkList(e2));
        Feed(e2, QLine("wolfkillcount", 5, utcNow - 5, "Wolf Kill Task", 5, 0));
        now = Run(e2, now + 16, Engine.TrackQuietMs + 1300);
        Frame(e2, ref now);
        MapMark done = Mark(e2, '?', "Ann");
        Check("its kills are all counted: a ? on her, who waits for you to come back", done != null && done.Info == "waits for you: Wolf task (Ann)" && done.Begins.Count == 0 && done.Waits == "Wolf task (Ann)",
            done == null ? MarkList(e2) : done.Info);
        e2.MapFiles.Dispose();
        Check("nothing was typed for you", g.Typed.Count == 0 && g2.Typed.Count == 0);
    }

    // ============================================================================================
    static void MapMouseTests()
    {
        section = "map: the mouse";
        FakeGame g; FakeDrawer d;
        Engine e = MapEngine(out g, out d, mapWith);
        e.Settings.MapQuests = false;
        int now = 1000;
        Frame(e, ref now);

        // over things
        e.MapMouseMove(40, 200);
        Frame(e, ref now);
        Check("over open land: where that is and how far from you, and what a click does", e.MapStatusLine == "65.2S 78.7W, 815 m from you. Click to mark.", e.MapStatusLine);
        e.MapMouseMove(150, 112);
        Frame(e, ref now);
        Check("over a portal: its names", e.MapStatusLine == "Town Network (Portal to Town Network). Click to mark.", e.MapStatusLine);
        e.MapMouseMove(150, 120);
        Frame(e, ref now);
        Check("over you, standing on the town: the town, which a click would mark", e.MapStatusLine == "Westham (town). Click to mark.", e.MapStatusLine);
        e.MapMouseMove(-5, 120);
        Frame(e, ref now);
        Check("off the picture: the usual line", e.MapStatusLine == "Drag to move, wheel to zoom, click to mark.");
        e.MapMouseMove(40, 200);
        e.MapMouseLost();
        Frame(e, ref now);
        Check("the window lost the mouse: the usual line", e.MapStatusLine == "Drag to move, wheel to zoom, click to mark.");

        // a click on open land
        g.Chat.Clear();
        e.MapMouseDown(40, 200);
        e.MapMouseMove(42, 198);
        e.MapMouseUp(41, 199);
        Check("the button down and up on one spot, a wobble between: a click, which marks that spot", e.Target != null && e.Target.Name == "Map mark" && e.Target.Kind == PlaceKind.Custom
            && g.Chat.Count == 1 && g.Last == "[WP] Marked Map mark at 65.2S 78.7W." && e.MapFollows && !e.MapPulling, AllOf(g));
        // pixel (40, 200) is 109.5 pixels west and 80.5 south of Westham's middle, six meters each
        Check("...at the height of the ground there", e.Target.HasZ && Math.Abs(e.Target.Pos.GlobalX - (6240 - 109.5 * 6)) < 0.01 && Math.Abs(e.Target.Pos.GlobalY - (9312 - 80.5 * 6)) < 0.01
            && Math.Abs(e.Target.Pos.Z - e.MapFiles.Land.GroundHeight(e.Target.Pos.GlobalX, e.Target.Pos.GlobalY)) < 0.01 && e.Target.Pos.Z == 0, e.Target.Pos.Z.ToString());
        e.MapClick(130, 124);
        Check("...on the slope: the slope's height", Math.Abs(e.Target.Pos.Z - (2 * (20 + 8 * 3) + (96 - 19.5 * 6) / 24.0 * 6)) < 0.05 && e.Target.HasZ, e.Target.Pos.Z.ToString());
        Frame(e, ref now);
        Check("the marker's ring is where the click was", At(Mark(e, 'M', "Map mark"), 130.5, 124.5));

        // a click on a place
        g.Chat.Clear();
        e.MapClick(150, 112);
        Check("a click on a portal marks the portal", e.Target.Kind == PlaceKind.Portal && e.Target.Name == "Portal to Town Network" && g.Last == "[WP] Marked Portal to Town Network at 62.9S 76.0W.", g.Last);
        g.Chat.Clear();
        e.MapClick(150, 101);
        Frame(e, ref now);
        Check("a click on the marker's ring, beside what it is on, says what is marked and marks nothing", e.MapStatusLine == "That is the marker: Portal to Town Network." && g.Chat.Count == 0
            && e.Target.Name == "Portal to Town Network", e.MapStatusLine);
        e.MapClick(150, 111);
        Check("...on the portal in the ring: the portal, once more", g.Chat.Count == 1 && g.Last == "[WP] Marked Portal to Town Network at 62.9S 76.0W.", AllOf(g));
        g.Me = West.Offset(-300, 150, 0);
        e.MapButton("mark");
        Frame(e, ref now);
        MapMark you = Mark(e, 'A', null);
        g.Chat.Clear();
        e.MapMouseMove((int)you.Px + 2, (int)you.Py + 2);
        Frame(e, ref now);
        Check("the mouse over you, with nothing else there", e.MapStatusLine == "You (" + g.Me.MapText + ")", e.MapStatusLine);
        e.MapClick((int)you.Px + 2, (int)you.Py + 2);
        Frame(e, ref now);
        Check("...a click on yourself marks nothing, and says so", e.Target.Name == "Portal to Town Network" && e.MapStatusLine == "That is you, at " + g.Me.MapText + "." && g.Chat.Count == 0,
            e.MapStatusLine);
        e.MapMouseLost();
        e.MapButton("me");
        g.Me = West;
        now += 7000;

        // a pull
        Frame(e, ref now);
        int paints = e.MapBasePaints;
        e.MapMouseDown(100, 100);
        e.MapMouseMove(103, 102);
        Check("the button down and a small move: not a pull yet", !e.MapPulling && e.MapFollows);
        e.MapMouseMove(110, 105);
        Check("a move beyond a click's slack: the map is pulled, and stops following you", e.MapPulling && !e.MapFollows && Engine.MapClickSlack == 4);
        Frame(e, ref now);
        Check("...by as far as the mouse went since the button came down: ten pixels east, five south", e.MapLookNow.X == 6240 - 60 && e.MapLookNow.Y == 9312 + 30 && At(Mark(e, 'A', null), 160, 125)
            && e.MapBasePaints == paints);
        e.MapMouseMove(130, 95);
        e.MapMouseUp(131, 95);
        Frame(e, ref now);
        Check("...on to where the button comes up", !e.MapPulling && e.MapLookNow.X == 6240 - 186 && e.MapLookNow.Y == 9312 - 30 && e.Target.Name == "Portal to Town Network");
        g.Me = West.Offset(30, 0, 0);
        Frame(e, ref now);
        Check("you walk: the map stays where it was pulled to, you move on it", e.MapLookNow.X == 6240 - 186 && At(Mark(e, 'A', null), 150 + (186 + 30) / 6.0, 115));
        e.MapMouseDown(10, 10);
        e.MapMouseUp(70, 40);
        Frame(e, ref now);
        Check("the button comes up far from where it went down, no move told between: a pull all the same", e.MapLookNow.X == 6240 - 186 - 360 && e.MapLookNow.Y == 9312 - 30 + 180
            && e.Target.Name == "Portal to Town Network");
        e.MapMouseUp(200, 200);
        e.MapMouseMove(200, 200);
        Frame(e, ref now);
        Check("the button comes up without having gone down here: nothing", e.MapLookNow.X == 6240 - 186 - 360 && !e.MapPulling);
        e.MapMouseDown(10, 10);
        e.MapMouseMove(60, 60);
        e.MapMouseLost();
        e.MapMouseMove(90, 90);
        Frame(e, ref now);
        Check("the window loses the mouse in the middle of a pull: the pull is over", !e.MapPulling && e.MapLookNow.X == 6240 - 186 - 360 - 300);
        e.MapMouseDown(10, 10);
        e.MapMouseMove(60, 60);
        e.MapShown(false);
        Check("...the window closes in the middle of one: over too", !e.MapPulling);
        e.MapShown(true);
        e.MapButton("me");
        g.Me = West;
        Frame(e, ref now);
        e.MapDrag(100000, -100000);
        Frame(e, ref now);
        Check("...to its south-west corner", e.MapLookNow.X == 0 && e.MapLookNow.Y == 0 && Shown(e, 10, 230) == Ground(e, Sea));
        e.MapClick(10, 230);
        Frame(e, ref now);
        Check("a click off the world's edge marks nothing", e.Target.Name == "Portal to Town Network" && e.MapStatusLine == "That is off the edge of the world.", e.MapStatusLine);
        e.MapDrag(-10000000, 10000000);
        Frame(e, ref now);
        Check("...and to its north-east corner", e.MapLookNow.X == LandData.WorldMeters && e.MapLookNow.Y == LandData.WorldMeters);
        e.MapButton("me");
        now += 7000;
        Frame(e, ref now);

        // the wheel
        e.MapZoom(1, 150, 120);
        Frame(e, ref now);
        Check("the wheel while it follows you: closer, you stay in the middle", e.MapLookNow.Mpp == 4 && e.MapLookNow.X == 6240 && e.MapFollows);
        e.MapZoom(-1, 30, 40);
        Frame(e, ref now);
        Check("...wherever the mouse is", e.MapLookNow.Mpp == 6 && e.MapLookNow.X == 6240);
        e.MapDrag(-1, 0);
        e.MapDrag(1, 0);
        Frame(e, ref now);
        double east = e.MapLookNow.East(50), north = e.MapLookNow.North(200);
        e.MapZoom(2, 50, 200);
        Frame(e, ref now);
        Check("once it doesn't follow you: the spot under the mouse stays under it", !e.MapFollows && Math.Abs(e.MapLookNow.Mpp - 6 / 2.25) < 1e-9 && Math.Abs(e.MapLookNow.East(50) - east) < 3
            && Math.Abs(e.MapLookNow.North(200) - north) < 3, (e.MapLookNow.East(50) - east) + " " + (e.MapLookNow.North(200) - north));
        e.MapZoom(-2, 50, 200);
        Frame(e, ref now);
        Check("...and back out again", Math.Abs(e.MapLookNow.East(50) - east) < 7 && Math.Abs(e.MapLookNow.Mpp - 6) < 1e-9);
        e.MapZoom(0, 50, 200);
        Check("a wheel that didn't turn: nothing", Frame(e, ref now) == null);
        e.MapButton("bogus");
        Check("a button there isn't: nothing", Frame(e, ref now) == null);

        // a click right after a pull, before a picture was made in between, lands where the mouse is now
        e.MapButton("me");
        Frame(e, ref now);
        e.MapDrag(-30, 0);                                           // the map moves 30 pixels west: the portal is at (120, 112) now
        g.Chat.Clear();
        e.Command("clear");
        e.MapClick(120, 112);
        Check("a click right after a pull hits what is under the mouse now", e.Target != null && e.Target.Name == "Portal to Town Network", e.Target == null ? "nothing" : e.Target.Name);
        Check("...and the picture made for it is handed to the window all the same", e.MapFrame(MapW, MapH, now) != null && e.MapFrame(MapW, MapH, now) == null);
        e.MapFiles.Dispose();

        // without the game's files a click on the land still marks, at no known height
        FakeGame g2; FakeDrawer d2;
        Engine e2 = MapEngine(out g2, out d2, mapWithout);
        e2.Settings.MapQuests = false;
        now = 1000;
        Frame(e2, ref now);
        e2.MapClick(130, 124);
        Check("the heights' table wasn't read: a click marks the spot, its height not known", e2.Target != null && e2.Target.Name == "Map mark" && !e2.Target.HasZ);
        e2.MapFiles.Dispose();
        FakeGame g3; FakeDrawer d3;
        Engine e3 = MapEngine(out g3, out d3, null);
        now = 1000;
        e3.MapClick(130, 124);
        Check("a click before any picture: nothing", e3.Target == null);
        Frame(e3, ref now);
        e3.MapClick(130, 124);
        Check("no files at all: the same", e3.Target != null && !e3.Target.HasZ && e3.Target.Pos.Z == 0);
        Check("nothing was typed for you", g.Typed.Count == 0 && g2.Typed.Count == 0 && g3.Typed.Count == 0);
    }

    /// <summary>A mark put on the picture by hand, to try the rule that picks one of several.</summary>
    static MapMark MarkAt(char icon, double px, double py, double radius, int rank)
    {
        MapMark m = new MapMark();
        m.Icon = icon;
        m.Px = (float)px;
        m.Py = (float)py;
        m.Radius = (float)radius;
        m.Rank = rank;
        m.Name = icon + " at " + px + "," + py;
        return m;
    }

    // ============================================================================================
    /// <summary>How far from you the map looks for NPCs with a quest and for NPCs and vendors.</summary>
    static void MapNearTests()
    {
        section = "map: how far it looks";
        FakeGame g; FakeDrawer d;
        Engine e = MapEngine(out g, out d, null);
        e.Command("map on");
        int now = 1000;
        Frame(e, ref now);
        Check("as it comes: ten kilometers", e.Settings.MapNear == 10000 && Settings.MapNearStart == 10000 && Settings.MapNearMost == 100000);

        // the small world's quest givers: Willa thirty meters off, a bear and Bea about six kilometers off
        e.MapZoom(-8, 150, 120);
        Frame(e, ref now);
        Check("ten kilometers takes in all three of the small world's givers", e.MapGiverCount == 3 && Marks(e, '.') == 3, MarkList(e));

        int changes = 0;
        e.Changed += delegate { changes++; };
        e.Command("map near 1000");
        Check("a change of it tells the window to draw the map anew", changes == 1, changes.ToString());
        Frame(e, ref now);
        Check("a kilometer: only the one next door, and it says so", e.MapGiverCount == 1 && Marks(e, '.') == 1 && Mark(e, '.', "Willa") != null
            && g.Last == "[WP] The map looks for NPCs with a quest, and for NPCs and vendors, within 1 km of you. Further off, nothing of either is drawn. "
            + "/wp map near <meters> changes it, /wp map near all looks as far as the world goes.", g.Last);

        g.Chat.Clear();
        e.Command("map near");
        Frame(e, ref now);
        Check("...asked with nothing after it: the same words, and nothing changes", e.Settings.MapNear == 1000 && g.Chat.Count == 1 && g.Last.StartsWith("[WP] The map looks for NPCs with a quest", StringComparison.Ordinal), AllOf(g));

        e.Command("map near all");
        Frame(e, ref now);
        Check("as far as the world goes: all three back, and it says what that costs", e.Settings.MapNear == 0 && e.MapGiverCount == 3 && Marks(e, '.') == 3
            && g.Last == "[WP] The map looks for NPCs with a quest, and for NPCs and vendors, as far as the world goes. That is every one of them on a map of the whole land: "
            + "a few hundred marks, all worked out anew every half minute. /wp map near <meters> looks closer to home.", g.Last);

        // the other words for it, what it refuses, and the most it takes
        foreach (string word in new string[] { "all", "world", "0", "off" })
        {
            e.Command("map near 2000");
            e.Command("map near " + word);
            Check("\"" + word + "\": as far as the world goes", e.Settings.MapNear == 0);
        }
        e.Command("map near 250000");
        Check("more than it takes: cut to a hundred kilometers", e.Settings.MapNear == 100000);
        g.Chat.Clear();
        e.Command("map near sideways");
        Check("a word that isn't a number: it says how, and leaves it alone", e.Settings.MapNear == 100000 && g.Chat.Count == 1
            && g.Last == "[WP] /wp map near <meters>: how far from you the map looks for NPCs and quests. /wp map near all: as far as the world goes.", AllOf(g));
        foreach (string below in new string[] { "-1", "-5", "-100000" })
        {
            g.Chat.Clear();
            e.Command("map near " + below);
            Check("\"" + below + "\" is no distance either: it says how, and leaves it alone", e.Settings.MapNear == 100000 && g.Chat.Count == 1
                && g.Last.StartsWith("[WP] /wp map near <meters>:", StringComparison.Ordinal), AllOf(g));
        }
        e.Command("map near 750");
        Check("under a kilometer is said in meters", e.Settings.MapNear == 750 && g.Last.StartsWith("[WP] The map looks for NPCs with a quest, and for NPCs and vendors, within 750 m of you.", StringComparison.Ordinal), g.Last);
        e.Command("map near 1500");
        Check("...and a part of one in kilometers", g.Last.StartsWith("[WP] The map looks for NPCs with a quest, and for NPCs and vendors, within 1.5 km of you.", StringComparison.Ordinal), g.Last);

        // what the status says
        e.Command("map near 2500");
        g.Chat.Clear();
        e.Command("map status");
        Check("the status says how far it looks", g.Chat.Count > 0 && g.Chat[0] == "[WP] Map: open, NPCs and quests within 2.5 km of you, every box ticked. Looking at the land, following you.", g.Chat[0]);
        e.Command("map places off");
        e.Command("map quests off");
        e.Command("map regions off");
        e.Command("map favorites off");
        g.Chat.Clear();
        e.Command("map status");
        Check("...and with every box of the map unticked, so", g.Chat.Count > 0 && g.Chat[0] == "[WP] Map: open, NPCs and quests within 2.5 km of you, every box unticked. Looking at the land, following you.", g.Chat[0]);
        e.Command("map places on");
        e.Command("map regions on");
        e.Command("map regions off");
        e.Command("map towns off");
        g.Chat.Clear();
        e.Command("map status");
        Check("...the boxes unticked, by their words", g.Chat.Count > 0 && g.Chat[0] == "[WP] Map: open, NPCs and quests within 2.5 km of you, the boxes for Quests, Towns, Regions and Favorites unticked. "
            + "Looking at the land, following you.", g.Chat[0]);
        e.Command("map places on");
        e.Command("map quests on");
        e.Command("map regions on");
        e.Command("map favorites on");
        e.Command("map near all");
        g.Chat.Clear();
        e.Command("map status");
        Check("...and when it looks as far as the world goes", g.Chat.Count > 0 && g.Chat[0] == "[WP] Map: open, NPCs and quests as far as the world goes, every box ticked. Looking at the land, following you.", g.Chat[0]);

        // walking out of the ring: the list is worked out anew where you now stand
        e.Command("map near 1000");
        Frame(e, ref now);
        Check("by the western town: the giver next door", e.MapGiverCount == 1 && Mark(e, '.', "Willa") != null, MarkList(e));
        int runs = e.MapGiverRuns;
        for (int i = 0; i < 5; i++) { e.Touch(); Frame(e, ref now); }
        Check("standing still: the list is not worked out again for every picture", e.MapGiverRuns == runs, e.MapGiverRuns + " of " + runs);
        g.Me = West.Offset(100, 0, 0);
        e.Touch();
        Frame(e, ref now);
        Check("a hundred meters' walk, a ring of a kilometer: still not", e.MapGiverRuns == runs, e.MapGiverRuns + " of " + runs);
        g.Me = West.Offset(400, 0, 0);
        e.Touch();
        Frame(e, ref now);
        Check("...four hundred, over a quarter of the ring: worked out anew", e.MapGiverRuns == runs + 1, e.MapGiverRuns + " of " + runs);
        // a step too short to work the list out again, but far enough to put a giver out of the ring: the picture leaves it off all the same
        g.Me = West.Offset(-950, 0, 0);                        // Willa, thirty meters east of the town, is 980 m off
        e.Touch();
        Frame(e, ref now);
        runs = e.MapGiverRuns;
        Check("a giver 980 m off, a ring of a kilometer: drawn", Mark(e, '.', "Willa") != null, MarkList(e));
        g.Me = West.Offset(-1080, 0, 0);                       // a hundred and thirty meters further: she is 1,110 m off now
        e.Touch();
        Frame(e, ref now);
        Check("...a short step further and she is out of the ring: off the picture, though the list was not worked out again",
            e.MapGiverRuns == runs && e.MapGiverCount == 1 && Mark(e, '.', "Willa") == null, e.MapGiverRuns + " of " + runs + " " + MarkList(e));

        g.Me = West;
        Frame(e, ref now);
        runs = e.MapGiverRuns;
        e.Command("map near 2000");
        Frame(e, ref now);
        Check("a change of how far it looks: worked out anew", e.MapGiverRuns == runs + 1, e.MapGiverRuns + " of " + runs);
        e.Command("map near 1000");
        Frame(e, ref now);
        g.Me = Bea;
        Frame(e, ref now);
        Check("...six kilometers east: worked out anew, and now it is the two that stand there", e.MapGiverCount == 2 && Mark(e, '.', "Bea") != null
            && Mark(e, '.', "Cave Bear") != null && Mark(e, '.', "Willa") == null, MarkList(e));
        g.Me = West;
        Frame(e, ref now);
        Check("...and back west again", e.MapGiverCount == 1 && Mark(e, '.', "Willa") != null, MarkList(e));

        // a dungeon you have open is never cut: its own landblock is drawn whole, however far off it is
        e.Command("Digger");                                   // in the Mine, about eleven kilometers from the western town
        Frame(e, ref now);
        e.MapButton("mark");
        Frame(e, ref now);
        Check("the Mine's map, from eleven kilometers away with a ring of one: its NPCs are still on it", e.MapBlock == 0x0102
            && Mark(e, 'N', "Digger") != null && (int)Geo.Distance(West, Digger) > 10000, MarkList(e) + " " + (int)Geo.Distance(West, Digger));
        e.MapButton("me");
        Frame(e, ref now);

        // ...and neither is a quest giver that stands in a dungeon: a world of its own, with one such giver in a cave
        FakeGame gh; FakeDrawer dh;
        Engine hermit = MapEngine(out gh, out dh, null);
        StringBuilder qt = new StringBuilder("# a giver in a cave | test\n");
        qt.Append("O\t1\tCave Hermit\n").Append(Spot(Inside(0x0101, 40, 40, 0), true, 1));
        qt.Append("Q\t1\tThe Hermit's Errand\tt\t0\t0\t0\t100 xp\t\n");
        qt.Append("S\tT\t0\t0\t\tTalk to the Cave Hermit\t@Well met\t1\n");
        hermit.SetQuests(QuestTable.Parse(new StringReader(qt.ToString())));
        hermit.Command("map near 1000");
        hermit.Command("map on");
        int hnow = 1000;
        Frame(hermit, ref hnow);
        hermit.MapZoom(-8, 150, 120);
        Frame(hermit, ref hnow);
        Check("a giver six kilometers off in a cave, with a ring of one kilometer: not even in the list", hermit.MapGiverCount == 0, MarkList(hermit));
        hermit.Command("map near all");
        Frame(hermit, ref hnow);
        // (a spot inside a dungeon is never drawn on the land's map, whatever the ring says: the land's map has the way in instead)
        Check("...in the list when the map looks as far as the world goes, though the land's map doesn't draw it", hermit.MapGiverCount == 1
            && Mark(hermit, '.', "Cave Hermit") == null, MarkList(hermit));
        hermit.Command("map near 1000");
        gh.Me = Inside(0x0101, 10, 10, 0);                     // walk into the cave: the map turns to it
        Frame(hermit, ref hnow);
        Check("...standing in the cave: its map, with its giver on it", hermit.MapBlock == 0x0101 && hermit.MapGiverCount == 1
            && (Mark(hermit, '!', "Cave Hermit") != null || Mark(hermit, '?', "Cave Hermit") != null), hermit.MapBlock.ToString("X4") + " " + MarkList(hermit));
        hermit.MapMouseDown(150, 120);                         // pull it, so it stops following you and stays on the cave
        hermit.MapMouseMove(170, 130);
        hermit.MapMouseUp(170, 130);
        gh.Me = West;                                          // ...then leave, six kilometers off, well out of the ring
        hermit.Touch();
        Frame(hermit, ref hnow);
        Check("...the cave's map still open from six kilometers away: its giver is still drawn", hermit.MapBlock == 0x0101 && !hermit.MapFollows
            && hermit.MapGiverCount == 1 && (Mark(hermit, '!', "Cave Hermit") != null || Mark(hermit, '?', "Cave Hermit") != null), hermit.MapBlock.ToString("X4") + " " + MarkList(hermit));
        hermit.MapButton("me");
        Frame(hermit, ref hnow);
        Check("...and back on you, nothing of it is left", hermit.MapBlock == 0 && hermit.MapGiverCount == 0, MarkList(hermit));
        hermit.MapFiles.Dispose();

        // a place NPC out of reach: the map leaves it off even when the picture is drawn over her
        e.Command("map near all");
        e.Command("Ida");                                      // thirteen kilometers off, on the isle
        e.MapButton("mark");                                   // the picture goes to the marker
        e.MapZoom(20, 150, 120);                               // and in as close as it goes, well under the four meters a pixel NPCs need
        Frame(e, ref now);
        Check("Ida on the isle, with no ring: on the map when the picture is over her", e.MapLookNow.Mpp <= Engine.MapNpcsFrom && Mark(e, 'N', "Ida") != null, MarkList(e));
        e.Command("map near 10000");
        Frame(e, ref now);
        Check("...and left off with ten kilometers, though the picture is still over her", Mark(e, 'N', "Ida") == null && Mark(e, 'M', "Ida") != null, MarkList(e));

        // no position to measure from: nothing is cut, in the list or on the picture
        e.MapButton("me");
        e.MapZoom(-20, 150, 120);                              // back to you and as far out as it goes, where the givers are dots
        e.Command("map near 1000");
        Frame(e, ref now);
        Check("a ring of a kilometer with your spot known: one giver, one dot", e.MapGiverCount == 1 && Marks(e, '.') == 1, MarkList(e));
        g.HavePlayer = false;
        e.Touch();
        Frame(e, ref now);
        Check("your spot unknown: the ring is off, every giver is worked out and drawn", e.MapGiverCount == 3 && Marks(e, '.') == 3, e.MapGiverCount + " " + MarkList(e));
        g.HavePlayer = true;
        e.Touch();
        Frame(e, ref now);
        Check("...and known again: back to the one", e.MapGiverCount == 1 && Marks(e, '.') == 1, MarkList(e));
        Check("nothing was typed for you", g.Typed.Count == 0);
        e.MapFiles.Dispose();
    }

    // ============================================================================================
    /// <summary>Which of several marks the mouse is on, and what the mouse makes of a click and of a pull.</summary>
    static void MapPickTests()
    {
        section = "map: which mark the mouse is on";
        FakeGame g; FakeDrawer d;
        Engine e = MapEngine(out g, out d, mapWith);
        e.Settings.MapQuests = false;
        PlacesOn(e.Settings, false);                         // (you alone on the picture, so the mouse has one mark to be on)
        int now = 1000;
        Frame(e, ref now);
        List<MapMark> marks = e.MapMarks;                    // (put there by hand: no frame until they have been tried)

        // a mark a click acts on comes before one that only says what it is: you, the marker's ring, the ring of its next stop
        bool tellsLose = true;
        string lost = "";
        foreach (char tells in new char[] { 'A', 'M', 'W' })
        {
            marks.Clear();
            marks.Add(MarkAt(tells, 100, 100, 8, 50));       // over it and higher in rank, but it only says what it is
            marks.Add(MarkAt('N', 100, 100, 5, 1));
            MapMark got = e.MapMarkAt(100, 100);
            if (got == null || got.Icon != 'N') { tellsLose = false; lost += tells + "->" + (got == null ? "none" : got.Icon.ToString()) + " "; }
        }
        Check("a mark that only says what it is (you, the marker, its next stop) loses to one a click acts on, over it", tellsLose, lost);

        marks.Clear();
        marks.Add(MarkAt('A', 100, 100, 8, 50));
        marks.Add(MarkAt('M', 100, 100, 5, 1));
        MapMark two = e.MapMarkAt(100, 100);
        Check("...and between two of those, the one higher in rank", two != null && two.Icon == 'A', two == null ? "none" : two.Icon.ToString());

        // of two a click acts on (1.17): the one whose middle is nearer; of two about as near, the one drawn on top
        marks.Clear();
        marks.Add(MarkAt('N', 104, 100, 6, 1));              // nearer the mouse
        marks.Add(MarkAt('!', 100, 100, 6, 9));              // further off, but drawn on top
        MapMark top = e.MapMarkAt(105, 100);
        Check("of two marks a click acts on, both under the mouse: the one whose middle is nearer, though the other is drawn on top", top != null && top.Icon == 'N',
            top == null ? "none" : top.Icon + " " + top.Rank);
        MapMark even = e.MapMarkAt(102, 100);
        Check("...of two about as near (two pixels or less between), the one drawn on top", even != null && even.Icon == '!' && Engine.MapHitSame == 2.0,
            even == null ? "none" : even.Icon.ToString());
        marks.Clear();
        marks.Add(MarkAt('N', 103, 100, 6, 1));
        marks.Add(MarkAt('!', 100, 100, 6, 9));
        MapMark edge2 = e.MapMarkAt(104, 100);
        Check("...three pixels nearer is nearer", edge2 != null && edge2.Icon == 'N', edge2 == null ? "none" : edge2.Icon.ToString());
        marks.Clear();
        marks.Add(MarkAt('N', 104, 100, 6, 3));
        marks.Add(MarkAt('!', 100, 100, 6, 3));
        MapMark near = e.MapMarkAt(105, 100);
        Check("...and of two of one rank, the nearer", near != null && near.Icon == 'N', near == null ? "none" : near.Icon.ToString());

        // on a mark beats next to one
        marks.Clear();
        marks.Add(MarkAt('N', 104, 100, 6, 1));              // the mouse is on it, four pixels from its middle
        marks.Add(MarkAt('!', 101, 100, 0.5, 9));            // the mouse is a pixel off it: near, but not on
        MapMark on = e.MapMarkAt(100, 100);
        Check("a mark the mouse is on beats one it is only next to, whatever the rank", on != null && on.Icon == 'N', on == null ? "none" : on.Icon.ToString());
        marks.Clear();
        marks.Add(MarkAt('!', 101, 100, 0.5, 9));
        marks.Add(MarkAt('N', 104, 100, 6, 1));
        on = e.MapMarkAt(100, 100);
        Check("...whichever of them was drawn first", on != null && on.Icon == 'N', on == null ? "none" : on.Icon.ToString());

        // within three pixels of a mark still counts as next to it, further off is nothing
        marks.Clear();
        marks.Add(MarkAt('N', 108, 100, 5, 1));
        Check("three pixels outside a mark: still next to it; four: nothing", e.MapMarkAt(100, 100) != null && e.MapMarkAt(99, 100) == null && e.MapMarkAt(108, 100) != null
            && e.MapMarkAt(120, 100) == null, e.MapMarkAt(99, 100) == null ? "nothing" : "something");
        marks.Clear();
        Check("no marks at all: nothing", e.MapMarkAt(100, 100) == null);

        // the mouse: what it is over, as the window tells it
        section = "map: the mouse over the picture";
        Frame(e, ref now);
        MapMark me = Mark(e, 'A', null);
        Check("the arrowhead for you is on the picture", me != null && At(me, 150, 120));
        e.MapMouseMove((int)me.Px, (int)me.Py);
        Frame(e, ref now);
        Check("the mouse over it: that is the mark it is on", e.MapHovered != null && e.MapHovered.Icon == 'A', e.MapHovered == null ? "none" : e.MapHovered.Icon.ToString());
        e.MapMouseMove(5, 5);
        Frame(e, ref now);
        Check("...away from it: none", e.MapHovered == null);
        e.MapMouseMove((int)me.Px, (int)me.Py);
        Frame(e, ref now);
        Check("...back on it", e.MapHovered != null);
        e.MapMouseMove(-3, 40);
        Frame(e, ref now);
        Check("the mouse off the picture to the west: it is over nothing", e.MapHovered == null);
        e.MapMouseMove((int)me.Px, (int)me.Py);
        Frame(e, ref now);
        e.MapMouseMove(MapW + 5, 40);
        Frame(e, ref now);
        Check("...and off it to the east, or below it", e.MapHovered == null);

        // a pull: nothing is lit while the picture moves under the mouse, and letting go is no click
        e.MapMouseMove((int)me.Px, (int)me.Py);
        Frame(e, ref now);
        e.MapMouseDown((int)me.Px, (int)me.Py);
        Frame(e, ref now);
        Check("the button down on a mark: still lit, not a pull yet", e.MapHovered != null && !e.MapPulling);
        // (a short pull: the mark comes along with the picture, so it still lies under the pixel the mouse was over)
        e.MapMouseMove((int)me.Px + 6, (int)me.Py);
        Frame(e, ref now);
        Check("...pulled: nothing is lit while the picture moves, near the mark though the mouse is", e.MapPulling && e.MapHovered == null && At(Mark(e, 'A', null), me.Px + 6, me.Py),
            e.MapHovered == null ? "nothing" : "something");
        Place before = e.Target;
        g.Chat.Clear();
        e.MapMouseUp((int)me.Px + 20, (int)me.Py + 15);
        Check("letting go at the end of a pull is no click: nothing new is marked, nothing is said", ReferenceEquals(e.Target, before) && g.Chat.Count == 0, AllOf(g));
        e.MapMouseDown(60, 60);
        e.MapMouseMove(140, 120);
        e.MapMouseMove(61, 61);
        e.MapMouseUp(61, 61);
        Check("...nor is letting go at the end of a pull that came back to where it began", ReferenceEquals(e.Target, before) && g.Chat.Count == 0, AllOf(g));
        e.MapMouseDown(60, 60);
        e.MapMouseUp(60, 60);
        Check("...while the button down and up on one spot is a click, which marks that spot", e.Target != null && !ReferenceEquals(e.Target, before) && e.Target.Name == "Map mark"
            && g.Chat.Count == 1, AllOf(g));

        // the mouse a pixel beyond the picture's edge, with a mark at the edge: off the picture, so nothing is lit
        Frame(e, ref now);
        MapMark where = Mark(e, 'A', null);
        int by = where != null ? MapW - 3 - (int)where.Px : 0;    // pull the picture so that you stand three pixels from its east edge
        e.MapMouseDown(10, 10);
        e.MapMouseMove(10 + by, 10);
        e.MapMouseUp(10 + by, 10);
        Frame(e, ref now);
        MapMark edge = Mark(e, 'A', null);
        bool atEdge = edge != null && edge.Px > MapW - 6 && edge.Px < MapW;
        if (atEdge)
        {
            e.MapMouseMove((int)edge.Px, (int)edge.Py);
            Frame(e, ref now);
            Check("a mark at the picture's east edge: the mouse on it lights it", e.MapHovered != null);
            e.MapMouseMove(MapW + 1, (int)edge.Py);
            Frame(e, ref now);
            Check("...a pixel past the edge is off the picture: nothing is lit, near the mark though the mouse is", e.MapHovered == null);
            e.MapMouseMove((int)edge.Px, MapH + 1);
            Frame(e, ref now);
            Check("...and so is a pixel below it", e.MapHovered == null);
        }
        else Check("the picture pulls so that you stand at its east edge", false, edge == null ? "no mark for you" : edge.Px.ToString());
        e.MapFiles.Dispose();
        Check("nothing was typed for you", g.Typed.Count == 0);
    }

    // ============================================================================================
    static void MapDungeonViewTests()
    {
        section = "map: in a dungeon";
        FakeGame g; FakeDrawer d;
        Engine e = MapEngine(out g, out d, mapWith);
        e.Settings.MapQuests = false;
        int now = 1000;
        Frame(e, ref now);
        g.Me = HubDrop;                                              // the Town Network, at (70, -80), on its upper floor
        int[] px = Frame(e, ref now);
        Check("you step into a dungeon: its map, you in the middle, 40 cm a pixel", px != null && e.MapBlock == 7 && e.MapFollows && e.MapLookNow.Mpp == 0.4 && Math.Abs(e.MapLookNow.X - 70) < 0.21
            && Math.Abs(e.MapLookNow.Y + 80) < 0.21 && At(Mark(e, 'A', null), 150, 120) && Mark(e, 'A', null).Info == "", e.MapLookNow.X + " " + e.MapLookNow.Y);
        Check("...the level you are on, the upper of two", e.MapLevelNow == 1 && e.MapStatusLine == "Town Network, level 2 of 2.", e.MapStatusLine);
        Check("...its floor under you, bare vellum past its rooms", Shown(e, 140, 100) == Wash && Shown(e, 150, 150) == Wash && Shown(e, 20, 120) == Vellum && Shown(e, 150, 230) == Vellum,
            Hex(Shown(e, 140, 100)) + " " + Hex(Shown(e, 150, 150)));
        MapMark toEast = Mark(e, 'P', "Portal to Eastwick"), toWest = Mark(e, 'P', "Portal to Westham");
        Check("...the portals the table knows there, each by its own name", toEast != null && At(toEast, 150 + (53 - 70) / 0.4, 120 - 40 / 0.4) && toEast.Label && !toEast.Faded && toEast.Info == "portal"
            && At(toWest, 150 + (53 - 70) / 0.4, 120 - 50 / 0.4) && e.MapMarks.Count == 4, MarkList(e));
        e.MapZoom(-1, 150, 120);
        Frame(e, ref now);
        toWest = Mark(e, 'P', "Portal to Westham");
        Check("the wheel: further out, more of it", Math.Abs(e.MapLookNow.Mpp - 0.6) < 1e-9 && toWest != null && Mark(e, 'P', "Portal to Isle") != null && Marks(e, 'P') == 3, MarkList(e));

        // levels
        e.MapButton("up");
        Frame(e, ref now);
        Check("the Up button from the top level: all levels at once", e.MapLevelNow == -1 && e.MapStatusLine == "All 2 levels.", e.MapStatusLine);
        now += 7000;
        Frame(e, ref now);
        Check("...the line under the map says so", e.MapStatusLine == "Town Network, all 2 levels.", e.MapStatusLine);
        e.MapButton("up");
        Frame(e, ref now);
        Check("...Up again: still all", e.MapLevelNow == -1);
        e.MapButton("down");
        Frame(e, ref now);
        Check("Down: the top level", e.MapLevelNow == 1 && e.MapStatusLine == "Level 2 of 2 (counted from the lowest)." && !Mark(e, 'P', "Portal to Westham").Faded, e.MapStatusLine);
        e.MapButton("down");
        Frame(e, ref now);
        Check("Down: the level below; what is on the level above is faint", e.MapLevelNow == 0 && e.MapStatusLine == "Level 1 of 2 (counted from the lowest)." && Mark(e, 'P', "Portal to Westham").Faded,
            e.MapStatusLine);
        Check("...its floors faint, the lower rooms washed in", Shown(e, 140, 100) == DungeonPainter.Faint && Shown(e, 150 - 25, 120 + 50) == Wash, Hex(Shown(e, 140, 100)) + " " + Hex(Shown(e, 125, 170)));
        e.MapButton("down");
        Frame(e, ref now);
        Check("Down at the bottom: stays", e.MapLevelNow == 0);
        e.Command("map up");
        Check("/wp map up says where it got to", g.Last == "[WP] Level 2 of 2 (counted from the lowest).", g.Last);
        e.MapButton("me");
        Frame(e, ref now);
        Check("the Me button: your own level again", e.MapLevelNow == 1);
        g.Me = new AcPos(0x00070138, 50, -110, -6);
        Frame(e, ref now);
        Check("you go down the stairs: the lower level, by where you stand", e.MapLevelNow == 0 && e.MapFollows);
        now += 7000;
        Frame(e, ref now);
        Check("...and the line says so", e.MapStatusLine == "Town Network, level 1 of 2.", e.MapStatusLine);
        g.Me = HubDrop;
        Frame(e, ref now);

        // clicks
        g.Chat.Clear();
        e.MapClick(150 + 50, 120);                                   // 30 m east of you at 60 cm a pixel: in the room around (100, -80)
        Check("a click on a floor marks the spot: the room it is in, at the floor's height", e.Target != null && e.Target.Name == "Map mark" && e.Target.HasZ && e.Target.Pos.Indoors
            && e.Target.Pos.Block == 7 && Math.Abs(e.Target.Pos.X - e.MapLookNow.East(200.5)) < 0.01 && Math.Abs(e.Target.Pos.Y - e.MapLookNow.North(120.5)) < 0.01
            && Math.Abs(e.Target.Pos.X - 100.4) < 0.4 && Math.Abs(e.Target.Pos.Y + 80.4) < 0.4 && e.Target.Pos.Z == 0
            && (e.Target.Pos.Cell & 0xFFFF) == 0x0100 + 6 * 8 + 1 && g.Last == "[WP] Marked Map mark inside Town Network.", e.Target == null ? "none" : e.Target.Pos.Cell.ToString("X8") + " " + g.Last);
        Frame(e, ref now);
        Check("...the marker's ring on it", At(Mark(e, 'M', "Map mark"), 200.5, 120.5));
        e.MapClick(150, 5);                                          // 69 m north: past the last row of rooms
        Frame(e, ref now);
        Check("a click where no floor is marks nothing", e.Target.Pos.X > 100 && e.MapStatusLine == "No floor there to stand on.", e.MapStatusLine);
        now += 7000;
        e.MapClick((int)Mark(e, 'P', "Portal to Eastwick").Px, (int)Mark(e, 'P', "Portal to Eastwick").Py);
        Check("a click on a portal in there marks the portal", e.Target.Kind == PlaceKind.Portal && e.Target.Name == "Portal to Eastwick");
        e.MapButton("down");
        e.MapButton("down");
        Frame(e, ref now);
        e.MapClick(150 + 50, 120);
        Check("looking at the lower level: a click where only the upper has a floor marks nothing", e.Target.Name == "Portal to Eastwick");
        e.MapClick(150 - 33, 120 + 50);                              // (50.3, -110.3): the lower room
        Check("...a click on a lower room marks it, at its height", e.Target.Name == "Map mark" && e.Target.Pos.Z == -6 && (e.Target.Pos.Cell & 0xFFFF) == 0x0100 + 56, e.Target.Pos.Cell.ToString("X8"));
        e.MapButton("up");
        e.MapButton("up");
        Frame(e, ref now);
        MapMark low = Mark(e, 'M', null);
        Check("with all levels shown the marker's ring isn't faint; on the upper level alone it is", low != null && !low.Faded);
        e.MapButton("down");
        Frame(e, ref now);
        Check("...", Mark(e, 'M', null).Faded && e.MapLevelNow == 1);
        e.Command("clear");
        e.MapButton("me");

        // pulled past its rooms
        e.MapDrag(-100000, 100000);
        Frame(e, ref now);
        DungeonMap tn = e.MapFiles.Dungeon(7);
        Check("a dungeon's map is pulled no further than a little past its rooms: to the north-east", Math.Abs(e.MapLookNow.X - (tn.MaxX + 20)) < 0.7 && Math.Abs(e.MapLookNow.Y - (tn.MaxY + 20)) < 0.7
            && tn.MaxX == 112 && tn.MaxY == -15, e.MapLookNow.X + " " + e.MapLookNow.Y);
        e.MapDrag(100000, -100000);
        Frame(e, ref now);
        Check("...and to the south-west", Math.Abs(e.MapLookNow.X - (tn.MinX - 20)) < 0.7 && Math.Abs(e.MapLookNow.Y - (tn.MinY - 20)) < 0.7 && tn.MinX == 35 && tn.MinY == -115,
            e.MapLookNow.X + " " + e.MapLookNow.Y);
        e.MapButton("me");
        e.MapZoom(-20, 150, 120);
        Frame(e, ref now);
        Check("as far out as a dungeon's map goes, and as close", e.MapLookNow.Mpp == Engine.MapInFar && Engine.MapInFar == 2.5);
        e.MapZoom(40, 150, 120);
        Frame(e, ref now);
        Check("...", e.MapLookNow.Mpp == Engine.MapInNear && Engine.MapInNear == 0.04);
        e.MapZoom(-6, 150, 120);

        // back out on the land: its own zoom is as it was
        g.Me = West;
        Frame(e, ref now);
        Check("out on the land again: the land's map at the land's zoom", e.MapBlock == 0 && e.MapLookNow.Mpp == 6 && e.MapLookNow.X == 6240 && e.MapLevelNow == -1);
        g.Me = HubDrop;
        Frame(e, ref now);
        Check("...and in again: the dungeon's", e.MapBlock == 7 && Math.Abs(e.MapLookNow.Mpp - 0.04 * Math.Pow(1.5, 6)) < 1e-9);

        // other landblocks
        g.Me = new AcPos(0x40300102, 50, 60, 4);
        now += 7000;
        Frame(e, ref now);
        Check("a cellar under Eastwick: its own map", e.MapBlock == 0x4030 && e.MapStatusLine == "Below ground." && Marks(e, 'A') == 1 && e.MapMarks.Count == 1, e.MapStatusLine + MarkList(e));
        g.Me = new AcPos(0x40300100, 50, 60, 10);
        Frame(e, ref now);
        Check("the house over it, a room the land shows from: the land's map, you where the house stands", e.MapBlock == 0 && e.MapLookNow.X == 0x40 * 192 + 48 && Mark(e, 'A', null).Info == "63.3S 50.5W"
            && Mark(e, 'T', "Eastwick") != null, e.MapLookNow.X.ToString());
        g.Me = new AcPos(0x01500100, 5, 5, 0);
        Frame(e, ref now);
        Check("a dungeon nobody has a name for", e.MapBlock == 0x0150 && e.MapStatusLine == "Dungeon." && Mark(e, 'P', "Odd Exit") != null, e.MapStatusLine);
        g.Me = new AcPos(0x01030100, 5, 5, 0);
        Frame(e, ref now);
        Check("a dungeon the file has no rooms for: said so; what the table knows there is still marked", e.MapBlock == 0x0103 && e.MapStatusLine == "Deep: no rooms on record."
            && Mark(e, 'N', "Lurker") != null && Others(new MapCanvasOf(e).Canvas, Vellum) > 0, e.MapStatusLine);
        g.Chat.Clear();
        e.Command("map status");
        Check("the status in a dungeon", g.Chat[0] == "[WP] Map: closed, NPCs and quests within 10 km of you, the box for Quests unticked. Looking at the dungeon in landblock 0103, following you.", g.Chat[0]);
        g.Me = MineIn;
        Frame(e, ref now);
        g.Chat.Clear();
        e.Command("map status");
        Check("...with its rooms counted, and a shapes' file that didn't read", g.Chat.Count == 4
            && g.Chat[2] == "[WP] Map: this dungeon has 13 rooms on 1 level: 10 drawn from their shapes, 3 as plain squares."
            && g.Chat[3].StartsWith("[WP] Map: a rooms' shapes file didn't read whole (0x0D000", StringComparison.Ordinal) && g.Chat[3].EndsWith("/wp map check tries them all."), AllOf(g));
        e.MapFiles.Dispose();

        // without the second file: squares
        FakeGame g2; FakeDrawer d2;
        Engine e2 = MapEngine(out g2, out d2, mapWithout);
        e2.Settings.MapQuests = false;
        g2.Me = HubDrop;
        now = 1000;
        Frame(e2, ref now);
        Check("without the second file: the rooms as squares, and the line under the map says why", e2.MapBlock == 7 && Shown(e2, 140, 100) == DungeonPainter.Square
            && e2.MapStatusLine == "Town Network, level 2 of 2. Rooms as plain squares (no client_portal.dat).", e2.MapStatusLine + " " + Hex(Shown(e2, 140, 100)));
        e2.MapClick(150 + 50, 120);
        Check("...a click on one marks it", e2.Target != null && e2.Target.Pos.Block == 7 && e2.Target.HasZ);
        e2.MapFiles.Dispose();

        // without any file: the place table says which map
        FakeGame g3; FakeDrawer d3;
        Engine e3 = MapEngine(out g3, out d3, null);
        e3.Settings.MapQuests = false;
        g3.Me = HubDrop;
        now = 1000;
        Frame(e3, ref now);
        Check("without the files: the dungeon's own map by the place table's word, bare, with what the table knows there", e3.MapBlock == 7 && Mark(e3, 'P', "Portal to Eastwick") != null
            && e3.MapStatusLine == "Town Network: no rooms drawn, the game's files weren't found (/wp map dats)." && Shown(e3, 140, 100) == Vellum, e3.MapStatusLine);
        e3.MapClick(100, 100);
        Frame(e3, ref now);
        Check("...a click marks nothing there", e3.Target == null && e3.MapStatusLine == "No floor there to stand on.");
        g3.Me = new AcPos(0x40300100, 50, 60, 10);
        Frame(e3, ref now);
        Check("...a house on the land: the land's map", e3.MapBlock == 0);
        Check("nothing was typed for you", g.Typed.Count == 0 && g2.Typed.Count == 0 && g3.Typed.Count == 0);
    }

    /// <summary>The engine's last picture as a canvas, to count its colors.</summary>
    sealed class MapCanvasOf
    {
        public readonly MapCanvas Canvas;
        public MapCanvasOf(Engine e)
        {
            Canvas = new MapCanvas(e.MapWidth, e.MapHeight);
            Array.Copy(e.MapPicture, Canvas.Px, Canvas.Px.Length);
        }
    }

    // ============================================================================================
    static void MapSessionTests()
    {
        section = "map: a session";
        byte[] cellBefore = File.ReadAllBytes(Path.Combine(mapWith, MapSource.CellName)), portalBefore = File.ReadAllBytes(Path.Combine(mapWith, MapSource.PortalName));
        DateTime cellTime = File.GetLastWriteTimeUtc(Path.Combine(mapWith, MapSource.CellName));
        FakeGame g; FakeDrawer d;
        Engine e = MapEngine(out g, out d, mapWith);
        int now = 1000, pictures = 0;
        uint seed = 99;
        bool calm = true;
        string what = "";
        AcPos[] spots = { West, East, Bea, HubDrop, MineIn, new AcPos(0x40300102, 50, 60, 4), new AcPos(0x40300100, 50, 60, 10), new AcPos(0x01500100, 5, 5, 0), new AcPos(0x01030100, 5, 5, 0),
                          BearsNear, Isle, Islet, new AcPos(0x7F7F0019, 100, 100, 10), new AcPos(0x00070139, 50, -110, -6) };
        string[] commands = { "map", "map on", "map off", "map me", "map mark", "map in", "map out", "map up", "map down", "map quests off", "map quests on", "map places off", "map places on",
                              "map status", "map check", "Bea", "Digger", "Mine", "clear", "quest Bear Fang for Bea", "quest next", "quest clear", "quest Digger: Miner's Pick", "save Spot", "here",
                              "status", "map dats", "map help" };
        try
        {
            for (int i = 0; i < 3000; i++)
            {
                seed = seed * 1664525u + 1013904223u;
                int pick = (int)((seed >> 8) % 20), a = (int)((seed >> 13) % 400) - 50, b = (int)((seed >> 22) % 340) - 50;
                switch (pick)
                {
                    case 0: g.Me = spots[(seed >> 16) % spots.Length]; what = "move"; break;
                    case 1: g.Me = g.Me.Offset(a % 30, b % 30, 0); what = "step"; break;
                    case 2: what = commands[(seed >> 16) % commands.Length]; e.Command(what); break;
                    case 3: e.MapMouseDown(a, b); what = "down"; break;
                    case 4: e.MapMouseUp(a, b); what = "up"; break;
                    case 5: case 6: e.MapMouseMove(a, b); what = "mouse"; break;
                    case 7: e.MapZoom((int)(seed >> 16) % 5 - 2, a, b); what = "wheel"; break;
                    case 8: e.MapClick(a, b); what = "click"; break;
                    case 9: g.Heading = (seed >> 10) % 360; what = "turn"; break;
                    case 10: g.HavePlayer = (seed & 0x10000) != 0; what = "player"; break;
                    case 11: if ((seed & 0x30000) == 0) e.PortalEnter(); else e.PortalExit(); what = "portal"; break;
                    case 12: e.MapMouseLost(); what = "lost"; break;
                    case 13: e.MapShown((seed & 0x10000) != 0); what = "shown"; break;
                    case 14: g.MyLevel = 1 + (int)((seed >> 16) % 200); what = "level"; break;
                    case 15: if ((seed & 0x70000) == 0) { e.Logoff(); e.RestoreTarget(); } what = "relog"; break;
                    default: what = "frame"; break;
                }
                now += 16 + (int)((seed >> 4) % 3000);
                e.Tick(now);
                int w = 96 + (int)((seed >> 9) % 3) * 120, h = 96 + (int)((seed >> 11) % 3) * 90;
                int[] px = e.MapFrame(w, h, now);
                if (px != null)
                {
                    pictures++;
                    if (px.Length != w * h || !AllSolid(px)) { calm = false; what += ": a picture that isn't whole"; break; }
                }
                if (e.MapStatusLine == null || e.MapStatusLine.Length == 0) { calm = false; what += ": no line under the map"; break; }
            }
        }
        catch (Exception ex) { calm = false; what += ": " + ex; }
        Check("three thousand things done to the map in any order, a picture after each: whole pictures, a line under each, no error", calm && pictures > 800, what + " (" + pictures + " pictures)");
        e.MapFiles.Dispose();
        Check("the game was sent nothing", g.Typed.Count == 0);
        Check("the game's two files are as they were, to the byte and the time written, and nothing was put beside them", SameBytes(File.ReadAllBytes(Path.Combine(mapWith, MapSource.CellName)), cellBefore)
            && SameBytes(File.ReadAllBytes(Path.Combine(mapWith, MapSource.PortalName)), portalBefore) && File.GetLastWriteTimeUtc(Path.Combine(mapWith, MapSource.CellName)) == cellTime
            && Directory.GetFiles(mapWith).Length == 2 && Directory.GetFiles(mapWithout).Length == 1);
    }

    // ============================================================================================
    // 1.17: the atlas look (Mattekar's): the page, its pictures, the regions, the symbols, the ground moved along

    static MapArt TheArt()
    {
        using (FileStream f = File.OpenRead(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(mapFontPath)), "mapart.bin.gz"))) return MapArt.LoadGzip(f);
    }

    /// <summary>Is each channel of px between the ground's and the ground taken by the page's fibre at its strongest?</summary>
    static bool UnderFibre(int px, int ground)
    {
        for (int shift = 16; shift >= 0; shift -= 8)
        {
            int g = (ground >> shift) & 255, r = (MapAtlas.Rule >> shift) & 255, v = (px >> shift) & 255;
            int far = g + (int)Math.Round((r - g) * MapAtlas.FibreStrength);
            if (v < Math.Min(g, far) - 1 || v > Math.Max(g, far) + 1) return false;
        }
        return true;
    }

    static void MapAtlasTests()
    {
        section = "map: the page (1.17)";
        // ---- the grade
        Check("the wash: Mattekar's 0.88 close in, 0.76 far out, between them between", MapAtlas.WashAt(1) == 0.88f && MapAtlas.WashAt(6) == 0.88f && MapAtlas.WashAt(12) == 0.76f
            && MapAtlas.WashAt(160) == 0.76f && Math.Abs(MapAtlas.WashAt(9) - 0.82f) < 1e-6);
        Check("a color as light as the paper level or lighter is the bare page", MapAtlas.GradeOne(0xFFFFFF, 0.88f) == MapAtlas.Vellum && MapAtlas.GradeOne(0xCDCDCD, 0.88f) == MapAtlas.Vellum
            && MapAtlas.GradeOne(0xF3F7F9, 0.76f) == MapAtlas.Vellum && MapAtlas.PaperLevel == 205f && MapAtlas.Vellum == 0xE6DAC0);
        Check("ink (dark) takes none of the wash: the page times its share of the paper level", MapAtlas.WashOf(20, 20, 20, 0.88f) == 1f && MapAtlas.GradeChannel(41, 230, 1f) == 46
            && MapAtlas.GradeOne(0x1E1E1E, 0.88f) == ((34 << 16) | (32 << 8) | 28));
        Check("...a light color all of it, and one between, part of it", MapAtlas.WashOf(200, 200, 200, 0.88f) == 0.88f && MapAtlas.WashOf(60, 60, 60, 0.88f) < 1f && MapAtlas.WashOf(60, 60, 60, 0.88f) > 0.88f
            && MapAtlas.GradeChannel(102, 230, 0.88f) == (int)Math.Round(230 * (1 + (102 / 205f - 1) * 0.88f)));
        MapCanvas grid = new MapCanvas(64, 64);
        for (int i = 0; i < grid.Px.Length; i++)
            grid.Px[i] = (i * 2654435761u % 256 == 0 ? 0x40000000 : unchecked((int)0xFF000000)) | (((i * 37) & 255) << 16) | (((i * 101) & 255) << 8) | ((i * 7 + 13) & 255);
        int[] before = (int[])grid.Px.Clone();
        MapAtlas.Grade(grid, 0.82f);
        bool asOne = true;
        for (int i = 0; i < grid.Px.Length; i++)
            if ((grid.Px[i] & 0xFFFFFF) != MapAtlas.GradeOne(before[i], 0.82f) || (grid.Px[i] >> 24) != (before[i] >> 24)) { asOne = false; break; }
        Check("a picture graded: every pixel as one color graded alone (its alpha kept)", asOne);

        // ---- the pictures
        MapArt art = TheArt();
        Check("the map's pictures: thirteen, Mattekar's symbols (the landmark's since 1.19), its rose, the page's fibre and edge", art.Count == 13 && art.Get("symbol_city").W == 48
            && art.Get("symbol_city").Channels == 4 && art.Get("symbol_landmark").W == 48 && art.Get("symbol_landmark").Channels == 4
            && art.Get("rose_ink").Channels == 1 && art.Get("fibre").W == 192 && art.Get("edge").H == 200 && art.Get("nothing") == null);
        MapArt.Picture portal = art.Get("symbol_portal");
        int[] same = art.Symbol("symbol_portal", 48);
        bool exact = true;
        for (int i = 0; i < 48 * 48 && exact; i++)
        {
            int a = portal.Data[i * 4 + 3], want = (a << 24) | ((portal.Data[i * 4] * a + 127) / 255 << 16) | ((portal.Data[i * 4 + 1] * a + 127) / 255 << 8) | ((portal.Data[i * 4 + 2] * a + 127) / 255);
            int got = same[i];
            if (Math.Abs(((got >> 24) & 255) - a) > 0 || !Close(got, want, 1)) exact = false;
        }
        Check("a symbol at its own size: each pixel its color times its coverage, and its coverage", exact);
        int[] half = art.Symbol("symbol_portal", 24);
        bool means = true;
        for (int y = 0; y < 24 && means; y += 5)
            for (int x = 0; x < 24; x += 5)
            {
                int a = 0, r = 0;
                for (int k = 0; k < 4; k++)
                {
                    int at = ((y * 2 + (k >> 1)) * 48 + x * 2 + (k & 1)) * 4;
                    a += portal.Data[at + 3];
                    r += portal.Data[at] * portal.Data[at + 3];
                }
                int got = half[y * 24 + x];
                if (Math.Abs(((got >> 24) & 255) - (a + 2) / 4) > 1 || Math.Abs(((got >> 16) & 255) - (int)Math.Round(r / 255.0 / 4)) > 1) { means = false; break; }
            }
        Check("...at half its size: each pixel the mean of the four under it", means);
        Check("...made once for each size, between 1 and 96 pixels; none of a picture that is no symbol", ReferenceEquals(art.Symbol("symbol_portal", 24), half) && art.Symbol("symbol_portal", 0).Length == 1
            && art.Symbol("symbol_portal", 500).Length == 96 * 96 && art.Symbol("fibre", 10) == null && art.Symbol("nope", 10) == null);
        int mh;
        byte[] rose = art.Mask("rose_ink", 56, out mh);
        Check("a picture of one channel made smaller, its height in keeping", rose != null && mh == (56 * 117 + 56) / 112 && mh == 59 && rose.Length == 56 * mh && ReferenceEquals(art.Mask("rose_ink", 56, out mh), rose)
            && art.Mask("symbol_city", 10, out mh) == null && art.Mask("nope", 10, out mh) == null && art.Mask("rose_ink", 0, out mh) == null,
            (rose == null ? "none" : rose.Length.ToString()) + " " + mh);
        Check("not the map's pictures", Throws<FormatException>(delegate { MapArt.Parse(null); }) && Throws<FormatException>(delegate { MapArt.Parse(new byte[] { 1, 2, 3, 4, 5 }); })
            && Throws<FormatException>(delegate { MapArt.Parse(new byte[] { (byte)'W', (byte)'M', (byte)'A', (byte)'1', 1, 1, (byte)'x', 2, 0, 2, 0, 1, 9, 9 }); })
            && Throws<FormatException>(delegate { MapArt.Parse(new byte[] { (byte)'W', (byte)'M', (byte)'A', (byte)'1', 1, 1, (byte)'x', 1, 0, 1, 0, 3, 9, 9, 9 }); })
            && Throws<FormatException>(delegate { MapArt.Parse(new byte[] { (byte)'W', (byte)'M', (byte)'A', (byte)'2', 1, 1, (byte)'x', 1, 0, 1, 0, 1, 9 }); })
            && Throws<FormatException>(delegate { MapArt.Parse(new byte[] { (byte)'W', (byte)'M', (byte)'A', (byte)'1', 2, 1, (byte)'x', 1, 0, 1, 0, 1, 9 }); })
            && MapArt.Parse(new byte[] { (byte)'W', (byte)'M', (byte)'A', (byte)'1', 1, 1, (byte)'x', 1, 0, 1, 0, 1, 9 }).Get("x").Data[0] == 9);

        // ---- the fibre: pinned to the world, at most 22% of the rule's color
        MapCanvas f1 = Blank(64, 48, 0x808080), f2 = Blank(64, 48, 0x808080);
        MapAtlas.Fibre(f1, new MapLook(10000, 20000, 2, 64, 48), art);
        MapAtlas.Fibre(f2, new MapLook(10010, 20000, 2, 64, 48), art);
        bool within = true, pinned = true;
        int changed = 0;
        for (int y = 0; y < 48; y++)
            for (int x = 0; x < 64; x++)
            {
                int p = Rgb(f1, x, y);
                if (!UnderFibre(p, 0x808080)) within = false;
                if (p != 0x808080) changed++;
                if (x + 5 < 64 && Rgb(f2, x, y) != Rgb(f1, x + 5, y)) pinned = false;
            }
        Check("the page's fibre: each pixel taken some way toward the rule's color, no more than 22% of it", within && changed > 64 * 48 / 2 && MapAtlas.FibreStrength == 0.22f, changed.ToString());
        Check("...pinned to the world: the land moved five pixels, the fibre with it, pixel for pixel", pinned);
        // ...worked out a second time for a row of pixels across the fibre's tile edge, where it runs round to its start
        MapArt.Picture fib = art.Get("fibre");
        double fmpp = 1.45;                                         // (a zoom with the coarse layer nearly alone, and its tile edge in sight)
        MapLook seam = new MapLook(9000, 30000, fmpp, 400, 3);
        MapCanvas fs = Blank(400, 3, 0x000000);
        MapAtlas.Fibre(fs, seam, art);
        bool twice = true;
        {
            double world = LandData.WorldMeters / fmpp, oct = Math.Max(0, Math.Log(world / MapAtlas.FibreFinestPeriod, 2.0));
            double coarse = world / Math.Pow(2.0, Math.Floor(oct));
            float hand = (float)(oct - Math.Floor(oct));
            float kc = MapAtlas.FibreStrength * (1f - hand) * 256f / (255f * 65536f), kf = MapAtlas.FibreStrength * hand * 256f / (255f * 65536f);
            double ox = seam.East(0) / fmpp, oy = (LandData.WorldMeters - seam.North(0)) / fmpp;
            for (int x = 0; x < 400 && twice; x++)
            {
                int vc = 0, vf = 0;
                for (int layer = 0; layer < 2; layer++)
                {
                    double sc = fib.W / (layer == 0 ? coarse : coarse * 0.5);
                    double tx = ((ox + x) * sc) % fib.W, ty = ((oy + 1) * sc) % fib.H;
                    int x0 = (int)tx, y0 = (int)ty, x1 = (x0 + 1) % fib.W, y1 = (y0 + 1) % fib.H, fx = (int)((tx - x0) * 256), fy = (int)((ty - y0) * 256);
                    int top = fib.Data[y0 * fib.W + x0] * (256 - fx) + fib.Data[y0 * fib.W + x1] * fx, bottom = fib.Data[y1 * fib.W + x0] * (256 - fx) + fib.Data[y1 * fib.W + x1] * fx;
                    if (layer == 0) vc = top * (256 - fy) + bottom * fy; else vf = top * (256 - fy) + bottom * fy;
                }
                int a = (int)(vc * kc + vf * kf + 0.5f), want = 0;
                if (a > 0) want += ((((MapAtlas.Rule >> 16) & 255) - 0) * a + 128) >> 8;      // (on black, the rule's red: the fibre at its plainest)
                if (((Rgb(fs, x, 1) >> 16) & 255) != want) twice = false;
            }
        }
        Check("...as worked out a second time, across the edge of its tile too (where it runs round to its start)", twice);
        MapCanvas none = Blank(20, 20, 0x808080);
        MapAtlas.Fibre(none, new MapLook(10000, 20000, 2, 20, 20), null);
        MapAtlas.Fibre(none, new MapLook(10000, 20000, 0, 20, 20), art);
        Check("...none without its picture, or a zoom", Others(none, 0x808080) == 0);
        MapCanvas z1 = Blank(64, 48, 0x808080), z2 = Blank(64, 48, 0x808080);
        double handover = LandData.WorldMeters / 1024.0;         // a zoom where the world is 1024 pixels wide: the coarse layer alone, at its finest
        MapAtlas.Fibre(z1, new MapLook(10000, 20000, handover * 1.0001, 64, 48), art);
        MapAtlas.Fibre(z2, new MapLook(10000, 20000, handover * 0.9999, 64, 48), art);
        int jump = 0;
        for (int i = 0; i < z1.Px.Length; i++) jump = Math.Max(jump, Math.Abs((z1.Px[i] & 255) - (z2.Px[i] & 255)));
        Check("...zooming past the point where its layers change places, no jump", jump <= 2, jump.ToString());

        // ---- the aged edge, fixed to the picture; the border
        MapArt.Picture edge = art.Get("edge");
        byte[] e400 = MapAtlas.EdgeMask(edge, 400, 300), e300 = MapAtlas.EdgeMask(edge, 300, 260);
        bool corners = true;
        for (int y = 0; y < MapAtlas.EdgeCorner && corners; y++)
            for (int x = 0; x < MapAtlas.EdgeCorner; x++)
                if (e400[y * 400 + x] != e300[y * 300 + x] || e400[(299 - y) * 400 + 399 - x] != e300[(259 - y) * 300 + 299 - x]) { corners = false; break; }
        Check("the aged edge: its corners the same whatever the picture's size (100 pixels each way), its middle clear", corners && e400[150 * 400 + 200] == 0 && e300[130 * 300 + 150] == 0
            && e400[0] > 150 && e400[150 * 400] > 100 && e400[150 * 400 + 120] == 0);
        // the right band, half way down: the edge's own texels there (from its right side, not its left)
        int farWant = (int)Math.Round(edge.Data[100 * 200 + 184] * 0.25 + edge.Data[100 * 200 + 185] * 0.75);
        Check("...its far side drawn from the picture's far side", Math.Abs(e400[150 * 400 + 370] - farWant) <= 1 && e400[150 * 400 + 370] != (int)Math.Round(edge.Data[100 * 200 + 14] * 0.75 + edge.Data[100 * 200 + 15] * 0.25),
            e400[150 * 400 + 370] + " " + farWant);
        byte[] tiny = MapAtlas.EdgeMask(edge, 40, 30);
        Check("...on a picture smaller than two corners, the corners shrink to fit", tiny.Length == 1200 && tiny[0] > 150 && tiny[15 * 40 + 20] < tiny[0]);
        MapCanvas paper = Blank(300, 260, MapAtlas.Vellum);
        MapAtlas.Edge(paper, art);
        Check("...laid on the picture: the rule's color darkened, at three quarters of its coverage; the middle as it was", Rgb(paper, 150, 130) == MapAtlas.Vellum && Rgb(paper, 0, 0) != MapAtlas.Vellum
            && ((Rgb(paper, 0, 0) >> 8) & 255) < ((MapAtlas.Vellum >> 8) & 255) - 40 && MapAtlas.EdgeStrength == 0.75f);
        int tint = ((int)(((MapAtlas.Rule >> 16) & 255) * 0.8f) << 16) | ((int)(((MapAtlas.Rule >> 8) & 255) * 0.8f) << 8) | (int)((MapAtlas.Rule & 255) * 0.8f), strength = (int)(e300[0] * 0.75f + 0.5f), cornerWant = 0;
        for (int shift = 16; shift >= 0; shift -= 8)
        {
            int v = (MapAtlas.Vellum >> shift) & 255, t = (tint >> shift) & 255;
            cornerWant |= (v + ((t - v) * strength + (t >= v ? 127 : -127)) / 255) << shift;
        }
        Check("...exactly: the corner pixel the rule's color darkened, at three quarters of the edge's own coverage", Rgb(paper, 0, 0) == cornerWant, Hex(Rgb(paper, 0, 0)) + " " + Hex(cornerWant));
        MapAtlas.Edge(paper, null);
        MapCanvas lined = Blank(50, 40, 0xFFFFFF);
        MapAtlas.Border(lined);
        int ruled = Mixed(0xFFFFFF, MapAtlas.Rule, 204);
        Check("the border: a line of the rule's color a pixel in from the edge, all round", Rgb(lined, 1, 1) == ruled && Rgb(lined, 48, 38) == ruled && Rgb(lined, 25, 1) == ruled && Rgb(lined, 1, 20) == ruled
            && Rgb(lined, 48, 20) == ruled && Rgb(lined, 25, 38) == ruled && Rgb(lined, 0, 0) == 0xFFFFFF && Rgb(lined, 2, 2) == 0xFFFFFF && Rgb(lined, 49, 39) == 0xFFFFFF && Rgb(lined, 25, 20) == 0xFFFFFF);
        MapCanvas small = Blank(3, 3, 0xFFFFFF);
        MapAtlas.Border(small);
        Check("...none on a picture too small for one", Others(small, 0xFFFFFF) == 0);

        // ---- the compass rose
        Check("the rose's size: a sixth of the picture's smaller side, from 64 to 112 pixels; none on a picture under 420 x 315", MapAtlas.RoseWidth(1584, 800) == 112 && MapAtlas.RoseWidth(500, 400) == 64
            && MapAtlas.RoseWidth(600, 500) == 80 && MapAtlas.RoseWidth(419, 400) == 0 && MapAtlas.RoseWidth(500, 314) == 0 && MapAtlas.RoseWidth(420, 315) == 64);
        MapCanvas page = Blank(600, 500, MapAtlas.Vellum);
        MapAtlas.Rose(page, art);
        int rw = MapAtlas.RoseWidth(600, 500), rh = (rw * 117 + 56) / 112, outside = 0, inside = 0;
        for (int y = 0; y < 500; y++)
            for (int x = 0; x < 600; x++)
            {
                bool inBox = x >= 600 - 18 - rw && x < 600 - 18 && y >= 500 - 18 - rh && y < 500 - 18;
                if (Rgb(page, x, y) == MapAtlas.Vellum) continue;
                if (inBox) inside++; else outside++;
            }
        int dark = 0;
        for (int y = 500 - 18 - rh; y < 500 - 18; y++)
            for (int x = 600 - 18 - rw; x < 600 - 18; x++)
                if (((Rgb(page, x, y) >> 8) & 255) < 110) dark++;
        Check("...in the lower right corner, 18 pixels in: ink and a warmer fill there, nothing anywhere else", outside == 0 && inside > rw * rh / 4 && dark > 100, inside + " " + outside + " " + dark);
        MapCanvas noRose = Blank(400, 300, MapAtlas.Vellum);
        MapAtlas.Rose(noRose, art);
        MapAtlas.Rose(page, null);
        Check("...none on a picture too small", Others(noRose, MapAtlas.Vellum) == 0);

        // ---- a symbol laid on the picture
        int[] sym = art.Symbol("symbol_lifestone", 20);
        MapCanvas pic = Blank(40, 40, 0xFFFFFF);
        MapAtlas.Symbol(pic, sym, 20, 20, 20, 255);
        int full = -1, clear = -1;
        for (int i = 0; i < sym.Length; i++)
        {
            if ((uint)sym[i] >> 24 == 255 && full < 0) full = i;
            if (sym[i] == 0 && clear < 0) clear = i;
        }
        Check("a symbol laid on: where it is solid its own color, where it is clear the picture as it was", full >= 0 && clear >= 0 && Rgb(pic, 10 + full % 20, 10 + full / 20) == (sym[full] & 0xFFFFFF)
            && Rgb(pic, 10 + clear % 20, 10 + clear / 20) == 0xFFFFFF && Rgb(pic, 5, 5) == 0xFFFFFF);
        int part = -1;
        for (int i = 0; i < sym.Length && part < 0; i++) { int a = (int)((uint)sym[i] >> 24); if (a > 40 && a < 215) part = i; }
        int pa = (int)((uint)sym[part] >> 24), pWant = 0;
        for (int shift = 16; shift >= 0; shift -= 8) pWant |= (((sym[part] >> shift) & 255) + (255 * (255 - pa) + 127) / 255) << shift;
        Check("...where it is partly there: its color as it is (multiplied already) over the picture's share of what is left", Rgb(pic, 10 + part % 20, 10 + part / 20) == pWant,
            Hex(Rgb(pic, 10 + part % 20, 10 + part / 20)) + " " + Hex(pWant));
        MapCanvas faint = Blank(40, 40, 0xFFFFFF);
        MapAtlas.Symbol(faint, sym, 20, 20, 20, 90);
        int fp = Rgb(faint, 10 + full % 20, 10 + full / 20), sp = Rgb(pic, 10 + full % 20, 10 + full / 20);
        Check("...faded: lighter than solid, but not the page", fp != 0xFFFFFF && ((fp >> 8) & 255) > ((sp >> 8) & 255));
        MapCanvas cut = Blank(30, 30, 0xFFFFFF);
        MapAtlas.Symbol(cut, sym, 20, 2, 28, 255);
        MapAtlas.Symbol(cut, sym, 20, 28, 2, 255);
        MapAtlas.Symbol(cut, null, 20, 15, 15, 255);
        MapAtlas.Symbol(cut, sym, 20, 15, 15, 0);
        Check("...half off the picture: the half that is on; none of nothing, or at no strength", Others(cut, 0xFFFFFF) > 10 && Rgb(cut, 15, 15) == 0xFFFFFF);

        // ---- the regions: Mattekar's levels
        Check("Mattekar's zoom levels: 0 at 0.75 m a pixel, each one twice as far out; 5 near 24 m, 6 near 48, 7 near 96, 8 from 135", MapRegions.LevelZeroMpp == LandData.WorldMeters / 65536.0
            && MapRegions.LevelAt(0.747) == 0 && MapRegions.LevelAt(0.1) == 0 && MapRegions.LevelAt(24) == 5 && MapRegions.LevelAt(47.8) == 6 && MapRegions.LevelAt(54) == 6 && MapRegions.LevelAt(95.6) == 7
            && MapRegions.LevelAt(191) == 8 && MapRegions.LevelAt(1000) == 8 && MapRegions.LevelAt(33) == 5 && MapRegions.LevelAt(34) == 6 && Math.Abs(MapRegions.ZoomAt(MapRegions.LevelZeroMpp * 8) - 3) < 1e-9
            && MapRegions.ZoomAt(0) == 0);
        Check("...a region's name written more strongly the farther out (0.6, 0.8, 0.9)", MapRegions.AlphaAt(5) == 153 && MapRegions.AlphaAt(6) == 204 && MapRegions.AlphaAt(7) == 230);
        bool rows = MapRegions.Names.Length == 24 && MapRegions.NS.Length == 24 && MapRegions.EW.Length == 24 && MapRegions.From.Length == 24 && MapRegions.To.Length == 24;
        Dictionary<string, bool> seen = new Dictionary<string, bool>();
        for (int i = 0; rows && i < 24; i++)
        {
            if (MapRegions.From[i] < 5 || MapRegions.To[i] > 7 || MapRegions.From[i] > MapRegions.To[i] || Math.Abs(MapRegions.NS[i]) > 102 || Math.Abs(MapRegions.EW[i]) > 102 || seen.ContainsKey(MapRegions.Names[i])) rows = false;
            seen[MapRegions.Names[i]] = true;
        }
        Check("...24 regions, each once, each in the world, each written at some of levels 5 to 7", rows && seen.ContainsKey("Obsidian Plains") && seen.ContainsKey("Direlands"));

        FakeGame g; FakeDrawer d;
        Engine e = MapEngine(out g, out d, mapWith);
        e.SetMapArt(art);
        int now = 1000;
        Frame(e, ref now);
        Check("six meters a pixel: no region's name", e.MapRegionsDrawn.Count == 0 && Math.Abs(e.MapLookNow.Mpp - 6) < 1e-9);
        e.MapZoom(-4, 150, 120);
        Frame(e, ref now);
        Check("level 5: not the names written from level 6 on", MapRegions.LevelAt(e.MapLookNow.Mpp) == 5 && !e.MapRegionsDrawn.Contains("Obsidian Plains"),
            e.MapLookNow.Mpp.ToString("0.#") + ": " + string.Join(", ", e.MapRegionsDrawn.ToArray()));
        e.MapZoom(4, 150, 120);
        Frame(e, ref now);
        e.MapZoom(-5, 150, 120);
        Frame(e, ref now);
        Check("level 6 (" + e.MapLookNow.Mpp.ToString("0.#") + " m a pixel): the names of the regions in sight that this level writes", MapRegions.LevelAt(e.MapLookNow.Mpp) == 6
            && e.MapRegionsDrawn.Contains("Obsidian Plains") && !e.MapRegionsDrawn.Contains("Yushad Ridge"), string.Join(", ", e.MapRegionsDrawn.ToArray()));
        e.MapZoom(-2, 150, 120);
        Frame(e, ref now);
        Check("level 7: not the ones written at 6 only", MapRegions.LevelAt(e.MapLookNow.Mpp) == 7 && !e.MapRegionsDrawn.Contains("Obsidian Plains") && e.MapRegionsDrawn.Contains("Direlands"),
            e.MapLookNow.Mpp.ToString("0.#") + ": " + string.Join(", ", e.MapRegionsDrawn.ToArray()));
        int dire = e.MapRegionsDrawn.IndexOf("Direlands");
        double mpp7 = e.MapLookNow.Mpp;
        float direX = (float)(150 + (-68.7 - West.EW) * 240 / mpp7), direY = (float)(120 - (-28.3 - West.NS) * 240 / mpp7);
        Check("...each name where its region is: the Direlands 35 map units north of you and 7 east", dire >= 0 && Math.Abs(e.MapRegionsAt[dire * 2] - direX) < 1 && Math.Abs(e.MapRegionsAt[dire * 2 + 1] - direY) < 1,
            dire < 0 ? "none" : e.MapRegionsAt[dire * 2] + "," + e.MapRegionsAt[dire * 2 + 1] + " not " + direX + "," + direY);
        int[] withNames = (int[])e.MapPicture.Clone();
        e.Command("map regions off");
        Frame(e, ref now);
        bool unwritten = false;
        for (int i = 0; i < withNames.Length && !unwritten; i++) if (withNames[i] != e.MapPicture[i]) unwritten = true;
        Check("regions off (1.19): no region's name written, and the picture without them", e.MapRegionsDrawn.Count == 0 && e.MapRegionsAt.Count == 0 && unwritten);
        e.Command("map regions on");
        Frame(e, ref now);
        Check("...on: back", e.MapRegionsDrawn.Contains("Direlands"));

        // a place's name keeps clear of a region's: at level 6 Westham's would lie on the Obsidian Plains' to its east, so it goes west
        // (you stand 60 pixels north of the town, out of its way; the quests' marks are off)
        e.MapZoom(2, 150, 120);
        e.Settings.MapQuests = false;
        g.Me = West.Offset(0, 60 * 6 * Math.Pow(Engine.MapZoomStep, 5), 0);
        e.MapButton("me");
        Frame(e, ref now);
        MapMark westham = Mark(e, 'T', "Westham");
        Check("a town's name kept off a region's (the Obsidian Plains lie to the east): written to the west of it", MapRegions.LevelAt(e.MapLookNow.Mpp) == 6 && e.MapRegionsDrawn.Contains("Obsidian Plains")
            && At(westham, 150, 180) && HasNear(e, 70, 166, 138, 194, MapAtlas.Ink, 24) && !HasNear(e, 162, 166, 230, 194, MapAtlas.Ink, 24),
            e.MapLookNow.Mpp.ToString("0.#") + " " + (westham == null ? "none" : westham.Px + "," + westham.Py));
        e.Settings.MapQuests = true;
        g.Me = West;
        e.MapZoom(-2, 150, 120);

        // ---- the page in the engine's picture, with the pictures and without
        FakeGame gp; FakeDrawer dp;
        Engine bare = MapEngine(out gp, out dp, mapWith);
        int tb = 1000;
        Frame(bare, ref tb);
        Check("the picture's rule, a pixel in, over the deep sea (without the pictures: no fibre, no aged edge)", Shown(bare, 1, 1) == Mixed(Ground(bare, Sea), MapAtlas.Rule, 204)
            && Shown(bare, 0, 0) == Ground(bare, Sea) && Shown(bare, 3, 3) == Ground(bare, Sea), Hex(Shown(bare, 1, 1)));
        FakeGame gq; FakeDrawer dq;
        Engine paged = MapEngine(out gq, out dq, mapWith);
        paged.SetMapArt(art);
        int tq = 1000;
        Frame(paged, ref tq);
        Check("...with them: the aged edge darkens the corner, the fibre is on the sea", (Shown(paged, 3, 3) & 255) < (Ground(paged, Sea) & 255) - 40
            && UnderFibre(Shown(paged, 120, 60), Ground(paged, Sea)) && Shown(paged, 120, 60) != Ground(paged, Sea), Hex(Shown(paged, 3, 3)) + " " + Hex(Shown(paged, 120, 60)));
        int[] wideBare = bare.MapFrame(500, 400, tb += 100), widePaged = paged.MapFrame(500, 400, tq += 100);
        int roseDark = 0;
        for (int y = 400 - 18 - 67; y < 400 - 18; y++)
            for (int x = 500 - 18 - 64; x < 500 - 18; x++)
                if (((widePaged[y * 500 + x] >> 8) & 255) < 60 && ((wideBare[y * 500 + x] >> 8) & 255) >= 60) roseDark++;      // (the rose's ink: darker than the aged edge goes)
        Check("...a picture big enough has the compass rose in its lower right", wideBare != null && widePaged != null && roseDark > 50, roseDark.ToString());
        paged.MapDrag(190, 140);
        int[] under = paged.MapFrame(500, 400, tq += 100);
        Check("...and you are drawn over it, over everything", under != null && (under[340 * 500 + 440] & 0xFFFFFF) == Engine.YouGold && (under[333 * 500 + 440] & 0xFFFFFF) == Engine.YouGold,
            Hex(under[340 * 500 + 440]));
        paged.MapButton("me");
        gq.Me = HubDrop; gp.Me = HubDrop;
        int[] inBare = bare.MapFrame(300, 240, tb += 100), inPaged = paged.MapFrame(300, 240, tq += 100);
        int fibred = 0;
        for (int y = 100; y < 140; y++)                              // (the middle, clear of the aged edge)
            for (int x = 100; x < 200; x++)
            {
                int b0 = inBare[y * 300 + x] & 0xFFFFFF;
                if ((b0 == Vellum || b0 == Wash) && (inPaged[y * 300 + x] & 0xFFFFFF) != b0) fibred++;
            }
        Check("...a dungeon's page has the fibre too", paged.MapBlock == 7 && fibred > 300, fibred.ToString());
        bare.MapFiles.Dispose();
        paged.MapFiles.Dispose();

        // ---- the places' symbols
        Check("a symbol's size: 29 pixels at 0.75 m a pixel and closer, 18 from 48 m out, between by the zoom's doublings", Engine.MapSymbolSide(0.3) == 29 && Engine.MapSymbolSide(MapRegions.LevelZeroMpp) == 29
            && Engine.MapSymbolSide(MapRegions.LevelZeroMpp * 64) == 18 && Engine.MapSymbolSide(500) == 18 && Engine.MapSymbolSide(MapRegions.LevelZeroMpp * 8) == 24 && Engine.MapSymbolSide(6) == 23);
        Check("a ring round a symbol: clear of it by the gap, never under the least", Engine.MapRingAround(24, 3f, 11.5f) == 15f && Engine.MapRingAround(10, 3f, 11.5f) == 11.5f && Engine.MapRingAround(29, 2f, 7f) == 16.5f);
        e.MapZoom(7, 150, 120);
        e.MapButton("me");
        Frame(e, ref now);
        MapMark town = Mark(e, 'T', "Westham"), tn = Mark(e, 'P', "Town Network"), door = Mark(e, 'P', "Secret Door"), stone = Mark(e, 'L', "Lifestone");
        Check("each kind of place its symbol: a town's, a dungeon's way in (a portal into one, on the land), a portal's, a lifestone's", town.Symbol == "symbol_city" && tn.Symbol == "symbol_dungeon"
            && door.Symbol == "symbol_portal" && stone.Symbol == "symbol_lifestone" && town.Side == 23 && tn.Side == 23 && Math.Abs(town.Radius - 23 * 0.42f) < 1e-4, town.Symbol + " " + town.Side);
        // the town's symbol, seen with you 20 pixels west of it (its right half clear of your disc)
        g.Me = West.Offset(-6 * 20, 0, 0);
        Frame(e, ref now);
        MapMark town2 = Mark(e, 'T', "Westham");
        int[] city = art.Symbol("symbol_city", 23);
        int solidAt = -1;
        for (int i = 0; i < city.Length && solidAt < 0; i++) if ((uint)city[i] >> 24 == 255 && i % 23 >= 14) solidAt = i;
        int sx = (int)Math.Round(town2.Px - 11.5f) + solidAt % 23, sy = (int)Math.Round(town2.Py - 11.5f) + solidAt / 23;
        Check("...the town's drawn as its symbol: where the symbol is solid, the picture is the symbol's own color", solidAt >= 0 && At(town2, 170, 120) && Shown(e, sx, sy) == (city[solidAt] & 0xFFFFFF),
            solidAt + " " + Hex(Shown(e, sx, sy)) + " " + Hex(city[solidAt]));
        // a name kept clear of your arrow: the town's would start on it, so it is written to the west
        g.Me = West.Offset(6 * 20, 0, 0);
        e.Settings.MapQuests = false;
        Frame(e, ref now);
        Check("a name kept clear of your arrow: the town's, which would start on it, is written to the west of the town", At(Mark(e, 'T', "Westham"), 130, 120)
            && HasNear(e, 40, 108, 116, 132, MapAtlas.Ink, 24) && !HasNear(e, 165, 108, 230, 132, MapAtlas.Ink, 24) && Engine.YouClear == 10);
        e.Settings.MapQuests = true;
        g.Me = West;
        Frame(e, ref now);
        e.MapZoom(2, 150, 120);
        Frame(e, ref now);
        MapMark willa = Mark(e, 'N', "Willa");
        Check("an NPC: no symbol of its own, a dot of ink", willa != null && willa.Symbol == "" && willa.Side == 0, MarkList(e));
        e.MapFiles.Dispose();
        FakeGame g2; FakeDrawer d2;
        Engine plain = MapEngine(out g2, out d2, mapWith);
        now = 1000;
        Frame(plain, ref now);
        Check("without the pictures: the marks drawn as they were before 1.17", Mark(plain, 'T', "Westham").Symbol == "symbol_city" && Shown(plain, 150, 120) == Engine.YouGold
            && Others2(plain.MapPicture, e.MapPicture));
        plain.MapFiles.Dispose();
        FakeGame gPeak; FakeDrawer dPeak;
        Engine lone = MapEngine(out gPeak, out dPeak, mapWith);
        lone.Settings.MapQuests = false;
        gPeak.Me = AcPos.FromMap(65.9, 15.1, 0).Offset(150, 0, 0);             // (25 pixels east: clear of your dark disc)
        int tPeak = 1000;
        Frame(lone, ref tPeak);
        MapMark lm = Mark(lone, 'G', "Mount Esper");
        Check("...and a landmark (1.19) as a peak, without them", lm != null && At(lm, 125, 120) && Shown(lone, 125, 120) == 0xB89B6A && Close(Shown(lone, 125, 115), 0x1C1814, 8),
            lm == null ? MarkList(lone) : Hex(Shown(lone, 125, 120)) + " " + Hex(Shown(lone, 125, 115)));
        lone.MapFiles.Dispose();

        // ---- names in ink, the one the mouse is on in red, the tip a slip of the page
        FakeGame gn; FakeDrawer dn;
        Engine named = MapEngine(out gn, out dn, mapWith);
        named.SetMapArt(art);
        named.Settings.MapQuests = false;
        int tnm = 1000;
        Frame(named, ref tnm);
        // (the town's name to the right of it, clear of its symbol: x from 162)
        Check("a place's name in ink, wholly inked where its letters are solid", HasNear(named, 163, 108, 230, 132, MapAtlas.Ink, 6) && !HasNear(named, 163, 108, 230, 132, MapAtlas.Link, 6));
        named.MapHover(150, 120);
        Frame(named, ref tnm);
        Check("...the one the mouse is on in the page's red ink", HasNear(named, 163, 108, 230, 132, MapAtlas.Link, 6) && !HasNear(named, 163, 108, 230, 132, MapAtlas.Ink, 6));
        named.MapHover(-1, -1);
        named.MapDrag(0, -110);                                     // (the town up at the top: its tip goes under it, over the grass)
        Frame(named, ref tnm);
        MapMark top0 = Mark(named, 'T', "Westham");
        int px0 = (int)Math.Round(top0.Px), py0 = (int)Math.Round(top0.Py);
        int vellumBefore = 0, vellumOn = 0;
        for (int y = py0 + 14; y < py0 + 40; y++) for (int x = px0 - 30; x < px0 + 30; x++) if (Close(Shown(named, x, y), MapAtlas.Vellum, 6)) vellumBefore++;
        named.MapHover(px0, py0);
        Frame(named, ref tnm);
        for (int y = py0 + 14; y < py0 + 40; y++) for (int x = px0 - 30; x < px0 + 30; x++) if (Close(Shown(named, x, y), MapAtlas.Vellum, 6)) vellumOn++;
        Check("...and the tip over the mark it is on: a slip of the page with the name in ink", top0 != null && py0 < 20 && vellumOn > vellumBefore + 300 && HasNear(named, px0 - 30, py0 + 14, px0 + 30, py0 + 40, MapAtlas.Ink, 6),
            vellumBefore + " " + vellumOn);
        named.MapFiles.Dispose();
        // the pictures read once: a loader that fails is not asked again
        FakeGame gl; FakeDrawer dl;
        Engine failing = MapEngine(out gl, out dl, mapWith);
        int asked = 0;
        failing.SetMapArt(delegate { asked++; throw new IOException("no pictures"); });
        int tl = 1000;
        Frame(failing, ref tl);
        failing.Touch();
        Frame(failing, ref tl);
        failing.MapZoom(1, 150, 120);
        Frame(failing, ref tl);
        Check("pictures that can't be read are asked for once; the map is drawn without them", asked == 1 && Shown(failing, 150, 120) == Engine.YouGold, asked.ToString());
        failing.MapFiles.Dispose();

        // ---- the ground moved along is the ground painted afresh
        FakeGame g3; FakeDrawer d3, d4; FakeGame g4;
        Engine moved = MapEngine(out g3, out d3, mapWith), fresh = MapEngine(out g4, out d4, mapWith);
        moved.SetMapArt(art); fresh.SetMapArt(art);
        PlacesOn(moved.Settings, false); PlacesOn(fresh.Settings, false);
        moved.Settings.MapQuests = fresh.Settings.MapQuests = false;
        int t1 = 1000, t2 = 1000;
        Frame(moved, ref t1);
        int paints = moved.MapBasePaints;
        AcPos[] steps = { West.Offset(6 * 60, 0, 0), West.Offset(6 * 60, 6 * 70, 0), West.Offset(-6 * 10, -6 * 55, 0) };
        bool allSame = true;
        string where = "";
        foreach (AcPos step in steps)
        {
            g3.Me = step; g4.Me = step;
            Frame(moved, ref t1);
            fresh.MapFiles.Dispose();
            fresh = MapEngine(out g4, out d4, mapWith);
            fresh.SetMapArt(art);
            PlacesOn(fresh.Settings, false); fresh.Settings.MapQuests = false;
            g4.Me = step;
            t2 = 1000;
            Frame(fresh, ref t2);
            int off = 0;
            for (int i = 0; i < moved.MapPicture.Length; i++)
            {
                int a = moved.MapPicture[i], b = fresh.MapPicture[i];
                if (a != b && !Close(a, b, 1)) off++;
            }
            if (off > 0) { allSame = false; where += step.NS.ToString("0.00") + "," + step.EW.ToString("0.00") + ": " + off + " pixels; "; }
        }
        Check("walking away from the ground painted: it is moved along, and only the strips new to it are painted", moved.MapBasePaints == paints && moved.MapBaseScrolls == 3, moved.MapBaseScrolls.ToString());
        Check("...and what comes of it is the picture painted afresh there, pixel for pixel (or within a hair)", allSame, where);
        moved.MapFiles.Dispose();
        fresh.MapFiles.Dispose();
    }

    /// <summary>Are two pictures different somewhere?</summary>
    static bool Others2(int[] a, int[] b)
    {
        if (a.Length != b.Length) return true;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return true;
        return false;
    }
}
