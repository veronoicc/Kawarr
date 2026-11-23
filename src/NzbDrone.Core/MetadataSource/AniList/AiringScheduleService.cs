using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NLog;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.MetadataSource.AnimeSchedule;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MetadataSource.AniList
{
    public class RefreshAiringScheduleCommand : Command
    {
        public override bool SendUpdatesToClient => false;
    }

    // Keeps JST air dates current from AniList's airing schedule (catches delays), then lets AnimeSchedule add stream/dub times.
    public class AiringScheduleService : IExecute<RefreshAiringScheduleCommand>
    {
        private static readonly TimeSpan DelayThreshold = TimeSpan.FromDays(1);

        private readonly IAniListClient _aniListClient;
        private readonly ISeriesService _seriesService;
        private readonly IEpisodeService _episodeService;
        private readonly IEpisodeAvailabilityService _availabilityService;
        private readonly IAnimeScheduleService _animeScheduleService;
        private readonly Logger _logger;

        public AiringScheduleService(IAniListClient aniListClient,
                                     ISeriesService seriesService,
                                     IEpisodeService episodeService,
                                     IEpisodeAvailabilityService availabilityService,
                                     IAnimeScheduleService animeScheduleService,
                                     Logger logger)
        {
            _aniListClient = aniListClient;
            _seriesService = seriesService;
            _episodeService = episodeService;
            _availabilityService = availabilityService;
            _animeScheduleService = animeScheduleService;
            _logger = logger;
        }

        public void Execute(RefreshAiringScheduleCommand message)
        {
            try
            {
                RefreshAniList();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Any AniList failure (HTTP, parse, ...) must not skip AnimeSchedule.
                _logger.Warn(ex, "Could not refresh the AniList airing schedule");
            }
            finally
            {
                _animeScheduleService.Refresh();
            }
        }

        private void RefreshAniList()
        {
            var airing = _seriesService.GetSeriesByStatus(SeriesStatusType.Continuing)
                                       .Concat(_seriesService.GetSeriesByStatus(SeriesStatusType.Upcoming))
                                       .Where(s => s.AniListIds.Any())
                                       .ToList();

            if (!airing.Any())
            {
                return;
            }

            // ≤ 50 ids per query is enforced by the client.
            var media = _aniListClient.GetMediaBatch(airing.SelectMany(s => s.AniListIds)).ToDictionary(m => m.Id);

            foreach (var series in airing)
            {
                var aniList = series.AniListIds.Select(id => media.GetValueOrDefault(id)).FirstOrDefault(m => m != null);

                if (aniList != null)
                {
                    Apply(series, aniList);
                }
            }
        }

        private void Apply(Series series, AniListMedia aniList)
        {
            var schedule = new List<AniListNextAiring>(aniList.AiringSchedule?.Nodes ?? new List<AniListNextAiring>());

            if (aniList.NextAiringEpisode != null)
            {
                schedule.Add(aniList.NextAiringEpisode);
            }

            if (!schedule.Any())
            {
                return;
            }

            var changed = new List<Episode>();

            foreach (var episode in _episodeService.GetEpisodeBySeries(series.Id).Where(e => e.EpisodeType == AniDbEpisodeType.Regular))
            {
                var node = schedule.FirstOrDefault(n => n.Episode == episode.EpisodeNumber);

                if (node == null)
                {
                    continue;
                }

                var airDate = DateTimeOffset.FromUnixTimeSeconds(node.AiringAt).UtcDateTime;

                if (airDate == episode.AirDateUtc)
                {
                    continue;
                }

                if (episode.AirDateUtc.HasValue && airDate - episode.AirDateUtc.Value >= DelayThreshold)
                {
                    episode.DelayedUntilUtc = airDate;
                }
                else if (episode.DelayedUntilUtc.HasValue && airDate <= episode.DelayedUntilUtc.Value)
                {
                    // Back on time, or earlier than the recorded delay.
                    episode.DelayedUntilUtc = null;
                }

                episode.AirDateUtc = airDate;
                episode.AirDate = TimeZoneInfo.ConvertTimeFromUtc(airDate, AniDbSeriesMapper.Jst).ToString(Episode.AIR_DATE_FORMAT, CultureInfo.InvariantCulture);
                changed.Add(episode);
            }

            if (changed.Any())
            {
                _availabilityService.Stamp(series, changed);
                _episodeService.UpdateMany(changed);
            }
        }
    }
}
