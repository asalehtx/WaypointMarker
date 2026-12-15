// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// FakeDecal.cs - a stand-in for the parts of Decal.Adapter that PluginCore.cs and DecalDrawer.cs use,
// with the same names and signatures, so those two files compile and run here unchanged.
// (The window's controls have their own stand-in, FakeViews.cs, behind the real MainView.cs.)
// The real signatures are checked separately against the real Decal.Adapter.dll by check_plugin.py.
using System;
using System.Collections.Generic;

namespace System.Drawing
{
    /// <summary>
    /// Just enough of System.Drawing.Rectangle for what the plugin does with Decal's Region3D. (The Mono these
    /// tests run on has no System.Drawing; the real one is what check_plugin.py checks the built DLL against.)
    /// </summary>
    public struct Rectangle
    {
        int x, y, width, height;
        public Rectangle(int x, int y, int width, int height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public int X { get { return x; } }
        public int Y { get { return y; } }
        public int Width { get { return width; } }
        public int Height { get { return height; } }
        // (1.16, for the map's window: where a control stands in its window)
        public int Left { get { return x; } }
        public int Top { get { return y; } }
        public int Right { get { return x + width; } }
        public int Bottom { get { return y + height; } }
        public bool Contains(Point pt) { return pt.X >= x && pt.X < x + width && pt.Y >= y && pt.Y < y + height; }
    }
}

namespace Decal.Adapter
{
    public sealed class FriendlyNameAttribute : Attribute
    {
        public FriendlyNameAttribute(string name) { }
    }

    public class EatableEventArgs : EventArgs
    {
        bool eat;
        public bool Eat { get { return eat; } set { eat = value; } }
    }

    public class ChatParserInterceptEventArgs : EatableEventArgs
    {
        string text;
        public ChatParserInterceptEventArgs(string text) { this.text = text; }
        public string Text { get { return text; } }
    }

    public class ChatClickInterceptEventArgs : EatableEventArgs
    {
        string text; int id;
        public ChatClickInterceptEventArgs(string text, int id) { this.text = text; this.id = id; }
        public string Text { get { return text; } }
        public int Id { get { return id; } }
    }

    public class ChatTextInterceptEventArgs : EatableEventArgs
    {
        string text; int color, target;
        public ChatTextInterceptEventArgs(string text, int color, int target) { this.text = text; this.color = color; this.target = target; }
        public string Text { get { return text; } }
        public int Color { get { return color; } }
        public int Target { get { return target; } }
    }

    public sealed class CoreManager
    {
        public event EventHandler<ChatParserInterceptEventArgs> CommandLineText;
        public event EventHandler<EventArgs> RenderFrame;
        public event EventHandler<ChatClickInterceptEventArgs> ChatNameClicked;
        public event EventHandler<ChatTextInterceptEventArgs> ChatBoxMessage;

        readonly Wrappers.HooksWrapper actions = new Wrappers.HooksWrapper();
        readonly Wrappers.WorldFilter world = new Wrappers.WorldFilter();
        readonly Wrappers.CharacterFilter character = new Wrappers.CharacterFilter();
        readonly Wrappers.D3DService d3d = new Wrappers.D3DService();

        public Wrappers.HooksWrapper Actions { get { return actions; } }
        public Wrappers.WorldFilter WorldFilter { get { return world; } }
        public Wrappers.CharacterFilter CharacterFilter { get { return character; } }
        public Wrappers.D3DService D3DService { get { return d3d; } }

        // ---- test side
        public int Handlers
        {
            get
            {
                return Count(CommandLineText) + Count(RenderFrame) + Count(ChatNameClicked) + Count(ChatBoxMessage) + character.Handlers;
            }
        }
        static int Count(Delegate d) { return d == null ? 0 : d.GetInvocationList().Length; }

        /// <summary>Type a line in the chat bar. Returns true if a plugin ate it.</summary>
        public bool Type(string line)
        {
            ChatParserInterceptEventArgs e = new ChatParserInterceptEventArgs(line);
            if (CommandLineText != null) CommandLineText(this, e);
            return e.Eat;
        }

        public bool ClickLink(int id, string text)
        {
            ChatClickInterceptEventArgs e = new ChatClickInterceptEventArgs(text, id);
            if (ChatNameClicked != null) ChatNameClicked(this, e);
            return e.Eat;
        }

        public void Frame()
        {
            if (RenderFrame != null) RenderFrame(this, EventArgs.Empty);
        }

        /// <summary>The game puts a line in the chat window. Returns true if a plugin ate it.</summary>
        public bool GameSays(string line)
        {
            ChatTextInterceptEventArgs e = new ChatTextInterceptEventArgs(line, 0, 1);
            if (ChatBoxMessage != null) ChatBoxMessage(this, e);
            return e.Eat;
        }
    }

    public abstract class PluginBase
    {
        CoreManager core = new CoreManager();
        Wrappers.PluginHost host = new Wrappers.PluginHost();

        protected CoreManager Core { get { return core; } }
        protected Wrappers.PluginHost Host { get { return host; } }
        /// <summary>The real PluginBase has this too (the plugin's folder); it is why PluginCore says IOPath.</summary>
        public string Path { get { return "."; } }
        protected event EventHandler GraphicsReset;

        protected abstract void Startup();
        protected abstract void Shutdown();

        // ---- test side
        public CoreManager TestCore { get { return core; } }
        public void TestStartup() { Startup(); }
        public void TestShutdown() { Shutdown(); }
        public void TestGraphicsReset() { if (GraphicsReset != null) GraphicsReset(this, EventArgs.Empty); }
        public int TestGraphicsHandlers { get { return GraphicsReset == null ? 0 : GraphicsReset.GetInvocationList().Length; } }
    }
}

namespace Decal.Adapter.Wrappers
{
    public sealed class PluginHost { }

    public enum PortalEventType { EnterPortal, ExitPortal }
    public enum LongValueKey { Landblock, StackCount }
    public enum CastEventType { Untargetted, Targetted }
    public enum CharFilterSkillType { Jump = 22, Run = 24 }
    public enum ObjectClass { Unknown, Npc, Portal, Lifestone, Monster, Vendor }

    public sealed class SpellCastEventArgs : EventArgs
    {
        int spell, target; CastEventType type;
        public SpellCastEventArgs(CastEventType type, int spell, int target) { this.type = type; this.spell = spell; this.target = target; }
        public int SpellId { get { return spell; } }
        public int TargetId { get { return target; } }
        public CastEventType EventType { get { return type; } set { type = value; } }
    }

    public sealed class DeathEventArgs : EventArgs
    {
        string text;
        public DeathEventArgs(string text) { this.text = text; }
        public string Text { get { return text; } }
    }

    /// <summary>Stands in for Decal's skill collection: asked by skill, answers a number.</summary>
    public sealed class SkillTable
    {
        public int Run = 300;
        public bool Throw;
        public int this[CharFilterSkillType skill]
        {
            get
            {
                if (Throw) throw new InvalidOperationException("no skills yet");
                return skill == CharFilterSkillType.Run ? Run : 0;
            }
        }
    }
    public enum D3DShape { HorizontalArrow, VerticalArrow, Ring, Cylinder, Sphere, Cube, TiltedCube }
    public enum D3DTextType { Text2D, Text3D }

    public sealed class LogoffEventArgs : EventArgs { }

    public sealed class ChangePortalModeEventArgs : EventArgs
    {
        PortalEventType type;
        public ChangePortalModeEventArgs(PortalEventType type) { this.type = type; }
        public PortalEventType Type { get { return type; } }
    }

    public sealed class HooksWrapper
    {
        public int FakeLandcell;
        public double FakeX, FakeY, FakeZ, FakeHeading;
        public int FakeSelection;
        public bool ThrowOnRead;
        public readonly List<string> Chat = new List<string>();
        public readonly List<int> ChatColors = new List<int>();

        public int Landcell { get { if (ThrowOnRead) throw new InvalidOperationException("not in the world"); return FakeLandcell; } }
        public double LocationX { get { return FakeX; } }
        public double LocationY { get { return FakeY; } }
        public double LocationZ { get { return FakeZ; } }
        public double Heading { get { return FakeHeading; } }
        public int CurrentSelection { get { return FakeSelection; } }

        // The 3D view and the game window, in pixels: left, top, right, bottom. The real Decal.Adapter hands a
        // RECT's four numbers straight to Rectangle's constructor, so "Width" comes out as the right edge and
        // "Height" as the bottom edge. The stand-in does the same.
        public int[] Fake3D = { 0, 0, 1920, 1080 };
        public int[] FakeWindow = { 0, 0, 1920, 1080 };
        public bool RegionThrows;
        public int RegionReads;
        public System.Drawing.Rectangle Region3D { get { return Rect(Fake3D); } }
        public System.Drawing.Rectangle RegionWindow { get { return Rect(FakeWindow); } }
        System.Drawing.Rectangle Rect(int[] r)
        {
            RegionReads++;
            if (RegionThrows) throw new InvalidOperationException("no region");
            return new System.Drawing.Rectangle(r[0], r[1], r[2], r[3]);
        }
        public void AddChatText(string text, int color) { Chat.Add(text); ChatColors.Add(color); }

        // What plugins have had the game's chat line run, as if typed. For this plugin that may only ever be
        // "/myquests", and only after the player switched that on and clicked Refresh.
        public readonly List<string> Parsed = new List<string>();
        public bool ParseThrows;
        public void InvokeChatParser(string text)
        {
            if (ParseThrows) throw new InvalidOperationException("the chat line is busy");
            Parsed.Add(text);
        }
    }

    public sealed class CharacterFilter
    {
        public event EventHandler LoginComplete;
        public event EventHandler<LogoffEventArgs> Logoff;
        public event EventHandler<ChangePortalModeEventArgs> ChangePortalMode;
        public event EventHandler<SpellCastEventArgs> SpellCast;
        public event EventHandler<DeathEventArgs> Death;

        // who you are, for the fast routes
        public int FakeLevel = 126;
        public readonly List<int> FakeSpells = new List<int>();
        public readonly SkillTable FakeSkills = new SkillTable();
        public bool ThrowOnWho;
        public int Level { get { if (ThrowOnWho) throw new InvalidOperationException("not logged in"); return FakeLevel; } }
        public bool IsSpellKnown(int spellId) { if (ThrowOnWho) throw new InvalidOperationException("no spellbook"); return FakeSpells.Contains(spellId); }
        public SkillTable EffectiveSkill { get { return FakeSkills; } }

        public int FakeLoginStatus;
        public string FakeServer = "YourServer", FakeName = "YourCharacter";
        public int FakeId = 0x5000ABCD;
        public int Id { get { return FakeId; } }
        public int LoginStatus { get { return FakeLoginStatus; } }
        public string Server { get { return FakeServer; } }
        public string Name { get { return FakeName; } }

        public int Handlers
        {
            get
            {
                return (LoginComplete == null ? 0 : LoginComplete.GetInvocationList().Length)
                     + (Logoff == null ? 0 : Logoff.GetInvocationList().Length)
                     + (ChangePortalMode == null ? 0 : ChangePortalMode.GetInvocationList().Length)
                     + (SpellCast == null ? 0 : SpellCast.GetInvocationList().Length)
                     + (Death == null ? 0 : Death.GetInvocationList().Length);
            }
        }

        public void Login() { FakeLoginStatus = 3; if (LoginComplete != null) LoginComplete(this, EventArgs.Empty); }
        public void LogOut() { FakeLoginStatus = 0; if (Logoff != null) Logoff(this, new LogoffEventArgs()); }
        public void Portal(PortalEventType t) { if (ChangePortalMode != null) ChangePortalMode(this, new ChangePortalModeEventArgs(t)); }
        public void Cast(int spell, int target)
        {
            if (SpellCast != null) SpellCast(this, new SpellCastEventArgs(target != 0 ? CastEventType.Targetted : CastEventType.Untargetted, spell, target));
        }
        public void Die() { if (Death != null) Death(this, new DeathEventArgs("You have died.")); }
    }

    public sealed class Vector3Object
    {
        double x, y, z;
        public Vector3Object(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
        public double X { get { return x; } }
        public double Y { get { return y; } }
        public double Z { get { return z; } }
    }

    public sealed class WorldObject
    {
        public string FakeName = "";
        public int FakeId;
        public int FakeLandblock;
        public ObjectClass FakeClass = ObjectClass.Unknown;
        public Vector3Object FakePos = new Vector3Object(0, 0, 0);
        public int FakeType, FakeStack;          // an item's class id; how many in the stack (0 = not a stack)
        public bool FakeStackKnown;              // Decal has a stack count for it, even if that count is 0
        public string Name { get { return FakeName; } }
        public int Id { get { return FakeId; } }
        public int Type { get { return FakeType; } }
        public int CoordReads;                   // how often its place was asked for
        public Vector3Object RawCoordinates() { CoordReads++; return FakePos; }
        public int Values(LongValueKey key) { return key == LongValueKey.StackCount ? FakeStack : FakeLandblock; }
        public int Values(LongValueKey key, int defaultValue)
        {
            if (key == LongValueKey.StackCount) return FakeStack == 0 && !FakeStackKnown ? defaultValue : FakeStack;
            return FakeLandblock;
        }
    }

    /// <summary>What Decal hands out for "every object of this kind": something to loop over and then let go of.</summary>
    public sealed class WorldObjectCollection : IEnumerable<WorldObject>, IDisposable
    {
        readonly List<WorldObject> items;
        readonly WorldFilter owner;
        public WorldObjectCollection(WorldFilter owner, List<WorldObject> items) { this.owner = owner; this.items = items; }
        public int Count { get { return items.Count; } }
        public IEnumerator<WorldObject> GetEnumerator() { return items.GetEnumerator(); }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() { return items.GetEnumerator(); }
        public void Dispose() { owner.CollectionsDisposed++; }
    }

    public sealed class WorldFilter
    {
        public readonly Dictionary<int, WorldObject> Objects = new Dictionary<int, WorldObject>();
        public bool Throw;
        public int CollectionsMade, CollectionsDisposed;

        public WorldObjectCollection GetByObjectClass(ObjectClass objClass)
        {
            if (Throw) throw new InvalidOperationException("world filter broke");
            CollectionsMade++;
            List<WorldObject> l = new List<WorldObject>();
            foreach (WorldObject o in Objects.Values) if (o.FakeClass == objClass) l.Add(o);
            return new WorldObjectCollection(this, l);
        }

        /// <summary>What you carry, in every pack. And how often a plugin asked for it.</summary>
        public readonly List<WorldObject> Inventory = new List<WorldObject>();
        public int InventoryReads;

        public WorldObjectCollection GetInventory()
        {
            InventoryReads++;
            if (Throw) throw new InvalidOperationException("world filter broke");
            CollectionsMade++;
            return new WorldObjectCollection(this, new List<WorldObject>(Inventory));
        }

        public WorldObject this[int id]
        {
            get
            {
                if (Throw) throw new InvalidOperationException("world filter broke");
                WorldObject o;
                return Objects.TryGetValue(id, out o) ? o : null;
            }
        }
    }

    /// <summary>Records every 3D object made, and can be told to fail the way a real device can.</summary>
    public sealed class D3DService
    {
        public readonly List<D3DObj> Made = new List<D3DObj>();
        public bool FailShape, FailIconFile, FailIconGame, FailText, FailPointer;
        /// <summary>SetText throws, the way a call can on a real device.</summary>
        public bool FailSetText;
        /// <summary>SetText starts the object over: default color, not facing the camera, size 1.</summary>
        public bool SetTextResets;
        /// <summary>How often a picture file was asked for, whether or not it loaded.</summary>
        public int IconFileCalls;
        /// <summary>Giving an object this color throws (0 = no color is refused).</summary>
        public int RefuseColor;
        /// <summary>Turning an object toward a point throws: a Decal that won't do it.</summary>
        public bool FailOrientToCoords;
        /// <summary>Every way of turning an object throws: the object itself is no good any more.</summary>
        public bool FailAllOrients;
        /// <summary>Anchoring an object to a game object throws.</summary>
        public bool FailAnchorObject;

        public List<D3DObj> Live
        {
            get
            {
                List<D3DObj> l = new List<D3DObj>();
                foreach (D3DObj o in Made) if (!o.Disposed) l.Add(o);
                return l;
            }
        }

        public D3DObj Find(string kind)
        {
            foreach (D3DObj o in Made) if (!o.Disposed && o.Kind == kind) return o;
            return null;
        }

        public int CountMade(string kind)
        {
            int n = 0;
            foreach (D3DObj o in Made) if (o.Kind == kind) n++;
            return n;
        }

        D3DObj Add(string kind, string arg, float lat, float lng, float alt, int color)
        {
            D3DObj o = new D3DObj(this, kind, arg, lat, lng, alt, color);
            Made.Add(o);
            return o;
        }

        public D3DObj MarkCoordsWithShape(float lat, float lng, float alt, D3DShape shape, int color)
        {
            if (FailShape) throw new InvalidOperationException("no shapes today");
            return Add("shape", shape.ToString(), lat, lng, alt, color);
        }

        public D3DObj MarkCoordsWithIcon(float lat, float lng, float alt, int icon)
        {
            if (FailIconGame) throw new InvalidOperationException("no such icon");
            return Add("icongame", "0x" + icon.ToString("X"), lat, lng, alt, 0);
        }

        public D3DObj MarkCoordsWithIconFromFile(float lat, float lng, float alt, string file)
        {
            IconFileCalls++;
            if (FailIconFile) throw new InvalidOperationException("can't load " + file);
            return Add("iconfile", file, lat, lng, alt, 0);
        }

        public D3DObj MarkCoordsWith2DText(float lat, float lng, float alt, string szText, string szFont, int options)
        {
            // what the real Decal answered in the game (1.0 test row, sample 8): D3DERR_INVALIDCALL
            throw new System.Runtime.InteropServices.COMException("Exception from HRESULT: 0x8876086C", unchecked((int)0x8876086C));
        }

        public D3DObj MarkCoordsWith3DText(float lat, float lng, float alt, string szText, string szFont, int options)
        {
            if (FailText) throw new InvalidOperationException("no text today");
            D3DObj o = Add("text3d", szFont, lat, lng, alt, 0);
            o.Text = szText;
            return o;
        }

        public D3DObj PointToCoords(float lat, float lng, float alt, int color)
        {
            if (FailPointer) throw new InvalidOperationException("no pointer today");
            return Add("pointer", "", lat, lng, alt, color);
        }
    }

    public sealed class D3DObj : IDisposable
    {
        readonly D3DService service;
        public readonly string Kind, Arg;
        public float Lat, Lng, Alt, ScaleValue = 1;
        public int ColorValue;
        public string Text = "";
        public bool VisibleValue = true, Disposed, Stale, FacesCamera;
        public int SetTextCalls, AnchorCalls, ScaleCalls, VisibleSets, ColorSets, OrientCalls;
        // turned toward a point instead of the camera
        public bool FacesPoint, FaceTilts;
        /// <summary>This one object can't be turned any more, whichever way; everything else about it still works.</summary>
        public bool CantTurn;
        public float FaceLat, FaceLng, FaceAlt;
        public int OrientCoordsCalls;
        // anchored to a game object (the arrow over your head)
        public int AnchoredTo, ObjectAnchorCalls;
        public float AnchorHeight, AnchorDx, AnchorDy, AnchorDz;

        public D3DObj(D3DService service, string kind, string arg, float lat, float lng, float alt, int color)
        {
            this.service = service;
            Kind = kind; Arg = arg; Lat = lat; Lng = lng; Alt = alt; ColorValue = color;
        }

        /// <summary>Every call the plugin made on this object.</summary>
        public int Calls { get { return SetTextCalls + AnchorCalls + ScaleCalls + VisibleSets + ColorSets + OrientCalls + OrientCoordsCalls + ObjectAnchorCalls; } }

        void Use()
        {
            if (Disposed) throw new ObjectDisposedException("D3DObj");
            if (Stale) throw new InvalidOperationException("stale 3D object");
        }

        public void Anchor(float lat, float lng, float alt) { Use(); Lat = lat; Lng = lng; Alt = alt; AnchorCalls++; }
        public void Scale(float factor) { Use(); ScaleValue = factor; ScaleCalls++; }
        public void OrientToCamera(bool verticalTilt)
        {
            Use();
            OrientCalls++;
            if (service.FailAllOrients || CantTurn) throw new InvalidOperationException("can't turn this object");
            FacesCamera = true;
            FacesPoint = false;
        }

        public void OrientToCoords(float lat, float lng, float alt, bool verticalTilt)
        {
            Use();
            OrientCoordsCalls++;
            if (service.FailOrientToCoords || service.FailAllOrients || CantTurn) throw new InvalidOperationException("can't face a point");
            FacesPoint = true;
            FacesCamera = false;
            FaceTilts = verticalTilt;
            FaceLat = lat; FaceLng = lng; FaceAlt = alt;
        }

        public void Anchor(int id, float height, float dx, float dy, float dz)
        {
            Use();
            ObjectAnchorCalls++;
            if (service.FailAnchorObject) throw new InvalidOperationException("can't anchor to that");
            AnchoredTo = id; AnchorHeight = height; AnchorDx = dx; AnchorDy = dy; AnchorDz = dz;
        }

        public void SetText(D3DTextType type, string text, string fontName, int options)
        {
            Use();
            SetTextCalls++;
            if (service.FailSetText) throw new InvalidOperationException("can't change the text");
            if (type != D3DTextType.Text3D) throw new System.Runtime.InteropServices.COMException("Exception from HRESULT: 0x8876086C", unchecked((int)0x8876086C));
            Text = text;
            if (service.SetTextResets) { ColorValue = -1; FacesCamera = false; FacesPoint = false; ScaleValue = 1; }
        }

        public int Color
        {
            get { Use(); return ColorValue; }
            set
            {
                Use();
                ColorSets++;
                if (service.RefuseColor != 0 && value == service.RefuseColor) throw new InvalidOperationException("can't use that color");
                ColorValue = value;
            }
        }
        public bool Visible { get { Use(); return VisibleValue; } set { Use(); VisibleValue = value; VisibleSets++; } }
        public void Dispose() { Disposed = true; }
    }
}
