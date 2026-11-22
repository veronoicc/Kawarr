using System;
using NLog;
using NzbDrone.Core.MetadataSource.AniDb;

namespace NzbDrone.Core.Tv
{
    public interface ICheckIfSeriesShouldBeRefreshed
    {
        bool ShouldRefresh(Series series);
    }

    // AniDB data is refreshed when the cached XML is older than 24 h and the entry is airing or aired within 30 days; everything else weekly.
    public class ShouldRefreshSeries : ICheckIfSeriesShouldBeRefreshed
    {
        private static readonly TimeSpan AiringRefreshInterval = TimeSpan.FromHours(24);
        private static readonly TimeSpan IdleRefreshInterval = TimeSpan.FromDays(7);
        private static readonly TimeSpan RecentlyAiredWindow = TimeSpan.FromDays(30);

        private readonly IAniDbCacheRepository _aniDbCache;
        private readonly Logger _logger;

        public ShouldRefreshSeries(IAniDbCacheRepository aniDbCache, Logger logger)
        {
            _aniDbCache = aniDbCache;
            _logger = logger;
        }

        public bool ShouldRefresh(Series series)
        {
            try
            {
                var now = DateTime.UtcNow;

                if (series.LastInfoSync == null || series.LastInfoSync < now - IdleRefreshInterval)
                {
                    _logger.Trace("Series {0} last updated more than 7 days ago, should refresh.", series.Title);
                    return true;
                }

                var airing = series.Status == SeriesStatusType.Continuing || series.Status == SeriesStatusType.Upcoming;
                var airedRecently = series.LastAired.HasValue && series.LastAired.Value > now - RecentlyAiredWindow;

                if (!airing && !airedRecently)
                {
                    _logger.Trace("Series {0} ended long ago, should not be refreshed.", series.Title);
                    return false;
                }

                var cached = _aniDbCache.FindByAniDbId(series.AniDbId);

                if (cached == null || cached.FetchedAt < now - AiringRefreshInterval)
                {
                    _logger.Trace("AniDB data for series {0} is older than 24 hours, should refresh.", series.Title);
                    return true;
                }

                _logger.Trace("AniDB data for series {0} is fresh, should not be refreshed.", series.Title);
                return false;
            }
            catch (Exception e)
            {
                _logger.Error(e, "Unable to determine if series should refresh, will try to refresh.");
                return true;
            }
        }
    }
}
