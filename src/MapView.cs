// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// MapView.cs - the map's window (1.16). A window of Virindi View Service that can be moved and resized: a row
// of buttons, the picture, and a line under it. Everything it shows is worked out by the engine (EngineMap.cs);
// this file only puts the engine's picture on the screen and tells the engine what the mouse did. The main
// window works with or without Virindi View Service; a picture that changes needs it, so the map does too.
// (VVS_STANDIN: the offline simulation compiles this file against stand-ins for Virindi's classes, tests/FakeVirindi.cs.)
using System;
using Decal.Adapter.Wrappers;
#if VVS_REFERENCED || VVS_STANDIN
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MyClasses.MetaViewWrappers;
using VirindiViewService;
using VirindiViewService.Controls;
#endif

namespace WaypointMarker
{
    /// <summary>
    /// What the plugin holds of the map's window. It names no Virindi type itself: the window proper is
    /// MapWindow below, made only once Virindi View Service is known to be running.
    /// </summary>
    sealed class MapView : IDisposable
    {
        public delegate void ErrorSink(Exception ex);

        internal interface IWindow : IDisposable
        {
            void Frame(int now);
        }

        IWindow window;

        /// <summary>Null when the window can't be made (why says so): the plugin goes on without a map window.</summary>
        public static MapView TryCreate(PluginHost host, Engine engine, ErrorSink log, out string why)
        {
            why = "";
#if VVS_REFERENCED || VVS_STANDIN
            try
            {
                if (!ViewSystemSelector.IsPresent(host, ViewSystemSelector.eViewSystem.VirindiViewService))
                {
                    why = "it isn't running";
                    return null;
                }
                MapView v = new MapView();
                v.window = Make(engine, log);
                return v;
            }
            catch (Exception ex)
            {
                log(ex);
                why = ex.GetType().Name + ": " + ex.Message;
                return null;
            }
#else
            why = "this build has no support for it";
            return null;
#endif
        }

#if VVS_REFERENCED || VVS_STANDIN
        // (in a method of its own that is never folded into its caller: it is the first to name a Virindi type)
        [MethodImpl(MethodImplOptions.NoInlining)]
        static IWindow Make(Engine engine, ErrorSink log)
        {
            return new MapWindow(engine, log);
        }
#endif

        /// <summary>Called every frame of the game.</summary>
        public void Frame(int now)
        {
            if (window != null) window.Frame(now);
        }

        public void Dispose()
        {
            IWindow w = window;
            window = null;
            if (w != null) w.Dispose();
        }
    }

#if VVS_REFERENCED || VVS_STANDIN
    sealed class MapWindow : MapView.IWindow
    {
        /// <summary>How often the picture is asked for while the window is open, and while the mouse is pulling it.</summary>
        public const int FrameMs = 150, DragMs = 50;
        public const int StartWidth = 430, StartHeight = 436, MinWidth = 396, MinHeight = 220;     // (1.19: 36 taller, for two rows of filters)
        public const int BarHeight = 24, LineHeight = 18;
        /// <summary>1.19: a row of the filters' boxes under the buttons (as many rows as the window's width needs).</summary>
        public const int FilterHeight = 18;

        readonly Engine engine;
        readonly MapView.ErrorSink log;
        HudView view;
        HudFixedLayout layout;
        MapSurface picture;
        HudStaticText line;
        HudButton btnOut, btnIn, btnMe, btnMark, btnUp, btnDown, btnClose;
        HudCheckBox[] filters;                      // 1.19: a box for each of the engine's filters, in its order
        int[] filterWidths;
        Bitmap bitmap;
        int nextFrame, pictureW, pictureH, errors;
        bool loading, shownOpen, wasPulling;
        string shownLine;

        /// <summary>The picture's own control: it hears the mouse, and where its button was let go.</summary>
        sealed class MapSurface : HudPictureBox
        {
            public MapWindow Owner;

            // (the mouse comes in the window's pixels; the engine wants the picture's)
            Point Local(Point pt)
            {
                Rectangle r = ClipRegion;
                return new Point(pt.X - r.Left, pt.Y - r.Top);
            }

            public override void MouseDown(Point pt)
            {
                base.MouseDown(pt);
                if (Owner != null) Owner.Mouse(0, Local(pt), 0);
            }

            public override void MouseMove(Point pt)
            {
                base.MouseMove(pt);
                if (Owner != null) Owner.Mouse(1, Local(pt), 0);
            }

            public override void MouseUp(Point pt, Point orig)
            {
                base.MouseUp(pt, orig);
                if (Owner != null) Owner.Mouse(2, Local(pt), 0);
            }

            public override void MouseWheel(Point pt, int amt)
            {
                base.MouseWheel(pt, amt);
                if (Owner != null) Owner.Mouse(3, Local(pt), amt);
            }
        }

        public MapWindow(Engine engine, MapView.ErrorSink log)
        {
            this.engine = engine;
            this.log = log;
            // (a window with a key of its own: Virindi remembers where it stood)
            view = new HudView("Waypoint Map", StartWidth, StartHeight, new ACImage(0x06000000 + 28630), false, "WaypointMarker.Map");
            view.Visible = false;
            view.UserResizeable = true;
            view.UserMinimizable = false;
            view.MinimumClientArea = new Size(MinWidth, MinHeight);

            layout = new HudFixedLayout();
            view.Controls.HeadControl = layout;
            int x = 4;
            btnOut = Button("-", ref x, 22);
            btnIn = Button("+", ref x, 22);
            x += 4;
            btnMe = Button("Me", ref x, 32);
            btnMark = Button("Mark", ref x, 42);
            x += 4;
            btnUp = Button("Up", ref x, 30);
            btnDown = Button("Dn", ref x, 30);
            x += 6;
            btnClose = Button("Close", ref x, 48);
            // the filters: what the map shows, each kind with a box, in rows under the buttons
            string[] words = engine.MapFilterWords;
            filters = new HudCheckBox[words.Length];
            filterWidths = new int[words.Length];
            for (int i = 0; i < words.Length; i++)
            {
                HudCheckBox box = new HudCheckBox();
                box.Text = words[i];
                filterWidths[i] = BoxWidth(words[i]);
                layout.AddControl(box, new Rectangle(4, BarHeight, filterWidths[i], FilterHeight - 2));
                filters[i] = box;
                int filter = i;                     // (each box tells the engine of its own filter)
                box.Change += delegate { Tick(delegate { engine.MapShow(filter, box.Checked); }); };
            }
            picture = new MapSurface();
            picture.Owner = this;
            line = new HudStaticText();
            line.Text = "";
            layout.AddControl(picture, new Rectangle(0, BarHeight, StartWidth, StartHeight - BarHeight - LineHeight));
            layout.AddControl(line, new Rectangle(4, StartHeight - LineHeight, StartWidth - 8, LineHeight - 2));
            Place();

            btnOut.Hit += delegate { Press("out"); };
            btnIn.Hit += delegate { Press("in"); };
            btnMe.Hit += delegate { Press("me"); };
            btnMark.Hit += delegate { Press("mark"); };
            btnUp.Hit += delegate { Press("up"); };
            btnDown.Hit += delegate { Press("down"); };
            btnClose.Hit += delegate { Shut(); };
            view.Resize += delegate { try { Place(); nextFrame = 0; } catch (Exception ex) { Fail(ex); } };
            view.VisibleChanged += delegate
            {
                // closed with its own button: the engine is told
                try
                {
                    if (view == null || view.Visible == shownOpen) return;
                    shownOpen = view.Visible;
                    engine.MapShown(shownOpen);
                    nextFrame = 0;
                }
                catch (Exception ex) { Fail(ex); }
            };
            engine.Changed += OnChanged;
            Sync();
        }

        HudButton Button(string text, ref int x, int width)
        {
            HudButton b = new HudButton();
            b.Text = text;
            layout.AddControl(b, new Rectangle(x, 2, width, BarHeight - 4));
            x += width + 2;
            return b;
        }

        /// <summary>A box wide enough for its word: the box itself and seven pixels a letter.</summary>
        public static int BoxWidth(string text)
        {
            return 20 + 7 * text.Length;
        }

        /// <summary>
        /// The filters' boxes in rows under the buttons, as many to a row as the window's width takes, then the
        /// picture and the line under it, fitted to the window as it is now.
        /// </summary>
        void Place()
        {
            Size area = view.ClientArea;
            int w = Math.Max(MinWidth, area.Width), h = Math.Max(MinHeight, area.Height);
            int fx = 4, fy = BarHeight;
            for (int i = 0; i < filters.Length; i++)
            {
                if (fx + filterWidths[i] > w - 4) { fx = 4; fy += FilterHeight; }      // (no box is wider than the narrowest window)
                layout.SetControlRect(filters[i], new Rectangle(fx, fy + 1, filterWidths[i], FilterHeight - 2));
                fx += filterWidths[i] + 4;
            }
            int top = fy + (filters.Length > 0 ? FilterHeight : 0);
            pictureW = w;
            pictureH = h - top - LineHeight;
            layout.SetControlRect(picture, new Rectangle(0, top, pictureW, pictureH));
            layout.SetControlRect(line, new Rectangle(4, h - LineHeight, w - 8, LineHeight - 2));
        }

        delegate void Change();

        void Tick(Change change)
        {
            if (loading) return;
            try
            {
                change();
                nextFrame = 0;
            }
            catch (Exception ex) { Fail(ex); }
        }

        /// <summary>The Close button: the same as the window's own close box, whether or not Virindi says the window went.</summary>
        void Shut()
        {
            try
            {
                view.Visible = false;
                if (shownOpen) { shownOpen = false; engine.MapShown(false); }
                nextFrame = 0;
            }
            catch (Exception ex) { Fail(ex); }
        }

        void Press(string which)
        {
            try
            {
                engine.MapButton(which);
                nextFrame = 0;
            }
            catch (Exception ex) { Fail(ex); }
        }

        void Fail(Exception ex)
        {
            // one that comes back with every frame is written down a few times, not forever
            if (errors++ < 5) log(ex);
            // ...and said where it can be seen: on the line under the map, and in /wp status
            try
            {
                engine.MapFailed(ex.GetType().Name + ": " + ex.Message);
                string text = "The map ran into an error (" + ex.GetType().Name + "). /wp status and errors.txt say more.";
                if (line != null && text != shownLine) line.Text = shownLine = text;
            }
            catch { }
        }

        void OnChanged(object sender, EventArgs e)
        {
            try { Sync(); }
            catch (Exception ex) { Fail(ex); }
        }

        /// <summary>The window open or closed as the engine wants it, and the filters' boxes as the settings have them.</summary>
        void Sync()
        {
            if (view == null) return;
            loading = true;
            try
            {
                if (engine.MapWanted != shownOpen)
                {
                    shownOpen = engine.MapWanted;
                    view.Visible = shownOpen;
                    nextFrame = 0;
                }
                for (int i = 0; i < filters.Length; i++)
                {
                    bool on = engine.MapShows(i);
                    if (filters[i].Checked != on) filters[i].Checked = on;
                }
            }
            finally { loading = false; }
        }

        /// <summary>What the mouse did on the picture, passed on: 0 its button went down, 1 it moved, 2 the button came up, 3 the wheel.</summary>
        void Mouse(int what, Point at, int amount)
        {
            try
            {
                switch (what)
                {
                    case 0: engine.MapMouseDown(at.X, at.Y); break;
                    case 1:
                        {
                            engine.MapMouseMove(at.X, at.Y);
                            // a pull that has just begun shows at once (and then quicker than the usual pace); a move alone needs no hurry
                            bool pulling = engine.MapPulling;
                            if (pulling && !wasPulling) nextFrame = 0;
                            wasPulling = pulling;
                            return;
                        }
                    case 2: engine.MapMouseUp(at.X, at.Y); break;
                    case 3:
                        {
                            // (a notch of the wheel is 120; one that tells less at a time still zooms a step)
                            int steps = amount / 120;
                            if (steps == 0) steps = amount > 0 ? 1 : amount < 0 ? -1 : 0;
                            engine.MapZoom(steps, at.X, at.Y);
                            break;
                        }
                }
                nextFrame = 0;
            }
            catch (Exception ex) { Fail(ex); }
        }

        /// <summary>Every frame of the game: a few times a second, while the window is open, the engine is asked for a new picture.</summary>
        public void Frame(int now)
        {
            if (view == null || !shownOpen) return;
            if (nextFrame != 0 && unchecked(now - nextFrame) < 0) return;
            nextFrame = unchecked(now + (engine.MapPulling ? DragMs : FrameMs));
            if (nextFrame == 0) nextFrame = 1;
            try
            {
                if (pictureW < 16 || pictureH < 16) Place();
                int[] px = engine.MapFrame(pictureW, pictureH, now);
                if (px != null)
                {
                    bool shown = false;
                    try { Show(px, engine.MapWidth, engine.MapHeight); shown = true; }
                    finally { if (!shown) engine.MapNotShown(); }     // (it is tried again with the next beat)
                }
                string text = engine.MapStatusLine;
                if (text != shownLine) line.Text = shownLine = text;
            }
            catch (Exception ex) { Fail(ex); }
        }

        void Show(int[] px, int w, int h)
        {
            if (w < 1 || h < 1 || px.Length < w * h) return;
            if (bitmap == null || bitmap.Width != w || bitmap.Height != h)
            {
                if (bitmap != null) bitmap.Dispose();
                bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            }
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                if (data.Stride == w * 4) Marshal.Copy(px, 0, data.Scan0, w * h);
                else
                    for (int y = 0; y < h; y++)
                        Marshal.Copy(px, y * w, new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), w);
            }
            finally { bitmap.UnlockBits(data); }
            // (the picture box takes a copy of the bitmap and lets go of the copy it had)
            picture.Image = new ACImage(bitmap);
        }

        public void Dispose()
        {
            try { engine.Changed -= OnChanged; } catch { }
            try { if (picture != null) picture.Owner = null; } catch { }
            try { if (view != null) view.Dispose(); } catch { }
            try { if (bitmap != null) bitmap.Dispose(); } catch { }
            view = null;
            bitmap = null;
        }
    }
#endif
}
