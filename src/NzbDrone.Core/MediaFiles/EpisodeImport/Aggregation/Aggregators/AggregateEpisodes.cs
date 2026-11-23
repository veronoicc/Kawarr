using System.Collections.Generic;
using System.IO;
using System.Linq;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Download;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MediaFiles.EpisodeImport.Aggregation.Aggregators
{
    public class AggregateEpisodes : IAggregateLocalEpisode
    {
        public int Order => 1;

        private readonly IParsingService _parsingService;

        public AggregateEpisodes(IParsingService parsingService)
        {
            _parsingService = parsingService;
        }

        public LocalEpisode Aggregate(LocalEpisode localEpisode, DownloadClientItem downloadClientItem)
        {
            localEpisode.Episodes = GetEpisodes(localEpisode);

            return localEpisode;
        }

        private ParsedEpisodeInfo GetBestEpisodeInfo(LocalEpisode localEpisode)
        {
            var parsedEpisodeInfo = localEpisode.FileEpisodeInfo;
            var downloadClientEpisodeInfo = localEpisode.DownloadClientEpisodeInfo;
            var folderEpisodeInfo = localEpisode.FolderEpisodeInfo;

            if (!localEpisode.OtherVideoFiles && !SceneChecker.IsSceneTitle(Path.GetFileNameWithoutExtension(localEpisode.Path)))
            {
                if (downloadClientEpisodeInfo != null &&
                    !downloadClientEpisodeInfo.FullSeason &&
                    PreferOtherEpisodeInfo(parsedEpisodeInfo, downloadClientEpisodeInfo))
                {
                    parsedEpisodeInfo = localEpisode.DownloadClientEpisodeInfo;
                }
                else if (folderEpisodeInfo != null &&
                         !folderEpisodeInfo.FullSeason &&
                         PreferOtherEpisodeInfo(parsedEpisodeInfo, folderEpisodeInfo))
                {
                    parsedEpisodeInfo = localEpisode.FolderEpisodeInfo;
                }
            }

            if (parsedEpisodeInfo == null)
            {
                parsedEpisodeInfo = GetSpecialEpisodeInfo(localEpisode, parsedEpisodeInfo);
            }

            return parsedEpisodeInfo;
        }

        private ParsedEpisodeInfo GetSpecialEpisodeInfo(LocalEpisode localEpisode, ParsedEpisodeInfo parsedEpisodeInfo)
        {
            var title = Path.GetFileNameWithoutExtension(localEpisode.Path);
            var specialEpisodeInfo = _parsingService.ParseSpecialEpisodeTitle(parsedEpisodeInfo, title, localEpisode.Series);

            return specialEpisodeInfo;
        }

        private List<Episode> GetEpisodes(LocalEpisode localEpisode)
        {
            var bestEpisodeInfoForEpisodes = GetBestEpisodeInfo(localEpisode);

            if (bestEpisodeInfoForEpisodes == null)
            {
                return new List<Episode>();
            }

            var resolution = Resolve(localEpisode, bestEpisodeInfoForEpisodes);

            if (resolution.Episodes.Empty() && bestEpisodeInfoForEpisodes.IsPossibleSpecialEpisode)
            {
                var parsedSpecialEpisodeInfo = GetSpecialEpisodeInfo(localEpisode, bestEpisodeInfoForEpisodes);

                if (parsedSpecialEpisodeInfo != null)
                {
                    resolution = Resolve(localEpisode, parsedSpecialEpisodeInfo);
                }
            }

            localEpisode.MissingSiblingAniDbId = resolution.Episodes.Empty() ? resolution.MissingSiblingAniDbId : null;
            localEpisode.MissingSiblingTitle = resolution.Episodes.Empty() ? resolution.MissingSiblingTitle : null;

            // Cross-entry batch: the file imports into the entry that owns its episodes
            if (resolution.Episodes.Any() && resolution.Entry != null && resolution.Entry.Id != localEpisode.Series.Id)
            {
                localEpisode.Series = resolution.Entry;
                localEpisode.ResolvedToSiblingEntry = true;
            }

            return resolution.Episodes;
        }

        private FranchiseResolution Resolve(LocalEpisode localEpisode, ParsedEpisodeInfo info)
        {
            if (localEpisode.ResolveAcrossFranchise)
            {
                return _parsingService.ResolveBatchFileEpisodes(info, localEpisode.Series);
            }

            var resolution = localEpisode.GrabResolution is { } mode
                ? _parsingService.ResolveGrabbedEpisodes(info, localEpisode.Series, mode)
                : _parsingService.ResolveEpisodes(info, localEpisode.Series, null, true);

            // A file of a grabbed batch may belong to a sibling entry: look for it there before giving up
            if (resolution.Episodes.Empty() && localEpisode.GrabResolution is GrabResolutionMode.Title or GrabResolutionMode.Explicit)
            {
                var sibling = _parsingService.ResolveBatchFileEpisodes(info, localEpisode.Series);

                if (sibling?.Episodes.Any() == true)
                {
                    return sibling;
                }
            }

            return resolution;
        }

        private bool PreferOtherEpisodeInfo(ParsedEpisodeInfo fileEpisodeInfo, ParsedEpisodeInfo otherEpisodeInfo)
        {
            if (fileEpisodeInfo == null)
            {
                return true;
            }

            // When the files episode info is not absolute prefer it over a parsed episode info that is absolute
            if (!fileEpisodeInfo.IsAbsoluteNumbering && otherEpisodeInfo.IsAbsoluteNumbering)
            {
                return false;
            }

            return true;
        }
    }
}
