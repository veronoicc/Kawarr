using System.Globalization;
using System.Linq;

namespace NzbDrone.Core.MetadataSource.Mappings
{
    // Anime-Lists numbering (HAMA/Shoko-compatible): AniDB (season, episode) -> TVDB / TMDB (season, episode).
    public static class AnimeListsEpisodeMapper
    {
        public static (int? Season, int? Episode) MapToTvdb(AnimeListsEntry entry, int aniDbSeason, int aniDbEpisode)
        {
            if (entry == null || entry.IsMovie)
            {
                return (null, null);
            }

            if (TryMapping(entry, aniDbSeason, aniDbEpisode, r => r.TvdbSeason, out var mapped))
            {
                return mapped;
            }

            if (aniDbSeason == 1 && entry.DefaultTvdbSeason != null)
            {
                if (entry.DefaultTvdbSeason == "a")
                {
                    return (1, aniDbEpisode + entry.EpisodeOffset);
                }

                if (int.TryParse(entry.DefaultTvdbSeason, NumberStyles.Integer, CultureInfo.InvariantCulture, out var season))
                {
                    return (season, aniDbEpisode + entry.EpisodeOffset);
                }
            }

            return (null, null);
        }

        // Same algorithm; explicit pairs and ranges only apply when the <mapping> carries a tmdbseason attribute.
        public static (int? Season, int? Episode) MapToTmdb(AnimeListsEntry entry, int aniDbSeason, int aniDbEpisode)
        {
            if (entry == null || entry.IsMovie)
            {
                return (null, null);
            }

            if (TryMapping(entry, aniDbSeason, aniDbEpisode, r => r.TmdbSeason, out var mapped))
            {
                return mapped;
            }

            if (aniDbSeason == 1)
            {
                if (entry.TmdbAbsolute)
                {
                    return (1, aniDbEpisode + entry.TmdbOffset);
                }

                if (entry.TmdbSeason.HasValue)
                {
                    return (entry.TmdbSeason, aniDbEpisode + entry.TmdbOffset);
                }
            }

            return (null, null);
        }

        // Steps 1 and 2; returns true when a mapping decided the result (including "unmapped" via 0).
        private static bool TryMapping(AnimeListsEntry entry, int aniDbSeason, int aniDbEpisode, System.Func<AnimeListsMappingRange, int?> targetSeason, out (int? Season, int? Episode) result)
        {
            var ranges = entry.Mappings.Where(r => r.AniDbSeason == aniDbSeason && targetSeason(r).HasValue).ToList();

            foreach (var range in ranges)
            {
                if (range.Explicit.TryGetValue(aniDbEpisode, out var target))
                {
                    result = target == 0 ? (null, null) : (targetSeason(range), target);
                    return true;
                }
            }

            foreach (var range in ranges)
            {
                if (range.Start.HasValue && range.End.HasValue && aniDbEpisode >= range.Start && aniDbEpisode <= range.End)
                {
                    result = (targetSeason(range), aniDbEpisode + range.Offset);
                    return true;
                }
            }

            result = (null, null);
            return false;
        }
    }
}
