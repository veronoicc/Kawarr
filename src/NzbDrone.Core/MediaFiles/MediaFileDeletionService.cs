using System;
using System.IO;
using System.Linq;
using System.Net;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Extras.Others;
using NzbDrone.Core.MediaFiles.Commands;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Events;

namespace NzbDrone.Core.MediaFiles
{
    public interface IDeleteMediaFiles
    {
        void DeleteEpisodeFile(Series series, EpisodeFile episodeFile);
    }

    public class MediaFileDeletionService : IDeleteMediaFiles,
                                            IExecute<DeleteSeriesFilesCommand>,
                                            IHandle<SeriesDeletingEvent>,
                                            IHandleAsync<SeriesDeletedEvent>,
                                            IHandle<EpisodeFileDeletedEvent>
    {
        private readonly IDiskProvider _diskProvider;
        private readonly IRecycleBinProvider _recycleBinProvider;
        private readonly IMediaFileService _mediaFileService;
        private readonly ISeriesService _seriesService;
        private readonly IRootFolderService _rootFolderService;
        private readonly IConfigService _configService;
        private readonly ICommandResultReporter _commandResultReporter;
        private readonly IEventAggregator _eventAggregator;
        private readonly IOtherExtraFileService _otherExtraFileService;
        private readonly Logger _logger;

        public MediaFileDeletionService(IDiskProvider diskProvider,
                                        IRecycleBinProvider recycleBinProvider,
                                        IMediaFileService mediaFileService,
                                        ISeriesService seriesService,
                                        IRootFolderService rootFolderService,
                                        IConfigService configService,
                                        ICommandResultReporter commandResultReporter,
                                        IEventAggregator eventAggregator,
                                        IOtherExtraFileService otherExtraFileService,
                                        Logger logger)
        {
            _diskProvider = diskProvider;
            _recycleBinProvider = recycleBinProvider;
            _mediaFileService = mediaFileService;
            _seriesService = seriesService;
            _rootFolderService = rootFolderService;
            _configService = configService;
            _commandResultReporter = commandResultReporter;
            _eventAggregator = eventAggregator;
            _otherExtraFileService = otherExtraFileService;
            _logger = logger;
        }

        public void DeleteEpisodeFile(Series series, EpisodeFile episodeFile)
        {
            var fullPath = Path.Combine(series.Path, episodeFile.RelativePath);
            var rootFolder = _rootFolderService.GetBestRootFolderPath(series.Path);

            if (!_diskProvider.FolderExists(rootFolder))
            {
                _logger.Warn("Series' root folder ({0}) doesn't exist.", rootFolder);
                throw new NzbDroneClientException(HttpStatusCode.Conflict, "Series' root folder ({0}) doesn't exist.", rootFolder);
            }

            if (_diskProvider.GetDirectories(rootFolder).Empty())
            {
                _logger.Warn("Series' root folder ({0}) is empty.", rootFolder);
                throw new NzbDroneClientException(HttpStatusCode.Conflict, "Series' root folder ({0}) is empty.", rootFolder);
            }

            if (_diskProvider.FolderExists(series.Path) && _diskProvider.FileExists(fullPath))
            {
                _logger.Info("Deleting episode file: {0}", fullPath);

                var subfolder = _diskProvider.GetParentFolder(series.Path).GetRelativePath(_diskProvider.GetParentFolder(fullPath));

                try
                {
                    _recycleBinProvider.DeleteFile(fullPath, subfolder);
                }
                catch (Exception e)
                {
                    _logger.Error(e, "Unable to delete episode file");
                    throw new NzbDroneClientException(HttpStatusCode.InternalServerError, "Unable to delete episode file");
                }
            }

            // Delete the episode file from the database to clean it up even if the file was already deleted
            _mediaFileService.Delete(episodeFile, DeleteMediaFileReason.Manual);

            _eventAggregator.PublishEvent(new DeleteCompletedEvent());
        }

        public void Execute(DeleteSeriesFilesCommand message)
        {
            foreach (var seriesId in message.SeriesIds)
            {
                try
                {
                    var series = _seriesService.GetSeries(seriesId);
                    var mediaFiles = _mediaFileService.GetFilesBySeries(seriesId);

                    _logger.ProgressDebug("{0}: Deleting episode files", series.Title);

                    if (mediaFiles.Count == 0)
                    {
                        _logger.Debug("No files found for series: {0}", series.Title);
                        continue;
                    }

                    var rootFolder = _rootFolderService.GetBestRootFolderPath(series.Path);

                    if (!_diskProvider.FolderExists(rootFolder))
                    {
                        _logger.Warn("Series' root folder ({0}) doesn't exist.", rootFolder);
                        _commandResultReporter.Report(CommandResult.Indeterminate);
                        continue;
                    }

                    if (_diskProvider.GetDirectories(rootFolder).Empty())
                    {
                        _logger.Warn("Series' root folder ({0}) is empty.", rootFolder);
                        _commandResultReporter.Report(CommandResult.Indeterminate);
                        continue;
                    }

                    if (!_diskProvider.FolderExists(series.Path))
                    {
                        _logger.Warn("Series' folder ({0}) does not exist.", series.Path);
                        _commandResultReporter.Report(CommandResult.Indeterminate);
                        continue;
                    }

                    foreach (var episodeFile in mediaFiles)
                    {
                        var fullPath = Path.Combine(series.Path, episodeFile.RelativePath);

                        if (_diskProvider.FileExists(fullPath))
                        {
                            _logger.Info("Deleting episode file: {0}", fullPath);

                            var subfolder = _diskProvider.GetParentFolder(series.Path).GetRelativePath(_diskProvider.GetParentFolder(fullPath));

                            try
                            {
                                _recycleBinProvider.DeleteFile(fullPath, subfolder);
                            }
                            catch (Exception e)
                            {
                                _logger.Error(e, "Unable to delete episode file");
                                _commandResultReporter.Report(CommandResult.Indeterminate);
                                continue;
                            }

                            _mediaFileService.Delete(episodeFile, DeleteMediaFileReason.Manual);
                        }
                    }

                    _logger.ProgressDebug("{0}: Deleted episode files", series.Title);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Unable to delete files for series with ID: {0}", seriesId);
                    _commandResultReporter.Report(CommandResult.Indeterminate);
                }
            }
        }

        // An entry in a folder shared with other entries (franchise layout) only loses its own files, the folder stays for the others.
        // Runs before the rows are deleted: the stored episode files are what tells the files of this entry from its siblings'.
        public void Handle(SeriesDeletingEvent message)
        {
            if (!message.DeleteFiles)
            {
                return;
            }

            var deletingIds = message.Series.Select(s => s.Id).ToHashSet();
            var remainingPaths = _seriesService.GetAllSeriesPaths().Where(s => !deletingIds.Contains(s.Key)).Select(s => s.Value).ToList();

            foreach (var series in message.Series)
            {
                if (!remainingPaths.Any(path => IsSharedWith(series.Path, path)))
                {
                    continue;
                }

                _logger.Info("Series path '{0}' is shared with another series, deleting only the files of {1}", series.Path, series.Title);

                foreach (var episodeFile in _mediaFileService.GetFilesBySeries(series.Id))
                {
                    var fullPath = Path.Combine(series.Path, episodeFile.RelativePath);

                    if (_diskProvider.FileExists(fullPath))
                    {
                        var subfolder = _diskProvider.GetParentFolder(series.Path).GetRelativePath(_diskProvider.GetParentFolder(fullPath));

                        try
                        {
                            _recycleBinProvider.DeleteFile(fullPath, subfolder);
                        }
                        catch (Exception e)
                        {
                            _logger.Error(e, "Unable to delete episode file {0}", fullPath);
                            continue;
                        }
                    }

                    // Removes the row and, through EpisodeFileDeletedEvent, the extra files of this episode file
                    _mediaFileService.Delete(episodeFile, DeleteMediaFileReason.Manual);
                }

                // BD extras are owned by the entry (no episode file); the shared Fonts/ folder has no rows, so it stays for the siblings
                foreach (var extra in _otherExtraFileService.GetFilesBySeries(series.Id).Where(e => e.EpisodeFileId == null))
                {
                    var extraPath = Path.Combine(series.Path, extra.RelativePath);

                    if (_diskProvider.FileExists(extraPath))
                    {
                        _recycleBinProvider.DeleteFile(extraPath, _diskProvider.GetParentFolder(series.Path).GetRelativePath(_diskProvider.GetParentFolder(extraPath)));
                    }
                }
            }
        }

        public void HandleAsync(SeriesDeletedEvent message)
        {
            if (message.DeleteFiles)
            {
                var allSeries = _seriesService.GetAllSeriesPaths();

                foreach (var series in message.Series)
                {
                    if (allSeries.Any(s => s.Key != series.Id && IsSharedWith(series.Path, s.Value)))
                    {
                        _logger.Info("Series path: '{0}' is shared with another series, not deleting the folder.", series.Path);
                        continue;
                    }

                    if (_diskProvider.FolderExists(series.Path))
                    {
                        _recycleBinProvider.DeleteFolder(series.Path);
                    }

                    _eventAggregator.PublishEvent(new DeleteCompletedEvent());
                }
            }
        }

        private static bool IsSharedWith(string seriesPath, string otherPath)
        {
            return seriesPath.PathEquals(otherPath) || seriesPath.IsParentPath(otherPath);
        }

        [EventHandleOrder(EventHandleOrder.Last)]
        public void Handle(EpisodeFileDeletedEvent message)
        {
            if (!_configService.DeleteEmptyFolders || message.Reason == DeleteMediaFileReason.MissingFromDisk)
            {
                return;
            }

            var series = message.EpisodeFile.Series.Value;
            var seriesPath = series.Path;
            var folder = message.EpisodeFile.Path.GetParentPath();

            while (seriesPath.IsParentPath(folder))
            {
                if (_diskProvider.FolderExists(folder))
                {
                    _diskProvider.RemoveEmptySubfolders(folder);
                }

                folder = folder.GetParentPath();
            }

            _diskProvider.RemoveEmptySubfolders(seriesPath);

            if (_diskProvider.FolderEmpty(seriesPath) && _seriesService.FindAllByPath(seriesPath).All(s => s.Id == series.Id))
            {
                _diskProvider.DeleteFolder(seriesPath, true);
            }
        }
    }
}
