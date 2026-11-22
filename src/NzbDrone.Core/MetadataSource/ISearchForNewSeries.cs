using System.Collections.Generic;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MetadataSource
{
    public interface ISearchForNewSeries
    {
        List<Series> SearchForNewSeries(string term);
        List<Series> SearchForNewSeriesByAniDbId(int aniDbId);
        List<Series> SearchForNewSeriesByImdbId(string imdbId);
        List<Series> SearchForNewSeriesByAniListId(int aniListId);
        List<Series> SearchForNewSeriesByTmdbId(int tmdbId);
        List<Series> SearchForNewSeriesByMyAnimeListId(int malId);
    }
}
