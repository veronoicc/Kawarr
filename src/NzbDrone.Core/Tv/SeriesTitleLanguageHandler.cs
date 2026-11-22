using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Configuration.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Tv.Events;

namespace NzbDrone.Core.Tv
{
    // Re-derives entry and episode display titles when the global title language changes, and an entry's title
    // when its title override changes, so the UI toggle and the override take effect without a refresh.
    public class SeriesTitleLanguageHandler : IHandle<ConfigSavedEvent>, IHandle<SeriesEditedEvent>
    {
        private readonly ISeriesRepository _seriesRepository;
        private readonly IEpisodeRepository _episodeRepository;
        private readonly IConfigService _configService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        // Unknown until the first config save: this handler may be resolved only after the language was already
        // changed, so the first pass compares real titles (cheap, writes only differences).
        private TitleLanguage? _appliedLanguage;

        public SeriesTitleLanguageHandler(ISeriesRepository seriesRepository,
                                          IEpisodeRepository episodeRepository,
                                          IConfigService configService,
                                          IEventAggregator eventAggregator,
                                          Logger logger)
        {
            _seriesRepository = seriesRepository;
            _episodeRepository = episodeRepository;
            _configService = configService;
            _eventAggregator = eventAggregator;
            _logger = logger;
        }

        public void Handle(ConfigSavedEvent message)
        {
            var language = _configService.TitleLanguage;

            if (language == _appliedLanguage)
            {
                return;
            }

            _appliedLanguage = language;

            foreach (var series in _seriesRepository.All())
            {
                var changed = RetitleSeries(series);

                if (RetitleEpisodes(series, language) || changed)
                {
                    _eventAggregator.PublishEvent(new SeriesUpdatedEvent(series));
                }
            }
        }

        public void Handle(SeriesEditedEvent message)
        {
            if (message.Series.MainTitleOverride != message.OldSeries.MainTitleOverride)
            {
                RetitleSeries(message.Series);
            }
        }

        private bool RetitleSeries(Series series)
        {
            try
            {
                var title = AniDbSeriesMapper.GetDisplayTitle(series, _configService.TitleLanguage);

                if (title == series.Title)
                {
                    return false;
                }

                series.Title = title;
                series.CleanTitle = title.CleanSeriesTitle();
                series.SortTitle = SeriesTitleNormalizer.Normalize(title, series.TvdbId);

                // Titles only: a full update here could overwrite concurrent user edits.
                _seriesRepository.SetFields(series, s => s.Title, s => s.CleanTitle, s => s.SortTitle);

                return true;
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to refresh the title of {0}", series);

                return false;
            }
        }

        private bool RetitleEpisodes(Series series, TitleLanguage language)
        {
            try
            {
                var changed = new List<Episode>();

                foreach (var episode in _episodeRepository.GetEpisodes(series.Id))
                {
                    var title = AniDbSeriesMapper.GetEpisodeDisplayTitle(episode, language);

                    if (title != episode.Title)
                    {
                        episode.Title = title;
                        changed.Add(episode);
                    }
                }

                if (changed.Any())
                {
                    _episodeRepository.SetFields(changed, e => e.Title);
                }

                return changed.Any();
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to refresh the episode titles of {0}", series);

                return false;
            }
        }
    }
}
