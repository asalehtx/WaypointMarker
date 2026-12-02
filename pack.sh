#!/bin/bash
# WaypointMarker - Copyright (C) 2026 asalehtx
# SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
# Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
# Makes the release zip, out/WaypointMarker-<version>.zip: the DLL as build.sh builds it, and the
# documents as text files with Windows line ends, so Notepad shows them right on any Windows.
# The source is not in the zip: it is this repository at the release's tag.
set -e
cd "$(dirname "$0")"

VERSION=$(sed -n 's/.*public const string Version = "\([0-9.]*\)".*/\1/p' src/Engine.cs | head -1)
[ -n "$VERSION" ] || { echo "no version found in src/Engine.cs" >&2; exit 1; }
OUT=${OUT:-out}

./build.sh
STAGE=$(mktemp -d)
trap 'rm -rf "$STAGE"' EXIT
cp "$OUT/WaypointMarker.dll" "$STAGE/"
for pair in README.md:README.txt GUIDE.md:GUIDE.txt CHANGELOG.md:CHANGELOG.txt NOTICE.md:NOTICE.txt LICENSE:LICENSE.txt; do
  sed 's/\r$//; s/$/\r/' "${pair%%:*}" > "$STAGE/${pair##*:}"
done
ZIP="$PWD/$OUT/WaypointMarker-$VERSION.zip"
rm -f "$ZIP"
(cd "$STAGE" && zip -q -9 -X "$ZIP" WaypointMarker.dll README.txt GUIDE.txt CHANGELOG.txt NOTICE.txt LICENSE.txt)
ls -la "$ZIP" | awk '{print "packed", $9, $5, "bytes"}'
sha256sum "$OUT/WaypointMarker.dll" "$ZIP" | sed "s|$PWD/||"
