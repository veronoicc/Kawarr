using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Extras.Others;
using NzbDrone.Core.MediaFiles.Commands;
using NzbDrone.Core.MediaFiles.EpisodeImport;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.MediaFiles.MediaInfo;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MediaFiles
{
    public interface IDiskScanService
    {
        void Scan(Series series);
        string[] GetVideoFiles(string path, bool allDirectories = true);
        string[] GetNonVideoFiles(string path, bool allDirectories = true);
        List<string> FilterPaths(string basePath, IEnumerable<string> files, bool filterExtras = true);
    }

    public class DiskScanService :
        IDiskScanService,
        IExecute<RescanSeriesCommand>
    {
        private readonly IDiskProvider _diskProvider;
        private readonly IMakeImportDecision _importDecisionMaker;
        private readonly IImportApprovedEpisodes _importApprovedEpisodes;
        private readonly IConfigService _configService;
        private readonly ISeriesService _seriesService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IMediaFileTableCleanupService _mediaFileTableCleanupService;
        private readonly IRootFolderService _rootFolderService;
        private readonly IParsingService _parsingService;
        private readonly IUpdateMediaInfo _updateMediaInfoService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        public DiskScanService(IDiskProvider diskProvider,
                               IMakeImportDecision importDecisionMaker,
                               IImportApprovedEpisodes importApprovedEpisodes,
                               IConfigService configService,
                               ISeriesService seriesService,
                               IMediaFileService mediaFileService,
                               IMediaFileTableCleanupService mediaFileTableCleanupService,
                               IRootFolderService rootFolderService,
                               IParsingService parsingService,
                               IUpdateMediaInfo updateMediaInfoService,
                               IEventAggregator eventAggregator,
                               Logger logger)
        {
            _diskProvider = diskProvider;
            _importDecisionMaker = importDecisionMaker;
            _importApprovedEpisodes = importApprovedEpisodes;
            _configService = configService;
            _seriesService = seriesService;
            _mediaFileService = mediaFileService;
            _mediaFileTableCleanupService = mediaFileTableCleanupService;
            _rootFolderService = rootFolderService;
            _parsingService = parsingService;
            _updateMediaInfoService = updateMediaInfoService;
            _eventAggregator = eventAggregator;
            _logger = logger;
        }

        private static readonly Regex ExcludedExtrasSubFolderRegex = new Regex(@"(?:\\|\/|^)(?:extras|extrafanart|behind the scenes|deleted scenes|featurettes|interviews|other|scenes|samples|shorts|trailers|theme[-_. ]music|backdrops)(?:\\|\/)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex ExcludedSubFoldersRegex = new Regex(@"(?:\\|\/|^)(?:@eadir|\.@__thumb|plex versions|\.[^\\/]+)(?:\\|\/)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex ExcludedExtraFilesRegex = new Regex(@"(-(trailer|other|behindthescenes|deleted|featurette|interview|scene|short)\.[^.]+$)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex ExcludedFilesRegex = new Regex(@"^\.(_|unmanic|DS_Store$)|^Thumbs\.db$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // One scan at a time per shared folder; the record of the last finished scan lets a scan that waited on the lock see
        // that the folder was scanned meanwhile for this very entry.
        private static readonly ConcurrentDictionary<string, object> SharedScanLocks = new ConcurrentDictionary<string, object>(PathEqualityComparer.Instance);
        private static readonly ConcurrentDictionary<string, (int Count, HashSet<int> Ids)> SharedScanLast = new ConcurrentDictionary<string, (int Count, HashSet<int> Ids)>(PathEqualityComparer.Instance);

        public void Scan(Series series)
        {
            ScanFolder(series);
        }

        // Scans the folder of the series; for a folder shared by several entries every entry is scanned in this one pass.
        // Returns the entries that were scanned.
        private List<Series> ScanFolder(Series series)
        {
            // A sibling that was just added (AddOptions still set) is left to its own post-refresh scan: scanning it here would
            // publish SeriesScannedEvent for it before its refresh and consume its AddOptions.
            var sharing = _seriesService.FindAllByPath(series.Path).Where(s => s.Id == series.Id || s.AddOptions == null).ToList();

            if (sharing.All(s => s.Id == series.Id))
            {
                ScanEntries(series, new List<Series> { series });

                return new List<Series> { series };
            }

            var scanLock = SharedScanLocks.GetOrAdd(series.Path, _ => new object());
            var countBefore = SharedScanLast.TryGetValue(series.Path, out var before) ? before.Count : 0;

            lock (scanLock)
            {
                if (SharedScanLast.TryGetValue(series.Path, out var last) && last.Count != countBefore && last.Ids.Contains(series.Id))
                {
                    _logger.Debug("Folder {0} was scanned for {1} while waiting, skipping the scan", series.Path, series.Title);

                    return sharing;
                }

                // The caller's instance goes first: it is the one the caller holds and may have updated
                var entries = sharing.Where(s => s.Id != series.Id).Prepend(series).ToList();

                ScanEntries(series, entries);
                SharedScanLast[series.Path] = ((SharedScanLast.TryGetValue(series.Path, out var done) ? done.Count : 0) + 1, entries.Select(e => e.Id).ToHashSet());

                return entries;
            }
        }

        private void ScanEntries(Series series, List<Series> entries)
        {
            var rootFolder = _rootFolderService.GetBestRootFolderPath(series.Path);

            var seriesFolderExists = _diskProvider.FolderExists(series.Path);

            if (!seriesFolderExists)
            {
                if (!_diskProvider.FolderExists(rootFolder))
                {
                    _logger.Warn("Series' root folder ({0}) doesn't exist.", rootFolder);
                    entries.ForEach(e => _eventAggregator.PublishEvent(new SeriesScanSkippedEvent(e, SeriesScanSkippedReason.RootFolderDoesNotExist)));
                    return;
                }

                if (_diskProvider.FolderEmpty(rootFolder))
                {
                    _logger.Warn("Series' root folder ({0}) is empty.", rootFolder);
                    entries.ForEach(e => _eventAggregator.PublishEvent(new SeriesScanSkippedEvent(e, SeriesScanSkippedReason.RootFolderIsEmpty)));
                    return;
                }
            }

            _logger.ProgressInfo("Scanning {0}", string.Join(", ", entries.Select(e => e.Title)));

            if (!seriesFolderExists)
            {
                if (_configService.CreateEmptySeriesFolders)
                {
                    if (_configService.DeleteEmptyFolders)
                    {
                        _logger.Debug("Not creating missing series folder: {0} because delete empty series folders is enabled", series.Path);
                    }
                    else
                    {
                        _logger.Debug("Creating missing series folder: {0}", series.Path);

                        _diskProvider.CreateFolder(series.Path);
                        SetPermissions(series.Path);
                    }
                }
                else
                {
                    _logger.Debug("Series folder doesn't exist: {0}", series.Path);
                }

                foreach (var entry in entries)
                {
                    CleanMediaFiles(entry, new List<string>());
                    CompletedScanning(entry, new List<string>());
                }

                return;
            }

            var videoFilesStopwatch = Stopwatch.StartNew();
            var mediaFileList = FilterPaths(series.Path, GetVideoFiles(series.Path)).ToList();
            videoFilesStopwatch.Stop();
            _logger.Trace("Finished getting episode files for: {0} [{1}]", series, videoFilesStopwatch.Elapsed);

            var entryFiles = new Dictionary<int, List<EpisodeFile>>();

            foreach (var entry in entries)
            {
                CleanMediaFiles(entry, mediaFileList);

                // After the cleanup: files that vanished from disk are gone from the database
                entryFiles[entry.Id] = _mediaFileService.GetFilesBySeries(entry.Id);
            }

            // A file already stored for any entry of the folder belongs to that entry, the rest is new
            var unmappedFiles = MediaFileService.FilterExistingFiles(mediaFileList, entryFiles.Values.SelectMany(f => f).ToList(), series);

            var decisionsStopwatch = Stopwatch.StartNew();

            foreach (var (entry, files) in AssignNewFiles(series, entries, unmappedFiles))
            {
                var decisions = _importDecisionMaker.GetImportDecisions(files, entry, false);
                _importApprovedEpisodes.Import(decisions, false);
            }

            decisionsStopwatch.Stop();
            _logger.Trace("Import decisions complete for: {0} [{1}]", series, decisionsStopwatch.Elapsed);

            // Update existing files that have a different file size

            var fileInfoStopwatch = Stopwatch.StartNew();

            foreach (var entry in entries)
            {
                var filesToUpdate = new List<EpisodeFile>();

                foreach (var file in entryFiles[entry.Id])
                {
                    var path = Path.Combine(series.Path, file.RelativePath);
                    var fileSize = _diskProvider.GetFileSize(path);

                    if (file.Size == fileSize)
                    {
                        continue;
                    }

                    file.Size = fileSize;

                    if (!_updateMediaInfoService.Update(file, entry))
                    {
                        filesToUpdate.Add(file);
                    }
                }

                // Update any files that had a file size change, but didn't get media info updated.
                if (filesToUpdate.Any())
                {
                    _mediaFileService.Update(filesToUpdate);
                }
            }

            fileInfoStopwatch.Stop();
            _logger.Trace("Reprocessing existing files complete for: {0} [{1}]", series, decisionsStopwatch.Elapsed);

            RemoveEmptySeriesFolder(series.Path);

            var possibleExtraFiles = new List<string>();

            if (_diskProvider.FolderExists(series.Path))
            {
                var extraFiles = GetNonVideoFiles(series.Path);
                possibleExtraFiles = FilterPaths(series.Path, extraFiles);
            }

            // Files imported by this scan count too: their extras are offered now
            var currentFiles = entries.Count > 1 ? entries.ToDictionary(e => e.Id, e => _mediaFileService.GetFilesBySeries(e.Id)) : entryFiles;

            foreach (var entry in entries)
            {
                CompletedScanning(entry, ExtraFilesOf(entry, entries, currentFiles, series.Path, possibleExtraFiles));
            }
        }

        // The extras importers attach a file to the episode its name parses to in the entry they are given, so in a shared
        // folder an entry must only be offered the files named after its own video files ({video name}.{lang}.srt, {video name}.nfo).
        // The rest (series-level files such as tvshow.nfo and posters) goes to the entry with the lowest id.
        private static List<string> ExtraFilesOf(Series entry, List<Series> entries, Dictionary<int, List<EpisodeFile>> entryFiles, string folder, List<string> extraFiles)
        {
            if (entries.Count == 1)
            {
                return extraFiles;
            }

            var videoNames = entries.ToDictionary(e => e.Id, e => entryFiles[e.Id].Select(f => Path.ChangeExtension(Path.Combine(folder, f.RelativePath), null)).ToList());
            var first = entries.OrderBy(e => e.Id).First();
            var offered = new List<string>();

            foreach (var extra in extraFiles)
            {
                var owners = entries.Where(e => videoNames[e.Id].Any(name => extra.StartsWith(name, DiskProviderBase.PathStringComparison))).ToList();

                if (owners.Count > 0 ? owners.Any(o => o.Id == entry.Id) : entry.Id == first.Id)
                {
                    offered.Add(extra);
                }
            }

            return offered;
        }

        // New files of a shared folder go to the entry the resolver finds their episodes in; a file that matches no
        // entry of the folder is handed to the scanned entry, which rejects it with its own reasons.
        private IEnumerable<(Series Entry, List<string> Files)> AssignNewFiles(Series scanned, List<Series> entries, List<string> files)
        {
            if (entries.Count == 1)
            {
                return new[] { (scanned, files) };
            }

            var assigned = entries.ToDictionary(e => e.Id, e => new List<string>());

            foreach (var file in files)
            {
                var owner = FindOwner(scanned, entries, file);

                assigned[owner.Id].Add(file);
            }

            return entries.Where(e => assigned[e.Id].Any()).Select(e => (e, assigned[e.Id]));
        }

        private Series FindOwner(Series scanned, List<Series> entries, string file)
        {
            try
            {
                var info = _parsingService.ParsePath(file);
                var matched = info == null ? null : _parsingService.GetSeries(info.SeriesTitle);

                if (info != null)
                {
                    var resolution = _parsingService.ResolveEpisodes(info, matched ?? scanned, null, false);
                    var entry = resolution?.Entry;

                    if (resolution?.Episodes?.Any() == true && entry != null && entries.Any(e => e.Id == entry.Id))
                    {
                        return entries.First(e => e.Id == entry.Id);
                    }
                }

                if (matched != null && entries.Any(e => e.Id == matched.Id))
                {
                    return entries.First(e => e.Id == matched.Id);
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to resolve the entry of {0}", file);
            }

            return scanned;
        }

        private void CleanMediaFiles(Series series, List<string> mediaFileList)
        {
            _logger.Debug("{0} Cleaning up media files in DB", series);
            _mediaFileTableCleanupService.Clean(series, mediaFileList);
        }

        private void CompletedScanning(Series series, List<string> possibleExtraFiles)
        {
            _logger.Info("Completed scanning disk for {0}", series.Title);
            _eventAggregator.PublishEvent(new SeriesScannedEvent(series, possibleExtraFiles));
        }

        public string[] GetVideoFiles(string path, bool allDirectories = true)
        {
            _logger.Debug("Scanning '{0}' for video files", path);

            var filesOnDisk = _diskProvider.GetFiles(path, allDirectories).ToList();

            var mediaFileList = filesOnDisk.Where(file => MediaFileExtensions.Extensions.Contains(Path.GetExtension(file)))
                                           .ToList();

            _logger.Trace("{0} files were found in {1}", filesOnDisk.Count, path);
            _logger.Debug("{0} video files were found in {1}", mediaFileList.Count, path);

            return mediaFileList.ToArray();
        }

        public string[] GetNonVideoFiles(string path, bool allDirectories = true)
        {
            _logger.Debug("Scanning '{0}' for non-video files", path);

            var filesOnDisk = _diskProvider.GetFiles(path, allDirectories).ToList();

            var mediaFileList = filesOnDisk.Where(file => !MediaFileExtensions.Extensions.Contains(Path.GetExtension(file)))
                                           .ToList();

            _logger.Trace("{0} files were found in {1}", filesOnDisk.Count, path);
            _logger.Debug("{0} non-video files were found in {1}", mediaFileList.Count, path);

            return mediaFileList.ToArray();
        }

        public List<string> FilterPaths(string basePath, IEnumerable<string> paths, bool filterExtras = true)
        {
            var filteredPaths = paths.Where(path => !ExcludedSubFoldersRegex.IsMatch(basePath.GetRelativePath(path)))
                        .Where(path => !ExcludedFilesRegex.IsMatch(Path.GetFileName(path)))
                        .ToList();

            if (filterExtras)
            {
                filteredPaths = filteredPaths.Where(path => !ExcludedExtrasSubFolderRegex.IsMatch(basePath.GetRelativePath(path)))
                                             .Where(path => !ExcludedExtraFilesRegex.IsMatch(Path.GetFileName(path)))
                                             .Where(path => BdExtrasClassifier.Classify(path) == BdExtraKind.None)
                                             .ToList();
            }

            return filteredPaths;
        }

        public static List<string> FilteredSubFolderMatches(string subfolder)
        {
            var matches = new List<string>();

            foreach (var match in ExcludedSubFoldersRegex.Matches(subfolder))
            {
                matches.Add(match.ToString());
            }

            foreach (var match in ExcludedExtrasSubFolderRegex.Matches(subfolder))
            {
                matches.Add(match.ToString());
            }

            foreach (var match in ExcludedExtraFilesRegex.Matches(subfolder))
            {
                matches.Add(match.ToString());
            }

            return matches;
        }

        private void SetPermissions(string path)
        {
            if (!_configService.SetPermissionsLinux)
            {
                return;
            }

            try
            {
                _diskProvider.SetPermissions(path, _configService.ChmodFolder, _configService.ChownGroup);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to apply permissions to: " + path);
                _logger.Debug(ex, ex.Message);
            }
        }

        private void RemoveEmptySeriesFolder(string path)
        {
            if (_configService.DeleteEmptyFolders)
            {
                _diskProvider.RemoveEmptySubfolders(path);

                if (_diskProvider.FolderEmpty(path))
                {
                    _diskProvider.DeleteFolder(path, true);
                }
            }
        }

        public void Execute(RescanSeriesCommand message)
        {
            if (message.SeriesId.HasValue)
            {
                var series = _seriesService.GetSeries(message.SeriesId.Value);
                Scan(series);
            }
            else
            {
                var scanned = new HashSet<int>();

                foreach (var series in _seriesService.GetAllSeries())
                {
                    // Entries sharing a folder were all scanned together with the first of them
                    if (!scanned.Contains(series.Id))
                    {
                        scanned.UnionWith(ScanFolder(series).Select(s => s.Id));
                    }
                }
            }
        }
    }
}
