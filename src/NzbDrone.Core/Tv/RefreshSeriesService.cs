using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Tv.Commands;
using NzbDrone.Core.Tv.Events;

namespace NzbDrone.Core.Tv
{
    public class RefreshSeriesService : IExecute<RefreshSeriesCommand>
    {
        private readonly IProvideSeriesInfo _seriesInfo;
        private readonly ISeriesService _seriesService;
        private readonly IRefreshEpisodeService _refreshEpisodeService;
        private readonly IFranchiseService _franchiseService;
        private readonly IEventAggregator _eventAggregator;
        private readonly IDiskScanService _diskScanService;
        private readonly ICheckIfSeriesShouldBeRefreshed _checkIfSeriesShouldBeRefreshed;
        private readonly IConfigService _configService;
        private readonly ICommandResultReporter _commandResultReporter;
        private readonly IAbsoluteNumberingService _absoluteNumberingService;
        private readonly IArcService _arcService;
        private readonly Logger _logger;

        public RefreshSeriesService(IProvideSeriesInfo seriesInfo,
                                    ISeriesService seriesService,
                                    IRefreshEpisodeService refreshEpisodeService,
                                    IFranchiseService franchiseService,
                                    IEventAggregator eventAggregator,
                                    IDiskScanService diskScanService,
                                    ICheckIfSeriesShouldBeRefreshed checkIfSeriesShouldBeRefreshed,
                                    IConfigService configService,
                                    ICommandResultReporter commandResultReporter,
                                    IAbsoluteNumberingService absoluteNumberingService,
                                    IArcService arcService,
                                    Logger logger)
        {
            _seriesInfo = seriesInfo;
            _seriesService = seriesService;
            _refreshEpisodeService = refreshEpisodeService;
            _franchiseService = franchiseService;
            _eventAggregator = eventAggregator;
            _diskScanService = diskScanService;
            _checkIfSeriesShouldBeRefreshed = checkIfSeriesShouldBeRefreshed;
            _configService = configService;
            _commandResultReporter = commandResultReporter;
            _absoluteNumberingService = absoluteNumberingService;
            _arcService = arcService;
            _logger = logger;
        }

        // Heals incomplete franchises (relatives that were unreachable earlier) and picks up merges; a failure must not fail the refresh.
        private void RecomputeFranchise(Series series)
        {
            try
            {
                if (series.FranchiseId > 0)
                {
                    _franchiseService.Recompute(series.FranchiseId);
                }
                else
                {
                    _franchiseService.GetOrCreateForSeries(series);
                }

                // Recompute may have merged franchises; keep this instance in sync so later saves don't restore a deleted id.
                series.FranchiseId = _seriesService.GetSeries(series.Id)?.FranchiseId ?? series.FranchiseId;

                if (series.FranchiseId > 0)
                {
                    _absoluteNumberingService.Recompute(series.FranchiseId);
                    series.AbsoluteOffset = _seriesService.GetSeries(series.Id)?.AbsoluteOffset ?? series.AbsoluteOffset;
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Couldn't recompute the franchise of {0}", series);
            }
        }

        // Arcs may need TMDB; a failure must not fail the refresh.
        private void RecomputeArcs(Series series)
        {
            try
            {
                _arcService.Recompute(series.Id);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Couldn't recompute the arcs of {0}", series);
            }
        }

        private Series RefreshSeriesInfo(int seriesId)
        {
            // Get the series before updating, that way any changes made to the series after the refresh started,
            // but before this series was refreshed won't be lost.
            var series = _seriesService.GetSeries(seriesId);

            _logger.ProgressInfo("Updating {0}", series.Title);

            Series seriesInfo;
            List<Episode> episodes;

            try
            {
                var tuple = _seriesInfo.GetSeriesInfo(series.AniDbId);
                seriesInfo = tuple.Item1;
                episodes = tuple.Item2;
            }
            catch (SeriesNotFoundException)
            {
                if (series.Status != SeriesStatusType.Deleted)
                {
                    series.Status = SeriesStatusType.Deleted;
                    _seriesService.UpdateSeries(series, publishUpdatedEvent: false);
                    _logger.Debug("Series marked as deleted on AniDB for {0}", series.Title);
                    _eventAggregator.PublishEvent(new SeriesUpdatedEvent(series));
                }

                throw;
            }

            series.TvdbId = seriesInfo.TvdbId;
            series.TmdbId = seriesInfo.TmdbId;
            series.ImdbId = seriesInfo.ImdbId;
            series.MalIds = seriesInfo.MalIds;
            series.AniListIds = seriesInfo.AniListIds;

            // The display title honours MainTitleOverride and the global title language.
            series.Titles = seriesInfo.Titles;
            series.TitleRomaji = seriesInfo.TitleRomaji;
            series.TitleEnglish = seriesInfo.TitleEnglish;
            series.TitleNative = seriesInfo.TitleNative;
            series.Title = AniDbSeriesMapper.GetDisplayTitle(series, _configService.TitleLanguage);
            series.CleanTitle = series.Title.CleanSeriesTitle();
            series.SortTitle = SeriesTitleNormalizer.Normalize(series.Title, series.TvdbId);
            series.TitleSlug = seriesInfo.TitleSlug;
            series.OriginalTitle = seriesInfo.OriginalTitle;
            series.CleanOriginalTitle = seriesInfo.CleanOriginalTitle;

            series.Year = seriesInfo.Year;
            series.Overview = seriesInfo.Overview;
            series.OriginalLanguage = seriesInfo.OriginalLanguage;
            series.Status = seriesInfo.Status;
            series.LastInfoSync = DateTime.UtcNow;
            series.Runtime = seriesInfo.Runtime;
            series.Images = seriesInfo.Images;
            series.FirstAired = seriesInfo.FirstAired;
            series.LastAired = seriesInfo.LastAired;
            series.Ratings = seriesInfo.Ratings;
            series.Genres = seriesInfo.Genres;
            series.Format = seriesInfo.Format;
            series.EpisodeCount = seriesInfo.EpisodeCount;
            series.IsAdult = seriesInfo.IsAdult;
            series.Studios = seriesInfo.Studios;

            // AniList-derived values stay when AniList was unreachable during this refresh.
            series.SeasonYear = seriesInfo.SeasonYear ?? series.SeasonYear;
            series.SourceMaterial = seriesInfo.SourceMaterial ?? series.SourceMaterial;
            series.BroadcastDay = seriesInfo.BroadcastDay ?? series.BroadcastDay;
            series.BroadcastTimeJst = seriesInfo.BroadcastTimeJst ?? series.BroadcastTimeJst;
            series.AnimeSeason = seriesInfo.AnimeSeason != AnimeSeason.Unknown ? seriesInfo.AnimeSeason : series.AnimeSeason;

            try
            {
                series.Path = new DirectoryInfo(series.Path).FullName;
                series.Path = series.Path.GetActualCasing();
            }
            catch (Exception e)
            {
                _logger.Warn(e, "Couldn't update series path for " + series.Path);
            }

            series.Seasons = UpdateSeasons(series, seriesInfo);

            _seriesService.UpdateSeries(series, publishUpdatedEvent: false);
            _refreshEpisodeService.RefreshEpisodeInfo(series, episodes);

            RecomputeFranchise(series);
            RecomputeArcs(series);

            _logger.Debug("Finished series refresh for {0}", series.Title);
            _eventAggregator.PublishEvent(new SeriesUpdatedEvent(series, true));

            return series;
        }

        private List<Season> UpdateSeasons(Series series, Series seriesInfo)
        {
            var seasons = seriesInfo.Seasons.DistinctBy(s => s.SeasonNumber).ToList();

            foreach (var season in seasons)
            {
                var existingSeason = series.Seasons.FirstOrDefault(s => s.SeasonNumber == season.SeasonNumber);

                if (existingSeason == null)
                {
                    if (season.SeasonNumber == 0)
                    {
                        _logger.Debug("Ignoring season 0 for series [{0}] {1} by default", series.AniDbId, series.Title);
                        season.Monitored = false;
                        continue;
                    }

                    var monitorNewSeasons = series.MonitorNewItems == NewItemMonitorTypes.All;

                    _logger.Debug("New season ({0}) for series: [{1}] {2}, setting monitored to {3}", season.SeasonNumber, series.AniDbId, series.Title, monitorNewSeasons.ToString().ToLowerInvariant());
                    season.Monitored = monitorNewSeasons;
                }
                else
                {
                    season.Monitored = existingSeason.Monitored;
                }
            }

            return seasons;
        }

        private void RescanSeries(Series series, bool isNew, CommandTrigger trigger)
        {
            var rescanAfterRefresh = _configService.RescanAfterRefresh;

            if (isNew)
            {
                _logger.Trace("Forcing rescan of {0}. Reason: New series", series);
            }
            else if (rescanAfterRefresh == RescanAfterRefreshType.Never)
            {
                _logger.Trace("Skipping rescan of {0}. Reason: never rescan after refresh", series);
                _eventAggregator.PublishEvent(new SeriesScanSkippedEvent(series, SeriesScanSkippedReason.NeverRescanAfterRefresh));

                return;
            }
            else if (rescanAfterRefresh == RescanAfterRefreshType.AfterManual && trigger != CommandTrigger.Manual)
            {
                _logger.Trace("Skipping rescan of {0}. Reason: not after automatic scans", series);
                _eventAggregator.PublishEvent(new SeriesScanSkippedEvent(series, SeriesScanSkippedReason.RescanAfterManualRefreshOnly));

                return;
            }

            try
            {
                _diskScanService.Scan(series);
            }
            catch (Exception e)
            {
                _logger.Error(e, "Couldn't rescan series {0}", series);
            }
        }

        private void UpdateTags(Series series)
        {
            var tagsUpdated = _seriesService.UpdateAutoTaggingTags(series);

            if (tagsUpdated)
            {
                _seriesService.UpdateSeries(series);
            }
        }

        public void Execute(RefreshSeriesCommand message)
        {
            var trigger = message.Trigger;
            var isNew = message.IsNewSeries;
            _eventAggregator.PublishEvent(new SeriesRefreshStartingEvent(trigger == CommandTrigger.Manual));

            if (message.SeriesIds.Any())
            {
                foreach (var seriesId in message.SeriesIds)
                {
                    var series = _seriesService.GetSeries(seriesId);

                    try
                    {
                        series = RefreshSeriesInfo(seriesId);
                        UpdateTags(series);
                        RescanSeries(series, isNew, trigger);
                    }
                    catch (SeriesNotFoundException)
                    {
                        _logger.Error("Series '{0}' (anidbid {1}) was not found, it may have been removed from AniDB.", series.Title, series.AniDbId);

                        // Mark the result as indeterminate so it's not marked as a full success,
                        // but we can still process other series if needed.
                        _commandResultReporter.Report(CommandResult.Indeterminate);
                    }
                    catch (Exception e)
                    {
                        _logger.Error(e, "Couldn't refresh info for {0}", series);
                        UpdateTags(series);
                        RescanSeries(series, isNew, trigger);

                        // Mark the result as indeterminate so it's not marked as a full success,
                        // but we can still process other series if needed.
                        _commandResultReporter.Report(CommandResult.Indeterminate);
                    }
                }
            }
            else
            {
                var allSeries = _seriesService.GetAllSeries().OrderBy(c => c.SortTitle).ToList();

                foreach (var series in allSeries)
                {
                    var seriesLocal = series;
                    if (trigger == CommandTrigger.Manual || _checkIfSeriesShouldBeRefreshed.ShouldRefresh(seriesLocal))
                    {
                        try
                        {
                            seriesLocal = RefreshSeriesInfo(seriesLocal.Id);
                        }
                        catch (SeriesNotFoundException)
                        {
                            _logger.Error("Series '{0}' (anidbid {1}) was not found, it may have been removed from AniDB.", seriesLocal.Title, seriesLocal.AniDbId);
                            continue;
                        }
                        catch (Exception e)
                        {
                            _logger.Error(e, "Couldn't refresh info for {0}", seriesLocal);
                        }

                        UpdateTags(seriesLocal);
                        RescanSeries(seriesLocal, false, trigger);
                    }
                    else
                    {
                        _logger.Info("Skipping refresh of series: {0}", seriesLocal.Title);
                        UpdateTags(seriesLocal);
                        RescanSeries(seriesLocal, false, trigger);
                    }
                }
            }

            _eventAggregator.PublishEvent(new SeriesRefreshCompleteEvent());
        }
    }
}
