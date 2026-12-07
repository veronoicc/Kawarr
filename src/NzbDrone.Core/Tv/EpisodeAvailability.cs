using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Configuration.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Tv.Events;

namespace NzbDrone.Core.Tv
{
    public static class EpisodeAvailability
    {
        // When an episode can be expected to exist for the entry's audio preference.
        // Dub entries: dub time, else stream time, else JST broadcast; everyone else: stream time, else JST broadcast plus the streaming delay.
        // A delay that is still later than that (DelayedUntilUtc) pushes availability out to it.
        public static DateTime? GetAvailableAtUtc(Episode episode, Series series, int streamingDelayMinutes)
        {
            var available = series.AudioPreference == AudioPreference.Dub
                ? episode.DubAirDateUtc ?? episode.StreamAirDateUtc ?? episode.AirDateUtc
                : episode.StreamAirDateUtc ?? episode.AirDateUtc?.AddMinutes(streamingDelayMinutes);

            return episode.DelayedUntilUtc.HasValue && (!available.HasValue || episode.DelayedUntilUtc.Value > available.Value)
                ? episode.DelayedUntilUtc
                : available;
        }

        // SQL for "this episode has aired" over the Episodes and Series tables. Regular episodes with no air date at all count
        // as aired once the series has Ended (AniDB never dates them) and are monitored; otherwise they are unaired.
        // Specials stay unaired: AniDB often leaves them undated because they were never released.
        // availableCondition is the aired test for dated episodes.
        public static string AiredSql(string availableCondition, string trueIndicator)
        {
            return $"(CASE WHEN \"Episodes\".\"AvailableAtUtc\" IS NULL THEN (\"Series\".\"Status\" = {(int)SeriesStatusType.Ended} AND \"Episodes\".\"Monitored\" = {trueIndicator} AND \"Episodes\".\"EpisodeType\" = {(int)AniDbEpisodeType.Regular}) ELSE ({availableCondition}) END)";
        }

        // C# twin of AiredSql for the search paths. Dated episodes keep their broadcast-date test; episodes AniDB never dated
        // use the schedule time (AnimeSchedule stream/dub/delay) when there is one, otherwise the undated rule of AiredSql.
        public static bool HasAired(Episode episode, Series series, DateTime now)
        {
            var airDate = episode.AirDateUtc ?? episode.AvailableAtUtc;

            if (airDate.HasValue)
            {
                return airDate.Value < now;
            }

            return series.Status == SeriesStatusType.Ended
                   && episode.Monitored
                   && episode.EpisodeType == AniDbEpisodeType.Regular;
        }

        // Like HasAired, but dated episodes count from a day before they air (season packs and batch searches).
        public static bool HasAiredOrAirsSoon(Episode episode, Series series, DateTime now)
        {
            var airDate = episode.AirDateUtc ?? episode.AvailableAtUtc;

            return airDate.HasValue ? airDate.Value <= now.AddHours(24) : HasAired(episode, series, now);
        }
    }

    public interface IEpisodeAvailabilityService
    {
        // Sets AvailableAtUtc in memory; the caller persists the episodes.
        void Stamp(Series series, IEnumerable<Episode> episodes);
    }

    // AvailableAtUtc is a stored column (SQL filters on it), so it is kept in sync here: callers stamp before saving and
    // this handler re-stamps when an input that is not on the episode changes (entry audio preference, streaming delay).
    public class EpisodeAvailabilityService : IEpisodeAvailabilityService, IHandle<ConfigSavedEvent>, IHandle<SeriesEditedEvent>
    {
        private readonly ISeriesRepository _seriesRepository;
        private readonly IEpisodeRepository _episodeRepository;
        private readonly IConfigService _configService;

        // Unknown until the first config save, so the first pass compares real values (writes only differences).
        private int? _appliedDelay;

        public EpisodeAvailabilityService(ISeriesRepository seriesRepository, IEpisodeRepository episodeRepository, IConfigService configService)
        {
            _seriesRepository = seriesRepository;
            _episodeRepository = episodeRepository;
            _configService = configService;
        }

        public void Stamp(Series series, IEnumerable<Episode> episodes)
        {
            var delay = _configService.StreamingDelayMinutes;

            foreach (var episode in episodes)
            {
                episode.AvailableAtUtc = EpisodeAvailability.GetAvailableAtUtc(episode, series, delay);
            }
        }

        public void Handle(ConfigSavedEvent message)
        {
            var delay = _configService.StreamingDelayMinutes;

            if (delay == _appliedDelay)
            {
                return;
            }

            _appliedDelay = delay;

            foreach (var series in _seriesRepository.All())
            {
                Restamp(series);
            }
        }

        public void Handle(SeriesEditedEvent message)
        {
            if (message.Series.AudioPreference != message.OldSeries.AudioPreference)
            {
                Restamp(message.Series);
            }
        }

        private void Restamp(Series series)
        {
            var episodes = _episodeRepository.GetEpisodes(series.Id);
            var changed = new List<Episode>();
            var delay = _configService.StreamingDelayMinutes;

            foreach (var episode in episodes)
            {
                var available = EpisodeAvailability.GetAvailableAtUtc(episode, series, delay);

                if (available != episode.AvailableAtUtc)
                {
                    episode.AvailableAtUtc = available;
                    changed.Add(episode);
                }
            }

            if (changed.Any())
            {
                _episodeRepository.SetFields(changed, e => e.AvailableAtUtc);
            }
        }
    }
}
