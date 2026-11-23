using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Tv.Commands;
using NzbDrone.Core.Tv.Events;

namespace NzbDrone.Core.Tv
{
    public class MoveSeriesService : IExecute<MoveSeriesCommand>, IExecute<BulkMoveSeriesCommand>
    {
        private readonly ISeriesService _seriesService;
        private readonly IBuildFileNames _filenameBuilder;
        private readonly IFranchiseService _franchiseService;
        private readonly IDiskProvider _diskProvider;
        private readonly IDiskTransferService _diskTransferService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        public MoveSeriesService(ISeriesService seriesService,
                                 IBuildFileNames filenameBuilder,
                                 IFranchiseService franchiseService,
                                 IDiskProvider diskProvider,
                                 IDiskTransferService diskTransferService,
                                 IEventAggregator eventAggregator,
                                 Logger logger)
        {
            _seriesService = seriesService;
            _filenameBuilder = filenameBuilder;
            _franchiseService = franchiseService;
            _diskProvider = diskProvider;
            _diskTransferService = diskTransferService;
            _eventAggregator = eventAggregator;
            _logger = logger;
        }

        // A folder shared by several entries (franchise layout) moves once and takes every entry that uses it along:
        // moving only one of them would leave its siblings' files behind a path that no longer points at them.
        private void MoveSingleSeries(Series series, string sourcePath, string destinationPath, int? index = null, int? total = null)
        {
            var siblings = _seriesService.FindAllByPath(sourcePath).Where(s => s.Id != series.Id).ToList();

            if (!sourcePath.IsPathValid(PathValidationType.CurrentOs))
            {
                _logger.Warn("Folder '{0}' for '{1}' is invalid, unable to move series. Try moving files manually", sourcePath, series.Title);
                UpdatePaths(series, siblings, sourcePath, destinationPath);
                return;
            }

            if (!_diskProvider.FolderExists(sourcePath))
            {
                if (_diskProvider.FolderExists(destinationPath))
                {
                    _logger.Debug("Folder '{0}' for '{1}' does not exist, but '{2}' does, assuming the move already completed.", sourcePath, series.Title, destinationPath);
                    UpdatePaths(series, siblings, sourcePath, destinationPath);
                }
                else
                {
                    _logger.Warn("Folder '{0}' for '{1}' does not exist and '{2}' was not found either, updating the series path anyway. Try moving files manually", sourcePath, series.Title, destinationPath);
                    UpdatePaths(series, siblings, sourcePath, destinationPath);
                }

                return;
            }

            if (index != null && total != null)
            {
                _logger.ProgressInfo("Moving {0} from '{1}' to '{2}' ({3}/{4})", series.Title, sourcePath, destinationPath, index + 1, total);
            }
            else
            {
                _logger.ProgressInfo("Moving {0} from '{1}' to '{2}'", series.Title, sourcePath, destinationPath);
            }

            if (siblings.Any())
            {
                _logger.Info("'{0}' is shared with {1}, they are moved along", sourcePath, string.Join(", ", siblings.Select(s => s.Title)));
            }

            if (sourcePath.PathEquals(destinationPath))
            {
                _logger.ProgressInfo("{0} is already in the specified location '{1}'.", series, destinationPath);
                UpdatePaths(series, siblings, sourcePath, destinationPath);
                return;
            }

            try
            {
                // Ensure the parent of the series folder exists, this will often just be the root folder, but
                // in cases where people are using subfolders for first letter (etc) it may not yet exist.
                _diskProvider.CreateFolder(new DirectoryInfo(destinationPath).Parent.FullName);
                _diskTransferService.TransferFolder(sourcePath, destinationPath, TransferMode.Move);

                _logger.ProgressInfo("{0} moved successfully to {1}", series.Title, destinationPath);

                var moved = UpdatePaths(series, siblings, sourcePath, destinationPath);

                foreach (var entry in moved)
                {
                    _eventAggregator.PublishEvent(new SeriesMovedEvent(entry, sourcePath, destinationPath));
                }
            }
            catch (IOException ex)
            {
                _logger.Error(ex, "Unable to move series from '{0}' to '{1}'. Try moving files manually", sourcePath, destinationPath);

                UpdatePath(series.Id, sourcePath);
            }
            catch (Exception)
            {
                UpdatePath(series.Id, sourcePath);
                throw;
            }
        }

        private Series UpdatePath(int seriesId, string path)
        {
            var series = _seriesService.GetSeries(seriesId);

            series.Path = path;
            series.PendingPath = null;

            return _seriesService.UpdateSeries(series);
        }

        // The moved entry, every entry that shared its folder, and the franchise folder all follow the folder.
        private List<Series> UpdatePaths(Series series, List<Series> siblings, string sourcePath, string destinationPath)
        {
            var moved = new List<Series> { UpdatePath(series.Id, destinationPath) };

            moved.AddRange(siblings.Select(s => UpdatePath(s.Id, destinationPath)));

            if (series.FranchiseId > 0)
            {
                _franchiseService.MovePath(series.FranchiseId, sourcePath, destinationPath);
            }

            return moved;
        }

        public void Execute(MoveSeriesCommand message)
        {
            var series = _seriesService.GetSeries(message.SeriesId);
            MoveSingleSeries(series, message.SourcePath, message.DestinationPath);
        }

        public void Execute(BulkMoveSeriesCommand message)
        {
            var seriesToMove = message.Series;
            var destinationRootFolder = message.DestinationRootFolder;

            _logger.ProgressInfo("Moving {0} series to '{1}'", seriesToMove.Count, destinationRootFolder);

            for (var index = 0; index < seriesToMove.Count; index++)
            {
                var s = seriesToMove[index];
                var series = _seriesService.GetSeries(s.SeriesId);

                // RootFolderPath is not stored: it is the destination of this move
                series.RootFolderPath = destinationRootFolder;

                var destinationPath = _filenameBuilder.GetSeriesPath(series);

                MoveSingleSeries(series, s.SourcePath, destinationPath, index, seriesToMove.Count);
            }

            _logger.ProgressInfo("Finished moving {0} series to '{1}'", seriesToMove.Count, destinationRootFolder);
        }
    }
}
