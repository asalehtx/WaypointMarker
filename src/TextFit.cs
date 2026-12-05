// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// TextFit.cs - how wide a line of text comes out in the plugin's window, and the window's own sizes, so
// that a name too long for its place is cut cleanly ("Rynthid Assessment Crystal: Legen...") instead of
// stopping in the middle of a letter or running under the scroll bar.
//
// The numbers are measured, not looked up. Two screenshots of 1.5 show the window as
// Virindi View Service draws it:
//   - the font: Times-like, 10.5 px, half a pixel between glyphs, 6 px spaces. Fourteen lines measured there
//     come out within 3 px of the table below.
//   - a list: the first column's text starts 5 px in, every next column 7 px after the one before ends, a
//     column's text is clipped at its own width, and the scroll bar covers the last 16 px of the list, rows
//     to scroll or not.
// 1.5's columns added up to more than that, so the last one sat under the scroll bar.
// Decal's own window (when Virindi isn't loaded) uses another font: there a cut is only roughly right.
using System;

namespace WaypointMarker
{
    /// <summary>The window's sizes that text is fitted to. They mirror res/mainView.xml; a test compares the two.</summary>
    public static class WindowLayout
    {
        // 520 since 1.7 ("make the window a little wider"); 440 in 1.5.1 to 1.6.1, 300 before
        public const int Width = 520;
        /// <summary>The lines above the buttons, and the lists: the window less 8 px on each side.</summary>
        public const int Inner = 504;

        // the places list
        public const int ColName = 270, ColWhere = 152, ColDist = 46;
        // the quests list
        public const int ColQuest = 388, ColQuestInfo = 86;
        // the tracker's lists: the name, the status ("In progress" is the widest), the time left, the count or
        // the day ("Nov 12, 2026"), and on the Timed and KillTask lists the button ("Restart", "Hand in"). The
        // Once list has no button, so its names get that room.
        public const int ColTrack = 281, ColTrackOnce = 332, ColTrackStatus = 60, ColTrackDetail = 76, ColTrackGo = 44;
        // The Timed list (1.7.1): its statuses are short ("On timer" is the widest) and so is what stands after
        // them (a time left, or "100 of 100"), so its names get the room that leaves.
        public const int ColTimed = 305, ColTimedStatus = 50, ColTimedDetail = 62;
        // The KillTask list (1.8): its button can say "Waypoint", which wants 6 px more than "Hand in"; they
        // come off the names. Status and count stay as wide as "In progress" and "1,000 of 1,000" need.
        public const int ColKill = 275, ColKillGo = 50;
        // The XP list (1.13): the pick, what it pays ("1.63B+"), where it stands ("Save for 274" is the widest)
        // and the button ("Go").
        public const int ColXp = 307, ColXpAmount = 48, ColXpStatus = 72, ColXpGo = 34;
        // The Favorites list (1.15): the name you gave the place, where it is, how far, and the button
        // ("Forget", then "Sure?").
        public const int ColFav = 240, ColFavWhere = 132, ColFavDist = 46, ColFavGo = 43;

        /// <summary>The width of the name column on one of the tracker's tabs (0 Timed, 1 KillTask, 2 Once).</summary>
        public static int TrackName(int tab) { return tab == 0 ? ColTimed : tab == 1 ? ColKill : ColTrackOnce; }
        /// <summary>The width of the button column on one of the tracker's tabs; the Once tab has none.</summary>
        public static int TrackGo(int tab) { return tab == 0 ? ColTrackGo : tab == 1 ? ColKillGo : 0; }
        /// <summary>The width of the status column on one of the tracker's tabs.</summary>
        public static int TrackStatus(int tab) { return tab == 0 ? ColTimedStatus : ColTrackStatus; }
        /// <summary>The width of the column after the status (time left, count or day) on one of the tracker's tabs.</summary>
        public static int TrackDetail(int tab) { return tab == 0 ? ColTimedDetail : ColTrackDetail; }

        // Virindi's list, as measured
        public const int ListInset = 5, ColumnGap = 7, ScrollBar = 16;

        /// <summary>Pixels the width table can be off by on one line.</summary>
        public const int Slack = 3;

        /// <summary>The width a list needs for these columns to stay clear of its scroll bar.</summary>
        public static int ListNeeds(params int[] columns)
        {
            int w = ListInset + ScrollBar + 1;
            for (int i = 0; i < columns.Length; i++) w += columns[i] + (i > 0 ? ColumnGap : 0);
            return w;
        }
    }

    public static class TextFit
    {
        // tenths of a pixel for the characters 32 to 126
        static readonly byte[] Tenths =
        {
             60,  40,  48,  58,  58,  92,  87,  24,  40,  40,  58,  64,  31,  40,  31,  34,  58,  58,  58,
             58,  58,  58,  58,  58,  58,  58,  34,  34,  64,  64,  64,  52, 102,  81,  75,  75,  81,  69,
             63,  81,  81,  40,  46,  81,  69,  98,  81,  81,  63,  81,  75,  63,  69,  81,  81, 104,  81,
             81,  69,  40,  34,  40,  54,  58,  40,  52,  58,  52,  58,  52,  40,  58,  58,  34,  34,  58,
             34,  87,  58,  58,  58,  58,  40,  46,  34,  58,  58,  81,  58,  58,  52,  55,  26,  55,  62,
        };
        const int Other = 62;               // anything else: about a letter
        const string Dots = "...";

        static int TenthsOf(char c)
        {
            return c >= 32 && c <= 126 ? Tenths[c - 32] : Other;
        }

        /// <summary>Pixels the text takes in the window.</summary>
        public static double Width(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int t = 0;
            for (int i = 0; i < text.Length; i++) t += TenthsOf(text[i]);
            return t / 10.0;
        }

        /// <summary>The text if it fits in that many pixels, else as much of it as does with "..." after it.</summary>
        public static string Cut(string text, double pixels)
        {
            if (string.IsNullOrEmpty(text)) return "";
            int room = (int)Math.Floor(pixels * 10.0 + 0.5), all = 0;
            for (int i = 0; i < text.Length; i++) all += TenthsOf(text[i]);
            if (all <= room) return text;
            int dots = 0;
            for (int i = 0; i < Dots.Length; i++) dots += TenthsOf(Dots[i]);
            int used = 0, keep = 0;
            while (keep < text.Length && used + TenthsOf(text[keep]) + dots <= room) used += TenthsOf(text[keep++]);
            // not "Portal to ..." with a gap, and not "Bea (...": stop on a letter or a digit
            while (keep > 0 && !char.IsLetterOrDigit(text[keep - 1])) keep--;
            return keep == 0 ? "" : text.Substring(0, keep) + Dots;
        }

        /// <summary>
        /// The text over two lines of that many pixels, broken between words. What doesn't fit on the second
        /// line is cut with "...". second is "" when one line holds it all.
        /// </summary>
        public static void Wrap(string text, double pixels, out string first, out string second)
        {
            string rest;
            Break(text, pixels, out first, out rest);
            second = Cut(rest, pixels);
        }

        /// <summary>
        /// The same for a text with a tail that must stay readable, like a step and its count " (7 of 25)".
        /// The tail is never broken or cut: when it doesn't fit after the words it ends the second line, and when
        /// two lines can't hold both, the words are what gets shortened.
        /// </summary>
        public static void Wrap(string text, string tail, double pixels, out string first, out string second)
        {
            text = text ?? "";
            tail = tail ?? "";
            if (tail.Length == 0 || Width(text + tail) <= pixels)
            {
                Wrap(text + tail, pixels, out first, out second);
                return;
            }
            string rest, alone = tail.TrimStart(' ');
            Break(text, pixels, out first, out rest);
            if (rest.Length == 0) { second = alone; return; }
            string body = Cut(rest, pixels - Width(tail));          // all of it, when the tail fits after it
            second = body.Length > 0 ? body + tail : alone;
        }

        /// <summary>The first line's worth of the text, and all the rest of it, uncut.</summary>
        static void Break(string text, double pixels, out string first, out string rest)
        {
            text = text ?? "";
            rest = "";
            if (Width(text) <= pixels) { first = text; return; }
            int room = (int)Math.Floor(pixels * 10.0 + 0.5), used = 0, at = -1;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == ' ') at = i;                       // the words before this space fit, or the loop had ended
                used += TenthsOf(text[i]);
                if (used > room) break;
            }
            if (at <= 0)
            {
                // one word longer than the line: nothing to break at
                first = Cut(text, pixels);
                return;
            }
            first = text.Substring(0, at).TrimEnd(' ');
            rest = text.Substring(at + 1).TrimStart(' ');
        }
    }
}
