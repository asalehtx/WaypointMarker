#!/bin/bash
# WaypointMarker - Copyright (C) 2026 asalehtx
# SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
# Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
# Builds WaypointMarker.dll: .NET 2.0 runtime, AnyCPU, against Decal.Adapter 2.9.7.5
# and VirindiViewService 1.0.0.47, so it loads on Decal 2.9.7.x and 2.9.8.x.
#
# Needs (each looked for under deps/ in this folder; set the environment variable to point elsewhere):
#   CSC      Microsoft's C# compiler (Roslyn). Default: the one inside the .NET SDK.
#   REF20    .NET 2.0 reference assemblies (mscorlib.dll, System.dll, System.Drawing.dll, System.Xml.dll)
#   DECAL    folder with Decal.Adapter.dll 2.9.7.5
#   D3DPIA   Decal.Interop.D3DService.dll (compile-time only: D3DObj's base class mentions a type from it)
#   VVS      VirindiViewService.dll
# On Windows with Visual Studio you don't need this script: make a class library project (.NET 3.5),
# add the files in src/, embed the files in res/ as resources named WaypointMarker.<file>,
# define VVS_REFERENCED, and reference the same DLLs from your Decal and Virindi folders.
set -e
cd "$(dirname "$0")"

CSC=${CSC:-"dotnet $(ls -d /usr/lib/dotnet/sdk/*/Roslyn/bincore/csc.dll 2>/dev/null | tail -1)"}
REF20=${REF20:-deps/dotnet20}
DECAL=${DECAL:-deps/Decal/2.9.7.5}
D3DPIA=${D3DPIA:-deps/Decal.Interop.D3DService.dll}
VVS=${VVS:-deps/VirindiViewService.dll}
OUT=${OUT:-out}

export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
mkdir -p "$OUT"

$CSC -nologo -noconfig -nostdlib -langversion:3 -warn:4 -nowarn:1701,1702,1030,0618 \
  -target:library -platform:anycpu -optimize+ -debug- -deterministic \
  -define:VVS_REFERENCED \
  -r:"$REF20/mscorlib.dll" -r:"$REF20/System.dll" -r:"$REF20/System.Drawing.dll" -r:"$REF20/System.Xml.dll" \
  -r:"$DECAL/Decal.Adapter.dll" -r:"$D3DPIA" -r:"$VVS" \
  -resource:res/mainView.xml,WaypointMarker.mainView.xml \
  -resource:res/places.tsv.gz,WaypointMarker.places.tsv.gz \
  -resource:res/quests.tsv.gz,WaypointMarker.quests.tsv.gz \
  -resource:res/bang.png,WaypointMarker.bang.png \
  -resource:res/question.png,WaypointMarker.question.png \
  -resource:res/bang_green.png,WaypointMarker.bang_green.png \
  -resource:res/bang_gray.png,WaypointMarker.bang_gray.png \
  -resource:res/question_green.png,WaypointMarker.question_green.png \
  -resource:res/question_gray.png,WaypointMarker.question_gray.png \
  -resource:res/diamond_green.png,WaypointMarker.diamond_green.png \
  -resource:res/diamond_gray.png,WaypointMarker.diamond_gray.png \
  -resource:res/diamond.png,WaypointMarker.diamond.png \
  -resource:res/mapfont.bin.gz,WaypointMarker.mapfont.bin.gz \
  -resource:res/mapart.bin.gz,WaypointMarker.mapart.bin.gz \
  -out:"$OUT/WaypointMarker.dll" \
  src/Properties/AssemblyInfo.cs src/Geo.cs src/TextFit.cs src/Camera.cs src/Places.cs src/Route.cs src/Quests.cs src/Settings.cs src/Interfaces.cs src/Tracker.cs src/Xp.cs src/Engine.cs src/EngineQuests.cs src/EngineTracker.cs src/EngineXp.cs \
  src/Dat.cs src/MapData.cs src/MapDraw.cs src/MapSource.cs src/EngineMap.cs \
  src/DecalDrawer.cs src/PluginCore.cs src/MainView.cs src/MapView.cs src/VirindiViews/*.cs

ls -la "$OUT/WaypointMarker.dll" | awk '{print "built", $9, $5, "bytes"}'
