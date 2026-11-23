using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NLog;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MetadataSource.AnimeSchedule
{
    public interface IAnimeScheduleService
    {
        void Refresh();
    }

    // Stream (sub) and dub times and delays for airing entries; runs only with an AnimeSchedule token.
    public class AnimeScheduleService : IAnimeScheduleService
    {
        private readonly IAnimeScheduleClient _client;
        private readonly ISeriesService _seriesService;
        private readonly ISeriesRepository _seriesRepository;
        private readonly IEpisodeService _episodeService;
        private readonly IEpisodeAvailabilityService _availabilityService;
        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public AnimeScheduleService(IAnimeScheduleClient client,
                                    ISeriesService seriesService,
                                    ISeriesRepository seriesRepository,
                                    IEpisodeService episodeService,
                                    IEpisodeAvailabilityService availabilityService,
                                    IConfigService configService,
                                    Logger logger)
        {
            _client = client;
            _seriesService = seriesService;
            _seriesRepository = seriesRepository;
            _episodeService = episodeService;
            _availabilityService = availabilityService;
            _configService = configService;
            _logger = logger;
        }

        public void Refresh()
        {
            if (string.IsNullOrWhiteSpace(_configService.AnimeScheduleToken))
            {
                return;
            }

            var airing = _seriesService.GetSeriesByStatus(SeriesStatusType.Continuing)
                                       .Concat(_seriesService.GetSeriesByStatus(SeriesStatusType.Upcoming))
                                       .ToList();

            try
            {
                foreach (var series in airing.Where(s => string.IsNullOrEmpty(s.AnimeScheduleRoute)))
                {
                    series.AnimeScheduleRoute = _client.FindRoute(series.AniDbId);

                    if (series.AnimeScheduleRoute != null)
                    {
                        _seriesRepository.SetFields(series, s => s.AnimeScheduleRoute);
                    }
                }

                var routed = airing.Where(s => !string.IsNullOrEmpty(s.AnimeScheduleRoute)).ToList();

                if (!routed.Any())
                {
                    return;
                }

                var sub = new List<AnimeScheduleTimetableEntry>();
                var dub = new List<AnimeScheduleTimetableEntry>();

                // This and next ISO week.
                foreach (var day in new[] { DateTime.UtcNow, DateTime.UtcNow.AddDays(7) })
                {
                    var year = ISOWeek.GetYear(day);
                    var week = ISOWeek.GetWeekOfYear(day);

                    sub.AddRange(_client.GetTimetable("sub", year, week));
                    dub.AddRange(_client.GetTimetable("dub", year, week));
                }

                foreach (var series in routed)
                {
                    Apply(series, sub, dub);
                }
            }
            catch (AnimeScheduleException ex)
            {
                _logger.Warn(ex, "Could not refresh AnimeSchedule data");
            }
        }

        private void Apply(Series series, List<AnimeScheduleTimetableEntry> sub, List<AnimeScheduleTimetableEntry> dub)
        {
            var subEntries = sub.Where(e => e.Route == series.AnimeScheduleRoute).ToList();
            var dubEntries = dub.Where(e => e.Route == series.AnimeScheduleRoute).ToList();

            if (!subEntries.Any() && !dubEntries.Any())
            {
                return;
            }

            var episodes = _episodeService.GetEpisodeBySeries(series.Id).Where(e => e.EpisodeType == AniDbEpisodeType.Regular).ToList();
            var changed = new List<Episode>();

            foreach (var episode in episodes)
            {
                var before = (episode.StreamAirDateUtc, episode.DubAirDateUtc, episode.DelayedUntilUtc);

                foreach (var entry in subEntries.Where(e => e.EpisodeNumber == episode.EpisodeNumber && e.EpisodeDate.HasValue))
                {
                    episode.StreamAirDateUtc = entry.EpisodeDate;

                    if (IsDelayed(entry))
                    {
                        episode.DelayedUntilUtc = entry.DelayedUntil;
                    }
                }

                foreach (var entry in dubEntries.Where(e => e.EpisodeNumber == episode.EpisodeNumber && e.EpisodeDate.HasValue))
                {
                    episode.DubAirDateUtc = entry.EpisodeDate;
                }

                if (before != (episode.StreamAirDateUtc, episode.DubAirDateUtc, episode.DelayedUntilUtc))
                {
                    changed.Add(episode);
                }
            }

            if (changed.Any())
            {
                _availabilityService.Stamp(series, changed);
                _episodeService.UpdateMany(changed);
            }
        }

        private static bool IsDelayed(AnimeScheduleTimetableEntry entry)
        {
            // 0001-01-01 is AnimeSchedule's "no delay".
            return entry.DelayedUntil.HasValue &&
                   entry.DelayedUntil.Value.Year > 2000 &&
                   string.Equals(entry.AiringStatus, "delayed-air", StringComparison.OrdinalIgnoreCase);
        }
    }
}
