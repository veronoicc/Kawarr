using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Extras
{
    internal static class ExtraSourceFolder
    {
        private static readonly Regex SeasonFolderRegex = new Regex(@"^(?:season|series|s)[ ._-]?\d+$|^specials?$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Files next to an episode belong to it only inside its own download folder: the folder name parsed, or the client reports a
        // directory as the output path. A file straight in a client's category root shares its folder with unrelated downloads.
        public static bool IsOwnDownloadFolder(LocalEpisode localEpisode, IDiskProvider diskProvider)
        {
            return localEpisode.FolderEpisodeInfo != null || OutputDirectory(localEpisode, diskProvider) != null;
        }

        // The folder of the episode, and for an episode in a season subfolder the download folder above it
        public static List<string> SearchRoots(LocalEpisode localEpisode, IDiskProvider diskProvider)
        {
            var folder = diskProvider.GetParentFolder(localEpisode.Path);
            var roots = new List<string> { folder };
            var upper = diskProvider.GetParentFolder(folder);

            if (upper.IsNotNullOrWhiteSpace() && SeasonFolderRegex.IsMatch(Path.GetFileName(folder.TrimEnd('/', '\\'))) && IsInsideDownload(localEpisode, diskProvider, upper))
            {
                roots.Add(upper);
            }

            return roots;
        }

        private static bool IsInsideDownload(LocalEpisode localEpisode, IDiskProvider diskProvider, string folder)
        {
            var output = OutputDirectory(localEpisode, diskProvider);

            return output != null ? output.PathEquals(folder) || output.IsParentPath(folder) : localEpisode.FolderEpisodeInfo != null;
        }

        private static string OutputDirectory(LocalEpisode localEpisode, IDiskProvider diskProvider)
        {
            var output = localEpisode.DownloadItem?.OutputPath;

            return output is { IsEmpty: false } && diskProvider.FolderExists(output.Value.FullPath) ? output.Value.FullPath : null;
        }
    }
}
