// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// MainView.cs - the plugin's window. Uses Virindi View Service when it's loaded (like VTank's window)
// and a plain Decal view otherwise, through Virindi's MetaViewWrappers.
using System;
using System.Collections.Generic;
using Decal.Adapter.Wrappers;
using MyClasses.MetaViewWrappers;

namespace WaypointMarker
{
    sealed class MainView : IDisposable
    {
        public delegate void ErrorSink(Exception ex);

        static readonly string[] IconNames = { "!  exclamation mark", "?  question mark", "Game contract icon" };

        readonly Engine engine;
        readonly ErrorSink log;
        IView view;
        IStaticText lblTarget, lblDistance, lblSize, lblQuest, lblQuestStep, lblQuestStep2;
        IButton btnSel, btnHere, btnClear, btnMap, btnFind, btnSmaller, btnBigger, btnTest, btnStatus;
        IButton btnQuestBack, btnQuestNext, btnQuestSteps, btnQuestResume, btnQuestClear, btnQuestFind;
        ITextBox txtFind, txtQuest;
        IList lstResults, lstQuests;
        ICheckBox chkIcon, chkDiamond, chkArrow, chkLabel, chkYards, chkClick, chkRoutes;
        ICombo cmbIcon;
        // the quest tracker's page: a search box, Refresh, and a notebook of its own with three lists
        INotebook nbMain, nbTrack;
        ITextBox txtTrack;
        IButton btnTrackRefresh;
        IStaticText lblTrack;
        ICheckBox chkTrackSend;
        readonly IList[] lstTrack = new IList[3];
        // the XP page (1.13): the picks of experience, a Refresh of its own for the quest list they go by, and a line under them
        IList lstXp;
        IButton btnXpRefresh;
        IStaticText lblXp;
        // 1.15: the Main page has two tabs of its own under the marked spot's lines and the mark buttons. Find is
        // the search box and its list; Favorites is a box for a name, two save buttons, the saved places and a line.
        INotebook nbMark;
        ITextBox txtFav;
        IButton btnFavMark, btnFavHere;
        IList lstFav;
        IStaticText lblFav;

        /// <summary>Where the Main, Tracker and XP pages are among the window's tabs: Main, Quests, Tracker, XP, Options.</summary>
        public const int MainPage = 0, TrackerPage = 2, XpPage = 3;
        /// <summary>Where Favorites is among the Main page's own tabs: Find, Favorites.</summary>
        public const int FavPage = 1;
        /// <summary>Rows with something to do (a timer that ran out, a kill task that is complete) are light green.</summary>
        static readonly System.Drawing.Color GoodColor = System.Drawing.Color.FromArgb(125, 240, 125);
        // a row's button (Restart, Hand in): gold, to tell it from the row's words
        static readonly System.Drawing.Color GoColor = System.Drawing.Color.FromArgb(255, 208, 72);

        bool loading;                       // we're setting controls ourselves: ignore their change events
        string shownTarget, shownDistance, shownSize, shownQuest, shownQuestStep, shownQuestStep2, shownTrackLine, shownXpLine, shownFavLine;
        List<XpRow> shownXp;                // what the XP list was last filled from
        List<FavRow> shownFav;              // what the Favorites list was last filled from
        List<SearchHit> shownResults;
        List<QuestHit> shownQuests;
        bool shownYards;
        // what each tracker list was last filled from, and how far its rows' words were up to date
        readonly List<TrackRow>[] shownTrack = new List<TrackRow>[3];
        readonly int[] shownTrackSerial = new int[3];
        readonly string[] shownTrackFilter = new string[3];
        readonly List<int>[] shownTrackTone = { new List<int>(), new List<int>(), new List<int>() };   // each row's color, as last set
        readonly List<string>[] shownTrackAct = { new List<string>(), new List<string>(), new List<string>() };   // each row's button, as last written
        readonly List<string>[] shownTrackName = { new List<string>(), new List<string>(), new List<string>() };  // each row's name, as last written
        int polledTop = -2, polledInner = -2, polledMark = -2;

        /// <summary>Returns null (and logs why) if the window can't be made. The plugin still works by commands.</summary>
        public static MainView TryCreate(PluginHost host, Engine engine, ErrorSink log)
        {
            try { return new MainView(host, engine, log); }
            catch (Exception ex) { log(ex); return null; }
        }

        MainView(PluginHost host, Engine engine, ErrorSink log)
        {
            this.engine = engine;
            this.log = log;
            view = ViewSystemSelector.CreateViewResource(host, "WaypointMarker.mainView.xml");

            lblTarget = (IStaticText)view["lblTarget"];
            lblDistance = (IStaticText)view["lblDistance"];
            lblSize = (IStaticText)view["lblSize"];
            btnSel = (IButton)view["btnSel"];
            btnHere = (IButton)view["btnHere"];
            btnClear = (IButton)view["btnClear"];
            btnMap = (IButton)view["btnMap"];
            btnFind = (IButton)view["btnFind"];
            btnSmaller = (IButton)view["btnSmaller"];
            btnBigger = (IButton)view["btnBigger"];
            btnTest = (IButton)view["btnTest"];
            btnStatus = (IButton)view["btnStatus"];
            txtFind = (ITextBox)view["txtFind"];
            lstResults = (IList)view["lstResults"];
            chkIcon = (ICheckBox)view["chkIcon"];
            chkDiamond = (ICheckBox)view["chkDiamond"];
            chkArrow = (ICheckBox)view["chkArrow"];
            chkLabel = (ICheckBox)view["chkLabel"];
            chkYards = (ICheckBox)view["chkYards"];
            chkClick = (ICheckBox)view["chkClick"];
            chkRoutes = (ICheckBox)view["chkRoutes"];
            cmbIcon = (ICombo)view["cmbIcon"];
            lblQuest = (IStaticText)view["lblQuest"];
            lblQuestStep = (IStaticText)view["lblQuestStep"];
            lblQuestStep2 = (IStaticText)view["lblQuestStep2"];
            btnQuestBack = (IButton)view["btnQuestBack"];
            btnQuestNext = (IButton)view["btnQuestNext"];
            btnQuestSteps = (IButton)view["btnQuestSteps"];
            btnQuestResume = (IButton)view["btnQuestResume"];
            btnQuestClear = (IButton)view["btnQuestClear"];
            btnQuestFind = (IButton)view["btnQuestFind"];
            txtQuest = (ITextBox)view["txtQuest"];
            lstQuests = (IList)view["lstQuests"];
            // The two notebooks are only asked which tab is open, so that a list nobody is looking at isn't
            // filled. A view system that won't hand one over costs that saving, not the window.
            try { nbMain = (INotebook)view["nbMain"]; } catch (Exception ex) { log(ex); }
            try { nbTrack = (INotebook)view["nbTrack"]; } catch (Exception ex) { log(ex); }
            try { nbMark = (INotebook)view["nbMark"]; } catch (Exception ex) { log(ex); }
            txtTrack = (ITextBox)view["txtTrack"];
            btnTrackRefresh = (IButton)view["btnTrackRefresh"];
            lblTrack = (IStaticText)view["lblTrack"];
            chkTrackSend = (ICheckBox)view["chkTrackSend"];
            lstTrack[0] = (IList)view["lstTimed"];            // in the order of the tracker's tabs (Engine.TrackTabs)
            lstTrack[1] = (IList)view["lstKillTask"];
            lstTrack[2] = (IList)view["lstOnce"];
            lstXp = (IList)view["lstXp"];
            btnXpRefresh = (IButton)view["btnXpRefresh"];
            lblXp = (IStaticText)view["lblXp"];
            txtFav = (ITextBox)view["txtFav"];
            btnFavMark = (IButton)view["btnFavMark"];
            btnFavHere = (IButton)view["btnFavHere"];
            lstFav = (IList)view["lstFav"];
            lblFav = (IStaticText)view["lblFav"];

            loading = true;
            foreach (string s in IconNames) cmbIcon.Add(s);
            loading = false;

            btnSel.Hit += delegate { Run("sel"); };
            btnHere.Hit += delegate { Run("here"); };
            btnClear.Hit += delegate { Run("clear"); };
            btnMap.Hit += delegate { Run("map"); };             // opens the map's window, or closes it
            btnFind.Hit += delegate { DoFind(); };
            btnTest.Hit += delegate { Run("test"); };
            btnStatus.Hit += delegate { Run("status"); };
            btnSmaller.Hit += delegate { Resize(-25); };
            btnBigger.Hit += delegate { Resize(25); };
            txtFind.End += delegate(object s, MVTextBoxEndEventArgs e) { if (e.Success) DoFind(); };
            lstResults.Click += new dClickedList(OnListClick);
            btnQuestBack.Hit += delegate { Run("quest back"); };
            btnQuestNext.Hit += delegate { Run("quest next"); };
            btnQuestSteps.Hit += delegate { Run("quest steps"); };
            btnQuestResume.Hit += delegate { Run("quest again"); };       // the marker back on the quest's step
            btnQuestClear.Hit += delegate { Run("quest clear"); };        // drops the quest; with none picked, empties the list
            btnQuestFind.Hit += delegate { DoQuestFind(); };
            txtQuest.End += delegate(object s, MVTextBoxEndEventArgs e) { if (e.Success) DoQuestFind(); };
            lstQuests.Click += new dClickedList(OnQuestClick);
            // the tracker: the lists follow the search box as you type; Refresh asks the engine for a new list
            txtTrack.Change += delegate(object s, MVTextBoxChangeEventArgs e) { DoTrackSearch(e.Text); };
            btnTrackRefresh.Hit += delegate { Run("tracker refresh"); };
            lstTrack[0].Click += delegate(object s, int row, int col) { OnTrackClick(0, row, col); };
            lstTrack[1].Click += delegate(object s, int row, int col) { OnTrackClick(1, row, col); };
            lstTrack[2].Click += delegate(object s, int row, int col) { OnTrackClick(2, row, col); };
            // the XP list goes by the same quest list: its Refresh is the tracker's
            btnXpRefresh.Hit += delegate { Run("tracker refresh"); };
            lstXp.Click += delegate(object s, int row, int col) { OnXpClick(row, col); };
            // Favorites: only the two buttons save. The box's "End" is not listened to: Virindi's box says it
            // whenever it loses the keyboard, so a click on Save here, or anywhere else, would save as well.
            btnFavMark.Hit += delegate { DoFavSave(false); };
            btnFavHere.Hit += delegate { DoFavSave(true); };
            lstFav.Click += delegate(object s, int row, int col) { OnFavClick(row, col); };
            if (nbMain != null) nbMain.Change += delegate { Refresh(false); };
            if (nbTrack != null) nbTrack.Change += delegate { Refresh(false); };
            if (nbMark != null) nbMark.Change += delegate { Refresh(false); };

            chkIcon.Change += delegate(object s, MVCheckBoxChangeEventArgs e) { Set(delegate { engine.Settings.ShowIcon = e.Checked; }); };
            chkDiamond.Change += delegate(object s, MVCheckBoxChangeEventArgs e) { Set(delegate { engine.Settings.ShowDiamond = e.Checked; }); };
            chkArrow.Change += delegate(object s, MVCheckBoxChangeEventArgs e) { Set(delegate { engine.Settings.ShowArrow = e.Checked; }); };
            chkLabel.Change += delegate(object s, MVCheckBoxChangeEventArgs e) { Set(delegate { engine.Settings.ShowLabel = e.Checked; }); };
            chkYards.Change += delegate(object s, MVCheckBoxChangeEventArgs e) { Set(delegate { engine.Settings.Yards = e.Checked; }); };
            chkClick.Change += delegate(object s, MVCheckBoxChangeEventArgs e) { Set(delegate { engine.Settings.ClickCoords = e.Checked; }); };
            chkRoutes.Change += delegate(object s, MVCheckBoxChangeEventArgs e) { Set(delegate { engine.Settings.Routes = e.Checked; }); };
            chkTrackSend.Change += delegate(object s, MVCheckBoxChangeEventArgs e) { Set(delegate { engine.Settings.TrackSend = e.Checked; }); };
            cmbIcon.Change += delegate(object s, MVIndexChangeEventArgs e)
            {
                if (e.Index >= 0 && e.Index < Settings.Icons.Length)
                    Set(delegate { engine.Settings.Icon = Settings.Icons[e.Index]; engine.Settings.ShowIcon = true; });
            };

            engine.Changed += OnChanged;
            Refresh(true);
        }

        delegate void Change();

        void Set(Change change)
        {
            if (loading) return;
            try
            {
                change();
                engine.Touch();
            }
            catch (Exception ex) { log(ex); }
        }

        void Run(string command)
        {
            try { engine.Command(command); }
            catch (Exception ex) { log(ex); }
        }

        void DoFind()
        {
            try { engine.FindQuiet(txtFind.Text); }
            catch (Exception ex) { log(ex); }
        }

        void DoQuestFind()
        {
            try { engine.FindQuestsQuiet(txtQuest.Text); }
            catch (Exception ex) { log(ex); }
        }

        void OnQuestClick(object sender, int row, int col)
        {
            try { engine.StartQuestResult(row); }
            catch (Exception ex) { log(ex); }
        }

        void DoTrackSearch(string text)
        {
            try { engine.TrackSearch(text); }
            catch (Exception ex) { log(ex); }
        }

        void OnTrackClick(int tab, int row, int col)
        {
            // the engine knows whether that cell is a row's button (Restart, Hand in) or just the row
            try { engine.TrackClick(tab, row, col); }
            catch (Exception ex) { log(ex); }
        }

        void OnXpClick(int row, int col)
        {
            // the engine knows whether that cell is the row's button (Go) or just the row
            try { engine.XpClick(row, col); }
            catch (Exception ex) { log(ex); }
        }

        /// <summary>Save mark and Save here: the place is kept under the name in the box, and the box is emptied when it was.</summary>
        void DoFavSave(bool here)
        {
            try
            {
                if (engine.FavSave(txtFav.Text, here)) txtFav.Text = "";
            }
            catch (Exception ex) { log(ex); }
        }

        void OnFavClick(int row, int col)
        {
            // the engine knows whether that cell is the row's button (Forget, then Sure?) or just the row
            try { engine.FavClick(row, col); }
            catch (Exception ex) { log(ex); }
        }

        /// <summary>The Timed and KillTask lists have a fourth column for a row's button; the Once list has none.</summary>
        static bool HasGo(int tab) { return tab < 2; }

        /// <summary>Which tab of a notebook is open; -1 when the view system won't say.</summary>
        static int Tab(INotebook book)
        {
            if (book == null) return -1;
            try { return book.ActiveTab; }
            catch { return -1; }
        }

        /// <summary>
        /// Called a few times a second. A tracker list is only filled while its tab is open (see Refresh), and
        /// not every view system says when a tab is opened: so the open tabs are looked at here as well.
        /// </summary>
        public void Poll()
        {
            if (view == null) return;
            int top = Tab(nbMain), inner = Tab(nbTrack), mark = Tab(nbMark);
            if (top == polledTop && inner == polledInner && mark == polledMark) return;
            polledTop = top;
            polledInner = inner;
            polledMark = mark;
            Refresh(false);
        }

        /// <summary>One of the tracker's lists: filled anew when its rows changed, else only the rows whose words did.</summary>
        void PaintTrack(int t)
        {
            List<TrackRow> rows = engine.TrackRows(t);
            IList list = lstTrack[t];
            if (!ReferenceEquals(shownTrack[t], rows))
            {
                // the same search as before (a new /myquests came in): stay where the list was scrolled to
                int scroll = 0;
                if (shownTrack[t] != null && shownTrackFilter[t] == engine.TrackFilter)
                    try { scroll = list.ScrollPosition; } catch { }
                list.Clear();
                shownTrackTone[t].Clear();
                shownTrackAct[t].Clear();
                shownTrackName[t].Clear();
                foreach (TrackRow r in rows)
                {
                    IListRow row = list.AddRow();
                    row[0][0] = r.Name;
                    row[1][0] = r.Status;
                    row[2][0] = r.Detail;
                    if (r.Tone == TrackRules.Good) Tint(row, true);
                    if (HasGo(t) && r.Action.Length > 0) Button(row, r.Action);
                    shownTrackTone[t].Add(r.Tone);
                    shownTrackAct[t].Add(r.Action);
                    shownTrackName[t].Add(r.Name);
                }
                if (scroll > 0)
                    try { list.ScrollPosition = scroll; } catch { }
                shownTrack[t] = rows;
                shownTrackFilter[t] = engine.TrackFilter;
            }
            else if (shownTrackSerial[t] != engine.TrackSerial)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    TrackRow r = rows[i];
                    if (r.Stamp <= shownTrackSerial[t]) continue;
                    IListRow row = list[i];
                    // the name only when it changes (1.13: a star's figure moves with your level)
                    if (shownTrackName[t][i] != r.Name)
                    {
                        row[0][0] = r.Name;
                        shownTrackName[t][i] = r.Name;
                    }
                    row[1][0] = r.Status;
                    row[2][0] = r.Detail;
                    // the button only when it changes (it comes when a timer runs out or a kill task is done)
                    if (HasGo(t) && shownTrackAct[t][i] != r.Action)
                    {
                        Button(row, r.Action);
                        shownTrackAct[t][i] = r.Action;
                    }
                    // the color only when it changes: a row left alone keeps the view's own text color
                    if (shownTrackTone[t][i] != r.Tone)
                    {
                        Tint(row, r.Tone == TrackRules.Good);
                        shownTrackTone[t][i] = r.Tone;
                    }
                }
            }
            shownTrackSerial[t] = engine.TrackSerial;
        }

        /// <summary>
        /// The XP list: filled anew when it has more rows than before, or fewer; else only the cells whose words
        /// changed are written (a wait counts down once a minute: one cell). The engine hands over a new list
        /// whenever anything in it changed.
        /// </summary>
        void PaintXp()
        {
            List<XpRow> rows = engine.XpRows;
            if (ReferenceEquals(shownXp, rows)) return;
            if (shownXp != null && shownXp.Count == rows.Count)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    XpRow r = rows[i], old = shownXp[i];
                    IListRow row = lstXp[i];
                    if (old.Name != r.Name) row[0][0] = r.Name;
                    if (old.Xp != r.Xp) row[1][0] = r.Xp;
                    if (old.Status != r.Status) row[2][0] = r.Status;
                    if (old.Action != r.Action) Button(row, r.Action);
                    if (old.Tone != r.Tone) Tint(row, r.Tone == TrackRules.Good);
                }
            }
            else
            {
                int scroll = 0;
                if (shownXp != null)
                    try { scroll = lstXp.ScrollPosition; } catch { }
                lstXp.Clear();
                foreach (XpRow r in rows)
                {
                    IListRow row = lstXp.AddRow();
                    row[0][0] = r.Name;
                    row[1][0] = r.Xp;
                    row[2][0] = r.Status;
                    if (r.Tone == TrackRules.Good) Tint(row, true);
                    if (r.Action.Length > 0) Button(row, r.Action);
                }
                if (scroll > 0)
                    try { lstXp.ScrollPosition = scroll; } catch { }
            }
            shownXp = rows;
        }

        /// <summary>
        /// The Favorites list: filled anew when it has more rows than before, or fewer; else only the cells whose
        /// words changed are written (a distance, as you walk; a button, when it asks "Sure?"). The engine hands
        /// over a new list whenever anything in it changed.
        /// </summary>
        void PaintFav()
        {
            List<FavRow> rows = engine.FavRows;
            if (ReferenceEquals(shownFav, rows)) return;
            if (shownFav != null && shownFav.Count == rows.Count)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    FavRow r = rows[i], old = shownFav[i];
                    IListRow row = lstFav[i];
                    if (old.Name != r.Name) row[0][0] = r.Name;
                    if (old.Where != r.Where) row[1][0] = r.Where;
                    if (old.Distance != r.Distance) row[2][0] = r.Distance;
                    if (old.Action != r.Action) Button(row, r.Action);
                }
            }
            else
            {
                int scroll = 0;
                if (shownFav != null)
                    try { scroll = lstFav.ScrollPosition; } catch { }
                lstFav.Clear();
                foreach (FavRow r in rows)
                {
                    IListRow row = lstFav.AddRow();
                    row[0][0] = r.Name;
                    row[1][0] = r.Where;
                    row[2][0] = r.Distance;
                    Button(row, r.Action);
                }
                if (scroll > 0)
                    try { lstFav.ScrollPosition = scroll; } catch { }
            }
            shownFav = rows;
        }

        /// <summary>A row's button: a word in the last column, in the color of things to click.</summary>
        static void Button(IListRow row, string words)
        {
            row[Engine.TrackGoColumn][0] = words;
            if (words.Length > 0) row[Engine.TrackGoColumn].Color = GoColor;
        }

        static void Tint(IListRow row, bool good)
        {
            for (int c = 0; c < 3; c++)
            {
                if (good) row[c].Color = GoodColor;
                else row[c].ResetColor();
            }
        }

        void Resize(int delta)
        {
            try
            {
                engine.Settings.SizePercent += delta;
                engine.Touch();
            }
            catch (Exception ex) { log(ex); }
        }

        void OnListClick(object sender, int row, int col)
        {
            try { engine.MarkResult(row); }
            catch (Exception ex) { log(ex); }
        }

        void OnChanged(object sender, EventArgs e)
        {
            Refresh(false);
        }

        /// <summary>Copies the engine's state into the controls. Cheap when nothing changed: it runs up to 10 times a second.</summary>
        public void Refresh(bool everything)
        {
            if (view == null) return;
            try
            {
                loading = true;
                if (everything || shownTarget != engine.TargetLine) lblTarget.Text = shownTarget = engine.TargetLine;
                if (everything || shownDistance != engine.DistanceLine) lblDistance.Text = shownDistance = engine.DistanceLine;

                Settings s = engine.Settings;
                string size = "Size: " + s.SizePercent + "%";
                if (everything || shownSize != size) lblSize.Text = shownSize = size;
                if (chkIcon.Checked != s.ShowIcon) chkIcon.Checked = s.ShowIcon;
                if (chkDiamond.Checked != s.ShowDiamond) chkDiamond.Checked = s.ShowDiamond;
                if (chkArrow.Checked != s.ShowArrow) chkArrow.Checked = s.ShowArrow;
                if (chkLabel.Checked != s.ShowLabel) chkLabel.Checked = s.ShowLabel;
                if (chkYards.Checked != s.Yards) chkYards.Checked = s.Yards;
                if (chkClick.Checked != s.ClickCoords) chkClick.Checked = s.ClickCoords;
                if (chkRoutes.Checked != s.Routes) chkRoutes.Checked = s.Routes;
                if (chkTrackSend.Checked != s.TrackSend) chkTrackSend.Checked = s.TrackSend;
                int icon = Array.IndexOf(Settings.Icons, s.Icon);
                if (icon >= 0 && cmbIcon.Selected != icon) cmbIcon.Selected = icon;

                if (everything || shownQuest != engine.QuestLine) lblQuest.Text = shownQuest = engine.QuestLine;
                if (everything || shownQuestStep != engine.QuestStepLine) lblQuestStep.Text = shownQuestStep = engine.QuestStepLine;
                if (everything || shownQuestStep2 != engine.QuestStepLine2) lblQuestStep2.Text = shownQuestStep2 = engine.QuestStepLine2;
                if (everything || !ReferenceEquals(shownQuests, engine.QuestResults))
                {
                    shownQuests = engine.QuestResults;
                    lstQuests.Clear();
                    foreach (QuestHit h in engine.QuestResults)
                    {
                        IListRow row = lstQuests.AddRow();
                        row[0][0] = engine.QuestRowName(h);
                        row[1][0] = engine.QuestRowInfo(h);
                    }
                }

                if (everything || !ReferenceEquals(shownResults, engine.Results) || shownYards != s.Yards)
                {
                    shownResults = engine.Results;
                    shownYards = s.Yards;
                    lstResults.Clear();
                    foreach (SearchHit h in engine.Results)
                    {
                        IListRow row = lstResults.AddRow();
                        row[0][0] = engine.RowName(h);
                        row[1][0] = engine.RowWhere(h);
                        row[2][0] = engine.RowDistance(h);
                    }
                }

                if (everything || shownTrackLine != engine.TrackLine) lblTrack.Text = shownTrackLine = engine.TrackLine;
                if (everything) for (int t = 0; t < 3; t++) shownTrack[t] = null;
                // A tracker list nobody is looking at waits until its tab is opened: a character with a thousand
                // quests has a long Once list, and filling a list takes time in the game's own thread.
                int top = Tab(nbMain), inner = Tab(nbTrack);
                if (top < 0 || top == TrackerPage)
                    for (int t = 0; t < 3; t++)
                        if (inner < 0 || inner == t) PaintTrack(t);

                // The XP list is worked out only while its tab is open: the engine is told, and answers with
                // rows that are up to date.
                if (everything) shownXp = null;
                bool xp = top < 0 || top == XpPage;
                engine.XpWatch(xp);
                if (everything || shownXpLine != engine.XpLine) lblXp.Text = shownXpLine = engine.XpLine;
                if (xp) PaintXp();

                // The Favorites list, likewise: kept up to date (the distances, as you walk) only while it is open.
                int mark = Tab(nbMark);
                bool fav = (top < 0 || top == MainPage) && (mark < 0 || mark == FavPage);
                engine.FavWatch(fav);
                if (everything || shownFavLine != engine.FavLine) lblFav.Text = shownFavLine = engine.FavLine;
                if (fav) PaintFav();
            }
            catch (Exception ex) { log(ex); }
            finally { loading = false; }
        }

        public void Dispose()
        {
            try { engine.Changed -= OnChanged; } catch { }
            try { if (view != null) view.Dispose(); } catch { }
            view = null;
        }
    }
}
