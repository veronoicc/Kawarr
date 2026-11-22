#!/usr/bin/env bash
# Records AniDB anime XML fixtures. Usage: scripts/record-fixtures.sh <aid>...
# AniDB allows one request per ~2.5 s and the same aid at most once per 24 h; this script enforces both.
set -u
cd "$(dirname "$0")/.."
dir=src/NzbDrone.Core.Test/Files/AniDb
mkdir -p "$dir"
first=1
for aid in "$@"; do
  out="$dir/$aid.xml"
  if [ -f "$out" ] && [ -n "$(find "$out" -mmin -1440)" ]; then
    echo "skip $aid: $out is younger than 24 h"
    continue
  fi
  [ "$first" = 1 ] || sleep 3
  first=0
  tmp="$(mktemp)"
  if ! curl --compressed -sS -f -A "Kawarr/dev" "http://api.anidb.net:9001/httpapi?request=anime&client=kawarrhttp&clientver=1&protover=1&aid=$aid" -o "$tmp"; then
    echo "download failed for $aid" >&2
    rm -f "$tmp"
    exit 1
  fi
  if [ ! -s "$tmp" ] || grep -q '<error' "$tmp"; then
    echo "AniDB returned an empty body or an error for $aid:" >&2
    cat "$tmp" >&2
    rm -f "$tmp"
    exit 1
  fi
  mv "$tmp" "$out"
  echo "recorded $aid ($(wc -c < "$out") bytes)"
done
