using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Events;

namespace NzbDrone.Core.Franchises
{
    // Adds not-yet-added relatives of an entry per its franchise's MonitorNewEntries policy (spec 6.4).
    // Uses only relation rows and cached AniDB XML written by the franchise walk: the sole network cost is the one
    // paced AniDB fetch AddSeriesService does for each added entry. Each pass looks at the relations of the updated
    // entry only; an added entry's own refresh raises its own SeriesUpdatedEvent, so chains grow one hop per refresh
    // and every aid is added at most once (library membership is re-checked under the lock).
    public class FranchiseAutoAddService : IHandleAsync<SeriesUpdatedEvent>
    {
        private static readonly object AddLock = new object();

        private static readonly HashSet<AnimeRelationType> MembershipRelations = new HashSet<AnimeRelationType>
        {
            AnimeRelationType.Sequel,
            AnimeRelationType.Prequel,
            AnimeRelationType.SideStory,
            AnimeRelationType.ParentStory,
            AnimeRelationType.Summary,
            AnimeRelationType.FullStory,
            AnimeRelationType.AlternativeVersion
        };

        private static readonly HashSet<AnimeRelationType> MovieRelations = new HashSet<AnimeRelationType>
        {
            AnimeRelationType.Sequel,
            AnimeRelationType.Prequel,
            AnimeRelationType.SideStory,
            AnimeRelationType.ParentStory
        };

        private static readonly HashSet<AnimeFormat> MainStoryFormats = new HashSet<AnimeFormat> { AnimeFormat.TvSeries, AnimeFormat.TvShort, AnimeFormat.Ona };

        private readonly IFranchiseService _franchiseService;
        private readonly ISeriesService _seriesService;
        private readonly IAnimeRelationRepository _relationRepository;
        private readonly IAniDbCacheRepository _aniDbCache;
        private readonly IAddSeriesService _addSeriesService;
        private readonly IRootFolderService _rootFolderService;
        private readonly Logger _logger;

        public FranchiseAutoAddService(IFranchiseService franchiseService,
                                       ISeriesService seriesService,
                                       IAnimeRelationRepository relationRepository,
                                       IAniDbCacheRepository aniDbCache,
                                       IAddSeriesService addSeriesService,
                                       IRootFolderService rootFolderService,
                                       Logger logger)
        {
            _franchiseService = franchiseService;
            _seriesService = seriesService;
            _relationRepository = relationRepository;
            _aniDbCache = aniDbCache;
            _addSeriesService = addSeriesService;
            _rootFolderService = rootFolderService;
            _logger = logger;
        }

        public void HandleAsync(SeriesUpdatedEvent message)
        {
            var entry = message.Series;

            // Only metadata refreshes look for new relatives; title re-derivation and similar updates do not.
            if (!message.Refreshed || entry == null || entry.FranchiseId <= 0)
            {
                return;
            }

            try
            {
                lock (AddLock)
                {
                    AutoAdd(entry);
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to auto-add related entries of {0}", entry);
            }
        }

        private void AutoAdd(Series entry)
        {
            var franchise = _franchiseService.Get(entry.FranchiseId);

            if (franchise.MonitorNewEntries == MonitorNewEntriesType.None)
            {
                return;
            }

            var existing = _seriesService.AllSeriesAniDbIds().Values.ToHashSet();
            var trackedSince = _seriesService.FindByFranchiseId(franchise.Id)
                                             .Select(s => s.Added)
                                             .DefaultIfEmpty(DateTime.UtcNow)
                                             .Min();

            bool? onChain = null;

            bool SourceOnMainChain()
            {
                onChain ??= _franchiseService.GetMainStoryChain(franchise.Id)?.Any(c => c.AniDbId == entry.AniDbId) == true;
                return onChain.Value;
            }

            foreach (var relation in _relationRepository.FindByAniDbId(entry.AniDbId))
            {
                var targetId = relation.RelatedAniDbId;

                if (!MembershipRelations.Contains(relation.RelationType) || existing.Contains(targetId))
                {
                    continue;
                }

                var cached = _aniDbCache.FindByAniDbId(targetId);

                if (cached == null)
                {
                    _logger.Debug("Not auto-adding AniDB {0} related to {1}: no cached AniDB data", targetId, entry);
                    continue;
                }

                var target = AniDbAnimeParser.Parse(cached.GetXml());
                var format = AniDbSeriesMapper.MapFormat(target.Type, null);

                if (!ShouldAdd(franchise.MonitorNewEntries, relation.RelationType, format, target.StartDate, trackedSince, SourceOnMainChain))
                {
                    continue;
                }

                try
                {
                    _logger.Info("Auto-adding AniDB {0} ({1}) related to {2}", targetId, relation.RelationType, entry);

                    _addSeriesService.AddSeries(CreateSeries(franchise, entry, targetId, target.StartDate));
                    existing.Add(targetId);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Unable to auto-add AniDB {0} related to {1}", targetId, entry);
                }
            }
        }

        // NewCoursOnly: a sequel counts as new when it has no start date yet, has not aired, or first airs after the user
        // started tracking the franchise (earliest in-library Added), so old back-catalogue sequels are never pulled in.
        private static bool ShouldAdd(MonitorNewEntriesType policy, AnimeRelationType relation, AnimeFormat format, DateTime? start, DateTime trackedSince, Func<bool> sourceOnMainChain)
        {
            switch (policy)
            {
                case MonitorNewEntriesType.NewCoursOnly:
                    return relation == AnimeRelationType.Sequel && (!start.HasValue || start.Value > DateTime.UtcNow || start.Value > trackedSince);

                case MonitorNewEntriesType.MainStory:
                    return (MainStoryFormats.Contains(format) && relation is AnimeRelationType.Sequel or AnimeRelationType.Prequel && sourceOnMainChain()) ||
                           (format == AnimeFormat.Movie && MovieRelations.Contains(relation));

                case MonitorNewEntriesType.Everything:
                    return true;

                default:
                    return false;
            }
        }

        // Unaired (or undated) entries are monitored fully; already aired ones only for future episodes.
        private Series CreateSeries(Franchise franchise, Series source, int aniDbId, DateTime? start)
        {
            var unaired = !start.HasValue || start.Value > DateTime.UtcNow;

            return new Series
            {
                AniDbId = aniDbId,
                QualityProfileId = franchise.QualityProfileId,
                RootFolderPath = string.IsNullOrWhiteSpace(franchise.RootFolderPath) ? _rootFolderService.GetBestRootFolderPath(source.Path) : franchise.RootFolderPath,
                SeasonFolder = source.SeasonFolder,
                Monitored = true,
                MonitorNewItems = source.MonitorNewItems,
                Tags = new HashSet<int>(franchise.Tags ?? new HashSet<int>()),
                Language = source.Language,
                AddOptions = new AddSeriesOptions
                {
                    Monitor = unaired ? MonitorTypes.All : MonitorTypes.Future
                }
            };
        }
    }
}
