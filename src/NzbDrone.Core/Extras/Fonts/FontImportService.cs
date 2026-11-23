using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Extras.Files;
using NzbDrone.Core.Extras.Subtitles;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Extras.Fonts
{
    public interface IFontImportService
    {
        void ImportFonts(LocalEpisode localEpisode, IEnumerable<ExtraFile> importedExtras, bool isReadOnly);
    }

    // Fonts are shared by every file in the entry folder: kept as plain files (no rows, no episode file), so deleting an episode
    // file or a sibling entry never removes them, only deleting the folder does.
    public class FontImportService : IFontImportService
    {
        private static readonly HashSet<string> FontExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".ttf", ".otf", ".ttc", ".woff2" };
        private static readonly HashSet<string> FontFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Fonts", "attachments" };

        private readonly IConfigService _configService;
        private readonly IDiskProvider _diskProvider;
        private readonly IDiskTransferService _diskTransferService;
        private readonly Logger _logger;

        public FontImportService(IConfigService configService,
                                 IDiskProvider diskProvider,
                                 IDiskTransferService diskTransferService,
                                 Logger logger)
        {
            _configService = configService;
            _diskProvider = diskProvider;
            _diskTransferService = diskTransferService;
            _logger = logger;
        }

        public void ImportFonts(LocalEpisode localEpisode, IEnumerable<ExtraFile> importedExtras, bool isReadOnly)
        {
            if (!importedExtras.OfType<SubtitleFile>().Any() || !ExtraSourceFolder.IsOwnDownloadFolder(localEpisode, _diskProvider))
            {
                return;
            }

            var targetFolder = Path.Combine(localEpisode.Series.Path, "Fonts");
            var transferMode = isReadOnly ? (_configService.CopyUsingHardlinks ? TransferMode.HardLinkOrCopy : TransferMode.Copy) : TransferMode.Move;

            foreach (var font in FindFonts(localEpisode))
            {
                try
                {
                    var target = Path.Combine(targetFolder, Path.GetFileName(font));

                    if (_diskProvider.FileExists(target))
                    {
                        if (_diskProvider.GetFileSize(target) != _diskProvider.GetFileSize(font))
                        {
                            _logger.Debug("Font {0} already exists with a different size, keeping the existing one", target);
                        }

                        continue;
                    }

                    _diskProvider.CreateFolder(targetFolder);
                    _diskTransferService.TransferFile(font, target, transferMode, true);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to import font: {0}", font);
                }
            }
        }

        // The folder of the episode, and for an episode in a season subfolder the download folder above it
        private IEnumerable<string> FindFonts(LocalEpisode localEpisode)
        {
            return ExtraSourceFolder.SearchRoots(localEpisode, _diskProvider)
                                    .SelectMany(root => _diskProvider.GetFiles(root, true).Where(f => FontExtensions.Contains(Path.GetExtension(f)) && InFontFolder(root, f)))
                                    .DistinctBy(Path.GetFileName);
        }

        private static bool InFontFolder(string root, string file)
        {
            var relative = root.GetRelativePath(file);

            return relative.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries).SkipLast(1).Any(FontFolders.Contains);
        }
    }
}
