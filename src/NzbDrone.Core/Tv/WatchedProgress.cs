using System.Collections.Generic;
using System.Linq;

namespace NzbDrone.Core.Tv
{
    public static class WatchedProgress
    {
        public static bool IsWatched(Episode episode, int watchedEpisodes)
        {
            return episode.EpisodeType == AniDbEpisodeType.Regular && episode.EpisodeNumber <= watchedEpisodes;
        }

        // Only regular episodes are planned. With a window (episodesAhead > 0) it owns monitoring after the progress.
        public static (List<Episode> ToUnmonitor, List<Episode> ToMonitor) Plan(Series series, IEnumerable<Episode> episodes, int watchedEpisodes, int episodesAhead)
        {
            var regular = episodes.Where(e => e.EpisodeType == AniDbEpisodeType.Regular).ToList();

            bool InWindow(Episode e) => e.EpisodeNumber > watchedEpisodes && (episodesAhead == 0 || e.EpisodeNumber <= (long)watchedEpisodes + episodesAhead);
            bool Skipped(Episode e) => (series.SkipFiller && e.IsFiller) || (series.SkipRecap && e.IsRecap);

            var toUnmonitor = regular.Where(e => e.Monitored && (e.EpisodeNumber <= watchedEpisodes || (episodesAhead > 0 && !InWindow(e)))).ToList();
            var toMonitor = regular.Where(e => !e.Monitored && series.Monitored && !Skipped(e) && InWindow(e) && (episodesAhead > 0 || e.WatchedAt != null)).ToList();

            return (toUnmonitor, toMonitor);
        }
    }
}
