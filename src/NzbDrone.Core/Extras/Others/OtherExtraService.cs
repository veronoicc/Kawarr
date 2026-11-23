using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Extras.Files;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Extras.Others
{
    public interface IImportBdExtras
    {
        void ImportBdExtras(LocalEpisode localEpisode, bool isReadOnly);
    }

    public class OtherExtraService : ExtraFileManager<OtherExtraFile>, IImportBdExtras
    {
        private readonly IConfigService _configService;
        private readonly IDiskProvider _diskProvider;
        private readonly IDiskTransferService _diskTransferService;
        private readonly IOtherExtraFileService _otherExtraFileService;
        private readonly IMediaFileAttributeService _mediaFileAttributeService;
        private readonly ISeriesService _seriesService;
        private readonly Logger _logger;

        public OtherExtraService(IConfigService configService,
                                 IDiskProvider diskProvider,
                                 IDiskTransferService diskTransferService,
                                 IOtherExtraFileService otherExtraFileService,
                                 IMediaFileAttributeService mediaFileAttributeService,
                                 ISeriesService seriesService,
                                 Logger logger)
            : base(configService, diskProvider, diskTransferService, logger)
        {
            _configService = configService;
            _diskProvider = diskProvider;
            _diskTransferService = diskTransferService;
            _otherExtraFileService = otherExtraFileService;
            _mediaFileAttributeService = mediaFileAttributeService;
            _seriesService = seriesService;
            _logger = logger;
        }

        public override int Order => 2;

        public override IEnumerable<ExtraFile> CreateAfterMediaCoverUpdate(Series series)
        {
            return Enumerable.Empty<ExtraFile>();
        }

        public override IEnumerable<ExtraFile> CreateAfterSeriesScan(Series series, List<EpisodeFile> episodeFiles)
        {
            return Enumerable.Empty<ExtraFile>();
        }

        public override IEnumerable<ExtraFile> CreateAfterEpisodesImported(Series series)
        {
            return Enumerable.Empty<ExtraFile>();
        }

        public override IEnumerable<ExtraFile> CreateAfterEpisodeImport(Series series, EpisodeFile episodeFile)
        {
            return Enumerable.Empty<ExtraFile>();
        }

        public override IEnumerable<ExtraFile> CreateAfterEpisodeFolder(Series series, string seriesFolder, string seasonFolder)
        {
            return Enumerable.Empty<ExtraFile>();
        }

        public override IEnumerable<ExtraFile> MoveFilesAfterRename(Series series, List<EpisodeFile> episodeFiles)
        {
            var extraFiles = _otherExtraFileService.GetFilesBySeries(series.Id);
            var movedFiles = new List<OtherExtraFile>();

            foreach (var episodeFile in episodeFiles)
            {
                var extraFilesForEpisodeFile = extraFiles.Where(m => m.EpisodeFileId == episodeFile.Id).ToList();

                foreach (var extraFile in extraFilesForEpisodeFile)
                {
                    movedFiles.AddIfNotNull(MoveFile(series, episodeFile, extraFile));
                }
            }

            _otherExtraFileService.Upsert(movedFiles);

            return movedFiles;
        }

        public override bool CanImportFile(LocalEpisode localEpisode, EpisodeFile episodeFile, string path, string extension, bool readOnly)
        {
            return true;
        }

        public override IEnumerable<ExtraFile> ImportFiles(LocalEpisode localEpisode, EpisodeFile episodeFile, List<string> files, bool isReadOnly)
        {
            var importedFiles = new List<ExtraFile>();
            var filteredFiles = files.Where(f => CanImportFile(localEpisode, episodeFile, f, Path.GetExtension(f), isReadOnly)).ToList();
            var sourcePath = localEpisode.Path;
            var sourceFolder = _diskProvider.GetParentFolder(sourcePath);
            var sourceFileName = Path.GetFileNameWithoutExtension(sourcePath);
            var matchingFiles = new List<string>();
            var hasNfo = false;

            foreach (var file in filteredFiles)
            {
                try
                {
                    // Filter out duplicate NFO files
                    if (file.EndsWith(".nfo", StringComparison.InvariantCultureIgnoreCase))
                    {
                        if (hasNfo)
                        {
                            continue;
                        }

                        hasNfo = true;
                    }

                    // Filename match
                    if (Path.GetFileNameWithoutExtension(file).StartsWith(sourceFileName, StringComparison.InvariantCultureIgnoreCase))
                    {
                        matchingFiles.Add(file);
                        continue;
                    }

                    // Season and episode match
                    var fileEpisodeInfo = Parser.Parser.ParsePath(file) ?? new ParsedEpisodeInfo();

                    if (fileEpisodeInfo.EpisodeNumbers.Length == 0)
                    {
                        continue;
                    }

                    if (fileEpisodeInfo.SeasonNumbers.SequenceEqual(localEpisode.FileEpisodeInfo.SeasonNumbers) &&
                        fileEpisodeInfo.EpisodeNumbers.SequenceEqual(localEpisode.FileEpisodeInfo.EpisodeNumbers))
                    {
                        matchingFiles.Add(file);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to import extra file: {0}", file);
                }
            }

            var copy = 1;

            foreach (var file in matchingFiles)
            {
                try
                {
                    var suffix = GetSuffix(copy, matchingFiles.Count > 1);
                    var extraFile = ImportFile(localEpisode.Series, episodeFile, file, isReadOnly, Path.GetExtension(file), suffix);
                    _mediaFileAttributeService.SetFilePermissions(file);
                    _otherExtraFileService.Upsert(extraFile);
                    importedFiles.Add(extraFile);

                    copy++;
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to import extra file: {0}", file);
                }
            }

            return importedFiles;
        }

        public void ImportBdExtras(LocalEpisode localEpisode, bool isReadOnly)
        {
            if (_configService.BdExtrasHandling == BdExtrasHandling.Ignore || !ExtraSourceFolder.IsOwnDownloadFolder(localEpisode, _diskProvider))
            {
                return;
            }

            var series = localEpisode.Series;
            var transferMode = isReadOnly ? (_configService.CopyUsingHardlinks ? TransferMode.HardLinkOrCopy : TransferMode.Copy) : TransferMode.Move;

            foreach (var file in ExtraSourceFolder.SearchRoots(localEpisode, _diskProvider).SelectMany(root => _diskProvider.GetFiles(root, true)).Distinct())
            {
                var kind = BdExtrasClassifier.Classify(file);

                if (kind == BdExtraKind.None || !MediaFileExtensions.Extensions.Contains(Path.GetExtension(file)))
                {
                    continue;
                }

                try
                {
                    ImportBdExtra(series, file, Path.Combine(series.Path, kind == BdExtraKind.Trailers ? "trailers" : "extras"), transferMode);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to import BD extra: {0}", file);
                }
            }
        }

        // Never overwrites: a name taken by a different file or by another entry of the shared folder gets " (n)". The same file again
        // (the next episode of the download) is already in place and only gets its row.
        private void ImportBdExtra(Series series, string file, string folder, TransferMode transferMode)
        {
            for (var copy = 0; ; copy++)
            {
                var name = copy == 0 ? Path.GetFileName(file) : $"{Path.GetFileNameWithoutExtension(file)} ({copy}){Path.GetExtension(file)}";
                var target = Path.Combine(folder, name);
                var relativePath = series.Path.GetRelativePath(target);

                if (_diskProvider.FileExists(target))
                {
                    if (OwnedByOtherEntry(series, relativePath) || _diskProvider.GetFileSize(target) != _diskProvider.GetFileSize(file))
                    {
                        continue;
                    }
                }
                else
                {
                    _diskProvider.CreateFolder(folder);
                    _diskTransferService.TransferFile(file, target, transferMode, true);
                    _mediaFileAttributeService.SetFilePermissions(target);
                }

                // Owned by the entry, not by an episode file: deleting an episode file leaves them alone
                if (_otherExtraFileService.FindByPath(series.Id, relativePath) == null)
                {
                    _otherExtraFileService.Upsert(new OtherExtraFile
                    {
                        SeriesId = series.Id,
                        RelativePath = relativePath,
                        Extension = Path.GetExtension(file)
                    });
                }

                return;
            }
        }

        private bool OwnedByOtherEntry(Series series, string relativePath)
        {
            return (_seriesService.FindAllByPath(series.Path) ?? new List<Series>())
                .Any(s => s.Id != series.Id && _otherExtraFileService.FindByPath(s.Id, relativePath) != null);
        }

        private static string GetSuffix(int copy, bool multipleCopies = false)
        {
            var suffixBuilder = new StringBuilder();

            if (multipleCopies)
            {
                suffixBuilder.Append('.');
                suffixBuilder.Append(copy);
            }

            return suffixBuilder.ToString();
        }
    }
}
