// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// Interfaces.cs - the two seams between the logic (Engine) and the game.
// The plugin implements them with Decal; the offline tests implement them with fakes.
using System;
using System.Collections.Generic;

namespace WaypointMarker
{
    /// <summary>Where one part of the marker stands, in what Decal's D3DService takes: map units and meters up.</summary>
    public struct PartPose
    {
        public float Lat, Lng, Alt;                 // the middle of the part
        public float FaceLat, FaceLng, FaceAlt;     // the point it is turned toward (only when the frame is Flat)
    }

    /// <summary>Everything the 3D marker should look like right now. The engine fills it in; the drawer makes it so.</summary>
    public sealed class MarkerFrame
    {
        public bool Visible;
        // The parts, bottom to top: the diamond on the spot (already pulled in to range), the icon, the distance, the name.
        public PartPose Diamond, Icon, TextLine, TitleLine;
        // Each label line has a dark copy just behind it, a little lower and to the right, so the words read on
        // sand and on sky alike.
        public PartPose TextEdge, TitleEdge;
        public bool Edge;                   // the dark copies are on
        public float DiamondSize, IconSize, TextSize;   // meters; 0 = that part is off. TextSize is for both label lines
        public string IconKey = "";         // bang | question (1.12: also with _green or _gray after it) | contract; "" with no icon
        public string DiamondKey = "diamond";   // 1.12: diamond | diamond_green | diamond_gray: the marker's diamond, and the monsters' diamonds with it
        public string Title = "";           // the label's upper line: the name
        public string Text = "";            // the label's lower line: the distance
        // Flat: the game's camera is known, and every part is turned toward its Face point, which lies straight back
        // along the camera's line of sight. That stands the part flat to the screen: level words, upright letters.
        // Not flat: Decal turns each part toward the camera's position, which leans them when they're off to the side.
        public bool Flat;
        // The spot is off the screen (or too near its edge for the label), so the marker is pinned at the edge toward it.
        public bool Pinned;
        public bool Pointer;                // the arrow over your head
        public float PointerLat, PointerLng, PointerAlt;   // what it points at: the real spot, not pulled in
        public int PointerSerial;           // changes when the arrow has to be made again
        /// <summary>
        /// More diamonds (1.11): one over each of a kill step's other monsters within reach of you. Marks[i] and
        /// MarkSizes[i] count for i below MarkCount; what the arrays hold past that is left over.
        /// </summary>
        public const int MaxMarks = 16;
        public readonly PartPose[] Marks = new PartPose[MaxMarks];
        public readonly float[] MarkSizes = new float[MaxMarks];
        public int MarkCount;
        /// <summary>
        /// The NPCs around you that have something for you (1.12): an icon over each. Every NPC keeps its place
        /// in these arrays for as long as it has its icon, so nothing is made anew when another comes or goes.
        /// NpcKeys[i] says which icon (bang or question, as it comes or with _green or _gray after it); "" = that
        /// place is empty. These count whether or not the marker itself shows (Visible).
        /// </summary>
        public const int MaxNpcs = 24;
        public readonly PartPose[] Npcs = new PartPose[MaxNpcs];
        public readonly float[] NpcSizes = new float[MaxNpcs];
        public readonly string[] NpcKeys = new string[MaxNpcs];
    }

    /// <summary>One sample in the row that /wp test puts in front of you.</summary>
    public sealed class TestItem
    {
        public string What = "";            // iconfile | icongame | shape | text | textdark
        public string Arg = "";             // icon key, game icon id, shape name or the text
        public float Lat, Lng, Alt, Size;
    }

    /// <summary>One creature the game shows around you: the game's id for it, its name, and where it stands.</summary>
    public struct Creature
    {
        public int Id;
        public string Name;
        public AcPos Pos;
    }

    /// <summary>One thing or stack in your packs: its class id (0 = not known), its name, and how many.</summary>
    public struct PackItem
    {
        public int ClassId;
        public string Name;
        public int Count;
    }

    public interface IDrawer
    {
        void Apply(MarkerFrame f);
        void Clear();
        void ShowTest(IList<TestItem> items);
        void ClearTest();
        /// <summary>One or more lines for /wp status: what exists, what failed.</summary>
        string Describe();
    }

    public interface IGame
    {
        bool TryGetPlayer(out AcPos pos, out double headingDegrees);
        /// <summary>The game's camera, when it can be told. why says what's in the way when it can't.</summary>
        bool TryGetCamera(out CameraPose cam, out string why);
        bool TryGetSelection(out AcPos pos, out string name);
        void Say(string text);

        // ---- for the fast routes: who is travelling, and what the game shows around them
        /// <summary>Your character's name, "" when not known.</summary>
        string CharacterName { get; }
        /// <summary>Your character's level, 0 when not known.</summary>
        int Level { get; }
        /// <summary>Your Run skill with buffs, 0 when not known.</summary>
        double RunSkill { get; }
        /// <summary>Is this spell in your spellbook?</summary>
        bool KnowsSpell(int spellId);
        /// <summary>Where a game object stands and what it is called (the target of a tie spell).</summary>
        bool TryGetObject(int id, out AcPos pos, out string name);
        /// <summary>The portal the game shows nearest to a spot, if one stands within so many meters of it.</summary>
        bool TryGetPortalNear(AcPos spot, double within, out AcPos pos, out string name);

        // ---- for quests
        /// <summary>How many of an item are in your packs, stacks counted: by its class id, or failing that by its name.</summary>
        int CountItem(int classId, string name);
        /// <summary>
        /// The monsters the game shows around you right now that go by one of these names (Engine.Wanted), added
        /// to the list. Only reads what the game client already has. False when the game can't say.
        /// </summary>
        bool TryGetCreatures(string[] names, List<Creature> into);
        /// <summary>
        /// The NPCs and vendors the game shows around you right now, added to the list (1.12). Only reads what
        /// the game client already has. False when the game can't say.
        /// </summary>
        bool TryGetNpcs(List<Creature> into);
        /// <summary>
        /// What is in your packs, one entry for each thing or stack (1.12): for seeing in one look whether you
        /// carry something an NPC around you takes. False when the game can't say.
        /// </summary>
        bool TryGetPack(List<PackItem> into);

        // ---- for the quest tracker
        /// <summary>
        /// Has the game run a chat command as if you had typed it. The engine calls this with "/myquests" and
        /// nothing else, and only when you asked it to (Engine.TrackAsk).
        /// </summary>
        void TypeCommand(string text);
    }
}
