using System.Collections.Generic;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.MetadataSource.Mappings
{
    public class AnimeIdMapping : ModelBase
    {
        public int AniDbId { get; set; }
        public int? AniListId { get; set; }
        public int? MalId { get; set; }
        public int? KitsuId { get; set; }
        public int? TvdbId { get; set; }
        public int? TmdbTvId { get; set; }
        public int? TmdbMovieId { get; set; }
        public string ImdbId { get; set; }
        public AnimeListsEntry AnimeListsMapping { get; set; }
    }

    // Anime-Lists <anime> element: episode mapping from AniDB numbering to TVDB/TMDB numbering.
    public class AnimeListsEntry : IEmbeddedDocument
    {
        // "a" = absolute ordering, otherwise the TVDB season number
        public string DefaultTvdbSeason { get; set; }
        public int EpisodeOffset { get; set; }
        public int? TmdbTvId { get; set; }

        // numeric tmdbseason; tmdbseason="a" (absolute ordering) sets TmdbAbsolute instead
        public int? TmdbSeason { get; set; }
        public bool TmdbAbsolute { get; set; }
        public int TmdbOffset { get; set; }

        // tvdbid="movie" in Anime-Lists, or a Fribb themoviedb_id.movie
        public bool IsMovie { get; set; }
        public List<AnimeListsMappingRange> Mappings { get; set; } = new List<AnimeListsMappingRange>();
    }

    public class AnimeListsMappingRange
    {
        public int AniDbSeason { get; set; }
        public int? TvdbSeason { get; set; }
        public int? TmdbSeason { get; set; }
        public int? Start { get; set; }
        public int? End { get; set; }
        public int Offset { get; set; }

        // AniDB episode -> TVDB episode, 0 = unmapped
        public Dictionary<int, int> Explicit { get; set; } = new Dictionary<int, int>();
    }
}
