#!/usr/bin/env python3
# WaypointMarker - Copyright (C) 2026 asalehtx
# SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
# Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
"""Static check of the built WaypointMarker.dll. Nothing here runs the plugin.

usage: check_plugin.py <WaypointMarker.dll> <source dir> --decal <Decal.Adapter.dll> [--decal <another>] --vvs <VirindiViewService.dll>
                       [--framework <dir with mscorlib.dll, System.dll, System.Drawing.dll>]...

What it checks:
  1. The DLL targets the .NET 2.0 runtime, is IL only (AnyCPU) and references only what a Decal plugin with a Virindi window needs.
  2. There is one public plugin class that derives from Decal.Adapter.PluginBase, with a name and a GUID.
  3. Every method, property, event and field the DLL uses from Decal.Adapter exists with the same signature
     in EVERY Decal.Adapter given (so the same DLL loads on Decal 2.9.7.5 and 2.9.8.3), the same for
     Virindi View Service, and for the .NET framework folders given.
  4. The embedded files are there and are byte-for-byte the ones in res/.
  5. The window layout: every control the code asks for exists with the right kind, nothing overlaps,
     everything fits (bottom edge at most height - 46: VVS counts title bar and tab row inside the height),
     and each list's columns stay clear of its scroll bar.
  6. The icons are 128x128 PNGs with transparency; the place table and the quest table unpack and have sane rows.
  7. One version everywhere: the DLL's own, the one in src/Engine.cs that /wp status says, and the newest entry of CHANGELOG.md.
  8. Whose it is, everywhere: the DLL's file properties (what Windows shows under Properties > Details) carry the
     copyright line and the source's address that src/Engine.cs has, every license header points to the added terms,
     and NOTICE.md has those terms with the same line and address in them.
  9. The map (1.16) only reads: the game's two data files are opened in one place, for reading, shared with the
     game; nothing in the map's code writes, moves or deletes a file but the one line that keeps the folder you
     picked; the registry is only read, no program is started, one thread is made (the one that reads the land);
     the map's window passes the mouse on to the engine and nothing else; and the map's letters and pictures
     (1.17) are in the DLL.
Needs: dnfile (pip install dnfile). Pillow is optional (icon check).
"""
import gzip
import os
import re
import struct
import sys
import xml.etree.ElementTree as ET

import dnfile

PRIM = {
    0x01: "void", 0x02: "bool", 0x03: "char", 0x04: "sbyte", 0x05: "byte", 0x06: "short", 0x07: "ushort",
    0x08: "int", 0x09: "uint", 0x0A: "long", 0x0B: "ulong", 0x0C: "float", 0x0D: "double", 0x0E: "string",
    0x16: "typedref", 0x18: "nint", 0x19: "nuint", 0x1C: "object",
}

problems = []
notes = []


def bad(msg):
    problems.append(msg)


class Asm(object):
    def __init__(self, path):
        self.path = path
        self.pe = dnfile.dnPE(path)
        self.t = self.pe.net.mdtables
        a = self.t.Assembly.rows[0]
        self.name = str(a.Name)
        self.version = "%d.%d.%d.%d" % (a.MajorVersion, a.MinorVersion, a.BuildNumber, a.RevisionNumber)
        self.nested = {}
        if getattr(self.t, "NestedClass", None) is not None:
            for r in self.t.NestedClass.rows:
                self.nested[r.NestedClass.row_index] = r.EnclosingClass.row_index
        self.types = {}
        for i, td in enumerate(self.t.TypeDef.rows):
            self.types[self.typedef_name(i + 1)] = (i + 1, td)

    # ---- names
    def typedef_name(self, idx):
        td = self.t.TypeDef.rows[idx - 1]
        ns, nm = str(td.TypeNamespace), str(td.TypeName)
        if idx in self.nested:
            return self.typedef_name(self.nested[idx]) + "/" + nm
        return (ns + "." if ns else "") + nm

    def typeref_name(self, idx):
        """-> (assembly name or None, full type name)"""
        tr = self.t.TypeRef.rows[idx - 1]
        ns, nm = str(tr.TypeNamespace), str(tr.TypeName)
        scope = tr.ResolutionScope
        if scope is not None and scope.table is not None and scope.table.name == "TypeRef":
            asm, outer = self.typeref_name(scope.row_index)
            return asm, outer + "/" + nm
        asm = None
        if scope is not None and scope.table is not None and scope.table.name == "AssemblyRef":
            asm = str(self.t.AssemblyRef.rows[scope.row_index - 1].Name)
        return asm, (ns + "." if ns else "") + nm

    # ---- signatures
    def sig_reader(self, blob):
        return Sig(bytes(getattr(blob, "value", blob)), self)

    def tdor_name(self, coded):
        tag, idx = coded & 3, coded >> 2
        if tag == 0:
            return self.typedef_name(idx)
        if tag == 1:
            return self.typeref_name(idx)[1]
        ts = self.t.TypeSpec.rows[idx - 1]
        return self.sig_reader(ts.Signature).type()

    def method_sig(self, blob):
        s = self.sig_reader(blob)
        first = s.byte()
        if first == 0x06:
            return "field " + s.type()
        gen = ""
        if first & 0x10:
            gen = "`%d" % s.num()
        n = s.num()
        ret = s.type()
        params = [s.type() for _ in range(n)]
        return ("instance " if first & 0x20 else "static ") + ret + gen + "(" + ",".join(params) + ")"

    # ---- lookups
    def find_member(self, type_name, member, sig):
        """True if type_name (or a base class inside this assembly) declares member with this signature."""
        seen = set()
        while type_name in self.types and type_name not in seen:
            seen.add(type_name)
            idx, td = self.types[type_name]
            for m in td.MethodList:
                r = m.row
                if r is not None and str(r.Name) == member and self.method_sig(r.Signature) == sig:
                    return True
            for f in td.FieldList:
                r = f.row
                if r is not None and str(r.Name) == member and self.method_sig(r.Signature) == sig:
                    return True
            ext = td.Extends
            if ext is None or ext.table is None:
                break
            if ext.table.name == "TypeDef":
                type_name = self.typedef_name(ext.row_index)
            elif ext.table.name == "TypeSpec":
                s = self.sig_reader(self.t.TypeSpec.rows[ext.row_index - 1].Signature).type()
                type_name = s.split("<", 1)[0]
            else:
                break
        return False


class Sig(object):
    def __init__(self, data, asm):
        self.d, self.i, self.asm = data, 0, asm

    def byte(self):
        b = self.d[self.i]
        self.i += 1
        return b

    def num(self):
        b = self.byte()
        if b & 0x80 == 0:
            return b
        if b & 0xC0 == 0x80:
            return ((b & 0x3F) << 8) | self.byte()
        return ((b & 0x1F) << 24) | (self.byte() << 16) | (self.byte() << 8) | self.byte()

    def type(self):
        b = self.byte()
        if b in PRIM:
            return PRIM[b]
        if b in (0x11, 0x12):
            return self.asm.tdor_name(self.num())
        if b == 0x13:
            return "!%d" % self.num()
        if b == 0x1E:
            return "!!%d" % self.num()
        if b == 0x1D:
            return self.type() + "[]"
        if b == 0x10:
            return "ref " + self.type()
        if b == 0x0F:
            return self.type() + "*"
        if b == 0x15:
            self.byte()
            name = self.asm.tdor_name(self.num())
            n = self.num()
            return name + "<" + ",".join(self.type() for _ in range(n)) + ">"
        if b in (0x1F, 0x20):
            self.num()
            return self.type()
        if b == 0x14:
            el = self.type()
            rank = self.num()
            for _ in range(self.num()):
                self.num()
            for _ in range(self.num()):
                self.num()
            return el + "[%d]" % rank
        if b in (0x41, 0x45):
            return self.type()
        raise ValueError("signature element 0x%02X" % b)


def method_bodies(asm):
    """The code of every method of the DLL: a list of (type name, method name, its bytes of IL)."""
    pe = asm.pe
    data = pe.__data__
    out = []
    for i, td in enumerate(asm.t.TypeDef.rows):
        type_name = asm.typedef_name(i + 1)
        for m in td.MethodList:
            row = m.row
            if not row.Rva:
                continue
            off = pe.get_offset_from_rva(row.Rva)
            first = data[off]
            if first & 3 == 2:                          # a small method: one byte says how long it is
                size, start = first >> 2, off + 1
            else:                                       # the long form: twelve bytes, the length in the second four
                size, start = struct.unpack_from("<I", data, off + 4)[0], off + 12
            out.append((type_name, str(row.Name), bytes(data[start:start + size])))
    return out


def call_sites(asm, bodies, type_name, member):
    """
    The methods that make a new object of, or call, a member of a type of another assembly, by the bytes of
    their code: the instruction (newobj 0x73, call 0x28, callvirt 0x6F) and after it the member's number.
    -> a list of "Type.Method", one for each place.
    """
    tokens = []
    for n, mr in enumerate(asm.t.MemberRef.rows):
        parent = mr.Class
        if parent is None or parent.table is None or parent.table.name != "TypeRef":
            continue
        if asm.typeref_name(parent.row_index)[1] == type_name and str(mr.Name) == member:
            tokens.append(struct.pack("<I", 0x0A000000 | (n + 1)))
    found = []
    for t, m, code in bodies:
        for tok in tokens:
            for op in (b"\x73", b"\x28", b"\x6f"):
                at = code.find(op + tok)
                while at >= 0:
                    found.append("%s.%s" % (t, m))
                    at = code.find(op + tok, at + 1)
    return found


def resources(asm):
    """name -> bytes of each embedded resource."""
    pe = asm.pe
    res_rva = pe.net.struct.ResourcesRva
    out = {}
    table = getattr(asm.t, "ManifestResource", None)
    if table is None:
        return out
    for r in table.rows:
        off = pe.get_offset_from_rva(res_rva + r.Offset)
        n = struct.unpack_from("<I", pe.__data__, off)[0]
        out[str(r.Name)] = bytes(pe.__data__[off + 4:off + 4 + n])
    return out


def version_strings(pe):
    """The strings of the DLL's Windows version resource: what Explorer shows under Properties > Details."""
    out = {}
    for group in getattr(pe, "FileInfo", None) or []:
        for info in (group if isinstance(group, list) else [group]):
            for table in getattr(info, "StringTable", None) or []:
                for key, value in table.entries.items():
                    out[key.decode("utf-8", "replace")] = value.decode("utf-8", "replace")
    return out


HEADER_MORE = 'Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.'


def headers_without_the_added_terms(src, who):
    """Files that carry the copyright header but don't say where the added terms are."""
    missing, seen = [], 0
    for root, dirs, files in os.walk(src):
        dirs[:] = [d for d in dirs if d not in (".git", "out", "build", "deps", "__pycache__")]
        for name in sorted(files):
            path = os.path.join(root, name)
            try:
                head = open(path, encoding="utf-8").read(500)
            except (UnicodeDecodeError, IOError):
                continue
            lines = head.split("\n")
            for i, line in enumerate(lines[:4]):
                if line.lstrip("/# ").startswith("WaypointMarker - " + who):
                    seen += 1
                    after = [l.lstrip("/# ") for l in lines[i + 1:i + 3]]
                    if after != ["SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)", HEADER_MORE]:
                        missing.append(os.path.relpath(path, src))
                    break
    return seen, missing


def main():
    args = sys.argv[1:]
    dll, src = args[0], args[1]
    decals, vvs, frameworks = [], None, []
    i = 2
    while i < len(args):
        if args[i] == "--decal":
            decals.append(args[i + 1])
        elif args[i] == "--vvs":
            vvs = args[i + 1]
        elif args[i] == "--framework":
            frameworks.append(args[i + 1])
        i += 2

    me = Asm(dll)

    # ---- 1. runtime and references
    runtime = me.pe.net.metadata.struct.Version.rstrip(b"\x00").decode()
    if runtime != "v2.0.50727":
        bad("runtime is %s, want v2.0.50727" % runtime)
    flags = me.pe.net.Flags
    if not flags.CLR_ILONLY or flags.CLR_32BITREQUIRED:
        bad("not an IL-only AnyCPU assembly")
    allowed = {"mscorlib": "2.0.0.0", "System": "2.0.0.0", "System.Drawing": "2.0.0.0", "System.Xml": "2.0.0.0",
               "Decal.Adapter": "2.9.7.5", "VirindiViewService": "1.0.0.47"}
    refs = {}
    for r in me.t.AssemblyRef.rows:
        v = "%d.%d.%d.%d" % (r.MajorVersion, r.MinorVersion, r.BuildNumber, r.RevisionNumber)
        refs[str(r.Name)] = v
        if allowed.get(str(r.Name)) != v:
            bad("unexpected reference %s %s" % (r.Name, v))
    for need in ("mscorlib", "Decal.Adapter", "VirindiViewService"):
        if need not in refs:
            bad("missing reference " + need)

    # ---- 7. one version everywhere (checked here, next to the other facts about the DLL itself)
    try:
        code = open(os.path.join(src, "src", "Engine.cs"), encoding="utf-8").read()
        log = open(os.path.join(src, "CHANGELOG.md"), encoding="utf-8").read()
        said = re.search(r'public const string Version = "([0-9]+(?:\.[0-9]+)*)";', code)
        newest = re.search(r"^## ([0-9]+(?:\.[0-9]+)*)[ \t]*$", log, re.M)
        if not said:
            bad("no Version constant found in src/Engine.cs")
        else:
            parts = said.group(1).split(".")
            padded = ".".join(parts + ["0"] * (4 - len(parts)))
            if me.version != padded:
                bad("the DLL is version %s, src/Engine.cs says %s" % (me.version, said.group(1)))
            if not newest or newest.group(1) != said.group(1):
                bad("the newest entry of CHANGELOG.md is %s, src/Engine.cs says %s" % (newest.group(1) if newest else "missing", said.group(1)))
    except IOError as ex:
        bad("the version can't be checked: %s" % ex)

    # ---- 8. whose it is, everywhere
    try:
        who = re.search(r'public const string Copyright = "([^"]+)";', code)
        home = re.search(r'public const string Home = "([^"]+)";', code)
        if not who or not home:
            bad("no Copyright or Home constant found in src/Engine.cs")
        else:
            who, home = who.group(1), home.group(1)
            props = version_strings(me.pe)
            legal = props.get("LegalCopyright", "")
            if not legal.startswith(who + ". ") or not legal.endswith(" " + home) or "GNU AGPL v3" not in legal:
                bad("the DLL's file properties don't carry the copyright line, the license and the source's address: %r" % legal)
            if props.get("CompanyName", "") != who.split()[-1]:
                bad("the DLL's file properties name %r as the company, want %r" % (props.get("CompanyName", ""), who.split()[-1]))
            if props.get("FileVersion", "") != me.version or props.get("ProductName", "") != "WaypointMarker":
                bad("the DLL's file properties say %r %r, want WaypointMarker %s" % (props.get("ProductName", ""), props.get("FileVersion", ""), me.version))
            seen, missing = headers_without_the_added_terms(src, who)
            if seen < 30:
                bad("only %d files with the copyright header were found" % seen)
            if missing:
                bad("license headers that don't point to the added terms: %s" % ", ".join(missing))
            notice = open(os.path.join(src, "NOTICE.md"), encoding="utf-8").read()
            terms = re.search(r"^### Additional terms.*?(?=^## )", notice, re.M | re.S)
            if not terms:
                bad('NOTICE.md has no "Additional terms" section')
            elif '"' + who + '"' not in terms.group(0) or home not in terms.group(0) or "7(b)" not in terms.group(0) or "7(c)" not in terms.group(0):
                bad("the added terms in NOTICE.md don't name the copyright line, the source's address and both parts of section 7")
            notes.append("file properties: %s" % legal)
            notes.append("%d files carry the copyright header and point to the added terms" % seen)
    except IOError as ex:
        bad("whose it is can't be checked: %s" % ex)

    # ---- 2. the plugin class
    plugin = []
    for i, td in enumerate(me.t.TypeDef.rows):
        ext = td.Extends
        if ext is not None and ext.table is not None and ext.table.name == "TypeRef" and me.typeref_name(ext.row_index)[1] == "Decal.Adapter.PluginBase":
            plugin.append((i + 1, td))
    if len(plugin) != 1:
        bad("want exactly one class deriving from Decal.Adapter.PluginBase, found %d" % len(plugin))
    else:
        idx, td = plugin[0]
        if not td.Flags.tdPublic:
            bad("plugin class is not public")
        attrs = set()
        for ca in me.t.CustomAttribute.rows:
            if ca.Parent.table.name == "TypeDef" and ca.Parent.row_index == idx:
                ctor = ca.Type
                if ctor.table.name == "MemberRef":
                    parent = me.t.MemberRef.rows[ctor.row_index - 1].Class
                    if parent.table.name == "TypeRef":
                        attrs.add(me.typeref_name(parent.row_index)[1])
        for want in ("Decal.Adapter.FriendlyNameAttribute", "System.Runtime.InteropServices.GuidAttribute"):
            if want not in attrs:
                bad("plugin class lacks " + want)
        notes.append("plugin class %s" % me.typedef_name(idx))

    # ---- 3. everything the DLL calls exists where it will run
    targets = {}
    for p in decals:
        targets.setdefault("Decal.Adapter", []).append(Asm(p))
    if vvs:
        targets.setdefault("VirindiViewService", []).append(Asm(vvs))
    for d in frameworks:
        for n in ("mscorlib", "System", "System.Drawing"):
            p = os.path.join(d, n + ".dll")
            if os.path.isfile(p):
                targets.setdefault(n, []).append(Asm(p))

    counts = {}
    hooks = set()                   # what the DLL uses of Decal's HooksWrapper: the game's actions and state
    for mr in me.t.MemberRef.rows:
        parent = mr.Class
        if parent is None or parent.table is None:
            continue
        if parent.table.name == "TypeRef":
            asm_name, type_name = me.typeref_name(parent.row_index)
        elif parent.table.name == "TypeSpec":
            spec = me.sig_reader(me.t.TypeSpec.rows[parent.row_index - 1].Signature)
            first = spec.byte()
            if first != 0x15:
                continue
            spec.byte()
            coded = spec.num()
            if coded & 3 != 1:
                continue
            asm_name, type_name = me.typeref_name(coded >> 2)
        else:
            continue
        if asm_name == "Decal.Adapter" and type_name.endswith("HooksWrapper"):
            hooks.add(str(mr.Name))
        if asm_name not in targets:
            continue
        try:
            sig = me.method_sig(mr.Signature)
        except Exception as e:  # noqa
            bad("can't read the signature of %s.%s: %s" % (type_name, mr.Name, e))
            continue
        for tgt in targets[asm_name]:
            key = "%s %s" % (tgt.name, tgt.version)
            counts.setdefault(key, [0, 0])
            counts[key][0] += 1
            if type_name not in tgt.types:
                bad("%s: type %s is missing (%s)" % (key, type_name, tgt.path))
                continue
            try:
                ok = tgt.find_member(type_name, str(mr.Name), sig)
            except Exception as e:  # noqa
                ok = False
                bad("%s: can't compare %s.%s: %s" % (key, type_name, mr.Name, e))
                continue
            if ok:
                counts[key][1] += 1
            else:
                bad("%s: %s.%s  %s  not found" % (key, type_name, mr.Name, sig))
    for key in sorted(counts):
        notes.append("%s: %d of %d members used were found with the same signature" % (key, counts[key][1], counts[key][0]))
    for need in ("Decal.Adapter",):
        if not any(k.startswith(need) for k in counts):
            bad("no %s given to check against" % need)

    # ---- 3a. what it can do to the game. HooksWrapper is where Decal keeps the actions (cast, use, move, give,
    # log out, type a command) next to the state (where you stand, what is selected). The plugin may read the
    # state, write to the chat window, and since 1.6 have one command typed: /myquests, when the player clicks
    # Refresh (1.6.1: unless they switched that off; 1.6: only if they had switched it on). Anything else
    # showing up here is a change to what the plugin is.
    allowed = {"AddChatText", "InvokeChatParser", "get_Landcell", "get_LocationX", "get_LocationY", "get_LocationZ",
               "get_Heading", "get_CurrentSelection", "get_Region3D", "get_RegionWindow",
               "get_ChatState"}     # Virindi's view wrappers ask whether the chat line has the keyboard
    if hooks != allowed:
        bad("the plugin's use of Decal's actions changed: now also %s; no longer %s"
            % (", ".join(sorted(hooks - allowed)) or "nothing", ", ".join(sorted(allowed - hooks)) or "nothing"))
    notes.append("Decal actions used: AddChatText and InvokeChatParser (the rest of what it takes from HooksWrapper is read-only: %s)"
                 % ", ".join(sorted(n[4:] for n in hooks if n.startswith("get_"))))
    # InvokeChatParser has one caller, PluginCore.TypeCommand, and that one passes on "/myquests" and nothing else
    core_code = open(os.path.join(src, "src", "PluginCore.cs"), encoding="utf-8").read()
    all_code = "".join(open(os.path.join(src, "src", f), encoding="utf-8").read() for f in sorted(os.listdir(os.path.join(src, "src"))) if f.endswith(".cs"))
    if all_code.count("InvokeChatParser") != 1 or "if (text != Engine.MyQuests) return;\n            Core.Actions.InvokeChatParser(text);" not in core_code:
        bad("InvokeChatParser should be called in one place, PluginCore.TypeCommand, behind its check for /myquests")
    if all_code.count(".TypeCommand(") != 1 or "game.TypeCommand(MyQuests)" not in all_code or 'public const string MyQuests = "/myquests";' not in all_code:
        bad("the engine should ask for a command to be typed in one place, and for /myquests only")
    # ...and that one place, TrackAsk, is reached from the refresh command alone (the Refresh button runs that
    # command, and since 1.13 the Refresh button of the XP page, whose list goes by the same quest list):
    # nothing at login, nothing on a timer
    engine_code = open(os.path.join(src, "src", "EngineTracker.cs"), encoding="utf-8").read()
    view_code = open(os.path.join(src, "src", "MainView.cs"), encoding="utf-8").read()
    asks = all_code.count("TrackAsk(")
    if (asks != 2 or "        void TrackAsk()\n" not in engine_code
            or 'case "refresh":\n                case "update":\n                    TrackAsk();\n' not in engine_code):
        bad("/myquests should be sent from one place only, the refresh command (TrackAsk is named %d times, 2 expected)" % asks)
    if (view_code.count('"tracker refresh"') != 2 or 'btnTrackRefresh.Hit += delegate { Run("tracker refresh"); };' not in view_code
            or 'btnXpRefresh.Hit += delegate { Run("tracker refresh"); };' not in view_code):
        bad("the two Refresh buttons should run the refresh command, and nothing else in the window should")

    # ---- 3b. what it calls outside .NET: reading its own process's memory (the camera), and nothing else
    native = sorted("%s!%s" % (str(r.ImportScope.row.Name).lower(), r.ImportName) for r in (me.t.ImplMap.rows if me.t.ImplMap else []))
    if native != ["kernel32.dll!GetCurrentProcess", "kernel32.dll!ReadProcessMemory"]:
        bad("unexpected native imports: %s" % ", ".join(native))
    notes.append("native calls: " + ", ".join(native) + " (read-only)")

    # ---- 9. the map only reads (1.16). By what the DLL calls, and by the source's own lines.
    used = {}                       # type -> the names of its members the DLL uses
    for mr in me.t.MemberRef.rows:
        parent = mr.Class
        if parent is not None and parent.table is not None and parent.table.name == "TypeRef":
            used.setdefault(me.typeref_name(parent.row_index)[1], set()).add(str(mr.Name))
    limits = {
        # the registry: two keys are looked up for where the game is installed. Nothing is written there.
        "Microsoft.Win32.Registry": {"LocalMachine"},
        "Microsoft.Win32.RegistryKey": {"OpenSubKey", "GetValue"},
        # the plugin asks which program it runs in (the game's folder has the data files). It starts none.
        "System.Diagnostics.Process": {"GetCurrentProcess", "get_MainModule"},
        "System.Diagnostics.ProcessModule": {"get_FileName"},
        # one thread: the one that reads the land
        "System.Threading.Thread": {".ctor", "set_IsBackground", "set_Name", "set_Priority", "Start"},
    }
    for type_name, allowed_members in sorted(limits.items()):
        extra = used.get(type_name, set()) - allowed_members
        if extra:
            bad("the plugin now uses %s.%s: more than the map was allowed" % (type_name, ", ".join(sorted(extra))))
        if not used.get(type_name):
            bad("the plugin no longer uses %s: this check has gone stale" % type_name)
    for type_name in sorted(used):
        if (type_name.startswith("System.Net") or type_name.startswith("System.Diagnostics.ProcessStartInfo") or type_name.startswith("System.Reflection.Emit")
                or type_name in ("System.Threading.ThreadPool", "System.Threading.Timer", "System.Timers.Timer", "System.ComponentModel.BackgroundWorker",
                                 "System.Threading.ParameterizedThreadStart", "System.IO.FileSystemWatcher", "System.IO.IsolatedStorage.IsolatedStorageFile")):
            bad("the plugin uses %s" % type_name)
    # ...and by the code itself: one place opens a file as a stream (the game's, in DatFile.Open), one makes a thread
    bodies = method_bodies(me)
    opens = call_sites(me, bodies, "System.IO.FileStream", ".ctor")
    if opens != ["WaypointMarker.DatFile.Open"]:
        bad("a file should be opened as a stream in one place, DatFile.Open; the DLL does it in: %s" % (", ".join(opens) or "none"))
    threads = call_sites(me, bodies, "System.Threading.Thread", ".ctor")
    if threads != ["WaypointMarker.MapSource.BeginLand"]:
        bad("one thread should be made, in MapSource.BeginLand; the DLL makes one in: %s" % (", ".join(threads) or "none"))
    reads = call_sites(me, bodies, "Microsoft.Win32.RegistryKey", "OpenSubKey")
    if reads != ["WaypointMarker.PluginCore.AddFromRegistry"]:
        bad("the registry should be opened in one place, PluginCore.AddFromRegistry; the DLL does it in: %s" % (", ".join(reads) or "none"))
    sources = {}
    for f in sorted(os.listdir(os.path.join(src, "src"))):
        if f.endswith(".cs"):
            sources[f] = open(os.path.join(src, "src", f), encoding="utf-8").read()
    writes = ("File.Write", "File.Append", "File.Delete", "File.Move", "File.Copy", "File.Create", "File.Open(", "File.Replace", "File.Set", "FileAccess.Write", "FileAccess.ReadWrite",
              "FileMode.Create", "FileMode.Append", "FileMode.Truncate", "FileMode.OpenOrCreate", "StreamWriter", "Directory.Create", "Directory.Delete", "Directory.Move",
              ".SetLength(", ".WriteByte(", "Registry.", "Process.", "DllImport", "InvokeChatParser", "TypeCommand(", "Core.Actions")
    # (a word is looked for as a word of its own: "File.Open(" is not in "DatFile.Open(")
    count_of = lambda word, text: len(re.findall(r"(?<![A-Za-z0-9_])" + re.escape(word), text))
    for f in ("Dat.cs", "MapData.cs", "MapDraw.cs", "MapSource.cs", "MapView.cs"):
        if f not in sources:
            bad("src/%s is missing" % f)
            continue
        for w in writes:
            if count_of(w, sources[f]):
                bad("src/%s has %s in it: the map's code reads the game's files and writes nothing" % (f, w))
    engine_map = sources.get("EngineMap.cs", "")
    for w in writes:
        n = count_of(w, engine_map)
        want = 1 if w in ("File.Write", "File.Delete") else 0
        if n != want:
            bad("src/EngineMap.cs has %s %d times (%d expected): the one file the map writes is the line that keeps the folder you picked" % (w, n, want))
    if ("if (picked.Length > 0) File.WriteAllText(MapFolderFile, picked + Environment.NewLine, Encoding.UTF8);" not in engine_map
            or "else if (File.Exists(MapFolderFile)) File.Delete(MapFolderFile);" not in engine_map):
        bad("src/EngineMap.cs: the folder you picked should be written to, and deleted from, MapFolderFile and nowhere else")
    dat = sources.get("Dat.cs", "")
    streams = len(re.findall(r"new\s+(?:[A-Za-z_][\w.]*\.)?FileStream\s*\(", all_code))
    if (streams != 1 or dat.count("new FileStream(") != 1
            or "new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096)" not in dat):
        bad("the game's data files should be opened in one place, src/Dat.cs, for reading and shared with the game")
    opens = sum(v.count("DatFile.Open(") for v in sources.values())
    if opens != 4 or sources.get("MapSource.cs", "").count("DatFile.Open(") != 4:
        bad("the game's data files should be opened by src/MapSource.cs alone (DatFile.Open is called %d times, 4 expected)" % opens)
    if len(re.findall(r"new\s+(?:[A-Za-z_][\w.]*\.)?Thread\s*\(", all_code)) != 1 or "loader = new Thread(" not in sources.get("MapSource.cs", ""):
        bad("one thread should be made, in src/MapSource.cs: the one that reads the land")
    core = sources.get("PluginCore.cs", "")
    if (all_code.count("Registry.LocalMachine") != 1 or 'Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key, false)' not in core
            or all_code.count("Process.GetCurrentProcess()") != 1):
        bad("the registry should be read in one place (PluginCore.AddFromRegistry, not for writing), and the running program asked for once")
    # the window: the mouse goes to the engine's own map calls, a button to MapButton, a box to MapShow (1.19), and that is all it tells the engine
    window = sources.get("MapView.cs", "")
    told = sorted(set(re.findall(r"engine\.(\w+)", window)))
    if told != ["Changed", "MapButton", "MapFailed", "MapFilterWords", "MapFrame", "MapHeight", "MapMouseDown", "MapMouseMove", "MapMouseUp", "MapNotShown", "MapPulling",
                "MapShow", "MapShown", "MapShows", "MapStatusLine", "MapWanted", "MapWidth", "MapZoom"]:
        bad("src/MapView.cs talks to the engine through: %s" % ", ".join(told))
    if re.findall(r"engine\.Settings\.(\w+)", window):
        bad("src/MapView.cs should touch no setting itself: its boxes go through MapShow")
    if 'btnMap.Hit += delegate { Run("map"); };' not in view_code:
        bad("the main window's Map button should run /wp map")
    notes.append("the map only reads: one place opens the game's files (FileAccess.Read), one line keeps the folder picked, the registry is read, one thread, no program started")

    # ---- 4. embedded files
    res = resources(me)
    for name in ("mainView.xml", "places.tsv.gz", "quests.tsv.gz", "mapfont.bin.gz", "mapart.bin.gz", "bang.png", "question.png", "diamond.png", "bang_green.png", "bang_gray.png", "question_green.png", "question_gray.png", "diamond_green.png", "diamond_gray.png"):
        full = "WaypointMarker." + name
        disk = os.path.join(src, "res", name)
        if full not in res:
            bad("resource %s is missing" % full)
        elif not os.path.isfile(disk) or open(disk, "rb").read() != res[full]:
            bad("resource %s differs from res/%s" % (full, name))
    notes.append("embedded: " + ", ".join("%s %d bytes" % (k.split(".", 1)[1], len(v)) for k, v in sorted(res.items())))

    # ---- 5. the window
    xml = res.get("WaypointMarker.mainView.xml")
    if xml:
        root = ET.fromstring(xml.decode("utf-8-sig"))
        W, H = int(root.get("width")), int(root.get("height"))
        if not root.get("icon") or not root.get("title"):
            bad("view needs an icon and a title")
        kinds = {}
        lists = []
        books = {}                      # notebook name -> its page labels, in order
        TAB_STRIP = 18                  # Virindi's themes set a notebook's "TabHeight" to 13 or 16 px; 2 more for luck

        def walk(c, frame, rects, where):
            """One control and what is inside it. frame = (width, height) of what it stands in: the window
            (None: done by height - 46, the room the window's frame and tabs take) or a page of a notebook further in."""
            progid = (c.get("progid") or "").lower()
            if progid == "decalcontrols.fixedlayout":
                for child in c.findall("control"):
                    walk(child, frame, rects, where)
                return
            name = c.get("name")
            if not name:
                bad("a %s control has no name" % progid)
                return
            if name in kinds:
                bad("control name %s is used twice" % name)
            kinds[name] = progid
            placed = c.get("left") is not None
            l = t = w = h = 0
            if placed:
                try:
                    l, t, w, h = (int(c.get(k)) for k in ("left", "top", "width", "height"))
                except (TypeError, ValueError):
                    bad("control %s lacks left/top/width/height" % name)
                    return
                if frame is None:
                    if l < 0 or t < 0 or l + w > W - 4:
                        bad("control %s is %d px wide at %d: past the window's %d" % (name, w, l, W))
                    if t + h > H - 46:
                        bad("control %s ends at %d, past height - 46 = %d" % (name, t + h, H - 46))
                else:
                    if l < 0 or t < 0 or l + w > frame[0] or t + h > frame[1]:
                        bad("control %s (%d,%d %dx%d) doesn't fit its notebook's page of %dx%d" % (name, l, t, w, h, frame[0], frame[1]))
                for other, (ol, ot, ow, oh) in rects:
                    if l < ol + ow and ol < l + w and t < ot + oh and ot < t + h:
                        bad("controls %s and %s overlap on page %s" % (name, other, where))
                rects.append((name, (l, t, w, h)))
            elif progid != "decalcontrols.notebook" or frame is not None or where:
                bad("control %s lacks left/top/width/height" % name)
                return
            if progid == "decalcontrols.notebook":
                # the window's own notebook has no place of its own; one on a page has, and its pages are
                # that big less the tab strip
                books[name] = [pg.get("label") for pg in c.findall("page")]
                inner = (w, h - TAB_STRIP) if placed else None
                for pg in c.findall("page"):
                    mine = []
                    for child in pg.findall("control"):
                        walk(child, inner, mine, (where + " > " if where else "") + (pg.get("label") or "?"))
            elif progid == "decalcontrols.list":
                # Virindi's list, measured in a screenshot of 1.5: the first column's text starts 5 px in, each
                # next column 7 px after the one before, and the scroll bar covers the list's last 16 px.
                # (1.5 only asked that the columns be no wider than the list, and its last column sat under
                # the scroll bar.)
                cols = [int(col.get("fixedwidth") or 0) for col in c.iter("column")]
                need = 5 + sum(cols) + 7 * (len(cols) - 1) + 16 + 1
                if not cols or min(cols) <= 0:
                    bad("list %s: every column needs a fixedwidth" % name)
                elif need > w:
                    bad("list %s: its columns need %d px to stay clear of the scroll bar, the list is %d px wide" % (name, need, w))
                lists.append("%s %s in %d" % (name, "+".join(str(x) for x in cols), w))

        tops = root.findall("control")
        if len(tops) != 1 or (tops[0].get("progid") or "").lower() != "decalcontrols.notebook":
            bad("the view should hold one notebook")
        for c in tops:
            walk(c, None, [], "")
        pages = sum(len(v) for v in books.values())
        # 1.6: the quest tracker's page, with the three tabs that were asked for and a list on each
        if books.get("nbMain") != ["Main", "Quests", "Tracker", "XP", "Options"]:
            bad("the window's tabs should be Main, Quests, Tracker, XP, Options: %s" % books.get("nbMain"))
        if books.get("nbTrack") != ["Timed", "KillTask", "Once"]:
            bad("the tracker's tabs should be Timed, KillTask, Once: %s" % books.get("nbTrack"))
        # 1.15: the Main page's own two tabs, the search and the favorites, each with its list
        if books.get("nbMark") != ["Find", "Favorites"]:
            bad("the Main page's tabs should be Find, Favorites: %s" % books.get("nbMark"))
        for label, lst in (("Timed", "lstTimed"), ("KillTask", "lstKillTask"), ("Once", "lstOnce"), ("XP", "lstXp"), ("Find", "lstResults"), ("Favorites", "lstFav")):
            found = [pg for pg in root.iter("page") if pg.get("label") == label]
            names = [c.get("name") for pg in found for c in pg.iter("control") if (c.get("progid") or "").lower() == "decalcontrols.list"]
            if names != [lst]:
                bad("the %s tab should hold the list %s: %s" % (label, lst, names))
        # 1.13: the XP list's button column is the one the engine takes a click on for "Go"
        xp_cols = [len(c.findall("column")) for c in root.iter("control") if c.get("name") == "lstXp"]
        if xp_cols != [4] or "public const int XpGoColumn = 3;" not in all_code:
            bad("the XP list should have four columns, the last one the engine's XpGoColumn: %s" % xp_cols)
        # 1.15: the same for the Favorites list and its "Forget"
        fav_cols = [len(c.findall("column")) for c in root.iter("control") if c.get("name") == "lstFav"]
        if fav_cols != [4] or "public const int FavGoColumn = 3;" not in all_code:
            bad("the Favorites list should have four columns, the last one the engine's FavGoColumn: %s" % fav_cols)
        # ...and the Favorites tab sends nothing: its buttons and its list go to the engine's own two calls
        for needed in ("btnFavMark.Hit += delegate { DoFavSave(false); };", "btnFavHere.Hit += delegate { DoFavSave(true); };",
                       "if (engine.FavSave(txtFav.Text, here)) txtFav.Text = \"\";", "try { engine.FavClick(row, col); }"):
            if needed not in view_code:
                bad("the Favorites tab's wiring changed: MainView.cs no longer has: %s" % needed)
        # ...and its box saves nothing by itself: Virindi's box says "End" whenever it loses the keyboard, so
        # only the two buttons may save
        if "txtFav.End" in view_code or "txtFav.Change" in view_code or view_code.count("DoFavSave(") != 3:
            bad("the Favorites box should not be listened to: only Save mark and Save here save")
        # the box for "Refresh sends /myquests" starts out the way the setting behind it does (on, since 1.6.1)
        send = [c for c in root.iter("control") if c.get("name") == "chkTrackSend"]
        settings_code = open(os.path.join(src, "src", "Settings.cs"), encoding="utf-8").read()
        starts = [v for v in ("true", "false") if ("            TrackSend = %s;\n" % v) in settings_code]
        if len(starts) != 1:
            bad("Settings.Reset should say once how TrackSend starts out")
        elif len(send) != 1 or send[0].get("checked") != starts[0] or "Refresh sends /myquests" not in (send[0].get("text") or ""):
            bad("Options needs the box chkTrackSend, checked=\"%s\" like the setting, worded \"... Refresh sends /myquests ...\"" % starts[0])
        else:
            notes.append("the box \"Refresh sends /myquests\" starts out %s, like the setting" % ("ticked" if starts[0] == "true" else "unticked"))
        want = {"IStaticText": "decalcontrols.statictext", "IButton": "decalcontrols.pushbutton", "ITextBox": "decalcontrols.edit",
                "IList": "decalcontrols.list", "ICheckBox": "decalcontrols.checkbox", "ICombo": "decalcontrols.choice",
                "INotebook": "decalcontrols.notebook"}
        code = open(os.path.join(src, "src", "MainView.cs"), encoding="utf-8").read()
        used = re.findall(r"\((I\w+)\)view\[\"(\w+)\"\]", code)
        if not used:
            bad("found no control lookups in MainView.cs")
        for iface, name in used:
            if name not in kinds:
                bad("the code asks for control %s, which the window doesn't have" % name)
            elif want.get(iface) != kinds[name]:
                bad("control %s is a %s, the code treats it as %s" % (name, kinds[name], iface))
        if 'CreateViewResource(host, "WaypointMarker.mainView.xml")' not in code:
            bad("MainView.cs doesn't load WaypointMarker.mainView.xml")
        notes.append("window %dx%d, %d pages (%s), %d named controls, %d used by the code"
                     % (W, H, pages, "; ".join("%s: %s" % (k, ", ".join(v)) for k, v in sorted(books.items())), len(kinds), len(used)))
        notes.append("lists clear of their scroll bars: " + ", ".join(lists))

    # ---- 9, once more: the map's letters. Five sizes (1.17: Fira Sans), each with every letter of plain text.
    font = res.get("WaypointMarker.mapfont.bin.gz")
    if font:
        try:
            raw = gzip.decompress(font)
            if raw[:4] != b"WMF1" or raw[4] != 5:
                raise ValueError("not five sizes of letters")
            at, sizes = 5, []
            for _ in range(raw[4]):
                size, ascent, descent, line, count = raw[at], raw[at + 1], raw[at + 2], raw[at + 3], raw[at + 4] | (raw[at + 5] << 8)
                at += 6
                have = set()
                for _ in range(count):
                    ch, w, h = raw[at] | (raw[at + 1] << 8), raw[at + 5], raw[at + 6]
                    at += 7 + w * h
                    have.add(ch)
                if not set(range(32, 127)) <= have or line < size or ascent < 6:
                    raise ValueError("a size without all of plain text's letters")
                sizes.append(size)
            if at != len(raw) or sizes != [12, 15, 19, 16, 14]:
                raise ValueError("sizes %s, %d bytes left over" % (sizes, len(raw) - at))
            notes.append("the map's letters: sizes %s, %d bytes unpacked" % (sizes, len(raw)))
        except (ValueError, IndexError, OSError) as ex:
            bad("the map's letters (mapfont.bin.gz) don't read: %s" % ex)

    # ---- 9, and its pictures (1.17: Mattekar's symbols, rose, fibre and edge): each there, of the size and kind it should be
    art = res.get("WaypointMarker.mapart.bin.gz")
    if art:
        want = {"symbol_city": (48, 48, 4), "symbol_dungeon": (48, 48, 4), "symbol_landmark": (48, 48, 4), "symbol_lifestone": (48, 48, 4), "symbol_outpost": (48, 48, 4),
                "symbol_portal": (48, 48, 4), "symbol_settlement": (48, 48, 4), "symbol_star": (48, 48, 4), "symbol_vendor": (48, 48, 4),
                "rose_ink": (112, 117, 1), "rose_fill": (112, 117, 1), "fibre": (192, 192, 1), "edge": (200, 200, 1)}
        try:
            raw = gzip.decompress(art)
            if raw[:4] != b"WMA1" or raw[4] != len(want):
                raise ValueError("not the %d pictures" % len(want))
            at, got = 5, {}
            for _ in range(raw[4]):
                n = raw[at]
                name = raw[at + 1:at + 1 + n].decode("ascii")
                at += 1 + n
                w, h, ch = raw[at] | (raw[at + 1] << 8), raw[at + 2] | (raw[at + 3] << 8), raw[at + 4]
                at += 5 + w * h * ch
                got[name] = (w, h, ch)
            if at != len(raw) or got != want:
                raise ValueError("%s, %d bytes left over" % (sorted(got.items()), len(raw) - at))
            notes.append("the map's pictures: %d of them, %d bytes unpacked" % (len(got), len(raw)))
        except (ValueError, IndexError, OSError, UnicodeDecodeError) as ex:
            bad("the map's pictures (mapart.bin.gz) don't read: %s" % ex)

    # ---- 6. icons and table
    for name in ("bang.png", "question.png", "diamond.png", "bang_green.png", "bang_gray.png", "question_green.png", "question_gray.png", "diamond_green.png", "diamond_gray.png"):
        data = res.get("WaypointMarker." + name, b"")
        if data[:8] != b"\x89PNG\r\n\x1a\n":
            bad(name + " is not a PNG")
            continue
        w, h, depth, ctype, _, _, interlace = struct.unpack(">IIBBBBB", data[16:29])
        if (w, h) != (128, 128) or depth != 8 or ctype != 6 or interlace != 0:
            bad("%s: want 128x128 8-bit RGBA, not interlaced; got %dx%d depth %d type %d interlace %d" % (name, w, h, depth, ctype, interlace))
    gz = res.get("WaypointMarker.places.tsv.gz")
    if gz:
        lines = gzip.decompress(gz).decode("utf-8").splitlines()
        kinds = {}
        for line in lines:
            if line and line[0] != "#":
                f = line.split("\t")
                kinds[f[0]] = kinds.get(f[0], 0) + 1
                # P: a portal with its landing spot, flags and level limits. L: a lifestone. S: a recall spell with a
                # fixed landing spot. M: which landmass each landblock of one column of the map is on.
                if len(f) != {"N": 7, "V": 7, "P": 13, "T": 7, "L": 7, "S": 7, "M": 3, "D": 4, "E": 8}.get(f[0], -1):
                    bad("place table: bad row " + line[:60])
                    break
                if f[0] == "M" and (len(f[2]) != 255 or not (0 <= int(f[1], 16) <= 254)):
                    bad("place table: bad land row " + line[:20])
                    break
                if f[0] == "P" and (len(f[2]) != 8 or f[10].strip("rqx-") or not f[11].isdigit() or not f[12].isdigit()):
                    bad("place table: bad portal row " + line[:60])
                    break
        if kinds.get("N", 0) < 2000 or kinds.get("D", 0) < 900 or not lines[0].startswith("# WaypointMarker places 3"):
            bad("place table looks wrong: %s" % kinds)
        if kinds.get("P", 0) < 4000 or kinds.get("L", 0) < 200 or kinds.get("S", 0) < 40 or kinds.get("M", 0) < 200:
            bad("place table lacks travel data: %s" % kinds)
        notes.append("place table: " + ", ".join("%s %d" % kv for kv in sorted(kinds.items())))
    gz = res.get("WaypointMarker.quests.tsv.gz")
    if gz:
        lines = gzip.decompress(gz).decode("utf-8").splitlines()
        kinds = {}
        things = set()
        quests = steps_here = 0
        ties = []                   # (flag, role, quest, step) from the F rows
        step_kinds = []             # per quest, in the table's order: the kinds of its steps
        step_things = []            # ...and the things each step is done at
        step_items = []             # ...and the item each step is about (0 = none)
        places = {}                 # thing -> how many places it has
        last_thing = None
        head = True                 # the F rows stand at the head: the plugin reads them without the rest
        flag_rows = set()
        picks = []                  # 1.13, the picks of experience: [the X row, its B rows]
        picks_open = True           # they stand right after the F rows: the plugin reads those two without the rest
        flag_list = lambda text: text == "" or all(re.match(r"[a-z0-9_@'!.-]+$", x) for x in text.split(","))
        for line in lines:
            if not line or line[0] == "#":
                continue
            f = line.split("\t")
            kinds[f[0]] = kinds.get(f[0], 0) + 1
            # F: a quest flag and the quests it belongs to (since 1.7). X: a pick of experience, B: one branch of
            # it (since 1.13). O: a thing in the world. A: a place it stands at. Q: a quest. S: one of its steps.
            if len(f) != {"F": 4, "X": 8, "B": 11, "O": 3, "A": 6, "Q": 9, "S": 8}.get(f[0], -1):
                bad("quest table: bad row " + line[:60])
                break
            if f[0] == "F":
                # role t: the quest's own timer, m: a mark some ways to its reward stamp, n: a flag it needs you to
                # have (all three name the quest as a whole); k: the counter of a kill step, s: the flag of a thing
                # a step is done at or gets (both with the step's number)
                parts = f[3].split(",")
                ok = head and f[1] and f[1] == f[1].lower() and " " not in f[1] and f[2] in ("t", "m", "n", "k", "s") and (f[1], f[2]) not in flag_rows
                ok = ok and all(re.match(r"[1-9][0-9]*$" if f[2] in ("t", "m", "n") else r"[1-9][0-9]*:[1-9][0-9]*$", p) for p in parts)
                ok = ok and len(set(p.split(":")[0] for p in parts)) == len(parts)
                if not ok:
                    bad("quest table: bad flag row " + line[:60])
                    break
                flag_rows.add((f[1], f[2]))
                for p in parts:
                    ties.append((f[1], f[2], int(p.split(":")[0]), int(p.split(":")[1]) if ":" in p else 0))
                continue
            head = False
            if f[0] in ("X", "B"):
                if f[0] == "X":
                    # kind: D a daily, W a weekly, S one to save, O once, F one to farm. how: g = a thing is handed
                    # over (then "class id:name" for each thing it can be), t = the NPC is talked to. Last: more
                    # words to find it by, lower case, each once
                    ok = picks_open and f[1] in tuple("DWSOF") and f[2].isdigit() and f[3] in ("g", "t") and f[6] != "" and f[6] == f[6].strip()
                    ok = ok and f[7] == f[7].lower() and len(set(f[7].split())) == len(f[7].split()) and re.match(r"[a-z0-9 ]*$", f[7]) is not None
                    ok = ok and flag_list(f[5]) and (all(re.match(r"[1-9][0-9]*:[^;:]", part) for part in f[4].split(";")) if f[3] == "g" else f[4] == "")
                    picks.append([f, []])
                else:
                    # share, most, least, need, level, maxlevel, open, stamp, held, quests
                    ok = picks_open and bool(picks) and re.match(r"[0-9.e-]+$", f[1]) is not None and float(f[1]) > 0 and all(x.isdigit() for x in f[2:7])
                    ok = ok and flag_list(f[7]) and flag_list(f[8]) and flag_list(f[9]) and re.match(r"[1-9][0-9]*(,[1-9][0-9]*)*$", f[10]) is not None
                    ok = ok and (int(f[4]) >= 1) == (picks[-1][0][3] == "g")
                    if ok:
                        picks[-1][1].append(f)
                if not ok:
                    bad("quest table: bad row of a pick of experience " + line[:60])
                    break
                continue
            picks_open = False
            if f[0] == "O":
                things.add(f[1])
                last_thing = f[1]
                places[last_thing] = 0
            elif f[0] == "A":
                if last_thing is None:
                    bad("quest table: a place before any thing " + line[:60])
                    break
                places[last_thing] += 1
                cell = int(f[1], 16) & 0xFFFF
                if cell == 0 or 0x40 < cell < 0x100 or int(f[5]) < 1 or (f[4] != "?" and not re.match(r"-?[0-9.]+$", f[4])):
                    bad("quest table: bad place row " + line[:60])
                    break
            elif f[0] == "Q":
                if quests and not steps_here:
                    bad("quest table: a quest with no steps before " + line[:60])
                    break
                quests += 1
                steps_here = 0
                step_kinds.append([])
                step_things.append([])
                step_items.append([])
                # kinds: k kill task, g hand-in, t task from an NPC, o an object in the world, f one that ends in a
                # quest flag (since 1.10: written down by hand); then c and h for a long chain, a step with no place
                if int(f[1]) != quests or not f[2] or f[3][:1] not in tuple("kgtof") or f[3][1:].strip("ch") or int(f[6]) < -1:
                    bad("quest table: bad quest row " + line[:60])
                    break
            elif f[0] == "S":
                steps_here += 1
                step_kinds[-1].append(f[1])
                step_things[-1].append([t for t in f[7].split(",") if t])
                step_items[-1].append(f[3])
                if f[1] not in tuple("TGKLPCBUEDMN") or not f[5] or any(t not in things for t in f[7].split(",") if t):
                    bad("quest table: bad step row " + line[:60])
                    break
        if (kinds.get("Q", 0) < 7000 or kinds.get("S", 0) < 20000 or kinds.get("A", 0) < 8000 or kinds.get("F", 0) < 1000
                or not lines[0].startswith("# WaypointMarker quests 4")):
            bad("quest table looks wrong: %s" % kinds)
        # 1.13, the picks of experience. Each has a branch, the best share first; every quest a branch names is
        # there; what is handed over for a pick is what its quests end with (the plugin goes by that when it
        # carries one); and a timer the tracker stars is one that holds a branch of the pick back.
        wrong = []
        for x, branches in picks:
            shares = [float(b[1]) for b in branches]
            items = set(part.split(":")[0] for part in x[4].split(";") if part)
            gates = set(flag for b in branches for flag in (b[7] + "," + b[8]).split(",") if flag)
            named = [int(q) for b in branches for q in b[10].split(",")]
            if not branches or shares != sorted(shares, reverse=True) or any(q > len(step_kinds) for q in named):
                wrong.append(x[6])
            elif x[3] == "g" and any(step_kinds[q - 1][-1] != "G" or step_items[q - 1][-1] not in items for q in named):
                wrong.append(x[6])
            elif not set(flag for flag in x[5].split(",") if flag) <= gates or len(set(b[1:10] for b in map(tuple, branches))) != len(branches):
                wrong.append(x[6])
        by_kind = dict((k, sum(1 for x, b in picks if x[1] == k)) for k in "DWSOF")
        if wrong or len(picks) < 40 or min(by_kind.values()) < 1 or len(set(x[6] for x, b in picks)) != len(picks):
            bad("quest table: the picks of experience look wrong (%d of them, %s): %s" % (len(picks), by_kind, wrong[:3]))
        notes.append("picks of experience: %d (%s), %d branches, each with a quest that leads to it" % (
            len(picks), ", ".join("%s %d" % (k, by_kind[k]) for k in "DWSOF"), sum(len(b) for x, b in picks)))
        # every quest and step a flag row names is there; a kill counter's step is a kill step
        lost = [t for t in ties if t[2] > len(step_kinds) or t[3] > (len(step_kinds[t[2] - 1]) if t[2] <= len(step_kinds) else 0)]
        not_kill = [t for t in ties if t not in lost and t[1] == "k" and step_kinds[t[2] - 1][t[3] - 1] != "K"]
        if lost or not_kill:
            bad("quest table: flag rows name quests or steps that aren't there (%d), or kill counters on steps that are no kill steps (%d): %s"
                % (len(lost), len(not_kill), (lost + not_kill)[:3]))
        # 1.8: the tracker's Waypoint button marks what a kill task under way has you kill, so every kill step a
        # counter is tied to needs a place
        kill_ties = [t for t in ties if t not in lost and t not in not_kill and t[1] == "k"]
        nowhere = [t for t in kill_ties if sum(places.get(x, 0) for x in step_things[t[2] - 1][t[3] - 1]) == 0]
        if nowhere or len(kill_ties) < 300:
            bad("quest table: %d of %d kill steps that a counter is tied to have no place for the marker: %s" % (len(nowhere), len(kill_ties), nowhere[:3]))
        notes.append("kill steps a counter is tied to: %d, each with a place for the marker" % len(kill_ties))
        notes.append("quest flags tied to quests: %d (%d timers, %d marks, %d kill counters, %d things' own); %d flags that quests need" % (
            len(set(f for f, r in flag_rows if r != "n")), sum(1 for f, r in flag_rows if r == "t"), sum(1 for f, r in flag_rows if r == "m"),
            sum(1 for f, r in flag_rows if r == "k"), sum(1 for f, r in flag_rows if r == "s"), sum(1 for f, r in flag_rows if r == "n")))
        notes.append("quest table: " + ", ".join("%s %d" % kv for kv in sorted(kinds.items())))

    for n in notes:
        print("  " + n)
    if problems:
        print("CHECK FAILED: %d problem(s)" % len(problems))
        for p in problems[:40]:
            print("  - " + p)
        return 1
    print("plugin check passed (%s, %d bytes)" % (os.path.basename(dll), os.path.getsize(dll)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
