// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// FakeViews.cs - a stand-in for the window's controls, so that the real MainView.cs runs in the simulation
// against the real res/mainView.xml (1.6).
//
// MainView.cs talks to Virindi's MetaViewWrappers: interfaces (src/VirindiViews/Wrapper.cs, compiled in here
// as it is) with one set of classes behind them for Virindi View Service and one for Decal's own views. This
// file is a third set that draws nothing: it reads the layout the way those do (a notebook's pages, layouts,
// controls by name, a notebook inside a page), keeps what the plugin puts into each control, and lets a test
// press a button, type in a box, open a tab or click a row.
// What it can't show is how Virindi View Service lays the thing out: only the game shows that.
using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using Decal.Adapter.Wrappers;

namespace System.Drawing
{
    // Just enough of these for the wrapper interfaces to compile (see Rectangle in FakeDecal.cs).
    public struct Point
    {
        public int X, Y;
        public Point(int x, int y) { X = x; Y = y; }
    }

    public struct Size
    {
        public int Width, Height;
        public Size(int width, int height) { Width = width; Height = height; }
    }

    public struct Color
    {
        int argb;
        public static Color FromArgb(int red, int green, int blue) { Color c; c.argb = unchecked((int)0xFF000000) | (red << 16) | (green << 8) | blue; return c; }
        public static Color White { get { return FromArgb(255, 255, 255); } }
        public static Color Black { get { return FromArgb(0, 0, 0); } }
        public int R { get { return (argb >> 16) & 255; } }
        public int G { get { return (argb >> 8) & 255; } }
        public int B { get { return argb & 255; } }
        public bool IsEmpty { get { return argb == 0; } }
        public override string ToString() { return IsEmpty ? "none" : R + "," + G + "," + B; }
    }
}

namespace MyClasses.MetaViewWrappers
{
    /// <summary>What MainView asks for its window. The real one picks Virindi View Service or Decal; this one makes a FakeView.</summary>
    static class ViewSystemSelector
    {
        public enum eViewSystem { DecalInject, VirindiViewService }

        // ---- test side
        public static int Created, Disposed;
        public static bool FailCreate;
        /// <summary>Controls the next window won't hand over when asked for by name, as if its view system had none such.</summary>
        public static readonly List<string> Withheld = new List<string>();
        /// <summary>The window made last.</summary>
        public static FakeView Last;
        /// <summary>Is Virindi View Service running? (1.16: the map's window asks; the stand-in for what it then uses is FakeVirindi.cs.)</summary>
        public static bool Virindi = true;
        public static bool IsPresent(PluginHost host, eViewSystem system) { return system == eViewSystem.DecalInject || Virindi; }

        public static IView CreateViewResource(PluginHost host, string resource)
        {
            if (FailCreate) throw new InvalidOperationException("no window today");
            string xml;
            using (Stream s = typeof(ViewSystemSelector).Assembly.GetManifestResourceStream(resource))
            {
                if (s == null) throw new FileNotFoundException("no such layout in the DLL: " + resource);
                using (StreamReader r = new StreamReader(s)) xml = r.ReadToEnd();
            }
            Created++;
            Last = new FakeView(xml);
            return Last;
        }
    }

    class FakeControl : IControl
    {
        public string FakeName = "";
        /// <summary>The notebooks this control is inside of, outermost first, and which page of each it stands on.</summary>
        public readonly List<FakeNotebook> Books = new List<FakeNotebook>();
        public readonly List<int> Pages = new List<int>();
        bool visible = true;
        string tip = "";
        System.Drawing.Rectangle where;

        public string Name { get { return FakeName; } }
        public bool Visible { get { return visible; } set { visible = value; } }
        public string TooltipText { get { return tip; } set { tip = value; } }
        public int Id { get { return 0; } }
        public System.Drawing.Rectangle LayoutPosition { get { return where; } set { where = value; } }
        public virtual void Dispose() { }

        /// <summary>Can the player see it: is every tab it is behind the open one?</summary>
        public bool Showing
        {
            get
            {
                for (int i = 0; i < Books.Count; i++) if (Books[i].ActiveTab != Pages[i]) return false;
                return visible;
            }
        }
    }

    sealed class FakeButton : FakeControl, IButton
    {
        string text = "";
        System.Drawing.Color color;
        public string Text { get { return text; } set { text = value; } }
        public event EventHandler Hit;
        public event EventHandler<MVControlEventArgs> Click;
        public System.Drawing.Color TextColor { get { return color; } set { color = value; } }

        /// <summary>The player clicks the button.</summary>
        public void Press()
        {
            FakeTextBox.Blur();
            if (Hit != null) Hit(this, EventArgs.Empty);
            if (Click != null) Click(this, null);
        }
    }

    sealed class FakeCheckBox : FakeControl, ICheckBox
    {
        string text = "";
        bool on;
        public string Text { get { return text; } set { text = value; } }
        public event EventHandler<MVCheckBoxChangeEventArgs> Change;
        public event EventHandler Change_Old;

        // Like Virindi's box, this one says "changed" when the plugin sets it too, not only when the player clicks.
        public bool Checked
        {
            get { return on; }
            set
            {
                if (on == value) return;
                on = value;
                if (Change != null) Change(this, new MVCheckBoxChangeEventArgs(0, value));
                if (Change_Old != null) Change_Old(this, EventArgs.Empty);
            }
        }

        internal void Start(bool value) { on = value; }
        /// <summary>The player clicks the box.</summary>
        public void Tick() { FakeTextBox.Blur(); Checked = !on; }
    }

    sealed class FakeTextBox : FakeControl, ITextBox
    {
        string text = "";
        int caret;
        public event EventHandler<MVTextBoxChangeEventArgs> Change;
        public event EventHandler Change_Old;
        public event EventHandler<MVTextBoxEndEventArgs> End;
        public int Caret { get { return caret; } set { caret = value; } }

        public string Text
        {
            get { return text; }
            set
            {
                if (text == value) return;
                text = value ?? "";
                if (Change != null) Change(this, new MVTextBoxChangeEventArgs(0, text));
                if (Change_Old != null) Change_Old(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// The box the player is typing in. Like Virindi's box, this one says "End" when it loses the keyboard:
        /// on Enter, and just as much on a click anywhere else (1.15: a button, a row, a tab, another box).
        /// </summary>
        public static FakeTextBox Focused;

        /// <summary>The player clicks somewhere else: a box that had the keyboard says its editing has ended.</summary>
        public static void Blur()
        {
            FakeTextBox was = Focused;
            Focused = null;
            if (was != null && was.End != null) was.End(was, new MVTextBoxEndEventArgs(0, true));
        }

        /// <summary>The player types: the box says "changed" after every key.</summary>
        public void Type(string all)
        {
            if (Focused != this)
            {
                Blur();
                Focused = this;
            }
            // from what is there to what is wanted, a key at a time: backspaces, then letters
            while (text.Length > 0 && !all.StartsWith(text, StringComparison.Ordinal)) Text = text.Substring(0, text.Length - 1);
            for (int i = text.Length; i < all.Length; i++) Text = all.Substring(0, i + 1);
        }

        /// <summary>The player presses Enter in the box: it gives the keyboard back.</summary>
        public void Enter()
        {
            if (Focused != this) Blur();
            Focused = this;
            Blur();
        }
    }

    sealed class FakeCombo : FakeControl, ICombo, IComboIndexer, IComboDataIndexer
    {
        readonly List<string> items = new List<string>();
        readonly List<object> data = new List<object>();
        int selected;
        public event EventHandler<MVIndexChangeEventArgs> Change;
        public event EventHandler Change_Old;
        public IComboIndexer Text { get { return this; } }
        public IComboDataIndexer Data { get { return this; } }
        string IComboIndexer.this[int index] { get { return items[index]; } set { items[index] = value; } }
        object IComboDataIndexer.this[int index] { get { return data[index]; } set { data[index] = value; } }
        public int Count { get { return items.Count; } }
        public int Selected
        {
            get { return selected; }
            set
            {
                if (selected == value) return;
                selected = value;
                if (Change != null) Change(this, new MVIndexChangeEventArgs(0, value));
                if (Change_Old != null) Change_Old(this, EventArgs.Empty);
            }
        }
        public void Add(string text) { Add(text, null); }
        public void Add(string text, object obj) { items.Add(text); data.Add(obj); }
        public void Insert(int index, string text) { items.Insert(index, text); data.Insert(index, null); }
        public void RemoveAt(int index) { items.RemoveAt(index); data.RemoveAt(index); }
        public void Remove(int index) { RemoveAt(index); }
        public void Clear() { items.Clear(); data.Clear(); }
        public string Item(int i) { return items[i]; }
    }

    sealed class FakeStaticText : FakeControl, IStaticText
    {
        string text = "";
        public string Text { get { return text; } set { text = value; } }
#pragma warning disable 0067
        public event EventHandler<MVControlEventArgs> Click;
#pragma warning restore 0067
    }

    sealed class FakeNotebook : FakeControl, INotebook
    {
        public readonly List<string> Labels = new List<string>();
        int active;
        public event EventHandler<MVIndexChangeEventArgs> Change;
        /// <summary>A view system that doesn't say when a tab is opened: the plugin has to look for itself.</summary>
        public bool Mute;
        /// <summary>...or one that can't even say which tab is open.</summary>
        public bool Blind;

        public int ActiveTab
        {
            get { if (Blind) throw new InvalidOperationException("this notebook won't say"); return active; }
            set
            {
                if (active == value) return;
                active = value;
                if (!Mute && Change != null) Change(this, new MVIndexChangeEventArgs(0, value));
            }
        }

        /// <summary>The player clicks a tab, by its label.</summary>
        public void Open(string label)
        {
            FakeTextBox.Blur();
            int i = Labels.IndexOf(label);
            if (i < 0) throw new ArgumentException("no tab called " + label);
            ActiveTab = i;
        }
    }

    sealed class FakeList : FakeControl, IList
    {
        public sealed class Cell : IListCell
        {
            public string Text = "";
            public System.Drawing.Color Tint;       // "none" until the plugin colors it
            public int Sets;                        // how often the plugin wrote to this cell
            int width;
            public System.Drawing.Color Color { get { return Tint; } set { Tint = value; Sets++; } }
            public int Width { get { return width; } set { width = value; } }
            public object this[int subval]
            {
                get { return Text; }
                set { if (subval != 0) throw new ArgumentOutOfRangeException("subval"); Text = (string)value; Sets++; }
            }
            public void ResetColor() { Tint = new System.Drawing.Color(); Sets++; }
        }

        public sealed class Row : IListRow
        {
            public readonly Cell[] Cells;
            public Row(int columns) { Cells = new Cell[columns]; for (int i = 0; i < columns; i++) Cells[i] = new Cell(); }
            public IListCell this[int col] { get { return Cells[col]; } }
        }

        public readonly List<Row> Rows = new List<Row>();
        public readonly List<int> ColumnWidths = new List<int>();
        public int Clears, Added;                  // how often the plugin emptied the list, and rows it ever added
        int scroll;
#pragma warning disable 0067
        public event EventHandler<MVListSelectEventArgs> Selected;
#pragma warning restore 0067
        public event dClickedList Click;

        public void Clear() { Rows.Clear(); Clears++; scroll = 0; }
        public IListRow this[int row] { get { return Rows[row]; } }
        public IListRow AddRow() { Row r = new Row(ColumnWidths.Count); Rows.Add(r); Added++; return r; }
        public IListRow Add() { return AddRow(); }
        public IListRow InsertRow(int pos) { Row r = new Row(ColumnWidths.Count); Rows.Insert(pos, r); Added++; return r; }
        public IListRow Insert(int pos) { return InsertRow(pos); }
        public int RowCount { get { return Rows.Count; } }
        public void RemoveRow(int index) { Rows.RemoveAt(index); }
        public void Delete(int index) { RemoveRow(index); }
        public int ColCount { get { return ColumnWidths.Count; } }
        public int ScrollPosition { get { return scroll; } set { scroll = value; } }

        /// <summary>The player clicks a row.</summary>
        public void ClickRow(int row, int col) { FakeTextBox.Blur(); if (Click != null) Click(this, row, col); }

        /// <summary>
        /// A row as the player reads it: "name | status | detail", and where a list has a fourth column and the
        /// row has a word in it (its button), that word in brackets after them: "name | status | detail [Restart]".
        /// </summary>
        public string Line(int row)
        {
            List<string> t = new List<string>();
            Cell[] cells = Rows[row].Cells;
            for (int i = 0; i < cells.Length && i < 3; i++) t.Add(cells[i].Text);
            string line = string.Join(" | ", t.ToArray());
            for (int i = 3; i < cells.Length; i++) if (cells[i].Text.Length > 0) line += " [" + cells[i].Text + "]";
            return line;
        }

        /// <summary>The first column of every row, comma separated.</summary>
        public string First()
        {
            List<string> t = new List<string>();
            foreach (Row r in Rows) t.Add(r.Cells[0].Text);
            return string.Join(", ", t.ToArray());
        }
    }

    /// <summary>A window made from the layout: every named control, found by its name like the real view finds it.</summary>
    sealed class FakeView : IView
    {
        readonly Dictionary<string, FakeControl> named = new Dictionary<string, FakeControl>();
        public string FakeTitle = "";
        public int Width, Height, Icon;
        public bool IsDisposed;
        bool visible, activated;
        System.Drawing.Point location;

        public FakeView(string xml)
        {
            XmlDocument doc = new XmlDocument();
            doc.LoadXml(xml);
            XmlElement view = doc.DocumentElement;
            if (view.Name != "view") throw new InvalidOperationException("the layout's root is not <view>");
            FakeTitle = view.GetAttribute("title");
            Width = int.Parse(view.GetAttribute("width"));
            Height = int.Parse(view.GetAttribute("height"));
            int.TryParse(view.GetAttribute("icon"), out Icon);
            foreach (XmlNode n in view.ChildNodes)
                if (n is XmlElement) Read((XmlElement)n, new List<FakeNotebook>(), new List<int>());
        }

        void Read(XmlElement el, List<FakeNotebook> books, List<int> pages)
        {
            if (el.Name != "control") throw new InvalidOperationException("unexpected <" + el.Name + "> in the layout");
            string kind = el.GetAttribute("progid");
            FakeControl made;
            switch (kind)
            {
                case "DecalControls.Notebook":
                    {
                        FakeNotebook book = new FakeNotebook();
                        made = book;
                        foreach (XmlNode p in el.ChildNodes)
                        {
                            XmlElement page = p as XmlElement;
                            if (page == null) continue;
                            if (page.Name != "page") throw new InvalidOperationException("a notebook holds pages, not <" + page.Name + ">");
                            book.Labels.Add(page.GetAttribute("label"));
                            List<FakeNotebook> b2 = new List<FakeNotebook>(books);
                            List<int> p2 = new List<int>(pages);
                            b2.Add(book);
                            p2.Add(book.Labels.Count - 1);
                            foreach (XmlNode c in page.ChildNodes)
                                if (c is XmlElement) Read((XmlElement)c, b2, p2);
                        }
                        break;
                    }
                case "DecalControls.FixedLayout":
                    made = new FakeControl();
                    foreach (XmlNode c in el.ChildNodes)
                        if (c is XmlElement) Read((XmlElement)c, books, pages);
                    break;
                case "DecalControls.PushButton":
                    {
                        FakeButton b = new FakeButton();
                        b.Text = el.GetAttribute("text");
                        made = b;
                        break;
                    }
                case "DecalControls.StaticText":
                    {
                        FakeStaticText t = new FakeStaticText();
                        t.Text = el.GetAttribute("text");
                        made = t;
                        break;
                    }
                case "DecalControls.Edit":
                    made = new FakeTextBox();
                    break;
                case "DecalControls.CheckBox":
                    {
                        FakeCheckBox c = new FakeCheckBox();
                        c.Text = el.GetAttribute("text");
                        c.Start(el.GetAttribute("checked") == "true");
                        made = c;
                        break;
                    }
                case "DecalControls.Choice":
                    made = new FakeCombo();
                    break;
                case "DecalControls.List":
                    {
                        FakeList l = new FakeList();
                        foreach (XmlNode c in el.ChildNodes)
                        {
                            XmlElement col = c as XmlElement;
                            if (col == null) continue;
                            if (col.Name != "column") throw new InvalidOperationException("a list holds columns, not <" + col.Name + ">");
                            l.ColumnWidths.Add(int.Parse(col.GetAttribute("fixedwidth")));
                        }
                        made = l;
                        break;
                    }
                default:
                    throw new InvalidOperationException("a control this stand-in doesn't know: " + kind);
            }
            made.Books.AddRange(books);
            made.Pages.AddRange(pages);
            if (el.HasAttribute("left"))
                made.LayoutPosition = new System.Drawing.Rectangle(int.Parse(el.GetAttribute("left")), int.Parse(el.GetAttribute("top")),
                                                                   int.Parse(el.GetAttribute("width")), int.Parse(el.GetAttribute("height")));
            string name = el.GetAttribute("name");
            if (name.Length > 0)
            {
                if (named.ContainsKey(name)) throw new InvalidOperationException("two controls called " + name);
                made.FakeName = name;
                named[name] = made;
            }
        }

        // ---- test side
        public int Controls { get { return named.Count; } }
        public bool Has(string name) { return named.ContainsKey(name); }
        public FakeButton Button(string name) { return (FakeButton)named[name]; }
        public FakeCheckBox Box(string name) { return (FakeCheckBox)named[name]; }
        public FakeTextBox Edit(string name) { return (FakeTextBox)named[name]; }
        public FakeStaticText Label(string name) { return (FakeStaticText)named[name]; }
        public FakeList List(string name) { return (FakeList)named[name]; }
        public FakeNotebook Book(string name) { return (FakeNotebook)named[name]; }
        public FakeCombo Combo(string name) { return (FakeCombo)named[name]; }

        // ---- IView
        public void Initialize(PluginHost p, string pXML) { }
        public void InitializeRawXML(PluginHost p, string pXML) { }
        public void Initialize(PluginHost p, string pXML, string pWindowKey) { }
        public void InitializeRawXML(PluginHost p, string pXML, string pWindowKey) { }
        public void SetIcon(int icon, int iconlibrary) { Icon = icon; }
        public void SetIcon(int portalicon) { Icon = portalicon; }
        public string Title { get { return FakeTitle; } set { FakeTitle = value; } }
        public bool Visible { get { return visible; } set { visible = value; } }
        public ViewSystemSelector.eViewSystem ViewType { get { return ViewSystemSelector.eViewSystem.VirindiViewService; } }
        public System.Drawing.Point Location { get { return location; } set { location = value; } }
        public System.Drawing.Rectangle Position { get { return new System.Drawing.Rectangle(location.X, location.Y, Width, Height); } set { } }
        public System.Drawing.Size Size { get { return new System.Drawing.Size(Width, Height); } }
        // the real views throw when asked for a control the layout doesn't have; so does this one
        public IControl this[string id]
        {
            get
            {
                if (ViewSystemSelector.Withheld.Contains(id)) throw new KeyNotFoundException("this view has no control called " + id);
                return named[id];
            }
        }
        public void Activate() { activated = true; }
        public void Deactivate() { activated = false; }
        public bool Activated { get { return activated; } set { activated = value; } }

        public void Dispose()
        {
            if (!IsDisposed) ViewSystemSelector.Disposed++;
            IsDisposed = true;
            FakeTextBox.Focused = null;     // (a window that is gone has no box with the keyboard)
        }
    }
}
