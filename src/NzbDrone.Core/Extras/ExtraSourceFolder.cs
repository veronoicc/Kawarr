using NzbDrone.Common.Disk;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Extras
{
    internal static class ExtraSourceFolder
    {
        // Files next to an episode belong to it only inside its own download folder: the folder name parsed, or the client reports a
        // directory as the output path. A file straight in a client's category root shares its folder with unrelated downloads.
        public static bool IsOwnDownloadFolder(LocalEpisode localEpisode, IDiskProvider diskProvider)
        {
            if (localEpisode.FolderEpisodeInfo != null)
            {
                return true;
            }

            var output = localEpisode.DownloadItem?.OutputPath;

            return output is { IsEmpty: false } && diskProvider.FolderExists(output.Value.FullPath);
        }
    }
}
