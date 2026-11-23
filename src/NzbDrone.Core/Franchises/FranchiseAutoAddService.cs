using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.AniDb;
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
        private readonly Logger _logger;

        public FranchiseAutoAddService(IFranchiseService franchiseService,
                                       ISeriesService seriesService,
                                       IAnimeRelationRepository relationRepository,
                                       IAniDbCacheRepository aniDbCache,
                                       IAddSeriesService addSeriesService,
                                       Logger logger)
        {
            _franchiseService = franchiseService;
            _seriesService = seriesService;
            _relationRepository = relationRepository;
            _aniDbCache = aniDbCache;
            _addSeriesService = addSeriesService;
            _logger = logger;
        }

        public void HandleAsync(SeriesUpdatedEvent message)
        {
            var entry = message.Series;

            if (entry == null || entry.FranchiseId <= 0)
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
            var lastStart = _seriesService.FindByFranchiseId(franchise.Id)
                                          .Where(s => s.FirstAired.HasValue)
                                          .Select(s => s.FirstAired.Value)
                                          .DefaultIfEmpty(DateTime.MinValue)
                                          .Max();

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

                if (!ShouldAdd(franchise.MonitorNewEntries, relation.RelationType, format, target.StartDate, lastStart))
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

        private static bool ShouldAdd(MonitorNewEntriesType policy, AnimeRelationType relation, AnimeFormat format, DateTime? start, DateTime lastStart)
        {
            switch (policy)
            {
                case MonitorNewEntriesType.NewCoursOnly:
                    return relation == AnimeRelationType.Sequel && (!start.HasValue || start.Value > lastStart);

                case MonitorNewEntriesType.MainStory:
                    return (MainStoryFormats.Contains(format) && relation is AnimeRelationType.Sequel or AnimeRelationType.Prequel) ||
                           (format == AnimeFormat.Movie && MovieRelations.Contains(relation));

                case MonitorNewEntriesType.Everything:
                    return true;

                default:
                    return false;
            }
        }

        // Unaired (or undated) entries are monitored fully; already aired ones only for future episodes.
        private static Series CreateSeries(Franchise franchise, Series source, int aniDbId, DateTime? start)
        {
            var unaired = !start.HasValue || start.Value > DateTime.UtcNow;

            return new Series
            {
                AniDbId = aniDbId,
                QualityProfileId = franchise.QualityProfileId,
                RootFolderPath = string.IsNullOrWhiteSpace(franchise.RootFolderPath) ? source.RootFolderPath : franchise.RootFolderPath,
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
