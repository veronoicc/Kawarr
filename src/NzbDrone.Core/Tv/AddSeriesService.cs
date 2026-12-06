using System;
using System.Collections.Generic;
using System.Linq;
using FluentValidation;
using FluentValidation.Results;
using NLog;
using NzbDrone.Common.EnsureThat;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Parser;

namespace NzbDrone.Core.Tv
{
    public interface IAddSeriesService
    {
        Series AddSeries(Series newSeries);
        List<Series> AddSeries(List<Series> newSeries, bool ignoreErrors = false, ISet<int> skipFranchiseAniDbIds = null);
    }

    public class AddSeriesService : IAddSeriesService
    {
        private readonly ISeriesService _seriesService;
        private readonly IProvideSeriesInfo _seriesInfo;
        private readonly IFranchiseService _franchiseService;
        private readonly IBuildFileNames _fileNameBuilder;
        private readonly IAddSeriesValidator _addSeriesValidator;
        private readonly Logger _logger;

        public AddSeriesService(ISeriesService seriesService,
                                IProvideSeriesInfo seriesInfo,
                                IFranchiseService franchiseService,
                                IBuildFileNames fileNameBuilder,
                                IAddSeriesValidator addSeriesValidator,
                                Logger logger)
        {
            _seriesService = seriesService;
            _seriesInfo = seriesInfo;
            _franchiseService = franchiseService;
            _fileNameBuilder = fileNameBuilder;
            _addSeriesValidator = addSeriesValidator;
            _logger = logger;
        }

        public Series AddSeries(Series newSeries)
        {
            Ensure.That(newSeries, () => newSeries).IsNotNull();

            var addFranchise = newSeries.AddOptions?.AddFranchise == true;

            if (newSeries.AniDbId <= 0)
            {
                throw new ValidationException(new List<ValidationFailure>
                                              {
                                                  new ValidationFailure("AniDbId", "An AniDB id is required", newSeries.AniDbId)
                                              });
            }

            newSeries = AddMetadata(newSeries);

            // The franchise (and with it FranchiseId) is resolved first: the franchise folder is the path of every entry in it.
            var franchise = _franchiseService.GetOrCreateForSeries(newSeries);

            newSeries = SetPropertiesAndValidate(newSeries, franchise);

            _logger.Info("Adding Series {0} Path: [{1}]", newSeries, newSeries.Path);
            _seriesService.AddSeries(newSeries);

            if (addFranchise)
            {
                try
                {
                    AddRemainingFranchiseEntries(newSeries);
                }
                catch (Exception ex)
                {
                    // The requested entry is already added; the rest of the franchise can be added later.
                    _logger.Warn(ex, "Unable to add the remaining franchise entries of {0}", newSeries);
                }
            }

            return newSeries;
        }

        public List<Series> AddSeries(List<Series> newSeries, bool ignoreErrors = false, ISet<int> skipFranchiseAniDbIds = null)
        {
            var added = DateTime.UtcNow;
            var seriesToAdd = new List<Series>();
            var existingAniDbIds = _seriesService.AllSeriesAniDbIds();

            foreach (var s in newSeries)
            {
                if (s.Path.IsNullOrWhiteSpace())
                {
                    _logger.Info("Adding Series {0} Root Folder Path: [{1}]", s, s.RootFolderPath);
                }
                else
                {
                    _logger.Info("Adding Series {0} Path: [{1}]", s, s.Path);
                }

                try
                {
                    if (s.AniDbId <= 0)
                    {
                        _logger.Debug("Series {0} has no AniDB ID, not adding it", s);
                        continue;
                    }

                    if (existingAniDbIds.ContainsValue(s.AniDbId))
                    {
                        _logger.Debug("AniDB ID {0} was not added due to validation failure: Series {1} already exists in database", s.AniDbId, s);
                        continue;
                    }

                    if (seriesToAdd.Any(f => f.AniDbId == s.AniDbId))
                    {
                        _logger.Trace("AniDB ID {0} was already added from another import list, not adding series {1} again", s.AniDbId, s);
                        continue;
                    }

                    var series = AddMetadata(s);
                    var franchise = _franchiseService.GetOrCreateForSeries(series);
                    series = SetPropertiesAndValidate(series, franchise);
                    series.Added = added;

                    seriesToAdd.Add(series);
                }
                catch (ValidationException ex)
                {
                    if (!ignoreErrors)
                    {
                        throw;
                    }

                    _logger.Debug("Series {0} with AniDB ID {1} was not added due to validation failures. {2}", s, s.AniDbId, ex.Message);
                }
            }

            // A franchise merge during the loop may have deleted a franchise that earlier, not yet inserted items point at.
            foreach (var series in seriesToAdd)
            {
                _franchiseService.GetOrCreateForSeries(series);
            }

            var addedSeries = _seriesService.AddSeries(seriesToAdd);

            foreach (var series in addedSeries.Where(s => s.AddOptions?.AddFranchise == true))
            {
                try
                {
                    AddRemainingFranchiseEntries(series, skipFranchiseAniDbIds);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Unable to add the remaining franchise entries of {0}", series);
                }
            }

            return addedSeries;
        }

        private Series AddMetadata(Series newSeries)
        {
            Tuple<Series, List<Episode>> tuple;

            try
            {
                tuple = _seriesInfo.GetSeriesInfo(newSeries.AniDbId);
            }
            catch (SeriesNotFoundException)
            {
                _logger.Error("Series {0} with AniDB ID {1} was not found, it may have been removed from AniDB. Path: {2}", newSeries, newSeries.AniDbId, newSeries.Path);

                throw new ValidationException(new List<ValidationFailure>
                                              {
                                                  new ValidationFailure("AniDbId", $"An anime with this ID was not found. Path: {newSeries.Path}", newSeries.AniDbId)
                                              });
            }

            var series = tuple.Item1;

            // If seasons were passed in on the new series use them, otherwise use the seasons from the metadata
            newSeries.Seasons = newSeries.Seasons != null && newSeries.Seasons.Any() ? newSeries.Seasons : series.Seasons;

            series.ApplyChanges(newSeries);

            // API clients may omit tags; downstream code (franchise add, tag handling) expects a set.
            series.Tags ??= new HashSet<int>();

            return series;
        }

        // Adds every other BFS member of the franchise, with the same profile/root/tags and the same monitor option.
        private void AddRemainingFranchiseEntries(Series source, ISet<int> skipAniDbIds = null)
        {
            var existing = _seriesService.AllSeriesAniDbIds();

            var missing = _franchiseService.GetMemberAniDbIds(source.AniDbId)
                                           .Where(aniDbId => aniDbId != source.AniDbId && !existing.ContainsValue(aniDbId) && skipAniDbIds?.Contains(aniDbId) != true)
                                           .Select(aniDbId => new Series
                                           {
                                               AniDbId = aniDbId,
                                               QualityProfileId = source.QualityProfileId,
                                               RootFolderPath = source.RootFolderPath,
                                               SeasonFolder = source.SeasonFolder,
                                               Monitored = source.Monitored,
                                               MonitorNewItems = source.MonitorNewItems,
                                               Tags = new HashSet<int>(source.Tags),
                                               Language = source.Language,
                                               AddOptions = new AddSeriesOptions
                                               {
                                                   Monitor = source.AddOptions.Monitor,
                                                   IgnoreEpisodesWithFiles = source.AddOptions.IgnoreEpisodesWithFiles,
                                                   IgnoreEpisodesWithoutFiles = source.AddOptions.IgnoreEpisodesWithoutFiles
                                               }
                                           })
                                           .ToList();

            if (missing.Any())
            {
                _logger.Info("Adding {0} more entries of the franchise of {1}", missing.Count, source);

                AddSeries(missing, true);
            }
        }

        private Series SetPropertiesAndValidate(Series newSeries, Franchise franchise)
        {
            string franchisePath = null;

            if (string.IsNullOrWhiteSpace(newSeries.Path))
            {
                newSeries.Path = _fileNameBuilder.GetSeriesPath(newSeries);
                franchisePath = _fileNameBuilder.GetFranchisePath(newSeries);
            }

            newSeries.CleanTitle = newSeries.Title.CleanSeriesTitle();
            newSeries.SortTitle = SeriesTitleNormalizer.Normalize(newSeries.Title, newSeries.TvdbId);
            newSeries.Added = DateTime.UtcNow;

            if (newSeries.AddOptions != null && newSeries.AddOptions.Monitor == MonitorTypes.None)
            {
                newSeries.Monitored = false;
            }

            var validationResult = _addSeriesValidator.Validate(newSeries);

            if (!validationResult.IsValid)
            {
                throw new ValidationException(validationResult.Errors);
            }

            // The first entry fixes the franchise folder; sequels added later find it through GetSeriesPath.
            if (franchisePath != null)
            {
                _franchiseService.SetPathIfEmpty(franchise.Id, franchisePath);
            }

            return newSeries;
        }
    }
}
