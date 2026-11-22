using NzbDrone.Core.Download;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.EpisodeImport.Aggregation.Aggregators
{
    public class AggregateReleaseAttributes : IAggregateLocalEpisode
    {
        public int Order => 1;

        public LocalEpisode Aggregate(LocalEpisode localEpisode, DownloadClientItem downloadClientItem)
        {
            // The file name, the download name and the folder each describe the release, so their attributes add up
            localEpisode.ReleaseAttributes = (localEpisode.FileEpisodeInfo?.Attributes ?? ReleaseAttribute.None) |
                                             (localEpisode.DownloadClientEpisodeInfo?.Attributes ?? ReleaseAttribute.None) |
                                             (localEpisode.FolderEpisodeInfo?.Attributes ?? ReleaseAttribute.None);

            return localEpisode;
        }
    }
}
