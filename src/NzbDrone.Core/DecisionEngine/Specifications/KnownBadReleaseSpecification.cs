using System;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Core.Community;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.DecisionEngine.Specifications
{
    public class KnownBadReleaseSpecification : IDownloadDecisionEngineSpecification
    {
        private readonly ICommunityDataService _communityDataService;
        private readonly Logger _logger;

        public KnownBadReleaseSpecification(ICommunityDataService communityDataService, Logger logger)
        {
            _communityDataService = communityDataService;
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Default;
        public RejectionType Type => RejectionType.Permanent;

        public DownloadSpecDecision IsSatisfiedBy(RemoteEpisode subject, ReleaseDecisionInformation information)
        {
            var bad = _communityDataService.GetBadReleases();
            var group = subject.ParsedEpisodeInfo?.ReleaseGroup;

            if (!string.IsNullOrWhiteSpace(group) && bad.Groups.Contains(group, StringComparer.OrdinalIgnoreCase))
            {
                return Reject($"release group {group}");
            }

            var infoHash = (subject.Release as TorrentInfo)?.InfoHash;

            if (!string.IsNullOrWhiteSpace(infoHash) && bad.InfoHashes.Contains(infoHash, StringComparer.OrdinalIgnoreCase))
            {
                return Reject($"info hash {infoHash}");
            }

            var title = subject.Release.Title;

            foreach (var pattern in bad.Patterns)
            {
                try
                {
                    if (pattern.IsMatch(title))
                    {
                        return Reject($"title matches {pattern}");
                    }
                }
                catch (RegexMatchTimeoutException)
                {
                    _logger.Warn("Community bad-release pattern {0} timed out, skipping", pattern);
                }
            }

            return DownloadSpecDecision.Accept();
        }

        private static DownloadSpecDecision Reject(string reason)
        {
            return DownloadSpecDecision.Reject(DownloadRejectionReason.KnownBadRelease, "Release is on the community bad-release list ({0})", reason);
        }
    }
}
