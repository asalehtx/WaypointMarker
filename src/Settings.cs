// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// Settings.cs - per-character settings in a plain text file (Key=Value). No Decal types.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace WaypointMarker
{
    public sealed class Settings
    {
        // what the marker is made of
        public bool ShowIcon;               // the quest icon
        public bool ShowDiamond;            // the small diamond under it, at the exact spot
        public bool ShowArrow;              // the arrow over your head that points at the target
        public bool ShowLabel;              // name and distance
        public bool Shadow;                 // a dark copy behind the label's words, so they read on any background
        public bool Camera;                 // go by the game's real camera (sizes, level words) when it can be read
        public bool Pin;                    // keep the marker on screen: pinned to the screen's edge when the spot is off it
        public string Icon;                 // bang | question | contract

        public bool Yards;                  // distances in yards
        public int SizePercent;             // 50..300
        public int MaxRange;                // m; farther targets are drawn on the line of sight at this range
        public bool ClickCoords;            // clicking coordinates in chat (UtilityBelt / GoArrow links) marks them
        public string LastTarget;           // restored at login
        public string Quest;                // the quest being followed: name | step | 1 when the marker follows it

        public bool Routes;                 // show the fast way to a far target: portals and recalls, step by step
        public bool Snap;                   // a step that has you kill something: the marker goes on the nearest one in sight
        public bool Npcs;                   // 1.12: an icon over each NPC around you that has a quest for you or waits for you
        // A quest that one of them hands you: shown in chat with a link that starts it, or (on) started for you.
        // Off unless you turn it on, since 1.15. (1.14 came with it on and wrote "AutoStart=true" into every
        // settings file without being asked. That key is no longer read, so the "on" nobody chose doesn't
        // stick; the setting has its own key now.)
        public bool AutoStart;
        // 1.16, the map: what is drawn on it, and whether its window was open when you logged off
        public bool MapQuests;              // NPCs with a quest for you, and the places of the quest you follow
        // 1.19: what 1.16 to 1.18 had as one setting, "places" (MapPlaces), each kind on its own; and favorites,
        // landmarks and the regions' names, which no setting could leave off before
        public bool MapNpcs, MapVendors, MapTowns, MapPortals, MapDungeons, MapLifestones, MapLandmarks, MapRegions, MapFavorites;
        public bool MapOpen;
        /// <summary>How far from you the map looks for NPCs with a quest and for NPCs and vendors, in meters. 0: as far as the world goes.</summary>
        public int MapNear;
        public int Reach;                   // m; every other one of them this close to you gets a diamond of its own (0 = none does)
        // The quest tracker's Refresh sends /myquests to the server for you, once per click. On unless you turn it
        // off: it is the one thing this plugin can send, and with it off the plugin sends nothing at all.
        // (1.6 came with it off and wrote "TrackerSend=false" into every settings file without being asked. That
        // key is no longer read, so the "off" nobody chose doesn't stick; the setting has its own key now.)
        public bool TrackSend;
        /// <summary>
        /// 1.13, the picks of experience: percent added to every figure (0 = none). For what your server or your
        /// character adds to all quest experience; the plugin can't see either.
        /// </summary>
        public int XpBonus;
        /// <summary>
        /// The picks taken off the list (/wp xp hide): their names, lower case and without punctuation, in
        /// order. For the ones your server has switched off or changed; the table is the stock game's.
        /// </summary>
        public readonly List<string> XpHidden = new List<string>();
        /// <summary>
        /// Where this character's own recalls land, as seen in the game. Keys: "ls" = /ls, the lifestone you are
        /// attuned to; "1635" = the Lifestone Recall spell (the lifestone you tied); "48" and "2647" = Primary and
        /// Secondary Portal Recall; "2645" = Portal Recall (the last portal you went through that allows it).
        /// </summary>
        public readonly Dictionary<string, AcPos> Recalls = new Dictionary<string, AcPos>();

        public Settings() { Reset(); }

        /// <summary>Back to the defaults.</summary>
        public void Reset()
        {
            ShowIcon = true;
            ShowDiamond = true;
            ShowArrow = true;
            ShowLabel = true;
            Shadow = true;
            Camera = true;
            Pin = true;
            Icon = "bang";
            Yards = false;
            SizePercent = 100;
            MaxRange = 60;
            ClickCoords = true;
            LastTarget = "";
            Quest = "";
            Routes = true;
            Snap = true;
            Npcs = true;
            AutoStart = false;
            MapQuests = true;
            MapNpcs = MapVendors = MapTowns = MapPortals = MapDungeons = MapLifestones = MapLandmarks = MapRegions = MapFavorites = true;
            MapOpen = false;
            MapNear = MapNearStart;
            Reach = DefaultReach;
            TrackSend = true;
            XpBonus = 0;
            XpHidden.Clear();
            Recalls.Clear();
        }

        public const int MinSize = 50, MaxSize = 300, MinRange = 20, MaxRangeLimit = 200;
        /// <summary>
        /// How far an attack reaches at the most. On a stock server a spell goes 75 m at the outside and an arrow
        /// 85 yards (78 m); a monster that far off is one you could be shooting at.
        /// </summary>
        public const int DefaultReach = 75, MaxReach = 300;
        public const int MaxXpBonus = 500;
        /// <summary>
        /// How far from you the map looks for NPCs with a quest and for NPCs and vendors. Ten kilometers takes in
        /// the land around you several zoom steps out; the world itself is about forty kilometers across, and a
        /// map of all of it puts a few hundred marks on the picture and works them all out anew every half minute.
        /// </summary>
        public const int MapNearStart = 10000, MapNearMost = 100000;

        public static readonly string[] Icons = { "bang", "question", "contract" };

        public static bool IsIcon(string s)
        {
            foreach (string i in Icons) if (i == s) return true;
            return false;
        }

        public void Clamp()
        {
            if (SizePercent < MinSize) SizePercent = MinSize;
            if (SizePercent > MaxSize) SizePercent = MaxSize;
            if (MaxRange < MinRange) MaxRange = MinRange;
            if (MaxRange > MaxRangeLimit) MaxRange = MaxRangeLimit;
            if (Reach < 0) Reach = 0;
            if (Reach > MaxReach) Reach = MaxReach;
            if (MapNear < 0) MapNear = 0;
            if (MapNear > MapNearMost) MapNear = MapNearMost;
            if (XpBonus < 0) XpBonus = 0;
            if (XpBonus > MaxXpBonus) XpBonus = MaxXpBonus;
            if (Icon == "contract16") Icon = "contract";        // 1.0 had the game icon under two ids; they draw the same
            if (!IsIcon(Icon)) Icon = "bang";
            if (LastTarget == null) LastTarget = "";
            if (Quest == null) Quest = "";
        }

        public string[] ToLines()
        {
            List<string> l = new List<string>();
            l.Add("# WaypointMarker settings");
            l.Add("ShowIcon=" + B(ShowIcon));
            l.Add("ShowDiamond=" + B(ShowDiamond));
            l.Add("ShowArrow=" + B(ShowArrow));
            l.Add("ShowLabel=" + B(ShowLabel));
            l.Add("Shadow=" + B(Shadow));
            l.Add("Camera=" + B(Camera));
            l.Add("Pin=" + B(Pin));
            l.Add("Icon=" + Icon);
            l.Add("Yards=" + B(Yards));
            l.Add("SizePercent=" + SizePercent.ToString(CultureInfo.InvariantCulture));
            l.Add("MaxRange=" + MaxRange.ToString(CultureInfo.InvariantCulture));
            l.Add("ClickCoords=" + B(ClickCoords));
            l.Add("LastTarget=" + LastTarget.Replace('\n', ' ').Replace('\r', ' '));
            l.Add("Routes=" + B(Routes));
            l.Add("Snap=" + B(Snap));
            l.Add("Npcs=" + B(Npcs));
            l.Add("AutoStartQuests=" + B(AutoStart));
            l.Add("MapQuests=" + B(MapQuests));
            l.Add("MapNpcs=" + B(MapNpcs));
            l.Add("MapVendors=" + B(MapVendors));
            l.Add("MapTowns=" + B(MapTowns));
            l.Add("MapPortals=" + B(MapPortals));
            l.Add("MapDungeons=" + B(MapDungeons));
            l.Add("MapLifestones=" + B(MapLifestones));
            l.Add("MapLandmarks=" + B(MapLandmarks));
            l.Add("MapRegions=" + B(MapRegions));
            l.Add("MapFavorites=" + B(MapFavorites));
            l.Add("MapOpen=" + B(MapOpen));
            l.Add("MapNear=" + MapNear.ToString(CultureInfo.InvariantCulture));
            l.Add("Reach=" + Reach.ToString(CultureInfo.InvariantCulture));
            l.Add("Quest=" + Quest.Replace('\n', ' ').Replace('\r', ' '));
            l.Add("TrackerRefreshSends=" + B(TrackSend));
            l.Add("XpBonus=" + XpBonus.ToString(CultureInfo.InvariantCulture));
            foreach (string name in XpHidden) l.Add("XpHide=" + name);
            List<string> keys = new List<string>(Recalls.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (string k in keys)
            {
                AcPos p = Recalls[k];
                l.Add("Recall." + k + "=" + p.Cell.ToString("X8") + " " + p.X.ToString("0.##", CultureInfo.InvariantCulture) + " "
                    + p.Y.ToString("0.##", CultureInfo.InvariantCulture) + " " + p.Z.ToString("0.##", CultureInfo.InvariantCulture));
            }
            return l.ToArray();
        }

        public void FromLines(IEnumerable<string> lines)
        {
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                switch (k)
                {
                    case "ShowIcon": ShowIcon = P(v, ShowIcon); break;
                    case "ShowDiamond": ShowDiamond = P(v, ShowDiamond); break;
                    case "ShowArrow": ShowArrow = P(v, ShowArrow); break;
                    case "ShowLabel": ShowLabel = P(v, ShowLabel); break;
                    case "Shadow": Shadow = P(v, Shadow); break;
                    case "Camera": Camera = P(v, Camera); break;
                    case "Pin": Pin = P(v, Pin); break;
                    case "Icon": Icon = v.ToLowerInvariant(); break;
                    case "Yards": Yards = P(v, Yards); break;
                    case "SizePercent": SizePercent = I(v, SizePercent); break;
                    case "MaxRange": MaxRange = I(v, MaxRange); break;
                    case "ClickCoords": ClickCoords = P(v, ClickCoords); break;
                    case "LastTarget": LastTarget = v; break;
                    case "Routes": Routes = P(v, Routes); break;
                    case "Snap": Snap = P(v, Snap); break;
                    case "Npcs": Npcs = P(v, Npcs); break;
                    case "AutoStartQuests": AutoStart = P(v, AutoStart); break;
                    case "MapQuests": MapQuests = P(v, MapQuests); break;
                    case "MapPlaces":
                        // (a file from 1.16 to 1.18: the one box for places, now the box of each kind of place)
                        MapNpcs = MapVendors = MapTowns = MapPortals = MapDungeons = MapLifestones = MapLandmarks = P(v, MapNpcs);
                        break;
                    case "MapNpcs": MapNpcs = P(v, MapNpcs); break;
                    case "MapVendors": MapVendors = P(v, MapVendors); break;
                    case "MapTowns": MapTowns = P(v, MapTowns); break;
                    case "MapPortals": MapPortals = P(v, MapPortals); break;
                    case "MapDungeons": MapDungeons = P(v, MapDungeons); break;
                    case "MapLifestones": MapLifestones = P(v, MapLifestones); break;
                    case "MapLandmarks": MapLandmarks = P(v, MapLandmarks); break;
                    case "MapRegions": MapRegions = P(v, MapRegions); break;
                    case "MapFavorites": MapFavorites = P(v, MapFavorites); break;
                    case "MapOpen": MapOpen = P(v, MapOpen); break;
                    case "MapNear": MapNear = I(v, MapNear); break;
                    case "Reach": Reach = I(v, Reach); break;
                    case "Quest": Quest = v; break;
                    case "TrackerRefreshSends": TrackSend = P(v, TrackSend); break;
                    case "XpBonus": XpBonus = I(v, XpBonus); break;
                    case "XpHide": HideXp(v); break;
                    default:
                        if (k.StartsWith("Recall.", StringComparison.Ordinal) && k.Length > 7)
                        {
                            AcPos pos;
                            if (ReadPos(v, out pos)) Recalls[k.Substring(7)] = pos;
                        }
                        break;
                }
            }
            Clamp();
        }

        /// <summary>Replaces everything with what the file says. No file, or a key the file lacks: the default.</summary>
        public void Load(string file)
        {
            Reset();
            if (file != null && File.Exists(file)) FromLines(File.ReadAllLines(file, Encoding.UTF8));
        }

        public void Save(string file)
        {
            if (file == null) return;
            string dir = Path.GetDirectoryName(file);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllLines(file, ToLines(), Encoding.UTF8);
        }

        /// <summary>Takes a pick off the list, by its name as the table keys it. False when it was off already (or is no name).</summary>
        public bool HideXp(string key)
        {
            key = (key ?? "").Trim().ToLowerInvariant();
            if (key.Length == 0 || XpHidden.Contains(key)) return false;
            XpHidden.Add(key);
            XpHidden.Sort(StringComparer.Ordinal);
            return true;
        }

        static string B(bool b) { return b ? "true" : "false"; }

        /// <summary>"A9B40019 84 7.1 94": landcell and the spot in it.</summary>
        static bool ReadPos(string v, out AcPos pos)
        {
            pos = default(AcPos);
            string[] f = v.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (f.Length != 4) return false;
            uint cell;
            double x, y, z;
            if (!uint.TryParse(f[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out cell) || cell == 0) return false;
            if (!double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                || !double.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out y)
                || !double.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out z)) return false;
            if (double.IsNaN(x) || double.IsNaN(y) || double.IsNaN(z) || double.IsInfinity(x) || double.IsInfinity(y) || double.IsInfinity(z)) return false;
            pos = new AcPos(cell, x, y, z);
            return true;
        }

        static bool P(string v, bool fallback)
        {
            string s = v.ToLowerInvariant();
            if (s == "true" || s == "1" || s == "on" || s == "yes") return true;
            if (s == "false" || s == "0" || s == "off" || s == "no") return false;
            return fallback;
        }

        static int I(string v, int fallback)
        {
            int n;
            return int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : fallback;
        }
    }
}
