# deps

What `build.sh` and `tests/run_all.sh` need, and where they look for it. Nothing in this folder is part of the repository except this file: get the pieces from where they are published, and put them (or links to them) here. Every path can also be set with an environment variable instead.

## To build the DLL (`./build.sh`)

| Path here | Variable | What |
| --- | --- | --- |
| `deps/dotnet20/` | `REF20` | .NET 2.0 reference assemblies: `mscorlib.dll`, `System.dll`, `System.Drawing.dll`, `System.Xml.dll` (https://github.com/mono/reference-assemblies, folder `v2.0`) |
| `deps/Decal/2.9.7.5/` | `DECAL` | folder with `Decal.Adapter.dll` 2.9.7.5 (from a Decal install, or the `lib` folder of https://github.com/Mag-nus/Mag-Plugins) |
| `deps/Decal.Interop.D3DService.dll` | `D3DPIA` | Decal's interop assembly, from a Decal install. Compile-time only. |
| `deps/VirindiViewService.dll` | `VVS` | `VirindiViewService.dll` 1.0.0.47 (from a Virindi install, or the same `lib` folder) |

Plus Microsoft's C# compiler (Roslyn). The script takes the one inside the .NET SDK; set `CSC` to use another.

On Windows with Visual Studio you don't need the script: make a class library project (.NET 3.5), add the files in `src/`, embed every file in `res/` as a resource named `WaypointMarker.<file>`, define `VVS_REFERENCED`, and reference the same DLLs from your Decal and Virindi folders.

## To run the tests (`tests/run_all.sh`)

Everything above, and:

| Path here | Variable | What |
| --- | --- | --- |
| `deps/Decal/2.9.8.3/` | `DECAL_NEW` | folder with a newer `Decal.Adapter.dll`, to check against as well |
| `/usr/lib/mono/4.5` | `MONO_FW` | a .NET 4.x framework folder, to show the DLL also binds on the newer runtime |
| `deps/ACE-World-16PY/` | `ACE_BASE` (its `Database/3-Core`) | https://github.com/ACEmulator/ACE-World-16PY at commit 8bcf8f5 |
| `deps/ACE-World-16PY-Patches/` | `ACE_PATCHES` (its `Database/Patches`) | https://github.com/ACEmulator/ACE-World-16PY-Patches at commit f5edf9b |
| `deps/UtilityBelt/` | `UB_DUNGEONS` (its `UtilityBelt/Resources/dungeons.csv`) | https://github.com/dgarson/UtilityBelt at commit 77c39a8 |

Plus Mono with `mcs` (apt: `mono-devel`) and Python 3 with `dnfile` (`pip install dnfile`). `tools/make_icons.py` and `tools/make_font.py` need Pillow, and the second one the DejaVu Sans Bold font (apt: `fonts-dejavu-core`).

Nothing here needs the game. The map is tested on data files the tests make up themselves.

The three database folders are only needed for the last two steps, which rebuild the place table and the quest table and compare them with the ones in `res/`. Without them those steps are skipped.
