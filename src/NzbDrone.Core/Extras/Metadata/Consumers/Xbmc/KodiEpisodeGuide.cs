using System.Text.Json.Serialization;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Extras.Metadata.Consumers.Xbmc
{
    public class KodiEpisodeGuide
    {
        [JsonPropertyName("tvdb")]
        public string Tvdb { get; set; }

        [JsonPropertyName("tmdb")]
        public string Tmdb { get; set; }

        [JsonPropertyName("imdb")]
        public string Imdb { get; set; }

        public KodiEpisodeGuide()
        {
        }

        public KodiEpisodeGuide(Series series)
        {
            Tvdb = series.TvdbId.ToString();
            Tmdb = series.TmdbId > 0 ? series.TmdbId.ToString() : null;
            Imdb = series.ImdbId;
        }
    }
}
