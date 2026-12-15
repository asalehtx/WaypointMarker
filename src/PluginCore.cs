// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// PluginCore.cs - the Decal plugin: wires game events to the Engine and gives it the game's data.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Decal.Adapter;
using Decal.Adapter.Wrappers;
using IOPath = System.IO.Path;    // PluginBase has a Path property of its own (the plugin's folder), so plain "Path" means that

namespace WaypointMarker
{
    [Guid("D48F192D-8EF3-412C-AD6B-0665FBDBA312")]
    [FriendlyName("WaypointMarker")]
    public class PluginCore : PluginBase, IGame
    {
        internal delegate int ClockSource();
        /// <summary>Millisecond clock. The offline tests swap in their own.</summary>
        internal static ClockSource Clock = delegate { return Environment.TickCount; };

        Engine engine;
        DecalDrawer drawer;
        readonly GameCamera camera = new GameCamera();
        int viewWidth, viewHeight, nextViewRead;   // the 3D view's size in pixels, asked of Decal once a second
        bool viewKnown;
        MainView view;
        MapView mapView;
        string dataDir, settingsFile;
        bool loggedIn;
        int nextSave, nextPoll;

        protected override void Startup()
        {
            try
            {
                dataDir = IOPath.Combine(IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Asheron's Call"), "WaypointMarker");
                string iconDir = IOPath.Combine(dataDir, "icons");
                // a folder or icon file that can't be written must not stop the plugin: the game's own icon is the fallback
                try { ExtractIcons(iconDir); }
                catch (Exception ex) { Log(ex); }

                drawer = new DecalDrawer(Core, iconDir);
                engine = new Engine(this, drawer);
                LoadTable();

                Core.CommandLineText += OnCommand;
                Core.RenderFrame += OnFrame;
                Core.ChatNameClicked += OnChatClick;
                Core.ChatBoxMessage += OnChatText;
                Core.CharacterFilter.LoginComplete += OnLogin;
                Core.CharacterFilter.Logoff += OnLogoff;
                Core.CharacterFilter.ChangePortalMode += OnPortal;
                Core.CharacterFilter.SpellCast += OnSpellCast;
                Core.CharacterFilter.Death += OnDeath;
                GraphicsReset += OnGraphicsReset;

                view = MainView.TryCreate(Host, engine, new MainView.ErrorSink(Log));
                StartMap();

                // loaded while already in the game (plugin added or reloaded mid-session)
                if (Core.CharacterFilter.LoginStatus == 3) OnLogin(null, EventArgs.Empty);
            }
            catch (Exception ex) { Log(ex); }
        }

        protected override void Shutdown()
        {
            try
            {
                Core.CommandLineText -= OnCommand;
                Core.RenderFrame -= OnFrame;
                Core.ChatNameClicked -= OnChatClick;
                Core.ChatBoxMessage -= OnChatText;
                Core.CharacterFilter.LoginComplete -= OnLogin;
                Core.CharacterFilter.Logoff -= OnLogoff;
                Core.CharacterFilter.ChangePortalMode -= OnPortal;
                Core.CharacterFilter.SpellCast -= OnSpellCast;
                Core.CharacterFilter.Death -= OnDeath;
                GraphicsReset -= OnGraphicsReset;
                SaveSettings();
                if (engine != null) engine.FlushTracker();     // the game was closed without a logoff: kill counts that moved
                if (view != null) { view.Dispose(); view = null; }
                if (mapView != null) { mapView.Dispose(); mapView = null; }
                if (engine != null) engine.MapFiles.Dispose();  // the game's two data files, held open for reading
                if (drawer != null) { drawer.ClearTest(); drawer.Clear(); }
            }
            catch (Exception ex) { Log(ex); }
        }

        // ---------------------------------------------------------------- files

        void ExtractIcons(string iconDir)
        {
            Directory.CreateDirectory(iconDir);
            foreach (string name in new string[] { "bang.png", "question.png", "diamond.png", "bang_green.png", "bang_gray.png", "question_green.png", "question_gray.png", "diamond_green.png", "diamond_gray.png" })
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("WaypointMarker." + name))
                {
                    if (s == null) continue;
                    byte[] data = new byte[s.Length];
                    int got = 0;
                    while (got < data.Length)
                    {
                        int n = s.Read(data, got, data.Length - got);
                        if (n <= 0) break;
                        got += n;
                    }
                    string path = IOPath.Combine(iconDir, name);
                    // write it only when it's missing or not this version's picture
                    if (!File.Exists(path) || !Same(File.ReadAllBytes(path), data)) File.WriteAllBytes(path, data);
                }
            }
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        void LoadTable()
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("WaypointMarker.places.tsv.gz"))
                {
                    if (s == null) throw new FileNotFoundException("places table is not in the DLL");
                    engine.SetTable(PlaceTable.LoadGzip(s));
                }
            }
            catch (Exception ex) { Log(ex); }
            // the quests are a bigger table: read the first time someone asks for a quest
            engine.SetQuestLoader(LoadQuests);
            // which quest flags belong to which quests stands at its head, and is read alone when the tracker
            // first builds its lists
            engine.SetQuestTieLoader(LoadQuestTies);
            // and after those rows the picks of experience (1.13), read alone as well
            engine.SetXpLoader(LoadXpPicks);
        }

        static XpTable LoadXpPicks()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("WaypointMarker.quests.tsv.gz"))
            {
                if (s == null) throw new FileNotFoundException("the quest table is not in the DLL");
                return XpTable.LoadGzipHead(s);
            }
        }

        static QuestTies LoadQuestTies()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("WaypointMarker.quests.tsv.gz"))
            {
                if (s == null) throw new FileNotFoundException("the quest table is not in the DLL");
                return QuestTies.LoadGzipHead(s);
            }
        }

        static QuestTable LoadQuests()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("WaypointMarker.quests.tsv.gz"))
            {
                if (s == null) throw new FileNotFoundException("the quest table is not in the DLL");
                return QuestTable.LoadGzip(s);
            }
        }

        // ---------------------------------------------------------------- the map (1.16)

        /// <summary>
        /// The map's window, its letters, and how to find the game's own data files. Those are only looked for
        /// (GameFolders, below) and opened when the map is first shown or asked about, and only ever read.
        /// </summary>
        void StartMap()
        {
            try
            {
                engine.SetMapFont(new Engine.MapFontLoader(LoadMapFont));
                engine.SetMapArt(new Engine.MapArtLoader(LoadMapArt));
                engine.MapFolderFile = IOPath.Combine(dataDir, "map_folder.txt");
                engine.MapFindFolders = new Engine.MapFolderFinder(GameFolders);
                string why;
                mapView = MapView.TryCreate(Host, engine, new MapView.ErrorSink(Log), out why);
                engine.MapAvailable = mapView != null;
                engine.MapUnavailableWhy = why;
            }
            catch (Exception ex)
            {
                Log(ex);
                engine.MapAvailable = false;
                engine.MapUnavailableWhy = ex.Message;
            }
        }

        /// <summary>How often the folders were looked for (the offline simulation holds this to: not before the map is opened, and once).</summary>
        internal static int FolderLookups;

        static MapArt LoadMapArt()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("WaypointMarker.mapart.bin.gz"))
            {
                if (s == null) throw new FileNotFoundException("the map's pictures are not in the DLL");
                return MapArt.LoadGzip(s);
            }
        }

        static MapFont LoadMapFont()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("WaypointMarker.mapfont.bin.gz"))
            {
                if (s == null) throw new FileNotFoundException("the map's letters are not in the DLL");
                return MapFont.LoadGzip(s);
            }
        }

        /// <summary>
        /// Folders the game's data files may be in, the likeliest first: where the game itself runs from, the
        /// folder Decal was told the game is in, the one the game's installer wrote down, and where it installs
        /// by default. Each is its own try: a registry that won't be read is one guess less. (A folder picked
        /// with /wp map dats comes before all of these: the engine keeps that one.)
        /// </summary>
        static string[] GameFolders()
        {
            FolderLookups++;
            List<string> all = new List<string>();
            try
            {
                using (Process me = Process.GetCurrentProcess()) all.Add(IOPath.GetDirectoryName(me.MainModule.FileName));
            }
            catch { }
            AddFromRegistry(all, "SOFTWARE\\Decal\\Agent", "PortalPath");
            AddFromRegistry(all, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\{F0EE55BA-193D-4670-90C0-76E0E25F3A08}", "InstallLocation");
            // (on the drive Windows is on only: asking after a folder on a drive that isn't there can take long)
            string drive = Environment.GetEnvironmentVariable("SystemDrive");
            if (string.IsNullOrEmpty(drive) || drive.Length != 2 || drive[1] != ':') drive = "C:";
            all.Add(drive + "\\Turbine\\Asheron's Call");
            all.Add(drive + "\\Program Files (x86)\\Turbine\\Asheron's Call");
            all.Add(drive + "\\Program Files\\Turbine\\Asheron's Call");
            return all.ToArray();
        }

        static void AddFromRegistry(List<string> all, string key, string value)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key, false))
                {
                    if (k == null) return;
                    string s = k.GetValue(value) as string;
                    if (!string.IsNullOrEmpty(s)) all.Add(s);
                }
            }
            catch { }
        }

        static string Safe(string s)
        {
            if (string.IsNullOrEmpty(s)) return "Unknown";
            StringBuilder b = new StringBuilder();
            foreach (char c in s) b.Append(Array.IndexOf(IOPath.GetInvalidFileNameChars(), c) >= 0 ? '_' : c);
            return b.ToString();
        }

        void SaveSettings()
        {
            if (engine == null || settingsFile == null) return;
            try
            {
                engine.Settings.Save(settingsFile);
                engine.SettingsDirty = false;
            }
            catch (Exception ex) { Log(ex); }
        }

        int logged;

        void Log(Exception ex)
        {
            // an error that repeats every frame must not fill the disk: 40 a session is plenty to see what's wrong
            if (logged >= 40) return;
            logged++;
            try
            {
                string file = IOPath.Combine(dataDir ?? IOPath.GetTempPath(), "errors.txt");
                Directory.CreateDirectory(IOPath.GetDirectoryName(file));
                if (File.Exists(file) && new FileInfo(file).Length > 512 * 1024) File.Delete(file);
                File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  WaypointMarker " + Engine.Version + "  " + ex + Environment.NewLine
                    + (logged == 40 ? "(more errors this session are not written down)" + Environment.NewLine : "") + Environment.NewLine);
            }
            catch { }
        }

        // ---------------------------------------------------------------- game events

        void OnLogin(object sender, EventArgs e)
        {
            try
            {
                loggedIn = true;
                string server = Safe(Core.CharacterFilter.Server), who = Safe(Core.CharacterFilter.Name);
                settingsFile = IOPath.Combine(dataDir, server + "_" + who + ".ini");
                // each file on its own: one that can't be read leaves its defaults and the rest still loads
                try { engine.Settings.Load(settingsFile); }
                catch (Exception ex) { Log(ex); }
                try { engine.Saved.Load(IOPath.Combine(dataDir, server + "_places.txt")); }
                catch (Exception ex) { Log(ex); }
                // what this server's portals turned out to be: shared by every character on it, like the saved places
                try { engine.Notes.Load(IOPath.Combine(dataDir, server + "_travel.txt")); }
                catch (Exception ex) { Log(ex); }
                engine.NotesChanged();
                // the quest tracker: this character's quest flags as /myquests last listed them
                try { engine.Tracker.Load(IOPath.Combine(dataDir, server + "_" + who + "_quests.txt")); }
                catch (Exception ex) { Log(ex); }
                engine.TrackerChanged();
                engine.RegroupSaved();
                engine.RestoreTarget();
                engine.SettingsDirty = false;
                if (view != null) view.Refresh(true);
            }
            catch (Exception ex) { Log(ex); }
        }

        void OnLogoff(object sender, LogoffEventArgs e)
        {
            try
            {
                SaveSettings();
                engine.Logoff();
                drawer.ClearTest();
                loggedIn = false;
            }
            catch (Exception ex) { Log(ex); }
        }

        void OnPortal(object sender, ChangePortalModeEventArgs e)
        {
            try
            {
                if (e.Type == PortalEventType.EnterPortal) engine.PortalEnter();
                else engine.PortalExit();
            }
            catch (Exception ex) { Log(ex); }
        }

        // The three below only feed the fast routes: they tell the engine that a recall has started, a tie took
        // or you died, so it can make sense of where you come out of portal space.

        void OnChatText(object sender, ChatTextInterceptEventArgs e)
        {
            if (!loggedIn) return;
            try
            {
                // A line is the game's to show. The one exception: the answer to a /myquests that the quest
                // tracker sent itself, because you switched that on and clicked Refresh. The tracker shows it.
                if (engine.ChatLine(e.Text)) e.Eat = true;
            }
            catch (Exception ex) { Log(ex); }
        }

        void OnSpellCast(object sender, SpellCastEventArgs e)
        {
            if (!loggedIn) return;
            try { engine.SpellCast(e.SpellId, e.TargetId); }
            catch (Exception ex) { Log(ex); }
        }

        void OnDeath(object sender, DeathEventArgs e)
        {
            try { engine.Died(); }
            catch (Exception ex) { Log(ex); }
        }

        void OnGraphicsReset(object sender, EventArgs e)
        {
            // the Direct3D device was rebuilt (window resize, alt-tab): every 3D object is gone
            try
            {
                drawer.ClearTest();
                drawer.Clear();
            }
            catch (Exception ex) { Log(ex); }
        }

        void OnCommand(object sender, ChatParserInterceptEventArgs e)
        {
            try
            {
                string t = e.Text.Trim();
                // you asked the server for your quest list: the tracker will say when it has read the answer
                if (loggedIn && (string.Equals(t, "/myquests", StringComparison.OrdinalIgnoreCase)
                                 || string.Equals(t, "@myquests", StringComparison.OrdinalIgnoreCase)))
                {
                    engine.TypedMyQuests();
                    return;                                    // not eaten: the game sends it
                }
                if (!t.StartsWith("/wp", StringComparison.OrdinalIgnoreCase)) return;
                if (t.Length > 3 && t[3] != ' ') return;      // "/wpx" is somebody else's command
                e.Eat = true;
                engine.Command(t.Substring(3));
            }
            catch (Exception ex)
            {
                Log(ex);
                Say("[WP] Error: " + ex.Message);
            }
        }

        void OnChatClick(object sender, ChatClickInterceptEventArgs e)
        {
            try
            {
                if (e.Id == Engine.LinkId)
                {
                    e.Eat = true;
                    engine.Click(e.Text);
                }
                else if (e.Id == Engine.CoordLinkId)
                    engine.CoordClick(e.Text);                 // not eaten: UtilityBelt / GoArrow still get it
            }
            catch (Exception ex) { Log(ex); }
        }

        void OnFrame(object sender, EventArgs e)
        {
            if (!loggedIn) return;
            try
            {
                int now = Clock();
                engine.Tick(now);
                if (engine.SettingsDirty && unchecked(now - nextSave) >= 0)
                {
                    nextSave = unchecked(now + 2000);
                    SaveSettings();
                }
                if (view != null && unchecked(now - nextPoll) >= 0)
                {
                    nextPoll = unchecked(now + 250);
                    view.Poll();                               // has another tab of the window been opened?
                }
                if (mapView != null) mapView.Frame(now);       // the map's picture, a few times a second while its window is open
            }
            catch (Exception ex) { Log(ex); }
        }

        // ---------------------------------------------------------------- IGame

        public bool TryGetPlayer(out AcPos pos, out double headingDegrees)
        {
            pos = default(AcPos);
            headingDegrees = 0;
            try
            {
                HooksWrapper a = Core.Actions;
                uint cell = unchecked((uint)a.Landcell);
                if (cell == 0) return false;
                pos = new AcPos(cell, a.LocationX, a.LocationY, a.LocationZ);
                headingDegrees = a.Heading;
                return true;
            }
            catch { return false; }
        }

        public bool TryGetCamera(out CameraPose cam, out string why)
        {
            cam = default(CameraPose);
            try
            {
                bool ok = camera.TryRead(Core.CharacterFilter.Id, out cam);
                why = camera.Why;
                if (ok)
                {
                    ReadViewSize();
                    GameCamera.SetScreen(ref cam, viewWidth, viewHeight);
                }
                return ok;
            }
            catch (Exception ex)
            {
                why = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// How big the 3D view is, which with the game's field of view says how far the screen reaches. Decal knows;
        /// a window is resized rarely, so it is asked once a second. Not knowing it only means the marker isn't
        /// kept on screen.
        /// </summary>
        void ReadViewSize()
        {
            int now = Clock();
            if (viewKnown && unchecked(now - nextViewRead) < 0) return;
            viewKnown = true;
            nextViewRead = unchecked(now + 1000);
            viewWidth = 0; viewHeight = 0;
            try
            {
                // Decal builds these rectangles as (left, top, right, bottom): what it calls Width and Height are
                // the right and bottom edges (checked in Decal.Adapter 2.9.7.5 and 2.9.8.3). The size is the difference.
                Rectangle r = Core.Actions.Region3D;
                int w = r.Width - r.X, h = r.Height - r.Y;
                if (w < 320 || h < 200)
                {
                    r = Core.Actions.RegionWindow;
                    w = r.Width - r.X; h = r.Height - r.Y;
                }
                viewWidth = w; viewHeight = h;
            }
            catch { }
        }

        public bool TryGetSelection(out AcPos pos, out string name)
        {
            pos = default(AcPos);
            name = "";
            try
            {
                int id = Core.Actions.CurrentSelection;
                if (id == 0) return false;
                WorldObject wo = Core.WorldFilter[id];
                if (wo == null) return false;
                Vector3Object p = wo.RawCoordinates();
                uint cell = unchecked((uint)wo.Values(LongValueKey.Landblock));
                if (cell == 0) cell = unchecked((uint)Core.Actions.Landcell);
                if (cell == 0) return false;
                pos = new AcPos(cell, p.X, p.Y, p.Z);
                name = wo.Name;
                return true;
            }
            catch { return false; }
        }

        public void Say(string text)
        {
            try { Core.Actions.AddChatText(text, 5); } catch { }
        }

        /// <summary>
        /// The one thing this plugin can send to the server: the quest tracker's /myquests, when you have
        /// switched that on and click Refresh. The engine never passes anything else here.
        /// </summary>
        public void TypeCommand(string text)
        {
            if (text != Engine.MyQuests) return;
            Core.Actions.InvokeChatParser(text);
        }

        // ---- for the fast routes

        public string CharacterName
        {
            get { try { return Core.CharacterFilter.Name ?? ""; } catch { return ""; } }
        }

        public int Level
        {
            get { try { return Core.CharacterFilter.Level; } catch { return 0; } }
        }

        public double RunSkill
        {
            get { try { return Core.CharacterFilter.EffectiveSkill[CharFilterSkillType.Run]; } catch { return 0; } }
        }

        public bool KnowsSpell(int spellId)
        {
            try { return Core.CharacterFilter.IsSpellKnown(spellId); } catch { return false; }
        }

        /// <summary>A game object's position, the way TryGetSelection reads it.</summary>
        bool Where(WorldObject wo, out AcPos pos)
        {
            pos = default(AcPos);
            if (wo == null) return false;
            Vector3Object p = wo.RawCoordinates();
            uint cell = unchecked((uint)wo.Values(LongValueKey.Landblock));
            if (p == null || cell == 0) return false;
            pos = new AcPos(cell, p.X, p.Y, p.Z);
            return true;
        }

        public bool TryGetObject(int id, out AcPos pos, out string name)
        {
            pos = default(AcPos);
            name = "";
            try
            {
                WorldObject wo = Core.WorldFilter[id];
                if (!Where(wo, out pos)) return false;
                name = wo.Name ?? "";
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// How many of an item you carry, in all your packs, stacks counted. An item is told by its class id (what
        /// Decal calls its Type); one with the same name counts too, in case a server hands out its own copy of it.
        /// </summary>
        public int CountItem(int classId, string name)
        {
            int n = 0;
            try
            {
                WorldObjectCollection all = Core.WorldFilter.GetInventory();
                try
                {
                    foreach (WorldObject wo in all)
                    {
                        bool same = classId != 0 && wo.Type == classId;
                        if (!same && !string.IsNullOrEmpty(name)) same = string.Equals(wo.Name, name, StringComparison.OrdinalIgnoreCase);
                        if (!same) continue;
                        int stack = wo.Values(LongValueKey.StackCount, 1);
                        n += stack > 0 ? stack : 1;
                    }
                }
                finally
                {
                    IDisposable d = all as IDisposable;
                    if (d != null) d.Dispose();
                }
            }
            catch { return 0; }
            return n;
        }

        /// <summary>
        /// The monsters Decal lists around you that go by one of these names, with where each stands. For a step
        /// that has you kill something: the marker can stand on one that is in sight. Reads Decal's list of what
        /// the game client already shows; nothing is selected, asked of the server or sent.
        /// </summary>
        public bool TryGetCreatures(string[] names, List<Creature> into)
        {
            try
            {
                WorldObjectCollection all = Core.WorldFilter.GetByObjectClass(ObjectClass.Monster);
                try
                {
                    foreach (WorldObject wo in all)
                    {
                        string name = wo.Name ?? "";
                        if (!Engine.Wanted(name, names)) continue;
                        AcPos p;
                        if (!Where(wo, out p)) continue;
                        Creature c = new Creature();
                        c.Id = wo.Id;
                        c.Name = name;
                        c.Pos = p;
                        into.Add(c);
                    }
                }
                finally
                {
                    IDisposable d = all as IDisposable;
                    if (d != null) d.Dispose();
                }
            }
            catch { return false; }
            return true;
        }

        /// <summary>
        /// The NPCs and vendors Decal lists around you, with where each stands (1.12): for the icon over one that
        /// has a quest for you or waits for something you have. Reads Decal's list of what the game client
        /// already shows; nothing is selected, asked of the server or sent.
        /// </summary>
        public bool TryGetNpcs(List<Creature> into)
        {
            try
            {
                foreach (ObjectClass kind in new ObjectClass[] { ObjectClass.Npc, ObjectClass.Vendor })
                {
                    WorldObjectCollection all = Core.WorldFilter.GetByObjectClass(kind);
                    try
                    {
                        foreach (WorldObject wo in all)
                        {
                            string name = wo.Name ?? "";
                            AcPos p;
                            if (name.Length == 0 || !Where(wo, out p)) continue;
                            Creature c = new Creature();
                            c.Id = wo.Id;
                            c.Name = name;
                            c.Pos = p;
                            into.Add(c);
                        }
                    }
                    finally
                    {
                        IDisposable d = all as IDisposable;
                        if (d != null) d.Dispose();
                    }
                }
            }
            catch { return false; }
            return true;
        }

        /// <summary>What Decal says is in your packs, one entry for each thing or stack (1.12). Only reads.</summary>
        public bool TryGetPack(List<PackItem> into)
        {
            try
            {
                WorldObjectCollection all = Core.WorldFilter.GetInventory();
                try
                {
                    foreach (WorldObject wo in all)
                    {
                        PackItem item = new PackItem();
                        item.ClassId = wo.Type;
                        item.Name = wo.Name ?? "";
                        int stack = wo.Values(LongValueKey.StackCount, 1);
                        item.Count = stack > 0 ? stack : 1;
                        into.Add(item);
                    }
                }
                finally
                {
                    IDisposable d = all as IDisposable;
                    if (d != null) d.Dispose();
                }
            }
            catch { return false; }
            return true;
        }

        public bool TryGetPortalNear(AcPos spot, double within, out AcPos pos, out string name)
        {
            pos = default(AcPos);
            name = "";
            bool found = false;
            try
            {
                WorldObjectCollection all = Core.WorldFilter.GetByObjectClass(ObjectClass.Portal);
                try
                {
                    double best = within;
                    foreach (WorldObject wo in all)
                    {
                        AcPos p;
                        if (!Where(wo, out p)) continue;
                        // dungeon landblocks share no coordinates: only the one you're in counts there
                        if (p.Indoors != spot.Indoors || (p.Indoors && p.Block != spot.Block)) continue;
                        double d = Geo.Distance(spot, p);
                        if (d > best) continue;
                        best = d;
                        pos = p;
                        name = wo.Name ?? "";
                        found = true;
                    }
                }
                finally
                {
                    IDisposable d = all as IDisposable;
                    if (d != null) d.Dispose();
                }
            }
            catch { return false; }
            return found;
        }
    }
}
