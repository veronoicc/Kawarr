# <img width="24px" src="./Logo/256.png" alt="Kawarr"></img> Kawarr

Kawarr is an anime-only PVR for Usenet and BitTorrent users, forked from [Sonarr](https://github.com/Sonarr/Sonarr). Every library entry is an AniDB entry (a cour, sequel, OVA, ONA, special or movie), grouped into franchises, with absolute/AniDB numbering and fansub-aware release parsing.

## Features

- AniDB entries grouped into franchises through AniDB relations; metadata from AniDB, enriched by AniList
- TVDB/TMDB episode numbering through Anime-Lists and Fribb mappings, so output is compatible with media servers
- Absolute, AniDB and per-cour numbering; specials, OVAs, credits, trailers and movies
- Fansub release parsing: groups, batches, versions, CRC32, dual audio, subtitles, fractional episodes
- Anime quality profiles and custom formats based on TRaSH Guides
- AniDB ID search on AnimeTosho; native AnimeBytes, BakaBT, Anidex and SubsPlease indexers
- Airing schedule, streaming and dub times, delay tracking, seasonal chart
- Watch orders and alternative-ending routes per franchise
- Franchise folder layout, NFO output, Jellyfin and Plex collections and playlists
- Download clients, notifications, custom formats, import and the web UI inherited from Sonarr

## Getting started

Kawarr listens on port **9797** by default (SSL port 9798) and stores its data in a `Kawarr` application data folder.

## Building

Requirements: .NET SDK 10.0.404, Node.js and Yarn 1.22.22 (via `corepack`).

```bash
dotnet build src/Sonarr.sln
corepack yarn install --frozen-lockfile
corepack yarn build
_output/net10.0/Kawarr -nobrowser -data=/tmp/kawarr-data
```

Tests: `dotnet test src/Sonarr.sln --no-build --filter "TestCategory!=ManualTest&TestCategory!=WINDOWS&TestCategory!=IntegrationTest&TestCategory!=AutomationTest"`

See [CONTRIBUTING.md](CONTRIBUTING.md).

## Data sources

- [AniDB](https://anidb.net) - entries, episodes, titles and relations
- [AniList](https://anilist.co) - artwork, seasons, airing schedule, studios
- [Anime-Lists](https://github.com/Anime-Lists/anime-lists) and [Fribb anime-lists](https://github.com/Fribb/anime-lists) - ID and episode mappings
- [TRaSH Guides](https://github.com/TRaSH-Guides/Guides) (MIT) - bundled anime custom format definitions
- [Jikan](https://jikan.moe) - filler and recap flags
- [AnimeSchedule](https://animeschedule.net) - streaming and dub times
- [TMDB](https://www.themoviedb.org) - episode groups and arcs. This product uses the TMDB API but is not endorsed or certified by TMDB.

## License

[GNU GPL v3](http://www.gnu.org/licenses/gpl.html). Kawarr is a fork of Sonarr; see [COPYRIGHT.md](COPYRIGHT.md).
