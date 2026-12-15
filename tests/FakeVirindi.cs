// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// FakeVirindi.cs - a stand-in for the parts of Virindi View Service that the map's window uses (1.16), with the
// same names and signatures, so that the real MapView.cs runs in the simulation: a window, a layout that
// passes the mouse on the way Virindi's does, a picture box, buttons, check boxes, a line of text; and the
// little of System.Drawing that goes with them (a bitmap whose pixels can be locked and written).
//
// What the real ones do was read out of VirindiViewService.dll 1.0.0.47: a layout hands a press to the
// controls under it, the release to the controls the press began on (wherever the mouse is by then), and
// every move to every control; positions are the window's, and a control knows where in the window it
// stands; a picture box lets go of the picture it had when it is given a new one; a picture made from a
// bitmap is a copy of it. The real signatures are checked against the real DLL by check_plugin.py.
// What this can't show is the window on the screen: only the game shows that.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using VirindiViewService.Controls;

namespace System.Drawing.Imaging
{
    public enum PixelFormat { Format32bppArgb = 2498570 }
    public enum ImageLockMode { ReadOnly = 1, WriteOnly = 2, ReadWrite = 3 }

    public sealed class BitmapData
    {
        public int Stride;
        public IntPtr Scan0;
    }
}

namespace System.Drawing
{
    /// <summary>Just enough of a bitmap: its pixels as numbers, locked into memory outside .NET's and written back.</summary>
    public sealed class Bitmap : IDisposable
    {
        public readonly int Width, Height;
        public readonly int[] Pixels;
        public bool Disposed;
        /// <summary>How many bytes each row is longer than its pixels, for the next lock (the real one never is, for pixels of four bytes).</summary>
        public static int Pad;
        public static int Made, Live, Locked;

        public Bitmap(int width, int height, PixelFormat format)
        {
            if (width < 1 || height < 1) throw new ArgumentException("a bitmap of no size");
            Width = width;
            Height = height;
            Pixels = new int[width * height];
            Made++;
            Live++;
        }

        public BitmapData LockBits(Rectangle rect, ImageLockMode mode, PixelFormat format)
        {
            if (Disposed) throw new ObjectDisposedException("Bitmap");
            if (rect.X != 0 || rect.Y != 0 || rect.Width != Width || rect.Height != Height) throw new ArgumentException("only the whole bitmap is locked here");
            BitmapData d = new BitmapData();
            d.Stride = Width * 4 + Pad;
            d.Scan0 = Marshal.AllocHGlobal(d.Stride * Height);
            Locked++;
            return d;
        }

        public void UnlockBits(BitmapData d)
        {
            for (int y = 0; y < Height; y++)
                Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), Pixels, y * Width, Width);
            Marshal.FreeHGlobal(d.Scan0);
            d.Scan0 = IntPtr.Zero;
            Locked--;
        }

        public void Dispose()
        {
            if (!Disposed) Live--;
            Disposed = true;
        }
    }
}

namespace VirindiViewService
{
    /// <summary>A picture for a control: one of the game's own by its number, or a copy of a bitmap.</summary>
    public sealed class ACImage : IDisposable
    {
        public readonly int Portal;
        public readonly int Width, Height;
        public readonly int[] Pixels;
        public bool Disposed;
        public static int Made, Live;

        public ACImage(int portalfile)
        {
            Portal = portalfile;
            Made++;
            Live++;
        }

        public ACImage(Bitmap bmp)
        {
            if (bmp == null || bmp.Disposed) throw new ArgumentException("no bitmap");
            Width = bmp.Width;
            Height = bmp.Height;
            Pixels = (int[])bmp.Pixels.Clone();
            Made++;
            Live++;
        }

        public void Dispose()
        {
            if (!Disposed) Live--;
            Disposed = true;
        }
    }

    public sealed class ControlGroup
    {
        public HudControl HeadControl { get; set; }
    }

    public sealed class HudView : IDisposable
    {
        // ---- test side
        public static HudView Last;
        public static int Created, Disposals;
        /// <summary>The next window can't be made, as when Virindi is in a bad way.</summary>
        public static bool FailCreate;
        public readonly string Title, Key;
        public readonly bool ShowInBar;
        public readonly ACImage Icon;
        public bool IsDisposed;
        Point pressedAt;

        public HudView(string title, int width, int height, ACImage icon, bool showInBar, string windowKey)
        {
            if (FailCreate) throw new InvalidOperationException("no map window today");
            Title = title;
            Key = windowKey;
            Icon = icon;
            ShowInBar = showInBar;
            clientArea = new Size(width, height);
            Controls = new ControlGroup();
            Created++;
            Last = this;
        }

        bool visible = true;                // (Virindi's windows come up shown unless they are told not to)
        Size clientArea;

        /// <summary>
        /// A window that says nothing when the plugin itself hides it: it isn't known whether Virindi raises
        /// VisibleChanged for a change the plugin makes, only for one the player makes with the close box.
        /// With this on, the stand-in raises it only for the player's own change (Close() below).
        /// </summary>
        public bool QuietWhenHiddenByCode;

        public bool Visible
        {
            get { return visible; }
            set
            {
                if (visible == value) return;
                visible = value;
                if (QuietWhenHiddenByCode) return;
                if (VisibleChanged != null) VisibleChanged(this, EventArgs.Empty);
            }
        }

        /// <summary>The player's own close box: the window goes and says so, whatever the quirk above.</summary>
        public void CloseBox()
        {
            if (!visible) return;
            visible = false;
            if (VisibleChanged != null) VisibleChanged(this, EventArgs.Empty);
        }

        public bool UserResizeable { get; set; }
        public bool UserMinimizable { get; set; }
        public Size MinimumClientArea { get; set; }
        public Size ClientArea { get { return clientArea; } set { clientArea = value; } }
        public ControlGroup Controls { get; private set; }
        public event EventHandler Resize;
        public event EventHandler VisibleChanged;

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            Disposals++;
            if (Controls.HeadControl != null) Controls.HeadControl.Dispose();
            if (Icon != null) Icon.Dispose();
        }

        // ---- test side: what the user does to the window

        /// <summary>Pulled to another size by its corner.</summary>
        public void ResizeTo(int width, int height)
        {
            clientArea = new Size(Math.Max(width, MinimumClientArea.Width), Math.Max(height, MinimumClientArea.Height));
            if (Resize != null) Resize(this, EventArgs.Empty);
        }

        public HudFixedLayout Layout { get { return (HudFixedLayout)Controls.HeadControl; } }

        /// <summary>The mouse, in the window's own pixels. A press is remembered: the release goes with where it began.</summary>
        public void Press(int x, int y)
        {
            pressedAt = new Point(x, y);
            Layout.MouseDown(pressedAt);
        }

        public void Release(int x, int y) { Layout.MouseUp(new Point(x, y), pressedAt); }
        public void MoveTo(int x, int y) { Layout.MouseMove(new Point(x, y)); }
        public void Wheel(int x, int y, int amount) { Layout.MouseWheel(new Point(x, y), amount); }

        public void Click(int x, int y)
        {
            Press(x, y);
            Release(x, y);
        }

        public HudButton Button(string text)
        {
            foreach (HudControl c in Layout.Children) if (c is HudButton && ((HudButton)c).Text == text) return (HudButton)c;
            return null;
        }

        public HudCheckBox Box(string text)
        {
            foreach (HudControl c in Layout.Children) if (c is HudCheckBox && ((HudCheckBox)c).Text == text) return (HudCheckBox)c;
            return null;
        }

        public HudPictureBox Picture
        {
            get { foreach (HudControl c in Layout.Children) if (c is HudPictureBox) return (HudPictureBox)c; return null; }
        }

        public HudStaticText Line
        {
            get { foreach (HudControl c in Layout.Children) if (c is HudStaticText) return (HudStaticText)c; return null; }
        }
    }
}

namespace VirindiViewService.Controls
{
    public class HudControl : IDisposable
    {
        /// <summary>Where the control stands in its window (set by the layout it is in).</summary>
        public Rectangle Rect;
        public bool IsDisposed, Pressed;
        public int Downs, Ups, Moves, Wheels;

        public Rectangle ClipRegion { get { return Rect; } }
        public event EventHandler Hit;

        protected void RaiseHit() { if (Hit != null) Hit(this, EventArgs.Empty); }

        public virtual void MouseDown(Point pt) { Pressed = true; Downs++; }

        public virtual void MouseUp(Point pt, Point orig)
        {
            Ups++;
            bool inside = Rect.Contains(pt);
            bool was = Pressed;
            Pressed = false;
            if (inside && was) RaiseHit();          // (pressed and let go on the same control: what a button calls a hit)
        }

        public virtual void MouseMove(Point pt) { Moves++; }
        public virtual void MouseWheel(Point pt, int amt) { Wheels++; }
        public virtual void ExternalMouseUp(Point pt) { }
        public virtual void Dispose() { IsDisposed = true; }
    }

    /// <summary>Controls at places given in pixels. It passes the mouse on the way Virindi's does.</summary>
    public class HudFixedLayout : HudControl
    {
        public readonly List<HudControl> Children = new List<HudControl>();

        public void AddControl(HudControl c, Rectangle where)
        {
            c.Rect = where;
            Children.Add(c);
        }

        public void SetControlRect(HudControl c, Rectangle where)
        {
            if (!Children.Contains(c)) throw new ArgumentException("not a control of this layout");
            c.Rect = where;
        }

        public override void MouseDown(Point pt)
        {
            base.MouseDown(pt);
            foreach (HudControl c in Children.ToArray()) if (c.Rect.Contains(pt)) c.MouseDown(pt);
        }

        public override void MouseUp(Point pt, Point orig)
        {
            foreach (HudControl c in Children.ToArray()) if (c.Rect.Contains(orig)) c.MouseUp(pt, orig);
        }

        public override void MouseMove(Point pt)
        {
            base.MouseMove(pt);
            foreach (HudControl c in Children.ToArray()) c.MouseMove(pt);
        }

        public override void MouseWheel(Point pt, int amt)
        {
            base.MouseWheel(pt, amt);
            foreach (HudControl c in Children.ToArray()) if (c.Rect.Contains(pt)) c.MouseWheel(pt, amt);
        }

        public override void Dispose()
        {
            base.Dispose();
            foreach (HudControl c in Children) c.Dispose();
        }
    }

    public class HudPictureBox : HudControl
    {
        ACImage image;
        /// <summary>How many pictures it was given.</summary>
        public int Pictures;
        /// <summary>For the tests: a picture box that won't take a picture.</summary>
        public static bool FailImages;

        public ACImage Image
        {
            get { return image; }
            set
            {
                if (FailImages) { if (value != null) value.Dispose(); throw new InvalidOperationException("no pictures today"); }
                if (image != null && !ReferenceEquals(image, value)) image.Dispose();
                image = value;
                Pictures++;
            }
        }

        public override void Dispose()
        {
            base.Dispose();
            if (image != null) image.Dispose();
        }
    }

    public class HudButton : HudControl
    {
        public string Text { get; set; }

        /// <summary>Test side: the user clicks it.</summary>
        public void Press() { RaiseHit(); }
    }

    public class HudCheckBox : HudControl
    {
        bool isChecked;
        public string Text { get; set; }
        public event EventHandler Change;
        /// <summary>How often it said that it changed.</summary>
        public int Changes;

        // (told to be what it is already, it says nothing; told to change, it says so, whoever told it)
        public bool Checked
        {
            get { return isChecked; }
            set
            {
                if (isChecked == value) return;
                isChecked = value;
                Changes++;
                if (Change != null) Change(this, EventArgs.Empty);
            }
        }

        /// <summary>Test side: the user clicks it.</summary>
        public void Click() { Checked = !Checked; }
    }

    public class HudStaticText : HudControl
    {
        public string Text { get; set; }
    }
}
