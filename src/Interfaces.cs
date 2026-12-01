// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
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
        public string IconKey = "";         // bang | question | contract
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
    }

    /// <summary>One sample in the row that /wp test puts in front of you.</summary>
    public sealed class TestItem
    {
        public string What = "";            // iconfile | icongame | shape | text | textdark
        public string Arg = "";             // icon key, game icon id, shape name or the text
        public float Lat, Lng, Alt, Size;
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

        // ---- for the quest tracker
        /// <summary>
        /// Has the game run a chat command as if you had typed it. The engine calls this with "/myquests" and
        /// nothing else, and only when you asked it to (Engine.TrackAsk).
        /// </summary>
        void TypeCommand(string text);
    }
}
