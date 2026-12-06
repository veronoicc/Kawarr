using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Core.ImportLists.ImportListItems;
using NzbDrone.Core.IndexerSearch;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.ImportLists
{
    public interface IImportListWatchedService
    {
        void ApplyToNewSeries(List<Series> newSeries);
        void SyncWatched();
    }

    public class WatchState
    {
        public WatchedHandlingType Handling { get; set; }
        public bool DryRun { get; set; }
        public int WatchedEpisodes { get; set; }
        public bool Finished => WatchedEpisodes == int.MaxValue;
        public int EpisodesAhead { get; set; }
        public int DeleteGraceDays { get; set; }
    }

    public class ImportListWatchedService : IImportListWatchedService
    {
        private readonly IImportListFactory _importListFactory;
        private readonly IImportListStatusService _importListStatusService;
        private readonly IImportListItemService _importListItemService;
        private readonly ISeriesService _seriesService;
        private readonly IEpisodeService _episodeService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IDeleteMediaFiles _deleteMediaFiles;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly Logger _logger;

        public ImportListWatchedService(IImportListFactory importListFactory,
            IImportListStatusService importListStatusService,
            IImportListItemService importListItemService,
            ISeriesService seriesService,
            IEpisodeService episodeService,
            IMediaFileService mediaFileService,
            IDeleteMediaFiles deleteMediaFiles,
            IManageCommandQueue commandQueueManager,
            Logger logger)
        {
            _importListFactory = importListFactory;
            _importListStatusService = importListStatusService;
            _importListItemService = importListItemService;
            _seriesService = seriesService;
            _episodeService = episodeService;
            _mediaFileService = mediaFileService;
            _deleteMediaFiles = deleteMediaFiles;
            _commandQueueManager = commandQueueManager;
            _logger = logger;
        }

        public static WatchState Resolve(
            int aniDbId,
            ICollection<int> malIds,
            ICollection<int> aniListIds,
            IEnumerable<ImportListItemInfo> items,
            IReadOnlyDictionary<int, ImportListDefinition> lists)
        {
            var holding = items
                .Where(i => lists.ContainsKey(i.ImportListId) &&
                            ((i.AniDbId > 0 && i.AniDbId == aniDbId) ||
                             (i.MalId > 0 && malIds != null && malIds.Contains(i.MalId)) ||
                             (i.AniListId > 0 && aniListIds != null && aniListIds.Contains(i.AniListId))))
                .ToList();

            if (holding.Count == 0)
            {
                return null;
            }

            var holdingLists = holding.Select(i => lists[i.ImportListId]).Distinct().ToList();

            // shortcut: AniList/MAL/Kitsu progress is assumed to number the mapped AniDB entry's regular episodes 1..N; upgrade with Anime-Lists episode offsets if mismatches show up
            var watched = holding.Min(i => i.AniDbId != aniDbId ? 0
                : lists[i.ImportListId].CountsAsFinished(i) ? int.MaxValue
                : Math.Max(0, i.WatchedEpisodes));

            return new WatchState
            {
                WatchedEpisodes = watched,
                Handling = holdingLists.Min(l => l.WatchedHandling),
                DryRun = holdingLists.Any(l => l.WatchedDryRun),
                EpisodesAhead = holdingLists.Any(l => l.EpisodesAhead <= 0) ? 0 : holdingLists.Max(l => l.EpisodesAhead),
                DeleteGraceDays = holdingLists.Max(l => Math.Max(0, l.WatchedDeleteGraceDays))
            };
        }

        public void ApplyToNewSeries(List<Series> newSeries)
        {
            var (lists, items) = Load();

            if (lists == null)
            {
                return;
            }

            foreach (var series in newSeries)
            {
                var matched = items.Where(i => i.AniDbId == series.AniDbId).ToList();
                var state = Resolve(series.AniDbId,
                    matched.Where(i => i.MalId > 0).Select(i => i.MalId).ToList(),
                    matched.Where(i => i.AniListId > 0).Select(i => i.AniListId).ToList(),
                    items,
                    lists);

                if (state == null || state.Handling == WatchedHandlingType.None || (state.WatchedEpisodes == 0 && state.EpisodesAhead == 0))
                {
                    continue;
                }

                if (state.DryRun)
                {
                    _logger.Info("[Dry run] {0}: would only monitor episodes after {1} watched", series, state.WatchedEpisodes);
                    continue;
                }

                series.AddOptions.WatchedEpisodes = state.WatchedEpisodes;
                series.AddOptions.EpisodesAhead = state.EpisodesAhead;
            }
        }

        public void SyncWatched()
        {
            var (lists, items) = Load();

            if (lists == null)
            {
                return;
            }

            var states = _seriesService.GetAllSeries()
                .Select(s => (Series: s, State: Resolve(s.AniDbId, s.MalIds, s.AniListIds, items, lists)))
                .Where(x => x.State != null && x.State.Handling != WatchedHandlingType.None)
                .ToList();

            if (states.Count == 0)
            {
                return;
            }

            var seriesIds = states.Select(x => x.Series.Id).ToList();
            var episodesBySeries = _episodeService.GetEpisodesBySeries(seriesIds).ToLookup(e => e.SeriesId);
            var filesBySeries = _mediaFileService.GetFilesBySeriesIds(seriesIds).ToLookup(f => f.SeriesId);
            var now = DateTime.UtcNow;

            foreach (var (series, state) in states)
            {
                try
                {
                    SyncSeries(series, state, episodesBySeries[series.Id].ToList(), filesBySeries[series.Id].ToList(), now);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "{0}: unable to apply watched episodes", series);
                }
            }
        }

        private void SyncSeries(Series series, WatchState state, List<Episode> episodes, List<EpisodeFile> files, DateTime now)
        {
            var watched = state.WatchedEpisodes;

            // a. monitoring (uses the previous WatchedAt)
            var (toUnmonitor, toMonitor) = WatchedProgress.Plan(series, episodes, watched, state.EpisodesAhead);

            if (toUnmonitor.Count > 0 || toMonitor.Count > 0)
            {
                if (state.DryRun)
                {
                    _logger.Info("[Dry run] {0}: would unmonitor {1} and monitor {2} episodes", series, toUnmonitor.Count, toMonitor.Count);
                }
                else
                {
                    if (toUnmonitor.Count > 0)
                    {
                        _episodeService.SetMonitored(toUnmonitor.Select(e => e.Id).ToList(), false);
                    }

                    if (toMonitor.Count > 0)
                    {
                        _episodeService.SetMonitored(toMonitor.Select(e => e.Id).ToList(), true);
                    }

                    toUnmonitor.ForEach(e => e.Monitored = false);
                    toMonitor.ForEach(e => e.Monitored = true);

                    _logger.Info("{0}: unmonitored {1} and monitored {2} episodes from watch progress", series, toUnmonitor.Count, toMonitor.Count);

                    var toSearch = toMonitor.Where(e => e.EpisodeFileId == 0).Select(e => e.Id).ToList();

                    if (toSearch.Count > 0)
                    {
                        _commandQueueManager.Push(new EpisodeSearchCommand(toSearch));
                    }
                }
            }

            // b. stamp WatchedAt
            var regular = episodes.Where(e => e.EpisodeType == AniDbEpisodeType.Regular).ToList();
            var changed = new List<Episode>();

            foreach (var episode in regular)
            {
                var isWatched = WatchedProgress.IsWatched(episode, watched);

                if (isWatched && episode.WatchedAt == null)
                {
                    episode.WatchedAt = now;
                    changed.Add(episode);
                }
                else if (!isWatched && episode.WatchedAt != null)
                {
                    episode.WatchedAt = null;
                    changed.Add(episode);
                }
            }

            if (changed.Count > 0)
            {
                _episodeService.UpdateWatchedAt(changed);
            }

            // c. remove the series
            var cutoff = now.AddDays(-state.DeleteGraceDays);

            if (state.Handling == WatchedHandlingType.DeleteFilesAndSeries && state.Finished && regular.All(e => e.WatchedAt <= cutoff))
            {
                if (state.DryRun)
                {
                    _logger.Info("[Dry run] {0}: would remove it and its files, watched on every list", series);
                }
                else
                {
                    _logger.Info("{0}: watched on every list, removing it and its files", series);
                    _seriesService.DeleteSeries(new List<int> { series.Id }, true, false);
                }

                return;
            }

            // d. delete files of watched episodes
            if (state.Handling < WatchedHandlingType.DeleteFiles)
            {
                return;
            }

            var deletable = regular.Where(e => e.WatchedAt <= cutoff).Select(e => e.Id).ToHashSet();
            var episodesByFile = episodes.ToLookup(e => e.EpisodeFileId);

            foreach (var file in files)
            {
                var linked = episodesByFile[file.Id].ToList();

                if (linked.Count == 0 || !linked.All(e => deletable.Contains(e.Id)))
                {
                    continue;
                }

                if (state.DryRun)
                {
                    _logger.Info("[Dry run] {0}: would delete watched episode file {1}", series, file.RelativePath);
                }
                else
                {
                    _logger.Info("{0}: deleting watched episode file {1}", series, file.RelativePath);
                    _deleteMediaFiles.DeleteEpisodeFile(series, file);
                }
            }
        }

        private (Dictionary<int, ImportListDefinition> Lists, List<ImportListItemInfo> Items) Load()
        {
            var lists = _importListFactory.All().Where(l => l.EnableAutomaticAdd).ToDictionary(l => l.Id);

            if (!lists.Values.Any(l => l.WatchedHandling != WatchedHandlingType.None))
            {
                return (null, null);
            }

            foreach (var list in lists.Values)
            {
                if (!HasSyncedSuccessfully(list.Id))
                {
                    _logger.Debug("Not syncing watched episodes, import list {0} has not synced successfully", list.Name);
                    return (null, null);
                }
            }

            return (lists, _importListItemService.GetAllForLists(lists.Keys.ToList()));
        }

        private bool HasSyncedSuccessfully(int listId)
        {
            var status = _importListStatusService.GetListStatus(listId);

            return !status.DisabledTill.HasValue && status.LastInfoSync.HasValue;
        }
    }
}
