using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MediaFiles.Commands;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Events;
using NzbDrone.Core.WatchOrders.Events;

namespace NzbDrone.Core.WatchOrders
{
    public interface ISpecialsPlacementService
    {
        // Writes AiredBefore*/AiredAfter* of the franchise's output-season-0 episodes from the default watch order (Release order for the rest).
        // Only changed rows are written; the entries owning them are rescanned so their NFO files follow.
        void Recompute(int franchiseId);
    }

    public class SpecialsPlacementService : ISpecialsPlacementService,
                                            IHandle<WatchOrdersChangedEvent>,
                                            IHandle<EpisodeInfoRefreshedEvent>,
                                            IHandle<SeriesScannedEvent>,
                                            IHandle<SeriesDeletedEvent>
    {
        private readonly IWatchOrderService _watchOrderService;
        private readonly ISeriesRepository _seriesRepository;
        private readonly IEpisodeRepository _episodeRepository;
        private readonly INamingConfigService _namingConfigService;
        private readonly IConfigService _configService;
        private readonly IFranchiseRepository _franchiseRepository;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly Logger _logger;

        public SpecialsPlacementService(IWatchOrderService watchOrderService,
                                        ISeriesRepository seriesRepository,
                                        IEpisodeRepository episodeRepository,
                                        INamingConfigService namingConfigService,
                                        IConfigService configService,
                                        IFranchiseRepository franchiseRepository,
                                        IManageCommandQueue commandQueueManager,
                                        Logger logger)
        {
            _watchOrderService = watchOrderService;
            _seriesRepository = seriesRepository;
            _episodeRepository = episodeRepository;
            _namingConfigService = namingConfigService;
            _configService = configService;
            _franchiseRepository = franchiseRepository;
            _commandQueueManager = commandQueueManager;
            _logger = logger;
        }

        public void Recompute(int franchiseId)
        {
            var aniDbIds = (_seriesRepository.FindByFranchiseId(franchiseId) ?? new List<Series>()).ToDictionary(s => s.Id, s => s.AniDbId);

            if (!aniDbIds.Any())
            {
                return;
            }

            var config = _namingConfigService.GetConfig();
            var episodes = _episodeRepository.GetEpisodesBySeriesIds(aniDbIds.Keys.ToList());
            var byKey = new Dictionary<string, Episode>();

            foreach (var episode in episodes)
            {
                byKey.TryAdd(Key(aniDbIds[episode.SeriesId], episode), episode);
            }

            var seasonOf = episodes.ToDictionary(e => e.Id, e => FileNameBuilder.GetOutputNumber(e, config));
            var placed = Place(_watchOrderService.GetDefault(franchiseId), byKey, seasonOf);

            // Specials the default order does not list follow the Release order
            if (episodes.Any(e => seasonOf[e.Id].Season == 0 && !placed.ContainsKey(e.Id)))
            {
                var release = _watchOrderService.GetForFranchise(franchiseId).FirstOrDefault(o => o.Kind == WatchOrderKind.Release);

                foreach (var (id, placement) in Place(release, byKey, seasonOf))
                {
                    placed.TryAdd(id, placement);
                }
            }

            var changed = new List<Episode>();

            foreach (var episode in episodes)
            {
                var (after, beforeSeason, beforeEpisode) = placed.GetValueOrDefault(episode.Id);

                if (episode.AiredAfterSeasonNumber == after && episode.AiredBeforeSeasonNumber == beforeSeason && episode.AiredBeforeEpisodeNumber == beforeEpisode)
                {
                    continue;
                }

                episode.AiredAfterSeasonNumber = after;
                episode.AiredBeforeSeasonNumber = beforeSeason;
                episode.AiredBeforeEpisodeNumber = beforeEpisode;
                changed.Add(episode);
            }

            if (!changed.Any())
            {
                return;
            }

            _logger.Debug("Specials placement of franchise {0} changed for {1} episodes", franchiseId, changed.Count);
            _episodeRepository.SetFields(changed, e => e.AiredAfterSeasonNumber, e => e.AiredBeforeSeasonNumber, e => e.AiredBeforeEpisodeNumber);

            // The NFO files carry the placement; a recompute that changes nothing queues nothing, so this ends after one round
            Rescan(changed.Select(e => e.SeriesId).Distinct());
        }

        public void Handle(WatchOrdersChangedEvent message)
        {
            Recompute(message.FranchiseId);
        }

        public void Handle(EpisodeInfoRefreshedEvent message)
        {
            if (message.Series.FranchiseId <= 0)
            {
                return;
            }

            Recompute(message.Series.FranchiseId);

            // Entries joined/left the shared tvshow.nfo, or the root entry (which fills it) was refreshed: the owner rewrites it. Episodes exist by now.
            if (message.Added.Any() || message.Removed.Any() || _franchiseRepository.Find(message.Series.FranchiseId)?.RootAniDbId == message.Series.AniDbId)
            {
                QueueFolderOwner(message.Series);
            }
        }

        public void Handle(SeriesScannedEvent message)
        {
            if (message.Series.FranchiseId > 0)
            {
                Recompute(message.Series.FranchiseId);
            }
        }

        public void Handle(SeriesDeletedEvent message)
        {
            foreach (var series in message.Series)
            {
                QueueFolderOwner(series);
            }
        }

        // The shared tvshow.nfo lists every entry of the folder: when one joins or leaves, the owner (lowest id) rewrites it.
        private void QueueFolderOwner(Series series)
        {
            if (series.FranchiseId <= 0)
            {
                return;
            }

            var owner = (_seriesRepository.FindByFranchiseId(series.FranchiseId) ?? new List<Series>())
                        .Where(s => s.Format != AnimeFormat.Movie && s.Path.PathEquals(series.Path))
                        .OrderBy(s => s.Id)
                        .FirstOrDefault();

            if (owner != null && owner.Id != series.Id)
            {
                Rescan(new[] { owner.Id });
            }
        }

        private void Rescan(IEnumerable<int> seriesIds)
        {
            if (_configService.RescanAfterRefresh == RescanAfterRefreshType.Never)
            {
                return;
            }

            _commandQueueManager.PushMany(seriesIds.Select(id => new RescanSeriesCommand(id)).ToList());
        }

        // episodeId -> (after season, before season, before episode) for every output-season-0 episode the order lists
        private static Dictionary<int, (int? After, int? BeforeSeason, int? BeforeEpisode)> Place(WatchOrder order,
                                                                                                    Dictionary<string, Episode> byKey,
                                                                                                    Dictionary<int, (int Season, int Episode)> numbers)
        {
            var result = new Dictionary<int, (int? After, int? BeforeSeason, int? BeforeEpisode)>();
            var sequence = (order?.Items ?? new List<WatchOrderItem>()).OrderBy(i => i.Position)
                                                                      .Select(i => byKey.GetValueOrDefault(Key(i.AniDbId, i.AniDbEpisodeNumber)))
                                                                      .Where(e => e != null)
                                                                      .ToList();

            // Backwards: the regular episode that follows each position
            var next = new (int Season, int Episode)?[sequence.Count];
            (int Season, int Episode)? following = null;

            for (var i = sequence.Count - 1; i >= 0; i--)
            {
                next[i] = following;

                if (numbers[sequence[i].Id].Season >= 1)
                {
                    following = numbers[sequence[i].Id];
                }
            }

            int? lastRegularSeason = null;

            for (var i = 0; i < sequence.Count; i++)
            {
                var number = numbers[sequence[i].Id];

                if (number.Season >= 1)
                {
                    lastRegularSeason = number.Season;
                }
                else if (next[i] is { } target)
                {
                    result.TryAdd(sequence[i].Id, (null, target.Season, target.Episode));
                }
                else if (lastRegularSeason.HasValue)
                {
                    result.TryAdd(sequence[i].Id, (lastRegularSeason, null, null));
                }
            }

            return result;
        }

        private static string Key(int aniDbId, Episode episode)
        {
            return Key(aniDbId, episode.AniDbEpisodeNumber.IsNotNullOrWhiteSpace() ? episode.AniDbEpisodeNumber : episode.EpisodeNumber.ToString());
        }

        // Same addressing as WatchOrderItem: (aid, epno)
        private static string Key(int aniDbId, string epno)
        {
            return $"{aniDbId}:{epno.ToUpperInvariant()}";
        }
    }
}
