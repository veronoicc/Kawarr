using System;
using System.Linq;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.DecisionEngine.Specifications
{
    // Established group = the release group shared by the two highest-numbered regular episodes of the entry
    // that have a file. Other groups wait until AirDateUtc + GroupFallbackHours, then are accepted and flag the entry as stalled.
    public class GroupConsistencySpecification : IDownloadDecisionEngineSpecification
    {
        private readonly IEpisodeService _episodeService;
        private readonly ISeriesService _seriesService;
        private readonly IConfigService _configService;

        public GroupConsistencySpecification(IEpisodeService episodeService, ISeriesService seriesService, IConfigService configService)
        {
            _episodeService = episodeService;
            _seriesService = seriesService;
            _configService = configService;
        }

        public SpecificationPriority Priority => SpecificationPriority.Database;
        public RejectionType Type => RejectionType.Temporary;

        public DownloadSpecDecision IsSatisfiedBy(RemoteEpisode subject, ReleaseDecisionInformation information)
        {
            var series = subject.Series;
            var group = subject.ParsedEpisodeInfo?.ReleaseGroup;

            if (series.Status != SeriesStatusType.Continuing ||
                subject.ParsedEpisodeInfo.FullSeason ||
                string.IsNullOrWhiteSpace(group) ||
                subject.Episodes.Count == 0 ||
                subject.Episodes.Any(e => e.EpisodeType != AniDbEpisodeType.Regular))
            {
                return DownloadSpecDecision.Accept();
            }

            // Nothing to protect when every episode already has a file (upgrade/re-grab of old episodes)
            if (subject.Episodes.All(e => e.EpisodeFileId != 0))
            {
                return DownloadSpecDecision.Accept();
            }

            // Established group G = group of the most recent (highest-numbered) pair of adjacent regular episodes with files
            // that share a release group, so a single fallback file does not hide G.
            var groups = _episodeService.EpisodesWithFiles(series.Id)
                .Where(e => e.EpisodeType == AniDbEpisodeType.Regular && e.EpisodeFileId != 0)
                .OrderByDescending(e => e.EpisodeNumber)
                .Select(e => e.EpisodeFile?.Value?.ReleaseGroup)
                .ToList();

            string established = null;

            for (var i = 0; i + 1 < groups.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(groups[i]) && string.Equals(groups[i], groups[i + 1], StringComparison.OrdinalIgnoreCase))
                {
                    established = groups[i];
                    break;
                }
            }

            if (established == null)
            {
                return DownloadSpecDecision.Accept();
            }

            if (string.Equals(established, group, StringComparison.OrdinalIgnoreCase))
            {
                SetStalled(series, false);
                return DownloadSpecDecision.Accept();
            }

            var airDates = subject.Episodes.Where(e => e.AirDateUtc.HasValue).Select(e => e.AirDateUtc.Value).ToList();

            if (airDates.Count == 0)
            {
                return DownloadSpecDecision.Accept();
            }

            var until = airDates.Max().AddHours(_configService.GroupFallbackHours);

            if (DateTime.UtcNow < until)
            {
                return DownloadSpecDecision.Reject(DownloadRejectionReason.GroupConsistency, "Waiting for {0} until {1:u}", established, until);
            }

            SetStalled(series, true);
            return DownloadSpecDecision.Accept();
        }

        private void SetStalled(Series series, bool stalled)
        {
            if (series.GroupStalled == stalled)
            {
                return;
            }

            series.GroupStalled = stalled;
            _seriesService.UpdateSeries(series, false, false);
        }
    }
}
