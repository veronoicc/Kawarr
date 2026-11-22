using System.Globalization;

namespace NzbDrone.Core.IndexerSearch.Definitions
{
    public class AnimeEpisodeSearchCriteria : SearchCriteriaBase
    {
        public int AbsoluteEpisodeNumber { get; set; }
        public decimal? FractionalNumber { get; set; }
        public int AniDbId { get; set; }
        public int AniDbEpisodeId { get; set; }
        public int EpisodeNumber { get; set; }
        public int SeasonNumber { get; set; }
        public bool IsSeasonSearch { get; set; }

        // Number used in text queries: the special's fractional number (e.g. 12.5) when set, else the zero-padded absolute number, else none.
        public string EpisodeText => FractionalNumber.HasValue
            ? FractionalNumber.Value.ToString("0.0#", CultureInfo.InvariantCulture)
            : AbsoluteEpisodeNumber > 0 ? AbsoluteEpisodeNumber.ToString("00", CultureInfo.InvariantCulture) : null;

        public override string ToString()
        {
            return $"[{Series.Title} : S{SeasonNumber:00}E{EpisodeNumber:00} ({AbsoluteEpisodeNumber:00})]";
        }
    }
}
