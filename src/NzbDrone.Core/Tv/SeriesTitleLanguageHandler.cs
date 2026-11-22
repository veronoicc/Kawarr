using System;
using NLog;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Configuration.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Tv.Events;

namespace NzbDrone.Core.Tv
{
    // Re-derives an entry's display title when the global title language or the entry's title override changes,
    // so the UI toggle and the override take effect without a refresh.
    public class SeriesTitleLanguageHandler : IHandle<ConfigSavedEvent>, IHandle<SeriesEditedEvent>
    {
        private readonly ISeriesRepository _seriesRepository;
        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public SeriesTitleLanguageHandler(ISeriesRepository seriesRepository, IConfigService configService, Logger logger)
        {
            _seriesRepository = seriesRepository;
            _configService = configService;
            _logger = logger;
        }

        public void Handle(ConfigSavedEvent message)
        {
            foreach (var series in _seriesRepository.All())
            {
                Retitle(series);
            }
        }

        public void Handle(SeriesEditedEvent message)
        {
            if (message.Series.MainTitleOverride != message.OldSeries.MainTitleOverride)
            {
                Retitle(message.Series);
            }
        }

        private void Retitle(Series series)
        {
            try
            {
                var title = AniDbSeriesMapper.GetDisplayTitle(series, _configService.TitleLanguage);

                if (title == series.Title)
                {
                    return;
                }

                series.Title = title;
                series.CleanTitle = title.CleanSeriesTitle();
                series.SortTitle = SeriesTitleNormalizer.Normalize(title, series.TvdbId);

                // Titles only: a full update here could overwrite concurrent user edits.
                _seriesRepository.SetFields(series, s => s.Title, s => s.CleanTitle, s => s.SortTitle);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to refresh the title of {0}", series);
            }
        }
    }
}
