// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// WindowTests.cs - the window's sizes, and text fitted to them (1.5.1).
//
// Two screenshots of 1.5 were the first sight of the window in Virindi
// View Service. They showed the lists' last column under the scroll bar ("L180+, 3 ste") and names stopping
// in the middle of a letter ("Rynthid Assessment Crystal: Legendar"). The numbers measured there are the
// ground truth these tests hold the code and res/mainView.xml to.
// Part of the test program in Tests.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using WaypointMarker;

public static partial class Tests
{
    /// <summary>Lines in the two screenshots and how many pixels wide each one is there.</summary>
    static readonly string[] SeenText =
    {
        "Rynthid Crystal kill task (Lohrn)", "Kill: Rynthid Minions (Marcus)", "Kill: Rynthid Ragers (Ranulf)",
        "Kill: Rynthid Rare Boss (Hernd)", "Kill: Rynthid Rifts (Rhys)", "Kill: Rynthid Slayers (Sylvanus)",
        "Kill: Rynthid Sorcerers (Wido)", "Inside a dungeon with no way in on record", "Assessment Chamber",
        "1 of 3: Talk to Lohrn to start", "5 steps", "Mark selected", "Mark here", "Waypoint",
    };
    static readonly int[] SeenWidth = { 166, 157, 148, 164, 131, 160, 153, 224, 105, 154, 35, 66, 49, 45 };

    static void TextFitTests()
    {
        section = "text fit";
        double worst = 0;
        string worstLine = "";
        for (int i = 0; i < SeenText.Length; i++)
        {
            double off = Math.Abs(TextFit.Width(SeenText[i]) - SeenWidth[i]);
            if (off > worst) { worst = off; worstLine = SeenText[i]; }
        }
        Check("the width table matches the screenshots to " + WindowLayout.Slack + " px", worst <= WindowLayout.Slack + 0.5,
              worst.ToString("0.0", CultureInfo.InvariantCulture) + " px off on: " + worstLine);
        Check("nothing is nothing wide", TextFit.Width("") == 0 && TextFit.Width(null) == 0);
        Check("a space is 6 px, letters differ", TextFit.Width(" ") == 6.0 && TextFit.Width("W") > 2 * TextFit.Width("i") && TextFit.Width("ii") == 2 * TextFit.Width("i"));
        Check("letters outside the table count as a letter", TextFit.Width("é") > 4 && TextFit.Width("é") < 8 && TextFit.Width("\t") > 0);

        // cutting
        string portal = "Assessment Chamber (portal to Rynthid Training Facility (Assessment Chamber))";
        string cut = TextFit.Cut(portal, 217);
        Check("what fits is left alone", TextFit.Cut("Emily Yarow", 217) == "Emily Yarow" && TextFit.Cut("", 50) == "" && TextFit.Cut(null, 50) == "");
        Check("what doesn't is cut with three dots", cut.EndsWith("...") && portal.StartsWith(cut.Substring(0, cut.Length - 3)) && cut.Length < portal.Length, cut);
        Check("the cut fits", TextFit.Width(cut) <= 217, TextFit.Width(cut).ToString(CultureInfo.InvariantCulture));
        Check("and is as long as fits", TextFit.Width(portal.Substring(0, cut.Length - 3 + 1) + "...") > 217 || !char.IsLetterOrDigit(portal[cut.Length - 3]),
              cut);
        Check("exactly the room: no cut", TextFit.Cut("Emily Yarow", TextFit.Width("Emily Yarow")) == "Emily Yarow");
        Check("a hair too little: cut", TextFit.Cut("Emily Yarow", TextFit.Width("Emily Yarow") - 0.2).EndsWith("..."));
        // "Bea (Baker of the realm)" cut just after the bracket would read "Bea (...": back up to the name
        double upTo = TextFit.Width("Bea (") + TextFit.Width("...") + 0.5;
        Check("a cut never ends on a bracket or a space", TextFit.Cut("Bea (Baker of the realm)", upTo) == "Bea...", TextFit.Cut("Bea (Baker of the realm)", upTo));
        Check("a cut between words drops the space", TextFit.Cut("Portal to Town Network", TextFit.Width("Portal to ") + TextFit.Width("...") + 0.5) == "Portal to...",
              TextFit.Cut("Portal to Town Network", TextFit.Width("Portal to ") + TextFit.Width("...") + 0.5));
        Check("no room at all: nothing, not dots alone", TextFit.Cut("Emily Yarow", 5) == "" && TextFit.Cut("Emily Yarow", 0) == "");
        bool fits = true;
        for (int px = 0; px <= 460 && fits; px += 7) fits = TextFit.Width(TextFit.Cut(portal, px)) <= px;
        Check("whatever the room, a cut fits it", fits);

        // two lines
        string a, b;
        TextFit.Wrap("1 of 3: Talk to Lohrn to start", 421, out a, out b);
        Check("one line holds it: no second line", a == "1 of 3: Talk to Lohrn to start" && b == "");
        string step = "2 of 9: Loot Wight Blade Sorcerer's Phylactery from Frozen Wight Captain, Frozen Wight or Frozen Wight Sorcerer (drops about 1 in 33)";
        TextFit.Wrap(step, 421, out a, out b);
        Check("too long for one: broken between words", a.Length > 0 && b.Length > 0 && a + " " + b == step, a + " | " + b);
        Check("both lines fit", TextFit.Width(a) <= 421 && TextFit.Width(b) <= 421);
        Check("the first line is as full as words allow", TextFit.Width(a + " " + b.Split(' ')[0]) > 421, a);
        string three = step + ", then carry it all the way back across the frozen north to the old man who has been waiting at the gate since the thaw";
        TextFit.Wrap(three, 421, out a, out b);
        Check("too long for two: the second line ends in dots", b.EndsWith("...") && TextFit.Width(b) <= 421 && three.StartsWith(a + " " + b.Substring(0, b.Length - 3)), b);
        TextFit.Wrap("Supercalifragilisticexpialidociousandthensomemorelettersthatneverend", 100, out a, out b);
        Check("one word longer than the line: cut, no second line", a.EndsWith("...") && TextFit.Width(a) <= 100 && b == "", a + " | " + b);
        TextFit.Wrap(null, 100, out a, out b);
        Check("nothing wraps to nothing", a == "" && b == "");
        TextFit.Wrap("bbbb aaaa", TextFit.Width("bbbb"), out a, out b);
        Check("a word that just fits stays on the first line", a == "bbbb" && b == "aaaa", a + " | " + b);
        TextFit.Wrap("aaaa   bbbb cccc", TextFit.Width("aaaa   ") + 2, out a, out b);
        Check("spaces at the break aren't carried over to either line", a == "aaaa" && b == "bbbb...", a + " | " + b);
        TextFit.Wrap("aaaa   bbbb", TextFit.Width("aaaa ") + 1, out a, out b);
        Check("the line ends in the middle of a run of spaces: the rest of them don't start the next", a == "aaaa" && b == "bbbb", a + " | " + b);

        // a tail that has to stay: the count of a kill task
        TextFit.Wrap("2 of 3: Kill 25 Polar Ursuin", " (7 of 25)", 421, out a, out b);
        Check("a short step and its count: one line", a == "2 of 3: Kill 25 Polar Ursuin (7 of 25)" && b == "");
        TextFit.Wrap(step, " (7 of 25)", 421, out a, out b);
        Check("a long step and its count over two lines, nothing cut", a + " " + b == step + " (7 of 25)", a + " | " + b);
        TextFit.Wrap(three, " (7 of 25)", 421, out a, out b);
        Check("too long even for two: the words are cut, the count stays", b.EndsWith("... (7 of 25)") && TextFit.Width(b) <= 421 && TextFit.Width(a) <= 421
            && three.StartsWith(a + " " + b.Substring(0, b.Length - "... (7 of 25)".Length)), b);
        TextFit.Wrap(three, "", 421, out a, out b);
        Check("no tail: as before", b.EndsWith("...") && !b.EndsWith(")"));
        TextFit.Wrap(three, null, 421, out a, out b);
        Check("a tail of nothing is no tail", b.EndsWith("..."));
        // the words fill the first line and the count doesn't fit after them: it goes below, whole
        string justOne = "2 of 3: Kill 25 Polar Ursuin";
        TextFit.Wrap(justOne, " (7 of 25)", TextFit.Width(justOne + " (7 of") + 1, out a, out b);
        Check("a count is never broken in two", a == justOne && b == "(7 of 25)", a + " | " + b);
        TextFit.Wrap("Supercalifragilisticexpialidociousandthensomemorelettersthatneverend", " (7 of 25)", 100, out a, out b);
        Check("one endless word and a count: the word cut, the count below", a.EndsWith("...") && TextFit.Width(a) <= 100 && b == "(7 of 25)", a + " | " + b);
    }

    sealed class Ctl
    {
        public string Kind = "", Name = "", Text = "", Page = "";
        public int Left, Top, Width, Height;
        public List<int> Columns = new List<int>();
        // 1.6: a control on a page of a notebook that itself sits on a page (the tracker's three lists).
        // Its left and top are counted from that notebook's page, not from the window's.
        public Ctl Book;
        public string Inner = "";           // the label of that inner page
        public List<string> Pages = new List<string>();     // a notebook's own page labels, in order
    }

    static readonly Regex ViewRe = new Regex("<view [^>]*width=\"(\\d+)\" height=\"(\\d+)\"");
    static readonly Regex PageRe = new Regex("<page label=\"([^\"]*)\"");
    static readonly Regex ControlRe = new Regex("<control progid=\"DecalControls\\.(\\w+)\" name=\"(\\w+)\" left=\"(\\d+)\" top=\"(\\d+)\" width=\"(\\d+)\" height=\"(\\d+)\"(?: text=\"([^\"]*)\")?");
    static readonly Regex ColumnRe = new Regex("<column [^>]*fixedwidth=\"(\\d+)\"");

    static readonly Regex OpenRe = new Regex("<control progid=\"DecalControls\\.(\\w+)\"");

    /// <summary>
    /// The layout, read line by line (one element to a line, as the file is written). The first control is
    /// the window's notebook: its page labels come back in tabs. A notebook further in is a control like any
    /// other, and what stands on its pages knows it (Ctl.Book).
    /// </summary>
    static List<Ctl> ReadWindow(string path, out int width, out int height, out List<string> tabs)
    {
        List<Ctl> all = new List<Ctl>();
        tabs = new List<string>();
        width = height = 0;
        string page = "";
        Ctl last = null;
        // the controls we are inside of, outermost first: null for the window's notebook and for plain layouts
        List<Ctl> open = new List<Ctl>();
        List<string> kinds = new List<string>();
        foreach (string line in File.ReadAllLines(path))
        {
            Match m = ViewRe.Match(line);
            if (m.Success) { width = int.Parse(m.Groups[1].Value); height = int.Parse(m.Groups[2].Value); }
            Ctl book = null;
            for (int i = open.Count - 1; i >= 0 && book == null; i--) book = open[i];
            m = PageRe.Match(line);
            if (m.Success)
            {
                if (book != null) { book.Pages.Add(m.Groups[1].Value); book.Inner = m.Groups[1].Value; }
                else { page = m.Groups[1].Value; tabs.Add(page); }
            }
            Match o = OpenRe.Match(line);
            m = ControlRe.Match(line);
            if (m.Success)
            {
                last = new Ctl();
                last.Kind = m.Groups[1].Value; last.Name = m.Groups[2].Value; last.Page = page;
                last.Left = int.Parse(m.Groups[3].Value); last.Top = int.Parse(m.Groups[4].Value);
                last.Width = int.Parse(m.Groups[5].Value); last.Height = int.Parse(m.Groups[6].Value);
                last.Text = m.Groups[7].Success ? m.Groups[7].Value : "";
                last.Book = book;
                if (book != null) last.Inner = book.Inner;
                all.Add(last);
            }
            if (o.Success && !line.TrimEnd().EndsWith("/>"))
            {
                // a notebook with a place of its own stands on a page; the one without is the window's
                open.Add(m.Success && o.Groups[1].Value == "Notebook" ? last : null);
                kinds.Add(o.Groups[1].Value);
            }
            if (line.Trim() == "</control>" && open.Count > 0)
            {
                open.RemoveAt(open.Count - 1);
                kinds.RemoveAt(kinds.Count - 1);
            }
            m = ColumnRe.Match(line);
            if (m.Success && last != null) last.Columns.Add(int.Parse(m.Groups[1].Value));
        }
        return all;
    }

    /// <summary>Virindi's themes make a notebook's tab strip 13 or 16 px high (the "TabHeight" its DLL sets); 2 more for luck.</summary>
    const int TabStrip = 18;

    static Ctl Named(List<Ctl> all, string name)
    {
        foreach (Ctl c in all) if (c.Name == name) return c;
        return new Ctl();
    }

    static bool Same(List<int> have, params int[] want)
    {
        if (have.Count != want.Length) return false;
        for (int i = 0; i < want.Length; i++) if (have[i] != want[i]) return false;
        return true;
    }

    static void WindowLayoutTests(string path)
    {
        section = "window layout";
        if (!File.Exists(path)) { Check("the window's layout is there: " + path, false); return; }
        int w, h;
        List<string> tabs;
        List<Ctl> all = ReadWindow(path, out w, out h, out tabs);
        Check("the layout was read", all.Count >= 30 && w > 0 && h > 0, all.Count + " controls");
        Check("the window is as wide as the code takes it to be", w == WindowLayout.Width && WindowLayout.Inner == WindowLayout.Width - 16, w.ToString());

        // the rule, and what it says of 1.5's two lists (284 px wide), which is what the screenshots showed
        Check("the room a list needs: 5 in, 7 between columns, 16 for the scroll bar, 1 clear", WindowLayout.ListNeeds(100) == 122
            && WindowLayout.ListNeeds(100, 50) == 179 && WindowLayout.ListNeeds(192, 90) == 311 && WindowLayout.ListNeeds(150, 82, 50) == 318);
        Check("1.5's lists were too narrow for their columns by that rule", WindowLayout.ListNeeds(192, 90) > 284 && WindowLayout.ListNeeds(150, 82, 50) > 284);

        Ctl places = Named(all, "lstResults"), quests = Named(all, "lstQuests");
        Check("the places list has the columns the code cuts to", Same(places.Columns, WindowLayout.ColName, WindowLayout.ColWhere, WindowLayout.ColDist),
              string.Join("+", places.Columns.ConvertAll<string>(delegate(int x) { return x.ToString(); }).ToArray()));
        Check("the quests list has the columns the code cuts to", Same(quests.Columns, WindowLayout.ColQuest, WindowLayout.ColQuestInfo),
              string.Join("+", quests.Columns.ConvertAll<string>(delegate(int x) { return x.ToString(); }).ToArray()));
        Check("the places list's columns stay clear of its scroll bar", places.Width == WindowLayout.Inner
            && WindowLayout.ListNeeds(places.Columns.ToArray()) <= places.Width, WindowLayout.ListNeeds(places.Columns.ToArray()) + " in " + places.Width);
        Check("the quests list's columns stay clear of its scroll bar", quests.Width == WindowLayout.Inner
            && WindowLayout.ListNeeds(quests.Columns.ToArray()) <= quests.Width, WindowLayout.ListNeeds(quests.Columns.ToArray()) + " in " + quests.Width);

        string bad = "";
        foreach (string name in new string[] { "lblTarget", "lblDistance", "lblQuest", "lblQuestStep", "lblQuestStep2" })
        {
            Ctl c = Named(all, name);
            if (c.Kind != "StaticText" || c.Left != 8 || c.Width != WindowLayout.Inner) bad += " " + name;
        }
        Check("the lines the code fits are as wide as it takes them to be", bad.Length == 0, bad);
        Ctl s1 = Named(all, "lblQuestStep"), s2 = Named(all, "lblQuestStep2");
        Check("the step's second line sits under its first", s2.Top >= s1.Top + s1.Height && s2.Top <= s1.Top + s1.Height + 4 && s2.Page == "Quests");

        bad = "";
        string tight = "";
        foreach (Ctl c in all)
        {
            // on a page of the window: 8 px in from each side, done by height - 46 (the room the window's frame and tabs take).
            // On a page of a notebook further in: inside that notebook, under its tab strip.
            if (c.Book == null ? (c.Left < 8 || c.Left + c.Width > w - 8 || c.Top < 0 || c.Top + c.Height > h - 46)
                               : (c.Left < 0 || c.Left + c.Width > c.Book.Width || c.Top < 0 || c.Top + c.Height > c.Book.Height - TabStrip)) bad += " " + c.Name;
            double room = c.Kind == "PushButton" ? c.Width - 8 : c.Kind == "CheckBox" ? c.Width - 20 : c.Width;
            if (c.Text.Length > 0 && TextFit.Width(c.Text) > room - WindowLayout.Slack) tight += " " + c.Name;
        }
        Check("every control is inside the window", bad.Length == 0, bad);
        Check("every label, button and checkbox holds its own words", tight.Length == 0, tight);

        // 1.12.1: whose it is, as the last line of the Options page, in the engine's own words
        Ctl about = Named(all, "lblAbout"), hint2 = Named(all, "lblHint2");
        Check("the Options page ends with the copyright line, the license and the command that has the rest", about.Kind == "StaticText" && about.Page == "Options"
            && about.Text == Engine.Copyright + ". GNU AGPL v3, no warranty: /wp about" && about.Left == 8 && about.Width == WindowLayout.Inner
            && hint2.Page == "Options" && about.Top >= hint2.Top + hint2.Height && about.Top + about.Height <= h - 46, about.Text + " at " + about.Top);
        Check("the Quests page has Clear and Resume, and no Stop", Named(all, "btnQuestClear").Text == "Clear" && Named(all, "btnQuestResume").Text == "Resume"
            && Named(all, "btnQuestStop").Name == "" && Named(all, "btnClear").Text == "Clear");

        // 1.6: the quest tracker's page: a search box and Refresh, a notebook of three tabs with a list each, a line below
        Check("the window's tabs: Main, Quests, Tracker, XP, Options", string.Join(" ", tabs.ToArray()) == "Main Quests Tracker XP Options", string.Join(" ", tabs.ToArray()));
        Ctl nb = Named(all, "nbTrack"), find = Named(all, "txtTrack"), refresh = Named(all, "btnTrackRefresh"), line = Named(all, "lblTrack");
        Check("the tracker's notebook stands on the Tracker page, as wide as the lists", nb.Kind == "Notebook" && nb.Page == "Tracker" && nb.Book == null
            && nb.Left == 8 && nb.Width == WindowLayout.Inner);
        Check("its three tabs are the ones asked for, in the engine's order", nb.Pages.Count == 3 && nb.Pages[0] == Engine.TrackTabs[0] && nb.Pages[1] == Engine.TrackTabs[1]
            && nb.Pages[2] == Engine.TrackTabs[2] && string.Join(" ", nb.Pages.ToArray()) == "Timed KillTask Once", string.Join(" ", nb.Pages.ToArray()));
        string[] lists = { "lstTimed", "lstKillTask", "lstOnce" };
        bad = "";
        for (int t = 0; t < 3; t++)
        {
            Ctl l = Named(all, lists[t]);
            // Timed and KillTask: name, status, time left or count, and the row's button. Once has no button, and
            // its names have that room.
            bool cols = t < 2 ? Same(l.Columns, WindowLayout.TrackName(t), WindowLayout.TrackStatus(t), WindowLayout.TrackDetail(t), WindowLayout.TrackGo(t))
                              : Same(l.Columns, WindowLayout.TrackName(t), WindowLayout.TrackStatus(t), WindowLayout.TrackDetail(t));
            if (l.Kind != "List" || l.Book != nb || l.Inner != Engine.TrackTabs[t] || l.Page != "Tracker" || l.Left != 0 || l.Width != nb.Width
                || !cols || WindowLayout.ListNeeds(l.Columns.ToArray()) > l.Width || l.Height < 200) bad += " " + lists[t];
        }
        Check("each tab has its list: name, status, time left or count, and on two of them the button; clear of the scroll bar", bad.Length == 0, bad);
        Check("the button's column is the one the engine takes clicks in", Named(all, "lstTimed").Columns.Count == Engine.TrackGoColumn + 1
            && Named(all, "lstKillTask").Columns.Count == Engine.TrackGoColumn + 1 && Named(all, "lstOnce").Columns.Count == Engine.TrackGoColumn);
        Check("the search box and Refresh sit over the tabs, side by side", find.Kind == "Edit" && refresh.Kind == "PushButton" && find.Page == "Tracker" && refresh.Page == "Tracker"
            && find.Book == null && refresh.Book == null && find.Top + find.Height <= nb.Top && refresh.Top + refresh.Height <= nb.Top
            && find.Left + find.Width <= refresh.Left && refresh.Text == "Refresh" && Named(all, "lblTrackFind").Text == "Search:"
            && Named(all, "lblTrackFind").Left + Named(all, "lblTrackFind").Width <= find.Left);
        Check("the line under the tabs is one the code fits, and starts out saying how the lists get filled", line.Kind == "StaticText" && line.Page == "Tracker" && line.Left == 8
            && line.Width == WindowLayout.Inner && line.Top >= nb.Top + nb.Height && line.Text == Engine.TrackNoList, line.Text);
        Ctl send = Named(all, "chkTrackSend");
        Check("Options has the switch for sending, in the words the chat line quotes", send.Kind == "CheckBox" && send.Page == "Options"
            && send.Text.IndexOf("Refresh sends /myquests", StringComparison.Ordinal) >= 0, send.Text);
        // ticked as it comes since 1.6.1, like the setting behind it
        int ticked = 0;
        foreach (string l in File.ReadAllLines(path))
            if (l.IndexOf("name=\"chkTrackSend\"", StringComparison.Ordinal) >= 0 && l.IndexOf("checked=\"true\"", StringComparison.Ordinal) >= 0) ticked++;
        Check("...and it starts out ticked, as the setting does", ticked == 1 && new Settings().TrackSend);

        // 1.13: the XP page: a line that says what the list is, a Refresh of its own, the list, and a line under it
        Ctl xp = Named(all, "lstXp"), xpHint = Named(all, "lblXpHint"), xpRefresh = Named(all, "btnXpRefresh"), xpLine = Named(all, "lblXp");
        Check("the XP page stands between Tracker and Options", tabs.IndexOf("XP") == tabs.IndexOf("Tracker") + 1 && tabs.IndexOf("Options") == tabs.IndexOf("XP") + 1);
        Check("its list: the pick, what it pays, where it stands, the button; as wide as the other lists, clear of the scroll bar", xp.Kind == "List" && xp.Page == "XP" && xp.Book == null
            && xp.Left == 8 && xp.Width == WindowLayout.Inner && xp.Height >= 200
            && Same(xp.Columns, WindowLayout.ColXp, WindowLayout.ColXpAmount, WindowLayout.ColXpStatus, WindowLayout.ColXpGo) && WindowLayout.ListNeeds(xp.Columns.ToArray()) <= xp.Width,
            string.Join("+", xp.Columns.ConvertAll<string>(delegate(int c) { return c.ToString(); }).ToArray()));
        Check("the button's column is the one the engine takes clicks in", xp.Columns.Count == Engine.XpGoColumn + 1);
        Check("the line over it and Refresh sit side by side", xpHint.Kind == "StaticText" && xpRefresh.Kind == "PushButton" && xpHint.Page == "XP" && xpRefresh.Page == "XP"
            && xpHint.Left == 8 && xpHint.Left + xpHint.Width <= xpRefresh.Left && xpHint.Top + xpHint.Height <= xp.Top && xpRefresh.Top + xpRefresh.Height <= xp.Top
            && xpRefresh.Text == "Refresh" && xpRefresh.Left == refresh.Left && xpRefresh.Top == refresh.Top && xpRefresh.Width == refresh.Width
            && TextFit.Width(xpHint.Text) <= xpHint.Width - WindowLayout.Slack && xpHint.Text.IndexOf("Click " + Engine.XpGoWord + " to start", StringComparison.Ordinal) > 0
            && xpHint.Text.EndsWith("or a quest name for details.", StringComparison.Ordinal), xpHint.Text + " " + TextFit.Width(xpHint.Text));
        Check("the line under it is one the code fits, and starts out empty", xpLine.Kind == "StaticText" && xpLine.Page == "XP" && xpLine.Left == 8 && xpLine.Width == WindowLayout.Inner
            && xpLine.Top >= xp.Top + xp.Height && xpLine.Top + xpLine.Height <= h - 46 && xpLine.Text == "" && xpLine.Top == line.Top, xpLine.Text);
        Check("what the line can say fits it", TextFit.Width(Engine.XpNoLevel) <= WindowLayout.Inner - WindowLayout.Slack
            && TextFit.Width("Level 275: 54 open. " + Engine.XpNoList) <= WindowLayout.Inner - WindowLayout.Slack);
    }

    /// <summary>A kill task whose kill step is longer than the window's two lines, counted through the engine.</summary>
    static void WindowLongStepTests()
    {
        section = "window: a step too long for two lines";
        string kill = "Kill 25 Invading Bronze Gauntlet Knight, Invading Copper Cog Knight, Invading Iron Blade Knight, Invading Silver Scope Knight, "
                    + "Invading Tin Whistle Knight, Invading Lead Boot Knight or any of their friends from across the sea who came ashore with them last winter";
        System.Text.StringBuilder b = new System.Text.StringBuilder("# long quests 1 | test stamp\n");
        b.Append("O\t1\tSir Yanov\n").Append(Spot(Bea, true, 1));
        b.Append("O\t2\tInvading Bronze Gauntlet Knight\n").Append(Spot(BearsNear, false, 40));
        b.Append("Q\t1\tKnights kill task (Sir Yanov)\tk\t0\t0\t0\t5 xp\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Sir Yanov to start\t\t1\n");
        b.Append("S\tK\t25\t0\t\t" + kill + "\t\t2\n");
        b.Append("S\tT\t0\t0\t\tGo back to Sir Yanov\t\t1\n");
        string errand = "The long errand of carrying every last one of Sir Yanov's helmets, gauntlets, greaves and boots back to the armory before the tide comes in";
        b.Append("Q\t2\t" + errand + "\tt\t0\t0\t0\t5 xp\t\n");
        b.Append("S\tT\t0\t0\t\tTalk to Sir Yanov\t\t1\n");
        FakeGame g; FakeDrawer d;
        Engine e = RouteEngine(MiniWorld(null), out g, out d);
        e.SetQuests(QuestTable.Parse(new StringReader(b.ToString())));
        e.Settings.Routes = false;
        g.Me = East;
        Run(e, 0, 300);
        double room = WindowLayout.Inner - WindowLayout.Slack;
        e.Command("quest knights");
        e.Command("quest next");
        Check("(the kill step is up, and longer than two lines)", e.QuestStepIndex == 1 && TextFit.Width("2 of 3: " + kill) > 2 * room, TextFit.Width("2 of 3: " + kill).ToString());
        Check("no count yet: the words are cut at the end of the second line", e.QuestStepLine.StartsWith("2 of 3: Kill 25 Invading") && e.QuestStepLine2.EndsWith("...")
            && TextFit.Width(e.QuestStepLine) <= room && TextFit.Width(e.QuestStepLine2) <= room, e.QuestStepLine2);
        string before = e.QuestStepLine;
        e.ChatLine("You have killed 7 Invading Bronze Gauntlet Knights! You must kill 25 to complete your task.");
        Check("with a count: the words give way, the count ends the line", e.QuestStepLine == before && e.QuestStepLine2.EndsWith("... (7 of 25)")
            && TextFit.Width(e.QuestStepLine2) <= room, e.QuestStepLine2);
        e.Command("Willa");
        Check("on hold: still two lines that fit, the count still there", e.QuestStepLine.StartsWith("On hold. 2 of 3: ") && e.QuestStepLine2.EndsWith("... (7 of 25)")
            && TextFit.Width(e.QuestStepLine) <= room && TextFit.Width(e.QuestStepLine2) <= room, e.QuestStepLine + " | " + e.QuestStepLine2);
        e.Command("quest clear");
        Check("cleared: the lines are empty", e.QuestLine == "No quest" && e.QuestStepLine == "" && e.QuestStepLine2 == "");

        // the Main tab's second line names a quest on hold: a name longer than the window is cut there too
        string held = "Quest on hold (Clear drops it): " + errand;
        e.Command("quest long errand");
        Check("(a quest whose name is longer than the window, even this window)", e.Quest != null && e.Quest.Name == errand && TextFit.Width(held) > room, TextFit.Width(held).ToString());
        e.Command("clear");
        Check("on hold with nothing marked: the Main tab's second line is cut to the window", e.Quest != null && !e.HasTarget && e.DistanceLine.EndsWith("...")
            && e.DistanceLine.StartsWith("Quest on hold (Clear drops it): The long errand of carrying") && TextFit.Width(e.DistanceLine) <= room
            && held.StartsWith(e.DistanceLine.Substring(0, e.DistanceLine.Length - 3)), e.DistanceLine);
        e.Command("clear");
        Check("(dropped)", e.Quest == null && e.DistanceLine == "");
    }

    /// <summary>The window's texts on the real tables: nothing is wider than its place.</summary>
    static void WindowRealFitTests(QuestTable q)
    {
        section = "window: the real tables fit";
        FakeGame g; FakeDrawer d;
        Engine e = NewEngine(out g, out d);
        e.SetQuests(q);
        e.Settings.Routes = false;
        g.Me = new AcPos(0xA9B40019, 100, 100, 60);
        Run(e, 0, 300);

        int wideName = 0, wideWhere = 0, cutNames = 0, cutWhere = 0, cutRows = 0;
        foreach (Place p in table.All)
        {
            SearchHit h = new SearchHit();
            h.Place = p;
            h.Distance = double.MaxValue;
            string name = e.RowName(h), where = e.RowWhere(h);
            if (TextFit.Width(name) > WindowLayout.ColName - WindowLayout.Slack) wideName++;
            if (TextFit.Width(where) > WindowLayout.ColWhere - WindowLayout.Slack) wideWhere++;
            if (name.EndsWith("...")) cutNames++;
            if (where.EndsWith("...")) cutWhere++;
            if (name.EndsWith("...") || where.EndsWith("...")) cutRows++;
        }
        Console.WriteLine("  window: of " + table.All.Count + " places, " + cutNames + " names and " + cutWhere + " whereabouts are cut ("
            + (100.0 * (table.All.Count - cutRows) / table.All.Count).ToString("0.0", CultureInfo.InvariantCulture) + "% of rows whole)");
        Check("every place's name fits its column", wideName == 0, wideName.ToString());
        Check("every place's whereabouts fit theirs", wideWhere == 0, wideWhere.ToString());
        Check("most names are whole", cutNames > 0 && cutNames < table.All.Count / 4, cutNames + " of " + table.All.Count + " cut");
        int wideDist = 0;
        // the map is 49 km across, 69 km corner to corner
        foreach (double m in new double[] { 0, 1, 9, 99, 999, 999.6, 1000, 1608, 1609.4, 9999, 48000, 69300, 99949 })
            foreach (bool yards in new bool[] { false, true })
                if (TextFit.Width(Geo.FormatDistance(m, yards)) > WindowLayout.ColDist - WindowLayout.Slack) wideDist++;
        Check("every distance fits its column, and so does the question mark", wideDist == 0 && TextFit.Width("?") < WindowLayout.ColDist, wideDist.ToString());

        e.FindQuiet("assessment chamber");
        Check("(the search from the screenshot)", e.Results.Count >= 2, e.Results.Count.ToString());
        if (e.Results.Count > 0)
        {
            string name = e.RowName(e.Results[0]), where = e.RowWhere(e.Results[0]);
            Check("the row from the screenshot: cut with dots, not in the middle of a letter", name.StartsWith("Assessment Chamber (portal to Rynthid") && name.EndsWith("...")
                && where.StartsWith("Rynthid Training") && where.EndsWith("..."), name + " | " + where);
        }

        int wideQuest = 0, wideInfo = 0, cutQuests = 0, wideLine = 0, lost = 0, twoLines = 0, noCount = 0;
        Quest longStep = null, killTask = null;
        double room = WindowLayout.Inner - WindowLayout.Slack;
        foreach (Quest x in q.All)
        {
            QuestHit h = new QuestHit();
            h.Quest = x;
            string name = e.QuestRowName(h), info = e.QuestRowInfo(h);
            if (TextFit.Width(name) > WindowLayout.ColQuest - WindowLayout.Slack) wideQuest++;
            if (TextFit.Width(info) > WindowLayout.ColQuestInfo - WindowLayout.Slack) wideInfo++;
            if (name.EndsWith("...")) cutQuests++;
            for (int i = 0; i < x.Steps.Length; i++)
            {
                // the longest a step's line gets: on hold, with a count
                string words = "On hold. " + (i + 1) + " of " + x.Steps.Length + ": " + x.Steps[i].Text, count = " (999 of 999)", a, b;
                TextFit.Wrap(words, count, room, out a, out b);
                if (TextFit.Width(a) > room || TextFit.Width(b) > room) wideLine++;
                if (b.Length > 0) twoLines++;
                if (!(b.Length > 0 ? b : a).EndsWith("(999 of 999)")) noCount++;
                if (!b.EndsWith("..." + count) && (b.Length > 0 ? a + " " + b : a) != words + count) lost++;
                if (killTask == null && x.Kind == 'k' && i == 1 && x.Steps.Length == 3 && x.Steps[i].Kind == 'K' && x.Steps[i].Names.Length > 0
                    && TextFit.Width("2 of 3: " + x.Steps[i].Text) > room + 20) killTask = x;
            }
            if (longStep == null && x.Steps.Length > 1 && !x.Steps[0].WantsItem
                && TextFit.Width("1 of " + x.Steps.Length + ": " + x.Steps[0].Text) > room + 40) longStep = x;
        }
        Console.WriteLine("  window: of " + q.All.Count + " quest names, " + cutQuests + " are cut ("
            + (100.0 * (q.All.Count - cutQuests) / q.All.Count).ToString("0.0", CultureInfo.InvariantCulture) + "% whole); " + twoLines + " steps take two lines");
        Check("every quest's name fits its column", wideQuest == 0, wideQuest.ToString());
        Check("every quest's level and steps fit theirs, uncut", wideInfo == 0, wideInfo.ToString());
        Check("nine quest names in ten are whole", cutQuests > 0 && cutQuests < q.All.Count / 10, cutQuests + " of " + q.All.Count + " cut");
        Check("every step fits its two lines", wideLine == 0, wideLine.ToString());
        Check("a step is only shortened when two lines can't hold it", lost == 0 && twoLines > 1000, lost + " lost, " + twoLines + " on two lines");
        Check("a count is never what gets cut", noCount == 0, noCount.ToString());

        Check("(a kill task whose kill step takes two lines)", killTask != null);
        if (killTask != null)
        {
            e.StartQuest(killTask);
            e.Command("quest next");
            string one = e.QuestStepLine, two = e.QuestStepLine2;
            int heard = 0;
            EventHandler onChange = delegate { heard++; };
            e.Changed += onChange;
            e.ChatLine("You have killed 3 " + killTask.Steps[1].Names[0] + "s! You must kill " + killTask.Steps[1].Count + " to complete your task.");
            Check("a kill counted on the second line: the window hears of it", heard > 0 && two.Length > 0 && e.QuestStepLine2 != two
                && e.QuestStepLine2.EndsWith(" (3 of " + killTask.Steps[1].Count + ")") && TextFit.Width(e.QuestStepLine2) <= room, one + " | " + e.QuestStepLine2);
            e.Changed -= onChange;
            e.Command("quest clear");
        }

        Check("(a quest whose first step is longer than a line)", longStep != null);
        if (longStep != null)
        {
            e.StartQuest(longStep);
            string full = "1 of " + longStep.Steps.Length + ": " + longStep.Steps[0].Text;
            Check("the engine puts a long step on two lines", e.QuestStepLine2.Length > 0 && TextFit.Width(e.QuestStepLine) <= room && TextFit.Width(e.QuestStepLine2) <= room
                && full.StartsWith(e.QuestStepLine + " ") && e.QuestLine == TextFit.Cut(longStep.Name, room), e.QuestStepLine + " | " + e.QuestStepLine2);
            int changes = 0;
            e.Changed += delegate { changes++; };
            e.Command("quest clear");
            Check("dropped: both of the step's lines are empty again, and the window hears of it", e.QuestStepLine == "" && e.QuestStepLine2 == "" && changes > 0);
        }

        // a name of your own that is longer than the window
        e.Command("here The place where I left the cart with the broken wheel and the three sacks of flour that nobody ever came back for");
        Check("your own long name: the window's line is cut, the marker's isn't", e.TargetLine.EndsWith("...") && TextFit.Width(e.TargetLine) <= room
            && e.Target.Name.EndsWith("came back for"), e.TargetLine);
        e.Command("clear");
    }
}
