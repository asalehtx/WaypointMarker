// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// DecalDrawer.cs - draws the marker with Decal's D3DService (the same service VTank and UtilityBelt
// use for their 3D nav lines and nametags). This is the only file that touches D3D objects.
//
// What Decal does with each call was checked on the 1.0 test row in the game:
// pictures from a PNG file draw with their see-through edges, the game's own icons draw by id, shapes draw,
// 3D text draws. 2D text does not (Decal answers D3DERR_INVALIDCALL), so the label is always 3D text.
//
// Which way a part faces. Decal's OrientToCamera turns a part toward the camera's position. Seen off to the
// side and above eye level, a board turned like that is drawn sloping and leaning (the far marker in the 1.2
// screenshot: words rising 3 degrees, letters leaning 6). When the engine knows the game's camera it asks for
// "flat" instead: every part is turned (OrientToCoords) toward a point straight back along the camera's line
// of sight, which stands it parallel to the screen. If this Decal won't do that, parts go back to OrientToCamera.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Decal.Adapter;
using Decal.Adapter.Wrappers;

namespace WaypointMarker
{
    sealed class DecalDrawer : IDrawer
    {
        const int Yellow = unchecked((int)0xFFFFD200);      // ARGB: the cube and the arrow
        const int Green = unchecked((int)0xFF3CB43C);       // 1.12: the cube that stands in for a green diamond
        const int Gray = unchecked((int)0xFFA0A09C);        // ...and for a gray one
        // Decal's 3D text is lit by the world like any object: in daylight it comes out at about 70% of its color, so
        // plain yellow turns olive and all but disappears on sand. The words are therefore white, and behind each
        // line stands the same line in black, a little lower and to the right.
        // (1.16.3: white. Until then they were a light yellow, 0xFFEC82, which on sunlit grass came out the color
        // of the ground under it. White loses less to the light, and tells the marker's words from the game's own
        // gold ones at a glance.)
        const int LabelColor = unchecked((int)0xFFFFFFFF);
        const int EdgeColor = unchecked((int)0xFF000000);
        const int ContractIcon = 0x06006FD6;                // the game's quest contract icon
        const string Font = "Arial";
        const int GiveUpAfter = 3;                          // failures in a row before a part is left off
        // The arrow Decal makes with PointToCoords sits at head height, right on your face (1.2 screenshot).
        // Anchored a little past the top of your height and this many meters higher still, it floats over your head.
        const float ArrowHeight = 1.1f;
        const float ArrowLift = 0.4f;
        const float ArrowSize = 0.6f;

        /// <summary>
        /// One piece of the marker. The icon, the two label lines and the arrow are optional: if one can't be made,
        /// the rest still shows. Remembers what Decal was last told, so a marker that stands still sends nothing.
        /// </summary>
        sealed class Part
        {
            public readonly string Name;
            public D3DObj Obj;
            public int Fails;
            public string Note = "";
            public string Text;                 // for the label lines: what the object says now
            public bool FacesPoint;             // turned toward a point (flat to the screen), not toward the camera
            public float FaceLat, FaceLng, FaceAlt;
            float lat, lng, alt, size;
            bool shown;

            public Part(string name) { Name = name; }
            public bool GaveUp { get { return Fails >= GiveUpAfter; } }

            /// <summary>Call right after making the object at this spot.</summary>
            public void Made(D3DObj o, float atLat, float atLng, float atAlt)
            {
                Obj = o;
                lat = atLat; lng = atLng; alt = atAlt;
                size = float.NaN;               // not sized yet
                shown = false;
            }

            /// <summary>Moves and sizes the object. Only what changed goes to Decal.</summary>
            public void Place(PartPose to, float toSize)
            {
                if (to.Lat != lat || to.Lng != lng || to.Alt != alt)
                {
                    Obj.Anchor(to.Lat, to.Lng, to.Alt);
                    lat = to.Lat; lng = to.Lng; alt = to.Alt;
                }
                if (toSize != size)             // always true the first time: NaN equals nothing
                {
                    Obj.Scale(toSize);
                    size = toSize;
                }
            }

            public void Show(bool on)
            {
                if (Obj == null || shown == on) return;
                Obj.Visible = on;
                shown = on;
            }

            /// <summary>The object exists and was last told to show.</summary>
            public bool Showing { get { return Obj != null && shown; } }

            /// <summary>Makes the next Place send the size again.</summary>
            public void Resize() { size = float.NaN; }

            public void Drop()
            {
                if (Obj == null) return;
                Kill(Obj);
                Obj = null;
                Text = null;
                FacesPoint = false;
            }

            public void Failed(Exception ex)
            {
                Drop();                         // a stale object: make a new one on the next tick
                Fails++;
                Note = ex.Message;
            }
        }

        readonly CoreManager core;
        readonly string iconDir;
        readonly Part diamond = new Part("diamond"), icon = new Part("icon"), title = new Part("name"), text = new Part("distance"),
                      titleEdge = new Part("name edge"), textEdge = new Part("distance edge"), pointer = new Part("arrow");
        readonly Part[] parts;
        // 1.11: the diamonds over the other monsters of a kill step. Each is on its own, like the icon: one that
        // can't be made is left out and the rest still show. One that isn't needed just now is hidden, not thrown
        // away: monsters come and go by the second, and a picture is read from its file each time one is made.
        readonly Part[] marks = new Part[MarkerFrame.MaxMarks];
        // 1.12: the icons over the NPCs around you. Each NPC keeps its place for as long as it has an icon, so a
        // part is only made anew when its place gets another icon. Each is on its own, like the monsters' diamonds.
        readonly Part[] npcs = new Part[MarkerFrame.MaxNpcs];
        readonly string[] npcKeys = new string[MarkerFrame.MaxNpcs];   // which icon each part is (or was tried as)

        string iconKey;                 // key of the icon that exists (or was tried)
        string diamondKey, markKey;     // 1.12: the same for the marker's diamond, and for the monsters' diamonds (all of one color)
        string iconSource = "";         // where the icon came from
        string diamondSource = "";
        bool remakeText;                // changing a text object's words failed: make a new object for each change
        string textNote = "";
        bool flatBroken;                // turning a part toward a point failed: parts face the camera instead
        string flatNote = "";
        string arrowNote = "";          // why the arrow couldn't be moved above your head
        int pointerSerialMade = -1;
        readonly List<D3DObj> test = new List<D3DObj>();
        readonly List<string> testNotes = new List<string>();

        public DecalDrawer(CoreManager core, string iconDir)
        {
            this.core = core;
            this.iconDir = iconDir;
            parts = new Part[] { diamond, icon, title, text, titleEdge, textEdge, pointer };
            for (int i = 0; i < marks.Length; i++) marks[i] = new Part("monster diamond");
            for (int i = 0; i < npcs.Length; i++) npcs[i] = new Part("NPC icon");
        }

        static void Kill(D3DObj o)
        {
            if (o == null) return;
            try { o.Visible = false; } catch { }
            try { o.Dispose(); } catch { }
        }

        public void Apply(MarkerFrame f)
        {
            D3DService d3d = core.D3DService;
            if (f.Visible) ApplyMarker(f, d3d);
            else
            {
                // 1.12: nothing of the marker itself shows just now (icons over NPCs may). The engine clears
                // everything before it gets here, so this only makes sure of it.
                foreach (Part p in parts) p.Drop();
                foreach (Part p in marks) p.Drop();
                iconKey = null;
            }
            ApplyNpcs(f, d3d);
        }

        /// <summary>1.12: an icon over each NPC around you that has something for you, each in its own place.</summary>
        void ApplyNpcs(MarkerFrame f, D3DService d3d)
        {
            for (int i = 0; i < npcs.Length; i++)
            {
                Part p = npcs[i];
                string key = f.NpcKeys[i] ?? "";
                if (key.Length == 0)
                {
                    // nobody in this place just now: its icon goes (the next one here may well be another icon)
                    p.Drop();
                    p.Fails = 0;
                    npcKeys[i] = null;
                    continue;
                }
                if (npcKeys[i] != key)
                {
                    p.Drop();
                    p.Fails = 0;
                    npcKeys[i] = key;
                }
                if (p.GaveUp) continue;
                try
                {
                    PartPose at = f.Npcs[i];
                    string source;                  // (what /wp status says about the icon is about the marker's own)
                    if (p.Obj == null) p.Made(MakeIcon(d3d, key, at.Lat, at.Lng, at.Alt, out source), at.Lat, at.Lng, at.Alt);
                    Put(p, at, f.NpcSizes[i], f.Flat);
                    p.Fails = 0;
                }
                catch (Exception ex) { p.Failed(ex); }
            }
        }

        void ApplyMarker(MarkerFrame f, D3DService d3d)
        {
            // The diamond at the exact spot. If not even its stand-in, a plain shape, can be made, nothing can:
            // the engine hears about it and starts over.
            if (f.DiamondSize > 0)
            {
                try
                {
                    PartPose at = f.Diamond;
                    if (diamondKey != f.DiamondKey)
                    {
                        diamond.Drop();             // another color is another picture
                        diamondKey = f.DiamondKey;
                    }
                    if (diamond.Obj == null) diamond.Made(MakeDiamond(d3d, f.DiamondKey, at.Lat, at.Lng, at.Alt, out diamondSource), at.Lat, at.Lng, at.Alt);
                    Put(diamond, at, f.DiamondSize, f.Flat);
                    diamond.Fails = 0;
                }
                catch (Exception ex)
                {
                    diamond.Failed(ex);
                    throw;
                }
            }
            else diamond.Drop();

            // the quest icon
            if (f.IconSize > 0)
            {
                if (iconKey != f.IconKey)
                {
                    icon.Drop();
                    icon.Fails = 0;
                    iconKey = f.IconKey;
                }
                if (!icon.GaveUp)
                {
                    try
                    {
                        PartPose at = f.Icon;
                        if (icon.Obj == null) icon.Made(MakeIcon(d3d, f.IconKey, at.Lat, at.Lng, at.Alt, out iconSource), at.Lat, at.Lng, at.Alt);
                        Put(icon, at, f.IconSize, f.Flat);
                        icon.Fails = 0;
                    }
                    catch (Exception ex) { icon.Failed(ex); }
                }
            }
            else
            {
                icon.Drop();
                iconKey = null;
            }

            // the label: the name, and under it the distance
            bool label = f.TextSize > 0;
            Line(d3d, title, label ? f.Title : "", f.TitleLine, f.TextSize, LabelColor, f.Flat);
            Line(d3d, text, label ? f.Text : "", f.TextLine, f.TextSize, LabelColor, f.Flat);
            // and the dark copy behind each line (never a dark copy on its own)
            bool edge = label && f.Edge;
            Line(d3d, titleEdge, edge && title.Obj != null ? f.Title : "", f.TitleEdge, f.TextSize, EdgeColor, f.Flat);
            Line(d3d, textEdge, edge && text.Obj != null ? f.Text : "", f.TextEdge, f.TextSize, EdgeColor, f.Flat);

            // 1.11: a diamond over each of the step's other monsters within reach (1.12: in the marker's color)
            if (markKey != f.DiamondKey)
            {
                foreach (Part p in marks)
                {
                    p.Drop();
                    p.Fails = 0;
                }
                markKey = f.DiamondKey;
            }
            for (int i = 0; i < f.MarkCount && i < marks.Length; i++)
            {
                Part p = marks[i];
                if (p.GaveUp) continue;
                try
                {
                    PartPose at = f.Marks[i];
                    string source;                  // (what /wp status says about the diamond is about the marker's own)
                    if (p.Obj == null) p.Made(MakeDiamond(d3d, f.DiamondKey, at.Lat, at.Lng, at.Alt, out source), at.Lat, at.Lng, at.Alt);
                    Put(p, at, f.MarkSizes[i], f.Flat);
                    p.Fails = 0;
                }
                catch (Exception ex) { p.Failed(ex); }
            }
            HideMarks(f.MarkCount);

            // the arrow over your own head, aimed at the real spot
            if (f.Pointer)
            {
                if (!pointer.GaveUp)
                {
                    try
                    {
                        if (pointer.Obj == null || pointerSerialMade != f.PointerSerial)
                        {
                            pointer.Drop();
                            D3DObj o = d3d.PointToCoords(f.PointerLat, f.PointerLng, f.PointerAlt, Yellow);
                            pointer.Made(o, 0, 0, 0);
                            o.Scale(ArrowSize);
                            pointerSerialMade = f.PointerSerial;
                            LiftArrow(o);
                        }
                        pointer.Show(true);
                        pointer.Fails = 0;
                    }
                    catch (Exception ex) { pointer.Failed(ex); }
                }
            }
            else
            {
                try { pointer.Show(false); }
                catch (Exception ex) { pointer.Failed(ex); }
            }
        }

        /// <summary>The monsters' diamonds from this one on aren't needed just now: out of sight, kept for the next time.</summary>
        void HideMarks(int from)
        {
            for (int i = from; i < marks.Length; i++)
            {
                try { marks[i].Show(false); }
                catch (Exception ex) { marks[i].Failed(ex); }
            }
        }

        /// <summary>Moves the arrow from head height to above your head. If Decal won't, it stays where Decal put it.</summary>
        void LiftArrow(D3DObj o)
        {
            try
            {
                int me = core.CharacterFilter.Id;
                if (me == 0) { arrowNote = "your character's id isn't known yet"; return; }
                o.Anchor(me, ArrowHeight, 0f, 0f, ArrowLift);
                arrowNote = "";
            }
            catch (Exception ex) { arrowNote = ex.Message; }
        }

        /// <summary>Moves, sizes, turns and shows a part that exists.</summary>
        void Put(Part p, PartPose at, float size, bool flat)
        {
            p.Place(at, size);
            Turn(p, at, flat);
            p.Show(true);
        }

        /// <summary>
        /// Flat: the part is turned toward its face point, which stands it parallel to the screen. Otherwise, or
        /// when this Decal refuses, it faces the camera's position the way every part did before 1.3.
        /// </summary>
        void Turn(Part p, PartPose at, bool flat)
        {
            if (flat && !flatBroken)
            {
                if (p.FacesPoint && p.FaceLat == at.FaceLat && p.FaceLng == at.FaceLng && p.FaceAlt == at.FaceAlt) return;
                try
                {
                    p.Obj.OrientToCoords(at.FaceLat, at.FaceLng, at.FaceAlt, true);
                    p.FacesPoint = true;
                    p.FaceLat = at.FaceLat; p.FaceLng = at.FaceLng; p.FaceAlt = at.FaceAlt;
                    return;
                }
                catch (Exception ex)
                {
                    // Is it this call, or is the object gone? An object that still takes OrientToCamera is fine,
                    // so it's the call: stop asking for it. A dead object throws again and the caller remakes it.
                    p.Obj.OrientToCamera(true);
                    p.FacesPoint = false;
                    flatBroken = true;
                    flatNote = ex.Message;
                    return;
                }
            }
            if (p.FacesPoint)
            {
                p.Obj.OrientToCamera(true);
                p.FacesPoint = false;
            }
        }

        /// <summary>One line of the label. An empty line means that line is off.</summary>
        void Line(D3DService d3d, Part p, string wanted, PartPose at, float size, int color, bool flat)
        {
            if (string.IsNullOrEmpty(wanted)) { p.Drop(); return; }
            if (p.GaveUp) return;
            try
            {
                if (p.Obj != null && p.Text != wanted)
                {
                    if (remakeText) p.Drop();
                    else
                    {
                        try
                        {
                            p.Obj.SetText(D3DTextType.Text3D, wanted, Font, 0);
                            p.Text = wanted;
                            // new words are a new mesh: say the rest again in case Decal starts it from scratch
                            p.Obj.Color = color;
                            p.Obj.OrientToCamera(true);
                            p.FacesPoint = false;
                            p.Resize();
                        }
                        catch (Exception ex)
                        {
                            // this Decal won't change a text object's words: make a new object each time instead
                            remakeText = true;
                            textNote = ex.Message;
                            p.Drop();
                        }
                    }
                }
                if (p.Obj == null)
                {
                    D3DObj o = d3d.MarkCoordsWith3DText(at.Lat, at.Lng, at.Alt, wanted, Font, 0);
                    p.Made(o, at.Lat, at.Lng, at.Alt);
                    p.Text = wanted;
                    o.Color = color;
                    o.OrientToCamera(true);         // always faces you
                }
                Put(p, at, size, flat);
                p.Fails = 0;
            }
            catch (Exception ex) { p.Failed(ex); }
        }

        /// <summary>The diamond is a picture like the icons. If the picture can't be used, a yellow cube stands in.</summary>
        D3DObj MakeDiamond(D3DService d3d, string key, float lat, float lng, float alt, out string source)
        {
            // (1.12: three colors of it; anything else is the diamond as it comes)
            bool green = key == "diamond_green", gray = key == "diamond_gray";
            try
            {
                D3DObj o = Picture(d3d, green || gray ? key : "diamond", lat, lng, alt);
                source = "picture";
                return o;
            }
            catch (Exception ex)
            {
                source = "a cube, because the picture didn't load (" + ex.Message + ")";
            }
            return d3d.MarkCoordsWithShape(lat, lng, alt, D3DShape.TiltedCube, green ? Green : gray ? Gray : Yellow);
        }

        /// <summary>The icons that are pictures of the plugin's own (1.12: the ! and the ? in green and in gray too).</summary>
        internal static readonly string[] Pictures = { "bang", "question", "bang_green", "bang_gray", "question_green", "question_gray" };

        D3DObj MakeIcon(D3DService d3d, string key, float lat, float lng, float alt, out string source)
        {
            if (Array.IndexOf(Pictures, key) >= 0)
            {
                try
                {
                    D3DObj p = Picture(d3d, key, lat, lng, alt);
                    source = "picture " + key + ".png";
                    return p;
                }
                catch (Exception ex)
                {
                    source = "the game's contract icon, because the picture didn't load (" + ex.Message + ")";
                }
            }
            else source = "the game's contract icon";

            D3DObj o = d3d.MarkCoordsWithIcon(lat, lng, alt, ContractIcon);
            try { o.OrientToCamera(true); }
            catch { Kill(o); throw; }
            return o;
        }

        /// <summary>A picture from the icons folder, facing the camera.</summary>
        D3DObj Picture(D3DService d3d, string key, float lat, float lng, float alt)
        {
            string path = Path.Combine(iconDir, key + ".png");
            if (!File.Exists(path)) throw new FileNotFoundException("picture file missing", path);
            D3DObj o = d3d.MarkCoordsWithIconFromFile(lat, lng, alt, path);
            try { o.OrientToCamera(true); }
            catch { Kill(o); throw; }
            return o;
        }

        public void Clear()
        {
            foreach (Part p in parts)
            {
                p.Drop();
                p.Fails = 0;                // a fresh start: optional parts get tried again
            }
            foreach (Part p in marks)
            {
                p.Drop();
                p.Fails = 0;
            }
            for (int i = 0; i < npcs.Length; i++)
            {
                npcs[i].Drop();
                npcs[i].Fails = 0;
                npcKeys[i] = null;
            }
            iconKey = null;
            diamondKey = null;
            markKey = null;
            pointerSerialMade = -1;
            remakeText = false;
            flatBroken = false;
        }

        // ---------------------------------------------------------------- /wp test

        public void ShowTest(IList<TestItem> items)
        {
            ClearTest();
            testNotes.Clear();
            D3DService d3d = core.D3DService;
            int n = 0;
            foreach (TestItem it in items)
            {
                n++;
                D3DObj o = null;
                try
                {
                    switch (it.What)
                    {
                        case "iconfile":
                            o = Picture(d3d, it.Arg, it.Lat, it.Lng, it.Alt);
                            break;
                        case "icongame":
                            o = d3d.MarkCoordsWithIcon(it.Lat, it.Lng, it.Alt, ContractIcon);
                            o.OrientToCamera(true);
                            break;
                        case "shape":
                            o = d3d.MarkCoordsWithShape(it.Lat, it.Lng, it.Alt, D3DShape.TiltedCube, Yellow);
                            break;
                        default:
                            o = d3d.MarkCoordsWith3DText(it.Lat, it.Lng, it.Alt, it.Arg, Font, 0);
                            o.Color = it.What == "textdark" ? EdgeColor : LabelColor;
                            o.OrientToCamera(true);
                            break;
                    }
                    o.Scale(it.Size);
                    o.Visible = true;
                    test.Add(o);
                    testNotes.Add(n + " made");
                }
                catch (Exception ex)
                {
                    Kill(o);
                    testNotes.Add(n + " failed: " + ex.Message);
                }
            }
        }

        public void ClearTest()
        {
            foreach (D3DObj o in test) Kill(o);
            test.Clear();              // the notes stay for /wp status until the next test
        }

        bool AnyFlat()
        {
            foreach (Part p in parts) if (p.Obj != null && p.FacesPoint) return true;
            return false;
        }

        public string Describe()
        {
            StringBuilder b = new StringBuilder("3D objects:");
            for (int i = 0; i < parts.Length; i++)
            {
                Part p = parts[i];
                b.Append(' ').Append(p.Name).Append(p.Obj != null ? " yes" : " no");
                if (p.Obj == null && p.Fails > 0) b.Append(p.GaveUp ? " (gave up: " : " (failed: ").Append(p.Note).Append(')');
                b.Append(i == parts.Length - 1 ? "." : ",");
            }
            if (diamond.Obj != null && diamondSource.Length > 0) b.Append('\n').Append("Diamond: ").Append(diamondSource).Append('.');
            if (icon.Obj != null && iconSource.Length > 0) b.Append('\n').Append("Icon: ").Append(iconSource).Append('.');
            if (remakeText) b.Append('\n').Append("Label: Decal wouldn't change the words of a text object (").Append(textNote).Append("), so each change makes a new one.");
            if (flatBroken) b.Append('\n').Append("Facing: Decal wouldn't turn a part toward a point (").Append(flatNote).Append("), so the parts face the camera the old way.");
            else if (diamond.Obj != null || icon.Obj != null)
                b.Append('\n').Append("Facing: ").Append(AnyFlat() ? "flat to the screen." : "toward the camera, the old way.");
            if (pointer.Obj != null && arrowNote.Length > 0) b.Append('\n').Append("Arrow: Decal wouldn't move it above your head (").Append(arrowNote).Append("), so it sits at head height.");
            // 1.11: the diamonds over a kill step's other monsters, when there are any or one of them failed
            int showing = 0, failed = 0;
            string why = "";
            foreach (Part p in marks)
            {
                if (p.Showing) showing++;
                else if (p.Obj == null && p.Fails > 0) { failed++; why = p.Note; }
            }
            if (showing > 0 || failed > 0)
                b.Append('\n').Append("Monster diamonds: ").Append(showing).Append(" showing")
                 .Append(failed > 0 ? ", " + failed + " couldn't be made (" + why + ")" : "").Append('.');
            // 1.12: the icons over the NPCs around you, the same way
            showing = 0; failed = 0; why = "";
            foreach (Part p in npcs)
            {
                if (p.Showing) showing++;
                else if (p.Obj == null && p.Fails > 0) { failed++; why = p.Note; }
            }
            if (showing > 0 || failed > 0)
                b.Append('\n').Append("NPC icons: ").Append(showing).Append(" showing")
                 .Append(failed > 0 ? ", " + failed + " couldn't be made (" + why + ")" : "").Append('.');
            b.Append('\n').Append("Pictures in ").Append(iconDir).Append(':');
            string[] names = { "bang", "question", "diamond", "bang_green", "bang_gray", "question_green", "question_gray", "diamond_green", "diamond_gray" };
            for (int i = 0; i < names.Length; i++)
                b.Append(' ').Append(names[i]).Append(".png ").Append(File.Exists(Path.Combine(iconDir, names[i] + ".png")) ? "found" : "MISSING")
                 .Append(i == names.Length - 1 ? "." : ",");
            if (testNotes.Count > 0) b.Append('\n').Append(test.Count > 0 ? "Test row: " : "Last test row: ").Append(string.Join(", ", testNotes.ToArray())).Append('.');
            return b.ToString();
        }
    }
}
