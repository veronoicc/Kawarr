using System;
using System.Collections.Generic;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    public class AniDbAnime
    {
        public int Id { get; set; }
        public bool Restricted { get; set; }
        public string Type { get; set; }
        public int EpisodeCount { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public List<AnimeTitle> Titles { get; set; } = new List<AnimeTitle>();
        public List<AniDbRelation> Relations { get; set; } = new List<AniDbRelation>();
        public List<AniDbCreator> Creators { get; set; } = new List<AniDbCreator>();
        public string Description { get; set; }
        public string Picture { get; set; }

        // resource type -> identifiers (type 2 = MAL id)
        public Dictionary<int, List<string>> Resources { get; set; } = new Dictionary<int, List<string>>();
        public List<AniDbTag> Tags { get; set; } = new List<AniDbTag>();
        public decimal? Rating { get; set; }
        public List<AniDbEpisode> Episodes { get; set; } = new List<AniDbEpisode>();
    }

    public class AniDbRelation
    {
        public int AniDbId { get; set; }
        public string RawType { get; set; }
        public string Title { get; set; }
    }

    public class AniDbCreator
    {
        public int Id { get; set; }
        public string Type { get; set; }
        public string Name { get; set; }
    }

    public class AniDbTag
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public int Weight { get; set; }
    }

    public class AniDbEpisode
    {
        public int Id { get; set; }

        // epno@type: 1 regular, 2 special, 3 credit, 4 trailer, 5 parody, 6 other
        public int Type { get; set; }
        public string EpNo { get; set; }
        public int Length { get; set; }
        public DateTime? AirDate { get; set; }

        // xml:lang -> title
        public Dictionary<string, string> Titles { get; set; } = new Dictionary<string, string>();
        public string Summary { get; set; }
        public decimal? Rating { get; set; }
    }
}
