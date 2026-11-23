using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MediaFiles;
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
        private readonly IMediaFileService _mediaFileService;
        private readonly IDiskProvider _diskProvider;
        private readonly IDiskTransferService _diskTransferService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        public MoveSeriesService(ISeriesService seriesService,
                                 IBuildFileNames filenameBuilder,
                                 IFranchiseService franchiseService,
                                 IDiskProvider diskProvider,
                                 IMediaFileService mediaFileService,
                                 IDiskTransferService diskTransferService,
                                 IEventAggregator eventAggregator,
                                 Logger logger)
        {
            _seriesService = seriesService;
            _filenameBuilder = filenameBuilder;
            _franchiseService = franchiseService;
            _mediaFileService = mediaFileService;
            _diskProvider = diskProvider;
            _diskTransferService = diskTransferService;
            _eventAggregator = eventAggregator;
            _logger = logger;
        }

        // The siblings of a shared folder go somewhere else (own pending destination, or the grouping now gives them other paths).
        private bool SplitsSharedFolder(List<Series> siblings, string destinationPath, string destinationRoot)
        {
            foreach (var sibling in siblings)
            {
                if (sibling.PendingPath.IsNotNullOrWhiteSpace() && !sibling.PendingPath.PathEquals(destinationPath))
                {
                    return true;
                }

                if (destinationRoot.IsNotNullOrWhiteSpace())
                {
                    sibling.RootFolderPath = destinationRoot;

                    if (!_filenameBuilder.GetSeriesPath(sibling).PathEquals(destinationPath))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // Moves what belongs to this entry (its episode files and the extras named after them, wherever they are in the folder)
        // and leaves the source folder to the siblings. Relative paths stay the same, so no episode file or extra row needs rewriting.
        private void MoveOwnFiles(Series series, string sourcePath, string destinationPath, List<Series> siblings)
        {
            if (!sourcePath.IsPathValid(PathValidationType.CurrentOs) || !_diskProvider.FolderExists(sourcePath))
            {
                _logger.Warn("Folder '{0}' for '{1}' does not exist, updating the series path only", sourcePath, series.Title);
                UpdatePath(series.Id, destinationPath);
                return;
            }

            _logger.ProgressInfo("Moving the files of {0} from the shared folder '{1}' to '{2}'", series.Title, sourcePath, destinationPath);

            // Video files of the siblings are never extras of this entry, even when their name starts like one of ours
            var siblingFiles = siblings.SelectMany(s => _mediaFileService.GetFilesBySeries(s.Id))
                                       .Select(f => Path.Combine(sourcePath, f.RelativePath))
                                       .ToList();

            var moved = new List<(string From, string To)>();

            try
            {
                _diskProvider.CreateFolder(destinationPath);

                foreach (var episodeFile in _mediaFileService.GetFilesBySeries(series.Id))
                {
                    var from = Path.Combine(sourcePath, episodeFile.RelativePath);

                    if (!_diskProvider.FileExists(from))
                    {
                        continue;
                    }

                    var to = Path.Combine(destinationPath, episodeFile.RelativePath);
                    var toFolder = Path.GetDirectoryName(to);

                    _diskProvider.CreateFolder(toFolder);

                    var stem = Path.ChangeExtension(from, null) + ".";
                    var extras = _diskProvider.GetFiles(Path.GetDirectoryName(from), false)
                                              .Where(f => !f.PathEquals(from) &&
                                                          f.StartsWith(stem, DiskProviderBase.PathStringComparison) &&
                                                          !siblingFiles.Any(s => s.PathEquals(f)))
                                              .ToList();

                    _diskTransferService.TransferFile(from, to, TransferMode.Move);
                    moved.Add((from, to));

                    foreach (var extra in extras)
                    {
                        var extraTo = Path.Combine(toFolder, Path.GetFileName(extra));

                        _diskTransferService.TransferFile(extra, extraTo, TransferMode.Move);
                        moved.Add((extra, extraTo));
                    }
                }

                RemoveEmptyFolders(sourcePath, moved.Select(m => Path.GetDirectoryName(m.From)));

                var updated = UpdatePath(series.Id, destinationPath);

                _eventAggregator.PublishEvent(new SeriesMovedEvent(updated, sourcePath, destinationPath));
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Unable to move the files of '{0}' from '{1}' to '{2}', moving what was moved back. Try moving files manually", series.Title, sourcePath, destinationPath);

                RollBack(moved);

                // Also clears PendingPath
                UpdatePath(series.Id, sourcePath);
            }
        }

        private void RollBack(List<(string From, string To)> moved)
        {
            foreach (var (from, to) in Enumerable.Reverse(moved))
            {
                try
                {
                    _diskTransferService.TransferFile(to, from, TransferMode.Move);
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "Unable to move '{0}' back to '{1}'", to, from);
                }
            }
        }

        // Only directories left empty by the move, and never the shared root itself.
        private void RemoveEmptyFolders(string root, IEnumerable<string> folders)
        {
            foreach (var start in folders.Distinct())
            {
                var folder = start;

                while (folder.IsNotNullOrWhiteSpace() && root.IsParentPath(folder) && _diskProvider.FolderExists(folder) && _diskProvider.FolderEmpty(folder))
                {
                    _diskProvider.DeleteFolder(folder, false);
                    folder = Path.GetDirectoryName(folder);
                }
            }
        }

        // A folder shared by several entries (franchise layout) moves once and takes every entry that uses it along:
        // moving only one of them would leave its siblings' files behind a path that no longer points at them.
        private void MoveSingleSeries(Series series, string sourcePath, string destinationPath, int? index = null, int? total = null, string destinationRoot = null)
        {
            var siblings = _seriesService.FindAllByPath(sourcePath).Where(s => s.Id != series.Id).ToList();

            if (siblings.Any() && SplitsSharedFolder(siblings, destinationPath, destinationRoot))
            {
                MoveOwnFiles(series, sourcePath, destinationPath, siblings);
                return;
            }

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

                MoveSingleSeries(series, s.SourcePath, destinationPath, index, seriesToMove.Count, destinationRootFolder);
            }

            _logger.ProgressInfo("Finished moving {0} series to '{1}'", seriesToMove.Count, destinationRootFolder);
        }
    }
}
