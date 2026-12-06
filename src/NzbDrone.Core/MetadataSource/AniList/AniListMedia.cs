using System.Collections.Generic;

namespace NzbDrone.Core.MetadataSource.AniList
{
    public class AniListMedia
    {
        public int Id { get; set; }
        public int? IdMal { get; set; }
        public AniListTitle Title { get; set; }
        public List<string> Synonyms { get; set; } = new List<string>();
        public string Format { get; set; }
        public string Season { get; set; }
        public int? SeasonYear { get; set; }
        public AniListDate StartDate { get; set; }
        public int? Episodes { get; set; }
        public int? Duration { get; set; }
        public string Source { get; set; }
        public string Status { get; set; }
        public bool IsAdult { get; set; }

        // Media query fills Edges, the seasonal Page query fills Nodes (main studios only)
        public AniListStudios Studios { get; set; }
        public AniListCoverImage CoverImage { get; set; }
        public string BannerImage { get; set; }
        public AniListNextAiring NextAiringEpisode { get; set; }
        public AniListAiringSchedule AiringSchedule { get; set; }
        public List<string> Genres { get; set; } = new List<string>();
    }

    public class AniListTitle
    {
        public string Romaji { get; set; }
        public string English { get; set; }
        public string Native { get; set; }
    }

    public class AniListDate
    {
        public int? Year { get; set; }
        public int? Month { get; set; }
        public int? Day { get; set; }
    }

    public class AniListStudios
    {
        public List<AniListStudioEdge> Edges { get; set; } = new List<AniListStudioEdge>();
        public List<AniListStudio> Nodes { get; set; } = new List<AniListStudio>();
    }

    public class AniListStudioEdge
    {
        public bool IsMain { get; set; }
        public AniListStudio Node { get; set; }
    }

    public class AniListStudio
    {
        public string Name { get; set; }
    }

    public class AniListCoverImage
    {
        public string ExtraLarge { get; set; }
        public string Large { get; set; }
    }

    public class AniListNextAiring
    {
        public long AiringAt { get; set; }
        public int Episode { get; set; }
    }

    public class AniListAiringSchedule
    {
        public List<AniListNextAiring> Nodes { get; set; } = new List<AniListNextAiring>();
    }
}
