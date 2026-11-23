using System.Collections.Generic;
using System.Text.Json.Serialization;
using NzbDrone.Common.Exceptions;

namespace NzbDrone.Core.MetadataSource.Tmdb
{
    public class TmdbException : NzbDroneException
    {
        public TmdbException(string message)
            : base(message)
        {
        }
    }

    public class TmdbNotConfiguredException : TmdbException
    {
        public TmdbNotConfiguredException()
            : base("TMDB API key is not configured")
        {
        }
    }

    public class TmdbSeason
    {
        public string Name { get; set; }

        [JsonPropertyName("season_number")]
        public int SeasonNumber { get; set; }

        public List<TmdbEpisode> Episodes { get; set; } = new List<TmdbEpisode>();
    }

    public class TmdbEpisode
    {
        public string Name { get; set; }

        [JsonPropertyName("season_number")]
        public int SeasonNumber { get; set; }

        [JsonPropertyName("episode_number")]
        public int EpisodeNumber { get; set; }
    }

    // Episode-group type: 1 original air date, 2 absolute, 3 DVD, 4 digital, 5 story arc, 6 production, 7 TV.
    public class TmdbEpisodeGroupSummary
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int Type { get; set; }

        [JsonPropertyName("episode_count")]
        public int EpisodeCount { get; set; }

        [JsonPropertyName("group_count")]
        public int GroupCount { get; set; }
    }

    public class TmdbEpisodeGroup
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int Type { get; set; }
        public List<TmdbEpisodeGroupEntry> Groups { get; set; } = new List<TmdbEpisodeGroupEntry>();
    }

    public class TmdbEpisodeGroupEntry
    {
        public string Name { get; set; }
        public int Order { get; set; }
        public List<TmdbGroupEpisode> Episodes { get; set; } = new List<TmdbGroupEpisode>();
    }

    public class TmdbGroupEpisode
    {
        [JsonPropertyName("show_id")]
        public int ShowId { get; set; }

        [JsonPropertyName("season_number")]
        public int SeasonNumber { get; set; }

        [JsonPropertyName("episode_number")]
        public int EpisodeNumber { get; set; }

        public int Order { get; set; }
    }

    internal class TmdbEpisodeGroupList
    {
        public List<TmdbEpisodeGroupSummary> Results { get; set; }
    }
}
