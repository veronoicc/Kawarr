using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MetadataSource.Jikan
{
    public class RefreshFillerDataCommand : Command
    {
        public override bool SendUpdatesToClient => false;
    }

    public interface IFillerService
    {
        // Reason the last refresh failed for at least one entry, null when it fully succeeded.
        string LastUpdateError { get; }
    }

    // Weekly: flags filler/recap regular episodes from Jikan. Failures and missing fields leave existing flags untouched.
    public class FillerService : IFillerService, IExecute<RefreshFillerDataCommand>
    {
        private const int MaxPages = 50;

        private readonly IJikanClient _jikanClient;
        private readonly ISeriesService _seriesService;
        private readonly IEpisodeService _episodeService;
        private readonly IAnimeMappingService _mappingService;
        private readonly IEpisodeMonitoredService _episodeMonitoredService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        public FillerService(IJikanClient jikanClient,
                             ISeriesService seriesService,
                             IEpisodeService episodeService,
                             IAnimeMappingService mappingService,
                             IEpisodeMonitoredService episodeMonitoredService,
                             IEventAggregator eventAggregator,
                             Logger logger)
        {
            _jikanClient = jikanClient;
            _seriesService = seriesService;
            _episodeService = episodeService;
            _mappingService = mappingService;
            _episodeMonitoredService = episodeMonitoredService;
            _eventAggregator = eventAggregator;
            _logger = logger;
        }

        public string LastUpdateError { get; private set; }

        public void Execute(RefreshFillerDataCommand message)
        {
            string error = null;

            foreach (var series in _seriesService.GetAllSeries())
            {
                var malId = series.MalIds.FirstOrDefault();

                if (malId == 0)
                {
                    malId = _mappingService.FindByAniDbId(series.AniDbId)?.MalId ?? 0;
                }

                if (malId == 0)
                {
                    continue;
                }

                try
                {
                    Apply(series, GetFlags(malId));
                }
                catch (JikanException ex)
                {
                    _logger.Warn(ex, "Could not refresh filler data for {0}", series);
                    error = ex.Message;
                }
            }

            LastUpdateError = error;
            _eventAggregator.PublishEvent(new ReferenceDataUpdatedEvent());
        }

        private Dictionary<int, JikanEpisode> GetFlags(int malId)
        {
            var flags = new Dictionary<int, JikanEpisode>();
            var page = 1;
            JikanEpisodePage result;

            // ponytail: 50-page cap (~5000 episodes at Jikan's 100/page) guards against a pagination loop; raise if a real series exceeds it
            do
            {
                result = _jikanClient.GetEpisodes(malId, page++);

                foreach (var episode in result.Data)
                {
                    flags[episode.MalId] = episode;
                }
            }
            while (result.Pagination?.HasNextPage == true && page <= MaxPages);

            if (flags.Any() && flags.Values.All(f => f.Filler == null && f.Recap == null))
            {
                throw new JikanException("Jikan returned no filler or recap fields");
            }

            return flags;
        }

        private void Apply(Series series, Dictionary<int, JikanEpisode> flags)
        {
            var episodes = _episodeService.GetEpisodeBySeries(series.Id).Where(e => e.EpisodeType == AniDbEpisodeType.Regular).ToList();
            var changed = new List<Episode>();

            foreach (var episode in episodes.Where(e => flags.ContainsKey(e.EpisodeNumber)))
            {
                var flag = flags[episode.EpisodeNumber];
                var filler = flag.Filler ?? episode.IsFiller;
                var recap = flag.Recap ?? episode.IsRecap;

                if (episode.IsFiller != filler || episode.IsRecap != recap)
                {
                    episode.IsFiller = filler;
                    episode.IsRecap = recap;
                    changed.Add(episode);
                }
            }

            if (changed.Any())
            {
                _episodeService.UpdateFlags(changed);
                _episodeMonitoredService.UnmonitorSkipped(series, changed);
            }
        }
    }
}
