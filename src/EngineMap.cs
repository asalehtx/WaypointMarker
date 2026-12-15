// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// EngineMap.cs - the map (1.16): what it looks at (the land, or the dungeon you are in or have marked), what is
// drawn on it (you, the marker, the quest you follow and its items, NPCs with a quest for you, towns, portals,
// lifestones, your favorites) and what a drag, the wheel and a click do. The window only shows the picture
// made here and passes on what the mouse did, so all of this runs in the offline tests. No Decal types.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace WaypointMarker
{
    /// <summary>One thing shown on the map, and what a click on it stands for.</summary>
    public sealed class MapMark
    {
        public float Px, Py;            // where on the picture
        public char Icon;               // which picture: see Engine.MapIcons
        public int Tone;                // a quest icon: 0 as it comes, 1 green, 2 gray. A step of your quest: 0 the one you're on, 1 another
        public string Name = "";        // the label, and what the line under the map says
        public string Info = "";        // more for that line
        public bool Label;              // its name is written beside it where there is room
        public int Face;                // the letters' size: 0 small, 1 larger
        public int Rank;                // higher: drawn later (on top), labelled first, wins a click
        public bool Faded;              // on another level of the dungeon than the one looked at
        public float Radius = 5;        // how far around it a click still counts as on it
        public string Symbol = "";      // 1.17: which of the map's pictures it is drawn with (symbol_city, ...); "" for none
        public int Side;                // ...and how many pixels wide
        public Place Place;             // a click marks this
        public List<QuestHit> Begins;   // a click offers these quests (each at the talk it begins with)
        public string Waits = "";       // what this NPC waits for that you have or did (the ? over it): said at a click
        public int Spot = -1;           // one of the places of the step you're on: its number among them
        public bool OfQuest;            // a place of the quest you follow
    }

    public sealed partial class Engine
    {
        public delegate MapFont MapFontLoader();
        /// <summary>1.17: the map's pictures (Mattekar's symbols, rose, fibre and edge), from the DLL.</summary>
        public delegate MapArt MapArtLoader();

        /// <summary>
        /// The pictures a mark can have. A you, M the marker, W where the marker's next stop is, ! and ? quest
        /// icons, k something to kill, i something to pick up or open, T a town, P a portal, L a lifestone,
        /// N an NPC, V a vendor, S one of your favorites, . a far-off quest giver.
        /// </summary>
        public const string MapIcons = "AMW!?kiTPLNVS.";

        /// <summary>How close and how far the map zooms: meters to a pixel, on the land and in a dungeon.</summary>
        public const double MapOutNear = 0.25, MapOutFar = 160.0, MapInNear = 0.04, MapInFar = 2.5;
        public const double MapZoomStep = 1.5, MapOutStart = 6.0, MapInStart = 0.4;
        public const int MapMinSide = 96, MapMaxSide = 1600;
        /// <summary>Which NPCs have a quest for you is worked out anew this often (timers run out), and whenever your quest list changes.</summary>
        internal const int MapGiversMs = 30000;
        /// <summary>
        /// How far you may walk, as a share of how far the map looks, before who has a quest for you is worked out
        /// anew: a quarter of ten kilometers is two and a half, so a trip across a land does it and a walk doesn't.
        /// </summary>
        internal const double MapNearMoved = 0.25;
        /// <summary>Seen from further than this many meters a pixel, things of that kind are left off the land's map.</summary>
        public const double MapPortalsFrom = 24.0, MapLifestonesFrom = 12.0, MapNpcsFrom = 4.0, MapGiverIconsFrom = 20.0;
        public const double MapPortalNamesFrom = 3.0, MapNpcNamesFrom = 1.2;
        public const int MapMaxLabels = 90;
        /// <summary>
        /// The marker's ring is drawn over the plain places and under everything else (quests, towns, favorites,
        /// you): a ring is wider than an icon, so both show, and a click on the icon inside the ring is the icon's.
        /// </summary>
        public const int MapMarkerRank = 35;
        /// <summary>
        /// The ground is painted this many pixels wider than the picture on every side, so that while you run
        /// (or pull the map a little) the picture is cut from what is painted already.
        /// </summary>
        public const int MapMargin = 48;
        /// <summary>The mouse let go this near to where it went down: a click, not a pull.</summary>
        public const int MapClickSlack = 4;

        public delegate string[] MapFolderFinder();

        public readonly MapSource MapFiles = new MapSource();
        /// <summary>Folders the game's files may be in, the likeliest first.</summary>
        public string[] MapFolders = new string[0];
        /// <summary>
        /// The plugin's way to find those folders. It is asked once, and not before the game's files are first
        /// looked for: until the map is opened (or asked about), nothing is looked up anywhere.
        /// </summary>
        public MapFolderFinder MapFindFolders;
        /// <summary>The file that keeps the folder picked with /wp map dats (one line), or null for none.</summary>
        public string MapFolderFile;
        /// <summary>The map window should be open: the window goes by this. /wp map and the Map button flip it.</summary>
        public bool MapWanted;
        /// <summary>The plugin has a way to show the map window (it needs Virindi View Service); why not, when it hasn't.</summary>
        public bool MapAvailable = true;
        public string MapUnavailableWhy = "";
        /// <summary>The line under the map's picture.</summary>
        public string MapStatusLine = "";
        /// <summary>The land is read in a thread of its own. The tests read it on the spot.</summary>
        internal bool MapBackground = true;

        MapFontLoader mapFontLoader;
        MapFont mapFont;
        MapArtLoader mapArtLoader;
        MapArt mapArt;
        bool mapArtTried;
        bool mapFontTried, mapFilesTried;
        MapCanvas mapBase, mapPic;
        string mapBaseKey;
        MapLook mapBaseLook;
        int mapBasePaints;                  // how often the ground was painted (the tests count on it)
        int mapBaseScrolls;                 // ...and how often moved along, with only the strips new to it painted
        MapCanvas mapBaseSpare;             // the ground being moved along is copied into this, then the two swap
        long mapOverKey = -1;
        bool mapPending;                    // a picture was made that the window hasn't been handed yet
        bool mapDown, mapPulled;            // the mouse: its button is down on the picture; it has moved since
        int mapDownX, mapDownY, mapLastX, mapLastY;
        bool mapFollow = true;
        int mapBlock;                       // 0 = the land; else the landblock (0xXXYY) of the dungeon looked at
        double mapX = LandData.WorldMeters / 2, mapY = LandData.WorldMeters / 2;   // the middle of what is looked at
        double mapMppOut = MapOutStart, mapMppIn = MapInStart;
        int mapLevelPick = -2;              // -2: the level you are on (or all of them); -1: all; else that level
        MapLook mapLook;
        bool mapLookSet;
        int mapLevelShown = -1;
        DungeonMap mapDungeon;
        readonly List<MapMark> mapMarks = new List<MapMark>();
        int mapHoverX = -1, mapHoverY = -1;
        MapMark mapHover;
        string mapNote = "";                // what the last click or button came to, shown under the map for a while
        int mapNoteUntil;

        sealed class MapGiver
        {
            public QuestSpot Spot;
            public string Key = "";         // bang or question, as it comes or with _green or _gray after it
            public readonly List<QuestHit> Begins = new List<QuestHit>();
            public readonly List<string> Offers = new List<string>();      // the quests it hands out, by name
            public readonly List<string> Waits = new List<string>();       // the quests it waits for you in: you have what it takes, or the kills are done
        }

        List<MapGiver> mapGivers;
        int mapGiversAt, mapGiversSerial = -1, mapGiversLevel = -1, mapGiversStep = -2, mapGiversTaken = -1;
        Quest mapGiversQuest;
        bool mapGiversPrimed, mapGiversRing;
        int mapGiversBlock = -1;             // which dungeon was open when the list was worked out
        int mapGiverRuns;
        double mapGiversNear = -1;
        AcPos mapGiversFrom;                 // where you stood when the list was worked out
        readonly List<PackItem> mapPack = new List<PackItem>();

        public void SetMapFont(MapFontLoader loader)
        {
            mapFontLoader = loader;
            mapFont = null;
            mapFontTried = false;
        }

        /// <summary>For the tests: the map's letters as given.</summary>
        public void SetMapFont(MapFont font)
        {
            mapFont = font;
            mapFontTried = true;
        }

        public void SetMapArt(MapArtLoader loader)
        {
            mapArtLoader = loader;
            mapArt = null;
            mapArtTried = false;
        }

        /// <summary>For the tests: the map's pictures as given.</summary>
        public void SetMapArt(MapArt art)
        {
            mapArt = art;
            mapArtTried = true;
        }

        /// <summary>The map's pictures, read the first time they are needed; null when they can't be (the map draws without them).</summary>
        MapArt MapPictures()
        {
            if (mapArt == null && !mapArtTried)
            {
                mapArtTried = true;
                try { if (mapArtLoader != null) mapArt = mapArtLoader(); }
                catch (Exception ex) { lastError = "map pictures: " + ex.Message; }
            }
            return mapArt;
        }

        MapFont MapLetters()
        {
            if (mapFont == null && !mapFontTried)
            {
                mapFontTried = true;
                try { if (mapFontLoader != null) mapFont = mapFontLoader(); }
                catch (Exception ex) { lastError = "map letters: " + ex.Message; }
            }
            return mapFont;
        }

        // ================================================================== commands

        void MapCommand(string arg)
        {
            string word = arg, rest = "";
            int sp = arg.IndexOf(' ');
            if (sp > 0) { word = arg.Substring(0, sp); rest = arg.Substring(sp + 1).Trim(); }
            switch (word.ToLowerInvariant())
            {
                case "":
                    MapWant(!MapWanted);
                    return;
                case "on":
                case "open":
                case "show":
                    MapWant(true);
                    return;
                case "off":
                case "close":
                case "hide":
                    MapWant(false);
                    return;
                case "me":
                case "mark":
                case "in":
                case "out":
                case "up":
                case "down":
                    MapButton(word.ToLowerInvariant());
                    if (mapNote.Length > 0) Out(mapNote);
                    return;
                case "places":
                    {
                        // 1.19: what 1.16 to 1.18 had as one box, now a box for each kind of place: all of them at once
                        string v = rest.ToLowerInvariant();
                        if (v == "on" || v == "off") MapShowAll(MapPlaceFilters, v == "on");
                        else if (v.Length > 0) break;
                        Out(MapShowsWords(MapPlaceFilters));
                        return;
                    }
                case "near":
                case "range":
                    {
                        string v = rest.Trim().ToLowerInvariant();
                        if (v == "all" || v == "world" || v == "0" || v == "off") { Settings.MapNear = 0; Touch(); }
                        else if (v.Length > 0)
                        {
                            int meters;
                            if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out meters) || meters < 0)
                            {
                                Out("/wp map near <meters>: how far from you the map looks for NPCs and quests. /wp map near all: as far as the world goes.");
                                return;
                            }
                            Settings.MapNear = meters;
                            Touch();                                  // which keeps it, cuts it to the most it takes, and draws the map anew
                        }
                        Out(MapNearWords());
                        return;
                    }
                case "dats":
                case "files":
                case "folder":
                    MapFolderCommand(rest);
                    return;
                case "check":
                    MapOpenFiles();
                    Out(MapFiles.Check());
                    return;
                case "status":
                    foreach (string line in MapStatusLines(true)) Out(line);
                    return;
                case "help":
                case "?":
                    break;
                default:
                    {
                        // 1.19: one of the map's filters, by the word on its box (or that word without its s)
                        int filter = MapFilterNamed(word);
                        if (filter < 0) { Out("/wp map " + word + "? That isn't one of the map's commands."); break; }
                        string v = rest.ToLowerInvariant();
                        if (v == "on" || v == "off") MapShowAll(new int[] { filter }, v == "on");
                        else if (v.Length > 0) break;
                        Out(MapShowsWords(new int[] { filter }));
                        return;
                    }
            }
            Out("/wp map: opens or closes the map window. Drag it to move around, the wheel zooms, a click marks: a spot, a place, an NPC with a quest.");
            Out("/wp map me | mark | in | out | up | down: back to you, to the marker, closer, further, a dungeon's next level up or down.");
            Out("/wp map quests | npcs | vendors | towns | portals | dungeons | lifestones | landmarks | regions | favorites on|off: what is drawn on it, "
                + "as the boxes over it have it. /wp map places on|off: every kind of place at once. /wp map near <meters|all>: how far it looks for NPCs and quests.");
            Out("/wp map dats [folder|auto]: where the game's files are. /wp map check | status");
        }

        // ---- 1.19: what the map shows, each kind with a box of its own

        /// <summary>The map's filters: the word on each box over the map, which in small letters is its name in /wp map too.</summary>
        static readonly string[] MapFilterNames = { "Quests", "NPCs", "Vendors", "Towns", "Portals", "Dungeons", "Lifestones", "Landmarks", "Regions", "Favorites" };
        /// <summary>What each one draws, for a sentence: "The map shows ...".</summary>
        static readonly string[] MapFilterWhat = {
            "the NPCs that have a quest for you and the places of the quest you follow", "NPCs", "vendors", "towns", "portals",
            "the ways into dungeons", "lifestones", "landmarks", "the regions' names", "your favorites" };
        public const int MapFilterQuests = 0, MapFilterNpcs = 1, MapFilterVendors = 2, MapFilterTowns = 3, MapFilterPortals = 4, MapFilterDungeons = 5,
            MapFilterLifestones = 6, MapFilterLandmarks = 7, MapFilterRegions = 8, MapFilterFavorites = 9;
        /// <summary>/wp map places: the kinds of place that had one box from 1.16 to 1.18, and the landmarks.</summary>
        static readonly int[] MapPlaceFilters = { MapFilterNpcs, MapFilterVendors, MapFilterTowns, MapFilterPortals, MapFilterDungeons, MapFilterLifestones, MapFilterLandmarks };

        /// <summary>The words on the map window's boxes, a box for each filter, in order.</summary>
        public string[] MapFilterWords { get { return (string[])MapFilterNames.Clone(); } }

        /// <summary>Whether the map shows what a filter is for (its box ticked).</summary>
        public bool MapShows(int filter)
        {
            switch (filter)
            {
                case MapFilterQuests: return Settings.MapQuests;
                case MapFilterNpcs: return Settings.MapNpcs;
                case MapFilterVendors: return Settings.MapVendors;
                case MapFilterTowns: return Settings.MapTowns;
                case MapFilterPortals: return Settings.MapPortals;
                case MapFilterDungeons: return Settings.MapDungeons;
                case MapFilterLifestones: return Settings.MapLifestones;
                case MapFilterLandmarks: return Settings.MapLandmarks;
                case MapFilterRegions: return Settings.MapRegions;
                case MapFilterFavorites: return Settings.MapFavorites;
                default: return false;
            }
        }

        /// <summary>A filter's box ticked or not: the map draws what it is for, or leaves it off. Kept with the character's settings.</summary>
        public void MapShow(int filter, bool on)
        {
            MapShowAll(new int[] { filter }, on);
        }

        void MapShowAll(int[] filters, bool on)
        {
            bool any = false;
            foreach (int f in filters)
            {
                switch (f)
                {
                    case MapFilterQuests: Settings.MapQuests = on; break;
                    case MapFilterNpcs: Settings.MapNpcs = on; break;
                    case MapFilterVendors: Settings.MapVendors = on; break;
                    case MapFilterTowns: Settings.MapTowns = on; break;
                    case MapFilterPortals: Settings.MapPortals = on; break;
                    case MapFilterDungeons: Settings.MapDungeons = on; break;
                    case MapFilterLifestones: Settings.MapLifestones = on; break;
                    case MapFilterLandmarks: Settings.MapLandmarks = on; break;
                    case MapFilterRegions: Settings.MapRegions = on; break;
                    case MapFilterFavorites: Settings.MapFavorites = on; break;
                    default: continue;
                }
                any = true;
            }
            if (any) Touch();
        }

        /// <summary>A filter by its name in /wp map: the word on its box in any letters, with or without its s. -1 for none.</summary>
        static int MapFilterNamed(string word)
        {
            string w = word.ToLowerInvariant();
            for (int i = 0; i < MapFilterNames.Length; i++)
            {
                string name = MapFilterNames[i].ToLowerInvariant();
                if (w == name || w + "s" == name) return i;
            }
            return -1;
        }

        /// <summary>What the map shows of some filters, in a sentence.</summary>
        string MapShowsWords(int[] filters)
        {
            List<string> on = new List<string>(), off = new List<string>();
            foreach (int f in filters) (MapShows(f) ? on : off).Add(MapFilterWhat[f]);
            if (off.Count == 0) return "The map shows " + MapAnd(on, "and") + ".";
            if (on.Count == 0) return "The map doesn't show " + MapAnd(off, "or") + ".";
            return "The map shows " + MapAnd(on, "and") + ", and not " + MapAnd(off, "or") + ".";
        }

        /// <summary>The filters for the status line: every box ticked, or which are not.</summary>
        string MapFiltersWords()
        {
            List<string> off = new List<string>();
            for (int i = 0; i < MapFilterNames.Length; i++) if (!MapShows(i)) off.Add(MapFilterNames[i]);
            if (off.Count == 0) return "every box ticked";
            if (off.Count == MapFilterNames.Length) return "every box unticked";
            return (off.Count == 1 ? "the box for " : "the boxes for ") + MapAnd(off, "and") + " unticked";
        }

        /// <summary>Words in a row: "a", "a and b", "a, b and c".</summary>
        static string MapAnd(List<string> words, string last)
        {
            if (words.Count == 0) return "";
            if (words.Count == 1) return words[0];
            return string.Join(", ", words.GetRange(0, words.Count - 1).ToArray()) + " " + last + " " + words[words.Count - 1];
        }

        /// <summary>1.18: how many buildings the land has, and how many of them are drawn in their own shape.</summary>
        internal static string MapBuildingWords(LandData land)
        {
            string count = land.BuildingX.Length + (land.BuildingX.Length == 1 ? " building" : " buildings");
            if (land.Models == 0) return count;
            return count + " (" + (land.BuildingsShaped == land.BuildingX.Length ? "all" : land.BuildingsShaped.ToString()) + " in their own shape)";
        }

        /// <summary>How far the map looks for NPCs and quests, in words, with what it costs to look further.</summary>
        string MapNearWords()
        {
            if (Settings.MapNear <= 0)
                return "The map looks for NPCs with a quest, and for NPCs and vendors, as far as the world goes. That is every one of them on a map of the whole land: "
                     + "a few hundred marks, all worked out anew every half minute. /wp map near <meters> looks closer to home.";
            return "The map looks for NPCs with a quest, and for NPCs and vendors, within " + MapMeters(Settings.MapNear) + " of you. "
                 + "Further off, nothing of either is drawn. /wp map near <meters> changes it, /wp map near all looks as far as the world goes.";
        }

        /// <summary>"10 km" or "750 m".</summary>
        static string MapMeters(int m)
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            if (m < 1000) return m.ToString(inv) + " m";
            return (m % 1000 == 0 ? (m / 1000).ToString(inv) : (m / 1000.0).ToString("0.0", inv)) + " km";
        }

        void MapWant(bool open)
        {
            if (open && !MapAvailable)
            {
                Out("The map window needs Virindi View Service" + (MapUnavailableWhy.Length > 0 ? " (" + MapUnavailableWhy + ")" : "") + ". The rest of the plugin works without it.");
                return;
            }
            if (MapWanted == open) { Out(open ? "The map is open already." : "The map is closed already."); return; }
            MapWanted = open;
            if (Settings.MapOpen != open) { Settings.MapOpen = open; SettingsDirty = true; }
            RaiseChanged();
        }

        /// <summary>The window ran into an error while showing the map: /wp status has it as the last error.</summary>
        public void MapFailed(string what)
        {
            lastError = "the map: " + what;
        }

        /// <summary>The picture handed out last couldn't be put on the screen: it is handed out again the next time one is asked for.</summary>
        public void MapNotShown()
        {
            if (mapPic != null) mapPending = true;
        }

        /// <summary>The window was opened or closed by hand (its own close button): the engine follows.</summary>
        public void MapShown(bool open)
        {
            if (!open) MapMouseLost();
            if (MapWanted == open) return;
            MapWanted = open;
            if (Settings.MapOpen != open) { Settings.MapOpen = open; SettingsDirty = true; }
            RaiseChanged();
        }

        /// <summary>At logoff the window closes. Whether it was open stays in the character's settings, for the next login.</summary>
        void MapLogoff()
        {
            MapMouseLost();
            mapGivers = null;
            mapGiversPrimed = false;
            if (!MapWanted) return;
            MapWanted = false;
            RaiseChanged();
        }

        /// <summary>After login: the map is open again when it was open at logoff.</summary>
        void MapRestore()
        {
            bool open = Settings.MapOpen && MapAvailable;
            if (MapWanted != open) { MapWanted = open; RaiseChanged(); }
            mapFollow = true;
            mapLevelPick = -2;
            mapGiversPrimed = false;
            mapBaseKey = null;
        }

        void MapFolderCommand(string rest)
        {
            if (rest.Length == 0)
            {
                MapOpenFiles();
                if (MapFiles.IsOpen) Out("The game's files: " + MapFiles.Folder + (MapFiles.HasPortal ? "" : " (no " + MapSource.PortalName + " there: dungeon rooms are plain squares)") + ". /wp map dats <folder> picks another, /wp map dats auto looks for them again.");
                else Out("The game's files (" + MapSource.CellName + ", " + MapSource.PortalName + ") weren't found. /wp map dats <folder> says where they are: the folder acclient.exe is in.");
                return;
            }
            string picked = "";
            if (!string.Equals(rest, "auto", StringComparison.OrdinalIgnoreCase))
            {
                picked = MapSource.Clean(rest);
                if (MapSource.Find(new string[] { picked }).Length == 0)
                {
                    Out("There is no " + MapSource.CellName + " in " + (picked.Length > 0 ? picked : rest) + ". The folder is the one acclient.exe is in.");
                    return;
                }
            }
            try
            {
                if (MapFolderFile != null)
                {
                    if (picked.Length > 0) File.WriteAllText(MapFolderFile, picked + Environment.NewLine, Encoding.UTF8);
                    else if (File.Exists(MapFolderFile)) File.Delete(MapFolderFile);
                }
            }
            catch (IOException ex) { lastError = ex.Message; }
            catch (UnauthorizedAccessException ex) { lastError = ex.Message; }
            mapPicked = picked;
            mapPickedRead = true;
            mapFilesTried = false;
            MapFiles.Dispose();
            MapFiles.Why = "";
            MapOpenFiles();
            mapBaseKey = null;
            if (MapFiles.IsOpen) Out("The game's files: " + MapFiles.Folder + ". The map reads its land and rooms from there.");
            else Out("Can't use that: " + (MapFiles.Why.Length > 0 ? MapFiles.Why : "no files found") + ".");
            RaiseChanged();
        }

        string mapPicked = "";
        bool mapPickedRead, mapFoldersAsked;

        /// <summary>Finds and opens the game's files, once. The folder picked by hand comes before the ones the plugin thought of.</summary>
        void MapOpenFiles()
        {
            if (mapFilesTried) return;
            mapFilesTried = true;
            if (!mapPickedRead)
            {
                mapPickedRead = true;
                try
                {
                    if (MapFolderFile != null && File.Exists(MapFolderFile))
                    {
                        string[] lines = File.ReadAllLines(MapFolderFile, Encoding.UTF8);
                        if (lines.Length > 0) mapPicked = MapSource.Clean(lines[0]);
                    }
                }
                catch (IOException ex) { lastError = ex.Message; }
                catch (UnauthorizedAccessException ex) { lastError = ex.Message; }
            }
            if (!mapFoldersAsked && MapFindFolders != null)
            {
                mapFoldersAsked = true;
                try
                {
                    string[] found = MapFindFolders();
                    if (found != null) MapFolders = found;
                }
                catch (Exception ex) { lastError = "looking for the game's files: " + ex.Message; }
            }
            List<string> all = new List<string>();
            if (mapPicked.Length > 0) all.Add(mapPicked);
            if (MapFolders != null) all.AddRange(MapFolders);
            string folder = MapSource.Find(all);
            if (folder.Length == 0) { MapFiles.Why = "the game's files were not found"; return; }
            MapFiles.Open(folder);
        }

        /// <summary>
        /// The map's lines of the status. /wp map status looks for the game's files when that wasn't done yet;
        /// the plugin's own /wp status says how things stand and looks nothing up.
        /// </summary>
        List<string> MapStatusLines(bool look)
        {
            List<string> lines = new List<string>();
            if (look) MapOpenFiles();
            lines.Add("Map: " + (MapWanted ? "open" : "closed") + (MapAvailable ? "" : " (no window: it needs Virindi View Service)")
                + ", NPCs and quests " + (Settings.MapNear > 0 ? "within " + MapMeters(Settings.MapNear) + " of you" : "as far as the world goes") + ", " + MapFiltersWords() + ". "
                + (mapBlock != 0 ? "Looking at the dungeon in landblock " + mapBlock.ToString("X4") : "Looking at the land")
                + (mapFollow ? ", following you." : "."));
            if (!MapFiles.IsOpen && !mapFilesTried)
                lines.Add("Map: the game's files aren't looked for before the map is opened. /wp map status looks now.");
            else if (!MapFiles.IsOpen)
                lines.Add("Map: the game's files " + (MapFiles.Why.Length > 0 ? "can't be used: " + MapFiles.Why : "weren't found") + ". /wp map dats <folder> says where they are.");
            else
            {
                LandData land = MapFiles.Land;
                lines.Add("Map: the game's files are in " + MapFiles.Folder + (MapFiles.HasPortal ? "" : " (no " + MapSource.PortalName + ": rooms are plain squares)") + ". Land: "
                    + (land != null ? land.Blocks + " landblocks, " + MapBuildingWords(land) + ", heights " + (land.HeightsRead ? "from the game's table" : "from the stand-in table")
                           + (land.Damaged > 0 ? ", " + land.Damaged + " records that couldn't be read" : "")
                       : MapFiles.Loading ? "being read, " + MapFiles.Percent + "%" : MapFiles.Why.Length > 0 ? MapFiles.Why : "not read yet (it is when the map first opens)") + ".");
                if (mapDungeon != null && mapBlock != 0)
                    lines.Add("Map: this dungeon has " + mapDungeon.Rooms + " rooms on " + mapDungeon.Levels.Length + (mapDungeon.Levels.Length == 1 ? " level: " : " levels: ")
                        + mapDungeon.Shaped + " drawn from their shapes, " + mapDungeon.Squares + " as plain squares"
                        + (mapDungeon.Outside > 0 ? ", " + mapDungeon.Outside + " rooms of buildings left out" : "")
                        + (mapDungeon.Sealed > 0 ? ", " + mapDungeon.Sealed + " closed-off pieces of rooms left out" : "") + ".");
                if (MapFiles.ShapeProblems.Count > 0)
                    foreach (KeyValuePair<int, string> kv in MapFiles.ShapeProblems)
                    {
                        lines.Add("Map: a rooms' shapes file didn't read whole (0x0D" + kv.Key.ToString("X6") + ": " + kv.Value + "). /wp map check tries them all.");
                        break;
                    }
            }
            return lines;
        }

        // ================================================================== what is looked at

        /// <summary>Which map a position belongs on: 0 = the land's (out of doors, and inside a building), else the dungeon map of its landblock.</summary>
        internal int MapBlockOf(AcPos p)
        {
            if (!p.Indoors) return 0;
            int kind = MapFiles.RoomKind(p.Cell);
            if (kind == 2) return 0;
            if (kind == 1) return p.Block;
            return table.ZoneOf(p) != 0 ? p.Block : 0;      // (the files can't say: the place table's word for it)
        }

        double MapMpp { get { return mapBlock != 0 ? mapMppIn : mapMppOut; } }

        void MapSetMpp(double mpp)
        {
            if (mapBlock != 0) mapMppIn = mpp < MapInNear ? MapInNear : mpp > MapInFar ? MapInFar : mpp;
            else mapMppOut = mpp < MapOutNear ? MapOutNear : mpp > MapOutFar ? MapOutFar : mpp;
        }

        void MapKeepInside()
        {
            if (mapBlock == 0)
            {
                mapX = Math.Max(0, Math.Min(LandData.WorldMeters, mapX));
                mapY = Math.Max(0, Math.Min(LandData.WorldMeters, mapY));
            }
            else if (mapDungeon != null && !mapDungeon.Empty && mapDungeon.Block == mapBlock)
            {
                mapX = Math.Max(mapDungeon.MinX - 20, Math.Min(mapDungeon.MaxX + 20, mapX));
                mapY = Math.Max(mapDungeon.MinY - 20, Math.Min(mapDungeon.MaxY + 20, mapY));
            }
        }

        /// <summary>The mouse pulled the picture by so many pixels: the map moves with it, and stops following you.</summary>
        public void MapDrag(int dx, int dy)
        {
            if (dx == 0 && dy == 0) return;
            mapFollow = false;
            mapX -= dx * MapMpp;
            mapY += dy * MapMpp;
            MapKeepInside();
        }

        /// <summary>The wheel: steps above 0 zoom in. The spot under the mouse stays under it (while following you: you stay in the middle).</summary>
        public void MapZoom(int steps, int px, int py)
        {
            if (steps == 0) return;
            double old = MapMpp;
            MapSetMpp(old / Math.Pow(MapZoomStep, steps));
            double mpp = MapMpp;
            if (mapFollow || !mapLookSet || mpp == old) return;
            double right = px - mapLook.W * 0.5, down = py - mapLook.H * 0.5;
            mapX += right * (old - mpp);
            mapY -= down * (old - mpp);
            MapKeepInside();
        }

        /// <summary>The window's buttons, and the commands of the same names.</summary>
        public void MapButton(string which)
        {
            // (the level and the look are the last picture's: bring them up to date, so that two presses in a row count as two)
            if (mapPic != null && MapCompose(mapPic.W, mapPic.H, lastNow)) mapPending = true;
            mapNote = "";
            switch (which)
            {
                case "in": MapSetMpp(MapMpp / MapZoomStep); break;
                case "out": MapSetMpp(MapMpp * MapZoomStep); break;
                case "me":
                    mapFollow = true;
                    mapLevelPick = -2;
                    if (!haveMe) MapNote("Can't read your position yet.");
                    break;
                case "mark":
                    MapToMarker();
                    break;
                case "up":
                case "down":
                    MapStepLevel(which == "up" ? 1 : -1);
                    break;
            }
        }

        void MapNote(string text)
        {
            mapNote = text;
            mapNoteUntil = unchecked(lastNow + 6000);
        }

        /// <summary>The map goes to the marked spot: on the land, or into the dungeon it is in.</summary>
        void MapToMarker()
        {
            if (target == null) { MapNote("Nothing is marked."); return; }
            mapFollow = false;
            mapLevelPick = -2;
            if (target.Kind == PlaceKind.Dungeon)
            {
                MapLookAt(target.Pos.Block, 0, 0, true);
                return;
            }
            int block = MapBlockOf(target.Pos);
            if (block != 0) MapLookAt(block, target.Pos.X, target.Pos.Y, false);
            else MapLookAt(0, target.Pos.GlobalX, target.Pos.GlobalY, false);
        }

        void MapLookAt(int block, double x, double y, bool whole)
        {
            mapBlock = block;
            mapX = x;
            mapY = y;
            if (block != 0)
            {
                DungeonMap d = MapFiles.Dungeon(block);
                mapDungeon = d;
                if (whole && d != null && !d.Empty)
                {
                    mapX = (d.MinX + d.MaxX) * 0.5;
                    mapY = (d.MinY + d.MaxY) * 0.5;
                    if (mapLookSet)
                    {
                        // far enough out to see all of it
                        double need = Math.Max(((double)d.MaxX - d.MinX + 20.0) / mapLook.W, ((double)d.MaxY - d.MinY + 20.0) / mapLook.H);
                        MapSetMpp(Math.Ceiling(need * 100.0) / 100.0);      // (to a round figure: a centimeter a pixel more or less)
                    }
                    mapLevelPick = -1;
                }
            }
            MapKeepInside();
        }

        void MapStepLevel(int by)
        {
            DungeonMap d = mapDungeon;
            if (mapBlock == 0 || d == null || d.Levels.Length < 2) { MapNote(mapBlock == 0 ? "Levels are a dungeon's." : "This dungeon has one level."); return; }
            // the levels lowest first, and above the highest: all of them at once
            int at = mapLevelShown < 0 ? d.Levels.Length : mapLevelShown;
            at += by;
            if (at < 0) at = 0;
            if (at >= d.Levels.Length) mapLevelPick = -1;
            else mapLevelPick = at;
            MapNote(mapLevelPick < 0 ? "All " + d.Levels.Length + " levels." : "Level " + (mapLevelPick + 1) + " of " + d.Levels.Length + " (counted from the lowest).");
        }

        int MapLevel(DungeonMap d, bool have, AcPos me)
        {
            if (d == null || d.Levels.Length == 0) return -1;
            if (mapLevelPick >= d.Levels.Length) mapLevelPick = d.Levels.Length - 1;
            if (mapLevelPick >= -1) return d.Levels.Length == 1 ? 0 : mapLevelPick;
            if (have && me.Indoors && me.Block == mapBlock) return d.LevelOf(me.Z);
            if (target != null && target.Kind != PlaceKind.Dungeon && target.Pos.Indoors && target.Pos.Block == mapBlock) return d.LevelOf(target.Pos.Z);
            return d.Levels.Length == 1 ? 0 : -1;
        }

        // ================================================================== the picture

        /// <summary>
        /// The map's picture, w by h pixels (0xFFRRGGBB, top row first), or null when it is the same as the one
        /// handed out last. Call it a few times a second while the window is open; MapStatusLine is up to date
        /// after each call.
        /// </summary>
        public int[] MapFrame(int w, int h, int now)
        {
            if (MapCompose(w, h, now)) mapPending = true;
            if (!mapPending) return null;
            mapPending = false;
            return mapPic.Px;
        }

        /// <summary>Works out the picture as things stand. True when it came out different from the last one.</summary>
        bool MapCompose(int w, int h, int now)
        {
            w = w < MapMinSide ? MapMinSide : w > MapMaxSide ? MapMaxSide : w;
            h = h < MapMinSide ? MapMinSide : h > MapMaxSide ? MapMaxSide : h;
            lastNow = now;
            MapOpenFiles();
            MapFiles.Poll();
            if (MapFiles.IsOpen && MapFiles.Land == null && !MapFiles.Loading && MapFiles.Why.Length == 0) MapFiles.BeginLand(MapBackground);

            AcPos me = default(AcPos);
            double heading = 0;
            bool have = !inPortal && game.TryGetPlayer(out me, out heading);
            if (mapFollow && have)
            {
                int block = MapBlockOf(me);
                if (block != mapBlock) { mapBlock = block; mapLevelPick = -2; }
                mapX = block != 0 ? me.X : me.GlobalX;
                mapY = block != 0 ? me.Y : me.GlobalY;
            }
            if (mapPic == null || mapPic.W != w || mapPic.H != h)
            {
                mapPic = new MapCanvas(w, h);
                mapBase = new MapCanvas(w + 2 * MapMargin, h + 2 * MapMargin);
                mapBaseKey = null;
                mapOverKey = -1;
            }
            DungeonMap dungeon = mapBlock != 0 ? MapFiles.Dungeon(mapBlock) : null;
            mapDungeon = dungeon;
            int level = MapLevel(dungeon, have, me);
            mapLevelShown = level;
            double mpp = MapMpp;
            // the middle on a whole pixel: standing still, the ground under the marks doesn't shimmer, and it is painted once
            MapLook look = new MapLook(Math.Round(mapX / mpp) * mpp, Math.Round(mapY / mpp) * mpp, mpp, w, h);
            CultureInfo inv = CultureInfo.InvariantCulture;
            string key = mapBlock.ToString(inv) + "|" + mpp.ToString("R", inv) + "|" + level.ToString(inv) + "|" + MapFiles.Serial.ToString(inv)
                       + "|" + (dungeon != null ? dungeon.Floors.Count : -1).ToString(inv);
            // The ground as painted last still serves when it is the same map at the same zoom and the picture
            // lies inside it: then the picture is cut out of it, so many pixels right and down of its corner.
            int cutX = MapMargin, cutY = MapMargin;
            bool serves = key == mapBaseKey;
            if (serves)
            {
                double right = Math.Round((look.X - mapBaseLook.X) / mpp), up = Math.Round((look.Y - mapBaseLook.Y) / mpp);
                if (Math.Abs(right) > MapMargin || Math.Abs(up) > MapMargin) serves = false;
                else { cutX = MapMargin + (int)right; cutY = MapMargin - (int)up; }
            }
            if (!serves)
            {
                // 1.17: the same map at the same zoom, moved less than half the picture: the ground painted before is
                // moved along and only the strips that come into sight are painted (the ground is the same pixel for
                // pixel either way: each is painted from where it is in the world)
                int right = 0, up = 0;
                bool scroll = key == mapBaseKey;
                if (scroll)
                {
                    right = (int)Math.Round((look.X - mapBaseLook.X) / mpp);
                    up = (int)Math.Round((look.Y - mapBaseLook.Y) / mpp);
                    scroll = Math.Abs(right) * 2 < mapBase.W && Math.Abs(up) * 2 < mapBase.H;
                }
                MapLook was = mapBaseLook;
                mapBaseLook = new MapLook(look.X, look.Y, mpp, mapBase.W, mapBase.H);
                if (scroll)
                {
                    MapScrollBase(was, right, up, dungeon, level);
                    mapBaseScrolls++;
                }
                else
                {
                    MapPaintBase(mapBase, mapBaseLook, dungeon, level);
                    mapBasePaints++;
                }
                mapBaseKey = key;
                cutX = cutY = MapMargin;
            }
            mapLook = look;
            mapLookSet = true;
            MapBuildMarks(look, dungeon, level, have, me, now);
            mapHover = mapHoverX >= 0 ? MapMarkAt(mapHoverX, mapHoverY) : null;
            string status = MapStatus(look, dungeon, level, have, me, now);
            long sig = MapSignature(have, heading, status);
            unchecked { sig = (((sig * 31 + mapBasePaints) * 31 + mapBaseScrolls) * 31 + cutX * 4099 + cutY) * 2 + (Settings.MapRegions ? 1 : 0); }   // (the regions' names are no marks)
            if (sig < 0) sig = ~sig;
            MapStatusLine = status;
            if (sig == mapOverKey) return false;
            mapOverKey = sig;
            for (int y = 0; y < h; y++) Array.Copy(mapBase.Px, (cutY + y) * mapBase.W + cutX, mapPic.Px, y * w, w);
            // the page's aged edge and its border line, which stay with the picture, not the land
            MapArt art = MapPictures();
            MapAtlas.Edge(mapPic, art);
            MapAtlas.Border(mapPic);
            MapDrawMarks(mapPic, look, have, me, heading, dungeon != null);
            return true;
        }

        /// <summary>For the tests and the window: how big the last picture was.</summary>
        public int MapWidth { get { return mapPic != null ? mapPic.W : 0; } }
        public int MapHeight { get { return mapPic != null ? mapPic.H : 0; } }
        internal List<MapMark> MapMarks { get { return mapMarks; } }
        internal int MapBlock { get { return mapBlock; } }
        internal bool MapFollows { get { return mapFollow; } }
        internal MapLook MapLookNow { get { return mapLook; } }
        internal int MapLevelNow { get { return mapLevelShown; } }
        internal int MapBasePaints { get { return mapBasePaints; } }
        internal int MapBaseScrolls { get { return mapBaseScrolls; } }

        /// <summary>
        /// The ground moved along: what was right pixels east and up pixels north of the old middle is the middle now.
        /// What was painted is copied over by that much; the strips the move brings into sight are painted afresh.
        /// </summary>
        void MapScrollBase(MapLook was, int right, int up, DungeonMap dungeon, int level)
        {
            int W = mapBase.W, H = mapBase.H;
            if (mapBaseSpare == null || mapBaseSpare.W != W || mapBaseSpare.H != H) mapBaseSpare = new MapCanvas(W, H);
            // the new pixel (x, y) is the old (x + right, y - up)
            int x0 = Math.Max(0, -right), x1 = Math.Min(W, W - right), y0 = Math.Max(0, up), y1 = Math.Min(H, H + up);
            for (int y = y0; y < y1; y++) Array.Copy(mapBase.Px, (y - up) * W + x0 + right, mapBaseSpare.Px, y * W + x0, x1 - x0);
            MapCanvas t = mapBase; mapBase = mapBaseSpare; mapBaseSpare = t;
            if (x0 > 0) MapPaintStrip(0, 0, x0, H, dungeon, level);
            if (x1 < W) MapPaintStrip(x1, 0, W - x1, H, dungeon, level);
            if (y0 > 0) MapPaintStrip(x0, 0, x1 - x0, y0, dungeon, level);
            if (y1 < H) MapPaintStrip(x0, y1, x1 - x0, H - y1, dungeon, level);
        }

        /// <summary>A strip of the ground painted on its own and put in its place (its pixels lie where the whole ground's would).</summary>
        void MapPaintStrip(int left, int top, int w, int h, DungeonMap dungeon, int level)
        {
            if (w <= 0 || h <= 0) return;
            MapLook b = mapBaseLook;
            MapLook look = new MapLook(b.X + (left + w * 0.5 - b.W * 0.5) * b.Mpp, b.Y - (top + h * 0.5 - b.H * 0.5) * b.Mpp, b.Mpp, w, h);
            MapCanvas strip = new MapCanvas(w, h);
            MapPaintBase(strip, look, dungeon, level);
            for (int y = 0; y < h; y++) Array.Copy(strip.Px, y * w, mapBase.Px, (top + y) * mapBase.W + left, w);
        }
        internal int[] MapPicture { get { return mapPic != null ? mapPic.Px : null; } }
        internal MapMark MapHovered { get { return mapHover; } }

        void MapPaintBase(MapCanvas c, MapLook look, DungeonMap dungeon, int level)
        {
            if (mapBlock != 0) DungeonPainter.Paint(c, look, dungeon, level);
            else
            {
                MapPaintLand(c, look);
                // 1.17: washed into the page, as a drawn map is (Mattekar's atlas look)
                MapAtlas.Grade(c, MapAtlas.WashAt(look.Mpp));
            }
            // ...and the page's fibre, which moves with the land (so it is painted with it, once)
            MapAtlas.Fibre(c, look, MapPictures());
        }

        void MapPaintLand(MapCanvas c, MapLook look)
        {
            if (MapFiles.Painter != null) { MapFiles.Painter.Paint(c, look); return; }
            // No land to draw (the game's files aren't found, or still being read): the place table knows at
            // least which landblocks are land. Enough to see where things are.
            int sea = MapCanvas.Rgb(0x2D, 0x60, 0x8B), ground = MapCanvas.Rgb(0x6E, 0x8C, 0x55);
            for (int py = 0; py < c.H; py++)
            {
                int by = (int)Math.Floor(look.North(py + 0.5) / 192.0);
                for (int px = 0; px < c.W; px++)
                {
                    int bx = (int)Math.Floor(look.East(px + 0.5) / 192.0);
                    c.Px[py * c.W + px] = table.IsLand(bx, by) ? ground : sea;
                }
            }
        }

        long MapSignature(bool have, double heading, string status)
        {
            long sig = 17;
            unchecked
            {
                foreach (MapMark m in mapMarks)
                    sig = sig * 31 + (long)(m.Px * 2) * 7919 + (long)(m.Py * 2) * 104729 + m.Icon * 13 + m.Tone * 3 + (m.Faded ? 1 : 0) + (m.Label ? 5 : 0) + m.Name.GetHashCode();
                sig = sig * 31 + (mapHover != null ? mapMarks.IndexOf(mapHover) + 1 : 0);
                sig = sig * 31 + (have ? (long)(heading / 4) : -1);
                sig = sig * 31 + status.GetHashCode();
            }
            return sig < 0 ? ~sig : sig;
        }

        // ------------------------------------------------------------------ the marks

        /// <summary>
        /// How many pixels wide a place's symbol is drawn: 29 at 0.75 m a pixel and closer, down to 18 from 48 m out,
        /// by the zoom's steps of two (Mattekar's map: its symbols grow from the overview, zoom 6, to the detail,
        /// zoom 0; the sizes as they measure on its screen).
        /// </summary>
        internal static int MapSymbolSide(double mpp)
        {
            double t = (6.0 - MapRegions.ZoomAt(mpp)) / 6.0;
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            return (int)Math.Round(MapSymbolLeast + (MapSymbolMost - MapSymbolLeast) * t);
        }

        public const int MapSymbolLeast = 18, MapSymbolMost = 29;

        /// <summary>A ring's radius round a place's symbol of this side: clear of its ink by gap pixels, and never under least.</summary>
        internal static float MapRingAround(int side, float gap, float least)
        {
            float r = side * 0.5f + gap;
            return r < least ? least : r;
        }

        MapMark MapAdd(MapLook look, double x, double y, char icon, int rank)
        {
            float px = look.Px(x), py = look.Py(y);
            if (px < -12 || py < -12 || px > look.W + 12 || py > look.H + 12) return null;
            MapMark m = new MapMark();
            m.Px = px;
            m.Py = py;
            m.Icon = icon;
            m.Rank = rank;
            mapMarks.Add(m);
            return m;
        }

        /// <summary>Where a position comes on the map being looked at; false when it isn't on that map at all.</summary>
        bool MapSpot(AcPos p, out double x, out double y)
        {
            x = y = 0;
            if (mapBlock != 0)
            {
                if (!p.Indoors || p.Block != mapBlock || MapFiles.RoomKind(p.Cell) == 2) return false;
                x = p.X;
                y = p.Y;
                return true;
            }
            if (table.ZoneOf(p) != 0) return false;
            x = p.GlobalX;
            y = p.GlobalY;
            return true;
        }

        /// <summary>
        /// A place that isn't on the map looked at, but can be got to from it: on the land's map, the way into
        /// the dungeon it is in (the nearest one to the middle of the picture, or to you).
        /// </summary>
        bool MapWayIn(AcPos p, bool have, AcPos me, out double x, out double y, out string inside)
        {
            return MapWayInto(table.GroupOf(p), have, me, out x, out y, out inside);
        }

        /// <summary>The same for a dungeon by its group: where its nearest way in is on the land's map.</summary>
        bool MapWayInto(int group, bool have, AcPos me, out double x, out double y, out string inside)
        {
            x = y = 0;
            inside = "";
            if (mapBlock != 0) return false;
            if (group == 0) return false;
            AcPos from = have && table.GroupOf(me) == 0 ? me : AcPos.FromMap(Geo.ToMap(mapY), Geo.ToMap(mapX), 0);
            Entrance e = table.NearestEntrance(group, from);
            if (e == null) return false;
            x = e.Pos.GlobalX;
            y = e.Pos.GlobalY;
            inside = table.GroupName(group);
            return true;
        }

        bool MapFadedAt(DungeonMap dungeon, int level, double z)
        {
            return dungeon != null && level >= 0 && dungeon.Levels.Length > 1 && dungeon.LevelOf(z) != level;
        }

        void MapBuildMarks(MapLook look, DungeonMap dungeon, int level, bool have, AcPos me, int now)
        {
            mapMarks.Clear();
            bool land = mapBlock == 0;
            double mpp = look.Mpp, x, y;
            double near = Settings.MapNear;
            bool ring = near > 0 && have;                 // outside it, NPCs and vendors and quest givers are left off
            int inBlock = mapBlock;                       // ...but never inside the dungeon you have open: its map is one landblock wide

            // 1.19: each kind of place under a filter of its own (a portal on the land into a dungeon is the dungeon's way in)
            bool towns = Settings.MapTowns, portals = Settings.MapPortals, dungeons = Settings.MapDungeons, lifestones = Settings.MapLifestones;
            bool npcs = Settings.MapNpcs, vendors = Settings.MapVendors;
            if (towns || portals || dungeons || lifestones || npcs || vendors)
                foreach (Place p in table.All)
                {
                    char icon;
                    int rank;
                    bool label = false;
                    switch (p.Kind)
                    {
                        case PlaceKind.Town:
                            if (!towns) continue;
                            icon = 'T'; rank = 60; label = true; break;
                        case PlaceKind.Portal:
                            if (!(p.Role.Length > 0 && land ? dungeons : portals)) continue;
                            if (land && mpp > MapPortalsFrom) continue;
                            icon = 'P'; rank = 30; label = !land || mpp <= MapPortalNamesFrom; break;
                        case PlaceKind.Lifestone:
                            if (!lifestones) continue;
                            if (land && mpp > MapLifestonesFrom) continue;
                            icon = 'L'; rank = 28; break;
                        case PlaceKind.Npc:
                        case PlaceKind.Vendor:
                            if (!(p.Kind == PlaceKind.Vendor ? vendors : npcs)) continue;
                            if (land && mpp > MapNpcsFrom) continue;
                            if (ring && p.Pos.Block != inBlock && !Geo.Within(me, p.Pos, near)) continue;
                            icon = p.Kind == PlaceKind.Vendor ? 'V' : 'N'; rank = 20; label = !land || mpp <= MapNpcNamesFrom; break;
                        default: continue;
                    }
                    if (!MapSpot(p.Pos, out x, out y)) continue;
                    MapMark m = MapAdd(look, x, y, icon, rank);
                    if (m == null) continue;
                    m.Place = p;
                    m.Name = p.Kind == PlaceKind.Portal && p.Role.Length > 0 && land ? p.Role : p.Name;
                    m.Info = p.Kind == PlaceKind.Portal ? (p.Role.Length > 0 && land ? p.Name : "portal") : p.Kind == PlaceKind.Town ? "town" : p.Role.Length > 0 ? p.Role : p.KindWord;
                    m.Label = label;
                    m.Face = p.Kind == PlaceKind.Town ? 1 : 0;
                    m.Radius = p.Kind == PlaceKind.Town ? 6 : 4;
                    m.Faded = MapFadedAt(dungeon, level, p.Pos.Z);
                    // 1.17: a symbol of its kind (Mattekar's): a portal on the land that leads into a dungeon is the dungeon's way in
                    m.Symbol = p.Kind == PlaceKind.Town ? "symbol_city" : p.Kind == PlaceKind.Lifestone ? "symbol_lifestone"
                             : p.Kind == PlaceKind.Vendor ? "symbol_vendor"
                             : p.Kind == PlaceKind.Portal ? (p.Role.Length > 0 && land ? "symbol_dungeon" : "symbol_portal") : "";
                    if (m.Symbol.Length > 0)
                    {
                        m.Side = MapSymbolSide(mpp);
                        m.Radius = m.Side * 0.42f;
                    }
                }

            // 1.19: the world's landmarks (Mattekar's), from its level 5 inward
            if (Settings.MapLandmarks && MapRegions.LevelAt(mpp) <= MapLandmarks.MostLevel)          // (on the land only: MapSpot says so)
                for (int i = 0; i < MapLandmarks.Names.Length; i++)
                {
                    // (each a place of its own, so that a click marks it)
                    Place p = Custom(MapLandmarks.Names[i], AcPos.FromMap(MapLandmarks.NS[i], MapLandmarks.EW[i], 0), false);
                    if (!MapSpot(p.Pos, out x, out y)) continue;
                    MapMark m = MapAdd(look, x, y, 'G', 50);
                    if (m == null) continue;
                    m.Place = p;
                    m.Name = p.Name;
                    m.Info = "landmark";
                    m.Label = true;
                    m.Symbol = "symbol_landmark";
                    m.Side = MapSymbolSide(mpp);
                    m.Radius = m.Side * 0.42f;
                }

            if (Settings.MapFavorites)
                foreach (Place p in Saved.Items)
                {
                    if (!MapSpot(p.Pos, out x, out y)) continue;
                    MapMark m = MapAdd(look, x, y, 'S', 70);
                    if (m == null) continue;
                    m.Place = p;
                    m.Name = p.Name;
                    m.Info = "favorite";
                    m.Label = true;
                    m.Radius = 7;
                    m.Symbol = "symbol_star";
                    m.Side = MapSymbolSide(mpp);
                    m.Radius = m.Side * 0.42f;
                    m.Faded = MapFadedAt(dungeon, level, p.Pos.Z);
                }

            if (Settings.MapQuests)
            {
                List<MapGiver> givers = MapGivers(now);
                if (givers != null)
                    foreach (MapGiver g in givers)
                    {
                        if (ring && g.Spot.Pos.Block != inBlock && !Geo.Within(me, g.Spot.Pos, near)) continue;
                        if (!MapSpot(g.Spot.Pos, out x, out y)) continue;
                        bool question = g.Key.StartsWith("question", StringComparison.Ordinal);
                        bool far = land && mpp > MapGiverIconsFrom;
                        MapMark m = MapAdd(look, x, y, far ? '.' : question ? '?' : '!', question ? 52 : 50);
                        if (m == null) continue;
                        m.Tone = g.Key.EndsWith("_green", StringComparison.Ordinal) ? 1 : g.Key.EndsWith("_gray", StringComparison.Ordinal) ? 2 : 0;
                        m.Name = g.Spot.Name;
                        m.Info = MapGiverInfo(g);
                        m.Waits = MapNames(g.Waits, 4);
                        m.Begins = g.Begins;
                        m.Radius = far ? 4 : 8;
                        m.Faded = MapFadedAt(dungeon, level, g.Spot.Pos.Z);
                        Place p = new Place();
                        p.Kind = PlaceKind.Npc;
                        p.Name = g.Spot.Name;
                        p.Pos = g.Spot.Pos;
                        p.HasZ = g.Spot.HasZ;
                        p.Key = PlaceTable.Normalize(p.Name);
                        m.Place = p;
                    }
                MapQuestMarks(look, dungeon, level, have, me);
            }

            // the marker: where it is, or on the land's map the way into the dungeon it is in (or that it is)
            if (target != null)
            {
                string inside = "";
                bool whole = target.Kind == PlaceKind.Dungeon;
                bool on = whole ? MapWayInto(target.Group, have, me, out x, out y, out inside)
                                : MapSpot(target.Pos, out x, out y) || MapWayIn(target.Pos, have, me, out x, out y, out inside);
                if (on)
                {
                    MapMark m = MapAdd(look, x, y, 'M', MapMarkerRank);
                    if (m != null)
                    {
                        m.Name = target.Title.Length > 0 ? target.Title : target.Name;
                        m.Info = whole ? "the marker: the way in" : inside.Length > 0 ? "the marker: inside " + inside + ", this is the way in" : "the marker";
                        m.Label = true;
                        m.Face = 1;
                        // 1.17: round the symbol of what is marked, not over it
                        m.Side = (int)Math.Ceiling(MapRingAround(MapSymbolSide(look.Mpp), 3f, 11.5f));
                        m.Radius = m.Side - 0.5f;
                        m.Faded = inside.Length == 0 && MapFadedAt(dungeon, level, target.Pos.Z);
                    }
                }
                // and where it sends you first, when that is somewhere else (a portal on the fast way there)
                if (live && liveMain && !liveSelf && MapSpot(liveSpot, out x, out y))
                {
                    float px = look.Px(x), py = look.Py(y);
                    bool same = false;
                    foreach (MapMark other in mapMarks)
                        if (other.Icon == 'M' && Math.Abs(other.Px - px) < 6 && Math.Abs(other.Py - py) < 6) same = true;
                    if (!same)
                    {
                        MapMark m = MapAdd(look, x, y, 'W', MapMarkerRank - 1);
                        if (m != null)
                        {
                            m.Name = liveTitle.Length > 0 ? liveTitle : "Next stop";
                            m.Info = "where the marker sends you first";
                            m.Side = (int)Math.Ceiling(MapRingAround(MapSymbolSide(look.Mpp), 2f, 7f));
                            m.Radius = m.Side;
                        }
                    }
                }
            }

            if (have && MapSpot(me, out x, out y))
            {
                MapMark m = MapAdd(look, x, y, 'A', 100);
                if (m != null)
                {
                    m.Name = "You";
                    m.Info = land ? me.MapText : "";
                    m.Radius = 6;
                }
            }

            mapMarks.Sort(delegate(MapMark a, MapMark b)
            {
                int c = a.Rank.CompareTo(b.Rank);
                if (c != 0) return c;
                c = a.Py.CompareTo(b.Py);
                if (c != 0) return c;
                c = a.Px.CompareTo(b.Px);
                return c != 0 ? c : string.CompareOrdinal(a.Name, b.Name);
            });
        }

        /// <summary>What an NPC's mark says under the map: what it waits for, then the quests it hands out.</summary>
        static string MapGiverInfo(MapGiver g)
        {
            string waits = g.Waits.Count > 0 ? "waits for you: " + MapNames(g.Waits, 2) : "";
            string offers = g.Offers.Count == 0 ? "" : (g.Offers.Count == 1 ? "quest: " : g.Offers.Count.ToString(CultureInfo.InvariantCulture) + " quests: ") + MapNames(g.Offers, 2);
            return waits.Length > 0 && offers.Length > 0 ? waits + "; " + offers : waits + offers;
        }

        /// <summary>The first few names of a list, and how many more there are.</summary>
        static string MapNames(List<string> names, int most)
        {
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < names.Count && i < most; i++)
            {
                if (i > 0) b.Append(", ");
                b.Append(names[i]);
            }
            if (names.Count > most) b.Append(" and ").Append((names.Count - most).ToString(CultureInfo.InvariantCulture)).Append(" more");
            return b.ToString();
        }

        /// <summary>The quest you follow: every place of every step, the step you're on brighter and bigger.</summary>
        void MapQuestMarks(MapLook look, DungeonMap dungeon, int level, bool have, AcPos me)
        {
            if (quest == null) return;
            CultureInfo inv = CultureInfo.InvariantCulture;
            for (int i = 0; i < quest.Steps.Length; i++)
            {
                QuestStep s = quest.Steps[i];
                bool current = i == questStep;
                if (!current && i < questStep) continue;            // what is behind you is done
                char icon;
                switch (LookOf(quest, i))
                {
                    case StepLook.Bang: icon = '!'; break;
                    case StepLook.Question: icon = '?'; break;
                    default:
                        icon = s.Kind == 'K' || s.Kind == 'D' || s.Kind == 'L' ? 'k' : s.Kind == 'E' ? 'P' : 'i';
                        break;
                }
                for (int k = 0; k < s.Spots.Length; k++)
                {
                    QuestSpot sp = s.Spots[k];
                    double x, y;
                    if (!MapSpot(sp.Pos, out x, out y)) continue;
                    MapMark m = MapAdd(look, x, y, icon, current ? 80 : 40);
                    if (m == null) continue;
                    m.Tone = current ? 0 : 1;
                    m.Name = sp.Name.Length > 0 ? sp.Name : s.Text;
                    m.Info = "step " + (i + 1).ToString(inv) + " of " + quest.Steps.Length.ToString(inv) + ": " + s.Text
                           + (sp.Count > 1 ? " (about " + sp.Count.ToString(inv) + " around here)" : "");
                    m.Label = current && s.Spots.Length <= 6;
                    m.Radius = current ? 8 : 6;
                    m.Spot = current ? k : -1;
                    m.OfQuest = true;
                    m.Faded = MapFadedAt(dungeon, level, sp.Pos.Z);
                }
            }
        }

        /// <summary>
        /// The NPCs with something for you, world-wide: a quest you can take now (by your level, your quest list
        /// and its timers: the same rules as the icons over NPCs around you), a kill task to report back on, an
        /// item of yours they take. Worked out anew when your quest list changes, and now and then.
        /// </summary>
        List<MapGiver> MapGivers(int now)
        {
            QuestTable t = Quests();
            if (t == null) return null;
            int level = game.Level;
            // how far to look, and from where: outside that ring an NPC is passed over before its quests are looked at
            double near = Settings.MapNear;
            AcPos me = new AcPos();
            bool haveMe = false;
            double heading;
            try { haveMe = game.TryGetPlayer(out me, out heading); }
            catch (Exception) { haveMe = false; }
            bool ring = near > 0 && haveMe;
            int inBlock = mapBlock;
            if (mapGivers != null && mapGiversPrimed && unchecked(now - mapGiversAt) < 0 && mapGiversSerial == TrackSerial && mapGiversLevel == level
                && ReferenceEquals(mapGiversQuest, quest) && mapGiversStep == questStep && mapGiversTaken == npcTaken.Count
                && mapGiversNear == near && mapGiversRing == ring && mapGiversBlock == inBlock
                && (!ring || Geo.Within(me, mapGiversFrom, near * MapNearMoved))) return mapGivers;
            mapGiversPrimed = true;
            mapGiversAt = unchecked(now + MapGiversMs);
            mapGiversSerial = TrackSerial;
            mapGiversLevel = level;
            mapGiversQuest = quest;
            mapGiversStep = questStep;
            mapGiversTaken = npcTaken.Count;
            mapGiversNear = near;
            mapGiversRing = ring;
            mapGiversFrom = me;
            mapGiversBlock = inBlock;
            mapGiverRuns++;

            Dictionary<string, List<NpcStep>> index = NpcIndex(t);
            QuestTies ties = Ties();
            long utc = UtcClock();
            mapPack.Clear();
            bool packKnown = false, packRead = false;
            Dictionary<string, MapGiver> at = new Dictionary<string, MapGiver>(StringComparer.Ordinal);
            List<MapGiver> list = new List<MapGiver>();
            CultureInfo inv = CultureInfo.InvariantCulture;
            foreach (KeyValuePair<string, List<NpcStep>> kv in index)
                foreach (NpcStep s in kv.Value)
                {
                    if (ring && s.Spot.Pos.Block != inBlock && !Geo.Within(me, s.Spot.Pos, near)) continue;
                    if (!NpcFits(s.Quest, level, ties)) continue;
                    QuestStep step = s.Quest.Steps[s.Step];
                    string k;
                    if (s.Begins)
                    {
                        if (NpcWaits(s.Quest, utc, ties) || NpcBegun(s.Quest, ties)) continue;
                        if (ReferenceEquals(quest, s.Quest) && questStep > s.Step) continue;
                        if (npcTaken.Contains(s.Quest)) continue;
                        k = BangFor(s.Quest, level);
                    }
                    else if (step.Kind == 'G')
                    {
                        if (NpcWaits(s.Quest, utc, ties)) continue;
                        if (!packRead) { packRead = true; packKnown = game.TryGetPack(mapPack); }
                        if (!packKnown || CountIn(mapPack, step.Item, step.ItemName) < step.Need) continue;
                        k = QuestionFor(s.Quest, level);
                    }
                    else
                    {
                        if (!NpcKillsDone(s.Quest, s.Step, ties)) continue;
                        k = QuestionFor(s.Quest, level);
                    }
                    // one mark for an NPC, whatever number of quests it has: by its name and where it stands
                    string spot = kv.Key + "|" + s.Spot.Pos.Cell.ToString("X8") + "|" + ((int)Math.Round(s.Spot.Pos.X)).ToString(inv) + "|" + ((int)Math.Round(s.Spot.Pos.Y)).ToString(inv);
                    MapGiver g;
                    if (!at.TryGetValue(spot, out g))
                    {
                        at[spot] = g = new MapGiver();
                        g.Spot = s.Spot;
                        list.Add(g);
                    }
                    if (NpcRank(k) > NpcRank(g.Key)) g.Key = k;
                    if (s.Begins)
                    {
                        QuestHit h = new QuestHit();
                        h.Quest = s.Quest;
                        h.Step = s.Step;
                        g.Begins.Add(h);
                        if (!g.Offers.Contains(s.Quest.Name)) g.Offers.Add(s.Quest.Name);
                    }
                    else if (!g.Waits.Contains(s.Quest.Name)) g.Waits.Add(s.Quest.Name);
                }
            list.Sort(delegate(MapGiver a, MapGiver b)
            {
                int c = string.CompareOrdinal(a.Spot.Name, b.Spot.Name);
                if (c != 0) return c;
                c = a.Spot.Pos.Cell.CompareTo(b.Spot.Pos.Cell);
                if (c != 0) return c;
                c = a.Spot.Pos.X.CompareTo(b.Spot.Pos.X);
                return c != 0 ? c : a.Spot.Pos.Y.CompareTo(b.Spot.Pos.Y);
            });
            foreach (MapGiver g in list)
            {
                g.Begins.Sort(delegate(QuestHit a, QuestHit b) { return a.Quest.Id.CompareTo(b.Quest.Id); });
                g.Offers.Sort(StringComparer.Ordinal);
                g.Waits.Sort(StringComparer.Ordinal);
            }
            mapGivers = list;
            return list;
        }

        internal int MapGiverCount { get { return mapGivers != null ? mapGivers.Count : 0; } }
        /// <summary>How often the list of who has a quest for you has been worked out (for the tests).</summary>
        internal int MapGiverRuns { get { return mapGiverRuns; } }

        // ------------------------------------------------------------------ drawing the marks

        static readonly int[] QuestTones = { 0xFFD23C, 0x7ED07E, 0xB8B8B8 };
        /// <summary>The letters a quest's ! or ? is written in: the bold ones of the regions' farthest size.</summary>
        const int QuestSignFace = 4;
        const int Rim = 0x1C1814;
        readonly float[] shape = new float[24];

        void MapDrawMarks(MapCanvas c, MapLook look, bool have, AcPos me, double heading, bool vellum)
        {
            MapFont font = MapLetters();
            MapArt art = MapPictures();
            List<int> taken = new List<int>();          // the labels' boxes: left, top, right, bottom
            // 1.17: under everything, the regions' names (on the land's map, from far)
            mapRegionsDrawn.Clear();
            mapRegionsAt.Clear();
            if (!vellum && font != null && Settings.MapRegions) MapDrawRegions(c, look, font, taken);
            MapMark you = null;
            foreach (MapMark m in mapMarks)
            {
                if (m.Icon == 'A') { you = m; continue; }
                MapDrawIcon(c, font, art, m, heading);
            }
            if (you != null)
            {
                // a place's name keeps clear of your arrow (not of all its dark disc: standing in a town, its name still fits beside you)
                taken.Add((int)you.Px - YouClear); taken.Add((int)you.Py - YouClear); taken.Add((int)you.Px + YouClear); taken.Add((int)you.Py + YouClear);
            }
            if (font != null)
            {
                int labels = 0;
                for (int i = mapMarks.Count - 1; i >= 0 && labels < MapMaxLabels; i--)
                {
                    MapMark m = mapMarks[i];
                    if (!m.Label || m.Name.Length == 0 || m.Faded) continue;
                    if (MapLabel(c, font, m, taken, vellum)) labels++;
                }
            }
            // the compass rose, over the places and their names, under your arrow
            MapAtlas.Rose(c, art);
            if (you != null) MapDrawYou(c, you.Px, you.Py, heading);
            if (mapHover != null)
            {
                if (font != null) MapTip(c, font, mapHover);
                c.Ring(mapHover.Px, mapHover.Py, mapHover.Radius + 4, 1.5f, MapAtlas.Link, 230);
            }
        }

        /// <summary>
        /// The regions' names that this zoom writes, each spaced out in muted ink with a rim of the page, under the
        /// places' symbols. A place's name keeps clear of them.
        /// </summary>
        void MapDrawRegions(MapCanvas c, MapLook look, MapFont font, List<int> taken)
        {
            int level = MapRegions.LevelAt(look.Mpp);
            if (level < 5) return;
            // Mattekar's sizes by level (15, 13 and 11 points): faces 2, 3 and 4
            int face = level <= 5 ? 2 : level == 6 ? 3 : 4, alpha = MapRegions.AlphaAt(level);
            if (face >= font.Faces) return;
            int h = font.LineHeight(face);
            for (int i = 0; i < MapRegions.Names.Length; i++)
            {
                if (level < MapRegions.From[i] || level > MapRegions.To[i]) continue;
                string name = MapRegions.Names[i];
                float x = look.Px((MapRegions.EW[i] + Geo.MapOffset) * 240.0), y = look.Py((MapRegions.NS[i] + Geo.MapOffset) * 240.0);
                int w = font.Measure(face, name);
                int left = (int)Math.Round(x - w * 0.5f), top = (int)Math.Round(y - h * 0.5f);
                if (left + w < 0 || top + h < 0 || left >= c.W || top >= c.H) continue;
                font.Draw(c, face, left, top, name, MapAtlas.InkMuted, alpha, MapAtlas.Vellum, alpha * 85 / 100);
                taken.Add(left - 2); taken.Add(top); taken.Add(left + w + 2); taken.Add(top + h);
                mapRegionsDrawn.Add(name);
                mapRegionsAt.Add(x); mapRegionsAt.Add(y);
            }
        }

        readonly List<string> mapRegionsDrawn = new List<string>();
        readonly List<float> mapRegionsAt = new List<float>();
        /// <summary>For the tests: where on the picture each of those names has its middle (x, y).</summary>
        internal List<float> MapRegionsAt { get { return mapRegionsAt; } }
        /// <summary>For the tests: the regions whose names the last picture wrote.</summary>
        internal List<string> MapRegionsDrawn { get { return mapRegionsDrawn; } }

        /// <summary>How far round your arrow its dark disc reaches (Mattekar's map: 13 pixels), and the arrow's gold.</summary>
        public const int YouHalo = 13, YouGold = 0xFFD11F;
        /// <summary>How far round you the names keep clear: the arrow and its black edge.</summary>
        public const int YouClear = 10;

        /// <summary>You: a gold arrow turned the way you face, edged in black, on a dark disc that sets it off from the map (Mattekar's).</summary>
        void MapDrawYou(MapCanvas c, float x, float y, double heading)
        {
            c.Disc(x, y, YouHalo, 0x000000, 140);
            double t = heading * Math.PI / 180.0;
            float fx = (float)Math.Sin(t), fy = -(float)Math.Cos(t), rx = -fy, ry = fx;
            for (int pass = 0; pass < 2; pass++)
            {
                // the black edge a pixel and a half out, then the gold
                float grow = pass == 0 ? 1.5f : 0f;
                float tip = 10f + grow * 1.6f, back = 7f + grow, wing = 7f + grow * 1.3f, notch = 3f - grow * 0.6f;
                shape[0] = x + fx * tip; shape[1] = y + fy * tip;
                shape[2] = x - fx * back + rx * wing; shape[3] = y - fy * back + ry * wing;
                shape[4] = x - fx * notch; shape[5] = y - fy * notch;
                shape[6] = x - fx * back - rx * wing; shape[7] = y - fy * back - ry * wing;
                c.Polygon(shape, 4, pass == 0 ? 0x000000 : YouGold, 255);
            }
        }

        void MapDrawIcon(MapCanvas c, MapFont font, MapArt art, MapMark m, double heading)
        {
            float x = m.Px, y = m.Py;
            int a = m.Faded ? 90 : 255;
            if (m.Symbol.Length > 0 && art != null && m.Side > 0)
            {
                int[] sym = art.Symbol(m.Symbol, m.Side);
                if (sym != null) { MapAtlas.Symbol(c, sym, m.Side, x, y, a); return; }
            }
            switch (m.Icon)
            {
                case 'A':
                    MapDrawYou(c, x, y, heading);
                    break;
                case 'M':
                    {
                        // a yellow ring with a dark edge, round the symbol of what is marked, and a small dot for the very spot
                        float r = m.Side > 0 ? m.Side : 11.5f;
                        c.Ring(x, y, r, 5f, Rim, a * 215 / 255);
                        c.Ring(x, y, r - 1f, 3f, 0xFFD23C, a);
                        c.Disc(x, y, 3.2f, Rim, a * 215 / 255);
                        c.Disc(x, y, 2.2f, 0xFFD23C, a);
                        break;
                    }
                case 'W':
                    {
                        float r = m.Side > 0 ? m.Side : 7f;
                        c.Ring(x, y, r, 3f, Rim, 220);
                        c.Ring(x, y, r - 1f, 1.6f, 0xFFD23C, 255);
                        break;
                    }
                case '!':
                case '?':
                    {
                        // an NPC's icon in the color of its quest's level; a step of your own quest yellow, a later step smaller and pale
                        float r = m.OfQuest && m.Tone == 1 ? 5.5f : 7f;
                        int fill = !m.OfQuest ? QuestTones[m.Tone] : m.Tone == 0 ? 0xFFD23C : 0xC8B88C;
                        c.Disc(x, y, r + 1.2f, Rim, a);
                        c.Disc(x, y, r, fill, a);
                        if (font != null)
                        {
                            // (in the bold letters: the ! or ? reads at this size)
                            int face = font.Faces > QuestSignFace ? QuestSignFace : 1;
                            string s = m.Icon.ToString();
                            int w = font.Measure(face, s);
                            font.Draw(c, face, (int)Math.Round(x - w * 0.5f), (int)Math.Round(y + 4.5f) - font.Ascent(face), s, Rim, a, 0, 0);
                        }
                        break;
                    }
                case '.':
                    c.Disc(x, y, 3.2f, Rim, a);
                    c.Disc(x, y, 2.2f, QuestTones[m.Tone], a);
                    break;
                case 'k':
                    MapDiamond(c, x, y, m.Tone == 0 ? 7.5f : 5.5f, Rim, a);
                    MapDiamond(c, x, y, m.Tone == 0 ? 6f : 4.2f, m.Tone == 0 ? 0xE2543F : 0xC08A7E, a);
                    break;
                case 'i':
                    {
                        float r = m.Tone == 0 ? 6f : 4.5f;
                        MapSquare(c, x, y, r + 1.2f, Rim, a);
                        MapSquare(c, x, y, r, m.Tone == 0 ? 0xF2C14E : 0xC9B27A, a);
                        c.Box((int)Math.Round(x - r), (int)Math.Round(y - 1), (int)Math.Round(x + r), (int)Math.Round(y), Rim, a * 170 / 255);     // a chest's lid line
                        break;
                    }
                case 'T':
                    MapSquare(c, x, y, 4.5f, Rim, a);
                    MapSquare(c, x, y, 3.2f, 0xFFFFFF, a);
                    break;
                case 'P':
                    c.Disc(x, y, 4.4f, Rim, a);
                    c.Disc(x, y, 3.3f, 0xB56BFF, a);
                    c.Disc(x, y, 1.3f, 0xF0DCFF, a);
                    break;
                case 'L':
                    MapDiamond(c, x, y, 5.6f, Rim, a);
                    MapDiamond(c, x, y, 4.3f, 0x66CCF2, a);
                    break;
                case 'N':
                    c.Disc(x, y, 3.6f, MapAtlas.Vellum, a * 200 / 255);
                    c.Disc(x, y, 2.5f, MapAtlas.Ink, a);
                    break;
                case 'V':
                    c.Disc(x, y, 3.6f, Rim, a);
                    c.Disc(x, y, 2.6f, 0xF2A73B, a);
                    break;
                case 'S':
                    MapStar(c, x, y, 8.2f, Rim, a);
                    MapStar(c, x, y, 6.4f, 0xFFE14D, a);
                    break;
                case 'G':
                    {
                        // a landmark without Mattekar's pictures: a peak
                        shape[0] = x; shape[1] = y - 6.5f; shape[2] = x + 6.5f; shape[3] = y + 4.5f; shape[4] = x - 6.5f; shape[5] = y + 4.5f;
                        c.Polygon(shape, 3, Rim, a);
                        shape[0] = x; shape[1] = y - 4f; shape[2] = x + 4.4f; shape[3] = y + 3.2f; shape[4] = x - 4.4f; shape[5] = y + 3.2f;
                        c.Polygon(shape, 3, 0xB89B6A, a);
                        break;
                    }
            }
        }

        void MapDiamond(MapCanvas c, float x, float y, float r, int rgb, int alpha)
        {
            shape[0] = x; shape[1] = y - r;
            shape[2] = x + r * 0.78f; shape[3] = y;
            shape[4] = x; shape[5] = y + r;
            shape[6] = x - r * 0.78f; shape[7] = y;
            c.Polygon(shape, 4, rgb, alpha);
        }

        void MapSquare(MapCanvas c, float x, float y, float r, int rgb, int alpha)
        {
            shape[0] = x - r; shape[1] = y - r;
            shape[2] = x + r; shape[3] = y - r;
            shape[4] = x + r; shape[5] = y + r;
            shape[6] = x - r; shape[7] = y + r;
            c.Polygon(shape, 4, rgb, alpha);
        }

        void MapStar(MapCanvas c, float x, float y, float r, int rgb, int alpha)
        {
            for (int i = 0; i < 10; i++)
            {
                double t = -Math.PI / 2 + i * Math.PI / 5;
                float rr = (i & 1) == 0 ? r : r * 0.45f;
                shape[i * 2] = x + (float)Math.Cos(t) * rr;
                shape[i * 2 + 1] = y + (float)Math.Sin(t) * rr;
            }
            c.Polygon(shape, 10, rgb, alpha);
        }

        /// <summary>A mark's name beside it: to its right, else to its left, below or above, where no other label is. False when there is no room.</summary>
        /// <summary>The strength of the page's rim round a label's letters (Mattekar's: 0.9).</summary>
        public const int LabelRim = 230;

        bool MapLabel(MapCanvas c, MapFont font, MapMark m, List<int> taken, bool vellum)
        {
            int w = font.Measure(m.Face, m.Name), h = font.LineHeight(m.Face);
            if (w <= 0) return false;
            int r = (int)Math.Ceiling(m.Radius) + 2;
            int cx = (int)Math.Round(m.Px), cy = (int)Math.Round(m.Py);
            for (int side = 0; side < 4; side++)
            {
                int left = side == 0 ? cx + r : side == 1 ? cx - r - w : cx - w / 2;
                int top = side == 2 ? cy + r - 2 : side == 3 ? cy - r - h + 2 : cy - h / 2;
                if (left < 1 || top < 0 || left + w > c.W - 1 || top + h > c.H) continue;
                bool free = true;
                for (int i = 0; i + 4 <= taken.Count && free; i += 4)
                    if (left < taken[i + 2] && left + w > taken[i] && top < taken[i + 3] && top + h > taken[i + 1]) free = false;
                if (!free) continue;
                taken.Add(left - 2); taken.Add(top); taken.Add(left + w + 2); taken.Add(top + h);
                // 1.17: the land is a page too now: ink, a pixel's rim of the page round it (Mattekar's labels)
                font.Draw(c, m.Face, left, top, m.Name, ReferenceEquals(m, mapHover) ? MapAtlas.Link : MapAtlas.Ink, 255, MapAtlas.Vellum, LabelRim);
                return true;
            }
            return false;
        }

        /// <summary>The name of the mark under the mouse in a dark box over it, whether or not it has a label.</summary>
        void MapTip(MapCanvas c, MapFont font, MapMark m)
        {
            string text = m.Name;
            int w = font.Measure(0, text), h = font.LineHeight(0);
            if (w <= 0) return;
            int left = (int)Math.Round(m.Px) - w / 2, top = (int)Math.Round(m.Py) - (int)m.Radius - h - 8;
            if (top < 2) top = (int)Math.Round(m.Py) + (int)m.Radius + 8;
            if (left < 4) left = 4;
            if (left + w > c.W - 4) left = c.W - 4 - w;
            // 1.17: a slip of the page, ruled round, the name in ink
            c.Box(left - 5, top - 3, left + w + 5, top + h + 2, MapAtlas.Rule, 230);
            c.Box(left - 4, top - 2, left + w + 4, top + h + 1, MapAtlas.Vellum, 245);
            font.Draw(c, 0, left, top, text, MapAtlas.Ink, 255, 0, 0);
        }

        // ================================================================== the mouse

        /// <summary>
        /// The mark under a pixel. On one or more icons: the one whose middle is nearest, or of two about as near
        /// (MapHitSame pixels), the one drawn on top (1.17: a place's symbol is big enough now to lie over its
        /// neighbor's, so the one pointed at is the one whose middle the mouse is on). On none, but within three
        /// pixels of one: the nearest of those.
        /// </summary>
        internal MapMark MapMarkAt(int px, int py)
        {
            MapMark best = null;
            bool bestOn = false;
            double bestD = double.MaxValue;
            foreach (MapMark m in mapMarks)
            {
                double dx = m.Px - px, dy = m.Py - py, d = Math.Sqrt(dx * dx + dy * dy);
                if (d <= m.Radius)
                {
                    // a mark that a click does something with comes before one that only says what it is (you, the marker's ring)
                    bool better = !bestOn || (MapTells(best) && !MapTells(m))
                               || (MapTells(best) == MapTells(m) && (d < bestD - MapHitSame
                                   || (d <= bestD + MapHitSame && (m.Rank > best.Rank || (m.Rank == best.Rank && d < bestD)))));
                    if (better) { best = m; bestOn = true; bestD = d; }
                }
                else if (!bestOn && d <= m.Radius + 3 && d < bestD) { best = m; bestD = d; }
            }
            return best;
        }

        /// <summary>Two marks' middles this many pixels or less apart from the mouse are as near as each other.</summary>
        public const double MapHitSame = 2.0;

        /// <summary>The marks a click only gets an answer from: you, the marker's ring, the ring of its next stop.</summary>
        static bool MapTells(MapMark m) { return m.Icon == 'A' || m.Icon == 'M' || m.Icon == 'W'; }

        /// <summary>The mouse is over this pixel of the picture; (-1, -1): it has left.</summary>
        public void MapHover(int px, int py)
        {
            if (px < 0 || py < 0) { mapHoverX = mapHoverY = -1; return; }
            mapHoverX = px;
            mapHoverY = py;
        }

        // The mouse as the window tells it, in the picture's own pixels (they can lie outside it: the window
        // tells every move, and where a button was let go). What is a click and what a pull is decided here,
        // so the tests can try it.

        /// <summary>The button went down on the picture.</summary>
        public void MapMouseDown(int px, int py)
        {
            mapDown = true;
            mapPulled = false;
            mapDownX = mapLastX = px;
            mapDownY = mapLastY = py;
        }

        /// <summary>The mouse moved. With the button down that pulls the map, once it has moved more than a click's slack.</summary>
        public void MapMouseMove(int px, int py)
        {
            if (mapDown)
            {
                if (!mapPulled && Math.Abs(px - mapDownX) <= MapClickSlack && Math.Abs(py - mapDownY) <= MapClickSlack) return;
                mapPulled = true;
                MapHover(-1, -1);
                MapDrag(px - mapLastX, py - mapLastY);
                mapLastX = px;
                mapLastY = py;
                return;
            }
            if (mapPic != null && px >= 0 && py >= 0 && px < mapPic.W && py < mapPic.H) MapHover(px, py);
            else MapHover(-1, -1);
        }

        /// <summary>The button was let go: a click when the mouse hardly moved since it went down, else the end of a pull.</summary>
        public void MapMouseUp(int px, int py)
        {
            if (!mapDown) return;
            mapDown = false;
            bool near = Math.Abs(px - mapDownX) <= MapClickSlack && Math.Abs(py - mapDownY) <= MapClickSlack;
            if (!mapPulled && near) MapClick(mapDownX, mapDownY);
            else MapDrag(px - mapLastX, py - mapLastY);         // the rest of the pull (all of it, when no move was told on the way)
            mapPulled = false;
            MapMouseMove(px, py);
        }

        /// <summary>The window lost the mouse (it closed, or the button came up somewhere it wasn't told of).</summary>
        public void MapMouseLost()
        {
            mapDown = mapPulled = false;
            MapHover(-1, -1);
        }

        internal bool MapPulling { get { return mapDown && mapPulled; } }

        /// <summary>
        /// A click on the picture. On a mark: that place becomes the marked one (an NPC with quests for you: it is
        /// marked and its quests are offered in chat, each with a link that starts it; a place of the step you are
        /// on: the step's marker goes there). On open ground: that spot is marked.
        /// </summary>
        public void MapClick(int px, int py)
        {
            if (!mapLookSet || mapPic == null) return;
            // (the marks are where the last picture had them: after a pull or a zoom that is not where they are now)
            if (MapCompose(mapPic.W, mapPic.H, lastNow)) mapPending = true;
            mapNote = "";
            MapMark m = MapMarkAt(px, py);
            if (m != null && m.Icon == 'A') { MapNote("That is you" + (m.Info.Length > 0 ? ", at " + m.Info : "") + "."); return; }
            if (m != null && m.Icon == 'M') { MapNote("That is the marker: " + m.Name + "."); return; }
            if (m != null && m.Icon == 'W') { MapNote(m.Name + ": " + m.Info + "."); return; }
            if (m != null && m.Spot >= 0)
            {
                // one of the places the step you're on can be done at: the step's marker goes there, the quest stays on
                QuestWhere((m.Spot + 1).ToString(CultureInfo.InvariantCulture));
                return;
            }
            if (m != null && m.Place != null)
            {
                SetTarget(m.Place);
                // an NPC with a ? or a !: what it waits for, and the quests it hands out (each with a link that starts it; none starts by itself)
                if (m.Waits.Length > 0) Out(m.Name + " waits for you: " + m.Waits + ".");
                if (m.Begins != null && m.Begins.Count == 1) Out(m.Name + " has a quest for you: " + OfferWords(m.Begins[0].Quest, m.Begins[0].Step));
                else if (m.Begins != null && m.Begins.Count > 1) OfferQuests(m.Begins, m.Name + " has " + m.Begins.Count.ToString(CultureInfo.InvariantCulture) + " quests for you.");
                return;
            }
            if (m != null) { MapNote(m.Name + (m.Info.Length > 0 ? ": " + m.Info : "") + "."); return; }

            double east = mapLook.East(px + 0.5), north = mapLook.North(py + 0.5);
            if (mapBlock == 0)
            {
                if (east < 0 || north < 0 || east >= LandData.WorldMeters || north >= LandData.WorldMeters) { MapNote("That is off the edge of the world."); return; }
                LandData land = MapFiles.Land;
                bool hasZ = land != null && land.HeightsRead;
                double z = land != null ? land.GroundHeight(east, north) : 0;
                SetTarget(Custom("Map mark", AcPos.FromMap(Geo.ToMap(north), Geo.ToMap(east), z), hasZ));
                return;
            }
            DungeonMap d = mapDungeon;
            MapFloor floor = d != null ? MapFloorAt(d, east, north, mapLevelShown) : null;
            if (floor == null) { MapNote("No floor there to stand on."); return; }
            SetTarget(Custom("Map mark", new AcPos(((uint)mapBlock << 16) | (uint)floor.Room, east, north, floor.Z), true));
        }

        /// <summary>The floor under a spot of a dungeon map: on the level looked at when one is, else the highest there.</summary>
        internal static MapFloor MapFloorAt(DungeonMap d, double x, double y, int level)
        {
            MapFloor best = null;
            foreach (MapFloor f in d.Floors)
            {
                if (level >= 0 && f.Level != level) continue;
                if (!RoomShape.Inside(f.Points, x, y)) continue;
                if (best == null || f.Z > best.Z) best = f;
            }
            return best;
        }

        // ================================================================== the line under the map

        string MapStatus(MapLook look, DungeonMap dungeon, int level, bool have, AcPos me, int now)
        {
            if (mapNote.Length > 0 && unchecked(now - mapNoteUntil) < 0) return mapNote;
            mapNote = "";
            if (mapHover != null)
            {
                MapMark m = mapHover;
                return m.Name + (m.Info.Length > 0 ? " (" + m.Info + ")" : "")
                    + (m.Icon == 'A' || m.Icon == 'M' || m.Icon == 'W' ? "" : m.Spot >= 0 ? ". Click: the step's marker goes here." : m.Begins != null && m.Begins.Count > 0 ? ". Click: mark and see the quest." : m.Place != null ? ". Click to mark." : "");
            }
            if (mapBlock != 0)
            {
                string name = table.GroupName(table.GroupOfBlock(mapBlock));
                // (one nobody has a name for: a cellar under the land, or a dungeon)
                StringBuilder b = new StringBuilder(name.Length > 0 ? name : table.IsLand(mapBlock >> 8, mapBlock & 0xFF) ? "Below ground" : "Dungeon");
                if (dungeon == null) b.Append(MapFiles.IsOpen ? ": its rooms can't be read" + (MapFiles.RoomsWhy.Length > 0 ? " (" + MapFiles.RoomsWhy + ")." : ".")
                                                               : ": no rooms drawn, the game's files weren't found (/wp map dats).");
                else if (dungeon.Empty) b.Append(": no rooms on record.");
                else
                {
                    if (dungeon.Levels.Length > 1) b.Append(level < 0 ? ", all " + dungeon.Levels.Length + " levels" : ", level " + (level + 1) + " of " + dungeon.Levels.Length);
                    if (dungeon.Squares > 0 && dungeon.Shaped == 0) b.Append(". Rooms as plain squares" + (MapFiles.HasPortal ? " (/wp map check)" : " (no " + MapSource.PortalName + ")"));
                    b.Append('.');
                }
                return b.ToString();
            }
            if (MapFiles.Loading) return "Reading the land from the game's files: " + MapFiles.Percent + "%";
            string lead = "";
            if (!MapFiles.IsOpen) lead = "The game's files weren't found, so the land isn't drawn: /wp map dats <folder>. ";
            else if (MapFiles.Land == null && MapFiles.Why.Length > 0) lead = "The land can't be drawn: " + MapFiles.Why + ". ";
            if (mapHoverX >= 0)
            {
                double east = look.East(mapHoverX + 0.5), north = look.North(mapHoverY + 0.5);
                AcPos at = AcPos.FromMap(Geo.ToMap(north), Geo.ToMap(east), 0);
                return lead + at.MapText + (have && table.ZoneOf(me) == 0 ? ", " + Geo.FormatDistance(Geo.Distance2D(me, at), Settings.Yards) + " from you" : "") + ". Click to mark.";
            }
            return lead + "Drag to move, wheel to zoom, click to mark.";
        }
    }
}
