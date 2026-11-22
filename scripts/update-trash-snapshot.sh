#!/usr/bin/env bash
# Refreshes the bundled TRaSH Guides anime snapshot (MIT, https://github.com/TRaSH-Guides/Guides).
set -euo pipefail
repo_root="$(cd "$(dirname "$0")/.." && pwd)"
dest="$repo_root/src/NzbDrone.Core/Kawarr/Defaults/Trash"
src=/tmp/TRaSH-Guides
rm -rf "$src"
git clone --depth 1 https://github.com/TRaSH-Guides/Guides "$src"
rm -rf "$dest/cf"
mkdir -p "$dest/cf" "$dest/quality-profiles"
for f in 10bit abema amzn anime-bd-tier-01 anime-bd-tier-02 anime-bd-tier-03 anime-bd-tier-04 anime-bd-tier-05 anime-bd-tier-06 anime-bd-tier-07 anime-bd-tier-08 anime-dual-audio anime-lq-groups anime-raws anime-web-tier-01 anime-web-tier-02 anime-web-tier-03 anime-web-tier-04 anime-web-tier-05 anime-web-tier-06 av1 bglobal bilibili cr dsnp dubs-only french-adn french-vostfr french-wkn funi hidive multi-episode nf remaster remux-tier-01 remux-tier-02 repack-proper repack2 repack3 season-pack single-episode uncensored v0 v1 v2 v3 v4 vrv; do
  cp "$src/docs/json/sonarr/cf/$f.json" "$dest/cf/$f.json"
done
cp "$src/docs/json/sonarr/quality-profiles/anime-remux-1080p.json" "$dest/quality-profiles/"
cp "$src/LICENSE" "$dest/LICENSE"
sha="$(git -C "$src" rev-parse HEAD)"
date="$(git -C "$src" log -1 --format=%cI)"
printf 'Source: https://github.com/TRaSH-Guides/Guides (MIT, see LICENSE)\nCommit: %s\nCommit date: %s\n' "$sha" "$date" > "$dest/SOURCE.md"
